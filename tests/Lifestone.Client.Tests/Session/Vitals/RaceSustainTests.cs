using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Tests.Session.Autopilot;
using Lifestone.Client.Tests.Session.Mage;
using Xunit;

namespace Lifestone.Client.Tests.Session.Vitals;

/// <summary>
/// The race's heal she can sustain is priced by each heal's own size, capped at her maximum health, not at the health she misses now. Dora's log (<c>cache/dora/options-report-stay/game-console.txt</c>, 22:10:24.500 UTC, line 2840):
/// at 207 of 207 ("life check ... health=207/207" at 22:10:24.462), Heal Self VI in her book, the as-they-come race read "the heal she can sustain, 0/s, is under the incoming 5.5/s": every candidate was cut to the 0 she missed.
/// The heal pick keeps its cut: it chooses the heal for now.
/// </summary>
public sealed class RaceSustainTests
{
    [Fact]
    public void The_race_sustains_Heal_Self_at_full_health_as_when_hurt_and_the_pick_still_caps_to_the_health_missing()
    {
        var rig = new FightManaTests.Rig(mana: 300, stamina: 200, knowsDrain: true);
        rig.Caster.ManaRegenPerSecond = 0;
        AutopilotF30Tests.Settle(rig);
        Assert.True(rig.View.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxHealth, out _, out var max));
        var largestSeed = Enumerable.Range(1, VitalsMeans.HealSelf.Count).Max(MeasuredHeals.SelfSeed);
        var hurt = max - (uint)Math.Ceiling(largestSeed) - 1; // hurt by more than any Heal Self level gives
        Assert.True(hurt > 0 && MeasuredHeals.SelfSeed(1) > 1, $"max {max}, largest seed {largestSeed}");

        using var watch = new HostileWatch(rig.View, rig.Fight.GroundProfile, 20);
        var guard = new AutopilotVitalsGuard(rig.Caster.Table, rig.Fight.GroundProfile, new AutopilotOptions(), 0.9, watch, rig.Log);

        (double Race, double Pick, bool Paid) At(uint health)
        {
            rig.Caster.SetHealth(health);
            rig.R.Tick();
            Assert.True(guard.Race(rig.View, rig.Now, out var input, out _));
            Assert.True(guard.AssessHeal(rig.View, out var pick, out var payable) && payable);
            return (input.HealPerSecond, pick, input.HealPaid);
        }

        var whenHurt = At(hurt);
        var full = At(max);
        var byOne = At(max - 1);

        Assert.True(whenHurt.Race > 0 && whenHurt.Paid);
        Assert.True(full.Paid); // Heal Self held and paid at full health
        Assert.Equal(whenHurt.Race, full.Race, 9); // was 0 at full health
        Assert.Equal(whenHurt.Race, byOne.Race, 9);
        Assert.True(byOne.Pick > 0 && byOne.Pick < whenHurt.Pick, $"the pick's heal at 1 missing {byOne.Pick} against {whenHurt.Pick} hurt"); // the pick still cuts its heal to the health missing
    }

    /// <summary>
    /// With Heal Self held and no mana to pay it, the race counts no heal and the net loss is the whole incoming; with the mana in hand, the same heal is counted. Dora's lifestone.log, 2026-12-09 16:31:21.597 UTC: "her mana pays no
    /// heal (the heal she could sustain, 0/s, counts nothing)" at mana 0 of 244, Heal Self IV needing 50 (16:31:11.161), no potion (16:31:11.177), Mana Conversion 0 and her mana regenerating 0.31 a second (16:31:12.196): one cast
    /// is 161 s of regeneration away, past the 7.2 s she lasted after a largest hit. ACE refuses a cast whose mana is over what she holds (<c>Player.CalculateManaUsage</c>, Player_Magic.cs @95ef426d) and takes the base mana
    /// whole when Mana Conversion is untrained (<c>Creature.CalculateManaUsage</c>, Creature_Magic.cs).
    /// </summary>
    [Fact]
    public void The_race_counts_Heal_Self_only_while_her_mana_pays_it()
    {
        var rig = new FightManaTests.Rig(mana: 300, stamina: 200, knowsDrain: true);
        rig.Caster.ManaRegenPerSecond = 0;
        AutopilotF30Tests.Settle(rig);
        Assert.True(rig.View.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxHealth, out _, out var max));
        using var watch = new HostileWatch(rig.View, rig.Fight.GroundProfile, 20);
        var guard = new AutopilotVitalsGuard(rig.Caster.Table, rig.Fight.GroundProfile, new AutopilotOptions(), 0.9, watch, rig.Log);

        LosingRaceInput At(uint mana)
        {
            rig.Caster.SetVitals(mana, 200);
            rig.Caster.SetHealth(max / 4);
            rig.R.Tick();
            Assert.True(guard.Race(rig.View, rig.Now, out var input, out _));
            return input with { IncomingPerSecond = 3.9, TrendPerSecond = -5.4 }; // the live read's incoming and trend
        }

        var dry = At(0);
        var dryAnswer = LosingRace.Decide(in dry);
        Assert.False(dry.HealPaid);
        Assert.Equal(0, dry.HealPerSecond);
        Assert.Equal(5.4, dryAnswer.NetLossPerSecond, 9); // the larger of the modelled incoming (3.9) and the measured fall (5.4)
        Assert.Contains("her mana pays no heal", LosingRace.Words(in dry, in dryAnswer), StringComparison.Ordinal);

        var paid = At(300);
        var paidAnswer = LosingRace.Decide(in paid);
        Assert.True(paid.HealPaid);
        Assert.True(paid.HealPerSecond > 0, $"the heal she can sustain with the mana in hand: {paid.HealPerSecond}");
        Assert.Equal(5.4 - paid.HealPerSecond, paidAnswer.NetLossPerSecond, 9);
    }

    /// <summary>
    /// Short of the top Heal Self level's mana with no mana drink held, the guard's pick and its race read the highest level her mana pays now (FightDrain.FitHeal, the emergency's rule): the race counts that heal. With a
    /// Mana Potion held the top level stands as before, unpaid, and the race counts none. The scripted table's Heal Self VI costs 70 and V 50 (ScriptedCaster.BuildTable), so mana 60 pays V.
    /// </summary>
    [Fact]
    public void Short_of_the_top_Heal_Self_with_no_mana_drink_the_guard_picks_and_the_race_counts_the_level_she_can_pay()
    {
        (LosingRaceInput Input, bool Payable) At(uint manaPotions)
        {
            var rig = new FightManaTests.Rig(mana: 300, stamina: 200, manaPotions: manaPotions, knowsDrain: true);
            rig.Caster.ManaRegenPerSecond = 0;
            AutopilotF30Tests.Settle(rig);
            Assert.True(rig.View.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxHealth, out _, out var max));
            using var watch = new HostileWatch(rig.View, rig.Fight.GroundProfile, 20);
            var guard = new AutopilotVitalsGuard(rig.Caster.Table, rig.Fight.GroundProfile, new AutopilotOptions(), 0.9, watch, rig.Log);
            rig.Caster.SetVitals(60, 200);
            rig.Caster.SetHealth(max / 4);
            rig.R.Tick();
            Assert.True(guard.Race(rig.View, rig.Now, out var input, out _));
            Assert.True(guard.AssessHeal(rig.View, out _, out var payable));
            return (input, payable);
        }

        var dry = At(0);
        Assert.True(dry.Payable); // was false: nothing paid at mana 60
        Assert.True(dry.Input.HealPaid);
        Assert.True(dry.Input.HealPerSecond > 0, $"the heal she can sustain on Heal Self V: {dry.Input.HealPerSecond}");

        var withPotion = At(3);
        Assert.False(withPotion.Payable);
        Assert.False(withPotion.Input.HealPaid);
        Assert.Equal(0, withPotion.Input.HealPerSecond);
    }
}
