using System.Security.Cryptography;
using System.Text.Json;
using FootballEvents.Domain.StatsBomb;

namespace FootballEvents.Ingestion;

/// <summary>
/// The events and lineups files of one match, read once: the same bytes are hashed and then parsed.
/// </summary>
internal sealed class MatchFiles(int matchId, byte[] eventsJson, byte[] lineupsJson)
{
    public int MatchId { get; } = matchId;

    /// <summary>
    /// One fingerprint for both files: a change in either one triggers a reload (ADR 0004).
    /// </summary>
    public byte[] ComputeSha256()
    {
        using var sha256 = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        sha256.AppendData(eventsJson);
        sha256.AppendData(lineupsJson);
        return sha256.GetHashAndReset();
    }

    public List<EventDto> ParseEvents() => Deserialize<List<EventDto>>(eventsJson, StatsBombFiles.EventsPath(MatchId));

    public List<LineupTeamDto> ParseLineups() => Deserialize<List<LineupTeamDto>>(lineupsJson, StatsBombFiles.LineupsPath(MatchId));

    private static T Deserialize<T>(byte[] json, string relativePath) =>
        JsonSerializer.Deserialize<T>(json, StatsBombJson.Options)
            ?? throw new InvalidDataException($"'{relativePath}' contains only JSON null.");
}
