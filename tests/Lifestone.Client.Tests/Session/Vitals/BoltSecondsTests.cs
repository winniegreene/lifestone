using System.Globalization;
using System.Text.RegularExpressions;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Tests.Session.Autopilot;
using Lifestone.Client.Tests.Session.Mage;
using Xunit;

namespace Lifestone.Client.Tests.Session.Vitals;

/// <summary>
/// One owner for the seconds a bolt takes: the cast cycle meter. The sprint's r6 log reads "measured cast cycle 3.40 s over 1232 casts, not the estimate 2.70 s" (the fight's picker), while the vitals guard's race, the target
/// switch and her sheet's fallback each read the 2.70 s estimate (EffectSeconds of a bolt and the cast overhead) or a measure of their own.
/// </summary>
public sealed class BoltSecondsTests
{
    private const double Cycle = 3.40; // the meter's measure in r6 (cache/m6/sprint/run-fresh-m6r6/one-window.log)

    [Fact]
    public void The_seed_is_the_bolt_gesture_and_the_overhead_and_offline_it_is_the_answer()
    {
        Assert.Equal(WarSpellData.EffectSeconds(WarKind.Bolt) + new WarPickSettings().CastOverheadSeconds, CastCycleMeter.BoltSeed, 9);
        Assert.Equal(CastCycleMeter.BoltSeed, KillRate.DerivedBoltSeconds, 9);
        Assert.Equal(CastCycleMeter.BoltSeed, CastCycleMeter.BoltSecondsOf(null, _ => true, out var measured), 9);
        Assert.False(measured);
        Assert.Equal(CastCycleMeter.BoltSeed, new HerTables(_ => null).BoltSeconds, 9);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_guard_s_race_and_her_sheet_s_fallback_read_the_meter_measured_or_its_seed(bool measuredCycle)
    {
        var rig = new FightManaTests.Rig(mana: 300, stamina: 200, knowsDrain: true);
        rig.Caster.ManaRegenPerSecond = 0;
        AutopilotF30Tests.Settle(rig);
        rig.Caster.SetHealth(150);
        rig.R.Tick();
        var state = rig.View.State;
        var bolt = ArenaProfile.LineNamed("Flame Bolt")!.Spells[^1].Id;
        if (measuredCycle)
        {
            var meter = CastCycleMeter.For(state);
            for (var i = 0; i <= CastCycleMeter.MinCasts; i++)
            {
                meter.Sent(bolt, i * Cycle); // each landed on its first try and the next followed 0.4 s after its end
                meter.Ended(bolt, true, (i * Cycle) + Cycle - 0.4);
            }
        }

        var expected = measuredCycle ? Cycle : CastCycleMeter.BoltSeed;
        using var watch = new HostileWatch(rig.View, rig.Fight.GroundProfile, 20);
        var guard = new AutopilotVitalsGuard(rig.Caster.Table, rig.Fight.GroundProfile, new AutopilotOptions(), 0.9, watch, rig.Log);
        Assert.True(guard.Race(rig.View, rig.Now, out var input, out _));
        Assert.Equal(expected, input.BoltSeconds, 9);

        var tables = new HerTables(id => rig.Caster.Table.TryGetValue(id, out var info) ? info : null); // no server seconds: the fallback
        Assert.Equal(expected, tables.WithBoltCycle(state).BoltSeconds, 9);
        var her = HerSheetLive.FromState(state, tables, rig.Now);
        Assert.NotEmpty(her.Bolts);
        Assert.All(her.Bolts, b => Assert.Equal(expected, b.CastSeconds, 9));
        Assert.Contains(HerSheet.CastSecondsTodo, her.Todos);
    }

    /// <summary>
    /// A bolt of a known level: its own measured cycle, else her War Magic's pooled, else the ladder's row at its level, which takes the flat seed's place (the audit's BOLT-1). r6 priced Ilservian's Flame at the row's 4.31 s
    /// while the meter held 3.21 s over 426 casts ("a kill 21.4 s (seed) 3.46 bolts", 02:24:46.862).
    /// </summary>
    [Theory]
    [InlineData("own", 7, 3.21, BoltCycleFrom.Spell, 4)]
    [InlineData("pooled", 7, 3.27, BoltCycleFrom.Pooled, 6)] // the other bolt's 4 at 3.30 and this bolt's 2 at 3.21: under MinCasts of its own, the pool answers
    [InlineData("none", 7, 4.31, BoltCycleFrom.Seed, 0)] // war-mage.json cast_seconds_bolt, row VII
    [InlineData("none", 5, 3.53, BoltCycleFrom.Seed, 0)] // row V
    [InlineData("offline", 7, 4.31, BoltCycleFrom.Seed, 0)]
    public void A_bolt_at_a_level_is_its_own_cycle_then_the_pool_then_the_ladders_row(string measured, int level, double expected, BoltCycleFrom from, int count)
    {
        var rules = LadderLoader.WarMage.VitalsPolicy;
        var line = ArenaProfile.LineNamed("Flame Bolt")!.Spells;
        var (bolt, other) = (line[level - 1].Id, line[0].Id);
        var state = new GameState();
        var meter = CastCycleMeter.For(state);
        if (measured is "own" or "pooled")
        {
            Feed(meter, other, 3.30, 4, start: 0);
            Feed(meter, bolt, 3.21, measured == "own" ? 4 : CastCycleMeter.MinCasts - 1, start: 100);
        }

        var seconds = CastCycleMeter.BoltSecondsAt(measured == "offline" ? null : state, bolt, level, rules, _ => true, out var source, out var cycles);
        Assert.Equal((expected, from, count), (Math.Round(seconds, 2), source, cycles));
        Assert.Equal(rules.BoltSeconds(level), CastCycleMeter.BoltSeedAt(rules, level), 9);
    }

    /// <summary>
    /// The climber's vitals policy prices her bolt at the meter, not at the ladder's row: a fight whose bolt cycle is measured at 2.00 s seeds its kill at 6.5 s and 2.00 s a bolt, and says so; unmeasured, at the row (Flame Bolt I,
    /// 1.19 s). Before, the policy read the row whatever the meter held.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_climbers_vitals_policy_prices_her_bolt_at_the_meter(bool measuredCycle)
    {
        var r = new FightManaTests.Rig(mana: 300, stamina: 200, knowsStaminaDrain: true) { Fight = new FightOptions { Kills = 1, MaxLevel = 1, StaminaFullPercent = 0, Seconds = 3600 }, HitsToKill = 6 };
        r.R.H.State.Self.Name = MageTemplate.ClimberName;
        r.R.H.State.Policy = Policies.Climber();
        r.R.Tick();
        const double cycle = 2.00;
        if (measuredCycle)
        {
            Feed(CastCycleMeter.For(r.R.H.State), ArenaProfile.LineNamed("Flame Bolt")!.Spells[0].Id, cycle, 4, start: 0);
        }

        r.AddTusker(y: 28);
        r.Run(r.Scenario(), 60, 0.25, () => r.Log.Lines.Any(l => l.Contains("vitals policy: ", StringComparison.Ordinal) && l.Contains("a kill ", StringComparison.Ordinal)));

        var rules = LadderLoader.WarMage.VitalsPolicy;
        var expected = measuredCycle ? cycle : rules.BoltSeconds(1);
        var policy = r.Log.Lines.First(l => l.Contains("vitals policy: ", StringComparison.Ordinal) && l.Contains("a kill ", StringComparison.Ordinal));
        var kill = Regex.Match(policy, @"a kill ([\d.]+) s \(seed\) ([\d.]+) bolts");
        Assert.True(kill.Success, policy);
        var (seconds, bolts) = (double.Parse(kill.Groups[1].Value, CultureInfo.InvariantCulture), double.Parse(kill.Groups[2].Value, CultureInfo.InvariantCulture));
        Assert.Equal(rules.SeedOverheadSeconds + (bolts * expected), seconds, 1);
        Assert.Contains(string.Create(CultureInfo.InvariantCulture, $"; a bolt {expected:0.##} s"), policy, StringComparison.Ordinal);
        Assert.Contains(r.Log.Lines, l => l.Contains("vitals policy: a bolt's seconds are ", StringComparison.Ordinal) && l.Contains(measuredCycle ? "measured cast cycle 2.00 s over 4 cast(s)" : "the ladder's 1.19 s", StringComparison.Ordinal));
    }

    /// <summary>Feeds <paramref name="casts"/> cycles of <paramref name="cycle"/> seconds from <paramref name="start"/>: each cast landed on its first try and the next followed 0.4 s after its end.</summary>
    private static void Feed(CastCycleMeter meter, uint spell, double cycle, int casts, double start)
    {
        for (var i = 0; i <= casts; i++)
        {
            meter.Sent(spell, start + (i * cycle));
            meter.Ended(spell, true, start + (i * cycle) + cycle - 0.4);
        }
    }
}
