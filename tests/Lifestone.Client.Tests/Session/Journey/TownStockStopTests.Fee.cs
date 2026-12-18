using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.ServerTools;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The buff bot's fee ware on the way out (the owner's rulings of 2026-12-17): at level 74 the stop at Uziz buys the Gold Scarab line first, then the stock the fee's ware needs, and the fee's cap, the purse less the coin
/// floor and the villa's reserve, is lowered by what the Gold Scarab line spent first at the same counter. What is over the stock she needs is bought only from spare money.
/// </summary>
public sealed partial class TownStockStopTests
{
    [Fact]
    public void The_way_out_buys_the_stock_the_fees_ware_needs_after_an_earlier_line_at_Sammam_and_never_into_the_villas_reserve()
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

        // The purse that leaves the Gold Scarab line's 20 and the fee ware's 20 past the coin floor and the villa's reserve (read as the stop reads them), and one more of the ware that the cap alone would buy.
        var fixedCost = 10_000_000 - BuffBotFee.KeepFor(Burrow, t.R.H.State, context.Facts, context.Spells).Budget;
        var coins = (int)(fixedCost + (20 * 775) + (20 * 15_500) + 1_000);
        t.R.Raw(AceWireWriters.PrivateUpdatePropertyInt(2, PlayerQualities.CoinValueProperty, coins));
        t.R.Tick();
        var keep = BuffBotFee.KeepFor(Burrow, t.R.H.State, context.Facts, context.Spells);
        Assert.Equal((BuffBotFee.Keep, (20L * 775) + (20 * 15_500) + 1_000), (keep.Keep, keep.Budget));
        Assert.True(keep.Budget / 15_500 > 20); // the cap alone, not lowered, would buy 21

        var uziz = Burrow.TownStock.Where(l => l.Town == "Uziz").ToList();
        var plan = TownStock.StopPlan(uziz, Burrow, t.R.H.State, context.Facts, context.Spells, ditch: false, danceWhy: null).Verdicts;
        var gold = plan.Single(v => v.Line.Wcid == GoldScarab);
        var platinum = plan.Single(v => v.Line.Wcid == BuffBotWire.FeeWcid);
        Assert.Equal((TownStockKind.Due, TownStockKind.Due), (gold.Kind, platinum.Kind));
        Assert.True(gold.Count >= 20, gold.Why);
        Assert.True(platinum.Count >= 20 && platinum.Cost <= keep.Budget - gold.Cost, platinum.Why); // the cap, lowered by the Gold line's spend, still pays the stock she needs and no more than it

        var (run, status) = t.RunStation(new RungChangeStation(), context);

        var tail = string.Join(" | ", t.Lines("town_stock").Select(l => l.Length > 600 ? l[..600] : l));
        Assert.True(status == ScenarioStatus.Succeeded, run.VerdictFields() + " | " + tail);
        Assert.Contains(t.R.H.Log.Lines, l => l.Contains("town_stock: check before: in town-network", StringComparison.Ordinal)
            && l.Contains("0 Gold Scarab held, under the trip line 20: buys", StringComparison.Ordinal)
            && l.Contains("0 Platinum Scarab held, under the trip line 20: buys", StringComparison.Ordinal));
        Assert.Contains(t.R.H.Log.Lines, l => l.Contains("town_stock: town=Uziz vendor=1824 wares=687+8897 asked=" + gold.Count + "+" + platinum.Count + " ", StringComparison.Ordinal));
        Assert.Contains(t.R.H.Log.Lines, l => l.Contains("town_stock: Platinum Scarab at Archmage Sammam al-Ashiz in Uziz: keep 100 (platinum_scarab_keep) at 15500: her spare money ", StringComparison.Ordinal));
        Assert.Contains(t.R.H.Log.Lines, l => l.Contains("town_stock: Platinum Scarab: she holds 0, buying ", StringComparison.Ordinal));
    }
}
