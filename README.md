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

## Data source & attribution

<!-- TODO: add the StatsBomb logo from the StatsBomb Media Pack, e.g. docs/img/statsbomb-logo.png -->

Data provided by [StatsBomb](https://statsbomb.com/) through its free [Open Data](https://github.com/statsbomb/open-data) repository.
The data is downloaded at runtime and is **not** redistributed in this repository.

## License

The code in this repository is licensed under the [MIT License](LICENSE). The StatsBomb data is subject to StatsBomb's own terms.
