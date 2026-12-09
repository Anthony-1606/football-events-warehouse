# football-events-warehouse

A SQL Server data warehouse of real football event data (StatsBomb Open Data): high-volume .NET ETL, measured SQL Server tuning, advanced T-SQL, and a small REST API.

> **Status: work in progress.** The project is built in phases; this README will grow with each one.

## Running locally

Requirements: [.NET 10 SDK](https://dotnet.microsoft.com/download) and Docker.

```bash
cp .env.example .env              # then set your own SA password in both places
docker compose up -d sqlserver    # wait until `docker compose ps` shows "healthy"
dotnet run --project src/FootballEvents.Ingestion -- migrate
dotnet test
```

Load one match end to end (the 2009 Champions League final, Barcelona 2–0 Manchester United):

```bash
dotnet run --project src/FootballEvents.Ingestion -- download --competition 16 --season 41
dotnet run --project src/FootballEvents.Ingestion -- load --match 3750201
```

Or the whole configured scope (`StatsBomb:Scope` in `appsettings.json`: La Liga, the 2015/16 Premier League and the Champions League, 1,265 matches, about 3.9 GB of JSON):

```bash
dotnet run --project src/FootballEvents.Ingestion -- download
dotnet run --project src/FootballEvents.Ingestion -- load
dotnet run --project src/FootballEvents.Ingestion -- verify
```

| Command | What it does |
|---|---|
| `migrate` | Creates the database if needed and applies the scripts in `db/migrations`. |
| `download [--competition <id> [--season <id>]]` | Downloads `competitions.json`, the matches files and every match's events and lineups to `data/raw/`, keeping StatsBomb's folder layout. Without options it downloads the configured scope. Files already on disk are skipped, so an interrupted download resumes where it stopped. Up to `StatsBomb:DownloadParallelism` files at a time (default 4), with retries and exponential backoff. |
| `load [--match <id>] [--parallelism <n>] [--force]` | Loads every downloaded match, or one. A pre-pass merges the dimensions of all matches at once, then the facts of each match load in parallel, each in its own transaction ([ADR 0006](docs/adr/0006-parallel-load.md)). Matches whose files have not changed since their last successful load are skipped ([ADR 0004](docs/adr/0004-idempotent-load-strategy.md)); `--force` reloads them anyway, for example after a migration adds a fact table. |
| `verify` | Counts the events, passes and shots of every downloaded match in its JSON and in the database, and reports every difference. |
| `check-lookups` | Reports StatsBomb catalog ids that mean different things in different places ([ADR 0003](docs/adr/0003-lookup-tables.md)). |
| `bench-load --strategy rowbyrow\|tvp\|bulkcopy [--matches <n>] [--runs <n>] [--parallelism <n>]` | Loads a fixed sample of matches into a fresh `<database>_Bench` database several times and reports the median ([results](docs/performance.md#load-strategies)). |

## Documentation

- [Performance](docs/performance.md): dataset size, load times and load-strategy benchmarks, with the machine they were measured on.
- Architecture decision records:
  [0001](docs/adr/0001-record-architecture-decisions.md) record decisions,
  [0002](docs/adr/0002-sql-first-dapper-dbup.md) SQL first with Dapper and DbUp,
  [0003](docs/adr/0003-lookup-tables.md) lookup tables,
  [0004](docs/adr/0004-idempotent-load-strategy.md) idempotent loads,
  [0005](docs/adr/0005-json-for-rare-event-attributes.md) JSON for rare event attributes,
  [0006](docs/adr/0006-parallel-load.md) parallel load.

## Data source & attribution

<!-- TODO: add the StatsBomb logo from the StatsBomb Media Pack, e.g. docs/img/statsbomb-logo.png -->

Data provided by [StatsBomb](https://statsbomb.com/) through its free [Open Data](https://github.com/statsbomb/open-data) repository.
The data is downloaded at runtime and is **not** redistributed in this repository.

## License

The code in this repository is licensed under the [MIT License](LICENSE). The StatsBomb data is subject to StatsBomb's own terms.
