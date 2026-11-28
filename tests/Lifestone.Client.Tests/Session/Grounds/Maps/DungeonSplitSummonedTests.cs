using System.Numerics;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.Tests.Session.Mage;
using Xunit;

namespace Lifestone.Client.Tests.Session.Grounds.Maps;

/// <summary>A summoned way in (<see cref="MapPortal.SummonedBy"/>) in the split (docs/dungeon-maps.md, "What a dungeon is"), on made-up portals and reaches: no dats, no SQL.</summary>
public sealed class DungeonSplitSummonedTests
{
    private static MapPortal Placed(uint guid, uint dest) => new(guid, guid, $"portal {guid}", 0xA9B40003, Vector3.Zero, dest, new(10, -10, 0), null, null, null);

    private static MapPortal Summoned(uint wcid, uint dest, uint by) => new(0, wcid, $"summoned {wcid}", 0, Vector3.Zero, dest, new(50, -180, 0), null, null, null) { SummonedBy = [by] };

    private static readonly Dictionary<uint, IReadOnlySet<uint>> Reach = new()
    {
        [0x01F50229] = new HashSet<uint> { 0x01F50229, 0x01F50101, 0x01F50273 }, // a keep only a summoned portal leads into
        [0x02EE03D2] = new HashSet<uint> { 0x02EE03D2, 0x02EE0101 },
        [0x02EE0101] = new HashSet<uint> { 0x02EE0101 }, // a summoned portal into a room the placed portal's part already reaches
    };

    private static IReadOnlySet<uint> ReachOf(uint cell) => Reach.TryGetValue(cell, out var r) ? r : new HashSet<uint> { cell };

    [Fact]
    public void A_summoned_portal_starts_a_dungeon_only_where_no_placed_portal_reaches()
    {
        var plans = DungeonSplit.Split([Placed(1, 0x02EE03D2)], ReachOf, [Summoned(7417, 0x01F50229, 7372), Summoned(9000, 0x02EE0101, 9001)]);

        Assert.Equal(2, plans.Count);
        var keep = Assert.Single(plans, p => p.Holds(0x01F50229));
        Assert.Equal("summoned-7417-01f5", keep.Key);
        var entry = Assert.Single(keep.Entries);
        Assert.Equal([7372u], entry.SummonedBy);
        Assert.Equal(3, keep.Parts[0].Cells.Count);

        var reservoir = Assert.Single(plans, p => p.Holds(0x02EE03D2));
        Assert.Equal([1u], reservoir.Entries.Select(e => e.Guid)); // the summoned portal into its room is left to the placed portal's dungeon
    }
}

/// <summary>A teleport an NPC casts as a summoned way in (<see cref="MapPortal.Spell"/>), read from the pinned world SQL: the Temple of Forgetfulness's.</summary>
public sealed class MapWorldCastArrivalTests(MapWorldFixture sql) : IClassFixture<MapWorldFixture>
{
    [RequiresPinnedWorldSqlFact]
    public void The_Guardians_spell_2940_is_a_way_into_the_temple_cast_by_him()
    {
        var world = sql.World!;
        var temple = Assert.Single(world.Summoned, p => p.Spell == 2940);
        Assert.Equal(("Entering the Temple", 0u, 0x5D48017Fu, new Vector3(50, -120, 18.005f)), (temple.Name, temple.Wcid, temple.Destination, temple.DestinationPoint)); // spell 2940's position
        Assert.Equal([22754u], temple.SummonedBy); // the Guardian's category 12 CastSpellInstant
        Assert.All(world.Summoned.Where(p => p.Spell is not null), p => Assert.True(DungeonSplit.IsRoom(p.Destination)));
    }
}
