using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Tests.Session.Vitals;

/// <summary>The fight's emergency line over the largest hit of the creatures in front of him: a line under one hit is no line. The rest of the line is <c>FightF16Tests</c>'.</summary>
public sealed class FightEmergencyBiggestHitTests
{
    private const int Floor = 60, Safe = 85, Margin = 10;

    /// <summary>One point under the line he heals, at the line he does not. The first two rows are his sheet at levels 5 and 12 against the largest hit of his ground's creatures (fight-sim matchup 192 and 1627).</summary>
    [Theory]
    [InlineData("a hit of 1 of 33: the share of his health is the line", 33u, 0.0, 1.0, 20u)]
    [InlineData("a hit of 8 of 61: the same", 61u, 0.22, 8.0, 37u)]
    [InlineData("a hit of 8 of 10: one hit and a point", 10u, 0.0, 8.0, 9u)]
    [InlineData("a hit over his whole health: any point missing", 5u, 0.0, 9.0, 5u)]
    [InlineData("what lands while the heal is on its way comes on top", 60u, 10.0, 45.0, 56u)]
    public void The_line_stands_over_one_hit(string what, uint max, double perSecond, double biggest, uint line)
    {
        Assert.True(new FightEmergency(Floor, Safe, Margin).Wanted(line - 1, max, perSecond, 0, biggest), what);
        Assert.False(new FightEmergency(Floor, Safe, Margin).Wanted(line, max, perSecond, 0, biggest), what);
    }

    /// <summary>With no hit named the line is what it is for a role that names none.</summary>
    [Theory]
    [InlineData(0.0, 190u)]
    [InlineData(2.3, 60u)]
    [InlineData(25.0, 190u)]
    public void With_no_hit_named_the_line_is_the_shares_and_the_rates(double perSecond, uint max)
    {
        var emergency = new FightEmergency(Floor, Safe, Margin);
        Assert.Equal(FightEmergency.Line(perSecond, emergency.CastSeconds, max, Floor, Margin, Safe), emergency.LineFor(perSecond, max));
    }
}
