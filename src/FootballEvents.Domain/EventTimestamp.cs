using System.Globalization;

namespace FootballEvents.Domain;

/// <summary>
/// Converts StatsBomb event timestamps ("HH:mm:ss.fff") into milliseconds.
/// </summary>
public static class EventTimestamp
{
    // StatsBomb always writes three fractional digits, so an exact format rejects malformed input early.
    private const string Format = @"hh\:mm\:ss\.fff";

    /// <summary>
    /// Returns the number of milliseconds since the start of the period.
    /// StatsBomb resets the clock at the start of each period, so the value never spans a whole match.
    /// </summary>
    /// <exception cref="FormatException">The value is not in "HH:mm:ss.fff" format.</exception>
    public static int ToMilliseconds(string timestamp)
    {
        ArgumentNullException.ThrowIfNull(timestamp);

        if (!TimeSpan.TryParseExact(timestamp, Format, CultureInfo.InvariantCulture, out var time))
        {
            throw new FormatException($"Invalid StatsBomb timestamp '{timestamp}'. Expected format HH:mm:ss.fff.");
        }

        return (int)time.TotalMilliseconds;
    }
}
