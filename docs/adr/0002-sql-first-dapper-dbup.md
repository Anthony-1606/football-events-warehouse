# 0002. SQL-first data access with Dapper and DbUp

- **Status:** Accepted
- **Date:** 2026-11-02

## Context

The core of this project is the database: schema design, bulk loading of millions of events, T-SQL analytics and index tuning measured with execution plans. The schema, the indexes and the queries must be written and reviewed as plain SQL, because that SQL is what gets benchmarked.

We need to choose how the .NET code talks to SQL Server, how schema changes are applied, and which test libraries to use.

## Decision

- **Data access:** `Microsoft.Data.SqlClient` + **Dapper** for queries, and `SqlBulkCopy` for bulk loads. Every query is hand-written SQL.
- **Migrations:** **DbUp** applies numbered `.sql` scripts from `db/migrations/` (`0001_schemas.sql`, ...) in order. The scripts are embedded in the Ingestion assembly and run by the `migrate` command. DbUp records applied scripts in `dbo.SchemaVersions`, and each script runs in its own transaction.
- **Tests:** xUnit (v3) with **FluentAssertions 7.x**. FluentAssertions 8.0 and later require a paid license for commercial use. 7.x is the last Apache-2.0 line and is pinned in `Directory.Packages.props`.

## Alternatives considered

- **EF Core (with EF migrations).** Productive for CRUD apps, but it generates the SQL and the schema. Here the SQL and the indexes are the product, so we want to own them directly. EF migrations are also C#-first, which hides the DDL we want to review.
- **Raw ADO.NET without Dapper.** No extra dependency, but a lot of repetitive mapping code for the API.
- **SSDT / DACPAC (state-based migrations).** Strong tooling on Windows, but weaker cross-platform CI support and less explicit control over the order of data and index changes.
- **Shouldly** or plain `Assert` instead of FluentAssertions. Both are free, but FluentAssertions was preferred for its readable assertions and wide industry use. Pinning 7.x avoids the license issue.

## Consequences

- Full control and visibility of every SQL statement, which makes tuning and benchmarking straightforward.
- More SQL to write and maintain by hand, and no compile-time checking of queries. Integration tests against a real SQL Server (Testcontainers) cover this gap.
- Migrations are forward-only: there are no automatic "down" scripts. Reversible experiments (for example, indexing stages) are written as explicit scripts.
- FluentAssertions stays on 7.x. Upgrading to 8.x would require a license review.
