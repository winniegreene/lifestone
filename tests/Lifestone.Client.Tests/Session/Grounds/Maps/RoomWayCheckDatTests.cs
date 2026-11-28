using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Data.Physics.Geometry;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;
using Lifestone.Data.Tests;
using Lifestone.Data.World.Cells;
using Xunit;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Grounds.Maps;

/// <summary>
/// A way of the room graph walked by a body (docs/dungeon-maps.md, "A way is confirmed by a body"), on dungeons whose answer is known another way. The Colossus Foundry's doorway between 0x54570197 and 0x54570198 is
/// a wall in the collision: a body run at it stopped at five places across the opening (docs/session.md section 217.7). The nine dungeons of the hand profiles are walked live by the hunting bot. Skipped without the dats.
/// </summary>
public sealed class RoomWayCheckDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private (RoomGraph Graph, OfflineWalker Walker) Of(byte x, byte y)
    {
        var geometry = new PhysicsGeometryLibrary(fixture.Dats);
        var structures = new CellStructureLibrary(fixture.Dats);
        var coord = new LandblockCoord(x, y);
        var world = new PhysicsWorld();
        world.Attach(new LandblockCollisionBuilder(fixture.Dats, geometry, structures).Build(coord));
        var walker = OfflineWalker.Create(fixture.Dats, world, NullLogSink.Instance, new OfflinePlayerWeenie(), geometry);
        world.UseTime(0.0);
        return (new RoomGraph(LandblockCellSet.Load(structures, coord), RoomGraph.BuildingDoorwayLean), walker);
    }

    /// <summary>Every way of the landblock the check walks, with its answer.</summary>
    private List<(RoomEdge Edge, RoomWayAnswer Answer)> Answers(byte x, byte y)
    {
        var (graph, walker) = Of(x, y);
        var answers = new List<(RoomEdge, RoomWayAnswer)>();
        foreach (var cell in graph.Cells.Ids)
        {
            foreach (var edge in graph.Edges(cell).Where(e => RoomWayCheck.Checks(e.Kind)))
            {
                answers.Add((edge, RoomWayCheck.Walk(walker, edge, out _)));
            }
        }

        output.WriteLine($"landblock 0x{x:X2}{y:X2}: {answers.Count} ways, {string.Join(", ", answers.GroupBy(a => a.Item2).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}"))}");
        return answers;
    }

    /// <summary>The ways the body is stopped on both ways, or on a way with no way back: the ones a map closes (<see cref="DungeonMapBuilder.Layout"/>).</summary>
    private (uint From, uint To)[] Closed(byte x, byte y)
    {
        var answers = Answers(x, y);
        var joined = answers.Select(a => (a.Edge.FromCell, a.Edge.ToCell)).ToHashSet();
        var stopped = answers.Where(a => a.Answer == RoomWayAnswer.Blocked).Select(a => (a.Edge.FromCell, a.Edge.ToCell)).ToHashSet();
        return [.. stopped.Where(s => stopped.Contains((s.ToCell, s.FromCell)) || !joined.Contains((s.ToCell, s.FromCell))).Order()];
    }

    [RequiresDatsFact]
    public void The_Foundrys_walled_doorway_is_closed_both_ways_and_nothing_else_of_it_is() =>
        Assert.Equal([(0x54570197u, 0x54570198u), (0x54570198u, 0x54570197u)], Closed(0x54, 0x57));

    [RequiresDatsTheory]
    [InlineData(0x01, 0x05)] // the Black Spawn Den: its ramps and stairs
    [InlineData(0x01, 0x63)] // the Holtburg Redoubt
    [InlineData(0x01, 0x9A)] // Crater Caves
    [InlineData(0x57, 0x48)] // the Tusker Burrow
    [InlineData(0x59, 0x48)] // the Tusker Armory
    [InlineData(0x5A, 0x48)] // the Tusker Barracks
    [InlineData(0x5B, 0x48)] // the Tusker Holding
    [InlineData(0x5B, 0x4A)] // the Tusker Quarters
    [InlineData(0x5C, 0x45)] // the Tusker Abode
    public void No_way_of_a_dungeon_the_bot_hunts_is_closed(byte x, byte y) => Assert.Empty(Closed(x, y));

    /// <summary>The map leaves the blocked doorway out of its ways and names it closed by the collision; its rooms stay.</summary>
    [RequiresDatsFact]
    public void A_blocked_way_is_left_out_of_the_layout_and_listed_closed()
    {
        var (graph, walker) = Of(0x54, 0x57);
        var with = DungeonMapBuilder.Layout(graph, 0x54570197, walks: edge => RoomWayCheck.Walk(walker, edge, out _));
        var without = DungeonMapBuilder.Layout(graph, 0x54570197);
        Assert.Contains(without.Ways, w => w.From == 0x54570197 && w.To == 0x54570198);
        Assert.DoesNotContain(with.Ways, w => (w.From == 0x54570197 && w.To == 0x54570198) || (w.From == 0x54570198 && w.To == 0x54570197));
        Assert.Equal(2, with.Closed.Count(c => c.Cause == RoomWayCheck.Cause));
        Assert.Equal(without.Ways.Count - 2, with.Ways.Count);
    }
}
