# 0006. Parallel load

- **Status:** Accepted
- **Date:** 2026-12-08

## Context

Phase 2 loads 1,265 matches (4.5 million events, 14 million fact rows). In Phase 1, `etl.LoadMatch` did everything for one match in one transaction: `MERGE` the dimensions (competition, season, teams, players, catalogs, match), then replace the facts.

Running that procedure for several matches at once does not scale. Every match touches the same catalog rows, and most players appear in dozens of matches. Concurrent `MERGE ... WITH (HOLDLOCK)` statements take key-range locks on those shared rows. Loads would queue behind each other, or deadlock, on exactly the rows they all need.

Reading and mapping a match (about 3 MB of JSON) is CPU work in .NET, and writing it is work in SQL Server. A serial load does one while the other waits.

## Decision

Split the load so that the shared part runs once and the parallel part writes only rows nobody else writes.

1. **Pre-pass, in parallel.** Read every match, compute its file hash, and skip it if it is unchanged since its last successful load (ADR 0004). For the rest, keep only the dimension rows: the parsed events are dropped, so memory stays small.
2. **Dimensions, once.** Stage the dimension rows of all matches together. One call to `etl.LoadDimensions` merges them in one transaction:
   - when several matches carry the same player or team, `ROW_NUMBER() OVER (PARTITION BY key ORDER BY MatchDate DESC, MatchId DESC)` keeps the most recent version of its name;
   - a catalog id with two different names still fails the load (error 50002, ADR 0003).

   If this step fails, no facts are loaded.
3. **Facts, in parallel.** `Load:Parallelism` matches at a time (default 4, from the measurements below), each one:
   - read again, and mapped;
   - bulk copied into staging;
   - moved into core by `etl.LoadMatchFacts` **in its own transaction**.

   A load only writes rows of its own match and only reads dimensions, which nobody writes in this phase. A failed match is logged and the others carry on.
4. **Make "only its own rows" true at lock level** as well. Each of these was found by measuring, as described in the next section:
   - The fact staging tables are clustered on `MatchId`, so `DELETE`/`SELECT ... WHERE MatchId = @MatchId` seek to the match's rows instead of scanning a heap.
   - `OPTION (LOOP JOIN)` on every `INSERT` and `DELETE` in `etl.LoadMatchFacts`, so foreign keys are checked with one seek per row (see Evidence).
   - An index on every foreign key a reload checks, including `IX_EventRelated_RelatedEvent (MatchId, RelatedEventIndex)`.
   - Row locks only (`ALLOW_PAGE_LOCKS = OFF`) on the fact tables, because neighbouring matches share pages.
5. **Retry deadlock victims.** If SQL Server still picks a load as a deadlock victim (error 1205), its transaction has been rolled back whole, so the loader runs that match again, up to 3 attempts, after a short random pause. The summary line reports how many retries there were. A retry is a safety net, not the fix: the load is designed so that it does not need any.

## Evidence

All measured on the machine described in [performance.md](../performance.md), with 4 loads in parallel.

| Run | What changed | Deadlocks | Notes |
|---|---|---|---|
| 1 | First full load | 144 | Page locks on `core.Event`: the foreign key check of one load (S on a page) and the inserts of another (IX on the same page). Stopped. |
| 2 | `ALLOW_PAGE_LOCKS = OFF` | 18 in the first minute | Now key locks on `core.Event`. Stopped. |
| 3 | `OPTION (LOOP JOIN)`, forced load of every match (about 25 already in core) | 7, all in the first 30 s | All of them in `DELETE core.Event` of matches that were already loaded, on `PK_EventRelated`. Two of those matches failed after 3 attempts, and a third timed out (30 s) while blocked. The other 1,262 loaded, with no deadlock, in 13 min 32 s. |
| 4 | `IX_EventRelated_RelatedEvent`, then a forced reload of every match (all of them already in core, so every load deletes first) | **0** | 1,265 loaded in 16 min 13 s, no retries, no failures. Loads waited for locks 811 times, 148.6 s in all, across 4 workers and 15 minutes. |

Page locks were a symptom, not the cause. Run 1's shared page locks came from the same scan described here. The cached plans showed it: SQL Server checked the foreign keys of `INSERT core.Pass`, `core.Carry` and `core.EventRelated` with a **merge join over a full scan of `core.Event`**. The plan had been compiled at the start of the load, while the table was nearly empty, so a scan looked cheap. A scan reads every row of every match, including the uncommitted rows that other loads are inserting, so each load waited for the others. `OPTION (LOOP JOIN)` makes every foreign key check a nested loop with a seek on the row's own key. The plans now show `Nested Loops` + `Clustered Index Seek` on `PK_Event`.

Run 3 showed the same problem on the delete side. `FK_EventRelated_RelatedEvent (MatchId, RelatedEventIndex)` had no index, so checking it read every related row of the match, or the whole table. The keys the loads waited on were each match's first related row, which is what a scan from the start of the index meets first. Indexing the foreign key columns makes the check one exact seek.

## Alternatives considered

- **One transaction per match, with dimensions inside (Phase 1), run in parallel.** It means concurrent `MERGE`s on the same shared rows, which is the problem described above.
- **Serial load.** It is simple and free of deadlocks, but the CPU waits for SQL Server and SQL Server waits for the CPU. On the 50-match benchmark, 1 load takes 63.7 s and 4 take 26.0 s.
- **One transaction for the whole load.** One bad file would undo 1,265 matches. The transaction log would also have to hold all 4 million rows, and nothing would be visible until the end.
- **`sp_getapplock` around the core writes.** It would remove all contention by running the SQL part one match at a time, which gives up the SQL Server half of the parallelism.
- **Read committed snapshot isolation (RCSI).** It would not help: SQL Server checks foreign keys with locking reads, even under RCSI, precisely so that it never validates against a stale version.
- **Disabling the foreign keys during the load (`NOCHECK`), then re-enabling them `WITH CHECK`.** The re-check scans every table, and a constraint that is left untrusted can no longer help the optimizer.
- **`TABLOCK` bulk inserts straight into core.** That makes it one writer per table, so the loads run one after another again.

## Consequences

- A full load of the 1,265 matches into an empty database takes 13 min 6 s, with no deadlock. A forced reload, where every load also deletes the match's previous rows, takes 16 min 13 s: pre-pass 58.9 s, dimensions 3.8 s, facts 15 min 10 s. A run with nothing to do skips every match in 5.9 s.
- Every match file is parsed twice: once in the pre-pass and once for its facts. That costs CPU, but it saves holding 1,265 parsed matches (gigabytes) in memory.
- A failure in the dimensions step stops the whole load before any fact is written. A failure in one match's facts affects only that match.
- The `OPTION (LOOP JOIN)` hints fix the plan shape no matter what statistics exist when the procedure compiles. They also apply to any join a future change adds to those statements, so such a change must be checked against them.
- `ALTER INDEX ... REORGANIZE` does not work on indexes without page locks. Phase 3 index maintenance must use `REBUILD`.
- During the forced reload, SQL Server escalated a load's row locks to a table lock 311 times. A statement that takes more than 5,000 locks on one table triggers it: a match inserts about 3,600 events, with a key lock in each of the two indexes of `core.Event`, and about 5,200 related-event rows. An escalated load makes the others wait for that table until it commits. Whether `LOCK_ESCALATION = DISABLE` on the fact tables speeds up the load is left to Phase 3: `TODO(measure)`.
- More parallelism is not always better. On the 50-match benchmark, 2 loads take 36.6 s, 4 take 26.0 s and 8 take 25.2 s, against 63.7 s for 1 ([performance.md](../performance.md#parallelism)). Beyond the 4 physical cores there is no gain.
