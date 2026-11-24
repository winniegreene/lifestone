using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Tests.Session.Contracts;

public sealed class MapCoordinateTextTests
{
    [Theory]
    [InlineData(33.6, 42.1, "42.1N, 33.6E")]
    [InlineData(-33.6, -42.1, "42.1S, 33.6W")]
    [InlineData(0.0, 0.0, "0.0, 0.0")]
    [InlineData(-0.0, 12.04, "12.0N, 0.0")]
    [InlineData(101.95, -0.05, "0.1S, 102.0E")]
    public void The_north_south_value_comes_first_with_one_decimal_and_no_letter_at_zero(double eastWest, double northSouth, string expected) =>
        Assert.Equal(expected, MapCoordinateText.Format(eastWest, northSouth));
}
