using FluentAssertions;
using FootballEvents.Domain;
using Xunit;

namespace FootballEvents.UnitTests;

public class MatchClockTests
{
    [Theory]
    [InlineData("00:00", 0)]
    [InlineData("00:14", 14)]
    [InlineData("45:00", 2_700)]
    [InlineData("92:18", 5_538)]
    [InlineData("120:00", 7_200)]
    public void ToSeconds_ValidClock_ReturnsSecondsSinceKickOff(string clock, int expected)
    {
        MatchClock.ToSeconds(clock).Should().Be(expected);
    }

    [Theory]
    [InlineData("")]
    [InlineData("45")]
    [InlineData("45:0")]
    [InlineData("45:60")]
    [InlineData(":30")]
    [InlineData("-1:00")]
    [InlineData("00:00:00")]
    [InlineData("ab:cd")]
    public void ToSeconds_MalformedClock_ThrowsFormatException(string clock)
    {
        var act = () => MatchClock.ToSeconds(clock);

        act.Should().Throw<FormatException>().WithMessage($"*'{clock}'*");
    }
}
