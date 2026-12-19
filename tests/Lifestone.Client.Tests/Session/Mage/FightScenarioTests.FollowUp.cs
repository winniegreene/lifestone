using Lifestone.Client.World;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Mage;

public sealed partial class FightScenarioTests
{
    [Theory]
    [InlineData(true, 0.9f, true)]
    [InlineData(false, 0.9f, false)]
    [InlineData(true, 0.02f, false)]
    public void Only_a_nonlethal_bolt_allows_the_next_cast_before_impact(bool optimize, float fraction, bool follows)
    {
        var (r, scenario, spells, targets) = Engaged();
        r.View.State.OwnerFigures = r.View.State.OwnerFigures with { OptimizeCombat = optimize };
        TuskerHealth(r, targets[0], fraction);
        BoltsFlySilently(r);
        UntilInTheWait(r, scenario);
        var count = spells.Count;
        var misses = scenario.Tally.Misses;
        r.Run(scenario, OneBoltFlight * 0.8, 0.05, () => spells.Count > count);
        Assert.Equal(follows, spells.Count > count);
        Assert.Equal(misses, scenario.Tally.Misses);
    }

    [Fact]
    public void A_late_resist_and_hit_each_retire_only_one_of_two_bolts()
    {
        var (r, scenario, _, targets) = Engaged();
        TuskerHealth(r, targets[0], 0.99f);
        BoltsFlySilently(r);
        UntilInTheWait(r, scenario);
        var start = r.Now;
        var misses = scenario.Tally.Misses;
        var name = r.Caster.Table[r.BoltAnswers.Last().Spell].Name;
        UntilInTheWait(r, scenario);
        Assert.True(r.Now - start < OneBoltFlight);
        Assert.True(r.View.State.Objects.TryGet(targets[0], out var target));
        var at = target.Position!.Value;
        var both = scenario.InFlightDamageOn(targets[0], at.ToGlobal(), r.Now);
        r.R.Raw(AceWireWriters.ServerMessage($"{Slave} resists your spell", 7));
        r.R.Tick();
        var left = scenario.InFlightDamageOn(targets[0], at.ToGlobal(), r.Now);
        Assert.InRange(left, double.Epsilon, both - double.Epsilon);
        Assert.True(left < both);
        Assert.Equal(misses + 1, scenario.Tally.Misses);
        r.R.Raw(AceWireWriters.ServerMessage($"You scorch {Slave} for 40 points with {name}.", 7));
        r.R.Tick();
        Assert.Equal(0, scenario.InFlightDamageOn(targets[0], at.ToGlobal(), r.Now));
        Assert.Equal(misses + 1, scenario.Tally.Misses);
    }

    [Fact]
    public void A_cheap_finisher_is_one_cast_only_and_does_not_lower_the_bolt_line()
    {
        var (r, scenario, spells, targets) = Engaged();
        var top = r.BoltAnswers.First().Spell;
        var before = spells.Count;
        TuskerHealth(r, targets[0], 0.02f);
        var first = FirstAfter(r, scenario, spells, before);
        Assert.Equal(WarSpellData.BoltLineIds["fire"][0], first);
        Assert.True(r.Caster.Table[first].BaseMana < r.Caster.Table[top].BaseMana);
        Assert.Equal(top, scenario.SpellId);
        TuskerHealth(r, targets[0], 1);
        Assert.Equal(top, FirstAfter(r, scenario, spells, spells.Count));
    }
}
