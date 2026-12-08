using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.World;
using Lifestone.Data.Animation;
using Lifestone.Data.World;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The wake rule's reroutes kept by group (docs/session.md section 200.6), replaying the leg Dora died on toward the Mount Lethe Magma Tubes portal (her game log of 2026-12-06, 05:45:26 to 05:47:26 UTC): a group of four coral golems
/// on the road, met again a reroute later with a fifth member called in, then a group of four Raider Juggernauts. On master the golems' second sighting was a new group by its member list, so it took the leg's second and last
/// reroute, and the juggernauts got none: the run past stood for them and she died. The creatures are the log's kinds by weenie class (their sight and hearing from the bestiary); each is priced at 30 a second, more than her heal
/// of 9.4 holds, so every group reads too many at once with none of a piece won. Every walk to the entry's front runs 40 s (at most 6 of them) along her cell and publishes a straight route 130 m ahead.
/// </summary>
public sealed partial class RungChangeTests
{
    private const uint AcidicCoralGolemWcid = 15266;
    private const uint CoralGolemWcid = 7626;
    private const uint CoralGolemOtherWcid = 7507;
    private const uint RaiderJuggernautWcid = 36836;
    private const uint RaiderJuggernautOtherWcid = 24285;

    private const uint Golem1 = 0x80012B5D;
    private const uint Golem2 = 0x80012A42;
    private const uint Golem3 = 0x80012B5E;
    private const uint Golem4 = 0x80012B60;
    private const uint Golem5 = 0x80013639;
    private const uint Juggernaut1 = 0x80013723;
    private const uint Juggernaut2 = 0x80013726;
    private const uint Juggernaut3 = 0x8001372C;
    private const uint Juggernaut4 = 0x8001372E;

    /// <summary>
    /// The rig (see the class). The golems stand 28 to 34 m along and 5 to 12 m off the road, their discs met from 16.4 m along (the first, 'Acidic Coral Golem' 0x80012B5D) and left behind by 47 m; the fifth joins at the second walk's
    /// start, 2.6 m from the first. The juggernauts stand once she is 50 m along, at 100 to 106 m along and 10 to 16 m off, their discs met from 77.6 m along.
    /// </summary>
    private static (RungRig Rig, JourneyContext Context) LetheRig()
    {
        var (t, context) = RunPastRig(anim: 1.0, seconds: 40);
        context.Facts.Race = (_, _) => WalkingRace();
        context.Facts.ComingRead = (_, _, guid, at, heard, chase) => new ComingCreature(guid, "creature", at, heard, 30, 11, 517, 22.6, chase + "; the test's guard");
        var runs = 0;
        t.Travel.RunsFor = r => r.Destination.Name == "entry-front" && runs++ < 6 ? 40 : null;
        var owner = new object();
        var (walks, juggernauts) = (0, false);
        var (east, startX) = (0f, 0f);
        t.Travel.OnRun = (r, ran, arrived) =>
        {
            if (r.Destination.Name != "entry-front" || arrived)
            {
                return;
            }

            var here = t.R.H.State.Self.Position!.Value;
            if (east == 0f)
            {
                (east, startX) = (here.Origin.X > 96 ? -1f : 1f, here.Origin.X); // the rig's run, away from the landblock's nearer edge
                StandsAt(t, Golem1, "Acidic Coral Golem", new Vector3(east * 30f, 5f, 0), AcidicCoralGolemWcid);
                StandsAt(t, Golem2, "Coral Golem", new Vector3(east * 34f, 12f, 0), CoralGolemWcid);
                StandsAt(t, Golem3, "Coral Golem", new Vector3(east * 28f, 9f, 0), CoralGolemOtherWcid);
                StandsAt(t, Golem4, "Acidic Coral Golem", new Vector3(east * 33f, 4f, 0), AcidicCoralGolemWcid);
            }

            if (ran == 0)
            {
                if (++walks == 2)
                {
                    StandsAt(t, Golem5, "Coral Golem", new Vector3((startX + (east * 31f)) - here.Origin.X, 8f, 0), CoralGolemWcid); // called in: the group grew to five
                }

                var end = new CellFrame(here.CellId, new AcFrame(here.Origin + new Vector3(east * 130f, 0, 0), Quaternion.Identity));
                t.R.H.State.Objects.WalkAwareness.PublishRoute(owner, new NavPath(NavPathStatus.Found, [new NavWaypoint(here, false), new NavWaypoint(end, false)], null, []));
            }

            if (!juggernauts && (here.Origin.X - startX) * east >= 50f)
            {
                juggernauts = true;
                var back = startX - here.Origin.X;
                StandsAt(t, Juggernaut1, "Raider Juggernaut", new Vector3(back + (east * 100f), 10f, 0), RaiderJuggernautWcid);
                StandsAt(t, Juggernaut2, "Raider Juggernaut", new Vector3(back + (east * 106f), 13f, 0), RaiderJuggernautWcid);
                StandsAt(t, Juggernaut3, "Raider Juggernaut", new Vector3(back + (east * 100.5f), 10.5f, 0), RaiderJuggernautWcid);
                StandsAt(t, Juggernaut4, "Raider Juggernaut", new Vector3(back + (east * 104f), 16f, 0), RaiderJuggernautOtherWcid);
            }
        };
        return (t, context);
    }

    /// <summary>
    /// The bug fix: the golems are walked round once, as a group known by its members, so their second sighting with a fifth member is the same group (its run past said with "after its reroute"), and the juggernauts that come
    /// after get a reroute of their own. On master the golems took both of the leg's reroutes and the juggernauts' line read "after 2 reroute(s)".
    /// </summary>
    [Fact]
    public void A_group_met_after_another_groups_reroutes_still_gets_its_own_reroute()
    {
        var (t, context) = LetheRig();
        var (run, status) = t.RunStation(new RungChangeStation(), context);

        var trace = string.Join(" || ", t.R.H.Log.Lines.Where(l => l.Contains("aggro", StringComparison.Ordinal)).Take(24));
        Assert.True(status == ScenarioStatus.Succeeded, trace);
        Assert.Contains(" fail=none ", run.VerdictFields(), StringComparison.Ordinal);
        var golems = t.Lines("aggro: group: 'Acidic Coral Golem' 0x80012B5D (class 15266)");
        Assert.Equal(2, golems.Count); // four, then five once the fifth stands: a new member list, the same group
        Assert.Contains("4 at once: too-many (0 of 4: ", golems[0], StringComparison.Ordinal);
        Assert.Contains("5 at once: too-many (0 of 5: ", golems[1], StringComparison.Ordinal);
        var golemReroute = Assert.Single(t.Lines("the walk is stopped: aggro: reroute: the group of 'Acidic Coral Golem' 0x80012B5D"));
        Assert.Contains("(reroute 1 of at most 6 on this leg, one a group;", golemReroute, StringComparison.Ordinal);
        var ranPast = Assert.Single(t.Lines("aggro: the group of 'Acidic Coral Golem' 0x80012B5D is more than she takes at once (0 of 5)"));
        Assert.Contains("the walker's route still meets it after its reroute with it avoided 10 times harder", ranPast, StringComparison.Ordinal);
        Assert.Contains("the run past stands for it", ranPast, StringComparison.Ordinal);
        Assert.Contains("4 at once: too-many (0 of 4: ", Assert.Single(t.Lines("aggro: group: 'Raider Juggernaut' 0x80013723 (class 36836)")), StringComparison.Ordinal);
        var juggernautReroute = Assert.Single(t.Lines("the walk is stopped: aggro: reroute: the group of 'Raider Juggernaut' 0x80013723 (4)"));
        Assert.Contains("(reroute 2 of at most 6 on this leg, one a group;", juggernautReroute, StringComparison.Ordinal);
        Assert.Empty(t.Lines("reroutes are spent"));
        Assert.Equal(2, t.Lines("aggro: reroute: the walk to entry-front is planned again from ").Count);
        var end = Assert.Single(t.Lines("aggro: the run leg to entry-front: "));
        Assert.Contains(" reroutes=2 ", end, StringComparison.Ordinal); // what is left of each group as she passes is judged again, the same group by its members, and run past
        Assert.Contains(" walls=0 left=0 ", end, StringComparison.Ordinal);
        Assert.Equal(0, t.R.H.State.Objects.WalkAwareness.Harder);
        Assert.DoesNotContain(t.Events, e => e.StartsWith("cast:", StringComparison.Ordinal));
    }

    /// <summary>
    /// --walk-losing-group=wall over the same road: the golems' discs become a wall to the planner and the walk is planned again; the rig's walker still runs the straight road, so at the second sighting the route still meets the group,
    /// no piece is won, and she does not run past it: the leg stops by name and leaves by its retreat (the rig's book holds no Lifestone Recall, so the walk back to the leg's start), failing <c>retreat:run:walked-back</c>. The
    /// juggernauts are never reached, and every wall is gone at the leg's end.
    /// </summary>
    [Fact]
    public void Under_the_wall_a_group_no_way_goes_round_is_left_by_the_legs_retreat_never_run_past()
    {
        var (t, context) = LetheRig();
        t.R.H.State.Objects.WalkAwareness.LosingGroup = LosingGroupMode.Wall;
        var (run, status) = t.RunStation(new RungChangeStation(), context);

        var trace = string.Join(" || ", t.R.H.Log.Lines.Where(l => l.Contains("aggro", StringComparison.Ordinal) || l.Contains("retreat", StringComparison.Ordinal)).Take(24));
        Assert.True(status == ScenarioStatus.Failed, trace);
        Assert.Contains(" fail=retreat:run:walked-back ", run.VerdictFields(), StringComparison.Ordinal);
        var reroute = Assert.Single(t.Lines("the walk is stopped: aggro: reroute: the group of 'Acidic Coral Golem' 0x80012B5D (4)"));
        Assert.Contains("its discs, each 0.5 m wider, are a wall to the walker's planner (--walk-losing-group=wall)", reroute, StringComparison.Ordinal);
        var leave = Assert.Single(t.Lines("the walk is stopped: aggro: no way round: the group of 'Acidic Coral Golem' 0x80012B5D is more than she takes at once (0 of 5)"));
        Assert.Contains("after its reroute with it a wall", leave, StringComparison.Ordinal);
        Assert.Contains("she does not run past it; she leaves by the leg's retreat", leave, StringComparison.Ordinal);
        Assert.Single(t.Lines($"retreat due on the walk: why={WakeReachWalk.NoWayRoundWhy}: aggro: no way round: "));
        Assert.Contains("-> way=walk-back", Assert.Single(t.Lines($"retreat on run: check before: why={WakeReachWalk.NoWayRoundWhy} ")), StringComparison.Ordinal);
        Assert.Empty(t.Lines("the run past stands for it"));
        Assert.Empty(t.Lines("aggro: group: 'Raider Juggernaut'"));
        Assert.Contains(" walls=1 left=1 ", Assert.Single(t.Lines("aggro: the run leg to entry-front: ")), StringComparison.Ordinal);
        Assert.Equal(0, t.R.H.State.Objects.WalkAwareness.Walls);
    }

    /// <summary>The two moves' sentences for the HUD: the why first, the creatures by name and count, no jargon.</summary>
    [Fact]
    public void The_walk_round_and_the_turn_back_are_told_in_a_players_words()
    {
        Assert.Equal("Too many to fight at once ahead (4 Raider Juggernauts): going around them.", AutopilotPlain.GoesRoundGroup("Raider Juggernaut", 4, alike: true));
        Assert.Equal("Too many to fight at once ahead (a pack of 5 led by an Acidic Coral Golem), and no way around them: turning back.", AutopilotPlain.NoWayRoundGroup("Acidic Coral Golem", 5, alike: false));
        Assert.Equal("Too strong to fight ahead (an Armored Tusker): going around it.", AutopilotPlain.GoesRoundGroup("Armored Tusker", 1, alike: true));
        foreach (var line in new[] { AutopilotPlain.GoesRoundGroup("Raider Juggernaut", 4, true), AutopilotPlain.GoesRoundGroup("Acidic Coral Golem", 5, false), AutopilotPlain.NoWayRoundGroup("Armored Tusker", 1, true), AutopilotPlain.NoWayRoundGroup("Raider Juggernaut", 4, true) })
        {
            Assert.True(AutopilotPlain.Jargon(line) is null, $"jargon '{AutopilotPlain.Jargon(line)}' in: {line}");
        }
    }
}
