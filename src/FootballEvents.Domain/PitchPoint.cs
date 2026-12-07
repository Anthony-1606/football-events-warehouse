namespace FootballEvents.Domain;

/// <summary>
/// A point on the 120 x 80 StatsBomb pitch. Z (height) only appears in shot end locations.
/// </summary>
public readonly record struct PitchPoint(decimal X, decimal Y, decimal? Z)
{
    // Matches the decimal(5, 2) columns, so the database never has to round.
    private const int Decimals = 2;

    /// <summary>
    /// Converts a StatsBomb [x, y] or [x, y, z] array.
    /// </summary>
    /// <exception cref="FormatException">The array does not have 2 or 3 elements.</exception>
    public static PitchPoint Parse(decimal[] coordinates)
    {
        ArgumentNullException.ThrowIfNull(coordinates);

        return coordinates switch
        {
            [var x, var y] => new PitchPoint(Round(x), Round(y), null),
            [var x, var y, var z] => new PitchPoint(Round(x), Round(y), Round(z)),
            _ => throw new FormatException($"Expected 2 or 3 coordinates but got {coordinates.Length}."),
        };
    }

    /// <summary>
    /// Like <see cref="Parse"/>, but a missing array means the event has no location and returns null.
    /// </summary>
    public static PitchPoint? ParseOptional(decimal[]? coordinates) =>
        coordinates is null ? null : Parse(coordinates);

    // AwayFromZero is how SQL Server rounds when it converts to decimal.
    private static decimal Round(decimal value) => Math.Round(value, Decimals, MidpointRounding.AwayFromZero);
}
