using System.Numerics;
using System.Text.Json.Nodes;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.Tests.Movement.Wayfinding;
using Lifestone.Client.Tests.Session.Grounds.Maps;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Data.World;

namespace Lifestone.Client.Tests.Session.Grounds;

/// <summary>
/// The generator's pressure plates (docs/session.md section 217.1): the plates standing in walkable cells are the profile's <c>plates</c> section, the shape the live walks keep off and jump over, with what a touch casts
/// read from the world SQL (<c>MapWorld.PlateFacts</c>). Over the synthetic rooms of <see cref="S3RoomKit"/> (A, B, C in a row, every one walkable) with a plate in B, and against the pinned world SQL.
/// </summary>
public sealed class AutoGroundPlatesTests(MapWorldFixture sql) : IClassFixture<MapWorldFixture>
{
    private const uint Slave = 10;
    private const uint Generator = 0x74040001;

    /// <summary>A plate in the middle of B, of weenie <paramref name="wcid"/> on the plates' common Setup 0x02000450.</summary>
    private static MapObject Plate(uint guid, uint wcid = 2131, string name = "Pressure Plate", uint setup = 0x02000450) => new("plate", guid, wcid, name, S3RoomKit.B, new Vector3(96f, 106f, 0f), [], setup);

    /// <summary>Mount Lethe's Flame Trap cast as <c>MapWorld.PlateFacts</c> gives it: Flame Bolt V 84 by the trap's CastSpell activation.</summary>
    private static MapPlateFacts FlameTrap(MapObject plate) =>
        new([new MapPlateCast(84, "Flame Bolt V", plate.Guid + 1, 7444, "Flame Trap", "its CastSpell activation (Spell 28)", 100, 30f, 68, 68)], [], null);

    private static AutoGroundInputs Inputs(IReadOnlyList<MapObject> objects, bool facts = true)
    {
        var all = S3RoomKit.Rooms(withOutside: false);
        var cells = new DraftCells(0x4040, S3RoomKit.A, 0f, [new GroundStorey("z 0", 0, 0, CellSet.Of([S3RoomKit.A, S3RoomKit.B, S3RoomKit.C]))], [], [], 3);
        var world = new DraftWorld(
            [new DraftGenerator(Generator, 1, S3RoomKit.A, 60, 60)],
            [new DraftSlot(Generator, 0x74040002, S3RoomKit.A, Slave), new DraftSlot(Generator, 0x74040003, S3RoomKit.C, Slave)],
            [new DraftCreature(Slave, "Slave", 20)],
            [],
            null,
            []);
        var map = new DungeonMap(new DungeonMapHeader("plates-test-4040", "Plates Test", 1, 0x4040, S3RoomKit.A, new Vector3(96f, 96f, 0f), 0f, null, null), [], [], [], [], [], [], [], [], [], [], [], [], [], objects);
        return new AutoGroundInputs("plates-test", all, cells, world) { Map = map, PlateFactsOf = facts ? FlameTrap : null };
    }

    /// <summary>
    /// Fails before the plates were derived (the ground was refused with <c>TODO(auto-ground-plates)</c> and had no section): a plate in a walkable cell is now the section, in the hand profiles' shape, with the caster,
    /// its spell, the damage, the skill she resists it against and its reset in the source.
    /// </summary>
    [Fact]
    public void A_plate_in_a_walkable_cell_is_the_profiles_plates_section_with_what_a_touch_casts()
    {
        var made = AutoGround.Generate(Inputs([Plate(0x7404000B)]));
        var plates = JsonNode.Parse(made.Json)!["plates"]!.AsObject();

        Assert.DoesNotContain(made.Refusals, r => r.StartsWith("TODO(auto-ground-plates", StringComparison.Ordinal));
        Assert.Equal(2131u, plates["wcid"]!.GetValue<uint>());
        Assert.Equal("Pressure Plate", plates["name"]!.GetValue<string>());
        Assert.Equal("0x02000450", plates["setup"]!.GetValue<string>());
        var spell = Assert.Single(plates["spells"]!.AsArray());
        Assert.Equal((84u, "Flame Bolt V"), (spell!["id"]!.GetValue<uint>(), spell["name"]!.GetValue<string>()));
        var point = Assert.Single(plates["points"]!.AsArray());
        Assert.Equal(("0x7404000B", "0x40400101"), (point!["guid"]!.GetValue<string>(), point["cell"]!.GetValue<string>()));
        Assert.Equal(106f, point["point"]!["y"]!.GetValue<float>());
        var source = plates["source"]!.GetValue<string>();
        Assert.Contains("'Flame Trap' (wcid 7444; 0x7404000C) casts Flame Bolt V 84 by its CastSpell activation (Spell 28), 68 to 136 damage", source, StringComparison.Ordinal);
        Assert.Contains("ItemSpellcraft 100, again no sooner than 30 s", source, StringComparison.Ordinal);
        Assert.Contains(made.Notes, n => n.StartsWith("plates: 1 pressure plate(s) of wcid 2131 'Pressure Plate' in walkable cells (0x40400101)", StringComparison.Ordinal));
    }

    /// <summary>The section holds one weenie, one Setup and one list of spells: plates of two weenies refuse the ground by name, as do plates with no facts read.</summary>
    [Fact]
    public void Plates_the_section_cannot_hold_or_with_no_facts_read_refuse_the_ground_by_name()
    {
        var kinds = AutoGround.Generate(Inputs([Plate(0x7404000B), Plate(0x7404000D, 298, "Pressure Plate", 0x0200025A)]));
        Assert.Contains(kinds.Refusals, r => r.StartsWith("TODO(auto-ground-plates-kinds): 2 pressure plate(s) of 2 weenies", StringComparison.Ordinal));
        Assert.Null(JsonNode.Parse(kinds.Json)!["plates"]);

        var unread = AutoGround.Generate(Inputs([Plate(0x7404000B)], facts: false));
        Assert.Contains(unread.Refusals, r => r.StartsWith("TODO(auto-ground-plates): 1 pressure plate(s) stand in walkable cells (0x40400101); no plate facts were read", StringComparison.Ordinal));
        Assert.Null(JsonNode.Parse(unread.Json)!["plates"]);
    }

    /// <summary>
    /// What a touch casts, from the pinned world SQL as ACE runs it: Mount Lethe's plate 0x70146078 casts nothing itself and works its link parent, the Flame Trap 0x70146079 (WeenieType 26 Switch, ActivationResponse
    /// CastSpell 0x1000, Spell 28 = 84, ItemSpellcraft 100, ResetInterval 30); the Tusker Gauntlet's Tusker's Friend 0x75C46070 casts its Activation emote's two spells itself, the two the Tusker Holding's hand section lists.
    /// </summary>
    [RequiresPinnedWorldSqlFact]
    public void A_plates_touch_is_read_as_ACE_runs_it()
    {
        var world = sql.World!;
        var lethe = world.PlateFacts(new MapObject("plate", 0x70146078, 2131, "Pressure Plate", 0x0146028F, new Vector3(69.6997f, -49.6763f, -6f), []));
        var trap = Assert.Single(lethe.Casts);
        Assert.Equal(new MapPlateCast(84, "Flame Bolt V", 0x70146079, 7444, "Flame Trap", "its CastSpell activation (Spell 28)", 100, 30f, 68, 68), trap);
        Assert.Null(lethe.ResetSeconds);
        Assert.Empty(lethe.Activates);

        var friend = world.PlateFacts(new MapObject("plate", 0x75C46070, 22719, "Tusker's Friend", 0x5C460117, new Vector3(53.896f, -48.8767f, -17.995f), []));
        Assert.Equal(GroundCatalog.Get("tusker-holding").Plates!.Spells.Select(s => (s.Id, s.Name)), friend.Casts.Select(c => (c.Spell, c.Name)));
        Assert.All(friend.Casts, c => Assert.Equal((0x75C46070u, 325, 2f), (c.By, c.Spellcraft!.Value, c.ResetSeconds!.Value)));
        Assert.Equal(2f, friend.ResetSeconds);
    }
}
