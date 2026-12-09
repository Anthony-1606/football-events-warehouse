using System.Globalization;

namespace FootballEvents.Domain;

/// <summary>
/// Converts the match clock of the lineup files ("MM:SS", e.g. "92:18") into seconds since kick-off.
/// </summary>
public static class MatchClock
{
    /// <exception cref="FormatException">The value is not two non-negative numbers "MM:SS" with seconds below 60.</exception>
    public static int ToSeconds(string clock)
    {
        ArgumentNullException.ThrowIfNull(clock);

        // TimeSpan parsing cannot be used: minutes go past 59 (extra time reaches "120:00").
        var parts = clock.Split(':');
        if (parts is [var minutes, var seconds] &&
            minutes.Length > 0 && seconds.Length == 2 &&
            int.TryParse(minutes, NumberStyles.None, CultureInfo.InvariantCulture, out var m) &&
            int.TryParse(seconds, NumberStyles.None, CultureInfo.InvariantCulture, out var s) &&
            s < 60)
        {
            return (m * 60) + s;
        }

        throw new FormatException($"Invalid match clock '{clock}'. Expected format MM:SS.");
    }
}
