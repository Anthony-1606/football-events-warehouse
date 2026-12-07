using System.Text.Json;
using FootballEvents.Domain.StatsBomb;

namespace FootballEvents.Ingestion;

/// <summary>
/// The local copy of StatsBomb's data folder (data/raw by default). It keeps the layout of the
/// open-data repository, so the same relative path works as a file path and as a download URL.
/// </summary>
internal sealed class StatsBombFiles(string rootDirectory)
{
    public const string CompetitionsPath = "competitions.json";

    public string RootDirectory { get; } = rootDirectory;

    public static string MatchesPath(int competitionId, int seasonId) => $"matches/{competitionId}/{seasonId}.json";

    public static string EventsPath(int matchId) => $"events/{matchId}.json";

    public static string LineupsPath(int matchId) => $"lineups/{matchId}.json";

    public string GetFullPath(string relativePath) => Path.Combine(RootDirectory, relativePath);

    public bool Exists(string relativePath) => File.Exists(GetFullPath(relativePath));

    /// <summary>
    /// Lists the JSON files under a folder (for example "events"), as paths relative to the root.
    /// </summary>
    public IEnumerable<string> ListJsonFiles(string folder)
    {
        var directory = GetFullPath(folder);
        if (!Directory.Exists(directory))
        {
            return [];
        }

        return Directory
            .EnumerateFiles(directory, "*.json", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal)
            .Select(path => Path.GetRelativePath(RootDirectory, path));
    }

    public Task<byte[]> ReadBytesAsync(string relativePath, CancellationToken cancellationToken) =>
        File.ReadAllBytesAsync(GetFullPath(relativePath), cancellationToken);

    public async Task<T> ReadJsonAsync<T>(string relativePath, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(GetFullPath(relativePath));
        return await JsonSerializer.DeserializeAsync<T>(stream, StatsBombJson.Options, cancellationToken)
            ?? throw new InvalidDataException($"'{relativePath}' contains only JSON null.");
    }
}
