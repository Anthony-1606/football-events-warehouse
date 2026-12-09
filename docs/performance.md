# Performance

Every number on this page was measured on the machine below. None is an estimate. Where something could not be measured, it says `TODO(measure)`.

## Machine

| | |
|---|---|
| CPU | Intel Core i7-11390H, 4 cores / 8 threads |
| RAM | 31.7 GB |
| Disk | KIOXIA KBG40ZNS512G NVMe SSD, 512 GB |
| OS | Windows 11 Pro (build 26300) |
| Docker | Docker Desktop on WSL2, 8 CPUs and 15.5 GiB for the VM |
| SQL Server | 2025 CU10 (17.0.5035.5), Developer Edition, Linux container (Ubuntu 24.04), 12.4 GB visible to SQL Server, `max server memory` not set |
| Database | Compatibility level 170, recovery model FULL, read committed snapshot off |
| .NET | SDK 10.0.402, Release build |

The database files live inside the container's volume, on the same NVMe disk. The ingestion tool runs on Windows and connects to the container over TCP (localhost:1433).

## Dataset

Scope (`StatsBomb:Scope` in `appsettings.json`): La Liga (all seasons), Premier League 2015/16, and the Champions League (all seasons).

| | |
|---|---|
| Matches | 1,265 |
| Files | 2,568: `competitions.json`, 37 matches files (one per competition season), 1,265 events and 1,265 lineups files |
| Size on disk | 3,910,253,608 bytes of JSON (3.9 GB): events 3,885 MB, lineups 22.6 MB, matches 2.3 MB |
| Download | `download` with 4 files at a time: 40 min 13 s wall clock, 2,564 files (4 were already on disk), 0 failed, 8 retries. About 32 of those minutes were two stalls (13 and 19 min) with no progress at all, after which the retries carried on. The machine most likely went to sleep. |

### Rows and size per table

After a full load, from `sys.dm_db_partition_stats` (reserved space includes nonclustered indexes):

| Table | Rows | Reserved (MB) | Data (MB) |
|---|---:|---:|---:|
| core.Event | 4,512,123 | 646.4 | 453.5 |
| core.EventRelated | 6,617,580 | 262.3 | 145.8 |
| core.Pass | 1,266,401 | 94.8 | 94.6 |
| core.Carry | 995,965 | 32.1 | 32.1 |
| core.ShotFreezeFrame | 398,517 | 18.8 | 18.7 |
| core.LineupPosition | 43,907 | 7.2 | 7.2 |
| core.Shot | 31,683 | 3.0 | 2.9 |
| core.Lineup | 43,903 | 1.6 | 1.6 |
| core.Dribble | 50,709 | 1.5 | 1.5 |
| core.Player | 3,205 | 0.5 | 0.4 |
| core.Match | 1,265 | 0.3 | 0.2 |
| core.Team | 71 | 0.1 | 0.0 |
| core.EventAttribute | 44 | 0.1 | 0.0 |
| core.CompetitionSeason | 37 | 0.1 | 0.0 |
| core.EventType | 35 | 0.1 | 0.0 |
| core.Position | 26 | 0.1 | 0.0 |
| core.Season | 23 | 0.1 | 0.0 |
| core.PlayPattern | 9 | 0.1 | 0.0 |
| core.Competition | 3 | 0.1 | 0.0 |
| etl.LoadLog | 2,732 | 0.6 | 0.3 |

The nine fact tables hold 13,960,788 rows. `core.Event` reserves 193 MB more than its data because of the unique nonclustered index on the `EventId` GUID. `core.EventRelated` reserves 116 MB more because of `IX_EventRelated_RelatedEvent` (ADR 0006).

`etl.LoadLog` has 2,552 `Succeeded` rows (every match at least once, from the runs below) and 180 `Failed` rows, all from the two runs stopped while the deadlocks were being diagnosed (ADR 0006).

### Database size

| | Allocated (MB) | Used (MB) |
|---|---:|---:|
| Data file | 1,352 | 1,079 |
| Log file | 1,608 | 989 |

`sp_spaceused`: 1,105,112 KB reserved, of which 777,672 KB is data and 322,192 KB is indexes. The log is that large because the database uses the FULL recovery model and no log backup has been taken: it still holds the forced reload.

## Full load

With 4 matches in parallel (`Load:Parallelism`, ADR 0006):

| Run | Matches loaded | Total | Pre-pass | Dimensions | Facts | Fact rows | Deadlocks |
|---|---:|---:|---:|---:|---:|---:|---:|
| **Empty database**, freshly migrated (`bench-load --strategy bulkcopy --matches 1265 --runs 1 --parallelism 4`) | 1,265 | **13 min 6 s** | | | | 13,960,788 | 0 |
| `load --force`, into a `core` that held about 25 matches | 1,262 (+3 failed) | 13 min 32 s | 59.9 s | 3.8 s | 12 min 29 s | 13,926,144 | 7 |
| `load --force` again, every match already in `core` (so every load also deletes) | 1,265 | 16 min 13 s | 58.9 s | 3.8 s | 15 min 10 s | 13,960,788 | 0 |
| `load` (nothing changed) | 0 (1,265 skipped) | 5.9 s | | | | | |

The first row is the reference number: every match into an empty database, at 17,753 fact rows/s. `bench-load` only logs warnings from the loader, so it does not split the time into steps. The next two rows were run with `load` against the main database, and do. The first of them is the third attempt of ADR 0006: its 7 deadlocks, and the 3 failed matches, all came from reloads in its first 30 seconds, before the fix to `core.EventRelated`. The next one is the measured result of the design for reloads: no deadlocks and no retries. During it, loads waited for locks 811 times, 148.6 s in all, spread over 4 workers and 15 minutes of fact loading. SQL Server escalated a load's row locks to a table lock 311 times.

The skip run's time is the wall clock of the whole process: it reads and hashes all 3.9 GB, from the OS cache.

Other commands on the full dataset: `verify` 57.5 s (0 differences), `check-lookups` 70.4 s.

## Load strategies

`bench-load` loads the same 50 matches into a fresh database (`FootballEvents_Bench`, dropped and migrated again before every run), 3 times per strategy, and reports the median. The sample is fixed: 50 matches spread evenly over the 1,265 match ids in ascending order (positions 0, 25, 50, 75, ...). The files are read once before the first run, so all runs read them from the OS cache. The time covers the whole `load`: pre-pass, dimensions and facts. The strategies differ only in how rows reach the staging tables, behind `IStagingWriter`:

- `rowbyrow`: one parameterized `INSERT` per row, with fixed parameter types so the plan is reused, and one transaction per match, so the test measures round trips, not commits.
- `tvp`: one `INSERT ... SELECT` per staging table, with the rows sent as a table-valued parameter.
- `bulkcopy`: `SqlBulkCopy` per staging table (what `load` uses).

Parallelism 1, so the strategies are not competing with each other. Each run writes 556,989 fact rows for the 50 matches, plus their dimensions.

| Strategy | Run 1 | Run 2 | Run 3 | Median | Fact rows/s | Relative |
|---|---:|---:|---:|---:|---:|---:|
| `rowbyrow` | 609.1 s | 575.3 s | 581.3 s | **581.3 s** | 958 | 9.1× |
| `tvp` | 54.0 s | 57.9 s | 62.8 s | **57.9 s** | 9,618 | 0.91× |
| `bulkcopy` | 78.6 s | 63.7 s | 57.4 s | **63.7 s** | 8,748 | 1× |

What the numbers say:

- **Row by row is about 10 times slower.** It makes one network round trip per row, more than half a million of them per run, into a container behind Docker's network layer. That is the cost the other two strategies avoid.
- **Table-valued parameters and bulk copy are indistinguishable here.** A second set of `bulkcopy` runs, measured later on an idle server, gave 57.3 s, 72.9 s and 65.4 s (median 65.4 s). The run-to-run spread of both strategies (54–79 s) is larger than the gap between their medians. A match stages only about 11,000 rows, spread over nine tables, so both strategies send them in a few round trips. The rest of each match's work is the same for every strategy and dilutes whatever difference the transport makes: parsing the JSON (twice, see ADR 0006) and `etl.LoadMatchFacts`. `SqlBulkCopy` is built for much larger batches than one match.
- `load` keeps `bulkcopy`: it needs no table types on the server, and the measurements give no reason to switch.

### Parallelism

`bulkcopy`, same sample, same method:

| Parallelism | Run 1 | Run 2 | Run 3 | Median | Fact rows/s | Speed-up |
|---:|---:|---:|---:|---:|---:|---:|
| 1 | 78.6 s | 63.7 s | 57.4 s | 63.7 s | 8,748 | 1× |
| 2 | 36.6 s | 38.7 s | 34.0 s | 36.6 s | 15,234 | 1.7× |
| 4 | 26.0 s | 24.0 s | 33.4 s | 26.0 s | 21,442 | 2.5× |
| 8 | 25.2 s | 24.3 s | 27.1 s | 25.2 s | 22,063 | 2.5× |

None of these runs had a deadlock retry. Going from 4 to 8 loads changes nothing measurable. The likely limit is the CPU's 4 physical cores, which .NET (parsing) and SQL Server (writing) share. That is why `Load:Parallelism` defaults to 4.

## ExtraJson storage

456,419 of the 4,512,123 events (10.1%) have an `ExtraJson` document ([ADR 0005](adr/0005-json-for-rare-event-attributes.md)):

| Stored as | Bytes | MB | Average bytes per document |
|---|---:|---:|---:|
| `json` (what the column uses) | 72,973,439 | 69.6 | 159.9 |
| `nvarchar(max)` (UTF-16 text) | 73,480,818 | 70.1 | 161.0 |
| `varchar(max)` with a UTF-8 collation | 36,784,608 | 35.1 | 80.6 |

Measured with `DATALENGTH` over the column and over its conversions. The most common details: `ball_receipt` 175,558, `duel` 95,645, `clearance` 58,732, `goalkeeper` 38,114, `interception` 31,613, `foul_won` 15,076, `foul_committed` 12,732.
