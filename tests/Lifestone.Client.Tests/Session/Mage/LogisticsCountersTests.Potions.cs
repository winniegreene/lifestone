using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The Mana Potion line as the counters hold it (<see cref="ManaPotionRule"/>): at or under the settings file's <c>potions_max_level</c> one line of <c>potions_to_carry</c> with no stop and no trip of its own; over it the line is
/// suspended and what is held is sold. The stamina dance's ditch does not touch it. Run 8's shape (the Quarters' stock, the dance covering her).
/// </summary>
public sealed partial class LogisticsCountersTests
{
    /// <summary>The Quarters with the line the rule gives a ground whose vendor sells the potion (no trip line, no stop line).</summary>
    private static HuntingGround RuleGround()
    {
        var ground = GroundCatalog.Get(Quarters);
        return ground with { Supplies = ground.Supplies with { Stock = [.. ManaPotionRule.WithLine(ground.Supplies.Stock, true)] } };
    }

    private static Pack PotionPack(int level, uint manaPotions = 0, PotionFigures? figures = null)
    {
        var ground = Ground(Quarters);
        var pack = new Pack([.. With(ground, ManaPotion, (int)manaPotions), .. Journey.DrinksDitchedShape.PackOf(Journey.DrinksDitchedShape.Table()).Select(p => (p.Key, (uint)p.Value))], burden: 100);
        Journey.DrinksDitchedShape.Qualities(pack.State);
        SaleDesk.For(pack.State).StateJob(null, Journey.DrinksDitchedShape.Table(), new Lifestone.Client.Session.Scenarios.Journey.JourneyFacts());
        pack.State.Self.Qualities.Ints[PlayerQualities.LevelProperty] = level;
        if (figures is { } f)
        {
            pack.State.OwnerFigures = OwnerFigures.Defaults with { Potions = f };
        }

        return pack;
    }

    /// <summary>The rule at levels 1, 14, 15 and 80, then with the two settings changed (max level 20, carry 5): the settings alone move it.</summary>
    [Theory]
    [InlineData(1, 14, 20, true, 20)]
    [InlineData(14, 14, 20, true, 20)]
    [InlineData(15, 14, 20, false, 0)]
    [InlineData(80, 14, 20, false, 0)]
    [InlineData(1, 20, 5, true, 5)]
    [InlineData(20, 20, 5, true, 5)]
    [InlineData(21, 20, 5, false, 0)]
    [InlineData(15, 20, 5, true, 5)]
    public void The_potion_line_is_the_carry_count_at_or_under_the_max_level_and_out_over_it(int level, int maxLevel, int carry, bool carried, int line)
    {
        var counters = new LogisticsCounters(RuleGround(), learnHolds: new LearnHolds(), componentNeeds: new ComponentNeeds());
        var i = IndexOf(counters, ManaPotion);
        var pack = PotionPack(level, figures: new PotionFigures(maxLevel, carry));

        counters.Check(pack.State);

        Assert.Equal((0, 0), (counters.TripUnderOf(i), counters.StopUnderOf(i))); // never a trip of its own, never a stop
        Assert.Equal(carried, ManaPotionRule.Carries(pack.State));
        Assert.Equal(line, ManaPotionRule.ToCarry(pack.State));
        Assert.Equal(!carried, counters.IsPotionOut(i));
        Assert.Equal(carried ? carry : ManaPotionRule.LineFor(pack.State).Keep, counters.LineAt(i).Keep);
    }

    [Fact]
    public void At_or_under_the_max_level_running_low_calls_no_trip_and_the_dance_does_not_ditch_the_potion()
    {
        var counters = new LogisticsCounters(RuleGround(), learnHolds: new LearnHolds(), componentNeeds: new ComponentNeeds());
        var verdict = counters.Check(PotionPack(level: 10, manaPotions: 1).State);

        Assert.True(counters.DrinksDitched); // the dance covers her: every other drink is ditched
        Assert.NotEqual(ManaPotion, verdict.Line?.Wcid ?? 0);
        Assert.False(counters.IsSuspended(IndexOf(counters, ManaPotion)));
    }

    [Fact]
    public void Over_the_max_level_the_potion_is_ditched_and_the_budget_sells_every_one_held()
    {
        var counters = new LogisticsCounters(RuleGround(), learnHolds: new LearnHolds(), componentNeeds: new ComponentNeeds());
        var verdict = counters.Check(PotionPack(level: AutopilotSettings.DefaultPotionsMaxLevel + 1, manaPotions: 3).State);

        Assert.NotEqual(ManaPotion, verdict.Line?.Wcid ?? 0);
        Assert.True(counters.IsSuspended(IndexOf(counters, ManaPotion)));

        var line = new PackLine(ManaPotion, "Mana Potion", PackLineKind.Stock, Held: 3, Keep: AutopilotSettings.DefaultPotionsToCarry, Floor: 0, Unit: 15, Drink: true); // burden 15 (SELECT value FROM weenie_properties_int WHERE object_Id = 379 AND type = 5)
        var out_ = Assert.Single(PackBudgetRule.Plan(10_000, 90, 100, 0, [line], null, ditchDrinks: false, potionsOut: true).Cuts);
        Assert.Equal((0, 3), (out_.Target, out_.Sell));
        var kept = Assert.Single(PackBudgetRule.Plan(10_000, 90, 100, 0, [line], null, ditchDrinks: false, potionsOut: false).Cuts);
        Assert.Equal(0, kept.Sell);
    }
}
