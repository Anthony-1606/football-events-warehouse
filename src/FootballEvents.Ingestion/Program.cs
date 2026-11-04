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

var connectionString = configuration.GetConnectionString("Warehouse");
if (string.IsNullOrWhiteSpace(connectionString))
{
    logger.LogError("Connection string 'Warehouse' is missing. Set ConnectionStrings__Warehouse in .env.");
    return 1;
}

switch (args.FirstOrDefault())
{
    case "migrate":
        var migrator = new DatabaseMigrator(connectionString, loggerFactory.CreateLogger<DatabaseMigrator>());
        return migrator.Run() ? 0 : 1;

    default:
        Console.Error.WriteLine("""
            Usage: dotnet run --project src/FootballEvents.Ingestion -- <command>

            Commands:
              migrate   Create the database if needed and apply pending migrations.
            """);
        return 1;
}
