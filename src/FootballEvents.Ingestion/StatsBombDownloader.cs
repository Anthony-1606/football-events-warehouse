using System.Collections.Concurrent;
using System.Diagnostics;
using FootballEvents.Domain;
using FootballEvents.Domain.StatsBomb;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Logging;
using Polly;

namespace FootballEvents.Ingestion;

/// <summary>
/// Downloads the StatsBomb files of a scope into <see cref="StatsBombFiles"/>: competitions.json, the matches file
/// of every selected season, and the events and lineups of every match. A file that already exists locally is never
/// downloaded again, so an interrupted run resumes where it stopped.
/// </summary>
internal sealed class StatsBombDownloader
{
    private readonly HttpClient _http;
    private readonly StatsBombFiles _files;
    private readonly int _parallelism;
    private readonly ILogger<StatsBombDownloader> _logger;
    private readonly ResiliencePipeline<HttpResponseMessage> _retry;

    // Totals for the final summary. Several downloads run at once, so they are updated with Interlocked.
    private int _downloadedFiles;
    private int _skippedFiles;
    private long _downloadedBytes;
    private readonly ConcurrentQueue<string> _failedFiles = new();

    public StatsBombDownloader(HttpClient http, StatsBombFiles files, int parallelism, ILogger<StatsBombDownloader> logger)
    {
        _http = http;
        _files = files;
        _parallelism = parallelism;
        _logger = logger;

        // HttpRetryStrategyOptions already knows which HTTP failures are transient (connection errors, timeouts,
        // 408, 429 and 5xx) and honors the Retry-After header; only the backoff is set here.
        _retry = new ResiliencePipelineBuilder<HttpResponseMessage>()
            .AddRetry(new HttpRetryStrategyOptions
            {
                MaxRetryAttempts = 4,
                BackoffType = DelayBackoffType.Exponential, // about 1 s, 2 s, 4 s, 8 s
                Delay = TimeSpan.FromSeconds(1),
                UseJitter = true,                           // parallel downloads do not retry in lockstep
                OnRetry = args =>
                {
                    _logger.LogWarning(
                        "Retry {Attempt} in {DelayMs} ms after {Reason}",
                        args.AttemptNumber + 1,
                        (int)args.RetryDelay.TotalMilliseconds,
                        args.Outcome.Exception?.Message ?? $"HTTP {(int)args.Outcome.Result!.StatusCode}");
                    return default;
                },
            })
            // Inside the retry, so each attempt gets its own 60 seconds.
            .AddTimeout(TimeSpan.FromSeconds(60))
            .Build();
    }

    /// <returns>False when any file could not be downloaded; the others are kept.</returns>
    public async Task<bool> DownloadAsync(IReadOnlyList<ScopeEntry> scope, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();

        await DownloadAllAsync([StatsBombFiles.CompetitionsPath], cancellationToken);
        if (!_files.Exists(StatsBombFiles.CompetitionsPath))
        {
            return false;
        }

        var competitions = await _files.ReadJsonAsync<List<CompetitionDto>>(StatsBombFiles.CompetitionsPath, cancellationToken);
        var seasons = DownloadScope.Resolve(competitions, scope);
        var matchesPaths = seasons.Select(s => StatsBombFiles.MatchesPath(s.CompetitionId, s.SeasonId)).ToList();
        await DownloadAllAsync(matchesPaths, cancellationToken);

        var matchIds = new List<int>();
        foreach (var path in matchesPaths.Where(_files.Exists))
        {
            var matches = await _files.ReadJsonAsync<List<MatchDto>>(path, cancellationToken);
            matchIds.AddRange(matches.Select(m => m.MatchId));
        }

        await DownloadAllAsync(
            matchIds.SelectMany(id => new[] { StatsBombFiles.EventsPath(id), StatsBombFiles.LineupsPath(id) }),
            cancellationToken);

        _logger.LogInformation(
            "Download finished in {Elapsed:mm\\:ss}: {Matches} matches in {Seasons} seasons; {Downloaded} files downloaded " +
            "({Megabytes:N1} MB), {Skipped} already on disk, {Failed} failed",
            stopwatch.Elapsed,
            matchIds.Count,
            seasons.Count,
            _downloadedFiles,
            _downloadedBytes / 1024.0 / 1024.0,
            _skippedFiles,
            _failedFiles.Count);

        foreach (var file in _failedFiles)
        {
            _logger.LogError("Not downloaded: {File}. Run the command again to retry it.", file);
        }

        return _failedFiles.IsEmpty;
    }

    private async Task DownloadAllAsync(IEnumerable<string> relativePaths, CancellationToken cancellationToken)
    {
        var paths = relativePaths.ToList();
        var finished = 0;

        await Parallel.ForEachAsync(
            paths,
            new ParallelOptions { MaxDegreeOfParallelism = _parallelism, CancellationToken = cancellationToken },
            async (relativePath, token) =>
            {
                try
                {
                    await DownloadFileAsync(relativePath, token);
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !token.IsCancellationRequested)
                {
                    // One bad file must not stop the other downloads: it is reported in the summary instead.
                    _logger.LogError("Downloading {File} failed: {Error}", relativePath, ex.Message);
                    _failedFiles.Enqueue(relativePath);
                }

                var count = Interlocked.Increment(ref finished);
                if (count % 250 == 0)
                {
                    _logger.LogInformation("{Finished}/{Total} files checked", count, paths.Count);
                }
            });
    }

    private async Task DownloadFileAsync(string relativePath, CancellationToken cancellationToken)
    {
        var localPath = _files.GetFullPath(relativePath);
        if (File.Exists(localPath))
        {
            Interlocked.Increment(ref _skippedFiles);
            return;
        }

        // ResponseContentRead buffers the whole body inside the retried call, so a connection that drops in the
        // middle of a file is retried too, not only one that fails before the headers arrive.
        using var response = await _retry.ExecuteAsync(
            async token => await _http.GetAsync(new Uri(relativePath, UriKind.Relative), HttpCompletionOption.ResponseContentRead, token),
            cancellationToken);
        response.EnsureSuccessStatusCode();
        var content = await response.Content.ReadAsByteArrayAsync(cancellationToken);

        // GetDirectoryName only returns null for a root path, which a file path under data/raw never is.
        Directory.CreateDirectory(Path.GetDirectoryName(localPath)!);

        // Write to a temporary file and rename it at the end, so an interrupted run never leaves
        // a partial file that the next run would mistake for a complete one.
        var temporaryPath = localPath + ".part";
        await File.WriteAllBytesAsync(temporaryPath, content, cancellationToken);
        File.Move(temporaryPath, localPath, overwrite: true);

        Interlocked.Increment(ref _downloadedFiles);
        Interlocked.Add(ref _downloadedBytes, content.Length);
        _logger.LogDebug("Downloaded {File} ({SizeKb:N0} KB)", relativePath, content.Length / 1024);
    }
}
