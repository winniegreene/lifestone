using System.Numerics;
using System.Xml.Linq;
using Lifestone.Client.Session.Grounds.Maps;
using Xunit;

namespace Lifestone.Client.Tests.Session.Grounds.Maps;

/// <summary>
/// The dungeon map's picture (M7 head start, docs/dungeon-maps.md), on a made-up two-storey dungeon: well-formed SVG, a panel a storey, the way between storeys lettered in both, every generator's spawns labelled (on the
/// map, or numbered into the legend), the way in and out, the doors and plates, and the best spots numbered with spot 1's lines drawn.
/// </summary>
public sealed class DungeonMapPictureTests
{
    private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";

    private static IReadOnlyList<Vector3> Square(float x, float y, float z, float side) =>
        [new(x, y, z), new(x + side, y, z), new(x + side, y + side, z), new(x, y + side, z)];

    private static DungeonMap Map() => new(
        new DungeonMapHeader("test-0105", "Test Den", DungeonMapJson.Version, 0x0105, 0x01050100, new Vector3(5, 5, 0), 0.3f, null, new MapRankedFor("Someone", 80, "a test")),
        [new MapSpot(1, 0, 0x01050100, new Vector3(8, 8, 0), [0, 1], [2], true, 123456, "hits 2"), new MapSpot(2, 1, 0x01050101, new Vector3(25, 8, 0), [0], [], true, 1000, "hits 1")],
        [new MapPart(0x0105, 0x01050100, 3)],
        [new MapStorey("z 0", 0, 2), new MapStorey("z -6", -6, 1)],
        [
            new MapRoom(0x01050100, "z 0", 400, new Vector3(10, 10, 0), null, [Square(0, 0, 0, 20)], [0x01050101], false),
            new MapRoom(0x01050101, "z 0", 400, new Vector3(30, 10, 0), null, [Square(20, 0, 0, 20)], [0x01050100], false),
            new MapRoom(0x01050102, "z -6", 400, new Vector3(10, 10, -6), null, [Square(0, 0, -6, 20)], [], false),
        ],
        [
            new MapWay("doorway", 0x01050100, 0x01050101, new Vector3(19, 10, 0), new Vector3(20.5f, 10, 0), [], 1.5f, 2.2f),
            new MapWay("stair", 0x01050100, 0x01050102, new Vector3(2, 2, 0), new Vector3(2, 3, -6), [], 7f, null),
            new MapWay("jump", 0x01050100, 0x01050101, new Vector3(14, 18, 0), new Vector3(26, 18, 0), [], 12f, null, NeedMetres: 10.75f),
            new MapWay("drop", 0x01050101, 0x01050102, new Vector3(36, 4, 0), new Vector3(16, 4, -6), [], 1f, null, DropMetres: 6f),
        ],
        [],
        [new MapPortal(1, 7242, "Test Portal", 0xA9B40021, Vector3.Zero, 0x01050100, new Vector3(5, 5, 0), 20, null, null)],
        [new MapPortal(2, 7243, "Surface Portal", 0x01050101, new Vector3(35, 15, 0), 0xA9B40021, Vector3.Zero, null, null, null)],
        [],
        [new MapGenerator(0x70001000, 1, 0x01050100, new Vector3(10, 10, 0), 300, 60), new MapGenerator(0x70001001, 1, 0x01050102, new Vector3(10, 10, -6), null, 0)],
        [
            new MapSlot(0, 0x70001000, 1628, "Tusker Slave", 80, 0x01050100, new Vector3(12, 14, 0), false),
            new MapSlot(1, 0x70001000, 1628, "Tusker Slave", 80, 0x01050101, new Vector3(30, 14, 0), false),
            new MapSlot(2, 0x70001000, 1629, "Tusker Guard", 80, 0x01050100, new Vector3(4, 15, 0), false),
            new MapSlot(3, 0x70001001, 23, "Virindi Servant", 40, 0x01050102, new Vector3(10, 10, -6), true),
            new MapSlot(4, 0x70001000, 1628, "Tusker Slave", 80, 0x01050199, new Vector3(31, 6, 0), false, StandsIn: 0x01050101), // a walkway whose floor another cell holds
            new MapSlot(5, 0x70001000, 1628, "Tusker Slave", 80, 0x010501AF, new Vector3(44, 12, -1), false), // a bridge's cell, no room of the map: drawn by the nearest room, the panel widened to it
        ],
        [],
        [],
        [new MapObject("door", 3, 412, "Door", 0x01050101, new Vector3(25, 2, 0), []), new MapObject("plate", 4, 22719, "Pressure Plate", 0x01050100, new Vector3(15, 3, 0), [])]);

    [Fact]
    public void The_picture_draws_every_storey_spawn_way_and_spot()
    {
        var text = DungeonMapPicture.Svg(Map());
        var svg = XDocument.Parse(text);
        var words = svg.Descendants(Svg + "text").Select(t => t.Value).ToArray();
        var titles = svg.Descendants(Svg + "title").Select(t => t.Value).ToArray();

        Assert.Contains(words, w => w.StartsWith("z 0 ", StringComparison.Ordinal));
        Assert.Contains(words, w => w.StartsWith("z -6 ", StringComparison.Ordinal));
        Assert.Equal(2, words.Count(w => w == "A")); // the stair, lettered where it leaves and where it arrives
        Assert.Contains(words, w => w.Contains("Tusker Slave L80, 6 min to return", StringComparison.Ordinal)); // the first tick strictly past the delay: 60 x (floor(300 / 60) + 1) = 360 s
        Assert.Contains(words, w => w.Contains("1x Tusker Guard L80", StringComparison.Ordinal));
        Assert.Contains(words, w => w.Contains("1x Virindi Servant L40, no timer", StringComparison.Ordinal));
        Assert.Contains("IN", words);
        Assert.Contains("OUT", words);
        Assert.Contains(titles, t => t.StartsWith("door: Door", StringComparison.Ordinal));
        Assert.Contains(titles, t => t.StartsWith("plate: Pressure Plate", StringComparison.Ordinal));
        Assert.Contains(titles, t => t == "spot 1: hits 2");
        Assert.Contains("Tusker Slave, level 80 (slot 4, in 0x01050199, standing in 0x01050101)", titles); // a ring, in the panel of the cell its body stands in
        Assert.Contains("Tusker Slave, level 80 (slot 5, in 0x010501AF, no room of the map)", titles);
        Assert.Contains(words, w => w.Contains("4x Tusker Slave L80", StringComparison.Ordinal)); // every spawn of the generator is counted in its label
        Assert.Contains("jump over a pit (needs 10.75 m of flight): 0x01050100 to 0x01050101", titles); // on one storey: a bold dashed line
        Assert.Contains(titles, t => t.StartsWith("drop of 6 m (one way) to z -6", StringComparison.Ordinal)); // between storeys: lettered at both ends
        Assert.Contains("123,456 XP an hour for Someone (level 80)", text, StringComparison.Ordinal);
    }
}
