using System.Collections.Concurrent;
using System.Data;
using System.Diagnostics;
using Dapper;
using FootballEvents.Domain.Rows;
using FootballEvents.Domain.StatsBomb;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace FootballEvents.Ingestion;

/// <summary>
/// Loads downloaded matches in two steps (ADR 0006):
/// 1. a pre-pass reads every match, skips the ones whose files have not changed since their last successful load
///    (ADR 0004), and merges the dimensions of all the others at once (etl.LoadDimensions);
/// 2. the facts of those matches are loaded in parallel, each match in its own transaction (etl.LoadMatchFacts).
/// </summary>
internal sealed class MatchLoader(
    string connectionString, StatsBombFiles files, IStagingWriter stagingWriter, ILogger<MatchLoader> logger)
{
    // Matches etl.LoadLog.ErrorMessage nvarchar(2000).
    private const int MaxErrorMessageLength = 2000;

    // SQL Server rolls back the whole transaction of a deadlock victim, so the match can be loaded again as is.
    private const int DeadlockErrorNumber = 1205;
    private const int MaxFactAttempts = 3;

    private int _deadlockRetries;

    /// <param name="matches">The matches to load, from the downloaded matches files.</param>
    /// <param name="parallelism">How many matches are read, and later loaded, at the same time.</param>
    /// <param name="force">
    /// Reload every match, even when its files are unchanged. Needed after a change to the model itself, such as
    /// a new fact table, because the file hashes cannot see it.
    /// </param>
    /// <param name="cancellationToken">Stops the load; matches already committed stay loaded.</param>
    public async Task<LoadSummary> LoadAsync(IReadOnlyList<MatchDto> matches, int parallelism, bool force, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        var deadlockRetriesBefore = Volatile.Read(ref _deadlockRetries);
        var lastHashes = force ? [] : await ReadLastSuccessfulHashesAsync(cancellationToken);
        var skipped = 0;
        var failed = 0;

        // 1a. Pre-pass. Parsing is the slow part, so it runs in parallel; only the small dimension rows are kept.
        var changed = new ConcurrentBag<DimensionRows>();
        await Parallel.ForEachAsync(matches, Options(parallelism, cancellationToken), async (match, token) =>
        {
            if (await files.ReadMatchFilesAsync(match.MatchId, token) is not { } input)
            {
                logger.LogError("Files of match {MatchId} are missing in {Directory}. Run the download command first.", match.MatchId, files.RootDirectory);
                Interlocked.Increment(ref failed);
                return;
            }

            var sha256 = input.ComputeSha256();
            if (lastHashes.TryGetValue(match.MatchId, out var lastSha256) && lastSha256.AsSpan().SequenceEqual(sha256))
            {
                Interlocked.Increment(ref skipped);
                return;
            }

            try
            {
                changed.Add(MatchMapper.MapDimensions(match, input.ParseEvents(), input.ParseLineups()));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Reading match {MatchId} failed", match.MatchId);
                await RecordFailureAsync(match.MatchId, sha256, stopwatch.ElapsedMilliseconds, ex.Message);
                Interlocked.Increment(ref failed);
            }
        });

        var prePassElapsed = stopwatch.Elapsed;
        if (changed.IsEmpty)
        {
            logger.LogInformation("Nothing to load: {Skipped} match(es) unchanged since their last successful load, {Failed} failed", skipped, failed);
            return new LoadSummary(0, skipped, failed, 0, 0, stopwatch.Elapsed);
        }

        // 1b. Every dimension row at once, in one session and one transaction. If this fails, no facts are loaded.
        var toLoad = changed.Select(d => d.Match.MatchId).Order().ToList();
        try
        {
            await LoadDimensionsAsync([.. changed], cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Loading the dimensions of {Count} match(es) failed; no facts were loaded", toLoad.Count);
            return new LoadSummary(0, skipped, failed + toLoad.Count, 0, 0, stopwatch.Elapsed);
        }

        var dimensionsElapsed = stopwatch.Elapsed - prePassElapsed;

        // 2. Facts. Each match only writes its own rows and only reads dimensions, so loads do not block each other.
        var loaded = 0;
        long factRows = 0;
        await Parallel.ForEachAsync(toLoad, Options(parallelism, cancellationToken), async (matchId, token) =>
        {
            if (await LoadFactsAsync(matchId, token) is { } rows)
            {
                Interlocked.Increment(ref loaded);
                Interlocked.Add(ref factRows, rows);
            }
            else
            {
                Interlocked.Increment(ref failed);
            }
        });

        var deadlockRetries = Volatile.Read(ref _deadlockRetries) - deadlockRetriesBefore;
        logger.LogInformation(
            "Load finished in {Elapsed:mm\\:ss\\.f}: {Loaded} loaded, {Skipped} unchanged, {Failed} failed, {Rows:N0} fact rows, " +
            "{DeadlockRetries} deadlock retries (pre-pass {PrePass:mm\\:ss\\.f}, dimensions {Dimensions:mm\\:ss\\.f}, " +
            "facts {Facts:mm\\:ss\\.f} with {Parallelism} in parallel)",
            stopwatch.Elapsed,
            loaded,
            skipped,
            failed,
            factRows,
            deadlockRetries,
            prePassElapsed,
            dimensionsElapsed,
            stopwatch.Elapsed - prePassElapsed - dimensionsElapsed,
            parallelism);

        return new LoadSummary(loaded, skipped, failed, factRows, deadlockRetries, stopwatch.Elapsed);
    }

    private async Task<Dictionary<int, byte[]>> ReadLastSuccessfulHashesAsync(CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        var rows = await connection.QueryAsync<(int MatchId, byte[] FileSha256)>(new CommandDefinition(
            """
            SELECT MatchId, FileSha256
            FROM
            (
                SELECT MatchId, FileSha256, ROW_NUMBER() OVER (PARTITION BY MatchId ORDER BY LoadId DESC) AS Recency
                FROM etl.LoadLog
                WHERE Status = 'Succeeded'
            ) AS l
            WHERE Recency = 1;
            """,
            cancellationToken: cancellationToken));

        return rows.ToDictionary(r => r.MatchId, r => r.FileSha256);
    }

    private async Task LoadDimensionsAsync(IReadOnlyList<DimensionRows> matches, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        await using var connection = await OpenAsync(cancellationToken);

        // Rows a failed earlier run left behind would be merged again, so start from an empty staging area.
        await connection.ExecuteAsync(new CommandDefinition(
            "etl.ClearStagedDimensions", commandType: CommandType.StoredProcedure, cancellationToken: cancellationToken));
        await stagingWriter.WriteAsync(connection, StagingTables.ForDimensions(matches), cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            "etl.LoadDimensions",
            commandType: CommandType.StoredProcedure,
            // A first load merges every staged row of all 1,265 matches in one go, more than the default 30 s allows for.
            commandTimeout: 600,
            cancellationToken: cancellationToken));

        logger.LogInformation(
            "Loaded the dimensions of {Count} match(es): {Players:N0} player rows and {Lookups:N0} catalog rows staged, in {ElapsedMs} ms",
            matches.Count,
            matches.Sum(m => m.Players.Count),
            matches.Sum(m => m.Lookups.Count),
            stopwatch.ElapsedMilliseconds);
    }

    /// <returns>The number of fact rows loaded, or null when the load failed (it is logged and recorded).</returns>
    private async Task<long?> LoadFactsAsync(int matchId, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();

        // Read again rather than kept from the pre-pass: holding 1,265 parsed matches in memory would take gigabytes.
        if (await files.ReadMatchFilesAsync(matchId, cancellationToken) is not { } input)
        {
            logger.LogError("Files of match {MatchId} disappeared after the pre-pass", matchId);
            return null;
        }

        var sha256 = input.ComputeSha256();
        try
        {
            var facts = MatchMapper.MapFacts(matchId, input.ParseEvents(), input.ParseLineups());
            var tables = StagingTables.ForFacts(facts);

            LoadCounts counts;
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    counts = await StageAndLoadFactsAsync(matchId, tables, sha256, stopwatch, cancellationToken);
                    break;
                }
                catch (SqlException ex) when (ex.Number == DeadlockErrorNumber && attempt < MaxFactAttempts)
                {
                    Interlocked.Increment(ref _deadlockRetries);
                    logger.LogWarning(
                        "Match {MatchId} was chosen as a deadlock victim; loading it again (attempt {Attempt} of {MaxAttempts})",
                        matchId,
                        attempt + 1,
                        MaxFactAttempts);

                    // A random pause, so that the two loads that collided do not start over in step.
                    await Task.Delay(TimeSpan.FromMilliseconds(Random.Shared.Next(50, 250) * attempt), cancellationToken);
                }
            }

            logger.LogInformation(
                "Loaded match {MatchId}: {EventRows} events, {PassRows} passes, {ShotRows} shots, {Rows:N0} rows in all, in {ElapsedMs} ms",
                matchId,
                counts.EventRows,
                counts.PassRows,
                counts.ShotRows,
                facts.RowCount,
                stopwatch.ElapsedMilliseconds);
            return facts.RowCount;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // etl.LoadMatchFacts has already rolled back its transaction, so core still holds the previous version
            // of the match (if any). The failure is recorded, and the other matches go on loading.
            logger.LogError(ex, "Loading match {MatchId} failed", matchId);
            await RecordFailureAsync(matchId, sha256, stopwatch.ElapsedMilliseconds, ex.Message);
            return null;
        }
    }

    private async Task<LoadCounts> StageAndLoadFactsAsync(
        int matchId, IReadOnlyList<DataTable> tables, byte[] sha256, Stopwatch stopwatch, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);

        // Rows left behind by an earlier failed run, or attempt, would be loaded twice: start from an empty staging area.
        await connection.ExecuteAsync(new CommandDefinition(
            "etl.ClearStagedMatch",
            new { MatchId = matchId },
            commandType: CommandType.StoredProcedure,
            cancellationToken: cancellationToken));
        await stagingWriter.WriteAsync(connection, tables, cancellationToken);

        return await connection.QuerySingleAsync<LoadCounts>(new CommandDefinition(
            "etl.LoadMatchFacts",
            new { MatchId = matchId, FileSha256 = sha256, ClientElapsedMs = (int)stopwatch.ElapsedMilliseconds },
            commandType: CommandType.StoredProcedure,
            cancellationToken: cancellationToken));
    }

    // A new connection, because the one that failed may be broken (for example after a network error).
    private async Task RecordFailureAsync(int matchId, byte[] fileSha256, long elapsedMs, string errorMessage)
    {
        await using var connection = await OpenAsync(CancellationToken.None);
        await connection.ExecuteAsync(
            """
            INSERT INTO etl.LoadLog (MatchId, FileSha256, Status, LoadedAtUtc, DurationMs, ErrorMessage)
            VALUES (@MatchId, @FileSha256, 'Failed', SYSUTCDATETIME(), @DurationMs, @ErrorMessage);
            """,
            new
            {
                MatchId = matchId,
                FileSha256 = fileSha256,
                DurationMs = (int)elapsedMs,
                ErrorMessage = errorMessage.Length > MaxErrorMessageLength ? errorMessage[..MaxErrorMessageLength] : errorMessage,
            });
    }

    private async Task<SqlConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        return connection;
    }

    private static ParallelOptions Options(int parallelism, CancellationToken cancellationToken) =>
        new() { MaxDegreeOfParallelism = parallelism, CancellationToken = cancellationToken };
}

/// <summary>
/// The single row returned by etl.LoadMatchFacts.
/// </summary>
internal sealed record LoadCounts(int EventRows, int PassRows, int ShotRows);

internal sealed record LoadSummary(int Loaded, int Skipped, int Failed, long FactRows, int DeadlockRetries, TimeSpan Elapsed);
