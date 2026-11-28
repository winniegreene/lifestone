using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement;
using Lifestone.Client.Movement.Routes;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Physics;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Movement;
using Lifestone.Client.Tests.Movement.Wayfinding;
using Lifestone.Data.Animation;
using Lifestone.Data.Dat;
using Lifestone.Data.Physics;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Tests;
using Lifestone.Data.World;
using Lifestone.Tests.Shared;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The fresh sprint, try 4 (cache/m6/sprint/run-fresh/one-window.log, 20:17:45 to 20:17:55 UTC): the quest nen-ai-pet-drudge's walk from the ramp room 0x01540104 to the Greenmire Cider ended Blocked three times,
/// <c>no path: npc-in-lane:0x8000259A</c> (a Drudge Prowler, disc 1.16 m), and the quest was set aside. After her fight-backs every creature within 30 m was a body on the plan, and with them the room graph found no
/// way (the plan's failure reads <c>indoor-start-unreachable:0x01540104</c>). The cause: the prowler stands on the push point of the one crossing the graph had from the bowl 0x0154010A into the corridor 0x01540109.
/// That portal is a floor crossing, one shared edge of two floor polygons (x 30 to 32.3 of a floor open from 27.7 to 32.3), crossed at its middle, and the crossings beside a refused one were a doorway's only
/// (<see cref="CellRoutePlanner.CrossingSpan"/>). Now a floor crossing is moved along its edge too (<see cref="CellRoutePlanner.FloorPairAtOffset"/>). The quest's next step walks back the same way, where the corridor's
/// crossing into the bowl has no approach: its push lies clear of him and the step to it from the corridor does not, so the crossings beside it are now sought by that step.
/// </summary>
/// <remarks>
/// The creatures and the door are the landblock's own rows (read-only SELECTs on ace_world.landblock_instance, 2026-11-25): 0x70154002 Drudge Prowler (weenie 192) in 0x01540109 at (31.1418, -32.1195, -23.9958), the
/// live 0x8000259A at the log's (31.14, -32.12, -24.00); 0x70154003 Carrion Shreth (4109) in 0x0154010E at (38.0677, -21.5104, -23.99); 0x70154004 Drudge Prowler (192) and 0x70154005 Drudge Sneaker (940) in the cider's
/// room 0x01540115 at (50.9245, -39.2034, -23.9965) and (48.8676, -41.5341, -23.9958); the Door 0x70154008 (weenie 5188, Setup 0x0200024F, Open false, PhysicsState 24) in 0x01540117 at (45.25, -40, -24). Each creature's
/// distance from her start is the log's to 0.1 m (13.5, 26.2, 28.0, 25.7: <c>room_bodies</c> at 20:17:52.161). Weenies 192 and 940 have ObjectScale 1.2, 4109 0.8 (weenie_properties_float 39); PhysicsState 1032
/// (int 93). Three more bodies of that line wandered (0x8000257E, 0x8000258B, 0x800025A3, 23.9 to 29.4 m): the log gives no place for them, so they are left out.
/// </remarks>
[Trait("Tier", "Exhaustive")]
public sealed class StoneCathedralCiderWalkDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private const double Fps = 60.0;
    private const uint RampRoom = 0x01540104;
    private const uint Bowl = 0x0154010A;
    private const uint Corridor = 0x01540109;
    private const uint CiderRoom = 0x01540115;
    private const uint CiderGuid = 0x800025A5;
    private const uint DoorGuid = 0x70154008;
    private const uint DoorSetupId = 0x0200024F;
    private const uint ProwlerGuid = 0x8000259A;

    /// <summary>Where she stood when the walk was refused (the run's end, 20:17:55.204: <c>player in cell 0x01540104 at (23.16, -43.03, -22.02)</c>).</summary>
    private static readonly CellFrame Start = new(RampRoom, new AcFrame(new Vector3(23.16f, -43.03f, -22.02f), Quaternion.Identity));

    /// <summary>The live goal: <c>object 0x800025A5 within 1.5 m of 0x01540000 [53.85 -37.39 -23.96]</c>, the quest file's point in 0x01540115.</summary>
    private static readonly NavGoal Cider = NavGoal.ToObject(CiderGuid, new NavPoint(0x01540000, new Vector3(53.8504f, -37.3859f, -23.955f)), 1.5f, needSight: false, CiderRoom);

    /// <summary>The creatures (the remarks' rows): guid, name, Setup, scale, cell, point, yaw (W, Z).</summary>
    private static readonly (uint Guid, string Name, uint Setup, float Scale, uint Cell, Vector3 At, float W, float Z)[] Creatures =
    [
        (ProwlerGuid, "Drudge Prowler", 0x020007DD, 1.2f, Corridor, new(31.1418f, -32.1195f, -23.9958f), -0.929817f, -0.368023f),
        (0x8000257D, "Carrion Shreth", 0x020005C4, 0.8f, 0x0154010E, new(38.0677f, -21.5104f, -23.99f), -0.432184f, -0.901785f),
        (0x8000259C, "Drudge Prowler", 0x020007DD, 1.2f, CiderRoom, new(50.9245f, -39.2034f, -23.9965f), -0.453117f, -0.891451f),
        (0x8000259E, "Drudge Sneaker", 0x020007DD, 1.2f, CiderRoom, new(48.8676f, -41.5341f, -23.9958f), 0.948151f, -0.317821f),
    ];

    private DatSet Dats => fixture.Dats;

    /// <summary>
    /// The cause, on the room graph: with the prowler on the plan the graph's one crossing from the bowl into the corridor pushes into its disc, and the plan now crosses beside it, each step clear of the disc, the way the
    /// bodies' plan without him takes. Its body is the feed's (the live disc 1.16 m).
    /// </summary>
    [RequiresDatsFact]
    public void The_room_plan_crosses_into_the_corridor_beside_the_Drudge_Prowler_on_its_floor_crossing()
    {
        using var rig = Rig();
        var rooms = ((INavRoomSource)rig.Planner.SourceFor(RampRoom, CiderRoom, rig.Map)).Rooms!;
        var prowler = rig.Bodies.Single(b => b.Guid == ProwlerGuid);
        Assert.Equal(1.16f, NpcBodies.DiscRadius(prowler.Radius), 2); // the log's "disc 1.16 m"

        var bowl = rooms.Cells.GetCell(Bowl)!;
        var portal = bowl.Portals.Single(p => p.OtherCellId == Corridor);
        Assert.False(rooms.Planner.IsDoorway(bowl, portal));
        Assert.NotNull(rooms.Planner.FloorCrossingOf(bowl, portal));
        Assert.Null(rooms.Planner.CrossingSpan(bowl, portal)); // no doorway: no crossing beside it by a span
        var middle = rooms.Planner.DoorwayPairs(bowl, portal).Single();
        Assert.True(Vector2.Distance(new Vector2(middle.Push.Origin.X, middle.Push.Origin.Y), new Vector2(31.1418f, -32.1195f)) < NpcBodies.DiscRadius(prowler.Radius) - NpcBodies.MeetSlackMetres, $"the middle's push {middle.Push.Origin} stands in his disc");

        var bare = rooms.Plan(RampRoom, Start.Origin, CiderRoom, Cider.Point.Local);
        Assert.NotNull(bare);
        var wall = new RoomBody(prowler.Guid, prowler.Name, prowler.Centre, prowler.Z, NpcBodies.DiscRadius(prowler.Radius) - NpcBodies.MeetSlackMetres, prowler.Height);
        rooms.Bodies = [wall];
        var held = rooms.Plan(RampRoom, Start.Origin, CiderRoom, Cider.Point.Local);
        output.WriteLine($"with him: {(held is null ? "none" : string.Join(" > ", held.Waypoints.Select(w => $"0x{w.CellId:X8} {w.Origin}")))}");
        Assert.NotNull(held);
        Assert.Contains(Corridor, held.Cells);
        var at = Start.Origin;
        foreach (var next in held.Waypoints.Select(w => w.Origin).Append(Cider.Point.Local))
        {
            Assert.False(rooms.MeetsBody(at, next), $"the step {at} to {next} meets his disc");
            at = next;
        }
    }

    /// <summary>
    /// The live walk on the runner over the walker's physics, as the live run walked it (the pilot and its doorways, the thinking thread, the bodies' feed): from where she stood to the Greenmire Cider, through the shut
    /// door of 0x01540117 by its Use, with the creatures in the physics and on the plan; then the quest's next step, back to the east side of the ramp room's bowl, past him the other way.
    /// </summary>
    [RequiresDatsFact]
    public void From_where_she_stood_the_walk_reaches_the_Greenmire_Cider_past_the_Drudge_Prowler_and_walks_back()
    {
        using var rig = Rig();
        var to = Walk(rig, Start, Cider, "to the Greenmire Cider");
        Assert.Equal(NavRunState.Arrived, to.State);
        Assert.Equal(CiderRoom, to.At.CellId);

        var back = QuestCatalog.Get("nen-ai-pet-drudge").Steps.First(s => s.What == "back to the east side of the bowl of the ramp room").Place!;
        var home = NavGoal.ToPoint(new NavPoint(back.Cell & 0xFFFF0000u, back.Point!.Value), back.Cell);
        var from = Walk(rig, to.At, home, "back to the ramp room");
        Assert.Equal(NavRunState.Arrived, from.State);
        Assert.Equal(RampRoom, from.At.CellId);
    }

    private (NavRunState State, CellFrame At) Walk(CathedralRig rig, CellFrame from, NavGoal goal, string name)
    {
        using var thread = new Lifestone.Client.Scheduling.ThinkingThread(NullLogSink.Instance);
        var h = new ActionHarness(offline: true);
        var now = 0.0;
        using var audit = new MovementAudit(new RecordingMovementSink(), h.R.Bus, () => now, name);
        var walker = OfflineWalker.Create(Dats, rig.World, NullLogSink.Instance, new OfflinePlayerWeenie(230), sink: audit);
        h.Api.Move.Bind(walker.Controller, walker.Controller.Options.RunByDefault);
        rig.World.UseTime(0.0);
        Assert.True(walker.Place(from), $"placed at {from}");
        using var confirmer = new RouteConfirmer(rig.World, walker.Physics.Setup!);
        var source = rig.Planner.SourceFor(from.CellId, JourneyLegPlanner.GoalCellOf(goal), rig.Map);
        var log = new RecordingLogSink(LogSeverity.Info);
        var options = new NavRunnerOptions { Name = name, Thinking = thread, PredictiveSteering = true, PredictiveOutdoors = true, Pilot = new GhostPilotHost(walker.Controller), FrameSeconds = 1.0 / Fps, PilotLeadDeadline = false, PilotDoors = true };
        var runner = new NavRunner(h.Api.Move, new ControllerNavBody(walker.Controller), source, confirmer, audit, options, log) { BodyFeed = new FixedBodies(rig.Bodies), Doors = rig.Doors };
        runner.Start(goal, now);
        var nearest = float.MaxValue;
        var prowler = rig.Bodies.Single(b => b.Guid == ProwlerGuid).Centre;
        while (!runner.IsDone && now < 120.0)
        {
            now += 1.0 / Fps;
            rig.Doors.Now = now;
            thread.Pump();
            walker.Controller.Tick(now);
            rig.Host.Tick();
            if (!thread.Computing)
            {
                runner.Step(now);
            }

            h.Tick(1.0 / Fps);
            thread.Start(waitMilliseconds: 8);
            for (var waited = 0; thread.Computing && waited < 4000; waited++)
            {
                Thread.Sleep(1); // the rig's clock is not the wall's: the thinking thread is given its time before the next frame
                thread.Pump();
            }

            nearest = MathF.Min(nearest, Vector2.Distance(NavMap.FromCellFrame(walker.Position).Global, prowler));
        }

        foreach (var line in log.Lines.Where(l => l.Contains("bodies", StringComparison.Ordinal) || l.Contains("npc-in-lane", StringComparison.Ordinal) || l.Contains("door", StringComparison.Ordinal) || l.Contains("stuck", StringComparison.Ordinal)).Take(20))
        {
            output.WriteLine("  " + line);
        }

        output.WriteLine($"{name}: {runner.State} after {now:F1} s at 0x{walker.Position.CellId:X8} {walker.Position.Origin}; nearest the prowler's centre {nearest:F2} m; doors used {rig.Doors.Used.Count}; {runner.VerdictFields()}; {runner.FailureReason}");
        var result = (runner.State, walker.Position);
        runner.Dispose();
        return result;
    }

    /// <summary>The Cathedral over the headless streamer, the journeys' leg planner, the creatures in the physics and as bodies at the feed's radius, and the shut door with a feed whose Use opens it.</summary>
    private CathedralRig Rig()
    {
        var world = new PhysicsWorld();
        var map = new NavMap();
        var streamer = new HeadlessStreamer(Dats, null, world, map, NullLogSink.Instance);
        streamer.EnsureNow(RampRoom);
        world.UseTime(0.0);
        var host = new ServerObjectPhysicsHost(world, Dats, log: NullLogSink.Instance);
        var lookup = HostileCreatureFeed.SetupRadii(Dats);
        var shapes = SetupShapes.Of(lookup)!;
        var bodies = new List<NavBody>();
        foreach (var c in Creatures)
        {
            var at = new CellFrame(c.Cell, new AcFrame(c.At, new Quaternion(0f, 0f, c.Z, c.W)));
            host.Create(new ServerObjectDescription(c.Guid, c.Setup, c.Scale, 1032, IsCreature: true, IsSelf: false, DescriptionFlags: 0), at);
            var radius = NpcBodyFeed.BodyRadius(lookup(c.Setup)!.Value * c.Scale, shapes.ShapeRadius(c.Setup) * c.Scale);
            bodies.Add(new NavBody(c.Guid, c.Name, NavMap.FromCellFrame(at).Global, radius, c.At.Z, Outdoor: false, shapes.Height(c.Setup) is { } height ? height * c.Scale : float.NaN));
        }

        var door = new CellFrame(0x01540117, new AcFrame(new Vector3(45.25f, -40f, -24f), new Quaternion(0f, 0f, -0.707107f, -0.707107f)));
        host.Create(new ServerObjectDescription(DoorGuid, DoorSetupId, 1f, (uint)PhysicsState.ReportCollisions, IsCreature: false, IsSelf: false, DescriptionFlags: NpcBodyFeed.DoorFlag), door);
        Assert.True(host.Hosts(DoorGuid), "the door stands shut in the world");
        var doors = new HostDoors(host, DoorCrossings.SetupExtents(Dats)(DoorSetupId)!.Value, [DoorGuid]);
        return new CathedralRig(new JourneyLegPlanner(Dats), map, streamer, world, host, bodies, doors);
    }

    /// <summary>A body feed of fixed bodies: the creatures a fight-back left standing, each a body on the plan (<see cref="NpcBodyFeed.IsBody"/>'s kept clear).</summary>
    private sealed class FixedBodies(IReadOnlyList<NavBody> bodies) : INavBodyFeed
    {
        public void Fill(Vector2 from, float maxMetres, List<NavBody> into)
        {
            into.Clear();
            into.AddRange(bodies.Where(b => Vector2.Distance(b.Centre, from) <= maxMetres));
        }
    }

    private sealed class CathedralRig(JourneyLegPlanner planner, NavMap map, HeadlessStreamer streamer, PhysicsWorld world, ServerObjectPhysicsHost host, IReadOnlyList<NavBody> bodies, HostDoors doors) : IDisposable
    {
        public JourneyLegPlanner Planner { get; } = planner;

        public NavMap Map { get; } = map;

        public PhysicsWorld World { get; } = world;

        public ServerObjectPhysicsHost Host { get; } = host;

        public IReadOnlyList<NavBody> Bodies { get; } = bodies;

        public HostDoors Doors { get; } = doors;

        public void Dispose() => streamer.Dispose();
    }
}
