using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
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
/// Where a portal's arrival puts a body, and the steps out of cells the room graph does not walk (docs/dungeon-maps.md, "Arrivals" and "Drops"), on the Lady Aerfalle quest's dungeons. The portals' rows are
/// read-only SELECTs of ace_world (weenie_properties_position type 2 of 7488 Tenkarrdun Foundry Portal and 7508 Aerlinthe Lower Reservoir Portal, 7289 Aerlinthe Reservoir Portal). Skipped without the dats.
/// </summary>
public sealed class ArrivalAndStepDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private static readonly Dictionary<uint, IReadOnlyList<Vector3>> Arrivals = new()
    {
        [0x0116042F] = [new(71.28f, -114f, -5.995f)], // Tenkarrdun Foundry Portal 7488
        [0x02ED01B5] = [new(70f, -30f, -72f)], // Aerlinthe Lower Reservoir Portal 7508
        [0x02EE03D2] = [new(80f, -110f, 6f)], // Aerlinthe Reservoir Portal 7289
    };

    private DatSpotWorld Host()
    {
        var geometry = new PhysicsGeometryLibrary(fixture.Dats);
        var structures = new CellStructureLibrary(fixture.Dats);
        var collision = new LandblockCollisionBuilder(fixture.Dats, geometry, structures);
        return new DatSpotWorld(fixture.Dats, geometry, new DatAnimationSource(fixture.Dats), structures, coord => collision.Build(coord), DatSpotWorld.PlayerBody(fixture.Dats, geometry)!.Value, DatSpotWorld.WidestBolt(fixture.Dats, geometry)!.Value)
        {
            ArrivalPoints = Arrivals,
        };
    }

    private static HashSet<uint> Reached(DatSpotWorld host, uint from) => DungeonMapBuilder.Reached(host.GraphOf((ushort)(from >> 16)), from, host.DropsOf((ushort)(from >> 16)));

    /// <summary>
    /// The Foundry's row names a cell of no floor; the body stands in the cell its point lies in, and the dungeon past it is reached: the Sluice Gate Bar's room and two exits, and the Smithing Golem's generator room past the trap
    /// corridor's gap by its leap.
    /// </summary>
    [RequiresDatsFact]
    public void The_Foundrys_arrival_stands_her_in_the_cell_its_point_lies_in()
    {
        var host = Host();
        var arrival = Assert.Single(host.DropsOf(0x0116)(0x0116042F), w => w.Kind == "arrival");
        Assert.Equal(0x01160433u, arrival.To);
        Assert.Null(arrival.DropMetres);
        var reached = Reached(host, 0x0116042F);
        output.WriteLine($"reached {reached.Count}");
        Assert.Contains(0x011601DAu, reached); // the Sluice Gate Bar 7412
        Assert.Contains(0x011602B7u, reached); // Tenkarrdun Foundry Exit 7478
        Assert.Contains(0x01160367u, reached); // Subterranean Cavern Exit 6633
        Assert.Contains(0x01160158u, reached); // the Forge Golem Gen 7366, past the trap corridor's gap: the leap 0x0116018E to 0x0116018F
    }

    /// <summary>The Lower Reservoir's arrival cell is a chute with no floor: the body falls 12 m into 0x02ED01B0, and the Repair Golem's generator room is reached from there.</summary>
    [RequiresDatsFact]
    public void The_Lower_Reservoirs_arrival_falls_through_its_chute()
    {
        var host = Host();
        var arrival = Assert.Single(host.DropsOf(0x02ED)(0x02ED01B5), w => w.Kind == "arrival");
        Assert.Equal(0x02ED01B0u, arrival.To);
        Assert.Equal(12f, arrival.DropMetres!.Value, 1);
        Assert.Contains(0x02ED0105u, Reached(host, 0x02ED01B5)); // the Sluice Golem Gen 7368
    }

    /// <summary>The Reservoir's portal room 0x02EE0101 is entered from the 0.5 m doorway cell 0x02EE0103 by a 6 m drop, which a step from 0.7 m inside missed: the room is reached from the arrival.</summary>
    [RequiresDatsFact]
    public void A_doorway_cell_thinner_than_the_step_is_stepped_off_from_nearer()
    {
        var host = Host();
        var drop = Assert.Single(host.DropsOf(0x02EE)(0x02EE0103), w => w.To == 0x02EE0101u);
        Assert.Equal(6f, drop.DropMetres!.Value, 0);
        Assert.Contains(0x02EE0101u, Reached(host, 0x02EE03D2));
    }

    /// <summary>The Foundry's trap corridor at z -66 has no floor polygons of its own: a body settles on its ground back from the doorway and, stepping on, falls about 6 m into the hall below.</summary>
    [RequiresDatsFact]
    public void A_floorless_cell_is_stepped_off_from_where_a_body_stands_in_it()
    {
        var drop = Assert.Single(Host().DropsOf(0x0116)(0x0116018E), w => w.To == 0x0116012Au);
        Assert.Equal("drop", drop.Kind);
        Assert.InRange(drop.DropMetres!.Value, 5.5f, 6.5f);
    }

    /// <summary>The trap corridor's gap (a body stands in 0x0116018E to y -70.5 and in 0x0116018F from y -79.5) is a leap: the pilot's running jump off the brink by the plate body lands in 0x0116018F at the corridor's height.</summary>
    [RequiresDatsFact]
    public void The_Foundrys_trap_corridor_is_a_leap()
    {
        var leap = Assert.Single(Host().DropsOf(0x0116)(0x0116018E), w => w.Kind == "leap");
        Assert.Equal(0x0116018Fu, leap.To);
        Assert.InRange(leap.Push.Z, -66.6f, -65.4f);
        Assert.True(leap.NeedMetres > 9f, $"need {leap.NeedMetres}");
    }
}
