# 0005. JSON for rare event attributes

- **Status:** Accepted
- **Date:** 2026-12-08

## Context

A StatsBomb event has a dozen common fields (type, time, team, player, location...) and, depending on its type, one detail object: `pass`, `shot`, `carry`, `dribble`, `duel`, `goalkeeper`, `clearance`, `interception`, `foul_committed`, `substitution`, `tactics` and about fifteen more. Each detail object has its own fields, and StatsBomb adds new ones over time.

Phase 3 (tuning) and Phase 4 (analytics and API) query passes, shots, carries, dribbles, freeze frames and lineups heavily. The other details are rarely queried, but they must not be lost: an analyst may need `duel.outcome` or `goalkeeper.position` later, and a reload from the raw files should not be the only way to get them.

Modelling every detail as a table would add about twenty tables, each with its own mapping, staging table, foreign keys and tests, for data no query uses today.

## Decision

1. **Tables for what is queried.** `core.Pass`, `core.Shot` (Phase 1), plus `core.Carry`, `core.Dribble`, `core.ShotFreezeFrame`, `core.EventRelated`, `core.Lineup` and `core.LineupPosition` (Phase 2).
2. **Everything else goes into `core.Event.ExtraJson`.** `EventDto` has a `[JsonExtensionData] Dictionary<string, JsonElement>? Extra` property. `System.Text.Json` puts every field the DTO does not map into it, so nothing StatsBomb sends is dropped, including fields that do not exist yet. The mapper serializes that dictionary as the column value (NULL when it is empty) with `JavaScriptEncoder.UnsafeRelaxedJsonEscaping`, so `Andrés Iniesta` is stored as written and not as `Andr\u00e9s Iniesta`. The escaping is "unsafe" only for JSON embedded in HTML, which this never is.
3. **The column uses SQL Server 2025's native `json` type**, not `nvarchar(max)` with an `ISJSON` check constraint.

### `json` compared with `nvarchar(max)` + `ISJSON`

Measured on SQL Server 2025 CU10 (17.0.5035.5), compatibility level 170, with Microsoft.Data.SqlClient 7.1.1:

| | `json` | `nvarchar(max)` + `CHECK (ISJSON(...) = 1)` |
|---|---|---|
| Validation | On every write, by the type itself. Invalid text fails with error 13609. | Only if the check constraint exists and is trusted. |
| Reading with `JSON_VALUE` / `OPENJSON` | Works directly on the binary format, with no text parsing. | Parses the text on every call. |
| `SqlBulkCopy` from a `DataTable` string column | Works: the server converts the string (this is how `load` writes `stg.Event`). | Works. |
| Table-valued parameters | The TVP type (`stg.EventRows`) declares the column as `nvarchar(max)`; the `INSERT ... SELECT` into `stg.Event` converts it to `json`. | Works. |
| Comparison, `DISTINCT`, `GROUP BY`, `ORDER BY` | Not allowed: error 13636, "The JSON data type cannot be compared or sorted, except when using the IS NULL operator". | Allowed, as text. |
| Storage on this dataset (456,419 documents) | 72,973,439 bytes (69.6 MB), 159.9 bytes on average | 73,480,818 bytes (70.1 MB) as UTF-16 text, 161.0 bytes on average |
| Portability | SQL Server 2025 and Azure SQL only. | Any version since 2016. |

On this dataset the binary format takes the same space as UTF-16 text, 0.7% less. Some single small documents are larger in binary: a 75-character duel document takes 164 bytes against 150. So space does not decide either way. Validation on write and parse-free reads do, for a column whose whole purpose is to be read with `JSON_VALUE`. No query needs to compare whole documents.

## Alternatives considered

- **One table per detail type.** It is the most relational option, and it gives typed columns and foreign keys. But it means about twenty more tables, mappings and staging tables for data nothing queries yet. A detail that becomes important can still get its own table later, filled from `ExtraJson` with `OPENJSON` and no re-download.
- **Drop what is not mapped.** It is simplest, but data would be lost silently, and fields StatsBomb adds later would never be seen.
- **Store the whole raw event as JSON.** It duplicates every mapped field, and it makes two sources of truth for the same value.
- **`nvarchar(max)` with `ISJSON`.** See the table above. It is the choice for SQL Server 2022 or older.
- **`varchar(max)` with a UTF-8 collation.** It is half the size of UTF-16 text: 36,784,608 bytes (35.1 MB) here. But that saves 35 MB in a 1.1 GB database, and it has the same lack of validation and the same parsing cost as `nvarchar`.

## Consequences

- Nothing in the source files is lost: every unmapped field of every event is in `ExtraJson`. 456,419 of the 4,512,123 events (10.1%) have one. The most common details are `ball_receipt` (175,558), `duel` (95,645), `clearance` (58,732), `goalkeeper` (38,114) and `interception` (31,613).
- Queries over these details use `JSON_VALUE(ExtraJson, '$.duel.outcome.name')` or `OPENJSON`. That is fine for analysis. If one becomes hot, add a computed column with an index, or promote the detail to its own table.
- A `json` column cannot appear in `DISTINCT`, `GROUP BY`, `ORDER BY` or `=`. Code that needs to compare documents must cast them to `nvarchar(max)` first.
- The schema now requires SQL Server 2025 (or Azure SQL). The project already runs on it (the SQL Server 2025 image in `docker-compose.yml`).
