using System.Diagnostics;
using FootballEvents.Domain.StatsBomb;
using Microsoft.Extensions.Logging;

namespace FootballEvents.Ingestion;

/// <summary>
/// Downloads StatsBomb open-data files into <see cref="StatsBombFiles"/>. A file that already exists
/// locally is never downloaded again, so the command can be re-run safely.
/// </summary>
internal sealed class StatsBombDownloader(HttpClient http, StatsBombFiles files, ILogger<StatsBombDownloader> logger)
{
    /// <summary>
    /// Downloads competitions.json, the season's matches file, and the match's events and lineups.
    /// </summary>
    /// <returns>False when the competition, season or match does not exist in StatsBomb's lists.</returns>
    public async Task<bool> DownloadMatchAsync(int competitionId, int seasonId, int matchId, CancellationToken cancellationToken)
    {
        // The two list files are checked first, so a wrong id gets a clear message instead of an HTTP 404.
        await DownloadAsync(StatsBombFiles.CompetitionsPath, cancellationToken);
        var competitions = await files.ReadJsonAsync<List<CompetitionDto>>(StatsBombFiles.CompetitionsPath, cancellationToken);
        if (!competitions.Exists(c => c.CompetitionId == competitionId && c.SeasonId == seasonId))
        {
            logger.LogError("competitions.json has no competition {CompetitionId} with season {SeasonId}", competitionId, seasonId);
            return false;
        }

        var matchesPath = StatsBombFiles.MatchesPath(competitionId, seasonId);
        await DownloadAsync(matchesPath, cancellationToken);
        var matches = await files.ReadJsonAsync<List<MatchDto>>(matchesPath, cancellationToken);
        if (!matches.Exists(m => m.MatchId == matchId))
        {
            logger.LogError("Match {MatchId} is not in {File}", matchId, matchesPath);
            return false;
        }

        await DownloadAsync(StatsBombFiles.EventsPath(matchId), cancellationToken);
        await DownloadAsync(StatsBombFiles.LineupsPath(matchId), cancellationToken);
        return true;
    }

    private async Task DownloadAsync(string relativePath, CancellationToken cancellationToken)
    {
        var localPath = files.GetFullPath(relativePath);
        if (File.Exists(localPath))
        {
            logger.LogInformation("Skipping {File}: already downloaded", relativePath);
            return;
        }

        var stopwatch = Stopwatch.StartNew();
        // GetDirectoryName only returns null for a root path, which a file path under data/raw never is.
        Directory.CreateDirectory(Path.GetDirectoryName(localPath)!);

        // Write to a temporary file and rename it at the end, so an interrupted download never leaves
        // a partial file that the next run would mistake for a complete one.
        var temporaryPath = localPath + ".part";
        using (var response = await http.GetAsync(
            new Uri(relativePath, UriKind.Relative), HttpCompletionOption.ResponseHeadersRead, cancellationToken))
        {
            response.EnsureSuccessStatusCode();
            await using var file = File.Create(temporaryPath);
            await response.Content.CopyToAsync(file, cancellationToken);
        }

        File.Move(temporaryPath, localPath, overwrite: true);

        logger.LogInformation(
            "Downloaded {File} ({SizeKb:N0} KB) in {ElapsedMs} ms",
            relativePath,
            new FileInfo(localPath).Length / 1024,
            stopwatch.ElapsedMilliseconds);
    }
}
