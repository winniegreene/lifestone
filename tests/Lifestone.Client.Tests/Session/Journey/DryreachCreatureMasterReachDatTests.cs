using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement;
using Lifestone.Client.Movement.Routes;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Physics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;
using Lifestone.Client.Tests.Movement;
using Lifestone.Client.Tests.Session;
using Lifestone.Data.Animation;
using Lifestone.Data.Dat;
using Lifestone.Data.Physics.Objects;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Tests;
using Lifestone.Data.World;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// M6 sprint (<c>m6-holding-walk</c>, the second fault; live, sprint run 6, cache/m6/sprint/run6/one-window.log, 2026-11-20 UTC): the learn trip's walk to the Master Scrivener of Creature Magic in Dryreach (object 0x7DA75030
/// within 3.0 m of (157.94, 81.17, 18.01), his room 0xDA75016D), begun in his room beside the Master Scrivener of Item Magic, ended Blocked twice: 12:23:48.930 and 13:26:14.728, each "stuck after 3 plans and 12 rungs", the body
/// held at about (158.3, 84.35), 3.2 m from him, pressed on the room's furniture (the nearest static 0x0200011F at (157.6, 83.5, 18.0)); 50 learns were refused "not met in reach". Five other walks to him that run arrived
/// (04:24:00, 04:45:31, 06:55:17, 08:34:02, 08:55:25). Section 122's reach rule (<c>NavRunner.ObjectInReach</c>) and section 130's bodies in rooms came after; this replays the two walks on the retail dats, with his room's
/// six objects in the walker's physics as the server objects they are live and on the run's body feed (the live <see cref="NpcBodyFeed"/> over an object table).
/// </summary>
/// <remarks>
/// The room's rows (read-only SELECTs on ace_world, 2026-11-22, through server\runtime\mariadb-ace.cnf): landblock_instance in 0xDA75016D: 0x7DA7502F weenie 20219 (Life) (161.63, 79.3242, 18.005) W 0.977787 Z 0.209602;
/// 0x7DA75030 weenie 20207 (Creature) (157.94, 81.1664, 18.005) W 0.849322 Z -0.527875; 0x7DA75031 weenie 143 (chest) (159.1, 79.3907, 18.025) W -0.053426 Z -0.998572; 0x7DA75032 weenie 143 (chest) (163.633, 84.6069, 18.05)
/// W 0.66767 Z -0.744457; 0x7DA75035 weenie 20223 (War) (163.004, 87.0675, 18.005) W 0.348986 Z 0.937128; 0x7DA75036 weenie 20211 (Item) (159.011, 87.6706, 18.005) W 0.108405 Z 0.994107. Weenies:
/// 20207 Setup (d_i_d 1) 0x0200004E, PhysicsState (int 93) 0x200418, UseRadius (float 54) 3; 20211, 20219, 20223 Setup 0x02000001, PhysicsState 0x200418, UseRadius 3; 143 Setup 0x0200007C, PhysicsState 0x418, UseRadius 1;
/// no ObjectScale (float 39) on any, so 1. The checks after are section 122's: the station's (<c>ResupplyStation.Meet</c>: the centre distance at most <see cref="ShopLeg.ReachOf"/>, 3 + 1.0 = 4.0 m) and ACE's
/// (<c>WorldObject.IsWithinUseRadiusOf</c>, WorldObject_Use.cs 47-61 @95ef426d: the cylinder distance, the centre distance less both radii, at most the UseRadius, less 0.2 m in magic combat mode, Player_Move.cs 61-62).
/// Her Run skill is the run's (<c>her Run 100: rate 1.917</c>), the walker's placeholder.
/// </remarks>
[Trait("Tier", "Exhaustive")]
public sealed class DryreachCreatureMasterReachDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private const double Fps = 60.0;
    private const uint CreatureMaster = 0x7DA75030;
    private const uint HisRoom = 0xDA75016D;
    private const float HisUseRadius = 3f;

    /// <summary>The magic combat mode's cut of a use radius in ACE's walk-to-use (Player_Move.cs 61-62 @95ef426d).</summary>
    private const float MagicUseCut = 0.2f;

    private static readonly Vector3 HisPoint = new(157.94f, 81.1664f, 18.005f);

    /// <summary>The room's objects (the rows above): guid, name, weenie, Setup, PhysicsState, whether a creature (a vendor), point, yaw (W, Z).</summary>
    private static readonly (uint Guid, string Name, uint Setup, uint State, bool Creature, Vector3 At, float W, float Z)[] Room =
    [
        (0x7DA7502F, "Master Scrivener of Life Magic", 0x02000001, 0x200418, true, new(161.63f, 79.3242f, 18.005f), 0.977787f, 0.209602f),
        (CreatureMaster, "Master Scrivener of Creature Magic", 0x0200004E, 0x200418, true, HisPoint, 0.849322f, -0.527875f),
        (0x7DA75031, "Chest", 0x0200007C, 0x418, false, new(159.1f, 79.3907f, 18.025f), -0.053426f, -0.998572f),
        (0x7DA75032, "Chest", 0x0200007C, 0x418, false, new(163.633f, 84.6069f, 18.05f), 0.66767f, -0.744457f),
        (0x7DA75035, "Master Scrivener of War Magic", 0x02000001, 0x200418, true, new(163.004f, 87.0675f, 18.005f), 0.348986f, 0.937128f),
        (0x7DA75036, "Master Scrivener of Item Magic", 0x02000001, 0x200418, true, new(159.011f, 87.6706f, 18.005f), 0.108405f, 0.994107f),
    ];

    /// <summary>
    /// The live starts: the 12:23 walk's, where she stood at its turn in place (12:23:11.165, 0.58 s after the run began, facing w 0.5472 z -0.837; the plan's 4.442 m is this point's distance to his), and the first stuck rung
    /// of each walk (12:23:13.048 and 13:25:38.230), the 13:25 walk's own start not being logged.
    /// </summary>
    public static TheoryData<string> Starts() => ["start-12:23", "stuck-12:23", "stuck-13:25"];

    private static CellFrame StartOf(string name) => name switch
    {
        "start-12:23" => new(HisRoom, new AcFrame(new Vector3(157.293f, 85.561f, 18.005f), new Quaternion(0f, 0f, -0.837f, 0.5472f))),
        "stuck-12:23" => new(HisRoom, new AcFrame(new Vector3(158.204f, 84.31f, 18.005f), new Quaternion(0f, 0f, -0.998f, -0.0637f))),
        "stuck-13:25" => new(HisRoom, new AcFrame(new Vector3(158.227f, 84.397f, 18.005f), new Quaternion(0f, 0f, -0.9994f, -0.0332f))),
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, "no such start"),
    };

    private DatSet Dats => fixture.Dats;

    [RequiresDatsTheory]
    [MemberData(nameof(Starts))]
    public void The_walk_to_the_Creature_Magic_master_from_where_run_6_began_and_stuck_arrives_within_his_reach(string name)
    {
        using var rig = Rig(HisRoom);
        var from = StartOf(name);
        var walk = Walk(rig, Goal(), from, name);
        Assert.Equal(NavRunState.Arrived, walk.State);
        Assert.Equal(0, walk.Rungs);
        AssertInReach(rig, walk.At);
    }

    /// <summary>
    /// The cause: the straight walk from the Item master's side to his point fails the room's own floor test (<see cref="CellRoutePlanner.StaysOnFloor"/>: it crosses the furniture between them), and the room graph
    /// planned a walk inside one room straight whatever that test said (M4 P5a S3's shortcut, older than the floor detour). It now plans it as any other last leg in a room: round the furniture, each point of the way
    /// out of the room's statics.
    /// </summary>
    [RequiresDatsFact]
    public void The_room_plan_from_the_Item_masters_side_goes_round_the_furniture_not_through_it()
    {
        using var rig = Rig(HisRoom);
        var rooms = ((INavRoomSource)rig.Planner.SourceFor(HisRoom, HisRoom, rig.Map)).Rooms!;
        var cell = rooms.Cells.GetCell(HisRoom)!;
        var from = StartOf("start-12:23").Origin;
        Assert.False(rooms.Planner.StaysOnFloor(cell, from, HisPoint)); // the straight line leaves the floor or meets a static

        var route = rooms.Plan(HisRoom, from, HisRoom, HisPoint, CreatureMaster);
        Assert.NotNull(route);
        output.WriteLine($"the room plan: {string.Join(" > ", route.Waypoints.Select(w => w.Origin.ToString()))}");
        Assert.NotEmpty(route.Waypoints); // master: none, the straight walk
        Assert.All(route.Waypoints, w => Assert.False(rooms.Planner.InStatic(cell, w.Origin), $"{w.Origin} in a static"));
        var at = from;
        foreach (var next in route.Waypoints.Select(w => w.Origin).Append(HisPoint))
        {
            Assert.True(rooms.Planner.StaysOnFloor(cell, at, next) || next == HisPoint, $"the step {at} to {next} stays on the floor");
            at = next;
        }
    }

    /// <summary>The walk three of the run's five arrivals made (begun 04:45:23, 08:33:53 and 08:55:17 at the Network's drop 0xDA75002B: route_m 41.4, 41.2 and 41.0, one door each) still plans, walks and arrives within his reach.</summary>
    [RequiresDatsFact]
    public void From_the_Network_drop_the_walk_to_him_still_arrives_within_his_reach()
    {
        var edge = TravelRoutes.Default.Edge("network-to-dryreach");
        var drop = new CellFrame(edge.DestCell, new AcFrame(edge.DestOrigin, Quaternion.Identity));
        Assert.Equal(0xDA75002Bu, drop.CellId);
        using var rig = Rig(drop.CellId);
        var walk = Walk(rig, Goal(), drop, "from-drop");
        Assert.Equal(NavRunState.Arrived, walk.State);
        Assert.Equal(0, walk.Rungs);
        Assert.True(walk.RouteMetres > 30f, $"walked {walk.RouteMetres:F1} m");
        AssertInReach(rig, walk.At);
    }

    /// <summary>The check after the walk: the station's (<c>ResupplyStation.Meet</c>: the centre distance at most <see cref="ShopLeg.ReachOf"/>) and ACE's (the cylinder distance at most the use radius, magic mode).</summary>
    private void AssertInReach(DryreachRig rig, CellFrame at)
    {
        var flat = Vector2.Distance(new Vector2(at.Origin.X, at.Origin.Y), new Vector2(HisPoint.X, HisPoint.Y)); // one landblock: its local metres
        var dz = at.Origin.Z - HisPoint.Z;
        var centre = Math.Sqrt((flat * flat) + (dz * dz));
        var reach = HisUseRadius + 1.0; // ShopLeg.ReachOf at UseRadius 3: the use radius plus GameStateReducer.VendorCloseMarginMetres (1.0)
        var cylinder = flat - (rig.HerRadius + rig.HisRadius); // Position.CylinderDistance on one floor: the centre distance less both radii
        output.WriteLine($"ended at 0x{at.CellId:X8} {at.Origin}: {centre:F2} m from his centre (the station's reach {reach:F1} m), cylinder distance {cylinder:F2} m (ACE's use {HisUseRadius - MagicUseCut:F1} m in magic mode)");
        Assert.Equal(HisRoom, at.CellId);
        Assert.True(centre <= reach, $"{centre:F2} m from him");
        Assert.True(cylinder <= HisUseRadius - MagicUseCut, $"cylinder distance {cylinder:F2} m");
    }

    /// <summary>The goal <c>JourneyLegPlanner.GoalOf</c> makes of the station's request with him in view: his live point and room, his UseRadius as the range, no sight (the live <c>object 0x7DA75030 within 3.0 m of 0xDA750000 [157.94 81.17 18.01]</c>).</summary>
    private static NavGoal Goal() => NavGoal.ToObject(CreatureMaster, new NavPoint(HisRoom & 0xFFFF0000u, HisPoint), HisUseRadius, needSight: false, HisRoom);

    private (NavRunState State, CellFrame At, int Rungs, int Plans, float RouteMetres, double Seconds, string? Reason) Walk(DryreachRig rig, NavGoal goal, CellFrame from, string name)
    {
        var h = new ActionHarness(offline: true);
        var now = 0.0;
        using var audit = new MovementAudit(new RecordingMovementSink(), h.R.Bus, () => now, name);
        var walker = OfflineWalker.Create(Dats, rig.World, NullLogSink.Instance, new OfflinePlayerWeenie(), sink: audit);
        h.Api.Move.Bind(walker.Controller, walker.Controller.Options.RunByDefault);
        rig.World.UseTime(0.0);
        Assert.True(walker.Place(from), $"placed at {from}");
        using var confirmer = new RouteConfirmer(rig.World, walker.Physics.Setup!);
        var source = rig.Planner.SourceFor(from.CellId, JourneyLegPlanner.GoalCellOf(goal), rig.Map);
        var log = new RecordingLogSink(LogSeverity.Info);
        var runner = new NavRunner(h.Api.Move, new ControllerNavBody(walker.Controller), source, confirmer, audit, new NavRunnerOptions { Name = name, ConfirmBudgetMilliseconds = 2.0, PredictiveSteering = true, PredictiveOutdoors = true }, log) { BodyFeed = rig.Bodies };
        runner.Start(goal, now);
        while (!runner.IsDone && now < 120.0)
        {
            now += 1.0 / Fps;
            walker.Controller.Tick(now);
            runner.Step(now);
            h.Tick(1.0 / Fps);
        }

        output.WriteLine($"{name}: {runner.State} after {now:F2} s; {runner.VerdictFields()}; reason {runner.ArrivalReason}; {runner.FailureReason}");
        foreach (var line in log.Lines.Where(l => l.Contains("arrived:", StringComparison.Ordinal) || l.Contains("planned", StringComparison.Ordinal) || l.Contains("stuck", StringComparison.Ordinal) || l.Contains("bodies", StringComparison.Ordinal) || l.Contains("wall stands between", StringComparison.Ordinal)).Take(20))
        {
            output.WriteLine("  " + line);
        }

        var result = (runner.State, walker.Position, runner.Rungs, runner.Plans, runner.RouteMetres, now, runner.ArrivalReason);
        runner.Dispose();
        return result;
    }

    /// <summary>Dryreach over the headless streamer (his room's landblock), the journeys' leg planner, and the room's six objects: in the physics as the server objects they are live, and in an object table the live body feed reads.</summary>
    private DryreachRig Rig(uint focus)
    {
        var world = new PhysicsWorld();
        var map = new NavMap();
        var streamer = new HeadlessStreamer(Dats, null, world, map, NullLogSink.Instance);
        streamer.EnsureNow(focus);
        world.UseTime(0.0);
        var radii = HostileCreatureFeed.SetupRadii(Dats);
        var host = new ServerObjectPhysicsHost(world, Dats);
        var table = new WorldObjectTable();
        foreach (var o in Room)
        {
            var at = new CellFrame(HisRoom, new AcFrame(o.At, new Quaternion(0f, 0f, o.Z, o.W)));
            var flags = o.Creature ? 0x200u : 0u; // 0x200: a vendor (HostileCreatureFeed's vendor bit)
            host.Create(new ServerObjectDescription(o.Guid, o.Setup, 1f, o.State, IsCreature: o.Creature, IsSelf: false, DescriptionFlags: flags), at);
            table.Set(Make(o.Guid, o.Name, o.Creature ? HostileCreatureFeed.CreatureItemType : 0x200u, flags, o.Setup, o.State, at)); // 0x200 for a chest: ItemType Container
        }

        var his = radii(0x0200004E) ?? throw new InvalidOperationException("no radius for his Setup 0x0200004E");
        var her = radii(OfflineWalker.HumanSetupId) ?? throw new InvalidOperationException("no radius for the human Setup");
        var bodies = new NpcBodyFeed(table, self: 0x50000001, null, radii);
        var seen = new List<NavBody>();
        bodies.Fill(NavMap.FromCellFrame(new CellFrame(HisRoom, new AcFrame(HisPoint, Quaternion.Identity))).Global, 20f, seen);
        output.WriteLine($"his Setup radius {his:F2} m, hers {her:F2} m; bodies on the feed: {string.Join(", ", seen.Select(b => $"{b.Name} {b.Radius:F2} m"))}");
        return new DryreachRig(new JourneyLegPlanner(Dats), map, streamer, world, bodies, her, his);
    }

    private static WorldObject Make(uint guid, string name, uint itemType, uint flags, uint setup, uint state, CellFrame at)
    {
        var weenie = new WeenieDesc
        {
            Header = WeenieHeaderFlags.None,
            Name = name,
            WeenieClassId = 1,
            IconId = 0x06000001,
            ItemType = itemType,
            ObjectDescriptionFlags = flags,
        };
        var physics = new PhysicsDesc { Flags = PhysicsDescFlags.None, State = (PhysicsState)state, Timestamps = new PhysicsTimestamps(1, 1, 1, 1, 1, 1, 1, 1, 1), SetupId = setup };
        return new WorldObject(new CreateObjectMsg(guid, ModelData.Empty, physics, weenie), isSelf: false, createdAt: 0) { Position = at };
    }

    private sealed class DryreachRig(JourneyLegPlanner planner, NavMap map, HeadlessStreamer streamer, PhysicsWorld world, INavBodyFeed bodies, float herRadius, float hisRadius) : IDisposable
    {
        public JourneyLegPlanner Planner { get; } = planner;

        public NavMap Map { get; } = map;

        public PhysicsWorld World { get; } = world;

        public INavBodyFeed Bodies { get; } = bodies;

        public float HerRadius { get; } = herRadius;

        public float HisRadius { get; } = hisRadius;

        public void Dispose() => streamer.Dispose();
    }
}
