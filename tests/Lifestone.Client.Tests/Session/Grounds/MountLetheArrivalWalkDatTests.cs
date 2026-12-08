using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Tests.Session;
using Lifestone.Data.Animation;
using Lifestone.Data.Physics.Geometry;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;
using Lifestone.Data.Tests;
using Lifestone.Data.World;
using Lifestone.Data.World.Cells;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Grounds;

/// <summary>
/// The fight's first leg out of Mount Lethe Magma Tubes' arrival, on the dats (live 2026-12-06, <c>cache/dora/lethe-80-hop/game-console.txt</c> 13:56:53.918 UTC: "no walk joins the player's cell and a waypoint from=0x0146029B" for
/// every cell of the tour, then 41 minutes of holds, while the ground's walk proof walked out of the same cell). The leg's plan ran before the runner had set its body's speed on the room graph, so the plates' walls stood at
/// <see cref="PlateKeepOff.UnknownSpeedMetresPerSecond"/>'s stop and shut every way out. Skipped without the dats.
/// </summary>
public sealed class MountLetheArrivalWalkDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private const uint ArrivalCell = 0x0146029B;

    /// <summary>Where the server put her: the live log's <c>player built cell=0x0146029B at="&lt;70, -20, 0.005&gt;"</c>.</summary>
    private static readonly Vector3 ArrivalPoint = new(70f, -20f, 0.005f);

    /// <summary>The cells the live tour offered from the arrival, in its order (the log's 13 "no walk joins" lines at 13:56:53).</summary>
    private static readonly uint[] TourCells = [0x0146021F, 0x01460253, 0x0146026B, 0x01460273, 0x0146028A, 0x01460272, 0x01460223, 0x01460224, 0x01460218, 0x01460222, 0x01460214, 0x01460200, 0x01460201];

    /// <summary>The no-go cells: the exit portals' cells, from the pinned world SQL v0.9.296 (the generated profile's <c>no_go</c> source).</summary>
    private static readonly uint[] NoGo = [0x01460159, 0x014602A4];

    /// <summary>The Pressure Plates (weenie 2131, Setup 0x02000450) in walkable cells: the pinned world SQL's landblock_instance rows (the generated profile's <c>plates</c> section).</summary>
    private static readonly GroundPlate[] Plates =
    [
        new(0x7014605A, 0x01460209, new Vector3(66.81f, -19.903f, -24f)),
        new(0x7014605C, 0x01460215, new Vector3(62.732f, -58.866f, -18f)),
        new(0x70146061, 0x01460219, new Vector3(70f, -60f, -18f)),
        new(0x70146078, 0x0146028F, new Vector3(69.7f, -49.676f, -6f)),
    ];

    private const uint PlateSetup = 0x02000450;

    /// <summary>The walkable cells as the generator works them out (<see cref="GroundDraft.Cells"/>, then <see cref="GroundDraft.CutOff"/> by the no-go cells), with the plates as walls.</summary>
    private RoomGraph Graph(LandblockCellSet all)
    {
        const float Lean = 0.3f; // the generated profile's walk.doorway_lean
        var draft = GroundDraft.Cells(all, ArrivalCell, Lean);
        var cut = GroundDraft.CutOff(all, ArrivalCell, Lean, draft.Walkable, NoGo.Contains).ToHashSet();
        var keep = draft.Walkable.Where(c => !NoGo.Contains(c) && !cut.Contains(c)).ToHashSet();
        var (shape, top) = PlateKeepOff.ShapeOf(fixture.Dats, PlateSetup);
        return new RoomGraph(LandblockCellSet.FromCells(all.Structures, all.Coord, all.Cells.Where(c => keep.Contains(c.Id))), Lean)
        {
            PlateList = [.. Plates.Select(p => new KeptPlate(p.Name, p.Cell, p.Point, shape, top))],
        };
    }

    /// <summary>
    /// Fails before the fix (the leg was refused for every cell of the tour, "no walk joins the player's cell 0x0146029B and any waypoint of the ground's tour"): the leg's plan takes the runner's body, here the plate body the
    /// ground's walk proof runs (<see cref="DungeonMapBuilder.PlateBodyRunSkill"/>), and the first leg out of the arrival begins. The graph without a speed still refuses every tour cell, which is the cause.
    /// </summary>
    [RequiresDatsFact]
    public void The_first_leg_out_of_the_arrival_plans_with_the_runners_speed()
    {
        var dats = fixture.Dats;
        var coord = new LandblockCoord(0x01, 0x46);
        var all = LandblockCellSet.Load(new CellStructureLibrary(dats), coord);
        var graph = Graph(all);
        Assert.All(TourCells, cell => Assert.Null(graph.Plan(ArrivalCell, ArrivalPoint, cell, graph.RoomFrame(cell)!.Value.Origin)));
        output.WriteLine($"walls with no speed: {graph.Plates}");

        var geometry = new PhysicsGeometryLibrary(dats);
        var world = new PhysicsWorld();
        world.Attach(new LandblockCollisionBuilder(dats, geometry).Build(coord));
        var h = new ActionHarness(offline: true);
        var walker = OfflineWalker.Create(dats, world, NullLogSink.Instance, new OfflinePlayerWeenie(DungeonMapBuilder.PlateBodyRunSkill, DungeonMapBuilder.PlateBodyJumpSkill), geometry);
        h.Api.Move.Bind(walker.Controller, walker.Controller.Options.RunByDefault);
        world.UseTime(0.0);
        var arrival = new CellFrame(ArrivalCell, new AcFrame(ArrivalPoint, Quaternion.Identity));
        Assert.Equal(Data.Physics.Objects.SetPositionError.OK, walker.Physics.SetPositionSimple(arrival, sliding: true));
        using var confirmer = new RouteConfirmer(world, walker.Physics.Setup!);
        using var runner = new NavRunner(h.Api.Move, new ControllerNavBody(walker.Controller), new RoomPathSource(graph), confirmer, null, new NavRunnerOptions { Name = "ground-walk" });
        var ground = DenGround.Profile with { Key = "mount-lethe-arrival-test", Landblocks = [0x0146], Tour = TourCells };
        var legs = new RunnerLegs(ground, new ProfileTour(ground), graph, NullLogSink.Instance);

        var begun = legs.Begin(runner, in arrival, 0.0, 0.0, out var description);

        output.WriteLine($"{description} | walls at {runner.BodyRunSpeedMetresPerSecond:0.00} m/s: {graph.Plates}");
        Assert.True(begun, legs.Failure);
        Assert.Equal(TourCells[0], legs.GoalCell);
        Assert.Equal(runner.BodyRunSpeedMetresPerSecond, graph.PlateSpeedMetresPerSecond);
    }
}
