using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Mage;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The HUD reads the trip trigger's own judgment of the kept Mana Potion (docs/session.md section 212). The panel printed "Back to town when Mana Potions drop under 10 (1 left)" while she held the one kept for her recall and
/// stayed: it read the profile's trip line, while the trigger judges the kept potion against the kept count.
/// </summary>
public sealed partial class LogisticsCountersTests
{
    [Fact]
    public void The_hud_reads_the_kept_mana_potion_as_the_trigger_judges_it_one_held_stays_and_none_held_calls_the_trip()
    {
        var counters = new LogisticsCounters(Ground(Quarters), learnHolds: new LearnHolds(), componentNeeds: new ComponentNeeds());
        var i = IndexOf(counters, ManaPotion);
        var profileLine = counters.ProfileLineAt(i).TripUnder;
        Assert.True(profileLine > 1); // the profile's own line, which the panel used to print

        // One held: no trip, and every sentence reads the kept one.
        var one = counters.Check(KeptPotionPack(level: 25, manaPotions: 1).State);
        Assert.NotEqual(ManaPotion, one.Line?.Wcid ?? 0);
        Assert.True(counters.OutlookCounted);
        var held = Outlooks(counters);
        Assert.Equal((1, 1, StockRule.KeptForRecall, StockCall.None), (held[i].Held, held[i].Under, held[i].Rule, held[i].Call));
        Assert.Contains("1 Mana Potion (kept for her recall).", AutopilotHostLogic.SuppliesOf(held, null, null));
        Assert.Equal("Back to town if she uses the Mana Potion kept for her recall (1 held).", AutopilotPlain.StockNext(held[i]));
        var upNext = UpNext(held);
        Assert.DoesNotContain($"under {profileLine}", upNext, StringComparison.Ordinal);
        Assert.DoesNotContain("Mana Potions drop under", upNext, StringComparison.Ordinal);

        // None held: the trigger calls the trip for it, and up next says so in the same words.
        var none = counters.Check(KeptPotionPack(level: 25).State);
        Assert.Equal((LogisticsKind.Trip, ManaPotion), (none.Kind, none.Line?.Wcid ?? 0));
        var empty = Outlooks(counters);
        Assert.Equal((0, 1, StockCall.Due), (empty[i].Held, empty[i].Under, empty[i].Call));
        Assert.Equal(i, AutopilotHostLogic.NamedLine(empty));
        Assert.Equal("Short of the Mana Potion kept for her recall (0 held): a trip to town is due.", UpNext(empty));
        Assert.Equal("0 Mana Potions (kept for her recall).", AutopilotHostLogic.SuppliesOf(empty, null, null)[0]);
    }

    private static StockOutlook[] Outlooks(LogisticsCounters counters) => [.. Enumerable.Range(0, counters.LineCount).Select(counters.OutlookOf)];

    private static string UpNext(StockOutlook[] lines) => AutopilotHostLogic.NamedLine(lines) is >= 0 and var named ? AutopilotPlain.StockNext(lines[named]) : AutopilotPlain.Stocked;
}
