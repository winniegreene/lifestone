using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Tests.Session.Autopilot;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Tests.Shared.Net;
using Xunit;

namespace Lifestone.Client.Tests.Session.Vitals;

/// <summary>
/// The guard's killing blow after several casts at the creature. The sprint's r6 log (<c>cache/m6/sprint/run-fresh-m6r6/one-window.log</c>) holds 1,905 "killing blow ... not counted as a bolt: its health before the blow is not known"
/// lines, every one after 2 to 10 casts at the creature, against 229 counted: the guard took a creature's health before the blow only for a one-cast kill or the fight-back's target, although the one picture held it.
/// </summary>
public sealed class KillingBlowTests
{
    [Fact]
    public void A_kill_after_three_casts_at_it_is_a_counted_landed_bolt_and_the_creature_is_dead_for_the_incoming()
    {
        var rig = new FightManaTests.Rig(mana: 400, stamina: 200);
        rig.Caster.ManaRegenPerSecond = 0;
        AutopilotF30Tests.Settle(rig);
        var tusker = rig.AddTusker(y: FightManaTests.PlayerY + 10);
        rig.R.Tick();

        // Three bolts write their damage lines; the fourth kills: ACE sends the killer its death line (GameEvent 0x01AD, Creature_Death.cs:58-80 @95ef426d) while the body still stands, and writes no damage line for it.
        var landed = 0;
        rig.Caster.ProjectileHook = (spell, target) =>
        {
            var name = rig.View.State.Objects.TryGet(target, out var o) ? o.Name : "creature";
            if (++landed < 4)
            {
                rig.R.Raw(AceWireWriters.ServerMessage($"You scorch {name} for 40 points with {rig.Caster.Table[spell].Name}.", 7));
            }
            else
            {
                rig.R.Server((p, s) => AceM3Writers.KillerNotification(p, s, $"You have killed {name}!"));
            }
        };
        using var watch = new HostileWatch(rig.View, rig.Fight.GroundProfile, 20);
        var guard = new AutopilotVitalsGuard(rig.Caster.Table, rig.Fight.GroundProfile, new AutopilotOptions(), 0.9, watch, rig.Log);
        guard.Sample(rig.View, rig.Now);
        var bolt = ArenaProfile.LineNamed("Flame Bolt")!.Spells[0].Id;

        for (var cast = 0; cast < 4; cast++)
        {
            var handle = rig.R.Api.Cast(bolt, tusker, ActionSource.Automation);
            for (var frame = 0; frame < 80 && !handle.IsCompleted; frame++) // 20 s at most for one cast
            {
                rig.R.Tick(0.25);
                rig.Caster.Pump();
                rig.R.Tick();
                guard.Sample(rig.View, rig.Now);
            }

            Assert.True(handle.IsCompleted, $"cast {cast + 1} did not end");
        }

        for (var frame = 0; frame < 8; frame++)
        {
            rig.R.Tick(0.25);
            guard.Sample(rig.View, rig.Now);
        }

        var lines = rig.Log.Lines.Where(l => l.Contains("killing blow", StringComparison.Ordinal)).ToList();
        Assert.True(lines.Count == 1, string.Join(Environment.NewLine, lines));
        Assert.True(lines[0].Contains("counted as a landed bolt of at least ", StringComparison.Ordinal) && lines[0].Contains("less the 120 she dealt it since", StringComparison.Ordinal), lines[0]); // the one picture took her three lines of 40 off it
        Assert.True(watch.IsKilled(tusker));
    }
}
