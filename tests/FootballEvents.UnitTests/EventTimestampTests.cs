using FluentAssertions;
using FootballEvents.Domain;
using Xunit;

namespace FootballEvents.UnitTests;

public class EventTimestampTests
{
    [Theory]
    [InlineData("00:00:00.000", 0)]
    [InlineData("00:00:01.500", 1_500)]
    [InlineData("00:12:34.567", 754_567)]
    [InlineData("01:02:03.004", 3_723_004)]
    public void ToMilliseconds_ValidTimestamp_ReturnsMilliseconds(string timestamp, int expected)
    {
        EventTimestamp.ToMilliseconds(timestamp).Should().Be(expected);
    }

    [Theory]
    [InlineData("")]
    [InlineData("12:34")]
    [InlineData("00:12:34")]
    [InlineData("00:12:34.5")]
    [InlineData("00:61:00.000")]
    [InlineData("abc")]
    public void ToMilliseconds_MalformedTimestamp_ThrowsFormatException(string timestamp)
    {
        var act = () => EventTimestamp.ToMilliseconds(timestamp);

        act.Should().Throw<FormatException>().WithMessage($"*'{timestamp}'*");
    }

    [Fact]
    public void ToMilliseconds_Null_ThrowsArgumentNullException()
    {
        var act = () => EventTimestamp.ToMilliseconds(null!);

        act.Should().Throw<ArgumentNullException>();
    }
}
