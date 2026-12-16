using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Xunit;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The Facility Hub Portal Gem skips the Town Network, where Uziz's archmage is reached from (<see cref="HubGemRule"/>): a town stock stop due at the door keeps the portals, and with no stop due the gem is used as before.
/// </summary>
public sealed partial class TownStockStopTests
{
    private static string Gem => "use:" + RungRig.HubGemGuid.ToString("X8", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The Burrow with the Gold and Pyreal Scarab lines of Uziz's archmage and no other town stock.</summary>
    private static HuntingGround ScarabBurrow => Burrow with { TownStock = [.. Burrow.TownStock.Where(l => l.Vendor.Wcid == 1824)] };

    [Fact]
    public void A_due_scarab_stop_at_Uziz_keeps_the_portals_and_is_made_with_a_held_hub_gem()
    {
        var t = UzizRig(coins: 400_000, levelV: true, hubGem: true);
        var context = t.Context(ScarabBurrow);

        var (run, status) = t.RunStation(new RungChangeStation(), context);

        var tail = string.Join(" | ", t.Lines("town_stock").Select(l => l.Length > 400 ? l[..400] : l));
        Assert.True(status == ScenarioStatus.Succeeded, run.VerdictFields() + " | " + tail);
        Assert.DoesNotContain(Gem, t.Events);
        var uses = t.Events.Where(e => e.StartsWith("use:", StringComparison.Ordinal)).ToList();
        Assert.True(uses.Take(4).SequenceEqual([Use("holtburg-to-network"), Use("network-to-uziz"), Use("uziz-to-network"), Use("network-to-facility-hub")]), string.Join(' ', uses));
        Assert.Contains(t.R.H.Log.Lines, l => l.Contains("town_stock: town=Uziz vendor=1824 wares=687", StringComparison.Ordinal));
        Assert.Contains(t.R.H.Log.Lines, l => l.Contains("rung_change plan:", StringComparison.Ordinal) && l.Contains("hub gem: not planned, the town stock stop at Archmage Sammam al-Ashiz in Uziz (Gold Scarab) is due at town-network, which the gem skips: the portals", StringComparison.Ordinal));
    }

    [Fact]
    public void With_the_scarabs_at_their_keep_no_stop_is_due_and_the_hub_gem_is_used()
    {
        var t = UzizRig(coins: 400_000, levelV: true, gold: 100, hubGem: true);
        var context = t.Context(ScarabBurrow);

        var (run, status) = t.RunStation(new RungChangeStation(), context);

        Assert.True(status == ScenarioStatus.Succeeded, run.VerdictFields() + " | " + string.Join(" | ", t.R.H.Log.Lines.TakeLast(12)));
        Assert.Contains(Gem, t.Events);
        Assert.DoesNotContain(Use("network-to-uziz"), t.Events);
        Assert.Empty(t.Lines("town_stock: town="));
    }
}
