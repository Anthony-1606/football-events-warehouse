using System.Globalization;
using FootballEvents.Domain.StatsBomb;

namespace FootballEvents.Domain;

/// <summary>
/// One entry of the download scope: a competition, and either one of its seasons or all of them.
/// </summary>
/// <param name="CompetitionId">StatsBomb competition id, e.g. 11 for La Liga.</param>
/// <param name="SeasonId">Null means every season of the competition.</param>
public sealed record ScopeEntry(int CompetitionId, int? SeasonId);

/// <summary>
/// Decides which competition seasons of competitions.json the download covers.
/// </summary>
public static class DownloadScope
{
    /// <summary>
    /// Returns the competition seasons selected by <paramref name="scope"/>, in the order of competitions.json.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// An entry selects nothing. A typo in the scope must fail instead of quietly downloading less.
    /// </exception>
    public static IReadOnlyList<CompetitionDto> Resolve(IReadOnlyList<CompetitionDto> competitions, IReadOnlyList<ScopeEntry> scope)
    {
        ArgumentNullException.ThrowIfNull(competitions);
        ArgumentNullException.ThrowIfNull(scope);

        var unmatched = scope.Where(entry => !competitions.Any(c => IsSelectedBy(c, entry))).ToList();
        if (unmatched.Count > 0)
        {
            throw new InvalidOperationException(
                "competitions.json has nothing for these scope entries: " +
                string.Join(", ", unmatched.Select(e => $"competition {e.CompetitionId} season {e.SeasonId?.ToString(CultureInfo.InvariantCulture) ?? "(all)"}")));
        }

        return [.. competitions.Where(c => scope.Any(entry => IsSelectedBy(c, entry)))];
    }

    private static bool IsSelectedBy(CompetitionDto competition, ScopeEntry entry) =>
        competition.CompetitionId == entry.CompetitionId &&
        (entry.SeasonId is null || competition.SeasonId == entry.SeasonId);
}
