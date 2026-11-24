using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;
using Lifestone.Tests.Shared.Net;
using Xunit;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// M6 sprint (<c>m6-refresh-walk-gate</c>): the walk dropped for a buff line's recast that the next decision does not make. Live, runs 9, 10 and 11 (<c>cache/m6/sprint/run9/step3-levelup.log</c> from 2026-11-21 03:10:58 UTC: 70 drops
/// in 69.7 s, each "the walk is dropped: Impenetrability has lapsed", and no recast between them): the drop read the way out's guard with the attackers on her only, while the decision reads the refresh's own hostile (a hit within
/// <see cref="FightScenario.RefreshQuietSeconds"/>, or a target creature within the refresh's reach). With a Tusker Slave the walk went to inside the reach and no attack on her, the drop's guard let the recast go and the
/// decision's refused it for the way out's mana, so the walk restarted about once a second. The rule now: one gate, the decision's, read in its order before the drop. Over the scripted caster; nothing here needs a server.
/// </summary>
public sealed class FightRefreshWalkGateTests(ITestOutputHelper output)
{
    private static readonly WayOutLine WayOut = ManaWayOut.LineOf(50, 10);

    private const string Line = "Impenetrability";

    /// <summary>The refresh's reach in these tests, in metres: the tusker at 35 m is within it and out of the bolt's 30 m (the rig's range), so the fight walks to it and the refresh reads it hostile.</summary>
    private const double Reach = 40;

    private void Dump(FightManaTests.Rig r)
    {
        foreach (var line in r.Log.Lines.Where(l => l.Contains("buff refresh", StringComparison.Ordinal) || l.Contains("way out", StringComparison.Ordinal) || l.Contains("walking:", StringComparison.Ordinal)).Take(60))
        {
            output.WriteLine(line);
        }
    }

    private static string? LineOf(uint spell) => ArenaProfile.Lines.FirstOrDefault(l => l.IsBuff && l.Spells.Any(s => s.Id == spell))?.Name;

    private static bool Recast(FightManaTests.Rig r) => r.Caster.Answered.Any(a => !a.Fizzled && LineOf(a.Spell) == Line);

    /// <summary>The way out's number for the line: the pass's level at ACE's worst roll on the worn leather, plus the line (the guard's own sum, <c>FightScenario.BuffGuardPrice</c>; m6-armour-recast).</summary>
    private static uint GuardNeed(FightManaTests.Rig r) => FightArmourRecastTests.GuardPrice(r, Line) + WayOut.Line;

    /// <summary>
    /// Run 9's shape: the climber, Impenetrability under the 30 s hard floor, the way out armed, a Tusker Slave 35 m off (in the refresh's reach, out of the bolt's range: the fight walks to it, and the walk never arrives), and no
    /// attack on her. <paramref name="manaOverNeed"/> sets the mana against the guard's need: under it, with no fill to be had (no Stamina to Mana, no stamina drain, no drink), the guard refuses the recast. <paramref name="left"/> is the
    /// line's time left at the start: under the floor at once (25 s), or falling under it in the walk (33 s: the lookahead does not run while the tusker is in reach, and the hard floor is 30 s).
    /// </summary>
    private (FightManaTests.Rig Rig, FightScenario Scenario, FightManaTests.Walk Walk, uint Need, uint Tusker) Shape(int manaOverNeed, double left = 25)
    {
        var r = new FightManaTests.Rig(mana: 400, stamina: 200, manaPotions: 0, knowsRevitalize: false, knowsDrain: true, knowsStaminaDrain: false, knowsDance: false) { HitsToKill = 400, Fight = new FightOptions { Kills = 200, MaxLevel = 1, Seconds = 3600 } };
        r.R.H.State.Self.Name = MageTemplate.ClimberName;
        r.Caster.ManaRegenPerSecond = 0; // the mana stays where the test puts it
        r.Caster.StaminaRegenPerSecond = 0;
        var tusker = r.AddTusker(FightManaTests.PlayerY + 35);
        FightF24Tests.Prime(r, l => l.Name == Line ? left : 1500);
        var need = GuardNeed(r);
        r.Caster.SetVitals((uint)Math.Max(0, (int)need + manaOverNeed), 200);
        r.R.Tick();
        var walk = new FightManaTests.Walk { TicksPerLeg = 1_000_000 };
        var scenario = r.Scenario(walk);
        scenario.RequestBuffRefresh(300, Reach, "a line under the 300 s margin");
        scenario.ArmWayOut(WayOut);
        return (r, scenario, walk, need, tusker);
    }

    [Fact]
    public void A_refresh_whose_cast_the_way_outs_guard_refuses_does_not_drop_the_walk_and_says_so_once()
    {
        var (r, scenario, walk, need, _) = Shape(manaOverNeed: -60);
        Assert.True(r.Mana < need, $"mana {r.Mana} under the guard's {need}");

        r.Run(scenario, 20, 0.1);
        Dump(r);

        Assert.True(walk.Legs >= 1, "the fight walks toward the tusker");
        Assert.Equal(0, scenario.WalksDroppedForBuffs); // the old drop: about one a second, each restarting the walk (run 9: 70 in 69.7 s)
        Assert.Equal(1, walk.Legs); // one walk, never restarted
        Assert.False(Recast(r), "the guard refuses the recast: no cast");
        var kept = r.Log.Lines.Where(l => l.Contains("buff refresh: the walk goes on: " + Line, StringComparison.Ordinal)).ToList();
        Assert.Single(kept); // logged once a line and reason, though its numbers move
        Assert.Contains("the next decision would not recast it now: the hard floor: the way out's guard refuses " + Line, kept[0], StringComparison.Ordinal);
        Assert.Contains("is 35 m away", kept[0], StringComparison.Ordinal); // the decision's own hostile read: the target creature within the reach
        Assert.DoesNotContain(r.Log.Lines, l => l.Contains("buff refresh: the walk is dropped", StringComparison.Ordinal));
    }

    [Fact]
    public void A_refresh_the_gate_lets_go_drops_the_walk_and_the_next_decision_casts_it()
    {
        var (r, scenario, walk, need, _) = Shape(manaOverNeed: 50, left: 33);
        Assert.True(r.Mana >= need, $"mana {r.Mana} over the guard's {need}");

        r.Run(scenario, 20, 0.1, () => Recast(r));
        Dump(r);

        Assert.True(walk.Legs >= 1, "the fight walked toward the tusker before the line fell under the floor");
        Assert.True(Recast(r), "the line was recast");
        Assert.Equal(1, scenario.WalksDroppedForBuffs);
        var lines = r.Log.Lines.ToList();
        var drop = lines.FindIndex(l => l.Contains("buff refresh: the walk is dropped: " + Line, StringComparison.Ordinal));
        Assert.True(drop >= 0, "the drop line");
        Assert.Contains("check before: the hard floor, the gate lets it go", lines[drop], StringComparison.Ordinal);
        var after = lines.FindIndex(drop, l => l.Contains("buff refresh: check after the walk's drop for " + Line, StringComparison.Ordinal));
        Assert.True(after > drop, "the check after the drop");
        Assert.Contains("the pass of " + Line + " began", lines[after], StringComparison.Ordinal);
        Assert.DoesNotContain(lines, l => l.Contains("buff refresh: the walk goes on", StringComparison.Ordinal));
    }

    [Fact]
    public void Once_the_hostile_is_gone_the_held_line_drops_the_walk_and_is_cast()
    {
        // The same refusal; then the tusker leaves the reach (it is killed elsewhere, as live a lull comes): the next check reads no hostile, the guard lets the recast go, and the walk is dropped once for it.
        var (r, scenario, walk, _, tusker) = Shape(manaOverNeed: -60);
        r.Run(scenario, 5, 0.1);
        Assert.Equal(0, scenario.WalksDroppedForBuffs);
        r.AddTusker(FightManaTests.PlayerY + 60); // the walk's next target, out of the reach
        r.R.Raw(AceWireWriters.ObjectDelete(tusker, 1)); // the first tusker gone
        r.Run(scenario, 20, 0.1, () => Recast(r));
        Dump(r);

        Assert.True(Recast(r), "the line was recast once no hostile was in reach");
        Assert.Equal(1, scenario.WalksDroppedForBuffs);
        Assert.Contains(r.Log.Lines, l => l.Contains("buff refresh: check after the walk's drop for " + Line, StringComparison.Ordinal) && l.Contains("began", StringComparison.Ordinal));
        _ = walk;
    }
}
