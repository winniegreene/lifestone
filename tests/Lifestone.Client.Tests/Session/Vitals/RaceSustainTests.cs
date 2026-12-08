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
}
