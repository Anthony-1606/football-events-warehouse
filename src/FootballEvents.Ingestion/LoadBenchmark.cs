using System.Diagnostics;
using System.Globalization;
using Dapper;
using FootballEvents.Domain.StatsBomb;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace FootballEvents.Ingestion;

/// <summary>
/// The bench-load command: loads the same fixed sample of matches several times with one staging strategy,
/// each time into a freshly created database, and reports every run and the median (docs/performance.md).
/// </summary>
/// <remarks>
/// It works on its own database, the configured name plus "_Bench", which it drops and creates again for every
/// run, so the database of the real load is never touched.
/// </remarks>
internal sealed class LoadBenchmark(string connectionString, StatsBombFiles files, ILoggerFactory loggerFactory)
{
    private readonly ILogger _logger = loggerFactory.CreateLogger<LoadBenchmark>();

    public async Task<bool> RunAsync(string strategy, int matchCount, int runs, int parallelism, CancellationToken cancellationToken)
    {
        var stagingWriter = StagingWriters.Create(strategy)
            ?? throw new ArgumentException($"Unknown strategy '{strategy}'.", nameof(strategy));

        var sample = PickSample(await files.ReadAllMatchesAsync(cancellationToken), matchCount);
        if (sample.Count < matchCount)
        {
            _logger.LogError("Only {Count} matches are downloaded; the benchmark needs {Needed}", sample.Count, matchCount);
            return false;
        }

        // Read the sample once, so that every run finds the files in the operating system's cache
        // and the runs differ only by the work done in the database.
        foreach (var match in sample)
        {
            _ = await files.ReadMatchFilesAsync(match.MatchId, cancellationToken);
        }

        var benchConnectionString = new SqlConnectionStringBuilder(connectionString)
        {
            InitialCatalog = new SqlConnectionStringBuilder(connectionString).InitialCatalog + "_Bench",
        }.ConnectionString;

        // The loader logs one line per match; only its warnings and errors are wanted here.
        using var quietLoggers = LoggerFactory.Create(logging => logging.AddSimpleConsole().SetMinimumLevel(LogLevel.Warning));

        var times = new List<TimeSpan>();
        long factRows = 0;
        for (var run = 1; run <= runs; run++)
        {
            await RecreateDatabaseAsync(benchConnectionString, cancellationToken);

            var loader = new MatchLoader(benchConnectionString, files, stagingWriter, quietLoggers.CreateLogger<MatchLoader>());
            var summary = await loader.LoadAsync(sample, parallelism, force: false, cancellationToken);
            if (summary.Loaded != sample.Count)
            {
                _logger.LogError("Run {Run} loaded {Loaded} of {Count} matches; the benchmark is not valid", run, summary.Loaded, sample.Count);
                return false;
            }

            times.Add(summary.Elapsed);
            factRows = summary.FactRows;
            _logger.LogInformation(
                "Run {Run}/{Runs}: {Seconds:N1} s, {DeadlockRetries} deadlock retries", run, runs, summary.Elapsed.TotalSeconds, summary.DeadlockRetries);
        }

        var median = times.Order().ElementAt(times.Count / 2);
        _logger.LogInformation(
            "{Strategy}, {Matches} matches, parallelism {Parallelism}: median {Seconds:N1} s ({RowsPerSecond:N0} fact rows/s, {Rows:N0} rows per run)",
            strategy,
            sample.Count,
            parallelism,
            median.TotalSeconds,
            factRows / median.TotalSeconds,
            factRows);

        // Ready to paste into the table of docs/performance.md.
        var invariant = CultureInfo.InvariantCulture;
        Console.WriteLine(
            $"| {strategy} | {parallelism} | {string.Join(" / ", times.Select(t => t.TotalSeconds.ToString("N1", invariant)))} | " +
            $"**{median.TotalSeconds.ToString("N1", invariant)} s** | {(factRows / median.TotalSeconds).ToString("N0", invariant)} |");
        return true;
    }

    /// <summary>
    /// Matches evenly spread over the sorted match ids: the same sample on every machine that downloaded the same
    /// scope, and a mix of competitions and seasons rather than the first matches of one season.
    /// </summary>
    private static List<MatchDto> PickSample(List<MatchDto> matches, int count)
    {
        var ordered = matches.OrderBy(m => m.MatchId).ToList();
        if (ordered.Count <= count)
        {
            return ordered;
        }

        var step = (double)ordered.Count / count;
        return [.. Enumerable.Range(0, count).Select(i => ordered[(int)(i * step)])];
    }

    private async Task RecreateDatabaseAsync(string benchConnectionString, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        var database = new SqlConnectionStringBuilder(benchConnectionString).InitialCatalog;
        var master = new SqlConnectionStringBuilder(benchConnectionString) { InitialCatalog = "master" }.ConnectionString;

        await using (var connection = new SqlConnection(master))
        {
            await connection.OpenAsync(cancellationToken);

            // ROLLBACK IMMEDIATE closes the pooled connections left by the previous run. QUOTENAME guards the name.
            await connection.ExecuteAsync(new CommandDefinition(
                """
                IF DB_ID(@Database) IS NOT NULL
                BEGIN
                    DECLARE @Sql nvarchar(max) =
                        N'ALTER DATABASE ' + QUOTENAME(@Database) + N' SET SINGLE_USER WITH ROLLBACK IMMEDIATE; ' +
                        N'DROP DATABASE ' + QUOTENAME(@Database) + N';';
                    EXEC (@Sql);
                END;
                """,
                new { Database = database },
                cancellationToken: cancellationToken));
        }

        // The pool still holds connections to the dropped database; they would fail on first use.
        SqlConnection.ClearAllPools();

        var migrator = new DatabaseMigrator(benchConnectionString, loggerFactory.CreateLogger<DatabaseMigrator>());
        if (!migrator.Run())
        {
            throw new InvalidOperationException($"Could not create the benchmark database {database}.");
        }

        _logger.LogInformation("Recreated {Database} in {ElapsedMs} ms (not part of the timing)", database, stopwatch.ElapsedMilliseconds);
    }
}
