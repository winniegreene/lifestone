using System.Globalization;
using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session;
using Lifestone.Data.Animation;
using Lifestone.Data.Physics.Geometry;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;
using Lifestone.Data.Tests;
using Lifestone.Data.World;
using Lifestone.Data.World.Cells;
using Xunit;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Grounds.Maps;

/// <summary>
/// A quest's dungeon walk and the dungeon's legs (docs/wayfinding.md, "The live walk's legs"; docs/dungeon-maps.md, "Jumps up and across"), on the Aerlinthe Lower Reservoir (0x02ED): the maps' search of the landblock finds its
/// way out after the Repair Golem, her body's proofs keep the legs she walks and drop the ones she does not, a walk takes legs only where no walk reaches, and a hunting ground's walk is given none. Her Run 322 and Jump 352 are
/// Qwinnie's at level 80 with her buffs, her health 264 (cache/dungeon-fit/runs/Qwinnie/afd34c43070b). Skipped without the dats.
/// </summary>
public sealed class DungeonLegsDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private const int HerRun = 322, HerJump = 352, HerHealth = 264;

    /// <summary>A body that jumps next to nothing: Run 10 and Jump 10.</summary>
    private const int WeakRun = 10, WeakJump = 10;

    private const ushort Landblock = 0x02ED;

    private static readonly LandblockCoord LowerReservoir = new(0x02, 0xED);

    /// <summary>The shaft's floor, where the golem's stair ends (<c>LowerReservoirExitDatTests</c>).</summary>
    private static readonly CellFrame ShaftFloor = new(0x02ED0114, new AcFrame(new Vector3(48f, -12f, -126f), Quaternion.Identity));

    /// <summary>The exit portal 7446's room (a read-only SELECT of landblock_instance, 2026-11-28, <c>LowerReservoirExitDatTests</c>).</summary>
    private static readonly NavGoal PortalRoom = NavGoal.ToPoint(new NavPoint(0x02ED0000u, new Vector3(43.3f, -20f, -126f)), 0x02ED0112);

    /// <summary>
    /// The search on the dats (Exhaustive: every room of the landblock): the Lower Reservoir's way out is no single jump from the golem's rooms, and the jumps up and across the maps now search find a chain from the shaft's
    /// floor to the exit portal's room: a running jump up out of 0x02ED0114, and a standing long jump from 0x02ED0118 through the window onto its sill and the hop off it into 0x02ED011C. Without those ways the walk and the
    /// drops do not reach it. The search's cost is logged.
    /// </summary>
    [RequiresDatsFact]
    [Trait("Tier", "Exhaustive")]
    public void The_jump_search_finds_the_Lower_Reservoir_s_way_out()
    {
        var host = Host();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var drops = host.DropsOf(Landblock);
        var graph = host.GraphOf(Landblock);
        var ways = graph.Cells.Ids.SelectMany(c => drops(c)).ToList();
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{graph.Cells.Ids.Count()} cells, {watch.ElapsedMilliseconds} ms; the jump search {host.JumpSearchMilliseconds} ms: {host.JumpTargets} targets, {host.JumpsTried} jumps proved, {host.JumpsLanded} ways"));
        var jumps = ways.Where(w => w.Kind is MapWayLegs.RunningJumpKind or MapWayLegs.StandingJumpKind).ToList();
        foreach (var w in jumps)
        {
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{w.Kind} 0x{w.From:X8} to 0x{w.To:X8}: from {w.Approach} to {w.Push}{(w.Ledge is { } l ? $" by the ledge {l}" : string.Empty)}"));
        }

        Assert.Contains(jumps, w => w.Kind == MapWayLegs.RunningJumpKind && w.From == 0x02ED0114);
        Assert.Contains(jumps, w => w.Kind == MapWayLegs.StandingJumpKind && w.From == 0x02ED0118 && w.To == 0x02ED011C && w.Ledge is { Z: > -121f } && w.Push.Z < -125f);
        Assert.Contains(0x02ED0112u, Reached(graph, ways, 0x02ED0114));
        Assert.DoesNotContain(0x02ED0112u, Reached(graph, ways.Where(w => w.Kind is not (MapWayLegs.RunningJumpKind or MapWayLegs.StandingJumpKind)).ToList(), 0x02ED0114));
    }

    /// <summary>Her body's legs hold the jumps she walks; a body that cannot make them is offered none of them, and the drops any body walks stay.</summary>
    [RequiresDatsFact]
    [Trait("Tier", "Exhaustive")]
    public void A_leg_her_body_does_not_walk_is_not_offered()
    {
        var legs = new DungeonLegs(fixture.Dats);
        var hers = legs.For(Landblock, HerRun, HerJump, out var line);
        output.WriteLine(line);
        var weak = legs.For(Landblock, WeakRun, WeakJump, out var weakLine);
        output.WriteLine(weakLine);
        Assert.Contains(hers, l => l.Name.StartsWith(MapWayLegs.StandingJumpKind, StringComparison.Ordinal) && l.FromCell == 0x02ED0118 && l.Then is { Kind: PilotLegKind.Drop });
        Assert.Contains(hers, l => l.Name.StartsWith(MapWayLegs.RunningJumpKind, StringComparison.Ordinal) && l.FromCell == 0x02ED0114);
        Assert.DoesNotContain(weak, l => l.Name.StartsWith(MapWayLegs.StandingJumpKind, StringComparison.Ordinal) && l.FromCell == 0x02ED0118);
        Assert.Contains(weak, l => l.Name.StartsWith("drop ", StringComparison.Ordinal) && l.FromCell == 0x02ED0114 && l.ToCell == 0x02ED0105);
    }

    /// <summary>
    /// A quest's dungeon walk on the offline rig (her body on the steady step, the ghost pilot): from the shaft's floor to the exit portal's room, which no walk reaches, the room graph asks for the dungeon's legs once and the
    /// walk takes the proved jumps, each planned on her ghost and played on her body, and arrives.
    /// </summary>
    [RequiresDatsFact]
    [Trait("Tier", "Exhaustive")]
    public void A_quest_dungeon_walk_takes_the_proved_legs_to_the_exit_portal_room()
    {
        var legs = new DungeonLegs(fixture.Dats);
        var asked = 0;
        var walk = Walk(() =>
        {
            asked++;
            return legs.For(Landblock, HerRun, HerJump, out _);
        });
        Assert.Equal(1, asked);
        Assert.Equal(NavRunState.Arrived, walk.State);
        Assert.Equal(0x02ED0112u, walk.EndCell);
        Assert.True(walk.Runner.LegsTaken >= 2, $"{walk.Runner.LegsTaken} legs taken");
        Assert.Equal(walk.Runner.LegsTaken, walk.Runner.LegsLanded);
        Assert.Contains(walk.Log, l => l.Contains("leg: planned on her ghost", StringComparison.Ordinal) && l.Contains(MapWayLegs.StandingJumpKind, StringComparison.Ordinal));
    }

    /// <summary>A walk a walk reaches never asks for the legs: the shaft's floor to the room past its west doorway is planned as before.</summary>
    [RequiresDatsFact]
    public void A_walk_that_a_walk_reaches_takes_no_leg()
    {
        var graph = new RoomGraph(LandblockCellSet.Load(new CellStructureLibrary(fixture.Dats), LowerReservoir), RoomGraph.BuildingDoorwayLean);
        var asked = 0;
        graph.LegSource = () =>
        {
            asked++;
            return [];
        };
        var route = graph.Plan(ShaftFloor.CellId, ShaftFloor.Frame.Origin, 0x02ED0111, new Vector3(43f, -10f, -126f));
        Assert.NotNull(route);
        Assert.Empty(route.Legs);
        Assert.Equal(0, asked);
        Assert.Null(graph.Plan(ShaftFloor.CellId, ShaftFloor.Frame.Origin, 0x02ED0112, PortalRoom.Point.Local));
        Assert.Equal(1, asked); // asked once when no walk reaches, and its empty answer kept
        Assert.Null(graph.Plan(ShaftFloor.CellId, ShaftFloor.Frame.Origin, 0x02ED0112, PortalRoom.Point.Local));
        Assert.Equal(1, asked);
    }

    /// <summary>
    /// Which walks are given the legs: a walk in the Lower Reservoir (a dungeon that is no hunting ground) is; a hunting ground's walk (the Holtburg Redoubt, over the ground's own graph) and a walk in a town building's rooms
    /// (Holtburg's, joined to a building's door) are not, and her skills are not read for them.
    /// </summary>
    [RequiresDatsFact]
    public void Only_a_dungeon_walk_that_is_no_hunting_ground_s_is_given_the_legs()
    {
        var planner = new JourneyLegPlanner(fixture.Dats);
        var read = 0;
        (int, int) Her()
        {
            read++;
            return (HerRun, HerJump);
        }

        var quest = planner.SourceFor(0x02ED0114, 0x02ED0112, new NavMap(), out _);
        Assert.NotNull(planner.GiveDungeonLegs(quest, 0x02ED0114, 0x02ED0112, Her, NullLogSink.Instance, "test"));
        Assert.NotNull(Assert.IsType<IndoorOutdoorPathSource>(quest).Rooms.LegSource);
        Assert.Equal(1, read);

        var redoubt = GroundCatalog.Get("holtburg-redoubt");
        const uint cell = 0x016301A3; // a tour stop of the Redoubt (HoltburgRedoubtDatTests)
        Assert.True(redoubt.IsWalkable(cell));
        var ground = planner.SourceFor(cell, cell, null, out _);
        Assert.Null(planner.GiveDungeonLegs(ground, cell, cell, Her, NullLogSink.Instance, "test"));
        Assert.Null(Assert.IsType<RoomPathSource>(ground).Rooms.LegSource);

        const uint renaldsFrontRoom = 0xA9B4013F; // a Holtburg shop's front room (JourneyLegPlanner.GoalOf)
        var shop = planner.SourceFor(renaldsFrontRoom, renaldsFrontRoom, new NavMap(), out _);
        Assert.Null(planner.GiveDungeonLegs(shop, renaldsFrontRoom, renaldsFrontRoom, Her, NullLogSink.Instance, "test"));
        Assert.Equal(1, read);
    }

    private static HashSet<uint> Reached(RoomGraph graph, IReadOnlyList<MapWay> ways, uint from)
    {
        var byFrom = ways.ToLookup(w => w.From);
        var reached = new HashSet<uint> { from };
        var queue = new Queue<uint>([from]);
        while (queue.Count > 0)
        {
            var cell = queue.Dequeue();
            foreach (var to in graph.Edges(cell).Select(e => e.ToCell).Concat(byFrom[cell].Select(w => w.To)))
            {
                if (reached.Add(to))
                {
                    queue.Enqueue(to);
                }
            }
        }

        return reached;
    }

    private DatSpotWorld Host()
    {
        var geometry = new PhysicsGeometryLibrary(fixture.Dats);
        var structures = new CellStructureLibrary(fixture.Dats);
        var collision = new LandblockCollisionBuilder(fixture.Dats, geometry, structures);
        return new DatSpotWorld(fixture.Dats, geometry, new DatAnimationSource(fixture.Dats), structures, coord => collision.Build(coord), DatSpotWorld.PlayerBody(fixture.Dats, geometry)!.Value, DatSpotWorld.WidestBolt(fixture.Dats, geometry)!.Value);
    }

    private sealed record Result(NavRunState State, uint EndCell, IReadOnlyList<string> Log, NavRunner Runner);

    /// <summary>The rig of <c>LiveLegsDatTests</c>: her body walks from the shaft's floor to the portal room over a room graph whose legs come from <paramref name="legs"/>.</summary>
    private Result Walk(Func<IReadOnlyList<PilotLeg>> legs)
    {
        const double frame = 1.0 / 60.0;
        var dats = fixture.Dats;
        var geometry = new PhysicsGeometryLibrary(dats);
        var structures = new CellStructureLibrary(dats);
        var world = new PhysicsWorld();
        world.Attach(new LandblockCollisionBuilder(dats, geometry, structures).Build(LowerReservoir));
        var graph = new RoomGraph(LandblockCellSet.Load(structures, LowerReservoir), RoomGraph.BuildingDoorwayLean) { LegSource = legs };
        var time = new SimulatedTime();
        using var session = GameSession.Offline(_ => { }, time, NullLogSink.Instance);
        var now = 0.0;
        var walker = OfflineWalker.Create(dats, world, NullLogSink.Instance, new OfflinePlayerWeenie(HerRun, HerJump), geometry, new DatAnimationSource(dats), options: new MovementOptions { RunByDefault = true, SteadyStepSeconds = MovementOptions.SteadyStep });
        session.Actions.Move.Bind(walker.Controller, walker.Controller.Options.RunByDefault);
        world.UseTime(0.0);
        Assert.True(walker.Place(ShaftFloor));
        using var check = new RouteConfirmer(world, walker.Physics.Setup!);
        var log = new RecordingLogSink();
        var runner = new NavRunner(
            session.Actions.Move,
            new ControllerNavBody(walker.Controller),
            new RoomPathSource(graph),
            check,
            null,
            new NavRunnerOptions { Name = "quest-legs", ScarClock = time, PredictiveSteering = true, Pilot = new GhostPilotHost(walker.Controller), FrameSeconds = frame, PilotLeadDeadline = false, Health = () => (HerHealth, HerHealth) },
            log);
        runner.Start(PortalRoom, now);
        while (!runner.IsDone && now < 180)
        {
            now += frame;
            time.Advance(frame);
            walker.Controller.Tick(now);
            runner.Step(now);
            session.Tick(now);
        }

        var at = walker.Position;
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{runner.State} in {now:0.0} s at 0x{at.CellId:X8} ({at.Frame.Origin.X:0.00}, {at.Frame.Origin.Y:0.00}, {at.Frame.Origin.Z:0.00}); {runner.LastLeg}; {runner.FailureReason}"));
        foreach (var line in log.Lines.Where(l => l.Contains("leg", StringComparison.Ordinal)))
        {
            output.WriteLine(line);
        }

        return new Result(runner.State, at.CellId, log.Lines, runner);
    }
}
