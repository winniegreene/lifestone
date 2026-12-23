using System.Globalization;
using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement;
using Lifestone.Client.Movement.Routes;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Navigation;
using Lifestone.Client.Physics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;
using Lifestone.Client.Tests.Movement;
using Lifestone.Client.Tests.Movement.Wayfinding;
using Lifestone.Client.World;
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
/// The storage trip's walk at the two villas of Mire Hill (landblock 0xCB64). At 1423: from the house recall's arrival, the guardian's spot in 0xCB64000A, through the villa's four doors to the House Portal 0x7CB64056 in 0xCB640137,
/// on the retail dats with the doors standing in the player's world (the server-object host), the walker at her Run skill, the leg's own planner and the runner with its door feed and ghost pilot, as the journeys run it.
/// The plan's first two legs are lattice legs, 3.0 m north and then 10.2 m west-south-west, and the second crosses the yard's gate, door 0x7CB6401F in 0xCB640124, 2.25 m past the corner with no doorway waypoint on it.
/// Live (sprint 18, 22:08 UTC) the gate stood open, so the body did not stop to Use it; she ran the corner at 9.5 m/s and stuck on the gate's jamb at (45.72, 46.24). Offline the same walk at Run 186 stuck on that spot
/// with the gate open or shut (this rig has no server walk-to-use), and at Run 158 it passed. A door the route crosses on plain land now has the doorway rules (docs/wayfinding.md, "Doors on the routes").
/// 1422 is the same building turned and 6 m higher, its cells 1423's plus 0x1C.
/// </summary>
/// <remarks>
/// Test data, read-only from the world database (<c>landblock_instance</c> of landblock 0xCB64): the four doors of each, wcid 412 <c>door-aluvian-house</c> (Setup 0x020019FF, <c>weenie_properties_d_i_d</c> type 1), and the guardians'
/// turns (1423's 0x7CB64058 at (47.453, 42.1666, 8.005) turned (w -0.703639, z -0.710558)), the SlumLord's location the recall lands on (ACE <c>HandleActionTeleToHouse</c>). Her Run skill is 158 and 186 in the sprint's logs
/// (<c>her Run 158: rate 2.214</c> at 20:25 UTC, <c>her Run 186: rate 2.325</c> at 22:13 UTC). The swordsman's at level 50 is 191, and 276 under the buff bot's round (<c>tools\fight-sim.ps1 her</c> on his build).
/// The top is <see cref="StandingRun.CapSkill"/>, from which ACE's <c>GetRunRate</c> answers its cap.
/// </remarks>
[Trait("Tier", "Exhaustive")]
public sealed class VillaPortalWalkDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private const double Fps = 60.0;
    private const double WalkSeconds = 90.0;
    private const uint DoorSetupId = 0x020019FF;

    private static readonly Villa[] Villas =
    [
        new(1423, 0xCB64000A, new Quaternion(0f, 0f, -0.710558f, -0.703639f),
        [
            new(0x7CB6401F, 0xCB640124, new Vector3(45.6678f, 45.3252f, 8f), new Quaternion(0f, 0f, -0.422617f, 0.906308f)),
            new(0x7CB6401D, 0xCB640122, new Vector3(37.645f, 39.6084f, 8f), new Quaternion(0f, 0f, 1f, 0f)),
            new(0x7CB64030, 0xCB640131, new Vector3(29.0458f, 38.715f, 8f), new Quaternion(0f, 0f, 0.707107f, -0.707107f)),
            new(0x7CB64032, 0xCB640135, new Vector3(30.3593f, 35.2986f, 3.19499f), new Quaternion(0f, 0f, -1f, 0.000001f)),
        ]),
        new(1422, 0xCB640034, new Quaternion(0f, 0f, -0.718643f, 0.695379f),
        [
            new(0x7CB64039, 0xCB640140, new Vector3(146.332f, 74.6748f, 14f), new Quaternion(0f, 0f, 0.906308f, 0.422617f)),
            new(0x7CB64037, 0xCB64013E, new Vector3(154.355f, 80.3916f, 14f), new Quaternion(0f, 0f, 0f, -1f)),
            new(0x7CB6404A, 0xCB64014D, new Vector3(162.954f, 81.285f, 14f), new Quaternion(0f, 0f, -0.707107f, -0.707107f)),
            new(0x7CB6404C, 0xCB640151, new Vector3(161.641f, 84.7014f, 9.19499f), new Quaternion(0f, 0f, 0.000001f, 1f)),
        ]),
    ];

    private sealed record Door(uint Guid, uint Cell, Vector3 At, Quaternion Turn);

    /// <summary>A villa of the walk: its house of the facts, the outdoor cell its guardian stands in with the recall's turn, and its doors, the yard's gate first.</summary>
    private sealed record Villa(uint HouseId, uint RecallCell, Quaternion RecallTurn, Door[] Doors)
    {
        public VillaHouse House { get; } = VillaFacts.Houses.Single(h => h.HouseId == HouseId);

        public Door Gate => Doors[0];

        public static Villa Of(uint houseId) => Villas.Single(v => v.HouseId == houseId);
    }

    private DatSet Dats => fixture.Dats;

    /// <summary>
    /// The walk from the recall spot at her old and new Run skills and at the cap, with the gate shut and standing open: each arrives, goes through the gate's cell, touches no wall within 2 m of the gate, and the
    /// pilot leaves the route to the doorway rules, since the gate lies within their 8 m of the route's next vertex.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(1423, 158, false)]
    [InlineData(1423, 158, true)]
    [InlineData(1423, 186, false)]
    [InlineData(1423, 186, true)]
    [InlineData(1423, StandingRun.CapSkill, false)]
    [InlineData(1423, StandingRun.CapSkill, true)]
    [InlineData(1422, 191, false)]
    [InlineData(1422, 191, true)]
    [InlineData(1422, 276, false)]
    [InlineData(1422, 276, true)]
    [InlineData(1422, StandingRun.CapSkill, false)]
    [InlineData(1422, StandingRun.CapSkill, true)]
    public void The_recall_spot_reaches_the_house_portal_through_the_yards_gate(uint houseId, int runSkill, bool gateOpen)
    {
        var villa = Villa.Of(houseId);
        var leg = Walk(villa, $"villa-{houseId}-run{runSkill}-{(gateOpen ? "open" : "shut")}", runSkill, gateOpen);

        Assert.True(leg.Runner.State == NavRunState.Arrived, leg.Runner.FailureReason);
        Assert.Contains(villa.Gate.Cell, leg.Visited);
        Assert.Equal(villa.House.HousePortal.Cell, leg.At.CellId);
        Assert.Contains(leg.Log, l => l.Contains("the pilot leaves the route to the other steerings", StringComparison.Ordinal) && l.Contains("a door is within the doorway rules", StringComparison.Ordinal));
        var gate = new Vector2(villa.Gate.At.X, villa.Gate.At.Y);
        var touches = leg.Log.Where(l => l.Contains("the body touched a wall", StringComparison.Ordinal)).Select(TouchAt).Where(t => t.Cell >> 16 == villa.Gate.Cell >> 16 && Vector2.Distance(t.Point, gate) <= 2f).ToList();
        Assert.True(touches.Count == 0, $"wall touches by the gate: {string.Join(" ", touches.Select(t => t.Point))}");
    }

    /// <summary>
    /// The same walk with the pilot at the doors (<see cref="NavRunnerOptions.PilotDoors"/>, the game's default): each arrives through the gate's cell with no wall
    /// touched within 2 m of the gate, and the pilot plays steps of it (before, it left the whole route to the doorway rules).
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(1423, 158, false)]
    [InlineData(1423, 158, true)]
    [InlineData(1423, 186, false)]
    [InlineData(1423, 186, true)]
    [InlineData(1423, StandingRun.CapSkill, false)]
    [InlineData(1423, StandingRun.CapSkill, true)]
    [InlineData(1422, 191, false)]
    [InlineData(1422, 191, true)]
    [InlineData(1422, 276, false)]
    [InlineData(1422, 276, true)]
    [InlineData(1422, StandingRun.CapSkill, false)]
    [InlineData(1422, StandingRun.CapSkill, true)]
    public void With_the_pilot_at_the_doors_the_recall_spot_reaches_the_house_portal(uint houseId, int runSkill, bool gateOpen)
    {
        var villa = Villa.Of(houseId);
        var leg = Walk(villa, $"villa-{houseId}-run{runSkill}-{(gateOpen ? "open" : "shut")}-pilot-doors", runSkill, gateOpen, pilotDoors: true);

        Assert.True(leg.Runner.State == NavRunState.Arrived, leg.Runner.FailureReason);
        Assert.Contains(villa.Gate.Cell, leg.Visited);
        Assert.Equal(villa.House.HousePortal.Cell, leg.At.CellId);
        Assert.True(leg.Runner.PilotFrames > 0, "the pilot played no step of the walk");
        var gate = new Vector2(villa.Gate.At.X, villa.Gate.At.Y);
        var touches = leg.Log.Where(l => l.Contains("the body touched a wall", StringComparison.Ordinal)).Select(TouchAt).Where(t => t.Cell >> 16 == villa.Gate.Cell >> 16 && Vector2.Distance(t.Point, gate) <= 2f).ToList();
        Assert.True(touches.Count == 0, $"wall touches by the gate: {string.Join(" ", touches.Select(t => t.Point))}");
    }

    /// <summary>The cell and the point of a touch line's <c>at="0x... [x y z] ..."</c> field.</summary>
    private static (uint Cell, Vector2 Point) TouchAt(string line)
    {
        var at = line[(line.IndexOf("at=\"0x", StringComparison.Ordinal) + 6)..];
        var cell = uint.Parse(at[..8], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        var xyz = at[(at.IndexOf('[', StringComparison.Ordinal) + 1)..at.IndexOf(']', StringComparison.Ordinal)].Split(' ');
        return (cell, new Vector2(float.Parse(xyz[0], CultureInfo.InvariantCulture), float.Parse(xyz[1], CultureInfo.InvariantCulture)));
    }

    private sealed record Leg(NavRunner Runner, List<uint> Visited, CellFrame At, IReadOnlyList<string> Log);

    /// <summary>
    /// The leg over the whole chain: the four doors in the server-object host (the gate Ethereal when <paramref name="gateOpen"/>, the others shut), the walker at <paramref name="runSkill"/> on the recall spot, the
    /// leg planner's seek to within the portal's 2 m, and the runner with a door feed whose Use opens a door 0.6 s later (<see cref="HostDoors"/>), predictive steering on the land and the ghost pilot at the rig's frame.
    /// </summary>
    private Leg Walk(Villa villa, string name, int runSkill, bool gateOpen, bool pilotDoors = false)
    {
        var world = new PhysicsWorld();
        var map = new NavMap();
        var planner = new JourneyLegPlanner(Dats);
        var start = new CellFrame(villa.RecallCell, new AcFrame(villa.House.Guardian.Point, villa.RecallTurn));
        using var streamer = new HeadlessStreamer(Dats, null, world, map, NullLogSink.Instance);
        streamer.EnsureNow(start.CellId);
        var host = new ServerObjectPhysicsHost(world, Dats, log: NullLogSink.Instance);
        foreach (var (guid, cell, at, turn) in villa.Doors)
        {
            var state = PhysicsState.ReportCollisions | (guid == villa.Gate.Guid && gateOpen ? PhysicsState.Ethereal : 0);
            host.Create(new ServerObjectDescription(guid, DoorSetupId, 1f, (uint)state, IsCreature: false, IsSelf: false, DescriptionFlags: DoorCrossings.DoorFlag), new CellFrame(cell, new AcFrame(at, turn)));
            Assert.True(host.Hosts(guid), $"door 0x{guid:X8} stands in the world");
        }

        var h = new ActionHarness(offline: true);
        var now = 0.0;
        var log = new RecordingLogSink();
        using var audit = new MovementAudit(new RecordingMovementSink(), h.R.Bus, () => now, name);
        var walker = OfflineWalker.Create(Dats, world, NullLogSink.Instance, new OfflinePlayerWeenie(runSkill), sink: audit);
        h.Api.Move.Bind(walker.Controller, walker.Controller.Options.RunByDefault);
        world.UseTime(0.0);
        Assert.True(walker.Place(start), $"placed at {start}");
        var doors = new HostDoors(host, DoorCrossings.SetupExtents(Dats)(DoorSetupId)!.Value, [.. villa.Doors.Select(d => d.Guid)]);
        var view = new J1JourneyRig().View;
        var portalAt = villa.House.HousePortal;
        var portal = new TeleportDestination(portalAt.Name, [], new WorldLocation(portalAt.Name, new CellPosition(portalAt.Cell, portalAt.Point), HasHeight: true, HeadingDegrees: 0), "villa walk test");
        var goal = planner.GoalOf(view, new TravelRequest(portal, TravelPurpose.Seek, portalAt.Guid, DenTravelStation.PortalRangeMetres));
        var source = planner.SourceFor(start.CellId, JourneyLegPlanner.GoalCellOf(goal), map);
        using var confirmer = new RouteConfirmer(world, walker.Physics.Setup!);
        var options = new NavRunnerOptions { Name = name, PredictiveSteering = true, PredictiveOutdoors = true, Pilot = new GhostPilotHost(walker.Controller), FrameSeconds = 1.0 / Fps, PilotDoors = pilotDoors };
        var runner = new NavRunner(h.Api.Move, new ControllerNavBody(walker.Controller), source, confirmer, audit, options, log) { Doors = doors };
        runner.Start(goal, now);
        var visited = new List<uint> { walker.Position.CellId };
        while (!runner.IsDone && now < WalkSeconds)
        {
            now += 1.0 / Fps;
            doors.Now = now;
            walker.Controller.Tick(now);
            host.Tick();
            walker.ReplaceAfterObjectsEntered(host.Stats);
            runner.Step(now);
            h.Tick(1.0 / Fps);
            if (walker.Position.CellId != visited[^1])
            {
                visited.Add(walker.Position.CellId);
            }
        }

        var lines = log.Entries.Where(e => e.Category == "wayfinding").Select(e => e.Line).ToList();
        foreach (var line in lines.Where(l => l.Contains("door", StringComparison.Ordinal) || l.Contains("touched", StringComparison.Ordinal) || l.Contains("stuck", StringComparison.Ordinal) || l.Contains("pilot", StringComparison.Ordinal)))
        {
            output.WriteLine("  " + line);
        }

        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{name}: {runner.State} after {now:F1} s; {runner.VerdictFields()} at 0x{walker.Position.CellId:X8} {walker.Position.Origin}; used {string.Join(" ", doors.Used.Select(g => $"0x{g:X8}"))}; cells {string.Join(" ", visited.Select(c => (c & 0xFFFF).ToString("X3", CultureInfo.InvariantCulture)))}; {runner.FailureReason}"));
        runner.Dispose();
        return new Leg(runner, visited, walker.Position, lines);
    }
}
