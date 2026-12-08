using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The way out's Mana Potion under the stamina dance's ditch (the owner's ruling of 2026-11-24, docs/autopilot-rules.md, "The way out has no mana reserve", which wins over the ditch of 2026-11-14 for that one potion): while the potion
/// rule keeps one for Lifestone Recall, its line is exempt from the ditch. It keeps 1: a trip when she holds none, a buy up to 1, none sold. Every other drink is ditched as before. A trip that did not bring it sets the line aside for
/// the buff cycle (<see cref="LogisticsCounters.KeptPotionAside"/>), so no trip is called for it again and again. Run 8's shape (the Quarters' stock, the dance covering her) with Lifestone Recall in her book.
/// </summary>
public sealed partial class LogisticsCountersTests
{
    private static Pack KeptPotionPack(int level, uint manaPotions = 0)
    {
        var pack = RunEight(dance: true);
        pack.State.Self.Spellbook.Learn(RecallHome.LifestoneRecallSpell);
        pack.State.Self.Qualities.Ints[PlayerQualities.LevelProperty] = level;
        if (manaPotions > 0)
        {
            var ground = Ground(Quarters);
            pack = new Pack([.. With(ground, ManaPotion, (int)manaPotions), .. Journey.DrinksDitchedShape.PackOf(Journey.DrinksDitchedShape.Table()).Select(p => (p.Key, (uint)p.Value))], burden: 100);
            Journey.DrinksDitchedShape.Qualities(pack.State);
            SaleDesk.For(pack.State).StateJob(null, Journey.DrinksDitchedShape.Table(), new Lifestone.Client.Session.Scenarios.Journey.JourneyFacts());
            pack.State.Self.Spellbook.Learn(RecallHome.LifestoneRecallSpell);
            pack.State.Self.Qualities.Ints[PlayerQualities.LevelProperty] = level;
        }

        return pack;
    }

    [Fact]
    public void Under_the_potion_rule_the_kept_mana_potion_is_exempt_from_the_ditch_and_its_line_keeps_one()
    {
        var counters = new LogisticsCounters(Ground(Quarters), learnHolds: new LearnHolds(), componentNeeds: new ComponentNeeds());

        var none = counters.Check(KeptPotionPack(level: 25).State);
        Assert.True(counters.DrinksDitched); // the dance covers her: every other drink is ditched
        Assert.Equal(1, counters.KeptPotions);
        Assert.Equal((LogisticsKind.Trip, LogisticsCause.StockLow, ManaPotion), (none.Kind, none.Cause, none.Line?.Wcid ?? 0)); // none held: a trip for it
        Assert.False(counters.IsSuspended(IndexOf(counters, ManaPotion)));

        var noneKit = StartupAudit.ReadKit(KeptPotionPack(level: 25).State, Ground(Quarters), counters);
        Assert.Contains("Mana Potion 0<1", noneKit.Low); // the start audit reads the counters' own line: a trip for the one kept
        Assert.True(noneKit.TripDue);

        var onePack = KeptPotionPack(level: 25, manaPotions: 1);
        var one = counters.Check(onePack.State);
        Assert.NotEqual(ManaPotion, one.Line?.Wcid ?? 0); // one held: no trip for it, though the profile's trip line is 2

        // One decision for every reader of the line (try 5, 2026-11-25 23:38:17 UTC: the start audit called a trip for "Mana Potion 1<10" and the trip's cut keep stood at the trip line 10, so its buy list took 9, while the counters kept 1)
        var i = IndexOf(counters, ManaPotion);
        Assert.Equal((1, 0), (counters.TripUnderOf(i), counters.StopUnderOf(i))); // the kept count, never over the profile's stop line 0
        var kit = StartupAudit.ReadKit(onePack.State, Ground(Quarters), counters);
        Assert.DoesNotContain(kit.Short.Concat(kit.Low), s => s.StartsWith("Mana Potion", StringComparison.Ordinal));
        Assert.True(counters.CutKeep(i, 1)); // the visit's budget cut to the kept one
        Assert.Equal(1, counters.LineAt(i).Keep); // not the trip line 2: the buy list buys none over the one held
        counters.UncutKeeps();

        // The budget under the ditch: the potion's target is the kept one, no more is bought and the one held is not sold; with three held, two are sold.
        var line = new PackLine(ManaPotion, "Mana Potion", PackLineKind.Stock, Held: 3, Keep: 5, Floor: 0, Unit: 15, Drink: true); // burden 15 (SELECT value FROM weenie_properties_int WHERE object_Id = 379 AND type = 5)
        var cut = Assert.Single(PackBudgetRule.Plan(10_000, 90, 100, 0, [line], null, ditchDrinks: true, keptPotions: 1).Cuts);
        Assert.Equal((1, 2), (cut.Target, cut.Sell));
        var ditched = Assert.Single(PackBudgetRule.Plan(10_000, 90, 100, 0, [line], null, ditchDrinks: true).Cuts); // none kept (the pound rule): every one held is sold, as before
        Assert.Equal((0, 3), (ditched.Target, ditched.Sell));
    }

    [Fact]
    public void The_kept_potions_trip_names_the_one_kept_as_its_line_not_the_profiles_trip_line()
    {
        var counters = new LogisticsCounters(Ground(Quarters), learnHolds: new LearnHolds(), componentNeeds: new ComponentNeeds());

        var verdict = counters.Check(KeptPotionPack(level: 25).State);

        var i = IndexOf(counters, ManaPotion);
        Assert.True(counters.ProfileLineAt(i).TripUnder > 1); // the profile's own line, which the panel used to print
        Assert.Equal((LogisticsCause.StockLow, ManaPotion, 0, 1), (verdict.Cause, verdict.Line?.Wcid ?? 0, verdict.Held, verdict.Threshold));
        Assert.Equal("Mana Potion: 0 held, under its trip line 1", verdict.Reason);
        var outlook = counters.OutlookOf(i);
        Assert.Equal((StockRule.KeptForRecall, 1, StockCall.Due), (outlook.Rule, outlook.Under, outlook.Call));
    }

    [Fact]
    public void Under_the_pound_rule_the_mana_potion_is_ditched_as_every_drink()
    {
        var counters = new LogisticsCounters(Ground(Quarters), learnHolds: new LearnHolds(), componentNeeds: new ComponentNeeds());

        var verdict = counters.Check(KeptPotionPack(level: 32).State); // Mana Conversion trained (the shape's): the pound rule keeps none

        Assert.Equal(0, counters.KeptPotions);
        Assert.NotEqual(ManaPotion, verdict.Line?.Wcid ?? 0);
        Assert.True(counters.IsSuspended(IndexOf(counters, ManaPotion)));
    }

    [Fact]
    public void A_kept_potion_set_aside_after_a_trip_that_did_not_bring_it_calls_no_trip_again_that_cycle()
    {
        var counters = new LogisticsCounters(Ground(Quarters), learnHolds: new LearnHolds(), componentNeeds: new ComponentNeeds());
        var pack = KeptPotionPack(level: 25);
        Assert.Equal(ManaPotion, counters.Check(pack.State).Line?.Wcid ?? 0);

        counters.KeptPotionAside = true; // the autopilot's check after the trip that did not bring it (AutopilotScenario.KeptPotionCheckAfter)

        Assert.NotEqual(ManaPotion, counters.Check(pack.State).Line?.Wcid ?? 0);
        Assert.True(counters.IsSuspended(IndexOf(counters, ManaPotion)));

        counters.KeptPotionAside = false; // the next buff cycle reads it again
        Assert.Equal(ManaPotion, counters.Check(pack.State).Line?.Wcid ?? 0);
    }
}
