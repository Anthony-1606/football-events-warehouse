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
dotnet run --project src/FootballEvents.Ingestion -- download --competition 16 --season 41 --match 3750201
dotnet run --project src/FootballEvents.Ingestion -- load --match 3750201
```

| Command | What it does |
|---|---|
| `migrate` | Creates the database if needed and applies the scripts in `db/migrations`. |
| `download --competition <id> --season <id> --match <id>` | Downloads `competitions.json`, the season's matches file and the match's events and lineups to `data/raw/`, keeping StatsBomb's folder layout. Files already on disk are not downloaded again. |
| `load --match <id>` | Bulk copies the match into staging, then moves it into the `core` tables in one transaction. A match whose files have not changed since its last successful load is skipped ([ADR 0004](docs/adr/0004-idempotent-load-strategy.md)). |
| `check-lookups` | Reports StatsBomb catalog ids that mean different things in different places ([ADR 0003](docs/adr/0003-lookup-tables.md)). |

## Data source & attribution

<!-- TODO: add the StatsBomb logo from the StatsBomb Media Pack, e.g. docs/img/statsbomb-logo.png -->

Data provided by [StatsBomb](https://statsbomb.com/) through its free [Open Data](https://github.com/statsbomb/open-data) repository.
The data is downloaded at runtime and is **not** redistributed in this repository.

## License

The code in this repository is licensed under the [MIT License](LICENSE). The StatsBomb data is subject to StatsBomb's own terms.
