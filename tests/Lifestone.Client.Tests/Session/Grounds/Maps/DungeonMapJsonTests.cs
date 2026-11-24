using System.Numerics;
using Lifestone.Client.Session.Grounds.Maps;
using Xunit;

namespace Lifestone.Client.Tests.Session.Grounds.Maps;

/// <summary>The dungeon map's file format (M7 head start, docs/dungeon-maps.md): a map written and read back is the same map, and a file of another version is refused by name.</summary>
public sealed class DungeonMapJsonTests
{
    private static DungeonMap Sample(int version = DungeonMapJson.Version) => new(
        new DungeonMapHeader("sample-0105", "Sample Portal", version, 0x0105, 0x01050375, new Vector3(100f, -210f, 0f), 0.3f, "world.sql.zip", new MapRankedFor("Someone", 40, "fight-sim spots")),
        [new MapSpot(1, 0, 0x01050375, new Vector3(100f, -205f, 0f), [0], [], true, 1234.5, "sees 1 slot, wakes none")],
        [new MapPart(0x0105, 0x01050375, 1)],
        [new MapStorey("z 0", 0f, 1)],
        [new MapRoom(0x01050375, "z 0", 25f, new Vector3(100f, -210f, 0f), new Vector3(100.3f, -210f, 0.05f), [[new Vector3(95f, -215f, 0f), new Vector3(105f, -215f, 0f), new Vector3(105f, -205f, 0f)]], [0x01050376u], false)],
        [new MapWay("doorway", 0x01050375, 0x01050376, null, new Vector3(100f, -200.5f, 0f), [], 0.5f, 2.25f)],
        [new MapClosed(0x01050375, 0x01050377, "too-small", null)],
        [new MapPortal(0x7A105000, 7242, "Sample Portal", 0xA9B40021, new Vector3(1f, 2f, 3f), 0x01050375, new Vector3(100f, -210f, 0f), 10, null, null)],
        [],
        [],
        [new MapGenerator(0x70105001, 1154, 0x01050376, new Vector3(100f, -195f, 0f), 30.0, null)],
        [new MapSlot(0, 0x70105001, 1580, "Tusker Slave", 30, 0x01050376, new Vector3(100f, -195f, 0f), Scattered: false)],
        [new MapCandidate(0, 0x01050375, new Vector3(100f, -205f, 0f), [new MapLine(0, 10f, true)], [], [2.25f], [5f, 5f, 5f, 5f, 5f, 5f, 5f, 5f], 5f, 5f)],
        ["TODO(sample): nothing"]);

    [Fact]
    public void A_map_written_and_read_back_is_the_same_map()
    {
        var map = Sample();
        var json = DungeonMapJson.ToJson(map);
        var back = DungeonMapJson.FromJson(json);

        Assert.Equal(json, DungeonMapJson.ToJson(back));
        Assert.Equal(map.Header, back.Header);
        Assert.Equal(new Vector3(100.3f, -210f, 0.05f), back.Rooms[0].Stand);
        Assert.Null(back.Ways[0].Approach);
        Assert.Contains("\"arrival_point\":[100,-210,0]", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"approach\"", json, StringComparison.Ordinal); // null members are left out
    }

    [Fact]
    public void A_file_of_another_version_is_refused_by_name()
    {
        var json = DungeonMapJson.ToJson(Sample(DungeonMapJson.Version + 1));
        var error = Assert.Throws<InvalidDataException>(() => DungeonMapJson.FromJson(json));
        Assert.Contains("TODO(maps-version)", error.Message, StringComparison.Ordinal);
        Assert.Contains("sample-0105", error.Message, StringComparison.Ordinal);
    }
}
