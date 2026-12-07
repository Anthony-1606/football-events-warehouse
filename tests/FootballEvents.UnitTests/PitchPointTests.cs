using FluentAssertions;
using FootballEvents.Domain;
using Xunit;

namespace FootballEvents.UnitTests;

public class PitchPointTests
{
    [Fact]
    public void Parse_TwoCoordinates_HasNoHeight()
    {
        PitchPoint.Parse([61.0m, 40.1m]).Should().Be(new PitchPoint(61.0m, 40.1m, null));
    }

    [Fact]
    public void Parse_ThreeCoordinates_KeepsHeight()
    {
        PitchPoint.Parse([117.8m, 39.8m, 0.7m]).Should().Be(new PitchPoint(117.8m, 39.8m, 0.7m));
    }

    [Theory]
    [InlineData(60.125, 60.13)]
    [InlineData(60.124, 60.12)]
    [InlineData(0.005, 0.01)]
    public void Parse_MoreThanTwoDecimals_RoundsHalfAwayFromZero(double raw, double expected)
    {
        var point = PitchPoint.Parse([(decimal)raw, 0m]);

        point.X.Should().Be((decimal)expected);
    }

    [Fact]
    public void ParseOptional_Null_ReturnsNull()
    {
        PitchPoint.ParseOptional(null).Should().BeNull();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(4)]
    public void Parse_WrongNumberOfCoordinates_ThrowsFormatException(int count)
    {
        var act = () => PitchPoint.Parse(new decimal[count]);

        act.Should().Throw<FormatException>().WithMessage($"*{count}*");
    }
}
