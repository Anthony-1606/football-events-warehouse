using System.Globalization;
using FootballEvents.Domain;
using FootballEvents.Ingestion;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

// Run from the repo root so the .env file shared with docker compose is found.
DotEnv.Load(Path.Combine(Directory.GetCurrentDirectory(), ".env"));

var configuration = new ConfigurationBuilder()
    .SetBasePath(AppContext.BaseDirectory)
    .AddJsonFile("appsettings.json", optional: false)
    .AddEnvironmentVariables()
    .Build();

using var loggerFactory = LoggerFactory.Create(logging => logging
    .AddConfiguration(configuration.GetSection("Logging"))
    .AddSimpleConsole(options =>
    {
        options.SingleLine = true;
        options.TimestampFormat = "HH:mm:ss ";
    }));

var logger = loggerFactory.CreateLogger("FootballEvents.Ingestion");

// Ctrl+C cancels the running command cleanly instead of killing the process in the middle of a write.
using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cancellation.Cancel();
};

var files = new StatsBombFiles(GetRequiredSetting("StatsBomb:DataDirectory"));

try
{
    return args.FirstOrDefault() switch
    {
        "migrate" => Migrate(),
        "download" => await DownloadAsync(cancellation.Token),
        "load" => await LoadAsync(cancellation.Token),
        "verify" => await VerifyAsync(cancellation.Token),
        "check-lookups" => await LookupCheck.RunAsync(files, cancellation.Token),
        "bench-load" => await BenchLoadAsync(cancellation.Token),
        _ => PrintUsage(),
    };
}
catch (OperationCanceledException)
{
    logger.LogWarning("Cancelled");
    return 1;
}

int Migrate()
{
    if (GetConnectionString() is not { } connectionString)
    {
        return 1;
    }

    var migrator = new DatabaseMigrator(connectionString, loggerFactory.CreateLogger<DatabaseMigrator>());
    return migrator.Run() ? 0 : 1;
}

async Task<int> DownloadAsync(CancellationToken cancellationToken)
{
    // --competition (and optionally --season) replaces the configured scope, e.g. with the one-match 2008/2009 final.
    List<ScopeEntry> scope = CommandArgs.GetInt(args, "--competition") is { } competitionId
        ? [new ScopeEntry(competitionId, CommandArgs.GetInt(args, "--season"))]
        : ReadScope();

    using var http = new HttpClient { BaseAddress = new Uri(GetRequiredSetting("StatsBomb:BaseUrl")) };
    var downloader = new StatsBombDownloader(
        http, files, GetPositiveIntSetting("StatsBomb:DownloadParallelism"), loggerFactory.CreateLogger<StatsBombDownloader>());
    return await downloader.DownloadAsync(scope, cancellationToken) ? 0 : 1;
}

async Task<int> LoadAsync(CancellationToken cancellationToken)
{
    if (GetConnectionString() is not { } connectionString)
    {
        return 1;
    }

    // Every downloaded match, or only the one given with --match.
    var matches = await files.ReadAllMatchesAsync(cancellationToken);
    if (CommandArgs.GetInt(args, "--match") is { } matchId)
    {
        matches = matches.FindAll(m => m.MatchId == matchId);
        if (matches.Count == 0)
        {
            logger.LogError("Match {MatchId} is not in any downloaded matches file. Run the download command first.", matchId);
            return 1;
        }
    }

    var parallelism = CommandArgs.GetInt(args, "--parallelism") ?? GetPositiveIntSetting("Load:Parallelism");
    var loader = new MatchLoader(connectionString, files, new BulkCopyStagingWriter(), loggerFactory.CreateLogger<MatchLoader>());
    var summary = await loader.LoadAsync(matches, parallelism, force: args.Contains("--force"), cancellationToken);
    return summary.Failed == 0 ? 0 : 1;
}

async Task<int> VerifyAsync(CancellationToken cancellationToken)
{
    if (GetConnectionString() is not { } connectionString)
    {
        return 1;
    }

    var verifier = new MatchVerifier(
        connectionString, files, GetPositiveIntSetting("Load:Parallelism"), loggerFactory.CreateLogger<MatchVerifier>());
    return await verifier.VerifyAsync(cancellationToken) ? 0 : 1;
}

async Task<int> BenchLoadAsync(CancellationToken cancellationToken)
{
    var strategy = CommandArgs.GetString(args, "--strategy");
    if (strategy is null || !StagingWriters.Names.Contains(strategy))
    {
        return PrintUsage();
    }

    if (GetConnectionString() is not { } connectionString)
    {
        return 1;
    }

    var benchmark = new LoadBenchmark(connectionString, files, loggerFactory);
    var succeeded = await benchmark.RunAsync(
        strategy,
        matchCount: CommandArgs.GetInt(args, "--matches") ?? 50,
        runs: CommandArgs.GetInt(args, "--runs") ?? 3,
        // One match at a time by default, so the strategies are compared on the transport alone.
        parallelism: CommandArgs.GetInt(args, "--parallelism") ?? 1,
        cancellationToken);
    return succeeded ? 0 : 1;
}

List<ScopeEntry> ReadScope() =>
[
    .. configuration.GetSection("StatsBomb:Scope").GetChildren().Select(entry => new ScopeEntry(
        int.Parse(
            entry["CompetitionId"] ?? throw new InvalidOperationException("A StatsBomb:Scope entry has no CompetitionId."),
            CultureInfo.InvariantCulture),
        entry["SeasonId"] is { } seasonId ? int.Parse(seasonId, CultureInfo.InvariantCulture) : null)),
];

string? GetConnectionString()
{
    var connectionString = configuration.GetConnectionString("Warehouse");
    if (string.IsNullOrWhiteSpace(connectionString))
    {
        logger.LogError("Connection string 'Warehouse' is missing. Set ConnectionStrings__Warehouse in .env.");
        return null;
    }

    return connectionString;
}

string GetRequiredSetting(string key) =>
    configuration[key] is { Length: > 0 } value
        ? value
        : throw new InvalidOperationException($"Setting '{key}' is missing from appsettings.json.");

int GetPositiveIntSetting(string key) =>
    int.TryParse(configuration[key], NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value > 0
        ? value
        : throw new InvalidOperationException($"Setting '{key}' must be a positive integer.");

static int PrintUsage()
{
    Console.Error.WriteLine("""
        Usage: dotnet run --project src/FootballEvents.Ingestion -- <command> [options]

        Commands:
          migrate
              Create the database if needed and apply pending migrations.
          download [--competition <id> [--season <id>]]
              Download the scope configured in appsettings.json (StatsBomb:Scope) to data/raw, or only the given
              competition (all its seasons, or one). Files already on disk are skipped.
          load [--match <id>] [--parallelism <n>] [--force]
              Load every downloaded match, or one. Matches whose files are unchanged since their last successful
              load are skipped, unless --force is given (use it after a migration that changes the fact tables).
              Default parallelism: Load:Parallelism in appsettings.json.
          verify
              Compare the events, passes and shots of every downloaded match with the database.
          check-lookups
              Report StatsBomb catalog ids that have different names in different places (ADR 0003).
          bench-load --strategy rowbyrow|tvp|bulkcopy [--matches <n>] [--runs <n>] [--parallelism <n>]
              Load a fixed sample of matches (default 50) several times (default 3) into a fresh database
              (the configured one + "_Bench") and report the median time. Default parallelism: 1.
        """);
    return 1;
}
