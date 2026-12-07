using System.Data;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Dapper;
using FootballEvents.Domain.Rows;
using FootballEvents.Domain.StatsBomb;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace FootballEvents.Ingestion;

/// <summary>
/// Loads one downloaded match: JSON -> rows -> stg (SqlBulkCopy) -> core (etl.LoadMatch).
/// A match whose files have not changed since its last successful load is skipped (ADR 0004).
/// </summary>
internal sealed class MatchLoader(string connectionString, StatsBombFiles files, ILogger<MatchLoader> logger)
{
    // Matches etl.LoadLog.ErrorMessage nvarchar(2000).
    private const int MaxErrorMessageLength = 2000;

    public async Task<bool> LoadAsync(int matchId, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        var eventsPath = StatsBombFiles.EventsPath(matchId);
        var lineupsPath = StatsBombFiles.LineupsPath(matchId);

        if (!files.Exists(eventsPath) || !files.Exists(lineupsPath))
        {
            logger.LogError(
                "Files of match {MatchId} are missing in {Directory}. Run the download command first.",
                matchId,
                files.RootDirectory);
            return false;
        }

        // The files are read once: the same bytes are hashed and then parsed.
        var eventsJson = await files.ReadBytesAsync(eventsPath, cancellationToken);
        var lineupsJson = await files.ReadBytesAsync(lineupsPath, cancellationToken);
        var fileSha256 = ComputeSha256(eventsJson, lineupsJson);

        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);

        if (await IsAlreadyLoadedAsync(connection, matchId, fileSha256, cancellationToken))
        {
            logger.LogInformation("Skipping match {MatchId}: files unchanged since the last successful load", matchId);
            return true;
        }

        try
        {
            var match = await FindMatchAsync(matchId, cancellationToken);
            var events = Deserialize<List<EventDto>>(eventsJson, eventsPath);
            var lineups = Deserialize<List<LineupTeamDto>>(lineupsJson, lineupsPath);
            var rows = MatchMapper.Map(match, events, lineups);

            await MatchStaging.WriteAsync(connection, rows, cancellationToken);

            var counts = await connection.QuerySingleAsync<LoadCounts>(new CommandDefinition(
                "etl.LoadMatch",
                new { MatchId = matchId, FileSha256 = fileSha256, ClientElapsedMs = (int)stopwatch.ElapsedMilliseconds },
                commandType: CommandType.StoredProcedure,
                cancellationToken: cancellationToken));

            logger.LogInformation(
                "Loaded match {MatchId}: {EventRows} events, {PassRows} passes, {ShotRows} shots in {ElapsedMs} ms",
                matchId,
                counts.EventRows,
                counts.PassRows,
                counts.ShotRows,
                stopwatch.ElapsedMilliseconds);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Any failure is logged and recorded, then reported to the caller; etl.LoadMatch has already
            // rolled back its transaction, so core still holds the previous version of the match (if any).
            logger.LogError(ex, "Loading match {MatchId} failed", matchId);
            await RecordFailureAsync(connection, matchId, fileSha256, stopwatch.ElapsedMilliseconds, ex.Message);
            return false;
        }
    }

    private static byte[] ComputeSha256(byte[] eventsJson, byte[] lineupsJson)
    {
        // One fingerprint for both per-match files: a change in either one triggers a reload.
        using var sha256 = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        sha256.AppendData(eventsJson);
        sha256.AppendData(lineupsJson);
        return sha256.GetHashAndReset();
    }

    private static async Task<bool> IsAlreadyLoadedAsync(
        SqlConnection connection, int matchId, byte[] fileSha256, CancellationToken cancellationToken)
    {
        var lastHash = await connection.QuerySingleOrDefaultAsync<byte[]?>(new CommandDefinition(
            """
            SELECT TOP (1) FileSha256
            FROM etl.LoadLog
            WHERE MatchId = @MatchId AND Status = 'Succeeded'
            ORDER BY LoadId DESC;
            """,
            new { MatchId = matchId },
            cancellationToken: cancellationToken));

        return lastHash is not null && lastHash.AsSpan().SequenceEqual(fileSha256);
    }

    private async Task<MatchDto> FindMatchAsync(int matchId, CancellationToken cancellationToken)
    {
        // The match row lives in its season's file, and only the match id is known here,
        // so look through the season files that have been downloaded.
        foreach (var path in files.ListJsonFiles("matches"))
        {
            var matches = await files.ReadJsonAsync<List<MatchDto>>(path, cancellationToken);
            if (matches.Find(m => m.MatchId == matchId) is { } match)
            {
                return match;
            }
        }

        throw new InvalidOperationException(
            $"Match {matchId} is not in any downloaded matches file. Run the download command first.");
    }

    private static T Deserialize<T>(byte[] json, string relativePath) =>
        JsonSerializer.Deserialize<T>(json, StatsBombJson.Options)
            ?? throw new InvalidDataException($"'{relativePath}' contains only JSON null.");

    private static async Task RecordFailureAsync(
        SqlConnection connection, int matchId, byte[] fileSha256, long elapsedMs, string errorMessage)
    {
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
}

/// <summary>
/// The single row returned by etl.LoadMatch.
/// </summary>
internal sealed record LoadCounts(int EventRows, int PassRows, int ShotRows);
