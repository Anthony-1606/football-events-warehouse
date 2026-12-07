namespace FootballEvents.Domain.Rows;

/// <summary>
/// Everything one match contributes to the warehouse, as flat rows ready for the staging tables.
/// </summary>
public sealed record MatchRows(
    MatchRow Match,
    IReadOnlyList<TeamRow> Teams,
    IReadOnlyList<PlayerRow> Players,
    IReadOnlyList<LookupRow> Lookups,
    IReadOnlyList<EventRow> Events,
    IReadOnlyList<PassRow> Passes,
    IReadOnlyList<ShotRow> Shots);

public sealed record MatchRow
{
    public required int MatchId { get; init; }
    public required int CompetitionId { get; init; }
    public required string CompetitionName { get; init; }
    public required string CompetitionCountryName { get; init; }
    public required int SeasonId { get; init; }
    public required string SeasonName { get; init; }
    public required DateOnly MatchDate { get; init; }
    public required TimeOnly? KickOff { get; init; }
    public required int HomeTeamId { get; init; }
    public required int AwayTeamId { get; init; }
    public required byte HomeScore { get; init; }
    public required byte AwayScore { get; init; }
    public required byte? MatchWeek { get; init; }
    public required string? CompetitionStage { get; init; }
    public required string? StadiumName { get; init; }
    public required string? RefereeName { get; init; }
}

public sealed record TeamRow(int TeamId, string Name, string? CountryName);

public sealed record PlayerRow(int PlayerId, string Name, string? Nickname, string? CountryName);

/// <summary>
/// A catalog entry such as an event type or a pass outcome. Category says which catalog table it belongs to.
/// </summary>
public sealed record LookupRow(string Category, int Id, string Name);

public sealed record EventRow
{
    public required int MatchId { get; init; }
    public required int EventIndex { get; init; }
    public required Guid EventId { get; init; }
    public required byte Period { get; init; }
    public required int TimestampMs { get; init; }
    public required byte Minute { get; init; }
    public required byte Second { get; init; }
    public required byte EventTypeId { get; init; }
    public required short Possession { get; init; }
    public required int PossessionTeamId { get; init; }
    public required byte PlayPatternId { get; init; }
    public required int TeamId { get; init; }
    public required int? PlayerId { get; init; }
    public required byte? PositionId { get; init; }
    public required decimal? LocationX { get; init; }
    public required decimal? LocationY { get; init; }
    public required decimal? Duration { get; init; }
    public required bool IsUnderPressure { get; init; }
    public required bool IsCounterpress { get; init; }
    public required bool IsOffCamera { get; init; }
    public required bool IsOut { get; init; }
}

public sealed record PassRow
{
    public required int MatchId { get; init; }
    public required int EventIndex { get; init; }
    public required int? RecipientId { get; init; }
    public required decimal Length { get; init; }
    public required decimal Angle { get; init; }
    public required decimal EndX { get; init; }
    public required decimal EndY { get; init; }
    public required short HeightId { get; init; }
    public required short? BodyPartId { get; init; }
    public required short? PassTypeId { get; init; }
    public required short? OutcomeId { get; init; }
    public required short? TechniqueId { get; init; }
    public required bool IsComplete { get; init; }
    public required bool IsCross { get; init; }
    public required bool IsSwitch { get; init; }
    public required bool IsCutBack { get; init; }
    public required bool IsShotAssist { get; init; }
    public required bool IsGoalAssist { get; init; }
    public required bool IsThroughBall { get; init; }
    public required bool IsAerialWon { get; init; }
    public required bool IsInswinging { get; init; }
    public required bool IsOutswinging { get; init; }
    public required bool IsNoTouch { get; init; }
    public required bool IsDeflected { get; init; }
    public required bool IsMiscommunication { get; init; }
    public required Guid? AssistedShotId { get; init; }
}

public sealed record ShotRow
{
    public required int MatchId { get; init; }
    public required int EventIndex { get; init; }
    public required decimal StatsBombXg { get; init; }
    public required decimal EndX { get; init; }
    public required decimal EndY { get; init; }
    public required decimal? EndZ { get; init; }
    public required short ShotTypeId { get; init; }
    public required short OutcomeId { get; init; }
    public required short TechniqueId { get; init; }
    public required short BodyPartId { get; init; }
    public required Guid? KeyPassId { get; init; }
    public required bool IsFirstTime { get; init; }
    public required bool IsOneOnOne { get; init; }
    public required bool IsOpenGoal { get; init; }
    public required bool IsAerialWon { get; init; }
    public required bool IsDeflected { get; init; }
}
