namespace FootballEvents.Domain.StatsBomb;

/// <summary>
/// One match from matches/{competition_id}/{season_id}.json.
/// </summary>
public sealed record MatchDto
{
    public required int MatchId { get; init; }
    public required DateOnly MatchDate { get; init; }
    public TimeOnly? KickOff { get; init; }
    public required MatchCompetitionDto Competition { get; init; }
    public required MatchSeasonDto Season { get; init; }
    public required HomeTeamDto HomeTeam { get; init; }
    public required AwayTeamDto AwayTeam { get; init; }
    public required byte HomeScore { get; init; }
    public required byte AwayScore { get; init; }
    public byte? MatchWeek { get; init; }
    public IdName? CompetitionStage { get; init; }
    public IdName? Stadium { get; init; }
    public IdName? Referee { get; init; }
}

public sealed record MatchCompetitionDto(int CompetitionId, string CompetitionName, string CountryName);

public sealed record MatchSeasonDto(int SeasonId, string SeasonName);

// StatsBomb prefixes the team fields with "home_" or "away_", so each side needs its own record.
public sealed record HomeTeamDto(int HomeTeamId, string HomeTeamName, IdName? Country);

public sealed record AwayTeamDto(int AwayTeamId, string AwayTeamName, IdName? Country);
