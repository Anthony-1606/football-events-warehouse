using FootballEvents.Domain;
using FootballEvents.Domain.StatsBomb;

namespace FootballEvents.Ingestion;

/// <summary>
/// The check-lookups command: reads every downloaded events file and reports catalog ids that
/// have different names in different places. Its output is the evidence behind ADR 0003.
/// </summary>
internal static class LookupCheck
{
    public static async Task<int> RunAsync(StatsBombFiles files, CancellationToken cancellationToken)
    {
        var eventFiles = files.ListJsonFiles("events").ToList();
        if (eventFiles.Count == 0)
        {
            Console.Error.WriteLine($"No events files in {files.RootDirectory}. Run the download command first.");
            return 1;
        }

        var audit = new LookupIdAudit();
        foreach (var path in eventFiles)
        {
            foreach (var e in await files.ReadJsonAsync<List<EventDto>>(path, cancellationToken))
            {
                audit.Add(e);
            }
        }

        Console.WriteLine($"Checked {audit.EventCount:N0} events from {eventFiles.Count} matches.");
        Console.WriteLine($"Categories: {string.Join(", ", audit.Categories)}");
        Console.WriteLine();
        Console.WriteLine("Category pairs where one id has different names (pairs not listed never conflict):");

        var groups = audit.FindConflicts().GroupBy(c => (c.FirstCategory, c.SecondCategory)).ToList();
        if (groups.Count == 0)
        {
            Console.WriteLine("  none");
        }

        foreach (var group in groups)
        {
            var example = group.First();
            Console.WriteLine(
                $"  {group.Key.FirstCategory} <-> {group.Key.SecondCategory}: {group.Count()} id(s), " +
                $"e.g. {example.Id} = {string.Join(" | ", example.Names)}");
        }

        return 0;
    }
}
