using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Tests.Session.Autopilot;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>Run the same observations through both live controllers. Compare what actually goes to the action API.</summary>
public sealed class CombatParityTests
{
    private static FightManaTests.Rig Rig(uint mana, uint health, bool potion = false, uint lifeMagicRanks = 0)
    {
        var r = new FightManaTests.Rig(mana: mana, stamina: 200, knowsDrain: true, knowsDance: false,
            lifeMagicRanks: lifeMagicRanks,
            healthDrinks: potion ? [(HealthDrinks.TinctureWcid, 2u)] : []) { HitsToKill = 400 };
        AutopilotF30Tests.Settle(r);
        r.Caster.HealthPerCast = 20;
        r.Caster.ManaRegenPerSecond = 0;
        r.Caster.SetHealth(health);
        return r;
    }

    private static void Run(FightManaTests.Rig r, bool hunt, Func<bool> done)
    {
        if (hunt)
        {
            r.Run(r.Scenario(), 12, 0.1, done);
            return;
        }

        using var watch = new HostileWatch(r.View, r.Fight.GroundProfile, 40);
        var guard = new AutopilotVitalsGuard(r.Caster.Table, r.Fight.GroundProfile, new AutopilotOptions(), r.Buff.CastChance, watch, r.Log);
        var until = r.Now + 12;
        while (!done() && r.Now < until)
        {
            r.R.Tick(0.1);
            r.Caster.Pump();
            r.R.Tick();
            guard.Step(r.View, r.Now, "travel");
        }
    }

    [Theory]
    [InlineData(80u, 0)]
    [InlineData(80u, 1)]
    [InlineData(80u, 3)]
    [InlineData(35u, 3)]
    public void Emergency_spell_level_and_target_match(uint health, int enemies)
    {
        (uint Spell, uint Target) First(bool hunt)
        {
            var r = Rig(400, health, lifeMagicRanks: 400);
            var targets = new List<uint>();
            for (var i = 0; i < enemies; i++)
            {
                var id = r.AddTusker(40 + i);
                targets.Add(id);
                var h = r.R.H;
                h.R.Reducer.OnUpdateHealth(h.R.Context, h.Header, new UpdateHealthEvent(id, i == 0 && enemies > 1 ? 0.25f : 1f));
            }

            (uint Spell, uint Target) sent = default;
            r.Caster.CastHook = spell =>
            {
                sent = (spell, 0);
                return true;
            };
            r.Caster.TargetedCastHook = (spell, target) =>
            {
                sent = (spell, target);
                return true;
            };
            Run(r, hunt, () => sent.Spell != 0);
            if (enemies == 0)
            {
                Assert.Contains(sent.Spell, VitalsMeans.HealSelf);
            }
            else
            {
                Assert.Contains(sent.Spell, DrainPicker.Ids);
                Assert.Equal(targets[enemies == 1 ? 0 : 1], sent.Target);
            }

            return sent;
        }

        Assert.Equal(First(true), First(false));
    }

    [Theory]
    [InlineData(0u, 80u, true)]
    [InlineData(400u, 80u, false)]
    [InlineData(0u, 160u, false)]
    public void Both_controllers_save_drinks_when_safe_or_a_spell_will_do(uint mana, uint health, bool drink)
    {
        foreach (var hunt in new[] { true, false })
        {
            var r = Rig(mana, health, potion: true);
            r.AddTusker(40);
            Run(r, hunt, () => r.Caster.HealthDrinksDrunk.Count > 0 || r.Caster.Answered.Count > 0);
            Assert.Equal(drink, r.Caster.HealthDrinksDrunk.Count > 0);
        }
    }
}
