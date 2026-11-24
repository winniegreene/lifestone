using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.ServerTools;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The buff bot's fee ware on the way out (the owner's rulings of 2026-11-23: she carries a lot of Platinum Scarabs, one lot a visit): at level 74 the stop at Uziz buys the Gold Scarab line first, then one lot of the fee's
/// ware at the keep it reads, and the fee's cap, the purse less the coin floor and the villa's reserve, is lowered by what the Gold Scarab line spent first at the same counter.
/// </summary>
public sealed partial class TownStockStopTests
{
    [Fact]
    public void The_way_out_buys_one_lot_of_the_fees_ware_after_an_earlier_line_at_Sammam_and_never_into_the_villas_reserve()
    {
        var t = new RungRig(level: 74, spells: [(ushort)FlameBoltV]);
        t.Caster.Table[FlameBoltV] = t.Caster.Table[FlameBoltV] with { Formula = [5, 0, 0, 0, 0, 0, 0, 0] }; // the Gold Scarab's line is due
        t.Portals(Routes, "holtburg-to-network", "network-to-facility-hub", "hub-burrow", "network-to-dryreach", "dryreach-to-network", "network-to-uziz", "uziz-to-network");
        t.Entry(BurrowEntry, Burrow);
        t.R.Raw(AceWireWriters.PrivateUpdatePropertyInt(1, PlayerQualities.CoinValueProperty, 10_000_000));
        t.R.Tick();
        var context = t.Context(Burrow);
        context.Facts.EverySpellVilla = true;
        context.Facts.BuffBotOn = () => true;

        // The purse that leaves the Gold Scarab line's 77,500 and ten of the fee's ware past the coin floor and the villa's reserve (read as the stop reads them).
        var fixedCost = 10_000_000 - BuffBotFee.KeepFor(Burrow, t.R.H.State, context.Facts, context.Spells).Budget;
        var coins = (int)(fixedCost + 77_500 + (10 * 15_500) + 1_000);
        t.R.Raw(AceWireWriters.PrivateUpdatePropertyInt(2, PlayerQualities.CoinValueProperty, coins));
        t.R.Tick();
        var keep = BuffBotFee.KeepFor(Burrow, t.R.H.State, context.Facts, context.Spells);
        Assert.Equal((BuffBotFee.BaseKeep, 77_500L + 155_000 + 1_000), (keep.Keep, keep.Budget)); // under the larger keep's test
        Assert.True(keep.Budget / 15_500 > 10); // the cap alone, not lowered, would buy 15

        var (run, status) = t.RunStation(new RungChangeStation(), context);

        var tail = string.Join(" | ", t.Lines("town_stock").Select(l => l.Length > 600 ? l[..600] : l));
        Assert.True(status == ScenarioStatus.Succeeded, run.VerdictFields() + " | " + tail);
        Assert.Contains(t.R.H.Log.Lines, l => l.Contains("town_stock: check before: in town-network", StringComparison.Ordinal)
            && l.Contains("0 Gold Scarab held, under the trip line 40: buys 100 of the 100 to the keep 100 at Archmage Sammam al-Ashiz in Uziz, 77500 pyreals", StringComparison.Ordinal)
            && l.Contains("0 Platinum Scarab held, under the trip line 4: buys 10 of the 25 of one lot toward the keep 100 at Archmage Sammam al-Ashiz in Uziz, 155000 pyreals at 15500 each", StringComparison.Ordinal));
        Assert.Contains(t.R.H.Log.Lines, l => l.Contains("town_stock: town=Uziz vendor=1824 wares=687+8897 asked=100+10 ", StringComparison.Ordinal));
        Assert.Contains(t.R.H.Log.Lines, l => l.Contains("town_stock: Platinum Scarab at Archmage Sammam al-Ashiz in Uziz: keep 100: her spare money ", StringComparison.Ordinal));
        Assert.Contains(t.R.H.Log.Lines, l => l.Contains("town_stock: Platinum Scarab: one lot a visit: 25 (at most 25): she holds 0, toward the keep 100", StringComparison.Ordinal));
    }
}
