using System.Globalization;

namespace FootballEvents.Ingestion;

/// <summary>
/// Minimal option parsing for the few commands of this tool, e.g. "load --match 3750201".
/// </summary>
internal static class CommandArgs
{
    /// <summary>
    /// Returns the positive integer that follows <paramref name="name"/>, or null when the option is
    /// missing or its value is not a positive integer.
    /// </summary>
    public static int? GetInt(string[] args, string name)
    {
        var position = Array.IndexOf(args, name);
        if (position < 0 || position + 1 >= args.Length)
        {
            return null;
        }

        return int.TryParse(args[position + 1], NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value > 0
            ? value
            : null;
    }

    /// <summary>
    /// Returns the value that follows <paramref name="name"/>, or null when the option is missing.
    /// </summary>
    public static string? GetString(string[] args, string name)
    {
        var position = Array.IndexOf(args, name);
        return position < 0 || position + 1 >= args.Length ? null : args[position + 1];
    }
}
