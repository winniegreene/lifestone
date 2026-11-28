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

    /// <summary>
    /// A ground's walk over the picture: each leg in the panel of the rooms it crosses (a leg to the lower storey drawn to its middle in both), every stop numbered and named, a stop with
    /// no walk marked, the no-go cell hatched, the avoid box in its storey's panel, and what could not be drawn written under the title, at most six lines of it.
    /// </summary>
    [Fact]
    public void The_picture_draws_a_grounds_walk_over_the_map()
    {
        MapWalkPoint At(uint cell, float x, float y, float z) => new(cell, new Vector3(x, y, z));
        var walk = new MapWalk(
            "Test Ground",
            [
                new MapWalkLeg(MapWalkKind.Tour, 1, [At(0x01050100, 5, 5, 0), At(0x01050100, 19, 10, 0), At(0x01050101, 20.5f, 10, 0), At(0x01050101, 30, 10, 0)], 25f, 0),
                new MapWalkLeg(MapWalkKind.Tour, 2, [At(0x01050101, 30, 10, 0), At(0x01050100, 2, 2, 0), At(0x01050102, 2, 3, -6), At(0x01050102, 10, 10, -6)], 50f, 1),
                new MapWalkLeg(MapWalkKind.Hold, 1, [At(0x01050100, 5, 5, 0), At(0x01050100, 8, 8, 0)], 4f, 0),
                new MapWalkLeg(MapWalkKind.Out, 1, [At(0x01050100, 5, 5, 0), At(0x01050101, 35, 15, 0)], 32f, 0),
            ],
            [
                new MapWalkStop(MapWalkKind.Tour, "1", 0x01050101, new Vector3(30, 10, 0), "tour stop 1: 0x01050101, 25 m from the arrival", true),
                new MapWalkStop(MapWalkKind.Tour, "2", 0x01050102, new Vector3(10, 10, -6), "tour stop 2: 0x01050102, 50 m from stop 1, 1 jump", true),
                new MapWalkStop(MapWalkKind.Tour, "3", 0x01050100, new Vector3(15, 15, 0), "tour stop 3: 0x01050100, no walk from 0x01050102", false),
                new MapWalkStop(MapWalkKind.Hold, "H", 0x01050100, new Vector3(8, 8, 0), "hold spot 1: 0x01050100, 4 m from the arrival", true),
            ],
            [0x01050101],
            [new MapWalkBox("a trap", new Vector3(12, 2, -6.5f), new Vector3(14, 4, -5f))],
            [.. Enumerable.Range(1, 8).Select(i => $"note {i}")]);
        var text = DungeonMapPicture.Svg(Map(), walk);
        var svg = XDocument.Parse(text);
        var titles = svg.Descendants(Svg + "title").Select(t => t.Value).ToArray();
        var words = svg.Descendants(Svg + "text").Select(t => t.Value).ToArray();

        Assert.Contains("tour leg 1: 25 m", titles);
        Assert.Equal(2, titles.Count(t => t == "tour leg 2: 50 m, 1 jumps")); // drawn in both storeys' panels, to the stair's middle in each
        Assert.Contains("the walk in to hold spot 1: 4 m", titles);
        Assert.Contains("the walk to the way out: 32 m", titles);
        Assert.Contains("tour stop 3: 0x01050100, no walk from 0x01050102", titles);
        Assert.Contains("no-go cell 0x01050101", titles);
        Assert.Single(titles, t => t == "avoid: a trap");
        Assert.Contains(words, w => w.StartsWith("Test Ground: the tour (purple) 3 stops, 25 m in from the arrival, 50 m a round, 1 jumps; hold spot 1 (teal) 4 m in; the way out (red) 32 m; no-go cells (hatched): 1; avoid boxes: 1", StringComparison.Ordinal));
        Assert.Equal(6, words.Count(w => w.StartsWith("not drawn: ", StringComparison.Ordinal)));
        Assert.Contains("not drawn: and 3 more (the tours run prints every one)", words);

        // The avoid box lies in the lower storey's panel, and the map without a walk is drawn as before.
        var lower = svg.Descendants(Svg + "g").First(g => g.Elements(Svg + "text").Any(t => t.Value.StartsWith("z -6 ", StringComparison.Ordinal)));
        Assert.Contains(lower.Descendants(Svg + "title"), t => t.Value == "avoid: a trap");
        Assert.DoesNotContain("tour", DungeonMapPicture.Svg(Map()), StringComparison.Ordinal);
    }

    /// <summary>
    /// A generated ground's cuts: each cut tour cell is one barred mark over its floors that says why, drawn apart from a no-go cell's hatch; the dropped hold spot is a struck H where it stood, and the line under the
    /// title says the ground holds no spot; a cut cell a tour leg still walks through says so; a cut cell the map has no room for is named. A ground that was not generated says nothing of cuts, and one with none cut says so.
    /// </summary>
    [Fact]
    public void The_picture_draws_the_cells_a_generated_ground_cut_each_with_its_reason()
    {
        const string Walked = "at (30.5, 10.5, 0.005): unsafe on the walk in: the pack is 2.5 times what she survives", Shot = "at (8, 8, 0): a bolt at 1 of the 3 creatures in a clear line brings a pack <she> is not judged to survive";
        var walk = new MapWalk(
            "Made Ground",
            [new MapWalkLeg(MapWalkKind.Tour, 1, [new(0x01050100, new Vector3(5, 5, 0)), new(0x01050101, new Vector3(25, 10, 0)), new(0x01050100, new Vector3(15, 15, 0))], 14f, 0)], // through the cut cell
            [new MapWalkStop(MapWalkKind.Tour, "1", 0x01050100, new Vector3(15, 15, 0), "tour stop 1: 0x01050100, 14 m from the arrival", true)],
            [0x01050102],
            [],
            [])
        {
            Cuts =
            [
                new MapWalkCut(MapWalkKind.Tour, 0x01050101, null, Walked),
                new MapWalkCut(MapWalkKind.Tour, 0x010501EE, null, "the map holds no place in the room, so no pack was judged there"),
                new MapWalkCut(MapWalkKind.Hold, 0x01050100, new Vector3(8, 8, 0), Shot),
            ],
        };
        var svg = XDocument.Parse(DungeonMapPicture.Svg(Map(), walk));
        var words = svg.Descendants(Svg + "text").Select(t => t.Value).ToArray();

        var cut = Assert.Single(svg.Descendants(Svg + "g"), g => g.Elements(Svg + "title").Any(t => t.Value == "cut from the tour: 0x01050101: " + Walked + "; a tour leg still walks through it"));
        Assert.All(cut.Elements(Svg + "polygon"), p => Assert.Equal("url(#cut)", p.Attribute("fill")!.Value));
        var noGo = Assert.Single(svg.Descendants(Svg + "polygon"), p => p.Elements(Svg + "title").Any(t => t.Value == "no-go cell 0x01050102"));
        Assert.Equal("url(#nogo)", noGo.Attribute("fill")!.Value); // the no-go cell keeps its hatch, and neither mark is drawn for the other's cell
        Assert.DoesNotContain(noGo, cut.Elements(Svg + "polygon"));
        Assert.Equal(["cut", "nogo"], svg.Descendants(Svg + "pattern").Select(p => p.Attribute("id")!.Value).Order());

        var held = Assert.Single(svg.Descendants(Svg + "g"), g => g.Elements(Svg + "title").Any(t => t.Value == "the ranked hold spot, cut: 0x01050100: " + Shot));
        Assert.Equal("H", Assert.Single(held.Elements(Svg + "text")).Value);
        Assert.Single(held.Elements(Svg + "line")); // struck through
        Assert.Contains(words, w => w.StartsWith("Made Ground: the tour (purple) 1 stops, 14 m in from the arrival, 0 m a round, 0 jumps; no hold spot (the ranked one was cut: the struck H); no-go cells (hatched): 1; avoid boxes: 0; tour cells cut for their packs (grey bars): 2, 1 of them on the tour's legs", StringComparison.Ordinal));
        Assert.Contains("not drawn: the cut cell 0x010501EE is no room of the map", words);

        string Line(MapWalk w) => XDocument.Parse(DungeonMapPicture.Svg(Map(), w)).Descendants(Svg + "text").Select(t => t.Value).Single(t => t.StartsWith("Made Ground: ", StringComparison.Ordinal));
        Assert.Equal("Made Ground: the tour (purple) 1 stops, 14 m in from the arrival, 0 m a round, 0 jumps; no hold spot; no-go cells (hatched): 1; avoid boxes: 0", Line(walk with { Cuts = null }));
        Assert.EndsWith("; no hold spot; no-go cells (hatched): 1; avoid boxes: 0; tour cells cut for their packs (grey bars): 0, 0 of them on the tour's legs", Line(walk with { Cuts = [] }), StringComparison.Ordinal);
    }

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
