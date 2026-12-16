using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The visit's one allotment (docs/session.md, "The town visit's order", the allotment). Live, sprint m6r16, 13:41 UTC: a purse of 10,000, the healer's stop (6 of 7) spent 3,902 on Mana Potions to their keep and Archmage Cindrue,
/// the last stop, arrived with 4 and left the scarabs under their trip lines. The coin is allotted once over every stop, in strict tiers, whichever stop comes first.
/// </summary>
public sealed partial class ResupplyStationTests
{
    private static ResupplyBuy AllotBuy(string name, uint wcid, int count, int held, int tripUnder, int keep = 99) => new(new StockLine(wcid, name, keep, tripUnder, 0), new GroundVendor("V", 1, 1, 0, default, 0, null, 0, []), held, count);

    /// <summary>The Redoubt's home with the town's scriveners placed and stocked (the catalog's scriveners are not Home's vendors).</summary>
    private static Home ScrivenerHome(long coins, int level)
    {
        var home = new Home("holtburg-redoubt", (int)coins, held: _ => 0, notes: false, description: GateClimber(level, 120));
        uint row = 0x80009000;
        foreach (var scrivener in home.Ground.Scriveners)
        {
            home.Vendor.PlaceAt(scrivener.Guid, scrivener.Name, scrivener.Cell, scrivener.Point, 3f, scrivener.Wcid);
            var shop = home.Shops.Add(scrivener.Guid, ScrivenerMask);
            foreach (var ware in scrivener.Sells)
            {
                shop.Rows.Add((-1, ++row, ware.Name, ware.Wcid, WritableType, ware.Price));
            }
        }

        return home;
    }

    [Fact]
    public void The_replay_of_the_first_trip_with_scrolls_due_and_the_healer_before_Cindrue_leaves_every_stock_line_at_its_trip_line()
    {
        var home = ScrivenerHome(10_000, 6);
        var shirt = home.Own("Shirt", 130, ClothingType, 100);
        var run = home.Start(new ResupplyOptions(Loot: true, Gear: true, Kept: () => [shirt], Memory: home.Memory));

        var status = home.Stations.Run(run, 8_000, pump: home.Shops.Pump);

        var town = string.Join("\n", home.Lines.Where(l => l.Contains("allotment", StringComparison.Ordinal) || l.Contains("town visit", StringComparison.Ordinal) || l.Contains("WARNING", StringComparison.Ordinal) || l.Contains("purse", StringComparison.Ordinal)));
        Assert.NotEqual(ScenarioStatus.Running, status); // the harness cannot wield a Wand: the trip ends in the no-caster stop after the visit, which is not under test
        Assert.True(run.Failure is null || run.Failure.StartsWith("no-caster", StringComparison.Ordinal), run.Failure);
        Assert.Equal([], home.Ground.Supplies.Stock.Where(l => home.Ground.VendorSelling(l.Wcid) is not null && GearInventory.CountOf(home.Vendor.State, [], l.Wcid) < l.TripUnder).Select(l => l.Name));
        var coin = home.Vendor.State.Self.Qualities.CoinValue;
        var idle = home.Ground.Supplies.Stock.Where(l => home.Ground.VendorSelling(l.Wcid) is not null && GearInventory.CountOf(home.Vendor.State, [], l.Wcid) < l.Keep && (home.Ground.PriceOf(l.Wcid) ?? 0) <= coin).Select(l => l.Name);
        Assert.True(!idle.Any(), $"coin {coin} idles while {string.Join(", ", idle)} is under its keep\n" + town); // no coin idles while a keep is short (the notes are not bought here)
        Assert.False(home.Logged("WARNING: town visit: check after"), town);
    }

    [Fact]
    public void A_purse_that_pays_the_trip_lines_and_not_the_keeps_leaves_every_stock_line_at_its_trip_line_whichever_vendor_is_first()
    {
        var home = new Home(Den, 10_000, held: _ => 0, notes: false, description: ReadBook(), ground: SprintDen());
        var shirt = home.Own("Shirt", 130, ClothingType, 100); // a sale is expected, so every line is planned; its coin is next to nothing
        var run = home.Start(new ResupplyOptions(Loot: true, Kept: () => [shirt], Memory: home.Memory), MixedDenSpells);

        Assert.Equal(ScenarioStatus.Succeeded, home.Run(run, 8_000));

        var town = string.Join("\n", home.Lines.Where(l => l.Contains("allotment", StringComparison.Ordinal) || l.Contains("WARNING", StringComparison.Ordinal) || l.Contains("rest-buys", StringComparison.Ordinal)));
        Assert.True(home.Logged("town visit: allotment (before the first stop), tier 1, every stock line to its trip line"), town);
        foreach (var line in home.Ground.Supplies.Stock.Where(l => home.Ground.VendorSelling(l.Wcid) is not null && l.Wcid != 20630))
        {
            Assert.True(GearInventory.CountOf(home.Vendor.State, [], line.Wcid) >= line.TripUnder, $"{line.Name} is held {GearInventory.CountOf(home.Vendor.State, [], line.Wcid)}, under its trip line {line.TripUnder}\n" + town);
        }

        Assert.False(home.Logged("WARNING: town visit: check after"), town);
        Assert.Empty(TownVisitRoute.WalkedTwice(run.WalkedTo));
    }

    [Fact]
    public void The_allotment_pays_the_tiers_in_order_over_every_stop_and_the_order_of_the_parts_changes_nothing()
    {
        var trip = AllotBuy("Iron Scarab", 1, 3, 0, 3);
        var keep = AllotBuy("Mana Potion", 2, 47, 3, 3);
        var scroll = AllotBuy("Scroll", 3, 1, 0, 1);
        AllotPart[] parts = [new(keep, AllotTier.Keep, 47, 230), new(scroll, AllotTier.Scroll, 1, 1_000), new(trip, AllotTier.TripLine, 3, 68)];

        var got = VisitAllotment.Allot(parts, 1_500);
        var reversed = VisitAllotment.Allot([.. parts.Reverse()], 1_500);

        Assert.Equal([1, 1, 3], got); // keep, scroll, trip line: the keep gets what the tiers before it leave, (1,500 - 204 - 1,000) / 230 = 1
        Assert.Equal([3, 1, 1], reversed);
    }
}
