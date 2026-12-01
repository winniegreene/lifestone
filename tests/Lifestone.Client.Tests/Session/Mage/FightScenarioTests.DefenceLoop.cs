using Lifestone.Client.Session.Scenarios;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The walk phase's self-defence check and the pick answer alike about one attacker (live 2026-11-30 14:34:03 to 14:35:47 UTC, the Tusker Armory: Armored Tusker 0x80006990 stood 1.7 m off under a shot drop, in range with
/// a clear line by the line test; the pick left it alone and walked, the walk phase dropped each walk for it, 2,450 times in 104 s, and no bolt went at it). Over the scripted ACE and walk of the other fight tests.
/// </summary>
public sealed partial class FightScenarioTests
{
    [Fact]
    public void An_attacker_at_her_with_a_clear_line_that_the_shot_rule_dropped_drops_no_walk_while_the_drop_stands_and_is_cast_at_once_she_has_moved()
    {
        var r = new Rig(fight: new FightOptions { DefendForgetSeconds = 30 });
        r.Add(TuskerGuid, TuskerSlave, OtherFloorCell, 90, hitsToKill: 100); // out of range: nothing else to cast at, so the pick walks
        r.Add(VirindiGuid, Virindi, FloorCell, 22, "Virindi", hitsToKill: 100); // 2 m off, the line test clear
        r.Script(Shot.NoProjectile, Shot.NoProjectile); // the two wasted casts that drop it; the next bolts fly
        var walk = new FakeWalk { TicksPerLeg = 3 };
        var scenario = ToTheFight(r, r.Scenario(walk));

        for (var i = 0; i < 200; i++)
        {
            if (i % 8 == 0)
            {
                MeleeHit(r); // it keeps striking
            }

            r.Frame(scenario);
        }

        Assert.Equal(1, LinesWith(r, "shot drop: 0x80002001 (Virindi) is left alone for 120 s: 2 casts in a row wasted"));
        Assert.Equal(2, r.CastTargets.Count(t => t == VirindiGuid)); // the pick leaves it alone while the drop stands
        Assert.Equal(0, LinesWith(r, "self-defence: the walk is dropped; 0x80002001")); // and so does the walk phase: before the fix, one drop for every walk the pick began
        Assert.Equal(0, scenario.DefenceDropLoops);
        Assert.True(walk.Legs >= 1, "the pick's walk goes on");

        MoveMage(r, Den, PlayerX + 2, PlayerY, 4); // she has moved from where the drop was measured: it is taken back
        for (var i = 0; i < 200 && r.CastTargets.Count(t => t == VirindiGuid) < 3; i++)
        {
            if (i % 8 == 0)
            {
                MeleeHit(r);
            }

            r.Frame(scenario);
        }

        Assert.Equal(1, LinesWith(r, "shot drop: 0x80002001 is back: she has moved"));
        Assert.Equal(3, r.CastTargets.Count(t => t == VirindiGuid)); // both deciders call it castable again, and the bolt goes
    }

    [Fact]
    public void A_walk_dropped_three_times_for_an_attacker_the_pick_then_begins_no_target_at_stands_the_check_down_with_a_named_line()
    {
        // The line to it reads clear mid-leg and blocked once the leg is dropped: the walk phase and the pick disagree on every round.
        var r = new Rig(fight: new FightOptions { DefendForgetSeconds = 30 });
        r.Add(TuskerGuid, TuskerSlave, OtherFloorCell, 90, hitsToKill: 100);
        r.Add(VirindiGuid, Virindi, FloorCell, 20 + (float)FightScenario.StruckProofMetres + 1, "Virindi", hitsToKill: 100); // past the struck proof's reach: the line test alone decides
        var walk = new FakeWalk { ClearWhileWalkingCell = FloorCell, TicksPerLeg = 3 };
        var scenario = ToTheFight(r, r.Scenario(walk));

        for (var i = 0; i < 300; i++)
        {
            if (i % 8 == 0)
            {
                MeleeHit(r);
            }

            r.Frame(scenario);
        }

        Assert.Equal(FightScenario.MaxDefenceDropsInARow, LinesWith(r, "self-defence: the walk is dropped; 0x80002001"));
        Assert.Equal(1, LinesWith(r, "self-defence: the walk was dropped 3 times in a row for an attacker in range with a clear line and the pick began no target; 0x80002001 drops no more walks until the pick begins one, the walk goes on (TODO(m6-defence-drop-loop)"));
        Assert.Equal(1, scenario.DefenceDropLoops);
        Assert.DoesNotContain(VirindiGuid, r.CastTargets);
    }
}
