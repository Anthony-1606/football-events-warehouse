# 0004. Idempotent load strategy

- **Status:** Accepted
- **Date:** 2026-12-07

## Context

The `load` command will run many times: after a failure, after StatsBomb updates a file, or simply by mistake. Every run must leave the database in the same state as a single clean run: no duplicated events, no half-loaded match, no work redone when nothing changed. Dimensions (teams, players, catalogs) are shared by many matches. Facts (events, passes, shots) belong to exactly one match.

## Decision

1. **Staging first.** .NET maps the JSON to rows and writes them with `SqlBulkCopy` into `stg` tables. These are heaps with no constraints, and every row carries its `MatchId`. Before staging, the loader clears any rows a failed earlier run left for that match (`etl.ClearStagedMatch`).
2. **One transaction per match.** The procedure `etl.LoadMatch` runs with `SET XACT_ABORT ON` inside one transaction:
   - **Dimensions are upserted with `MERGE ... WITH (HOLDLOCK)`**: new members are inserted, changed names are updated, and nothing is deleted, because other matches still reference them. A NULL-safe `EXISTS (SELECT source EXCEPT SELECT target)` test skips rows that did not change.
   - **Facts are replaced per match**: `DELETE` the match's shots, passes and events, then `INSERT` them from staging.
   - The staged rows are cleared and an `etl.LoadLog` row (`Succeeded`, row counts, duration, file hash) is written **in the same transaction**, so the log never claims a load that was rolled back.
3. **Skip unchanged matches.** The loader computes the SHA-256 of the match's events file followed by its lineups file. If it equals the hash of the latest successful load of that match, the match is skipped.
4. **Failures are recorded.** If anything fails, the transaction rolls back (core keeps the previous version of the match, if there was one). .NET then writes a `Failed` row with the error message and returns a non-zero exit code.

## Alternatives considered

- **MERGE for facts too.** It needs a row-by-row comparison of ~3,000 events and extra logic for events StatsBomb removed. A match's events are one unit, so replacing them is simpler and just as correct.
- **Truncate and reload everything.** Simple, but it does not scale to 1,265 matches: one bad file would force a full reload.
- **Skip by "already loaded" flag only.** It would never pick up StatsBomb's corrections to a file.
- **Skip by the `last_updated` field of the matches file.** It is cheaper, but it trusts metadata over content, and lineups have no such field.
- **Bulk copy straight into core tables.** It is faster, but a failure in the middle would leave a partial match, and the constraints would be checked row by row during the copy.

## Consequences

- Re-running `load` is always safe: same files, same result. In Phase 1 the second run skips the match (verified: 3,329 events before and after a forced reload).
- A reload rewrites the whole match (~3,000 rows). That is cheap, and it keeps the code simple.
- The hash covers only the per-match files. A correction that touches only the match row (for example a score fix in `matches/{competition}/{season}.json`) is not detected until the events or lineups change.
- Because staging rows are keyed by `MatchId`, several matches can be staged at the same time. Concurrent `MERGE`s on the shared dimensions are the remaining risk for parallel loads, and Phase 2 (ADR 0006) addresses them.
