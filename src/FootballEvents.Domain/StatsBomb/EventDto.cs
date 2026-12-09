using System.Text.Json;
using System.Text.Json.Serialization;

namespace FootballEvents.Domain.StatsBomb;

/// <summary>
/// One event of events/{match_id}.json: the fields every event shares, the details that have their own table
/// (pass, shot, carry, dribble), and everything else kept as raw JSON in <see cref="Extra"/>.
/// </summary>
/// <remarks>
/// StatsBomb only writes a boolean flag when it is true. A missing flag keeps the default
/// value false, so "absent" and "false" mean the same thing here.
/// </remarks>
public sealed record EventDto
{
    public required Guid Id { get; init; }
    public required int Index { get; init; }
    public required byte Period { get; init; }
    public required string Timestamp { get; init; }
    public required byte Minute { get; init; }
    public required byte Second { get; init; }
    public required IdName Type { get; init; }
    public required short Possession { get; init; }
    public required IdName PossessionTeam { get; init; }
    public required IdName PlayPattern { get; init; }
    public required IdName Team { get; init; }

    // Events such as "Half Start" or "Starting XI" have no player and no location.
    public IdName? Player { get; init; }
    public IdName? Position { get; init; }
    public decimal[]? Location { get; init; }
    public decimal? Duration { get; init; }

    public bool UnderPressure { get; init; }
    public bool Counterpress { get; init; }
    public bool OffCamera { get; init; }
    public bool Out { get; init; }

    // Links between events of the same match, e.g. a pass and the ball receipt that ends it.
    public IReadOnlyList<Guid> RelatedEvents { get; init; } = [];

    public PassDto? Pass { get; init; }
    public ShotDto? Shot { get; init; }
    public CarryDto? Carry { get; init; }
    public DribbleDto? Dribble { get; init; }

    /// <summary>
    /// Every field not mapped above, such as the duel, goalkeeper or tactics details.
    /// Stored as-is in core.Event.ExtraJson, so nothing StatsBomb sends is lost (ADR 0005).
    /// </summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extra { get; init; }
}

public sealed record PassDto
{
    public IdName? Recipient { get; init; }
    public required decimal Length { get; init; }
    public required decimal Angle { get; init; }
    public required decimal[] EndLocation { get; init; }
    public required IdName Height { get; init; }
    public IdName? BodyPart { get; init; }
    public IdName? Type { get; init; }

    // StatsBomb omits the outcome when the pass is complete.
    public IdName? Outcome { get; init; }
    public IdName? Technique { get; init; }
    public Guid? AssistedShotId { get; init; }

    public bool Cross { get; init; }
    public bool Switch { get; init; }
    public bool CutBack { get; init; }
    public bool ShotAssist { get; init; }
    public bool GoalAssist { get; init; }
    public bool ThroughBall { get; init; }
    public bool AerialWon { get; init; }
    public bool Inswinging { get; init; }
    public bool Outswinging { get; init; }
    public bool NoTouch { get; init; }
    public bool Deflected { get; init; }
    public bool Miscommunication { get; init; }
}

public sealed record ShotDto
{
    public required decimal StatsbombXg { get; init; }
    public required decimal[] EndLocation { get; init; }
    public required IdName Type { get; init; }
    public required IdName Outcome { get; init; }
    public required IdName Technique { get; init; }
    public required IdName BodyPart { get; init; }
    public Guid? KeyPassId { get; init; }
    public IReadOnlyList<FreezeFrameDto>? FreezeFrame { get; init; }

    public bool FirstTime { get; init; }
    public bool OneOnOne { get; init; }
    public bool OpenGoal { get; init; }
    public bool AerialWon { get; init; }
    public bool Deflected { get; init; }
}

/// <summary>
/// Where one other player stood at the moment of the shot.
/// </summary>
public sealed record FreezeFrameDto
{
    public required decimal[] Location { get; init; }
    public required IdName Player { get; init; }
    public required IdName Position { get; init; }
    public required bool Teammate { get; init; }
}

/// <summary>
/// A player moving with the ball. The start is the event's location.
/// </summary>
public sealed record CarryDto
{
    public required decimal[] EndLocation { get; init; }
}

/// <summary>
/// A player trying to beat an opponent.
/// </summary>
public sealed record DribbleDto
{
    public required IdName Outcome { get; init; }
    public bool Overrun { get; init; }
    public bool Nutmeg { get; init; }
    public bool NoTouch { get; init; }
}
