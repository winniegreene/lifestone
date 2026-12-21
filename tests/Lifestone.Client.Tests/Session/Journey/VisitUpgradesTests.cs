using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Tests.Session.Journey;

public sealed class VisitUpgradesTests
{
    [Fact]
    public void Only_an_already_wanted_carrier_gets_the_one_way_route()
    {
        var ordinary = new FightOptions
        {
            Ground = "tusker-abode",
            Want = [22430],
            WantCarriers = [new WantCarrier(22601, 22430, 1, "Redeemer Tusk")],
        };
        var upper = ordinary.GroundProfile;
        Assert.NotNull(upper.TrophyRoute);
        Assert.Same(upper.TrophyRoute, (ordinary with { Until = new FightUntil(22430, 1, null) }).GroundProfile);
        Assert.Same(upper.TrophyRoute, (ordinary with { CollectBeforeLeaving = true }).GroundProfile);
        Assert.Same(upper, (ordinary with { Until = new FightUntil(99, 1, null) }).GroundProfile);
        Assert.Same(upper, (ordinary with { CollectBeforeLeaving = true, Want = [] }).GroundProfile);
    }

    [Fact]
    public void Only_the_two_planned_upgrades_at_their_own_counters_and_tiers()
    {
        var catalog = ScrivenerCatalog.Default;
        var choices = new[]
        {
            new LearnNeed(catalog.Line("Frost Bane")!, 0, null, LearnNeedKind.Later, "", []),
            new LearnNeed(catalog.Line("Drain Health Other")!, 4, catalog.Spell(1240), LearnNeedKind.Known, "", []),
            new LearnNeed(catalog.Line("Acid Bane")!, 0, null, LearnNeedKind.Later, "", []),
        };
        foreach (var id in new uint[] { 1527, 1241 })
        {
            var seller = catalog.Spell(id)!.Sellers.First().VendorWcid;
            var tier = new HashSet<int> { 5 };
            Assert.Equal(id, Assert.Single(ResupplyRun.VisitUpgrades(catalog, choices, seller, tier, _ => false)).SpellId);
            Assert.Empty(ResupplyRun.VisitUpgrades(catalog, choices, 0, tier, _ => false));
            Assert.Empty(ResupplyRun.VisitUpgrades(catalog, choices, seller, new HashSet<int> { 4 }, _ => false));
            Assert.Empty(ResupplyRun.VisitUpgrades(catalog, choices, seller, tier, known => known == id));
        }
    }

    [Fact]
    public void The_level_28_operating_coin_pays_both_without_breaking_a_note_or_spending_funded_rent()
    {
        var reserve = new EverySpellReserve(151210, 0, 2100000, 70000, "level 28");
        Assert.True(ResupplyRun.VisitBudget(226684, 310000, reserve) >= 20000);
        Assert.Equal(0, ResupplyRun.VisitBudget(70000, 310000, reserve));
        Assert.Equal(0, ResupplyRun.VisitBudget(200000, 0, reserve));
        Assert.Equal(0, ResupplyRun.VisitBudget(221210, 2100000, reserve));
        Assert.Equal(0, ResupplyRun.VisitBudget(321210, 0, reserve with { Villa = 100000 }));
    }
}
