namespace FootballEvents.Domain.Rows;

/// <summary>
/// The catalog a <see cref="LookupRow"/> belongs to. The load procedure (etl.LoadDimensions) uses the
/// same strings to pick the target table, so a change here needs the same change there.
/// </summary>
public static class LookupCategory
{
    public const string EventType = "EventType";
    public const string PlayPattern = "PlayPattern";
    public const string Position = "Position";

    // Pass, shot and dribble details (height, body part, type, outcome, technique) share one id space (ADR 0003).
    public const string EventAttribute = "EventAttribute";
}
