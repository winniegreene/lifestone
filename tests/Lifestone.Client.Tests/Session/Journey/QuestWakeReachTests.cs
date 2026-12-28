using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Data.Animation;
using Lifestone.Data.World;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The wake rule on the quest steps' walk (docs/session.md section 200.6): the walk of <see cref="QuestStepLeg.TravelFightingBack"/> reads the wake discs as the travel leg's guarded walk does. Over the quest rig
/// (<see cref="QuestRig"/>) the walk to Brighteyes' room publishes a straight route 80 m east of her and an idle Armored Tusker (weenie 11540: sight 25 m by the world database) stands 40 m along it; it never attacks her. The guard's race
/// and its read are the wake rule's own seam (<see cref="JourneyFacts.WakeRace"/>, <see cref="JourneyFacts.WakeRead"/>), at sprint run 10's live numbers (the fight-as-they-come tests'). On master the walk runs on and nothing is
/// pulled: these tests fail there.
/// </summary>
public sealed class QuestWakeReachTests
{
    private const uint Npc = 0x7F68200D;
    private const uint Tusker = 0x80001990;

    private static QuestPlace Room => new(QuestRig.HomeCell, new Vector3(89, 12, 94), "her room");

    private static QuestThing Brighteyes => new(22642, "Brighteyes, the Tailor");

    private static (QuestRig Rig, QuestRun Run) Rig(double incoming, uint? indoors = null, Action<QuestRig>? more = null, uint wcid = 11540)
    {
        var rig = new QuestRig();
        if (indoors is { } cell)
        {
            rig.Put(cell, rig.R.H.State.Self.Position!.Value.Origin); // the same spot, in a dungeon cell of the landblock
        }

        rig.Npc(Npc, Brighteyes.Name, 22642, QuestRig.HomeCell, new Vector3(90, 12, 94));
        rig.Armed([.. ArenaProfile.LineNamed(ArenaProfile.WarLineName)!.Spells.Select(b => (ushort)b.Id)]);
        rig.CastAt = (_, target) => rig.Kill(target);
        var context = rig.Context();
        var race = new LosingRaceInput(245, 0, 0, 9.4, 3.8, RecallWayOut.Seconds) { KillUnknown = "no attacker read on her" };
        context.Facts.WakeRace = (_, _) => (race, LosingRace.Decide(in race));
        context.Facts.WakeRead = (_, _, guid, at, heard, why) => new ComingCreature(guid, "Armored Tusker", at, heard, incoming, 11, 517, 22.6, why + "; the test's guard");
        var owner = new object();
        var first = true;
        rig.Travel.RunningSteps = r =>
        {
            if (!first || r.Destination.Name != "her room")
            {
                return 0;
            }

            first = false;
            var here = rig.R.H.State.Self.Position!.Value;
            var end = new CellFrame(here.CellId, new AcFrame(here.Origin + new Vector3(80f, 0, 0), Quaternion.Identity));
            rig.R.H.State.Objects.WalkAwareness.PublishRoute(owner, new NavPath(NavPathStatus.Found, [new NavWaypoint(here, false), new NavWaypoint(end, false)], null, []));
            rig.Creature(Tusker, wcid == 14800 ? "Crystal Golem" : "Armored Tusker", 40f, wcid: wcid);
            more?.Invoke(rig);
            return 200; // a walk of 200 steps that the pull stops, else arrives
        };

        var run = new QuestRun(context, QuestRig.Quest("test-go", new QuestDone(null, "never said", null), null, QuestRig.Step(0, QuestStepKind.Go, "to Brighteyes", place: Room, target: Brighteyes), QuestRig.Step(1, QuestStepKind.Talk, "her intro", target: Brighteyes)), JourneyPlans.FromHome, null, "0-0");
        return (rig, run);
    }

    /// <summary>A tusker she takes: judged (one at once, the race reads winning), pulled from where she stands (it is within her bolt's reach and outside its disc), killed with one bolt, and the same walk goes on and arrives.</summary>
    [Fact]
    public void A_group_on_the_quest_walk_is_pulled_from_her_spot_and_the_walk_goes_on()
    {
        var (rig, run) = Rig(incoming: 14.8 / 5);
        var (_, status) = rig.Run(run);

        var trace = string.Join(" || ", rig.R.H.Log.Lines.Where(l => l.Contains("aggro", StringComparison.Ordinal) || l.Contains("fight-back", StringComparison.Ordinal)).Take(16));
        Assert.True(status == ScenarioStatus.Succeeded, trace);
        Assert.Contains("1 at once: pull (1 of 1: all 1 at once: the race with them reads winning", Assert.Single(rig.Lines("aggro: group: 'Armored Tusker' 0x80001990 (class 11540)")), StringComparison.Ordinal);
        Assert.Single(rig.Lines("the walk is stopped: aggro: pull: she stops at the spot "), l => l.Contains("opens the fight on 'Armored Tusker' 0x80001990 40.0 m off", StringComparison.Ordinal));
        Assert.Contains("cast:", Assert.Single(rig.Events, e => e.EndsWith("@80001990", StringComparison.Ordinal)), StringComparison.Ordinal);
        Assert.Single(rig.Lines("aggro: pull ended: the group of 'Armored Tusker' 0x80001990: 1 of 1 dead or gone (1 kill(s) of hers)"));
        Assert.Single(rig.Lines("walk fight-back 1: the pull is over; the same walk to to Brighteyes goes on"));
        Assert.Contains("mode=pull bypassed=0 groups=1 pulls=1 splits=0 pull_kills=1", Assert.Single(rig.Lines("aggro: the quest walk to to Brighteyes: ")), StringComparison.Ordinal);
        Assert.Equal(CombatModes.NonCombat, rig.R.H.State.Self.Qualities.CombatMode); // the walk goes on in peace
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void An_active_nearby_creature_holds_the_pull_until_it_leaves(bool turning, bool leaves)
    {
        const uint wisp = 0x80003B1A;
        var (rig, run) = Rig(incoming: 14.8 / 5, more: r =>
        {
            r.Creature(wisp, "Affliction Wisp", turning ? -36f : 23.7f, wcid: 7125);
            Assert.True(r.R.H.State.Objects.TryGet(wisp, out var creature));
            var self = r.R.H.State.Self.Guid;
            creature.Motion = turning
                ? new ServerMotionState { MovementType = MovementType.TurnToObject, TurnTo = new(self, null, default) }
                : new ServerMotionState { MovementType = MovementType.MoveToObject, MoveTo = new(self, 0, Vector3.Zero, default, 2.375f) };
            if (leaves) r.After(1, () => r.Kill(wisp));
        });

        var (_, status) = rig.Run(run);

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", rig.R.H.Log.Lines.TakeLast(14)));
        Assert.Single(rig.Lines("holding the pull on 'Armored Tusker' 0x80001990 while 'Affliction Wisp' 0x80003B1A is on her"));
        Assert.DoesNotContain(rig.Events, e => e.EndsWith("@80003B1A", StringComparison.Ordinal));
        Assert.Equal(leaves ? 1 : 0, rig.Events.Count(e => e.EndsWith("@80001990", StringComparison.Ordinal)));
    }

    [Fact]
    public void A_creature_that_wakes_after_the_walk_stops_cancels_the_sleeping_opener()
    {
        const uint wisp = 0x80003B1A;
        var rig = new QuestRig();
        var host = new PendingPullHost(rig);
        var wake = new WakeReachWalk(host);
        wake.Begin("to the vault");
        var here = rig.R.H.State.Self.Position!.Value;
        var end = new CellFrame(here.CellId, here.Frame with { Origin = here.Origin + new Vector3(80, 0, 0) });
        rig.R.H.State.Objects.WalkAwareness.PublishRoute(host, new NavPath(NavPathStatus.Found, [new NavWaypoint(here, false), new NavWaypoint(end, false)], null, []));
        rig.Creature(Tusker, "Armored Tusker", 40, wcid: 11540);
        Assert.Contains("aggro: pull:", wake.Stops(retreating: false), StringComparison.Ordinal);
        Assert.True(wake.PullTarget(null, out var target, out _, out _));
        Assert.Equal(Tusker, target);

        rig.Creature(wisp, "Affliction Wisp", 23.7f, wcid: 7125);
        Assert.True(rig.R.H.State.Objects.TryGet(wisp, out var creature));
        creature.Motion = new ServerMotionState
        {
            MovementType = MovementType.MoveToObject,
            MoveTo = new(rig.R.H.State.Self.Guid, 0, Vector3.Zero, default, 2.375f)
        };

        Assert.False(wake.PullTarget(null, out _, out _, out _));
        Assert.Single(host.Lines, l => l.Contains("holding the pull on 'Armored Tusker' 0x80001990 while 'Affliction Wisp' 0x80003B1A is on her", StringComparison.Ordinal));
    }

    private sealed class PendingPullHost : IWakeReachHost
    {
        public PendingPullHost(QuestRig rig)
        {
            Session = rig.Session;
            Context = rig.Context();
            var race = new LosingRaceInput(245, 0, 0, 9.4, 3.8, RecallWayOut.Seconds) { KillUnknown = "no attacker read on her" };
            Context.Facts.WakeRace = (_, _) => (race, LosingRace.Decide(in race));
            Context.Facts.WakeRead = (_, _, guid, at, heard, why) => new ComingCreature(guid, "Armored Tusker", at, heard, 3, 11, 517, 22.6, why);
        }

        public List<string> Lines { get; } = [];
        public IGameSessionView Session { get; }
        public JourneyContext Context { get; }
        public int Casts => 0;
        public int Kills => 0;
        public CellFrame? WhereSheStands() => Session.State.Self.Position;
        public bool OnHer(uint guid) => false;
        public float OpeningReach(uint wcid, out string why)
        {
            why = "fixture reach";
            return 70;
        }
        public void Log(string text) => Lines.Add(text);
        public void Say(string sentence) { }
    }

    /// <summary>
    /// The quest walk keeps the walls' margin at her stand as the travel leg's guarded walk does (<see cref="WalkAwareness.WallMarginMetres"/>; <c>RungChangeTests.The_travel_legs_pull_spot_keeps_the_walls_margin_off_a_disc_still_asleep</c>):
    /// a Kilif Zefir (weenie 2610: sight 26 m by the world database) sleeps 28.2 m north of her, 0.7 m outside its disc where she stands. On master the quest walk's spot is where she stands; here it is along the route where her
    /// stand keeps 1.5 m off that disc. The rig does not move her, so the walk reads the spot and does not reach it.
    /// </summary>
    [Fact]
    public void The_quest_walks_pull_spot_keeps_the_walls_margin_off_a_disc_still_asleep()
    {
        const uint Zefir = 0x80001991;
        const float Off = 28.2f;
        var (rig, run) = Rig(incoming: 14.8 / 5, more: r =>
        {
            var here = r.R.H.State.Self.Position!.Value;
            var basis = Lifestone.Client.Tests.Session.ReducerHarness.Create(Zefir, Lifestone.Client.Tests.Session.ReducerHarness.Stamps(), new Lifestone.Net.Types.AcPosition(here.CellId, here.Origin + new Vector3(0, Off, 0), Quaternion.Identity), name: "Kilif Zefir");
            r.R.H.R.Reducer.OnCreateObject(r.R.H.R.Context, basis with { Weenie = basis.Weenie with { Name = "Kilif Zefir", WeenieClassId = 2610, ItemType = HostileReach.CreatureItemType, ObjectDescriptionFlags = HostileReach.AttackableFlag } }, isUpdate: false);
        });
        var (_, status) = rig.Run(run);

        var trace = string.Join(" || ", rig.R.H.Log.Lines.Where(l => l.Contains("aggro", StringComparison.Ordinal) || l.Contains("fight-back", StringComparison.Ordinal)).Take(16));
        Assert.True(status == ScenarioStatus.Succeeded, trace);
        var group = rig.Lines("aggro: group: 'Armored Tusker' 0x80001990").ToList();
        Assert.True(group.Count == 1, trace);
        var m = System.Text.RegularExpressions.Regex.Match(group[0], @"the spot: (\d+(?:\.\d+)?) m along the route");
        Assert.True(m.Success, group[0]);
        var at = float.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        var disc = 26f + NavCreatures.UnknownCreatureRadiusMetres + NavCreatures.PlayerRadiusMetres;
        var from = MathF.Sqrt((at * at) + (Off * Off));
        Assert.True(from > disc + NavCreatures.SampleMetres + NavRunner.CrossTrackMetres, $"her spot {at:0.0} m along, {from - disc:0.00} m outside the Zefir's disc: {trace}");
        Assert.DoesNotContain(rig.Events, e => e.EndsWith("@80001991", StringComparison.Ordinal));
    }

    [Fact]
    public void A_quest_pull_across_the_landblock_edge_uses_the_world_distance_for_flight()
    {
        var (rig, run) = Rig(incoming: 14.8 / 5, more: r =>
        {
            // She is 12 m west of the boundary and the tusker is 28 m east of it.
            var here = r.R.H.State.Self.Position!.Value;
            r.Put(0xAAB40009, new Vector3(28, here.Origin.Y, here.Origin.Z));
            r.Creature(Tusker, "Armored Tusker", 0, wcid: 11540);
            r.Put(here.CellId, here.Origin);
        });
        rig.Put(0xA9B40039, new Vector3(180, 7.7f, 94));
        var (_, status) = rig.Run(run);

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", rig.R.H.Log.Lines.TakeLast(14)));
        Assert.Contains("0x80001990 (40.0 m)", Assert.Single(rig.Lines("fight-back: cast ")), StringComparison.Ordinal);
    }

    [Fact]
    public void A_sleeping_crystal_golem_is_walked_round_even_when_she_wins_the_health_race()
    {
        var (rig, run) = Rig(incoming: 14.8 / 5, wcid: 14800);
        var (_, status) = rig.Run(run);

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", rig.R.H.Log.Lines.TakeLast(14)));
        Assert.Single(rig.Lines("the walk is stopped: aggro: reroute: 'Crystal Golem'"));
        Assert.Single(rig.Lines("aggro: reroute: the walk to to Brighteyes is walked again from cell 0x"));
        Assert.DoesNotContain(rig.Events, e => e.EndsWith("@80001990", StringComparison.Ordinal));
        Assert.Empty(rig.Lines("walk fight-back 1: check before"));
    }

    /// <summary>A tusker she does not take (30 a second against her heal of 9.4): walked round, no fight, not counted toward the walk's fight-back cap; the same walk goes on.</summary>
    [Fact]
    public void A_group_she_does_not_take_on_the_quest_walk_is_walked_round_with_no_fight()
    {
        var (rig, run) = Rig(incoming: 30);
        var (_, status) = rig.Run(run);

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", rig.R.H.Log.Lines.TakeLast(14)));
        Assert.Single(rig.Lines("the walk is stopped: aggro: reroute: the group of 'Armored Tusker' 0x80001990 (1) is more than she takes at once"));
        Assert.Single(rig.Lines("aggro: reroute: the walk to to Brighteyes is walked again from cell 0x"));
        Assert.DoesNotContain(rig.Events, e => e.EndsWith("@80001990", StringComparison.Ordinal));
        Assert.Empty(rig.Lines("walk fight-back 1: check before"));
    }

    /// <summary>
    /// A ridge between the route and the tusker stops every line of her bolt (run 20, 13:47:13 UTC: she stopped at a spot chosen by reach alone, the shot check found the line blocked, and the fight-back cast nothing): no point in
    /// reach has a line, so she makes no stop, casts nothing, and the walk goes on to its point.
    /// </summary>
    [Fact]
    public void A_group_whose_spots_in_reach_all_have_a_blocked_line_makes_no_stop_and_the_walk_goes_on()
    {
        var (rig, run) = Rig(incoming: 14.8 / 5);
        rig.R.Api.UseShots(new NoLine());
        var (_, status) = rig.Run(run);

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", rig.R.H.Log.Lines.TakeLast(14)));
        Assert.Empty(rig.Lines("aggro: pull: she stops at the spot"));
        Assert.Single(rig.Lines("aggro: the group of 'Armored Tusker' 0x80001990: no pull, the spot: none: "), l => l.EndsWith("the walk goes on and the run past stands for it, as before (M6 aggro reach)", StringComparison.Ordinal));
        Assert.DoesNotContain(rig.Events, e => e.EndsWith("@80001990", StringComparison.Ordinal));
        Assert.Empty(rig.Lines("walk fight-back 1: check before"));
        Assert.Contains("pulls=0 splits=0 pull_kills=0 reroutes=0 ran_past=1", Assert.Single(rig.Lines("aggro: the quest walk to to Brighteyes: ")), StringComparison.Ordinal);
    }

    /// <summary>A shot check whose world stops every line, on flat ground.</summary>
    private sealed class NoLine : Lifestone.Client.Session.Casting.IShotCheck, Lifestone.Client.Session.Grounds.Maps.IReachWorld
    {
        public Lifestone.Client.Session.Casting.ShotBody Player => new(1.8f, 0.3f, NavCreatures.PlayerRadiusMetres);

        public Lifestone.Client.Session.Casting.ShotVerdict Check(IGameSessionView session, uint spellId, uint target) => new(Lifestone.Client.Session.Casting.ShotAnswer.Blocked, "a ridge");

        public Lifestone.Client.Session.Grounds.Maps.IReachWorld? ReachWorld(IGameSessionView session) => this;

        public CellFrame? GroundAt(in CellFrame near, Vector2 offset) => new CellFrame(near.CellId, near.Frame with { Origin = near.Frame.Origin + new Vector3(offset, 0f) });

        public bool Clear(in CellFrame caster, in CellFrame target, uint wcid) => false;

        public bool Chases(in CellFrame from, in CellFrame to, uint wcid) => true;
    }

    /// <summary>Indoors the rule stands down (docs/session.md section 200.6): the tusker she would pull outdoors is neither pulled nor walked round, and the walk runs on to its point.</summary>
    [Fact]
    public void Indoors_the_wake_rule_stands_down_and_she_runs_on()
    {
        var (rig, run) = Rig(incoming: 14.8 / 5, indoors: 0xA9B40105);
        var (_, status) = rig.Run(run);

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", rig.R.H.Log.Lines.TakeLast(14)));
        Assert.Single(rig.Lines("aggro: she is indoors (0xA9B40105): the wake rule stands down there; she runs on and answers only what attacks her"));
        Assert.Empty(rig.Lines("aggro: pull"));
        Assert.Empty(rig.Lines("aggro: reroute"));
        Assert.DoesNotContain(rig.Events, e => e.EndsWith("@80001990", StringComparison.Ordinal));
        Assert.Empty(rig.Lines("walk fight-back 1: check before"));
    }
}
