using System.Numerics;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// M6 sprint (docs/session.md section 150, <c>m6-bolt-struck</c>): a bolt that strikes as it enters the world, as ACE's point-blank projectile does (<c>SpellProjectile.ProjectileImpact</c>'s <c>entering_world</c> path,
/// SpellProjectile.cs 222-238 @95ef426d): its line first, then its create at its launch speed, then the impact's VectorUpdate with no velocity, all before the fight reads the confirmation. Run 10's 08:36:23 cast, the shape
/// of every <c>m6-fight-idle</c> line in the hit wait over runs 6, 9, 10 and 11. Over the scripted caster.
/// </summary>
public sealed partial class FightScenarioTests
{
    /// <summary>From now on each bolt strikes as it enters the world: <paramref name="line"/> (if any), the create at 20 m/s, the impact's zero velocity.</summary>
    private static void BoltsStrikeAtEntry(FightManaTests.Rig r, string? line)
    {
        var next = 0x8000B000u;
        r.Caster.ProjectileHook = (_, _) =>
        {
            if (line is not null)
            {
                r.R.Raw(AceWireWriters.ServerMessage(line, 7)); // ACE's line to her session before the create reaches her (run 10: 17 ms before)
            }

            var id = next++;
            r.R.H.R.Reducer.OnCreateObject(
                r.R.H.R.Context,
                ReducerHarness.Create(id, ReducerHarness.Stamps(), ReducerHarness.Position(0x01050303, PlayerX, PlayerY + 1, 30), state: PhysicsState.Missile | PhysicsState.Gravity, velocity: new Vector3(0, 20, 0)),
                isUpdate: false);
            r.R.H.R.Reducer.OnVectorUpdate(r.R.H.R.Context, new VectorUpdateMsg(id, Vector3.Zero, Vector3.Zero, 1, 2)); // the impact's VectorUpdate (237-238)
        };
    }

    [Fact]
    public void A_bolt_struck_at_entry_whose_resist_came_first_is_a_resist_at_once_not_a_ten_second_wait_M6_sprint()
    {
        var (r, scenario, _, t) = Engaged();
        Hit(r, scenario, 3);
        TuskerHealth(r, t[0], 0.9f);
        BoltsStrikeAtEntry(r, $"{Slave} resists your spell");
        UntilInTheWait(r, scenario);
        var at = r.Now;
        var misses = scenario.Tally.Misses;

        r.Run(scenario, 1.0, 0.05, () => Logged(r, "miss: the bolt was resisted"));

        Assert.True(Logged(r, "miss: the bolt was resisted"), "the resist that came before the confirmation is the bolt's answer");
        Assert.True(r.Now - at < 0.5, $"the wait ended {r.Now - at:0.00} s in");
        Assert.True(Logged(r, "it has struck already"), "the struck bolt is named");
        Assert.True(Logged(r, "hit wait: the resist line came "), "the early resist is named as the bolt's");
        Assert.False(Logged(r, "the velocity is not a speed to divide by, so the cap"));
        Assert.Equal(1, scenario.EarlyResistsTaken);
        Assert.True(scenario.Tally.Misses > misses);
    }

    [Fact]
    public void Under_attack_struck_bolts_leave_no_eight_second_idle_M6_sprint()
    {
        var (r, scenario, _, t) = Engaged();
        Hit(r, scenario, 3);
        TuskerHealth(r, t[0], 0.9f);
        BoltsStrikeAtEntry(r, $"{Slave} resists your spell");
        UntilInTheWait(r, scenario);
        var confirmed = Confirmed(r);

        for (var i = 0; i < 9; i++)
        {
            Hit(r, scenario, 1, 1.0); // a blow a second: an attacker is on her the whole time, as in run 10 from 08:36:23 to 08:36:31
        }

        Assert.DoesNotContain(r.Log.Lines, l => l.Contains("(m6-fight-idle)", StringComparison.Ordinal));
        Assert.True(Confirmed(r) > confirmed, "she cast again inside the nine seconds");
    }

    [Fact]
    public void A_bolt_struck_at_entry_with_no_line_is_a_miss_at_the_margin_not_at_the_cap_M6_sprint()
    {
        // Run 9 at 00:41:07.607: the bolt struck the world as it entered it, no line came, and it was deleted 5 s later (ACE's self-destruct chain).
        var (r, scenario, _, t) = Engaged();
        Hit(r, scenario, 3);
        TuskerHealth(r, t[0], 0.9f);
        BoltsStrikeAtEntry(r, null);
        UntilInTheWait(r, scenario);
        var at = r.Now;
        var misses = scenario.Tally.Misses;

        r.Run(scenario, 3, 0.05, () => scenario.Tally.Misses > misses);

        Assert.InRange(r.Now - at, FightScenario.HitWaitMarginSeconds - 0.1, FightScenario.HitWaitMarginSeconds + 0.2);
        Assert.True(Logged(r, "no damage line or kill came within 0.7 s"));
        Assert.True(scenario.BoltsStruckAtConfirm >= 1);
    }

    [Fact]
    public void A_resist_before_a_bolt_that_still_flies_is_not_taken_for_it_M6_sprint()
    {
        // The bolt is in flight at the confirmation (20 m/s, 20 m to go): a resist that came during its wind-up is no answer of it, as M6 7 AA has it.
        var (r, scenario, _, t) = Engaged();
        Hit(r, scenario, 3);
        TuskerHealth(r, t[0], 0.9f);
        var next = 0x8000C000u;
        r.Caster.ProjectileHook = (_, _) =>
        {
            if (next == 0x8000C000u) // only the first wind-up. A later resist really could answer that bolt.
            {
                r.R.Raw(AceWireWriters.ServerMessage($"{Slave} resists your spell", 7));
            }

            r.R.H.R.Reducer.OnCreateObject(
                r.R.H.R.Context,
                ReducerHarness.Create(next++, ReducerHarness.Stamps(), ReducerHarness.Position(0x01050303, PlayerX, PlayerY, 30), state: PhysicsState.Missile | PhysicsState.Gravity, velocity: new Vector3(0, 20, 0)),
                isUpdate: false);
        };
        UntilInTheWait(r, scenario);
        var misses = scenario.Tally.Misses;

        r.Run(scenario, 0.5, 0.05);

        Assert.Equal(misses, scenario.Tally.Misses);
        Assert.False(Logged(r, "miss: the bolt was resisted"));
        Assert.Equal(0, scenario.EarlyResistsTaken);
    }
}
