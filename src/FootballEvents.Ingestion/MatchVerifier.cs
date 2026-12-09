using System.Collections.Concurrent;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace FootballEvents.Ingestion;

/// <summary>
/// The verify command: for every downloaded match, compares the number of events, passes and shots in its JSON
/// with the rows in core. The JSON side is counted straight from the parsed events, not through MatchMapper,
/// so a mapping bug cannot hide itself.
/// </summary>
internal sealed class MatchVerifier(string connectionString, StatsBombFiles files, int parallelism, ILogger<MatchVerifier> logger)
{
    // Enough to see the pattern of a problem without flooding the console.
    private const int MaxReportedDifferences = 50;

    /// <returns>True when every match matches.</returns>
    public async Task<bool> VerifyAsync(CancellationToken cancellationToken)
    {
        var matches = await files.ReadAllMatchesAsync(cancellationToken);
        var database = await ReadDatabaseCountsAsync(cancellationToken);

        var differences = new ConcurrentBag<string>();
        await Parallel.ForEachAsync(
            matches,
            new ParallelOptions { MaxDegreeOfParallelism = parallelism, CancellationToken = cancellationToken },
            async (match, token) =>
            {
                if (await files.ReadMatchFilesAsync(match.MatchId, token) is not { } input)
                {
                    differences.Add($"match {match.MatchId}: files not downloaded");
                    return;
                }

                var events = input.ParseEvents();
                var json = new MatchCounts(
                    match.MatchId, events.Count, events.Count(e => e.Pass is not null), events.Count(e => e.Shot is not null));

                if (!database.TryGetValue(match.MatchId, out var loaded))
                {
                    differences.Add($"match {match.MatchId}: not in the database");
                }
                else if (loaded != json)
                {
                    differences.Add(
                        $"match {match.MatchId}: JSON has {json.Events} events, {json.Passes} passes, {json.Shots} shots; " +
                        $"the database has {loaded.Events}, {loaded.Passes}, {loaded.Shots}");
                }
            });

        var totals = database.Values.Aggregate((Events: 0L, Passes: 0L, Shots: 0L), (sum, m) => (sum.Events + m.Events, sum.Passes + m.Passes, sum.Shots + m.Shots));
        logger.LogInformation(
            "Verified {Matches} downloaded matches against {Loaded} matches in the database ({Events:N0} events, {Passes:N0} passes, {Shots:N0} shots): {Differences} difference(s)",
            matches.Count,
            database.Count,
            totals.Events,
            totals.Passes,
            totals.Shots,
            differences.Count);

        foreach (var difference in differences.Order(StringComparer.Ordinal).Take(MaxReportedDifferences))
        {
            logger.LogError("{Difference}", difference);
        }

        return differences.IsEmpty;
    }

    private async Task<Dictionary<int, MatchCounts>> ReadDatabaseCountsAsync(CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);

        // One grouped count per table, then joined: a correlated COUNT per match would read the tables 1,265 times.
        var rows = await connection.QueryAsync<MatchCounts>(new CommandDefinition(
            """
            SELECT m.MatchId,
                   ISNULL(e.Events, 0) AS Events,
                   ISNULL(p.Passes, 0) AS Passes,
                   ISNULL(s.Shots, 0)  AS Shots
            FROM core.Match AS m
            LEFT JOIN (SELECT MatchId, COUNT(*) AS Events FROM core.Event GROUP BY MatchId) AS e ON e.MatchId = m.MatchId
            LEFT JOIN (SELECT MatchId, COUNT(*) AS Passes FROM core.Pass  GROUP BY MatchId) AS p ON p.MatchId = m.MatchId
            LEFT JOIN (SELECT MatchId, COUNT(*) AS Shots  FROM core.Shot  GROUP BY MatchId) AS s ON s.MatchId = m.MatchId;
            """,
            commandTimeout: 300,
            cancellationToken: cancellationToken));

        return rows.ToDictionary(r => r.MatchId);
    }
}

internal sealed record MatchCounts(int MatchId, int Events, int Passes, int Shots);
