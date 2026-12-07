namespace FootballEvents.Domain.StatsBomb;

/// <summary>
/// The {"id": ..., "name": ...} pair StatsBomb uses for every reference: teams, players, event types, outcomes...
/// </summary>
public sealed record IdName(int Id, string Name);
