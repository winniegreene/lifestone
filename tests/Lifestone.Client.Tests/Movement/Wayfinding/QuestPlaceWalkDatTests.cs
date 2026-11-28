using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Animation;
using Lifestone.Data.Dat;
using Lifestone.Data.Physics.Geometry;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;
using Lifestone.Data.Tests;
using Lifestone.Data.World;
using Lifestone.Data.World.Cells;
using Lifestone.Tests.Shared;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Movement.Wayfinding;

/// <summary>
/// The Lady Aerfalle quest's places on the dats (Exhaustive tier: it reads the dats and skips without them): the walks the planner refused and the body makes, planned and walked on the offline rig
/// (docs/wayfinding.md, "Floors the physics finds", "Holes in the land", "A start on a deck"), and the one it still refuses by name.
/// </summary>
[Trait("Tier", "Exhaustive")]
public sealed class QuestPlaceWalkDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private DatSet Dats => fixture.Dats;

    private OfflineWalkRig Rig()
    {
        var geometry = new PhysicsGeometryLibrary(Dats);
        return new OfflineWalkRig(Dats, geometry, new DatAnimationSource(Dats), new LandblockCollisionBuilder(Dats, geometry).Build, Lifestone.Client.Diagnostics.NullLogSink.Instance);
    }

    private static CellFrame At(uint cell, float x, float y, float z) => new(cell, new AcFrame(new Vector3(x, y, z), Quaternion.Identity));

    private LandblockCellSet Cells(uint cell) => LandblockCellSet.Load(new CellStructureLibrary(Dats), new LandblockCoord((byte)(cell >> 24), (byte)((cell >> 16) & 0xFF)));

    private void Arrived(OfflineWalkResult walk)
    {
        output.WriteLine($"{walk.Name}: {walk.State} walked {walk.WalkedMetres:0.0} m, rungs {walk.Rungs}, refused {walk.ConfirmFailures}, body 0x{walk.EndCellId:X8}: {walk.Reason}");
        Assert.True(walk.State == NavRunState.Arrived && walk.ConfirmFailures == 0, $"{walk.State}: {walk.Reason} {string.Join("; ", walk.RefusedWhy)}");
    }

    /// <summary>Garaena's Olthoi tunnel 0x18B40102: over the rim of the level portal of 0x18B40101 (LevelExits), down the bowl and the ramp, from the land south of the mound.</summary>
    [RequiresDatsFact]
    public void The_Olthoi_tunnel_is_entered_over_the_rim_of_its_hole_in_the_land()
    {
        var cells = Cells(0x18B40102);
        var map = new NavMap();
        map.Attach(NavTileBuilder.Build(new LandblockCollisionBuilder(Dats).Build(new LandblockCoord(0x18, 0xB4))));
        var rooms = new RoomGraph(cells, RoomGraph.BuildingDoorwayLean);
        var goal = new Vector3(11.98f, 21.08f, 16.34f);
        var plan = IndoorOutdoorRoute.Plan(new PathPlanner(map), rooms, NavPoint.At(0x18B40000, 12f, 2f, 22f), 0x18B40102, goal);
        Assert.Equal(IndoorOutdoorStatus.Found, plan.Status);
        Assert.Equal([0x18B40101u, 0x18B40100u, 0x18B40103u, 0x18B40102u], plan.CellsEntered);

        Arrived(Rig().Walk(new OfflineWalkRequest("olthoi", At(0x18B40001, 12f, 2f, 22f), NavGoal.ToPoint(new NavPoint(0x18B40000, goal), 0x18B40102), 120)
        {
            PathSource = m => new IndoorOutdoorPathSource(new PathPlanner(m), cells),
        }));
    }

    /// <summary>
    /// Inside a building: Kuyiza's room 0x7F900112 up Zaikhal's stair 0x7F900104, whose ramp the physics gives and the polygons do not (CellRoutePlanner.GroundAtSill), and not up the hall 0x7F900119 to its balcony 3.2 m over the floor;
    /// the Aerlinthe Reservoir Portal's cell 0xB5EA0102 down the well 0xB5EA0101, a static's stair over the cell's ramp polygon (ClimbHole's second descent).
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(0x7F900110u, 107.5f, 147.5f, 144f, 0x7F900112u, 100.8f, 154f, 147.2f, 0x7F900104u)]
    [InlineData(0xB5EA0104u, 131.9f, 52f, 40f, 0xB5EA0102u, 131.879f, 67.007f, 34.8f, 0xB5EA0101u)]
    public void A_room_behind_a_stair_the_polygons_miss_is_planned_and_walked(uint fromCell, float fx, float fy, float fz, uint toCell, float tx, float ty, float tz, uint stairCell)
    {
        var graph = new RoomGraph(Cells(fromCell), RoomGraph.BuildingDoorwayLean);
        var plan = graph.Plan(fromCell, new Vector3(fx, fy, fz), toCell, new Vector3(tx, ty, tz));
        Assert.NotNull(plan);
        output.WriteLine(string.Join(" ", plan.Cells.Select(c => $"0x{c:X8}")));
        Assert.Contains(stairCell, plan.Cells);
        Assert.DoesNotContain(0x7F900119u, plan.Cells);

        Arrived(Rig().Walk(new OfflineWalkRequest("room", At(fromCell, fx, fy, fz), NavGoal.ToPoint(new NavPoint(toCell & 0xFFFF0000u, new Vector3(tx, ty, tz)), toCell), 120)
        {
            PathSource = _ => new RoomPathSource(graph),
        }));
    }

    /// <summary>7413's drop on the Aerlinthe landing's deck (0xBAE8001D, 2 m over the land, no door's lane): the walk goes down the deck's north ramp (NavTile.DescentFrom), not start-blocked.</summary>
    [RequiresDatsFact]
    public void A_start_on_a_deck_walks_down_its_shell() =>
        Arrived(Rig().Walk(new OfflineWalkRequest("deck", At(0xBAE8001D, 84f, 105f, 26f), NavGoal.ToPoint(new NavPoint(0xBAE80000, new Vector3(78.5f, 99.5f, 24f))), 120)));

    /// <summary>
    /// The Aerlinthe Reservoir's drop 0x02EE03D2 (80, -110, 6) is in the air: the body falls 24 m onto the floor before the walk plans (OfflineWalkRig), and the Lower Reservoir Portal's room 0x02EE0101 stays refused by name,
    /// since it joins the rest only by a 6 m drop from it into 0x02EE0103, which no walk climbs.
    /// </summary>
    [RequiresDatsFact]
    public void The_lower_reservoir_portal_room_is_refused_by_name_after_the_fall_from_the_drop()
    {
        var walk = Rig().Walk(new OfflineWalkRequest("lower", At(0x02EE03D2, 80f, -110f, 6f), NavGoal.ToPoint(new NavPoint(0x02EE0000, new Vector3(170f, -130f, -76.63f)), 0x02EE0101), 60)
        {
            PathSource = m => new JourneyLegPlanner(Dats).SourceFor(0x02EE03D2, 0x02EE0101, m),
        });
        output.WriteLine($"{walk.State}: {walk.Reason}");
        Assert.Equal(0x02EE03D2u, walk.EndCellId);
        Assert.Contains("indoor-start-unreachable:0x02EE03D2", walk.Reason, StringComparison.Ordinal);
    }
}
