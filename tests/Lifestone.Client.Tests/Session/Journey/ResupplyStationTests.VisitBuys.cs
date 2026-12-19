using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// What the town visit buys (docs/autopilot-rules.md, "The town visit's order", step 6): each stock line to the largest keep among the grounds she can reach, a gate's scroll she cannot read yet bought and carried, and the
/// rest buys the sales pay for (see also <c>A_thin_purse_plans_the_buys_before_the_sale_and_the_scroll_it_cannot_pay_is_bought_at_its_stop_after_the_sale</c>).
/// </summary>
public sealed partial class ResupplyStationTests
{
    [Fact]
    public void The_visit_buys_each_line_to_the_largest_keep_of_the_grounds_she_can_reach_never_the_sum()
    {
        var home = new Home(Den, 2_000_000, held: l => l.TripUnder - 1);
        var taper = home.Ground.Supplies.Stock.First(l => home.Ground.VendorSelling(l.Wcid) is not null);
        var wide = home.Ground with { Key = "den-wide", Supplies = home.Ground.Supplies with { Stock = [.. home.Ground.Supplies.Stock.Select(l => l.Wcid == taper.Wcid ? l with { Keep = l.Keep + 100 } : l)] } };
        var run = home.Start(new ResupplyOptions(Memory: home.Memory, Reach: [new ReachGround(wide, "the rung read's next ground")]));

        Assert.Equal(ScenarioStatus.Succeeded, home.Run(run, 4_000));

        var held = taper.TripUnder - 1;
        var bought = run.BuyList.Single(b => b.Line.Wcid == taper.Wcid);
        Assert.Equal(taper.Keep + 100 - held, bought.Count); // the larger keep, not (keep - held) + (keep + 100 - held)
        Assert.True(home.Logged("town visit: the buys are for the union of 2 ground(s): "));
        Assert.True(home.Logged($"town visit: union: {taper.Name}: keep {taper.Keep} on {home.Ground.Key}, {taper.Keep + 100} on den-wide (the rung read's next ground): the larger, not the sum"));
        Assert.Empty(TownVisitRoute.WalkedTwice(run.WalkedTo));
    }

    [Fact]
    public void A_gate_scroll_of_an_untrained_school_is_never_bought_and_one_of_a_trained_school_is()
    {
        var home = new Home("holtburg-redoubt", 200_000, notes: false, description: GateClimber(10, 1));
        StockScriveners(home);

        var run = home.Start(new ResupplyOptions(Memory: home.Memory));

        Assert.Equal(ScenarioStatus.Succeeded, home.Stations.Run(run, 4_000, pump: home.Shops.Pump));

        var armour = ScrivenerCatalog.Default.Spells.Single(s => s.SpellId == 1310); // Armor Self IV is Life Magic, untrained here (the owner, 2026-12-12): the gate waits for the school's training, nothing is bought
        Assert.True(home.Logged("the burrow gate wants Armor Self IV (1310), not in her book: LifeMagic is not trained, so no scroll is bought; the gate waits for the school's training"));
        Assert.DoesNotContain(run.BuyList, b => b.Line.Wcid == armour.ScrollWcid);
        Assert.Equal(0, GearInventory.CountOf(home.Vendor.State, [], armour.ScrollWcid));
        Assert.False(home.Vendor.State.Self.Spellbook.Knows(1310));

        // a gate scroll of the trained school (Item Enchantment) is bought as before
        var impenetrability = ScrivenerCatalog.Default.Spells.Single(s => s.SpellId == 1483);
        Assert.True(home.Logged("the burrow gate wants Impenetrability III (1483), not in her book: bought at Holtburg"));
        Assert.Contains(run.BuyList, b => b.Line.Wcid == impenetrability.ScrollWcid);
        Assert.True(run.ScrollsBought >= 1);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Gate_supplements_follow_the_same_active_cover_as_the_cash_quote(bool covered)
    {
        var mage = GateClimber(10, 1);
        var trained = mage with { Skills = [.. mage.Skills, new SkillDesc(MageTemplate.LifeMagic, 65, 1, 2u, 0, 0u, 0, 0)] };
        var home = new Home("tusker-retreat", 60_000, notes: false, description: trained);
        BuffBotCover.For(home.Vendor.State).Set(covered, "the current round");
        StockScriveners(home);
        var run = home.Start(new ResupplyOptions(Memory: home.Memory));

        Assert.Equal(ScenarioStatus.Succeeded, home.Stations.Run(run, 4000, pump: home.Shops.Pump));
        foreach (var id in new uint[] { 1310, 1021 })
        {
            var scroll = ScrivenerCatalog.Default.Spells.Single(s => s.SpellId == id).ScrollWcid;
            Assert.Equal(!covered, run.BuyList.Any(b => b.Line.Wcid == scroll));
        }

        Assert.Contains(run.BuyList, b => b.Line.Wcid == ScrivenerCatalog.Default.Spells.Single(s => s.SpellId == 1483).ScrollWcid);
    }

    private static void StockScriveners(Home home)
    {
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
    }
}
