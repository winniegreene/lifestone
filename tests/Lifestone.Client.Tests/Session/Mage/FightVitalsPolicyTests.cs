using System.Globalization;
using System.Text.RegularExpressions;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// M6 14 (<c>m6-vitals-policy</c>): the climber's fills by the policy, in the fight rig (<see cref="VitalsPolicy"/>; the pure rule is <c>VitalsPolicyTests</c>). What these prove: the climber's fight asks the policy before a bolt and logs
/// the decision with every number it read; under the mana floor the press it chooses really casts; the sum rule's lines no longer run for her; Revitalize Self is the policy's own, for the press after it, and over a stream of kills
/// her mana never runs dry; another character keeps its rule.
/// </summary>
public sealed class FightVitalsPolicyTests
{
    private static FightManaTests.Rig Climber(uint mana, uint stamina)
    {
        var r = new FightManaTests.Rig(mana: mana, stamina: stamina, knowsStaminaDrain: true) { Fight = new FightOptions { Kills = 1, MaxLevel = 1, StaminaFullPercent = 0, Seconds = 3600 }, HitsToKill = 6 };
        r.R.H.State.Self.Name = MageTemplate.ClimberName;
        r.R.H.State.Policy = Policies.Climber();
        r.R.Tick();
        return r;
    }

    [Fact]
    public void The_climbers_fight_decides_by_the_policy_and_logs_every_number()
    {
        var r = Climber(mana: 300, stamina: 200);
        r.AddTusker(y: 28);
        var scenario = r.Scenario();
        r.Run(scenario, 60, 0.25, () => r.Log.Lines.Any(l => l.Contains("vitals policy: ", StringComparison.Ordinal) && l.Contains("health ", StringComparison.Ordinal)));

        var line = r.Log.Lines.First(l => l.Contains("vitals policy: ", StringComparison.Ordinal) && l.Contains("a kill ", StringComparison.Ordinal));
        foreach (var part in new[] { "health ", "stamina ", "mana ", "a kill ", "bolts; mana ", "floors mana ", "stamina ready ", "pull mana ", "prices damage ", "next bolt kills ", "regen a second health ", "Mana Conversion " })
        {
            Assert.True(line.Contains(part, StringComparison.Ordinal), $"'{part}' not in: {line}");
        }

        Assert.DoesNotContain(r.Log.Lines, l => l.Contains("by the sum", StringComparison.Ordinal));
    }

    [Fact]
    public void Under_the_mana_floor_the_policys_press_really_casts()
    {
        var r = Climber(mana: 8, stamina: 200);
        r.AddTusker(y: 28);
        var scenario = r.Scenario();
        r.Run(scenario, 80, 0.25, () => r.Log.Lines.Any(l => l.Contains("mana loop: press landed", StringComparison.Ordinal)));

        Assert.True(r.Log.Lines.Any(l => l.Contains("vitals policy: press", StringComparison.Ordinal) && l.Contains("under the mana floor", StringComparison.Ordinal)), string.Join(" | ", r.Log.Lines.Where(l => l.Contains("vitals policy", StringComparison.Ordinal) || l.Contains("mana", StringComparison.Ordinal)).Take(12)));
        Assert.Contains(r.Log.Lines, l => l.Contains("mana loop: press landed", StringComparison.Ordinal));
        Assert.True(scenario.ManaLoopPresses >= 1);
    }

    /// <summary>
    /// The policy is the one decider of the refill, and casts Revitalize Self itself. Run r5 (<c>cache/m6/sprint/run-fresh-m6r5/one-window.log</c>, 2026-12-06T06:47:34.544Z): "vitals policy: bolt (no fill is due: the stamina is
    /// not ready for a press ...)" at stamina 117 of 210 (ready 140), and 17 ms later the refill hook cast Revitalize Self III. The rig's levels stop at I (Revitalize Self I's top roll 35, D88's floor as the fight logs it): one row
    /// where only the whole roll fits, and one where the stamina is under the floor too. With the policy on, the first Revitalize is the policy's own, for the press after it; with it off (<see cref="FightOptions.ManaPolicy"/>)
    /// the hook refills before the bolt, as before.
    /// </summary>
    [Fact]
    public void Behind_the_policy_Revitalize_Self_is_the_policys_own_and_with_the_policy_off_the_refill_hook_refills_as_before()
    {
        const uint staminaMax = 275; // the scripted caster's maximum
        var top = (uint)BuffStatMods.BoostOf(VitalsMeans.RevitalizeSelf[0])!.Value.Max;
        foreach (var (stamina, underFloor, policy) in new[] { (200u, false, true), (200u, false, false), (40u, true, true), (40u, true, false) })
        {
            Assert.True(stamina + top <= staminaMax && ManaOrder.StaminaUnder(stamina, staminaMax, FightOptions.DefaultStaminaFullPercent)); // the row's case: under the share, the whole roll fits
            var r = new FightManaTests.Rig(mana: 400, stamina: stamina) { Fight = new FightOptions { Kills = 1, MaxLevel = 1, Seconds = 3600, ManaPolicy = policy }, HitsToKill = 6 };
            r.R.H.State.Self.Name = MageTemplate.ClimberName;
            r.R.H.State.Policy = Policies.Climber();
            r.R.Tick();
            r.Caster.ManaRegenPerSecond = 0;
            r.Caster.StaminaRegenPerSecond = 0;
            r.AddTusker(y: 28);
            var scenario = r.Scenario();
            r.Run(scenario, 30, 0.05, () => r.BoltAnswers.Any());

            var lines = string.Join(" | ", r.Log.Lines.Where(l => l.Contains("vitals policy", StringComparison.Ordinal) || l.Contains("mana", StringComparison.Ordinal)).Take(12));
            Assert.True(r.BoltAnswers.Any(), $"stamina {stamina}, policy {policy}: the bolt was sent: {lines}");
            var floor = uint.Parse(Regex.Match(r.Log.Lines.First(l => l.Contains("mana: D88 floors:", StringComparison.Ordinal)), @"stamina floor (\d+) of").Groups[1].Value, CultureInfo.InvariantCulture);
            Assert.Equal(underFloor, stamina < floor);
            Assert.True(r.RevitalizeAnswers.Any() && r.RevitalizeAnswers.First().At < r.BoltAnswers.First().At, $"stamina {stamina}, policy {policy}: the refill comes before the bolt: {lines}");
            if (policy)
            {
                Assert.Contains(r.Log.Lines, l => l.Contains("vitals policy: revitalize level 0 (" + VitalsPolicy.RevitalizeFeedsWhy, StringComparison.Ordinal) && l.Contains($"stamina {stamina}/{staminaMax}", StringComparison.Ordinal));
                Assert.Contains("(vitals policy: " + VitalsPolicy.RevitalizeFeedsWhy + ")", r.Log.Lines.First(l => l.Contains("mana: revitalize: ", StringComparison.Ordinal)), StringComparison.Ordinal); // the first is the policy's, not the hook's
                Assert.True(scenario.PolicyRevitalizes >= 1);
                Assert.Contains(r.Log.Lines, l => l.Contains("mana: revitalize landed; stamina ", StringComparison.Ordinal) && l.Contains($"from {stamina} (+", StringComparison.Ordinal)); // the check after: what moved against the roll
            }
            else
            {
                Assert.DoesNotContain(r.Log.Lines, l => l.Contains("vitals policy", StringComparison.Ordinal));
                Assert.Equal(0, scenario.PolicyRevitalizes);
            }
        }
    }

    /// <summary>
    /// Under the mana floor (raised by the drain she knows) with too little stamina for a press to pay and no stamina drain: the policy casts Revitalize Self for the press after it (it handed the step to the mana order before), and
    /// the press follows.
    /// </summary>
    [Fact]
    public void Under_the_mana_floor_with_too_little_stamina_for_a_press_the_policy_casts_Revitalize_Self_and_the_press_follows()
    {
        var r = new FightManaTests.Rig(mana: 25, stamina: 2, knowsDrain: true) { Fight = new FightOptions { Kills = 1, MaxLevel = 1, Seconds = 3600 }, HitsToKill = 6 };
        r.R.H.State.Self.Name = MageTemplate.ClimberName;
        r.R.H.State.Policy = Policies.Climber();
        r.R.Tick();
        r.Caster.ManaRegenPerSecond = 0;
        r.Caster.StaminaRegenPerSecond = 0;
        r.AddTusker(y: 28);
        var scenario = r.Scenario();
        r.Run(scenario, 60, 0.05, () => r.RevitalizeAnswers.Any() && r.DanceAnswers.Any(d => d.At > r.RevitalizeAnswers.First().At));

        var lines = string.Join(" | ", r.Log.Lines.Where(l => l.Contains("vitals policy", StringComparison.Ordinal) || l.Contains("mana", StringComparison.Ordinal)).Take(12));
        Assert.True(r.Log.Lines.Any(l => l.Contains("vitals policy: revitalize level 0 (" + VitalsPolicy.RevitalizeUnderFloorWhy, StringComparison.Ordinal)), lines);
        Assert.Contains(r.Caster.Answered.First().Spell, VitalsMeans.RevitalizeSelf);
        Assert.True(r.DanceAnswers.Any(d => d.At > r.RevitalizeAnswers.First().At), "a press follows the Revitalize: " + lines);
    }

    /// <summary>
    /// The dance over a stream of kills: the rig regenerates neither mana nor stamina, so every stamina point a press takes past the first is a Revitalize's, and every mana point she bolts with past the start a press's. The fight
    /// runs eight kills of six bolts each on an endless floor, bounded at 20 minutes of the rig's clock; her mana is read every frame. The policy casts Revitalize Self, a press follows it, and her mana never reaches 0.
    /// </summary>
    [Fact]
    public void Over_a_stream_of_kills_Revitalize_Self_feeds_the_press_and_her_mana_never_runs_dry()
    {
        const int kills = 8;
        var r = new FightManaTests.Rig(mana: 200, stamina: 30) { Fight = new FightOptions { Kills = kills, Seconds = 3600 }, HitsToKill = 6, Respawn = true };
        r.R.H.State.Self.Name = MageTemplate.ClimberName;
        r.R.H.State.Policy = Policies.Climber();
        r.R.Tick();
        r.Caster.ManaRegenPerSecond = 0;
        r.Caster.StaminaRegenPerSecond = 0;
        r.AddTusker(y: 28);
        var scenario = r.Scenario();
        var lowest = uint.MaxValue;
        var status = r.Run(scenario, 1200, 0.25, () =>
        {
            lowest = Math.Min(lowest, r.Mana);
            return false;
        });

        var lines = string.Join(" | ", r.Log.Lines.Where(l => l.Contains("vitals policy: ", StringComparison.Ordinal) && !l.Contains("vitals policy: bolt", StringComparison.Ordinal)).Take(8));
        Assert.True(status == ScenarioStatus.Succeeded && scenario.Tally.Kills == kills, $"{status}, {scenario.Tally.Kills} kills: {lines}");
        Assert.True(lowest > 0, $"her mana reached {lowest}: {lines}");
        Assert.True(scenario.PolicyRevitalizes >= 1, lines);
        var first = r.RevitalizeAnswers.First().At;
        Assert.True(r.DanceAnswers.Any(d => d.At > first), "a press follows the Revitalize: " + lines);
        Assert.Contains(" loop_revitalizes=" + scenario.PolicyRevitalizes.ToString(CultureInfo.InvariantCulture) + " ", scenario.ManaFields(), StringComparison.Ordinal);
    }

    [Fact]
    public void Another_character_never_asks_the_policy()
    {
        var r = Climber(mana: 300, stamina: 200);
        r.R.H.State.Self.Name = "BSD Mage";
        r.R.H.State.Policy = CharacterPolicy.Other;
        r.AddTusker(y: 28);
        var scenario = r.Scenario();
        r.Run(scenario, 40, 0.25);

        Assert.DoesNotContain(r.Log.Lines, l => l.Contains("vitals policy", StringComparison.Ordinal));
    }
}
