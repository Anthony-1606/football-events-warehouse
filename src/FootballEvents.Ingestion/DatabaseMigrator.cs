using System.Diagnostics;
using DbUp;
using DbUp.Engine.Output;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace FootballEvents.Ingestion;

/// <summary>
/// Creates the database if it does not exist and applies pending scripts from db/migrations.
/// DbUp records applied scripts in dbo.SchemaVersions, so running it again only applies new scripts.
/// </summary>
internal sealed class DatabaseMigrator(string connectionString, ILogger<DatabaseMigrator> logger)
{
    // Matches the LogicalName given to the embedded .sql files in the csproj.
    private const string ScriptPrefix = "Migrations.";

    // DbUp has no async API, so this runs synchronously; it is a one-off startup task.
    public bool Run()
    {
        var target = new SqlConnectionStringBuilder(connectionString);
        logger.LogInformation("Migrating database {Database} on {Server}", target.InitialCatalog, target.DataSource);
        var stopwatch = Stopwatch.StartNew();

        EnsureDatabase.For.SqlDatabase(connectionString, new MicrosoftUpgradeLog(logger));

        var upgrader = DeployChanges.To
            .SqlDatabase(connectionString)
            .WithScriptsEmbeddedInAssembly(
                typeof(DatabaseMigrator).Assembly,
                name => name.StartsWith(ScriptPrefix, StringComparison.Ordinal))
            // A failing script rolls back on its own and leaves earlier scripts applied.
            .WithTransactionPerScript()
            .LogTo(logger)
            .Build();

        var result = upgrader.PerformUpgrade();
        if (!result.Successful)
        {
            logger.LogError(result.Error, "Migration failed in script {Script}", result.ErrorScript?.Name);
            return false;
        }

        logger.LogInformation(
            "Database is up to date: {Applied} script(s) applied in {ElapsedMs} ms",
            result.Scripts.Count(),
            stopwatch.ElapsedMilliseconds);
        return true;
    }
}
