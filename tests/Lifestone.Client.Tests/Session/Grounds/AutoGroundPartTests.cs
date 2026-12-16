using System.Numerics;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.Tests.Session.Grounds.Maps;
using Lifestone.Data.Tests;

namespace Lifestone.Client.Tests.Session.Grounds;

/// <summary>The part of a dungeon its ground is drafted on (<see cref="AutoGround.GroundPart"/>): the rule on a made-up map, and a real dungeon of several landblocks on the dats and the pinned world SQL.</summary>
public sealed class AutoGroundPartTests(DatSetFixture dats, MapWorldFixture sql) : IClassFixture<DatSetFixture>, IClassFixture<MapWorldFixture>
{
    private static readonly MapPart First = new(0x1010, 0x10100100, 3), Second = new(0x1011, 0x10110100, 3), Third = new(0x1011, 0x10110200, 3);

    private static readonly Dictionary<MapPart, uint[]> Walkable = new()
    {
        [First] = [0x10100100, 0x10100101],
        [Second] = [0x10110100, 0x10110101],
        [Third] = [0x10110200, 0x10110201],
    };

    private static DungeonMap Map(params MapPart[] parts) =>
        new(new DungeonMapHeader("made-up-1010", "Made Up", 1, 0x1010, 0x10100100, Vector3.Zero, 0f, null, null), [], parts, [], [], [], [], [], [], [], [], [], [], []);

    private static AutoSpot Spot(uint cell) => new(cell, Vector3.Zero, 1, "made up");

    [Fact]
    public void The_part_holding_the_best_spot_any_part_holds_is_drafted()
    {
        var asked = new List<MapPart>();
        IReadOnlyCollection<uint> Of(MapPart p)
        {
            asked.Add(p);
            return Walkable[p];
        }

        var map = Map(First, Second, Third);
        Assert.NotNull(AutoGround.GroundPart(map, [Spot(0x10109999), Spot(0x10100100 + 0x9999), Spot(0x10110201)], 0x10100100, Of));
        Assert.Equal(asked.Distinct().Count(), asked.Count); // each part drafted once at most a call

        Assert.Null(AutoGround.GroundPart(map, [Spot(0x10100101), Spot(0x10110201)], 0x10100100, Of)); // the arrival's part holds the best spot
        Assert.Equal((Third, 2), AutoGround.GroundPart(map, [Spot(0x10109999), Spot(0x10110201), Spot(0x10110101)], 0x10100100, Of) is { } a ? (a.Part, a.Rank) : default); // a spot no part holds is passed over
        Assert.Equal(Second, AutoGround.GroundPart(map, [Spot(0x10110101)], 0x10100100, Of)?.Part); // another landblock
        Assert.Null(AutoGround.GroundPart(map, [], 0x10100100, Of)); // no ranking
        Assert.Null(AutoGround.GroundPart(Map(First), [Spot(0x10110101)], 0x10100100, Of)); // one part
    }

    /// <summary>
    /// The Empyrean Lightning Propylaeum's entry lands in landblock 0x5274, and its cisterns are two parts of landblock 0x5273 reached only through its inner portals: a spot there is on the draft's storeys, where
    /// a draft of the arrival's landblock alone had it on none.
    /// </summary>
    [DatsGapTheory]
    [InlineData(0x5274014Bu)]
    public void A_spot_in_another_landblock_of_the_dungeon_is_on_the_drafts_storeys(uint arrival)
    {
        if (sql.World is not { } world)
        {
            DynamicSkipException.Skip("the pinned world SQL zip is not on disk");
            return;
        }

        var host = new AutoGroundHost(dats, world);
        var map = host.MapOf(arrival);
        var room = map.Rooms.Last(r => r.Cell >> 16 != map.Header.Landblock && !r.Ledge); // the map's own room, in a part past the arrival's
        var spot = new AutoSpot(room.Cell, room.Middle, 1, "a room of the map's last part");
        Assert.DoesNotContain(spot.Cell, host.Inputs("part-test", map, 0xA9B4).Cells.Walkable); // the arrival's draft does not reach it

        var part = host.PartOf(map, [spot], arrival) ?? throw new Xunit.Sdk.XunitException("no part of the map holds the spot");
        var inputs = host.Inputs("part-test", map, 0xA9B4, arrival: part.Arrival) with { Spots = [spot], PartWhy = part.Why };
        Assert.Equal(room.Cell >> 16, (uint)inputs.Cells.Landblock);
        Assert.EndsWith($"-{room.Cell >> 16:x4}", part.Key, StringComparison.Ordinal);
        Assert.Contains(spot.Cell, inputs.Cells.Walkable);
        var made = AutoGround.Generate(inputs);
        Assert.Contains(part.Why, made.Notes);
        Assert.DoesNotContain(made.Notes, n => n.Contains("on no storey of the draft", StringComparison.Ordinal));
    }
}
