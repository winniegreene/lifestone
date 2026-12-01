using System.Numerics;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Data.Animation;
using Lifestone.Data.Physics.Geometry;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Tests;
using Lifestone.Data.World.Cells;
using Xunit;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Grounds.Maps;

/// <summary>
/// The Empyrean Facility's arrivals (docs/dungeon-maps.md, "Empty maps"). Portals 42711 (Upper Level) and 42713 (Middle Level) put a player at (50, 0, 23.5124) in 0x890402C4 and (50, 0, 11.5124) in 0x890401D0
/// (read-only SELECTs of ace_world, weenie_properties_position type 2). Both cells are 10 m boxes in one shaft, with no floor polygons and only flat portals. Skipped without the dats.
/// </summary>
public sealed class EmpyreanFacilityDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private static readonly Dictionary<uint, IReadOnlyList<Vector3>> Arrivals = new()
    {
        [0x890402C4] = [new(50f, 0f, 23.5124f)],
        [0x890401D0] = [new(50f, 0f, 11.5124f)],
    };

    /// <summary>A body placed at either arrival rests in the arrival's own cell, which the room graph leaves by no way: the map reaches that one cell, and its note says why.</summary>
    [RequiresDatsTheory]
    [InlineData(0x890402C4u, "0x89040241 flat-portal, 0x89040335 flat-portal")]
    [InlineData(0x890401D0u, "0x8904014D flat-portal, 0x89040241 flat-portal")]
    public void An_arrival_on_a_box_of_flat_portals_reaches_no_room_and_says_why(uint arrival, string portals)
    {
        var geometry = new PhysicsGeometryLibrary(fixture.Dats);
        var structures = new CellStructureLibrary(fixture.Dats);
        var collision = new LandblockCollisionBuilder(fixture.Dats, geometry, structures);
        var host = new DatSpotWorld(fixture.Dats, geometry, new DatAnimationSource(fixture.Dats), structures, coord => collision.Build(coord), DatSpotWorld.PlayerBody(fixture.Dats, geometry)!.Value, DatSpotWorld.WidestBolt(fixture.Dats, geometry)!.Value)
        {
            ArrivalPoints = Arrivals,
        };
        var graph = host.GraphOf(0x8904);
        var drops = host.DropsOf(0x8904);
        Assert.Empty(drops(arrival));
        Assert.Equal([arrival], DungeonMapBuilder.Reached(graph, arrival, drops));
        var note = DungeonMapBuilder.EmptyPartNote(graph, arrival, drops);
        output.WriteLine(note);
        Assert.StartsWith("TODO(maps-empty-dungeon)", note, StringComparison.Ordinal);
        Assert.Contains("0 floor polygons of its own", note, StringComparison.Ordinal);
        Assert.Contains($"its portals {portals};", note, StringComparison.Ordinal);
        Assert.Contains("no arrival way leaves it", note, StringComparison.Ordinal);
    }
}
