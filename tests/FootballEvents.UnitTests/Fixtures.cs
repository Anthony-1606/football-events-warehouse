using System.Text.Json;
using FootballEvents.Domain.Rows;
using FootballEvents.Domain.StatsBomb;

namespace FootballEvents.UnitTests;

/// <summary>
/// Reads the synthetic files in tests/fixtures/statsbomb (match 1001), which follow the data/raw layout.
/// </summary>
internal static class Fixtures
{
    public const int MatchId = 1001;

    private static readonly string Root = Path.Combine(AppContext.BaseDirectory, "fixtures", "statsbomb");

    public static T Read<T>(string relativePath)
    {
        var json = File.ReadAllText(Path.Combine(Root, relativePath));
        return JsonSerializer.Deserialize<T>(json, StatsBombJson.Options)
            ?? throw new InvalidDataException($"Fixture '{relativePath}' is JSON null.");
    }

    public static MatchDto Match() => Read<List<MatchDto>>("matches/101/201.json").Single();

    public static List<EventDto> Events() => Read<List<EventDto>>($"events/{MatchId}.json");

    public static List<LineupTeamDto> Lineups() => Read<List<LineupTeamDto>>($"lineups/{MatchId}.json");

    public static DimensionRows Dimensions() => MatchMapper.MapDimensions(Match(), Events(), Lineups());

    public static FactRows Facts() => MatchMapper.MapFacts(MatchId, Events(), Lineups());
}
