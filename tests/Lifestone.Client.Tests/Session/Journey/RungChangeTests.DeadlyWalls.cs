using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.World;
using Lifestone.Data.Animation;
using Lifestone.Data.World;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The wake rule's reroutes round groups she cannot beat (docs/session.md section 200.6), replaying the Mire Hill walk of <c>cache/m6/sprint/run-fresh-m6r7n/step3-levelup.log</c> (2026-12-10 01:38:18 UTC): the first reroute went round
/// the camp of 0x8000F251; the new route met the camp of 0x8000F946, which held 0x80005AC9 of the first, so the rule took it for the group already walked round and the walk failed <c>deadly-on-route</c> after one reroute. Each Cynic is
/// read as the guard reads it live (<see cref="Vitals.CasterThreatTests.CynicOnHer"/>).
/// </summary>
public sealed partial class RungChangeTests
{
    /// <summary>
    /// A rig of Cynics standing at <paramref name="cynics"/> (along, off from her start, metres) whose walk <c>n</c> runs <paramref name="routes"/>[n - 1] (a heading in degrees from her start's east and a length): every walk runs 30 s
    /// but the last, which runs 2 s and arrives.
    /// </summary>
    /// <summary>The rig's healed death chance of one Cynic alone on her: over the 1 % bar, so its class is a wall (<see cref="RatedSpotHer.Unbeatable"/>).</summary>
    private const double CynicHealedDeath = 0.05;

    private static (RungRig Rig, JourneyContext Context) CynicFieldRig((float Along, float Off)[] cynics, (float Degrees, float Metres)[] routes)
    {
        var (t, context) = RunPastRig(anim: 3.0, seconds: 30);
        var runs = 0;
        t.Travel.RunsFor = r => r.Destination.Name != "entry-front" ? null : ++runs < routes.Length ? 30 : runs == routes.Length ? 2 : null;
        var (incoming, largest) = Vitals.CasterThreatTests.CynicOnHer();
        context.Facts.Race = (_, _) => WalkingRace();
        context.Facts.ComingRead = (_, _, guid, at, heard, chase) => new ComingCreature(guid, "Mosswart Cynic", at, heard, incoming, largest, 4275, 102.5, chase + "; read as the Cynic (the test's guard)");
        context.Facts.WallDeath = (_, wcid) => wcid == MosswartCynicWcid ? CynicHealedDeath : 0; // the walls' measure: the rig's Cynic is over the 1 % bar
        var owner = new object();
        var (walks, east, side) = (0, 0f, 0f);
        var start = Vector3.Zero;
        t.Travel.OnRun = (r, ran, arrived) =>
        {
            if (ran != 0 || arrived || r.Destination.Name != "entry-front")
            {
                return;
            }

            var here = t.R.H.State.Self.Position!.Value;
            if (++walks == 1)
            {
                (east, side, start) = (here.Origin.X > 96 ? -1f : 1f, here.Origin.Y > 96 ? -1f : 1f, here.Origin);
                for (var i = 0; i < cynics.Length; i++)
                {
                    StandsAt(t, Cynic + (uint)i, "Mosswart Cynic", new Vector3(east * cynics[i].Along, side * cynics[i].Off, 0), MosswartCynicWcid);
                }
            }

            var (degrees, metres) = routes[Math.Min(walks, routes.Length) - 1];
            var heading = new Vector3(east * MathF.Cos(degrees * MathF.PI / 180f), side * MathF.Sin(degrees * MathF.PI / 180f), 0);
            List<NavWaypoint> points = [new NavWaypoint(here, false), new NavWaypoint(new CellFrame(here.CellId, new AcFrame(start + (heading * metres), Quaternion.Identity)), false)];
            t.R.H.State.Objects.WalkAwareness.PublishRoute(owner, new NavPath(NavPathStatus.Found, points, null, []));
        };
        return (t, context);
    }

    /// <summary>
    /// The bug fix (F-1172): two camps share a Cynic. Walk 1 meets the camp of the first two (the second 22 m from the first, in its hearing), walk 2 the camp of the third and that shared second. On master the shared member made the
    /// second camp the group already walked round, so the walk failed <c>deadly-on-route</c>; now it is walked round too, its discs walls, and walk 3 arrives with no cast.
    /// </summary>
    [Fact]
    public void A_second_deadly_camp_that_shares_a_member_with_the_first_is_walked_round_too()
    {
        var (t, context) = CynicFieldRig([(60f, -10f), (60f, 12f), (60f, 30f)], [(0f, 100f), (29.5f, 115f), (-45f, 100f)]);
        var (run, status) = t.RunStation(new RungChangeStation(), context);

        var trace = string.Join(" || ", t.R.H.Log.Lines.Where(l => l.Contains("aggro", StringComparison.Ordinal)).Take(20));
        Assert.True(status == ScenarioStatus.Succeeded, trace);
        Assert.Contains(" fail=none ", run.VerdictFields(), StringComparison.Ordinal);
        var reroutes = t.Lines("the walk is stopped: aggro: reroute: the group of 'Mosswart Cynic' ");
        Assert.Equal(2, reroutes.Count);
        Assert.Contains("(reroute 2 of at most 6 on this leg", reroutes[1], StringComparison.Ordinal);
        Assert.Contains("0x800199F3", string.Join(" ", t.Lines("aggro: group: ")), StringComparison.Ordinal); // the shared member is in both camps' lines
        Assert.Empty(t.Lines("aggro: " + WakeReachWalk.DeadlyOnRoute));
        Assert.Contains(" reroutes=2 ", Assert.Single(t.Lines("aggro: the run leg to entry-front: ")), StringComparison.Ordinal);
        Assert.Equal(0, CastsAt(t, Cynic) + CastsAt(t, Cynic + 1) + CastsAt(t, Cynic + 2));
    }

    /// <summary>
    /// The replan bound: seven camps, one on each walk's new heading and none on another's. The leg walks round six (<see cref="WakeReachWalk.MaxLegReroutes"/>), and at the seventh the walk stops before its disc and fails by name,
    /// saying the reroutes are spent: no fight, no cast.
    /// </summary>
    [Fact]
    public void Past_the_legs_reroutes_a_deadly_camp_on_the_route_fails_the_walk_by_name()
    {
        const int Camps = WakeReachWalk.MaxLegReroutes + 1;
        var headings = Enumerable.Range(0, Camps).Select(i => -75f + (i * 25f)).ToArray();
        var cynics = headings.Select(d => (MathF.Cos(d * MathF.PI / 180f) * 70f, MathF.Sin(d * MathF.PI / 180f) * 70f)).ToArray();
        var (t, context) = CynicFieldRig(cynics, [.. headings.Select(d => (d, 100f)), (0f, 1f)]);
        var (run, status) = t.RunStation(new RungChangeStation(), context);

        var trace = string.Join(" || ", t.R.H.Log.Lines.Where(l => l.Contains("aggro", StringComparison.Ordinal) || l.Contains("FAILED", StringComparison.Ordinal)).Take(24));
        Assert.True(status == ScenarioStatus.Failed, trace);
        Assert.Contains("aggro:" + WakeReachWalk.DeadlyOnRoute, run.VerdictFields(), StringComparison.Ordinal);
        Assert.Equal(WakeReachWalk.MaxLegReroutes, t.Lines("the walk is stopped: aggro: reroute: the group of 'Mosswart Cynic' ").Count);
        var stop = Assert.Single(t.Lines("the walk is stopped: aggro: deadly-on-route: 'Mosswart Cynic' "));
        Assert.Contains($"the leg's {WakeReachWalk.MaxLegReroutes} reroutes are spent ({WakeReachWalk.MaxLegReroutes} made)", stop, StringComparison.Ordinal);
        Assert.Equal(0, Enumerable.Range(0, Camps).Sum(i => CastsAt(t, Cynic + (uint)i)));
    }

    /// <summary>
    /// The walls are the run's, not the leg's (the owner's ruling: every style of walk the same): after the leg, the feed every walker reads (a hunt's, a fight's point goals, a trip's) still makes each Cynic's wake disc a wall,
    /// and a Cynic the server has chasing her is the fight's, not a wall. Fails before: the leg's end took the reader off the board, so no later walk planned round them.
    /// </summary>
    [Fact]
    public void After_the_leg_every_walks_feed_still_walls_the_creatures_she_cannot_beat_but_not_one_chasing_her()
    {
        var (t, context) = CynicFieldRig([(60f, -10f), (60f, 12f), (60f, 30f)], [(0f, 100f), (29.5f, 115f), (-45f, 100f)]);
        t.RunStation(new RungChangeStation(), context);
        var near = StandAgain(t);
        Chases(t, near + 2);

        var feed = new HostileCreatureFeed(t.R.H.State.Objects, t.R.H.State.Self.Guid);
        var layer = new List<NavCreature>();
        feed.Fill(NavMap.FromCellFrame(t.R.H.State.Self.Position!.Value).Global, 500f, layer);

        Assert.All([near, near + 1], g => Assert.True(layer.Single(c => c.Guid == g).Wall > layer.Single(c => c.Guid == g).Radius, $"0x{g:X8} is no wall"));
        Assert.Equal(0f, layer.Single(c => c.Guid == near + 2).Wall);
        Assert.Contains(context.Facts.Walls.WalledNow(), w => w.Guid == near);
    }

    /// <summary>
    /// The walls' one measure is the healed death chance against the 1 % bar (<see cref="GroundPickRule.DeathBar"/>, the simulator's healed bar): a class at 0.13 % (four Grievvers' figure on her level-80 sheet) is no wall,
    /// one at 3.9 % (one Banderling Crusher's, toolsight-sim.ps1 matchup 43485) is. Fails before: the walls read the vitals guard's race, which called the rig's Cynic a wall whatever its healed chance.
    /// </summary>
    [Theory]
    [InlineData(0.0013, false)]
    [InlineData(0.039, true)]
    public void A_class_is_a_wall_only_when_its_healed_death_chance_is_over_the_bar(double healed, bool wall)
    {
        var (t, context) = CynicFieldRig([(60f, -10f), (60f, 12f), (60f, 30f)], [(0f, 100f), (29.5f, 115f), (-45f, 100f)]);
        context.Facts.WallDeath = (_, wcid) => wcid == MosswartCynicWcid ? healed : 0;
        t.RunStation(new RungChangeStation(), context);
        var near = StandAgain(t);

        var feed = new HostileCreatureFeed(t.R.H.State.Objects, t.R.H.State.Self.Guid);
        var layer = new List<NavCreature>();
        feed.Fill(NavMap.FromCellFrame(t.R.H.State.Self.Position!.Value).Global, 500f, layer);

        Assert.Equal(wall, layer.Single(c => c.Guid == near).Wall > layer.Single(c => c.Guid == near).Radius);
        Assert.Equal(wall, context.Facts.Walls.WalledNow().Any(w => w.Guid == near));
    }

    /// <summary>Three more Cynics, beside her where she stands after the leg (its arrival left the field's far behind): the feed of any later walk sees them. Returns the first one's guid.</summary>
    private static uint StandAgain(RungRig t)
    {
        const uint near = Cynic + 16;
        for (var i = 0u; i < 3; i++)
        {
            StandsAt(t, near + i, "Mosswart Cynic", new Vector3(60f, (22f * i) - 10f, 0), MosswartCynicWcid);
        }

        return near;
    }
}
