namespace FootballEvents.Domain.StatsBomb;

/// <summary>
/// One team of lineups/{match_id}.json, with every player who was in the squad for the match.
/// </summary>
public sealed record LineupTeamDto
{
    public required int TeamId { get; init; }
    public required string TeamName { get; init; }
    public required IReadOnlyList<LineupPlayerDto> Lineup { get; init; }
}

public sealed record LineupPlayerDto
{
    public required int PlayerId { get; init; }
    public required string PlayerName { get; init; }
    public string? PlayerNickname { get; init; }
    public byte? JerseyNumber { get; init; }
    public IdName? Country { get; init; }
}
