using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The owner's ruling of 2026-11-24: after a fight on a travel leg she heals to full before she walks on. The live case (<c>lifestone.log</c>, 2026-11-24 UTC, the run out from the Tusker Barracks' drop to the Tusker Armory's entry
/// front): at 00:56:36.534 the pull of five Armored Tuskers ended at health 187 of 266 and mana 368 of 422; the lull's top-off at 00:56:36.535 filled her mana and stamina only; she walked on at 187 to 190, met White Phyntos Wasps, and at
/// 00:57:21 the guard read the race lost at 133 of 266 and she recalled.
/// </summary>
public sealed partial class RungChangeTests
{
    /// <summary>The Heal Self levels I to VI with the world database's rolls (<see cref="BuffStatMods.HealSelf"/>) and the scripted spell table's ceilings (<see cref="ScriptedCaster"/>: 10 to 50, then 70).</summary>
    private static HealLevel[] HealSelfOneToSix() =>
        [.. Enumerable.Range(0, 6).Select(i => new HealLevel(i, "Heal Self " + LevelFloor.Roman[i], i < 5 ? (uint)(10 * (i + 1)) : 70u, BuffStatMods.HealSelf[i].Boost, BuffStatMods.HealSelf[i].Max))];

    /// <summary>The heal plan from the live case's health: Heal Self VI first, then a lower level for the rest, then full within the least heal of Heal Self I; under the reserve the mana comes first.</summary>
    [Fact]
    public void From_187_of_266_the_top_off_plans_heals_to_full_and_keeps_the_reserve()
    {
        var levels = HealSelfOneToSix();
        Assert.Equal((55, 120), (BuffStatMods.HealSelf[5].Boost, BuffStatMods.HealSelf[5].Max)); // the SELECT's row for Heal Self VI

        var first = HealTopOff.Next(187, 266, 368, 120, levels);
        Assert.Equal(HealMove.Heal, first.Move);
        Assert.Equal("Heal Self VI", levels[first.Level].Name); // 79 missing: its least roll 55 fits
        Assert.Contains("health 187 of 266: Heal Self VI (55 to 120) for the 79 missing, up to 70 mana of 368 over the reserve 120", first.Why, StringComparison.Ordinal);

        var low = HealTopOff.Next(242, 266, 298, 120, levels); // the least roll of VI landed
        Assert.Equal(HealMove.Heal, low.Move);
        Assert.Equal("Heal Self III", levels[low.Level].Name); // 24 missing: III's least 20 fits, IV's 30 does not

        var full = HealTopOff.Next(257, 266, 268, 120, levels);
        Assert.Equal(HealMove.Full, full.Move); // 9 missing, under Heal Self I's least 10
        Assert.Equal(HealMove.Full, HealTopOff.Next(266, 266, 268, 120, levels).Move);

        var reserve = HealTopOff.Next(187, 266, 150, 120, levels);
        Assert.Equal(HealMove.ManaFirst, reserve.Move); // 70 would take 150 under the reserve 120
        Assert.Equal(HealMove.Full, HealTopOff.Next(187, 266, 368, 120, []).Move); // no Heal Self: nothing to cast
    }

    /// <summary>
    /// On the run out, a pull ends in a lull with the live case's 79 health missing (the rig's maximum is its own) and her mana and stamina full: the lull's top-off is due for the health alone, she casts Heal Self (checked after each lands) until her health is within the least heal of her lowest level,
    /// says so on the HUD with the live numbers, and only then does the walk go on.
    /// </summary>
    [Fact]
    public void After_a_pull_ends_at_187_health_on_a_run_leg_she_heals_to_full_before_the_walk_goes_on()
    {
        var (t, ground) = DanceRig();
        var context = t.Context(ground, new CreaturePaces(table => table == 0x0900000C ? 3.0 : 0.5));
        t.Caster.CastHook = spell => !VitalsMeans.StaminaToManaSelf.Contains(spell) && !VitalsMeans.RevitalizeSelf.Contains(spell) && !VitalsMeans.HealSelf.Contains(spell); // Heal Self is the scripted caster's too
        t.Caster.SetVitals(426, 275); // her mana and stamina full: only the health is short
        Assert.True(t.R.H.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxHealth, out _, out var healthMax) && healthMax > 79 + 60);
        var afterPull = healthMax - 79; // the live pull's end: 187 of 266
        int EntryWalks() => t.Travel.Requests.Count(r => r.Destination.Name == "entry-front");
        t.Travel.RunsFor = r => r.Destination.Name != "entry-front" ? null : EntryWalks() == 1 ? 20 : null;
        var placed = false;
        t.Travel.OnRun = (r, ran, arrived) =>
        {
            if (!placed && ran == 0)
            {
                placed = true;
                t.Attacker(Runner, "Armored Tusker", 2f, wcid: 11540);
            }
        };
        t.CastAt = (_, target) =>
        {
            t.Caster.SetHealth(afterPull);
            t.Kill(target);
        };
        var (run, status) = t.RunStation(new RungChangeStation(), context, maxSeconds: 1200);
        var (lines, at, trace) = DanceLog(t);
        Assert.True(status == ScenarioStatus.Succeeded, trace);
        t.R.H.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxHealth, out var health, out _);

        var lull = at("walk dance: a lull on the run leg to entry-front");
        Assert.True(lull >= 0, trace);
        Assert.Contains($"the top-off before the walk goes on: health first (the owner, 2026-11-24: she heals to full before she walks on): health {afterPull} of {healthMax}: Heal Self VI", lines[lull], StringComparison.Ordinal);
        var heal = at($"walk_dance: heal 1: Heal Self VI (landed): health {afterPull} -> {afterPull + 60} of {healthMax}"); // the scripted caster's 60 a heal
        var ended = at("walk dance: ended on the run leg to entry-front");
        var replanned = at("fight-back 1 on the run leg ended; the walk to entry-front is planned again");
        Assert.True(lull < heal && heal < ended && ended < replanned, $"{lull} {heal} {ended} {replanned}: {trace}"); // the heals before the walk goes on
        Assert.Equal(afterPull + 60, health); // one heal: the 19 missing is under the least 55 of Heal Self VI, the only level her book holds, so a second would overflow
        Assert.True(healthMax - health < BuffStatMods.HealSelf[5].Boost, $"health {health} of {healthMax}: {trace}");
        Assert.Contains(t.Lines("walk_dance_check: after: "), l => l.Contains($"health {health}/{healthMax}", StringComparison.Ordinal) && l.Contains(", 1 heals, ", StringComparison.Ordinal));
        Assert.Contains(1161u, t.Caster.Landed); // Heal Self VI, answered by the scripted caster
        Assert.Empty(t.Lines("walk-dance:")); // no dance stopped by its bounds
        Assert.Empty(t.Lines("retreat due"));

        Assert.Null(Assert.IsAssignableFrom<IStationSays>(run).Said); // the heal is not news for the HUD; the log has it
    }
}
