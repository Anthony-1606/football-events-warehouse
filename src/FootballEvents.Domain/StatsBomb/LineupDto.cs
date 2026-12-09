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
    public required byte JerseyNumber { get; init; }
    public IdName? Country { get; init; }

    // Empty for a substitute who never came on.
    public required IReadOnlyList<LineupPositionDto> Positions { get; init; }
}

/// <summary>
/// One spell of a player in one position. Times are the match clock as "MM:SS" (minutes go past 59).
/// </summary>
public sealed record LineupPositionDto
{
    public required int PositionId { get; init; }
    public required string Position { get; init; }
    public required string From { get; init; }

    // Null when the player stayed in this position until the final whistle.
    public string? To { get; init; }
    public required byte FromPeriod { get; init; }
    public byte? ToPeriod { get; init; }
    public required string StartReason { get; init; }
    public required string EndReason { get; init; }
}
