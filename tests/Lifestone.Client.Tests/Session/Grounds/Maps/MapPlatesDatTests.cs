using Lifestone.Client.Movement;
using Lifestone.Client.Movement.Routes;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Data.Animation;
using Lifestone.Data.Motion;
using Lifestone.Data.Physics.Geometry;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Tests;
using Lifestone.Data.World.Cells;
using Xunit;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Grounds.Maps;

/// <summary>
/// The maps' pressure plates (M7 head start, docs/dungeon-maps.md) against the live walls of the Tusker Holding (HoldingPlatesTests, HoldingPlateJumpDatTests): the maps read a plate's shape with the live walls' own reader
/// (<c>PlateKeepOff.ShapeOf</c>: the Setup's physics BSP when it has one, as ACE collides, else its spheres), at the plate's scale; the converter's room graph, given those plates at the plate body (Run 103, Jump 178), finds every standing
/// jump the fight's graph of the profile finds; and the Holding's map, built as the maps verb builds it, holds them as ways. Skipped without the dats (and the SQL for the last).
/// </summary>
public sealed class MapPlatesDatTests(DatSetFixture dats, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private static readonly HuntingGround Holding = GroundCatalog.Get("tusker-holding");

    private DatSpotWorld Host()
    {
        var geometry = new PhysicsGeometryLibrary(dats.Dats);
        var structures = new CellStructureLibrary(dats.Dats);
        var collision = new LandblockCollisionBuilder(dats.Dats, geometry, structures);
        return new DatSpotWorld(dats.Dats, geometry, new DatAnimationSource(dats.Dats), structures, coord => collision.Build(coord), DatSpotWorld.PlayerBody(dats.Dats, geometry)!.Value, DatSpotWorld.WidestBolt(dats.Dats, geometry)!.Value);
    }

    /// <summary>The Holding's plates as the map reads them (Setup 0x02000450 at its scale) are the live walls' plates, shape and top; a plate at 1.75 times the scale reaches 1.75 times as far.</summary>
    [RequiresDatsFact]
    public void The_maps_read_a_plates_shape_as_the_live_walls_do()
    {
        var live = Holding.KeptPlatesOf(dats.Dats);
        var host = Host();
        var read = host.PlatesOf([.. live.Select((p, i) => new MapObject("plate", (uint)i, 22719, p.Name, p.Cell, p.Point, [], 0x02000450, 1f))]);
        output.WriteLine($"live: shape {live[0].ShapeMetres:0.000} m, top {live[0].TopMetres:0.000} m; the map's: shape {read[0].ShapeMetres:0.000} m, top {read[0].TopMetres:0.000} m");
        Assert.Equal(live.Count, read.Count);
        Assert.All(read.Zip(live), p => Assert.Equal((p.Second.ShapeMetres, p.Second.TopMetres), (p.First.ShapeMetres, p.First.TopMetres)));
        var big = Assert.Single(host.PlatesOf([new MapObject("plate", 1, 22719, "big", live[0].Cell, live[0].Point, [], 0x02000450, 1.75f)]));
        Assert.Equal(live[0].ShapeMetres * 1.75f, big.ShapeMetres, 3);
        Assert.Equal(host.FootprintOf(0x02000450, 1f)!.Value, live[0].ShapeMetres, 3); // the spots keep clear of the shape ACE collides with, too
    }

    /// <summary>The converter's room graph of the Holding's landblock, given the plates as the map reads them at the plate body, finds every standing jump over them the fight's graph of the profile finds.</summary>
    [RequiresDatsFact]
    public void The_maps_graph_finds_the_Holdings_plate_jumps_as_the_fights_graph_does()
    {
        var structures = new CellStructureLibrary(dats.Dats);
        var host = Host();
        var body = new OfflinePlayerWeenie(DungeonMapBuilder.PlateBodyRunSkill, DungeonMapBuilder.PlateBodyJumpSkill);
        Assert.True(body.TryGetRunRate(out var rate));
        var live = Holding.KeptPlatesOf(dats.Dats);
        var fights = GroundRooms.GraphOf(LandblockCellSet.Load(structures, GroundRooms.CoordOf(Holding)), Holding);
        var maps = host.GraphOf(0x5B48);
        maps.PlateList = host.PlatesOf([.. live.Select((p, i) => new MapObject("plate", (uint)i, 22719, p.Name, p.Cell, p.Point, [], 0x02000450, 1f))]);
        foreach (var graph in new[] { fights, maps })
        {
            graph.PlateSpeedMetresPerSecond = MotionInterpreter.RunAnimSpeed * rate;
            graph.JumpReachMetres = JumpReach.FlightMetres(body);
        }

        var want = fights.AllPlateJumps().Select(j => j.Name).ToHashSet(StringComparer.Ordinal);
        var got = maps.AllPlateJumps().Select(j => j.Name).ToHashSet(StringComparer.Ordinal);
        output.WriteLine($"the fight's graph: {want.Count} jumps; the map's: {got.Count}");
        foreach (var name in want.Except(got))
        {
            output.WriteLine($"  only the fight's: {name}");
        }

        Assert.NotEmpty(want);
        Assert.Superset(want, got);
    }

    /// <summary>The Tusker Holding's map, built as the maps verb builds it, reads its plates' Setup from the world SQL (0x02000450, the live walls' shape) and holds the standing jumps over them as ways (<c>plate-jump</c>). Skipped without the dats or the SQL.</summary>
    [RequiresPinnedWorldSqlFact]
    public void The_Holdings_map_holds_its_plate_jumps_as_ways()
    {
        if (new MapWorldFixture().World is not { } world)
        {
            return;
        }

        var host = Host();
        var graph = host.GraphOf(0x5B48);
        var portals = world.Portals.Where(p => !DungeonSplit.IsRoom(p.Destination) || p.Destination >> 16 == 0x5B48).ToArray();
        var plan = Assert.Single(DungeonSplit.Split(portals, cell => DungeonMapBuilder.Reached(graph, cell, host.DropsOf(0x5B48))), p => p.Holds(Holding.Arrival.Cell));
        var map = DungeonMapBuilder.Build(plan, host.GraphOf, world.Draft, world.Source, objectsOf: world.ObjectsIn, dropsOf: host.DropsOf, bodyCellOf: host.BodyCellOf, platesOf: host.PlatesOf);
        foreach (var note in map.Notes.Where(n => n.StartsWith("plates:", StringComparison.Ordinal)))
        {
            output.WriteLine(note);
        }

        var plates = (map.Objects ?? []).Where(o => o.Kind == "plate").ToArray();
        Assert.Equal(18, plates.Length);
        Assert.All(plates, o => Assert.Equal(0x02000450u, o.Setup));
        var jumps = map.Ways.Where(w => w.Kind == "plate-jump").ToArray();
        output.WriteLine($"plate jumps {jumps.Length}: {string.Join(", ", jumps.Select(j => $"0x{j.From:X8}>0x{j.To:X8} ({j.NeedMetres:0.00} m)"))}");
        Assert.NotEmpty(jumps);
    }
}
