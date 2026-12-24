using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.World;
using Lifestone.Data.Animation;
using Lifestone.Data.World;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The wake rule on a travel leg (docs/session.md section 200). Over the run past rig (<see cref="RunPastRig"/>: her run east or west along her cell at 4 m/s) the walk publishes a straight route of
/// 80 m ahead of her (the walker's own route, as <see cref="JourneyRunLeg"/> publishes its runner's), an idle Armored Tusker (weenie 11540: sight 25 m by the world database, the bestiary's behaviour table) stands 60 m along it and 10 m off,
/// and a Kilif Zefir (weenie 2610: sight 26 m) 30 m along and 35 m off. Neither chases her or attacks her: on master the walk runs into the tusker's disc and waits to be attacked; these tests fail there. The vitals guard's race and
/// its read of each creature are given as the autopilot gives them, at sprint run 10's live numbers (the fight-as-they-come tests'): her health 245, the heal she can sustain 9.4 a second, the next heal 3.8 s; a creature's 517 health,
/// her 22.6 s to kill one, a largest hit of 11. The bodies are the feed's fallback of 1 m (the rig holds no dats).
/// </summary>
public sealed partial class RungChangeTests
{
    private const uint Sleeper = 0x80001980;
    private const uint Beside = 0x80001981;
    private const uint KilifZefirWcid = 2610;

    [Fact]
    public void A_wounded_pull_is_finished_before_a_chase_motion_arrives()
    {
        var (t, context) = SleeperRig(incoming: 14.8 / 5);
        var shots = 0;
        t.CastAt = (_, target) =>
        {
            if (target == Sleeper && ++shots == 1)
            {
                Assert.True(t.R.H.State.Objects.TryGet(target, out var tusker));
                tusker.Health = 0.19f;
            }
            else t.Kill(target);
        };
        var (_, status) = t.RunStation(new RungChangeStation(), context);
        Assert.Equal(ScenarioStatus.Succeeded, status);
        Assert.True(shots == 2, string.Join(" | ", t.Lines("fight-back:").Concat(t.Lines("aggro: pull"))));
    }

    /// <summary>An attackable creature that has not attacked, at <paramref name="offset"/> from her (the rig's <see cref="RungRig.Bystander"/>, off her line too).</summary>
    private static void StandsAt(RungRig t, uint guid, string name, Vector3 offset, uint wcid)
    {
        var here = t.R.H.State.Self.Position!.Value;
        var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), new AcPosition(here.CellId, here.Origin + offset, Quaternion.Identity), name: name);
        t.R.H.R.Reducer.OnCreateObject(t.R.H.R.Context, basis with { Weenie = basis.Weenie with { Name = name, WeenieClassId = wcid, ItemType = HostileReach.CreatureItemType, ObjectDescriptionFlags = HostileReach.AttackableFlag } }, isUpdate: false);
    }

    /// <summary>
    /// The rig: at the run's first step to the entry's front the route ahead is published and the two creatures stand; each creature is priced by the guard's read at <paramref name="incoming"/> a second.
    /// </summary>
    private static (RungRig Rig, JourneyContext Context) SleeperRig(double incoming, Action<RungRig, float>? more = null)
    {
        var (t, context) = RunPastRig(anim: 3.0, seconds: 30);
        context.Facts.Race = (_, _) => WalkingRace();
        context.Facts.ComingRead = (_, _, guid, at, heard, chase) => new ComingCreature(guid, "Armored Tusker", at, heard, incoming, 11, 517, 22.6, chase + "; run 10's numbers (the test's guard)");
        var owner = new object();
        t.Travel.OnRun = (r, ran, arrived) =>
        {
            if (ran != 0 || r.Destination.Name != "entry-front" || t.R.H.State.Objects.TryGet(Sleeper, out _))
            {
                return;
            }

            var here = t.R.H.State.Self.Position!.Value;
            var east = here.Origin.X > 96 ? -1f : 1f; // the rig's run: away from the landblock's nearer edge
            var end = new CellFrame(here.CellId, new AcFrame(here.Origin + new Vector3(east * 80f, 0, 0), Quaternion.Identity));
            var path = new NavPath(NavPathStatus.Found, [new NavWaypoint(here, false), new NavWaypoint(end, false)], null, []);
            t.R.H.State.Objects.WalkAwareness.PublishRoute(owner, path);
            StandsAt(t, Sleeper, "Armored Tusker", new Vector3(east * 60f, 10f, 0), ArmoredTuskerWcid);
            StandsAt(t, Beside, "Kilif Zefir", new Vector3(east * 30f, 35f, 0), KilifZefirWcid);
            more?.Invoke(t, east);
        };
        return (t, context);
    }

    /// <summary>
    /// The travel leg's guarded walk keeps the walls' margin at her stand (<see cref="WalkAwareness.WallMarginMetres"/>; the quest walk's twin: <c>QuestWakeReachTests</c>): a second Kilif Zefir sleeps 28.2 m off the road at 33.5 m
    /// along (its disc 27.5 m), 0.7 m outside its disc from the spot the tusker's pull takes without it (33.5 m along). Her stand moves back until it keeps 1.5 m off that disc. On master she stops 0.7 m from it.
    /// </summary>
    [Fact]
    public void The_travel_legs_pull_spot_keeps_the_walls_margin_off_a_disc_still_asleep()
    {
        const uint Second = 0x80001982;
        const float Along = 33.5f;
        const float Off = 28.2f;
        var (t, context) = SleeperRig(incoming: 14.8 / 5, (r, east) => StandsAt(r, Second, "Kilif Zefir", new Vector3(east * Along, -Off, 0), KilifZefirWcid));
        var (_, status) = t.RunStation(new RungChangeStation(), context);

        var trace = string.Join(" || ", t.R.H.Log.Lines.Where(l => l.Contains("aggro", StringComparison.Ordinal)).Take(20));
        Assert.True(status == ScenarioStatus.Succeeded, trace);
        var at = SpotMetres(Assert.Single(t.Lines("the walk is stopped: aggro: pull: she stops at the spot ")));
        var disc = 26f + NavCreatures.UnknownCreatureRadiusMetres + NavCreatures.PlayerRadiusMetres; // the Zefir's sight by the world database and the two bodies
        var from = MathF.Sqrt(((at - Along) * (at - Along)) + (Off * Off));
        Assert.True(from > disc + NavCreatures.SampleMetres + NavRunner.CrossTrackMetres, $"she stops {at:0.0} m along, {from - disc:0.00} m outside the second Zefir's disc: {trace}");
        Assert.Equal(1, CastsAt(t, Sleeper));
        Assert.Equal(0, CastsAt(t, Second));
    }

    /// <summary>The metres along the route of a pull's spot in its line (<c>she stops at the spot 3.3 m along the route</c>).</summary>
    internal static float SpotMetres(string line)
    {
        var m = System.Text.RegularExpressions.Regex.Match(line, @"she stops at the spot (\d+(?:\.\d+)?) m along the route");
        Assert.True(m.Success, line);
        return float.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// A group she takes: the Zefir is bypassed by name with its numbers (its disc 27.5 m, the road 35 m from it, 7.5 m clear); the tusker's disc (26.5 m: its sight 25 m and the two bodies) cannot be kept out of, so it is judged (one at
    /// once, the race reads winning), she walks on to its spot outside the disc, stops there, and the fight-back opens on it with her bolt though it never attacked; it dies, the walk is planned again and arrives. The leg's line counts it.
    /// </summary>
    [Fact]
    public void A_group_the_road_cannot_keep_out_of_is_pulled_from_her_spot_and_the_rest_are_bypassed_with_their_numbers()
    {
        var (t, context) = SleeperRig(incoming: 14.8 / 5);
        var (run, status) = t.RunStation(new RungChangeStation(), context);

        var trace = string.Join(" || ", t.R.H.Log.Lines.Where(l => l.Contains("aggro", StringComparison.Ordinal) || l.Contains("fight-back", StringComparison.Ordinal)).Take(20));
        Assert.True(status == ScenarioStatus.Succeeded, trace);
        Assert.Contains(" fail=none ", run.VerdictFields(), StringComparison.Ordinal);
        var bypass = Assert.Single(t.Lines("aggro: bypass: 'Kilif Zefir' 0x80001981 (class 2610): its wake disc 27.5 m (sight 26 m + its body 1.00 m + hers 0.48 m); the route passes 35.0 m from it 30.0 m along, 7.5 m clear: it sleeps as she passes"));
        Assert.NotNull(bypass);
        var group = Assert.Single(t.Lines("aggro: group: 'Armored Tusker' 0x80001980 (class 11540) wakes when the route comes within 26.5 m of it (its sight 25 m + its body 1.00 m + hers 0.48 m), 35.5 m along; it calls no friend"));
        Assert.Contains("1 at once: pull (1 of 1: all 1 at once: the race with them reads winning", group, StringComparison.Ordinal);
        var pull = Assert.Single(t.Lines("the walk is stopped: aggro: pull: she stops at the spot "));
        Assert.Contains("and opens the fight on 'Armored Tusker' 0x80001980 ", pull, StringComparison.Ordinal);
        Assert.Equal(1, CastsAt(t, Sleeper));
        Assert.Equal(0, CastsAt(t, Beside));
        Assert.Single(t.Lines("aggro: pull ended: the group of 'Armored Tusker' 0x80001980: 1 of 1 dead or gone (1 kill(s) of hers)"));
        Assert.Equal(2, t.Travel.Requests.Count(r => r.Destination.Name == "entry-front")); // planned again after the pull
        var end = Assert.Single(t.Lines("aggro: the run leg to entry-front: bypassed 1 creature(s)"));
        Assert.Contains("mode=pull bypassed=1 groups=1 pulls=1 splits=0 pull_kills=1 reroutes=0 ran_past=0", end, StringComparison.Ordinal);
        Assert.Equal(0, t.R.H.State.Objects.WalkAwareness.Harder);
    }

    /// <summary>
    /// A group she does not take: the tusker priced at 30 a second (her heal of 9.4 does not hold it): too many at once (0 of 1), so its disc is avoided harder and the walk planned again for another way, no fight and no cast; the leg's
    /// end leaves no creature avoided harder.
    /// </summary>
    [Fact]
    public void A_group_she_cannot_take_is_walked_round_with_no_fight()
    {
        var (t, context) = SleeperRig(incoming: 30);
        var (run, status) = t.RunStation(new RungChangeStation(), context);

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", t.R.H.Log.Lines.TakeLast(14)));
        Assert.Contains(" fail=none ", run.VerdictFields(), StringComparison.Ordinal);
        var group = Assert.Single(t.Lines("aggro: group: 'Armored Tusker' 0x80001980 (class 11540)"));
        Assert.Contains("1 at once: too-many (0 of 1: 0 of the 1 at once: with 'Armored Tusker' 0x80001980 too the race reads lost: ", group, StringComparison.Ordinal);
        Assert.Single(t.Lines("the walk is stopped: aggro: reroute: the group of 'Armored Tusker' 0x80001980 (1) is more than she takes at once"));
        Assert.Single(t.Lines("aggro: reroute: the walk to entry-front is planned again from "));
        Assert.Equal(0, CastsAt(t, Sleeper));
        Assert.Empty(t.Lines("fight-back 1 on the run leg"));
        Assert.Contains("reroutes=1", Assert.Single(t.Lines("aggro: the run leg to entry-front: ")), StringComparison.Ordinal);
        Assert.Equal(0, t.R.H.State.Objects.WalkAwareness.Harder);
    }

    /// <summary>--travel-aggro=report: the same reads and lines, and no act: she walks into the disc as before, no stop for it and no cast.</summary>
    [Fact]
    public void Under_report_the_plan_is_logged_and_decides_nothing()
    {
        var (t, context) = SleeperRig(incoming: 14.8 / 5);
        t.R.H.State.Objects.WalkAwareness.TravelAggro = TravelAggroMode.Report;
        var (run, status) = t.RunStation(new RungChangeStation(), context);

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", t.R.H.Log.Lines.TakeLast(14)));
        Assert.Single(t.Lines("aggro: bypass: 'Kilif Zefir' 0x80001981"));
        Assert.Single(t.Lines("aggro: report: she would stop here and pull the group of 'Armored Tusker' 0x80001980"));
        Assert.Empty(t.Lines("aggro: pull: "));
        Assert.Equal(0, CastsAt(t, Sleeper));
        Assert.Single(t.Travel.Requests, r => r.Destination.Name == "entry-front");
        Assert.Contains("mode=report", Assert.Single(t.Lines("aggro: the run leg to entry-front: ")), StringComparison.Ordinal);
    }

    /// <summary>--travel-aggro=off: no plan is read: no line, no stop.</summary>
    [Fact]
    public void Under_off_no_plan_is_read()
    {
        var (t, context) = SleeperRig(incoming: 14.8 / 5);
        t.R.H.State.Objects.WalkAwareness.TravelAggro = TravelAggroMode.Off;
        var (_, status) = t.RunStation(new RungChangeStation(), context);

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", t.R.H.Log.Lines.TakeLast(14)));
        Assert.Empty(t.Lines("aggro: "));
        Assert.Single(t.Travel.Requests, r => r.Destination.Name == "entry-front");
    }

    private const uint EdgeNear = 0x80001982;
    private const uint EdgeFar = 0x80001983;

    /// <summary>
    /// The rig of a group in pieces (docs/session.md section 200.6): every walk to the entry's front runs 20 s (at most 8 of them) and publishes its route, 80 m ahead; the Armored Tusker 60 m along and 10 m off calls one 20 m beyond the
    /// road from it (60 m along, 30 m off) and one 20 m on (80 m along, 10 m off), and those two stand 28.3 m apart, beyond each other's 25 m hearing. Each is priced at 4.5 a second: two are held by her heal of 9.4, three are not (the
    /// fight-as-they-come tests' count).
    /// </summary>
    private static (RungRig Rig, JourneyContext Context) PiecesRig()
    {
        var (t, context) = RunPastRig(anim: 3.0, seconds: 20);
        context.Facts.Race = (_, _) => WalkingRace();
        context.Facts.ComingRead = (_, _, guid, at, heard, chase) => new ComingCreature(guid, "Armored Tusker", at, heard, 4.5, 11, 517, 22.6, chase + "; the test's guard");
        var runs = 0;
        t.Travel.RunsFor = r => r.Destination.Name == "entry-front" && runs++ < 8 ? 20 : null;
        var owner = new object();
        var east = 0f;
        t.Travel.OnRun = (r, ran, arrived) =>
        {
            if (ran != 0 || r.Destination.Name != "entry-front")
            {
                return;
            }

            var here = t.R.H.State.Self.Position!.Value;
            if (east == 0f)
            {
                east = here.Origin.X > 96 ? -1f : 1f; // the rig's run, away from the landblock's nearer edge
                StandsAt(t, Sleeper, "Armored Tusker", new Vector3(east * 60f, 10f, 0), ArmoredTuskerWcid);
                StandsAt(t, EdgeNear, "Armored Tusker", new Vector3(east * 60f, 30f, 0), ArmoredTuskerWcid);
                StandsAt(t, EdgeFar, "Armored Tusker", new Vector3(east * 80f, 10f, 0), ArmoredTuskerWcid);
            }

            var end = new CellFrame(here.CellId, new AcFrame(here.Origin + new Vector3(east * 80f, 0, 0), Quaternion.Identity));
            t.R.H.State.Objects.WalkAwareness.PublishRoute(owner, new NavPath(NavPathStatus.Found, [new NavWaypoint(here, false), new NavWaypoint(end, false)], null, []));
        };
        return (t, context);
    }

    /// <summary>
    /// Too many at once, and no other way: the whole group (3) reads lost with the third, so its discs are avoided harder and the walk planned again; the rig's road still meets it, so she takes it in pieces. Opening on either edge
    /// tusker wakes it and the middle one (2, a race she wins); the far one's spot is the farther from it (70.2 m against 67.1 m, inside her reach less the stop's tolerance), so it is the piece. Its spot is short of the middle one's disc: she opens on the far one, kills it, and the
    /// rest (the middle one and the near edge, 2) is a new group she takes: one more pull, at the middle one. The near edge one then sleeps off the road (its disc never met): bypassed, and the walk arrives.
    /// </summary>
    [Fact]
    public void A_group_too_many_at_once_with_no_other_way_is_taken_in_pieces()
    {
        var (t, context) = PiecesRig();
        var (run, status) = t.RunStation(new RungChangeStation(), context);

        var trace = string.Join(" || ", t.R.H.Log.Lines.Where(l => l.Contains("aggro", StringComparison.Ordinal)).Take(24));
        Assert.True(status == ScenarioStatus.Succeeded, trace);
        Assert.Contains(" fail=none ", run.VerdictFields(), StringComparison.Ordinal);
        var groups = t.Lines("aggro: group: 'Armored Tusker' 0x80001980 (class 11540)");
        Assert.Equal(2, groups.Count); // the whole group, then what is left of it once the piece is dead
        Assert.Contains("3 at once: too-many (2 of 3: ", groups[0], StringComparison.Ordinal);
        Assert.Contains("2 at once: pull (2 of 2: ", groups[1], StringComparison.Ordinal);
        Assert.Single(t.Lines("the walk is stopped: aggro: reroute: the group of 'Armored Tusker' 0x80001980 (3) is more than she takes at once"));
        var split = Assert.Single(t.Lines("aggro: split: the group of 'Armored Tusker' 0x80001980 (3) is more than she takes at once (2 of 3) and the walker's route still meets it: she opens on 'Armored Tusker' 0x80001983 instead, whose own call wakes 2 of them"));
        Assert.Contains("'Armored Tusker' 0x80001983, 'Armored Tusker' 0x80001980", split, StringComparison.Ordinal);
        Assert.Single(t.Lines("the walk is stopped: aggro: pull: "), l => l.Contains("opens the fight on 'Armored Tusker' 0x80001983 ", StringComparison.Ordinal) && l.Contains("a piece of the group of 'Armored Tusker' 0x80001980 (3)", StringComparison.Ordinal));
        Assert.Single(t.Lines("the walk is stopped: aggro: pull: "), l => l.Contains("opens the fight on 'Armored Tusker' 0x80001980 ", StringComparison.Ordinal));
        Assert.Equal(1, CastsAt(t, EdgeFar));
        Assert.Equal(1, CastsAt(t, Sleeper));
        Assert.Equal(0, CastsAt(t, EdgeNear));
        Assert.Single(t.Lines("aggro: bypass: 'Armored Tusker' 0x80001982"));
        var end = Assert.Single(t.Lines("aggro: the run leg to entry-front: "));
        Assert.Contains("pulls=2 splits=1 pull_kills=2 reroutes=1 ran_past=0", end, StringComparison.Ordinal);
    }

    /// <summary>
    /// The witness (docs/session.md section 200.6), under --travel-aggro=report so nothing is pulled: a tusker 30 m along and 10 m off (its disc 26.5 m, met 5.5 m along) and a Kilif Zefir 60 m along and 60 m off (its disc 27.5 m, never
    /// met). Two seconds in (8 m along) the server sends both chasing her (the motions here are 1 m/s, so neither keeps pace and the run past lets her run on). The tusker woke inside its disc, as planned; the Zefir did not: a finding.
    /// </summary>
    [Fact]
    public void Each_wake_is_read_against_the_plan_and_one_it_cannot_explain_is_a_finding()
    {
        var (t, context) = RunPastRig(anim: 1.0, seconds: 20);
        context.Facts.Race = (_, _) => WalkingRace();
        context.Facts.ComingRead = (_, _, guid, at, heard, chase) => new ComingCreature(guid, "creature", at, heard, 14.8 / 5, 11, 517, 22.6, chase + "; the test's guard");
        t.R.H.State.Objects.WalkAwareness.TravelAggro = TravelAggroMode.Report;
        var owner = new object();
        var chased = false;
        t.Travel.OnRun = (r, ran, arrived) =>
        {
            if (r.Destination.Name != "entry-front")
            {
                return;
            }

            var here = t.R.H.State.Self.Position!.Value;
            if (ran == 0 && !t.R.H.State.Objects.TryGet(Sleeper, out _))
            {
                var east = here.Origin.X > 96 ? -1f : 1f;
                var end = new CellFrame(here.CellId, new AcFrame(here.Origin + new Vector3(east * 80f, 0, 0), Quaternion.Identity));
                t.R.H.State.Objects.WalkAwareness.PublishRoute(owner, new NavPath(NavPathStatus.Found, [new NavWaypoint(here, false), new NavWaypoint(end, false)], null, []));
                StandsAt(t, Sleeper, "Armored Tusker", new Vector3(east * 30f, 10f, 0), ArmoredTuskerWcid);
                StandsAt(t, Beside, "Kilif Zefir", new Vector3(east * 60f, 60f, 0), KilifZefirWcid);
            }
            else if (ran >= 2 && !chased)
            {
                chased = true;
                Chases(t, Sleeper);
                Chases(t, Beside);
            }
        };

        var (_, status) = t.RunStation(new RungChangeStation(), context);

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", t.R.H.Log.Lines.TakeLast(14)));
        var inside = Assert.Single(t.Lines("aggro: woke: 'Armored Tusker' 0x80001980 (class 11540) is on her: inside its disc, as planned: she came within "));
        Assert.Contains("(its disc 26.5 m)", inside, StringComparison.Ordinal);
        var outside = Assert.Single(t.Lines("aggro: woke outside the plan: 'Kilif Zefir' 0x80001981 (class 2610) is on her, and she came no nearer than "));
        Assert.Contains("(its disc 27.5 m: its sight 26 m), no kin of it awake within its hearing and no pull of hers took it: a finding", outside, StringComparison.Ordinal);
        Assert.Contains("woke_inside=1 woke_called=0 woke_pulled=0 woke_outside=1", Assert.Single(t.Lines("aggro: the run leg to entry-front: ")), StringComparison.Ordinal);
    }
}
