using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Data.Terrain;
using Lifestone.Data.Tests;
using Lifestone.Data.World.Cells;
using Xunit;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Grounds.Maps;

/// <summary>
/// A dungeon map's layout on the dats (M7 head start, docs/dungeon-maps.md): the Black Spawn Den (Aluvian) from its arrival at the room graph's building lean holds the rooms its profile's draft counts, in the same
/// storeys, and every way joins two of its rooms. Skipped without the dats.
/// </summary>
public sealed class DungeonMapLayoutDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    /// <summary>The den's arrival: the den portal 7242's destination (black-spawn-den-aluvian.json, arrival).</summary>
    private const uint DenArrival = 0x01050375;

    [RequiresDatsFact]
    public void The_den_holds_the_rooms_and_storeys_its_draft_counts()
    {
        var all = LandblockCellSet.Load(new CellStructureLibrary(fixture.Dats), new LandblockCoord(0x01, 0x05));
        var graph = new RoomGraph(all, RoomGraph.BuildingDoorwayLean);

        var layout = DungeonMapBuilder.Layout(graph, DenArrival);

        var kinds = string.Join(", ", layout.Ways.GroupBy(w => w.Kind).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key} {g.Count()}"));
        var causes = string.Join(", ", layout.Closed.GroupBy(c => c.Cause).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key} {g.Count()}"));
        output.WriteLine($"rooms {layout.Rooms.Count}; ways {layout.Ways.Count} ({kinds}); closed {layout.Closed.Count} ({causes}); storeys {string.Join(", ", layout.Storeys.Select(s => $"{s.Name} {s.Rooms}"))}");

        // black-spawn-den-aluvian.json, storeys (GroundDraft.Cells at lean 0.3): 567 walkable cells in six bands, highest first; the world walk's rooms run joins the same 567 (lr39, 0105, groups_by_map[0]).
        Assert.Equal(567, layout.Rooms.Count);
        Assert.Equal(["z 0 161", "z -6 96", "z -12 25", "z -18 149", "z -24 117", "z -30 19"], layout.Storeys.Select(s => $"{s.Name} {s.Rooms}"));

        var rooms = layout.Rooms.Select(r => r.Cell).ToHashSet();
        Assert.All(layout.Ways, w => Assert.True(w.From >> 16 == 0x0105 && w.To >> 16 == 0x0105, $"way 0x{w.From:X8} > 0x{w.To:X8}")); // rooms, or the floorless cells a way passes through
        Assert.All(layout.Rooms, r => Assert.NotEmpty(r.Floors));

        // Every room the arrival reaches is reached again over the map's own ways (the map is joined as the graph walks it).
        var reached = new HashSet<uint> { DenArrival };
        var queue = new Queue<uint>([DenArrival]);
        var next = layout.Ways.ToLookup(w => w.From, w => w.To);
        while (queue.Count > 0)
        {
            foreach (var to in next[queue.Dequeue()])
            {
                if (reached.Add(to))
                {
                    queue.Enqueue(to);
                }
            }
        }

        Assert.Empty(rooms.Except(reached));
    }
}
