using Lifestone.Client.Session.Autopilot.Instructions;

namespace Lifestone.Client.Tests.Session.Autopilot;

public sealed class WayOutPotionErrandTests
{
    /// <summary>The count to hold is the kept count cut to what the purse pays beyond the held (the m6r7 drudge errand: a purse of 9 against a price of 230).</summary>
    [Theory]
    [InlineData(5, 0, 9, 230, 0)] // pays none: holds none
    [InlineData(5, 0, 500, 230, 2)] // pays two
    [InlineData(5, 2, 500, 230, 4)] // two held, two more paid
    [InlineData(5, 0, 5000, 230, 5)] // pays all
    [InlineData(5, 5, 0, 230, 5)] // held already
    [InlineData(5, 0, -1, 230, 5)] // an unread purse cuts nothing: the counter refuses by name
    [InlineData(5, 0, 9, 0, 5)] // an unlisted price cuts nothing
    public void The_count_to_hold_is_what_the_purse_pays(int kept, int held, long coin, int price, int expected) =>
        Assert.Equal(expected, WayOutPotionErrand.PaidCount(kept, held, coin, price));

    [Fact]
    public void The_buy_line_is_the_count_to_hold() => Assert.Equal("buy 379 4", WayOutPotionErrand.Line(4));
}
