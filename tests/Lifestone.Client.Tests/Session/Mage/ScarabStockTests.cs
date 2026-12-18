using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.ServerTools;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The scarab counts of her settings file (docs/autopilot-rules.md, "Scarab counts are her settings file's"): the figures, which scarabs the rule covers and the count each gets. The visit's early share and the stop's
/// need and excess are proved through the stations that shop (<c>TownStockStopTests</c>, <c>ResupplyStationTests</c>).
/// </summary>
public sealed class ScarabStockTests
{
    private const uint Gold = 687;
    private const uint Pyreal = 690;
    private const uint Taper = 20631;

    [Fact]
    public void The_defaults_are_the_files_scarab_counts_and_the_platinum_scarab_keeps_its_own()
    {
        var figures = ScarabFigures.Defaults;

        Assert.Equal((50, 100, 20, 1, 20), (figures.Keep, figures.PlatinumKeep, figures.TownStopUnder, figures.TripUnder, figures.EarlyVisitPercent));
        Assert.Equal((50, 50, 100), (figures.KeepOf(Gold), figures.KeepOf(Pyreal), figures.KeepOf(BuffBotWire.FeeWcid)));
        Assert.Equal(figures, OwnerFigures.Of(new AutopilotSettings()).Scarabs);
    }

    [Theory]
    [InlineData(20, 10, 20)] // a fifth of 50 and of 100
    [InlineData(1, 1, 1)] // at least one
    [InlineData(100, 50, 100)]
    public void An_early_visit_buys_the_files_share_of_a_count_and_at_least_one(int percent, int gold, int platinum)
    {
        var figures = ScarabFigures.Defaults with { EarlyVisitPercent = percent };

        Assert.Equal((gold, platinum), (figures.EarlyVisitCap(Gold), figures.EarlyVisitCap(BuffBotWire.FeeWcid)));
    }

    [Fact]
    public void The_rule_covers_the_scarabs_the_book_burns_gives_each_the_files_count_and_leaves_the_fee_ware_and_the_taper_alone()
    {
        var stock = ScarabStock.Of(new Dictionary<uint, int> { [Gold] = 1, [BuffBotWire.FeeWcid] = 1, [Taper] = 4 });

        Assert.True(stock.Covers(Gold));
        Assert.False(stock.Covers(BuffBotWire.FeeWcid)); // the fee's ware has its own rule
        Assert.False(stock.Covers(Taper));
        Assert.Equal(50, stock.KeepOf(Gold, 20)); // under the count: the count
        Assert.Equal(80, stock.KeepOf(Gold, 80)); // a line that keeps more keeps more
        Assert.Equal(100, stock.KeepOf(BuffBotWire.FeeWcid, 20));
        Assert.Equal(20, stock.KeepOf(Pyreal, 20)); // a scarab her book does not burn is untouched
        Assert.Equal(1000, stock.KeepOf(Taper, 1000));
        Assert.False(stock.Early);
        Assert.Equal(int.MaxValue, stock.VisitCeiling(Gold, 0)); // no limit once she is not early
    }

    [Fact]
    public void The_spare_money_is_no_limit_until_it_is_read_and_a_negative_one_is_none()
    {
        var stock = ScarabStock.Of(new Dictionary<uint, int> { [Gold] = 1 });

        Assert.Equal(long.MaxValue, stock.Spare);
        Assert.Equal(7_750, stock.WithSpare(7_750).Spare);
        Assert.Equal(0, stock.WithSpare(-5).Spare);
        Assert.True(stock.WithSpare(0).Covers(Gold)); // the copy is the same rule
    }

    [Fact]
    public void An_unread_book_covers_nothing()
    {
        Assert.False(ScarabStock.None.Covers(Gold));
        Assert.Equal(20, ScarabStock.None.KeepOf(Gold, 20));
    }
}
