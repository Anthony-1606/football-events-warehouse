namespace FootballEvents.Domain.Rows;

/// <summary>
/// The rows of one match that other matches share (teams, players, catalogs), plus the match row itself.
/// The load writes them in a single pre-pass before any facts (ADR 0006).
/// </summary>
public sealed record DimensionRows(
    MatchRow Match,
    IReadOnlyList<TeamRow> Teams,
    IReadOnlyList<PlayerRow> Players,
    IReadOnlyList<LookupRow> Lookups);

/// <summary>
/// The rows that belong to one match only. Each match replaces its own facts, so matches load in parallel.
/// </summary>
public sealed record FactRows(
    int MatchId,
    IReadOnlyList<EventRow> Events,
    IReadOnlyList<PassRow> Passes,
    IReadOnlyList<ShotRow> Shots,
    IReadOnlyList<ShotFreezeFrameRow> ShotFreezeFrames,
    IReadOnlyList<CarryRow> Carries,
    IReadOnlyList<DribbleRow> Dribbles,
    IReadOnlyList<EventRelatedRow> RelatedEvents,
    IReadOnlyList<LineupRow> Lineups,
    IReadOnlyList<LineupPositionRow> LineupPositions)
{
    public int RowCount =>
        Events.Count + Passes.Count + Shots.Count + ShotFreezeFrames.Count + Carries.Count + Dribbles.Count +
        RelatedEvents.Count + Lineups.Count + LineupPositions.Count;
}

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
    public required string? ExtraJson { get; init; }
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

/// <summary>
/// One player of a shot's freeze frame. Seq is the 1-based position in the freeze_frame array.
/// </summary>
public sealed record ShotFreezeFrameRow(
    int MatchId, int EventIndex, byte Seq, int PlayerId, byte PositionId, decimal X, decimal Y, bool IsTeammate);

public sealed record CarryRow(int MatchId, int EventIndex, decimal EndX, decimal EndY);

public sealed record DribbleRow(int MatchId, int EventIndex, short OutcomeId, bool IsOverrun, bool IsNutmeg, bool IsNoTouch);

/// <summary>
/// One entry of an event's related_events. The GUID is resolved to the related event's index in the same match,
/// so both ends join on the clustered key (MatchId, EventIndex).
/// </summary>
public sealed record EventRelatedRow(int MatchId, int EventIndex, int RelatedEventIndex);

public sealed record LineupRow(int MatchId, int PlayerId, int TeamId, byte JerseyNumber);

public sealed record LineupPositionRow
{
    public required int MatchId { get; init; }
    public required int PlayerId { get; init; }
    public required byte Seq { get; init; }
    public required byte PositionId { get; init; }
    public required int FromSeconds { get; init; }
    public required int? ToSeconds { get; init; }
    public required byte FromPeriod { get; init; }
    public required byte? ToPeriod { get; init; }
    public required string StartReason { get; init; }
    public required string EndReason { get; init; }
}
