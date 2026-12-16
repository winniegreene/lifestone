using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Tests.Session.Vitals;

/// <summary>The drink waits each caller keeps, and the one bound.</summary>
public sealed class DrinkWaitsTests
{
    [Theory]
    [InlineData(DrinkWait.Emergency, 4d)]
    [InlineData(DrinkWait.OnTheMove, 5d)]
    [InlineData(DrinkWait.ManaAnswer, 6d)]
    [InlineData(DrinkWait.ManaDance, 10d)]
    public void Each_drink_waits_its_own_seconds(DrinkWait kind, double seconds) => Assert.Equal(seconds, DrinkWaits.Seconds(kind));

    [Fact]
    public void A_drink_with_no_wait_named_fails_loudly() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => DrinkWaits.Seconds((DrinkWait)99));

    [Fact]
    public void A_stand_takes_eight_mana_drinks() => Assert.Equal(8, DrinkWaits.ManaDrinksBound);
}
