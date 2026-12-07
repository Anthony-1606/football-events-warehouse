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
        "check-lookups" => await LookupCheck.RunAsync(files, cancellation.Token),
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
    var competitionId = CommandArgs.GetInt(args, "--competition");
    var seasonId = CommandArgs.GetInt(args, "--season");
    var matchId = CommandArgs.GetInt(args, "--match");
    if (competitionId is null || seasonId is null || matchId is null)
    {
        return PrintUsage();
    }

    using var http = new HttpClient { BaseAddress = new Uri(GetRequiredSetting("StatsBomb:BaseUrl")) };
    var downloader = new StatsBombDownloader(http, files, loggerFactory.CreateLogger<StatsBombDownloader>());
    var downloaded = await downloader.DownloadMatchAsync(competitionId.Value, seasonId.Value, matchId.Value, cancellationToken);
    return downloaded ? 0 : 1;
}

async Task<int> LoadAsync(CancellationToken cancellationToken)
{
    if (CommandArgs.GetInt(args, "--match") is not { } matchId)
    {
        return PrintUsage();
    }

    if (GetConnectionString() is not { } connectionString)
    {
        return 1;
    }

    var loader = new MatchLoader(connectionString, files, loggerFactory.CreateLogger<MatchLoader>());
    return await loader.LoadAsync(matchId, cancellationToken) ? 0 : 1;
}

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

static int PrintUsage()
{
    Console.Error.WriteLine("""
        Usage: dotnet run --project src/FootballEvents.Ingestion -- <command> [options]

        Commands:
          migrate
              Create the database if needed and apply pending migrations.
          download --competition <id> --season <id> --match <id>
              Download one match, plus competitions.json and its season's matches file, to data/raw.
          load --match <id>
              Load one downloaded match into the database. Skipped if its files are unchanged.
          check-lookups
              Report StatsBomb catalog ids that have different names in different places (ADR 0003).
        """);
    return 1;
}
