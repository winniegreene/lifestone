using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.World;
using Lifestone.Data.Animation;
using Lifestone.Data.World;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The one group verdict for a creature chasing her (<c>--walk-group</c>; docs/session.md section 196.1), on the shape of sprint r5's lost route to the Tusker Barracks (<c>cache/m6/sprint/run-fresh-m6r5/one-window.log</c>,
/// 2026-12-06 UTC): at 18:29:42.186 the wake rule judged the group of 'White Phyntos Wasp' 0x80012701 (7) too many at once, 1 of 7 with the second member flipping the race; at 18:29:45.773 the as-they-come rule stood her for the
/// same wasp as "1 of the 1 that will catch her"; all seven came, and the race was lost at 18:29:54.136. Over the run past rig (<see cref="RunPastRig"/>: her run 4 m/s; every motion 3 m/s) seven wasps of weenie 7105 (sight and hearing
/// 30 m by the bestiary) stand behind her: one chasing her 20 m off, and six asleep 38 to 48 m off, within its hearing and outside every disc the route meets. The guard's race is r5's at 18:29:42.186 (her health 217, the heal she
/// can sustain 0.7 a second against the incoming 0.4, a largest hit of 3, the way out's 4.45 s, two Tusker Slaves on the kill side with 800 health left and 22.9 s to kill), and each wasp the guard's read of 18:29:45.773 (4.2 a
/// second derived, a largest hit of 2.3, 238 health, 5.9 s to kill). Every walk to the entry's front runs 20 s, at most three of them.
/// </summary>
public sealed partial class RungChangeTests
{
    private const uint WhitePhyntosWaspWcid = 7105;
    private const uint WaspChaser = 0x80012701;

    /// <summary>The wasp's motion table as the server describes it (r5 18:29:45.773: "its motion 0x09000167's run"); the catalog holds no facts of weenie 7105, so its pace is read from its own description.</summary>
    private const uint WaspMotionTable = 0x09000167;

    /// <summary>The six that its call brings (r5's guids), each at its offset behind her: within 30 m of the chaser, at least 38 m from her start.</summary>
    private static readonly (uint Guid, float Back, float Side)[] WaspsAsleep =
    [
        (0x80010D86, 38f, 0f), (0x80010D8C, 42f, 6f), (0x80010EB6, 45f, -6f), (0x80011B78, 48f, 0f), (0x8001279B, 40f, -8f), (0x8001284C, 46f, 8f),
    ];

    /// <summary>r5's race at 18:29:42.186 UTC, before any wasp is on her.</summary>
    private static (LosingRaceInput Input, LosingRaceAnswer Answer) WaspRace()
    {
        var input = new LosingRaceInput(217, 0.4, 3, 0.7, 3.6, 4.45) { Attackers = 2, AttackersHealth = 800, KillPerSecond = 800 / 22.9 };
        return (input, LosingRace.Decide(in input));
    }

    /// <summary>A White Phyntos Wasp that has not attacked, at <paramref name="offset"/> from her, described with its motion table.</summary>
    private static void WaspAt(RungRig t, uint guid, Vector3 offset)
    {
        var here = t.R.H.State.Self.Position!.Value;
        var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), new AcPosition(here.CellId, here.Origin + offset, Quaternion.Identity), name: "White Phyntos Wasp", motionTable: WaspMotionTable);
        t.R.H.R.Reducer.OnCreateObject(t.R.H.R.Context, basis with { Weenie = basis.Weenie with { Name = "White Phyntos Wasp", WeenieClassId = WhitePhyntosWaspWcid, ItemType = HostileReach.CreatureItemType, ObjectDescriptionFlags = HostileReach.AttackableFlag } }, isUpdate: false);
    }

    private static (RungRig Rig, JourneyContext Context) WaspRig(WalkGroupMode mode, LosingGroupMode losing)
    {
        var (t, context) = RunPastRig(anim: 3.0, seconds: 20);
        t.R.H.State.Objects.WalkAwareness.WalkGroup = mode;
        t.R.H.State.Objects.WalkAwareness.LosingGroup = losing;
        context.Facts.Race = (_, _) => WaspRace();
        context.Facts.ComingRead = (_, _, guid, at, heard, chase) => new ComingCreature(guid, "White Phyntos Wasp", at, heard, 4.2, 2.3, 238, 5.9, chase + "; r5's read at 18:29:45.773 (the test's guard)");
        var runs = 0;
        t.Travel.RunsFor = r => r.Destination.Name == "entry-front" && runs++ < 3 ? 20 : null;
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
                WaspAt(t, WaspChaser, new Vector3(-east * 20f, 0f, 0));
                Chases(t, WaspChaser);
                foreach (var (guid, back, side) in WaspsAsleep)
                {
                    WaspAt(t, guid, new Vector3(-east * back, side, 0));
                }
            }

            var end = new CellFrame(here.CellId, new AcFrame(here.Origin + new Vector3(east * 80f, 0, 0), Quaternion.Identity));
            t.R.H.State.Objects.WalkAwareness.PublishRoute(owner, new NavPath(NavPathStatus.Found, [new NavWaypoint(here, false), new NavWaypoint(end, false)], null, []));
        };
        return (t, context);
    }

    /// <summary>
    /// The table: off is the rule as before (she stands for the one chasing her, "1 of the 1", and bolts it). report decides the same and says once that the one verdict reads its group too many, 1 of 7, and what on would do.
    /// on never stands for it: the wake rule's answer to the group stands, its reroute first; then, with the reroute spent, the run past under cost, and under the wall the leg's retreat. No row casts at it under on.
    /// </summary>
    [Theory]
    [InlineData(WalkGroupMode.Off, LosingGroupMode.Cost, 1, 0, 0, " fail=none ")]
    [InlineData(WalkGroupMode.Report, LosingGroupMode.Cost, 1, 1, 0, " fail=none ")]
    [InlineData(WalkGroupMode.On, LosingGroupMode.Cost, 0, 0, 1, " fail=none ")]
    [InlineData(WalkGroupMode.On, LosingGroupMode.Wall, 0, 0, 1, " fail=retreat:run:walked-back ")]
    public void A_creature_chasing_her_of_a_group_too_many_at_once_is_never_fought_alone_as_it_comes(WalkGroupMode mode, LosingGroupMode losing, int stands, int shadows, int reroutes, string fail)
    {
        var (t, context) = WaspRig(mode, losing);
        var (run, _) = t.RunStation(new RungChangeStation(), context);

        var trace = string.Join(" || ", t.R.H.Log.Lines.Where(l => l.Contains("aggro", StringComparison.Ordinal) || l.Contains("as-they-come", StringComparison.Ordinal) || l.Contains("walk-group", StringComparison.Ordinal)).Take(30));
        Assert.True(run.VerdictFields().Contains(fail, StringComparison.Ordinal), run.VerdictFields() + " || " + trace);
        Assert.Equal(stands, t.Lines("run past: as-they-come: check before: 1 creature(s) will catch her anyway: 'White Phyntos Wasp' 0x80012701 at ").Count);
        Assert.Equal(stands, t.Lines("run past: as-they-come: act: she stands and fights as they come: 1 of the 1 that will catch her are fought as they come (0 heard on her, 1 added to the race)").Count);
        Assert.Equal(stands, CastsAt(t, WaspChaser));
        Assert.Equal(0, WaspsAsleep.Sum(w => CastsAt(t, w.Guid)));

        // the wake rule's own judgement and tally: under report as under off, its store untouched
        var judged = t.Lines("aggro: the group of a creature chasing her: 'White Phyntos Wasp' 0x80012701 (class 7105) chases her and will catch her anyway");
        Assert.Equal(mode == WalkGroupMode.On ? 1 : 0, judged.Count);
        if (mode == WalkGroupMode.On)
        {
            Assert.Contains("7 at once: too-many (1 of 7: 1 of the 7 at once: with 'White Phyntos Wasp' 0x80010D86 too the race reads lost: ", judged[0], StringComparison.Ordinal);
        }

        if (losing == LosingGroupMode.Cost)
        {
            Assert.Contains($" groups=0 pulls=0 splits=0 pull_kills=0 reroutes={reroutes} ran_past={reroutes} ", Assert.Single(t.Lines("aggro: the run leg to entry-front: ")), StringComparison.Ordinal);
        }

        var shadow = t.Lines(TravelLeg.WalkGroupShadow);
        Assert.Equal(shadows, shadow.Count);
        if (shadows > 0)
        {
            Assert.Contains("the as-they-come rule stands her for 1 creature(s) whose group she does not take at once (1 of the 1 that will catch her stood for): 'White Phyntos Wasp' 0x80012701 at 20.0 m, of the group of 'White Phyntos Wasp' 0x80012701 (7): 1 of 7 at once", shadow[0], StringComparison.Ordinal);
            Assert.Contains("(1 of the 7 at once: with 'White Phyntos Wasp' 0x80010D86 too the race reads lost: ", shadow[0], StringComparison.Ordinal);
            Assert.Contains("the call of 'White Phyntos Wasp': 'White Phyntos Wasp' 0x80010D86 (class 7105) 16.0 m from it, its hearing 30 m; ", shadow[0], StringComparison.Ordinal);
            Assert.Contains("--walk-group=on would not stand for it, and the wake rule would walk round the rest (reroute 1 of at most 6 on this leg)", shadow[0], StringComparison.Ordinal);
        }

        var reroute = t.Lines("the walk is stopped: aggro: reroute: the group of 'White Phyntos Wasp' 0x80012701 (7) is more than she takes at once");
        Assert.Equal(reroutes, reroute.Count);
        Assert.Equal(reroutes, t.Lines("aggro: reroute: the walk to entry-front is planned again from ").Count);
        if (mode != WalkGroupMode.On)
        {
            Assert.Empty(t.Lines("run past: as-they-come: group: "));
            return;
        }

        Assert.Contains("'White Phyntos Wasp' 0x80012701 of it chases her and will catch her anyway, so she does not stand for it as it comes (--walk-group=on)", reroute[0], StringComparison.Ordinal);
        Assert.Contains("1 creature(s) chasing her are of a group she does not take at once, so none of them is fought as it comes: 'White Phyntos Wasp' 0x80012701 at 20.0 m, of the group of 'White Phyntos Wasp' 0x80012701 (7): 1 of 7 at once", Assert.Single(t.Lines("run past: as-they-come: group: ")), StringComparison.Ordinal);
        Assert.Empty(t.Lines("fight-back 1 on the run leg"));
        if (losing == LosingGroupMode.Wall)
        {
            var leave = Assert.Single(t.Lines("the walk is stopped: aggro: no way round: the group of 'White Phyntos Wasp' 0x80012701 is more than she takes at once (1 of 7)"));
            Assert.Contains("one of it still chases her after its reroute with it a wall, and no piece of it wakes alone, as the call of the one chasing her has woken the rest", leave, StringComparison.Ordinal);
            Assert.Single(t.Lines($"retreat due on the walk: why={WakeReachWalk.NoWayRoundWhy}: aggro: no way round: "));
            Assert.Empty(t.Lines("the run past stands for it"));
        }
        else
        {
            var ranPast = Assert.Single(t.Lines("aggro: the group of 'White Phyntos Wasp' 0x80012701 is more than she takes at once (1 of 7)"));
            Assert.Contains("one of it still chases her after its reroute with it avoided 10 times harder", ranPast, StringComparison.Ordinal);
            Assert.Contains("the run past stands for it, as before (--walk-group=on;", ranPast, StringComparison.Ordinal);
        }
    }

    /// <summary>The move's sentences for the HUD when one of a group too many chases her: the why first, the creatures by name and count, no jargon.</summary>
    [Fact]
    public void A_group_too_many_chasing_her_is_told_in_a_players_words()
    {
        Assert.Equal("Too many to fight at once coming after her (7 White Phyntos Wasps): not stopping to fight, going around them.", AutopilotPlain.ChasedByGroup("White Phyntos Wasp", 7, alike: true, ChasedMove.GoesRound));
        Assert.Equal("Too many to fight at once coming after her (a pack of 3 led by a Tusker Guard), and no way around them: turning back.", AutopilotPlain.ChasedByGroup("Tusker Guard", 3, alike: false, ChasedMove.TurnsBack));
        Assert.Equal("Too strong to fight coming after her (an Armored Tusker): not stopping to fight, running on.", AutopilotPlain.ChasedByGroup("Armored Tusker", 1, alike: true, ChasedMove.RunsOn));
        foreach (var move in Enum.GetValues<ChasedMove>())
        {
            var line = AutopilotPlain.ChasedByGroup("White Phyntos Wasp", 7, true, move);
            Assert.True(AutopilotPlain.Jargon(line) is null, $"jargon '{AutopilotPlain.Jargon(line)}' in: {line}");
        }
    }
}
