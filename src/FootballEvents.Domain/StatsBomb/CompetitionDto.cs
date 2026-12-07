namespace FootballEvents.Domain.StatsBomb;

/// <summary>
/// One row of competitions.json: a competition in a given season.
/// </summary>
public sealed record CompetitionDto
{
    public required int CompetitionId { get; init; }
    public required int SeasonId { get; init; }
    public required string CompetitionName { get; init; }
    public required string SeasonName { get; init; }
}
