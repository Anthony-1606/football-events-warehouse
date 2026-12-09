using FootballEvents.Domain.StatsBomb;

namespace FootballEvents.Domain;

/// <summary>
/// Finds StatsBomb catalog ids that mean different things in different places, for example
/// id 9 is both the "Clearance" event type and the "Incomplete" pass outcome.
/// Its result decides which catalogs can share a table (ADR 0003).
/// </summary>
public sealed class LookupIdAudit
{
    // category -> id -> every name seen for that id in that category
    private readonly SortedDictionary<string, SortedDictionary<int, SortedSet<string>>> _names =
        new(StringComparer.Ordinal);

    public int EventCount { get; private set; }

    public IReadOnlyCollection<string> Categories => _names.Keys;

    public void Add(EventDto e)
    {
        ArgumentNullException.ThrowIfNull(e);
        EventCount++;

        Record("type", e.Type);
        Record("play_pattern", e.PlayPattern);
        Record("position", e.Position);

        if (e.Pass is { } pass)
        {
            Record("pass.height", pass.Height);
            Record("pass.body_part", pass.BodyPart);
            Record("pass.type", pass.Type);
            Record("pass.outcome", pass.Outcome);
            Record("pass.technique", pass.Technique);
        }

        if (e.Shot is { } shot)
        {
            Record("shot.type", shot.Type);
            Record("shot.outcome", shot.Outcome);
            Record("shot.technique", shot.Technique);
            Record("shot.body_part", shot.BodyPart);

            // Freeze frames use the same position catalog as events, so they are checked as one category.
            foreach (var frame in shot.FreezeFrame ?? [])
            {
                Record("position", frame.Position);
            }
        }

        Record("dribble.outcome", e.Dribble?.Outcome);
    }

    /// <summary>
    /// Returns every id that has more than one name, inside one category or across two categories.
    /// An id with the same name in two categories is not a conflict: it is the same thing
    /// (for example 62 "Free Kick" as a pass type and as a shot type).
    /// </summary>
    public IReadOnlyList<LookupIdConflict> FindConflicts()
    {
        var conflicts = new List<LookupIdConflict>();
        var categories = _names.Keys.ToList();

        // j starts at i so each category is also compared with itself.
        for (var i = 0; i < categories.Count; i++)
        {
            for (var j = i; j < categories.Count; j++)
            {
                var second = _names[categories[j]];

                foreach (var (id, firstNames) in _names[categories[i]])
                {
                    if (!second.TryGetValue(id, out var secondNames))
                    {
                        continue;
                    }

                    var names = firstNames.Union(secondNames).ToList();
                    if (names.Count > 1)
                    {
                        conflicts.Add(new LookupIdConflict(categories[i], categories[j], id, names));
                    }
                }
            }
        }

        return conflicts;
    }

    private void Record(string category, IdName? item)
    {
        if (item is null)
        {
            return;
        }

        if (!_names.TryGetValue(category, out var ids))
        {
            ids = [];
            _names[category] = ids;
        }

        if (!ids.TryGetValue(item.Id, out var names))
        {
            names = new SortedSet<string>(StringComparer.Ordinal);
            ids[item.Id] = names;
        }

        names.Add(item.Name);
    }
}

public sealed record LookupIdConflict(string FirstCategory, string SecondCategory, int Id, IReadOnlyList<string> Names);
