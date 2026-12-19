using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Mage;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>The HUD reads the trip trigger's own judgment of the Mana Potion line: at or under the settings file's max level it is an ordinary line of <c>potions_to_carry</c>; over it the line is out.</summary>
public sealed partial class LogisticsCountersTests
{
    [Fact]
    public void The_hud_reads_the_mana_potion_line_as_the_trigger_judges_it()
    {
        var counters = new LogisticsCounters(Ground(Quarters), learnHolds: new LearnHolds(), componentNeeds: new ComponentNeeds());
        var i = IndexOf(counters, ManaPotion);

        counters.Check(PotionPack(level: 10, manaPotions: (uint)AutopilotSettings.DefaultPotionsToCarry).State);
        Assert.Equal((AutopilotSettings.DefaultPotionsToCarry, StockRule.Normal), (Outlooks(counters)[i].Keep, Outlooks(counters)[i].Rule));

        counters.Check(PotionPack(level: AutopilotSettings.DefaultPotionsMaxLevel + 1).State);
        var over = Outlooks(counters)[i];
        Assert.Equal(StockRule.PotionsOut, over.Rule);
        Assert.DoesNotContain(AutopilotHostLogic.SuppliesOf(Outlooks(counters), null, null), line => line.Contains("Mana Potion", StringComparison.Ordinal));

        counters.Check(PotionPack(level: AutopilotSettings.DefaultPotionsMaxLevel + 1, manaPotions: 1).State);
        Assert.Contains("1 Mana Potion (sell on next visit).", AutopilotHostLogic.SuppliesOf(Outlooks(counters), null, null));
    }

    [Fact]
    public void A_stock_refresh_reports_an_unsettled_pack_even_after_a_successful_count()
    {
        var ground = Ground(Quarters);
        var counters = new LogisticsCounters(ground);
        var empty = new Pack([]).State;
        Assert.Equal(counters.Check(empty), counters.CheckStock(empty));
        Assert.True(counters.OutlookCounted);
        Assert.Equal(LogisticsKind.Unread, counters.CheckStock(new Pack(Stocked(ground), extraUndescribed: 1).State).Kind);
        Assert.Equal(LogisticsKind.None, counters.CheckStock(new Pack(Stocked(ground)).State).Kind);
    }

    private static StockOutlook[] Outlooks(LogisticsCounters counters) => [.. Enumerable.Range(0, counters.LineCount).Select(counters.OutlookOf)];
}
