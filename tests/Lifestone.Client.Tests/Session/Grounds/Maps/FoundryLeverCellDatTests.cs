using System.Numerics;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Data.Animation;
using Lifestone.Data.Physics.Geometry;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Tests;
using Lifestone.Data.World.Cells;
using Xunit;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Grounds.Maps;

/// <summary>
/// Tenkarrdun Foundry's levers 0x701160F4 and 0x701160F5 (weenie 2609, rows of ace_world.landblock_instance: cell 0x011601E0 at (72, -48.045, -60) and (68, -48.045, -60)) on the dats (docs/dungeon-maps.md, "Levers"). Their cell
/// is the top piece of the hall 0x011601E2's room shape: it holds the floor polygons of the walkway at z -60 and joins the walkway's cells only by flat portals, so the room graph walks nothing into it. A body on that floor is in
/// 0x01160244, a walkway cell the arrival reaches. Skipped without the dats (and the SQL for the map).
/// </summary>
public sealed class FoundryLeverCellDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private const uint LeverCell = 0x011601E0;
    private const uint Walkway = 0x01160244;
    private static readonly Vector3[] Levers = [new(72f, -48.045f, -60f), new(68f, -48.045f, -60f)];

    private DatSpotWorld Host()
    {
        var geometry = new PhysicsGeometryLibrary(fixture.Dats);
        var structures = new CellStructureLibrary(fixture.Dats);
        var collision = new LandblockCollisionBuilder(fixture.Dats, geometry, structures);
        return new DatSpotWorld(fixture.Dats, geometry, new DatAnimationSource(fixture.Dats), structures, coord => collision.Build(coord), DatSpotWorld.PlayerBody(fixture.Dats, geometry)!.Value, DatSpotWorld.WidestBolt(fixture.Dats, geometry)!.Value)
        {
            ArrivalPoints = new Dictionary<uint, IReadOnlyList<Vector3>> { [0x0116042F] = [new(71.28f, -114f, -5.995f)] }, // Tenkarrdun Foundry Portal 7488 (ArrivalAndStepDatTests)
        };
    }

    /// <summary>The lever's cell holds the walkway's floor and is joined by flat portals only; a body at each lever stands in 0x01160244 at its height, the arrival reaches that cell, and the map's rule puts the lever there.</summary>
    [RequiresDatsFact]
    public void The_Foundrys_levers_stand_on_a_walkway_the_arrival_reaches()
    {
        var host = Host();
        var graph = host.GraphOf(0x0116);
        var cell = EnvCellData.Read(fixture.Dats, LeverCell)!;
        output.WriteLine($"0x{LeverCell:X8}: portals {string.Join(", ", cell.Portals.Select(p => $"0x{p.OtherCellId:X8} ({graph.ClosedCause(cell, p)})"))}");
        Assert.Equal(-60f, graph.RoomFloorUnder(LeverCell, Levers[0] + new Vector3(0f, 0f, 0.5f))!.Value, 2);
        Assert.Equal([0x01160242u, Walkway], cell.Portals.Select(p => p.OtherCellId).Order());
        Assert.All(cell.Portals, p => Assert.Equal("flat-portal", graph.ClosedCause(cell, p)));
        Assert.Empty(graph.Edges(LeverCell));

        var reached = DungeonMapBuilder.Reached(graph, 0x0116042F, host.DropsOf(0x0116));
        Assert.DoesNotContain(LeverCell, reached);
        Assert.Contains(Walkway, reached);
        var bodyCell = host.BodyCellOf(0x0116);
        foreach (var lever in Levers)
        {
            Assert.Equal(Walkway, bodyCell(LeverCell, lever)); // BodyCellOf keeps only a body that stays within the step-up of the point
            Assert.Equal(Walkway, DungeonMapBuilder.StandsInOf(graph, reached, LeverCell, lever, bodyCell));
        }

        // ACE's use check from the walkway's floor at -60 (the route's measure): within the lever's UseRadius 2.5 m (PropertyFloat 54 of weenie 2609); from the hall's floor at -66 it is past it.
        var human = Lifestone.Data.Physics.Objects.PhysicsSetup.Load(fixture.Dats, Lifestone.Client.Movement.OfflineWalker.HumanSetupId)!;
        var leverSetup = Lifestone.Data.Physics.Objects.PhysicsSetup.Load(fixture.Dats, 0x0200031F)!; // weenie 2609's Setup (weenie_properties_d_i_d type 1)
        var onWalkway = SpotRanking.UnderDistance(-60f, Levers[0], (float)human.Radius, (float)human.Height, (float)leverSetup.Radius);
        var fromHall = SpotRanking.UnderDistance(-66f, Levers[0], (float)human.Radius, (float)human.Height, (float)leverSetup.Radius);
        output.WriteLine($"use distance from the walkway {onWalkway:0.00} m, from the hall {fromHall:0.00} m");
        Assert.True(onWalkway <= 2.5f, $"{onWalkway}");
        Assert.True(fromHall > 2.5f, $"{fromHall}");
    }

    /// <summary>The Foundry's map, built as the maps verb builds it, holds both levers with the walkway as the cell she stands in to pull them.</summary>
    [RequiresPinnedWorldSqlFact]
    public void The_Foundrys_map_holds_its_levers_on_the_walkway()
    {
        if (new MapWorldFixture().World is not { } world)
        {
            return;
        }

        var host = Host();
        var graph = host.GraphOf(0x0116);
        var portals = world.Portals.Where(p => !DungeonSplit.IsRoom(p.Destination) || p.Destination >> 16 == 0x0116).ToArray();
        var plan = Assert.Single(DungeonSplit.Split(portals, c => DungeonMapBuilder.Reached(graph, c, host.DropsOf(0x0116))), p => p.Holds(0x0116042F));
        var map = DungeonMapBuilder.Build(plan, host.GraphOf, world.Draft, world.Source, objectsOf: world.ObjectsIn, dropsOf: host.DropsOf, bodyCellOf: host.BodyCellOf, platesOf: host.PlatesOf);
        foreach (var guid in new uint[] { 0x701160F4, 0x701160F5 })
        {
            var lever = Assert.Single(map.Objects!, o => o.Guid == guid);
            Assert.Equal(("lever", LeverCell, (uint?)Walkway), (lever.Kind, lever.Cell, lever.StandsIn));
        }
    }
}
