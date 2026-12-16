using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Navigation;
using Lifestone.Client.Physics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session;
using Lifestone.Client.World;
using Lifestone.Data.Animation;
using Lifestone.Data.Dat;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Tests;
using Lifestone.Data.World;
using Lifestone.Tests.Shared;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// M6 sprint (<c>m6-quest-person-reach</c>; live, run 11, cache/m6/sprint/run11/step3-levelup.log, 2026-11-21 14:44:05 to 14:45:44 UTC): the Tusker Guard Kill Task's walk to Shoichi in Lin began at Lin's arrival 0xDC3C0011,
/// two landblocks from him, so the station asked for a point walk to his standing point (<c>a leg on foot begins ... object=null</c>). She touched his body 0x80003F2C at 14:45:08.350, 1.0 m from his point, ran 15 stuck rungs
/// against him and ended Blocked after 100.1 s (<c>stuck after 3 plans and 15 rungs</c>); the walk-to-a-person arrival (docs/session.md section 122) never applied. On the retail dats, with his body in the walker's physics as
/// the server object it is live: the live request from her stuck point still presses into him; the same walk given its person (<see cref="TravelPerson"/>) makes him its goal and arrives at once; a person never found ends the walk
/// on the contact with him; and from his street door, the walk whose person comes into view on the way arrives within his reach and ACE's use radius.
/// </summary>
/// <remarks>
/// His rows (read-only SELECTs on ace_world through server\runtime\mariadb-ace.cnf): landblock_instance guid 0x7DA3B03A, weenie 33968, cell 0xDA3B0116 at (110.636, 77.923, 6.805); weenie_properties_d_i_d type 1 (Setup)
/// 33554433 = 0x02000001; weenie_properties_int type 93 (PhysicsState) 6292504 = 0x600418; weenie_properties_float type 54 (UseRadius) 3; no ObjectScale (type 39), so 1. Live he was the object 0x80003F2C (the run 11 log's
/// contacts). ACE's use from where she stands: <c>WorldObject.IsWithinUseRadiusOf</c> (WorldObject_Use.cs 47-61 @95ef426d), the cylinder distance at most the UseRadius less 0.2 m in magic combat mode (Player_Move.cs 61-62).
/// </remarks>
[Trait("Tier", "Exhaustive")]
public sealed class LinShoichiReachDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private const double Fps = 60.0;
    private const uint Shoichi = 0x80003F2C;
    private const uint ShoichiWcid = 33968;
    private const uint HisRoom = 0xDA3B0116;
    private const uint HisSetup = 0x02000001;
    private const uint HisPhysicsState = 0x600418;
    private const float HisUseRadius = 3f;

    /// <summary>The magic combat mode's cut of a use radius in ACE's walk-to-use (Player_Move.cs 61-62 @95ef426d).</summary>
    private const float MagicUseCut = 0.2f;

    /// <summary>The quest's go step's range once he is the goal (<see cref="QuestStepLeg.UseRange"/>, the station's request).</summary>
    private const double Range = QuestStepLeg.UseRange;

    private static readonly Vector3 HisPoint = new(110.636f, 77.923f, 6.805f);

    /// <summary>Her first stuck rung against him, run 11 14:45:10.050 UTC: 0xDA3B0116 [110.027 78.682 6.805] w=0.3063 z=-0.9519.</summary>
    private static readonly CellFrame StuckPoint = new(HisRoom, new AcFrame(new Vector3(110.027f, 78.682f, 6.805f), new Quaternion(0f, 0f, -0.9519f, 0.3063f)));

    /// <summary>Her first touch of his body, run 11 14:45:08.350 UTC: 0xDA3B0116 [109.82 78.58 6.805] w=0.4713 z=-0.882, walking into him.</summary>
    private static readonly CellFrame FirstTouch = new(HisRoom, new AcFrame(new Vector3(109.82f, 78.58f, 6.805f), new Quaternion(0f, 0f, -0.882f, 0.4713f)));

    /// <summary>Past his street door, run 11 14:45:03.001 UTC (the door 0x7DA3B003 had just opened): 0xDA3B0024 [119.203 83.645 8.005].</summary>
    private static readonly CellFrame PastTheDoor = new(0xDA3B0024, new AcFrame(new Vector3(119.203f, 83.645f, 8.005f), new Quaternion(0f, 0f, -0.6392f, -0.769f)));

    private DatSet Dats => fixture.Dats;

    [RequiresDatsFact]
    public void From_her_stuck_point_the_live_point_walk_presses_into_him_and_the_walk_given_its_person_arrives_at_once()
    {
        // The cause, as live: the request with no object (he was not in view when the walk began) asks her to stand on his own point, where his body stands.
        using (var live = new LinRig(Dats, StuckPoint, output))
        {
            var leg = live.Leg(person: null);
            var end = live.Run(leg, 40.0);
            output.WriteLine($"the live request: {end.Status} after {end.Seconds:F2} s; {leg.Runner?.VerdictFields()}; {leg.Failure}");
            Assert.NotEqual(TravelStatus.Arrived, end.Status); // the point under his body is never reached
            Assert.True(end.Seconds > 5.0, $"{end.Seconds:F2} s");
        }

        using var rig = new LinRig(Dats, StuckPoint, output);
        var walk = rig.Leg(rig.Person(() => Shoichi));
        var result = rig.Run(walk, 20.0);
        output.WriteLine($"the walk to the person: {result.Status} after {result.Seconds:F2} s; reason {walk.Runner?.ArrivalReason}; {walk.Runner?.VerdictFields()}");
        Assert.Equal(TravelStatus.Arrived, result.Status);
        Assert.Equal(Shoichi, walk.PersonGoal);
        Assert.True(result.Seconds < 0.5, $"arrived after {result.Seconds:F2} s");
        Assert.Equal(0, walk.Runner!.Rungs);
        Assert.True(rig.Log.AnyLineContains("the leg's goal becomes the step's person"), "the goal line");
        Assert.Matches("^(goal-room|clear-line|contact): ", walk.Runner.ArrivalReason ?? string.Empty); // section 122's arrival
        rig.AssertInReach(result.At);
    }

    [RequiresDatsFact]
    public void A_point_walk_whose_person_is_never_found_ends_on_the_contact_with_him()
    {
        // Run 11's first touch: she walks into him; the lookup never names him (as if he stood out of its 40 m), so the goal stays the point, and the contact with his weenie class ends the walk.
        using var rig = new LinRig(Dats, FirstTouch, output);
        var walk = rig.Leg(rig.Person(() => 0));
        var result = rig.Run(walk, 20.0);
        output.WriteLine($"{result.Status} after {result.Seconds:F2} s; {walk.Runner?.VerdictFields()}");
        Assert.Equal(TravelStatus.Arrived, result.Status);
        Assert.Equal(0u, walk.PersonGoal); // never his goal: the contact did it
        Assert.True(result.Seconds < 5.0, $"arrived after {result.Seconds:F2} s");
        var line = Assert.Single(rig.Log.Lines, l => l.Contains("the leg arrived: she touched the step's person", StringComparison.Ordinal));
        Assert.Contains("object=0x80003F2C", line, StringComparison.Ordinal);
        Assert.Contains("goal=\"the point\"", line, StringComparison.Ordinal);
        rig.AssertInReach(result.At);
    }

    [RequiresDatsFact]
    public void From_his_street_door_the_walk_makes_him_its_goal_when_he_comes_into_view_and_arrives_within_his_reach()
    {
        // Live, he came into view on the way (the server sends the objects of the landblocks round her); here he comes into view after the walk's first second.
        using var rig = new LinRig(Dats, PastTheDoor, output);
        var frames = 0;
        var walk = rig.Leg(rig.Person(() => ++frames > Fps ? Shoichi : 0));
        var result = rig.Run(walk, 60.0);
        output.WriteLine($"{result.Status} after {result.Seconds:F2} s; reason {walk.Runner?.ArrivalReason}; {walk.Runner?.VerdictFields()}");
        foreach (var line in rig.Log.Lines.Where(l => l.Contains("person", StringComparison.Ordinal) || l.Contains("arrived", StringComparison.Ordinal) || l.Contains("stuck", StringComparison.Ordinal)))
        {
            output.WriteLine("  " + line);
        }

        Assert.Equal(TravelStatus.Arrived, result.Status);
        Assert.Equal(Shoichi, walk.PersonGoal);
        Assert.True(NavMap.FromCellFrame(PastTheDoor).HorizontalDistance(NavMap.FromCellFrame(new CellFrame(HisRoom, new AcFrame(HisPoint, Quaternion.Identity)))) > 5f); // not in reach at the start
        rig.AssertInReach(result.At);
    }

    /// <summary>Lin over the headless streamer, the journeys' leg planner, his object in the session's table and his body in the walker's physics and on the body feed, as live; the leg's body is the offline walker.</summary>
    private sealed class LinRig : IJourneyLegBody, IDisposable
    {
        private readonly PhysicsWorld _world = new();
        private readonly HeadlessStreamer _streamer;
        private readonly J1JourneyRig _view = new();
        private readonly ActionHarness _h = new(offline: true);
        private readonly OfflineWalker _walker;
        private readonly RouteConfirmer _confirmer;
        private readonly INavBodyFeed _bodies;
        private readonly float _herRadius;
        private readonly float _hisRadius;
        private readonly ITestOutputHelper _output;
        private double _now;

        public LinRig(DatSet dats, CellFrame start, ITestOutputHelper output)
        {
            _output = output;
            Map = new NavMap();
            Planner = new JourneyLegPlanner(dats);
            _streamer = new HeadlessStreamer(dats, null, _world, Map, NullLogSink.Instance);
            _streamer.EnsureNow(start.CellId);
            _world.UseTime(0.0);
            var radii = HostileCreatureFeed.SetupRadii(dats);
            _hisRadius = radii(HisSetup) ?? throw new InvalidOperationException($"no radius for his Setup 0x{HisSetup:X8}");
            _herRadius = radii(OfflineWalker.HumanSetupId) ?? throw new InvalidOperationException("no radius for the human Setup");
            var him = new CellFrame(HisRoom, new AcFrame(HisPoint, Quaternion.Identity));
            new ServerObjectPhysicsHost(_world, dats).Create(new ServerObjectDescription(Shoichi, HisSetup, 1f, HisPhysicsState, IsCreature: true, IsSelf: false, DescriptionFlags: 0), him);
            _bodies = new PlacedBody(him, new NavBody(Shoichi, "Shoichi", NavMap.FromCellFrame(him).Global, NpcBodyFeed.BodyRadius(_hisRadius, SetupShapes.Of(radii)?.ShapeRadius(HisSetup)), HisPoint.Z, Outdoor: false));
            var basis = ReducerHarness.Create(Shoichi, ReducerHarness.Stamps(), ReducerHarness.Position(HisRoom, HisPoint.X, HisPoint.Y, HisPoint.Z), name: "Shoichi");
            _view.R.H.R.Reducer.OnCreateObject(_view.R.H.R.Context, basis with { Weenie = basis.Weenie with { ItemType = 0x10, WeenieClassId = ShoichiWcid } }, isUpdate: false); // his object, as the session's table holds it live
            _walker = OfflineWalker.Create(dats, _world, NullLogSink.Instance, new OfflinePlayerWeenie(230));
            _h.Api.Move.Bind(_walker.Controller, _walker.Controller.Options.RunByDefault);
            Assert.True(_walker.Place(start), $"placed at {start}");
            _confirmer = new RouteConfirmer(_world, _walker.Physics.Setup!);
            output.WriteLine($"his Setup radius {_hisRadius:F2} m, hers {_herRadius:F2} m");
        }

        public RecordingLogSink Log { get; } = new(LogSeverity.Info);

        public NavMap Map { get; }

        public JourneyLegPlanner Planner { get; }

        public string LogCategory => "journey-runner";

        public double WaitSeconds => 30;

        public double CorridorSeconds => 1;

        NavMap? IJourneyLegBody.Map => Map;

        public CellFrame Position => _walker.Position;

        public bool Placed => true;

        public int Moves => 0;

        public uint TouchedObject => IJourneyLegBody.ObjectTouchedBy(_walker.Controller);

        /// <summary>The go step's person, as the quest station names him (<c>QuestStation.PersonOf</c>), found by <paramref name="find"/>.</summary>
        public TravelPerson Person(Func<uint> find) => new("Shoichi", ShoichiWcid, find, Range);

        /// <summary>The quest station's request of run 11 (14:44:05 UTC): a Cell walk to "Shoichi, indoors in Lin" at his point in his room, no object, with <paramref name="person"/> or none (the live request).</summary>
        public JourneyRunLeg Leg(TravelPerson? person)
        {
            var destination = new TeleportDestination("Shoichi, indoors in Lin", [], new WorldLocation("Shoichi, indoors in Lin", new CellPosition(HisRoom, HisPoint), HasHeight: true, HeadingDegrees: 0), "run 11's quest step");
            return new JourneyRunLeg(Planner, this, new TravelRequest(destination, TravelPurpose.Cell, Person: person), "cell-14", _now, Log);
        }

        /// <summary>Steps the leg at 60 frames a second until it ends or <paramref name="seconds"/> pass.</summary>
        public (TravelStatus Status, double Seconds, CellFrame At) Run(JourneyRunLeg leg, double seconds)
        {
            var start = _now;
            var status = TravelStatus.Running;
            while (status == TravelStatus.Running && _now - start < seconds)
            {
                _now += 1.0 / Fps;
                _walker.Controller.Tick(_now);
                status = leg.Step(_view.View, _now);
                _h.Tick(1.0 / Fps);
            }

            return (status, _now - start, _walker.Position);
        }

        /// <summary>The check after the walk: the quest station's (its talk walks no more within <see cref="QuestStepLeg.UseRange"/> + 1 m of his centre) and ACE's (the cylinder distance at most his use radius, magic mode).</summary>
        public void AssertInReach(CellFrame at)
        {
            var flat = Vector2.Distance(new Vector2(at.Origin.X, at.Origin.Y), new Vector2(HisPoint.X, HisPoint.Y)); // one landblock: its local metres
            var cylinder = flat - (_herRadius + _hisRadius); // Position.CylinderDistance on one floor
            _output.WriteLine($"ended at 0x{at.CellId:X8} {at.Origin}: {flat:F2} m from his centre (the talk's reach {Range + 1:F1} m), cylinder distance {cylinder:F2} m (ACE's use {HisUseRadius - MagicUseCut:F1} m in magic mode)");
            Assert.True(flat <= Range + 1, $"{flat:F2} m from him");
            Assert.True(cylinder <= HisUseRadius - MagicUseCut, $"cylinder distance {cylinder:F2} m");
            Assert.True(MathF.Abs(at.Origin.Z - HisPoint.Z) < 1f, $"on his floor: z {at.Origin.Z:F2}");
        }

        public void Frame(IGameSessionView session, double now) => _streamer.PumpTiles();

        public string? WaitReason(IGameSessionView session) => null;

        public string WaitFailure(IGameSessionView session, string reason) => reason;

        public NavRunner NewRunner(IGameSessionView session, INavPathSource source, string name) =>
            new(_h.Api.Move, new ControllerNavBody(_walker.Controller), source, _confirmer, null, new NavRunnerOptions { Name = name, ConfirmBudgetMilliseconds = WalkRunnerOptions.ConfirmBudgetMilliseconds, PredictiveSteering = true, PredictiveOutdoors = true }, Log) { BodyFeed = _bodies };

        public void FollowRoute(NavRunner runner)
        {
        }

        public void Dispose()
        {
            _confirmer.Dispose();
            _streamer.Dispose();
        }
    }

    /// <summary>A body feed with his body and his live place (what a live session's object table holds for him).</summary>
    private sealed class PlacedBody(CellFrame at, NavBody body) : INavBodyFeed
    {
        public void Fill(Vector2 from, float maxMetres, List<NavBody> into)
        {
            into.Clear();
            if (Vector2.Distance(body.Centre, from) <= maxMetres)
            {
                into.Add(body);
            }
        }

        public bool TryPlace(uint guid, out CellFrame place)
        {
            place = at;
            return guid == body.Guid;
        }
    }
}
