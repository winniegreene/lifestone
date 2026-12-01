using Lifestone.FightSim;

namespace Lifestone.Client.Tests.Tools;

/// <summary>
/// The bestiary's arms (<c>tools/fight-sim/BestiaryArms.cs</c>; docs/fight-sim.md, "The bestiary"): ACE's rolls of a creature's wielded treasure and its picks of what to wield, worked out as their
/// distribution, on made-up rows with no database. That the distribution is ACE's own on the world's rows is <c>bestiary --arms-check</c>, which builds the creatures with ACE.
/// </summary>
public sealed class BestiaryArmsTests
{
    private const int Melee = 0x100000, ShieldSlot = 0x200000, MissileSlot = 0x400000, AmmoSlot = 0x800000;
    private const int Bow = 0x10;

    private static WorldFacts World()
    {
        var world = new WorldFacts();
        world.WeenieTypes[7] = AceIds.Creature;
        foreach (var weapon in new uint[] { 301, 302, 303, 305 })
        {
            world.WeenieTypes[weapon] = AceIds.MeleeWeapon;
            world.Numbers[(Source.Int, weapon, AceIds.ValidLocations)] = Melee;
        }

        world.WeenieTypes[304] = 1; // a shield: Generic, ItemType.Armor, CombatUse.Shield
        world.Numbers[(Source.Int, 304, AceIds.ValidLocations)] = ShieldSlot;
        world.Numbers[(Source.Int, 304, AceIds.ItemType)] = AceIds.ArmourItem;
        world.Numbers[(Source.Int, 304, AceIds.CombatUse)] = AceIds.Shield;
        world.WeenieTypes[306] = AceIds.MissileLauncher;
        world.Numbers[(Source.Int, 306, AceIds.ValidLocations)] = MissileSlot;
        world.Numbers[(Source.Int, 306, AceIds.DefaultCombatStyle)] = Bow;
        world.Numbers[(Source.Int, 306, AceIds.AmmoType)] = 1;
        world.WeenieTypes[307] = AceIds.Ammunition;
        world.Numbers[(Source.Int, 307, AceIds.ValidLocations)] = AmmoSlot;
        world.Numbers[(Source.Int, 307, AceIds.AmmoType)] = 1;
        world.WeenieTypes[308] = 2; // clothing: no arms
        return world;
    }

    private static Dictionary<Armed, double> Of(WorldFacts world) => Arms.Of(world, 7).ToDictionary(o => o.Arms, o => o.Chance);

    private static void Same(Dictionary<Armed, double> expected, Dictionary<Armed, double> actual)
    {
        Assert.Equal(expected.Keys.OrderBy(k => k.ToString(), StringComparer.Ordinal), actual.Keys.OrderBy(k => k.ToString(), StringComparer.Ordinal));
        Assert.All(expected, e => Assert.Equal(e.Value, actual[e.Key], 6));
        Assert.Equal(1.0, actual.Values.Sum(), 5);
    }

    [Fact]
    public void A_treasure_table_rolls_one_row_a_set_and_a_sub_set_only_under_the_row_that_was_made()
    {
        var world = World();
        world.Numbers[(Source.DataId, 7, AceIds.WieldedTreasureType)] = 900;
        world.Treasure[900] =
        [
            new(5, 305, 0.5f, false, false, Continues: true),   // read in id order: the last row, which continues the second set
            new(1, 301, 0.5f, SetStart: true, false, false),
            new(2, 302, 0.3f, false, false, false),             // the same draw as 301: one of the two, or neither at 0.2
            new(3, 303, 0.5f, SetStart: true, HasSubSet: true, false),
            new(4, 304, 1f, false, false, false),               // 303's sub set: the shield, only with 303
            new(6, 308, 1f, SetStart: true, false, false),      // clothing: rolled, and no arms
        ];

        var sets = Arms.TreasureOf(world, 900).ToDictionary(s => string.Join(',', s.Set), s => s.Chance);

        Assert.Equal(6, sets.Count);
        Assert.Equal(0.25, sets["301,303,304"], 6);
        Assert.Equal(0.25, sets["301,305"], 6);
        Assert.Equal(0.15, sets["302,303,304"], 6);
        Assert.Equal(0.15, sets["302,305"], 6);
        Assert.Equal(0.1, sets["303,304"], 6);
        Assert.Equal(0.1, sets["305"], 6);

        // the pick: one weapon of the pack, evenly; the shield whenever the pack holds it
        Same(
            new()
            {
                [new Armed(301, 0, 0, 0, 304)] = 0.125,
                [new Armed(303, 0, 0, 0, 304)] = 0.3,
                [new Armed(302, 0, 0, 0, 304)] = 0.075,
                [new Armed(301, 0, 0, 0, 0)] = 0.125,
                [new Armed(305, 0, 0, 0, 0)] = 0.3,
                [new Armed(302, 0, 0, 0, 0)] = 0.075,
            },
            Of(world));
        Assert.True(Arms.Holds(world, 7));
        Assert.Equal([301u, 302u, 303u, 305u], Arms.Weapons(world));
    }

    [Fact]
    public void A_create_list_s_treasure_rows_share_a_draw_until_their_shades_reach_one()
    {
        // weenie 27799's shape: three weapons at 0.3, 0.3 and 0.4, then a shield at 0.1 and nothing at 0.9. The float sum of the three reaches 1, so the shield has its own draw
        var world = World();
        world.CreateLists[7] =
        [
            new(1, AceIds.Wield | AceIds.TreasureDestination, 301, 0.3f), new(2, AceIds.Wield | AceIds.TreasureDestination, 302, 0.3f), new(3, AceIds.Wield | AceIds.TreasureDestination, 303, 0.4f),
            new(4, AceIds.Wield | AceIds.TreasureDestination, 304, 0.1f), new(5, AceIds.Wield | AceIds.TreasureDestination, 0, 0.9f),
            new(6, 1, 305), // carried, not wielded: not in the pack ACE picks from
        ];

        Same(
            new()
            {
                [new Armed(301, 0, 0, 0, 0)] = 0.27,
                [new Armed(302, 0, 0, 0, 0)] = 0.27,
                [new Armed(303, 0, 0, 0, 0)] = 0.36,
                [new Armed(301, 0, 0, 0, 304)] = 0.03,
                [new Armed(302, 0, 0, 0, 304)] = 0.03,
                [new Armed(303, 0, 0, 0, 304)] = 0.04,
            },
            Of(world));
    }

    [Fact]
    public void A_launcher_needs_its_ammunition_and_the_second_pick_fills_the_hand_left_free()
    {
        // a sword and a bow with no arrows: the bow is passed over at both picks
        var world = World();
        world.CreateLists[7] = [new(1, AceIds.Wield, 301), new(2, AceIds.Wield, 306)];
        Same(new() { [new Armed(301, 0, 0, 0, 0)] = 1.0 }, Of(world));

        // with arrows: whichever the first pick takes, the second takes the other, for a bow hangs from the left hand and a sword from the right
        world = World();
        world.CreateLists[7] = [new(1, AceIds.Wield, 301), new(2, AceIds.Wield, 306), new(3, AceIds.Wield, 307)];
        Same(new() { [new Armed(301, 306, 307, 0, 0)] = 1.0 }, Of(world));

        // two swords: one of them, evenly, and the second pick finds the right hand taken
        world = World();
        world.CreateLists[7] = [new(1, AceIds.Wield, 301), new(2, AceIds.Wield, 302)];
        Same(new() { [new Armed(301, 0, 0, 0, 0)] = 0.5, [new Armed(302, 0, 0, 0, 0)] = 0.5 }, Of(world));

        // a creature that holds nothing has no row
        world = World();
        Assert.False(Arms.Holds(world, 7));
    }

    [Fact]
    public void The_untyped_part_is_the_hardest_attacking_part_of_no_damage_type()
    {
        var world = World();
        world.BodyParts[7] = [new BodyPart(0, 0, 100, 0.75f), new BodyPart(1, 0, 120, 0.5f), new BodyPart(2, 2, 150, 0.4f), new BodyPart(3, 0, 0, 0f)];

        Assert.Equal(new BodyPart(1, 0, 120, 0.5f), Arms.UntypedPart(new Entry(world, 7)));
        world.BodyParts[7] = [new BodyPart(2, 2, 150, 0.4f)];
        Assert.Null(Arms.UntypedPart(new Entry(world, 7)));
    }

    [Fact]
    public void The_spells_of_what_a_creature_wields_stand_on_it_one_a_category_and_a_piece_that_wards_is_counted()
    {
        // ACE puts on the clothing of the create list and casts its spells; a weapon's are cast a tenth of a second after it is wielded. Of two spells of one category the one of more power stands; a spell
        // ACE casts on the item itself (a bane) is none on the creature
        const int Chest = 0x200, OuterChest = 0x400;
        var world = World();
        world.Numbers[(Source.Int, 308, AceIds.ValidLocations)] = Chest;
        world.Numbers[(Source.Int, 308, AceIds.ClothingPriority)] = OuterChest;
        world.Numbers[(Source.Int, 308, AceIds.ImbuedEffects[0])] = 0x1000; // ImbuedEffectType.MagicDefense
        world.ItemSpells[308] = [50, 51, 52];
        world.ItemSpells[301] = [53];
        foreach (var (spell, category, power, onWielder) in new[] { (50, 1, 100, true), (51, 1, 200, true), (52, 2, 100, false), (53, 3, 100, true) })
        {
            world.SpellLayers[spell] = (category, power);
            if (onWielder)
            {
                world.SpellsOnWielder.Add(spell);
            }
        }

        world.CreateLists[7] = [new(1, AceIds.Wield, 308, 0)];
        world.Numbers[(Source.DataId, 7, AceIds.WieldedTreasureType)] = 900;
        world.Treasure[900] = [new(1, 301, 0.25f, SetStart: true, false, false)];

        var built = Arms.Built(world, 7);

        Assert.Equal(2, built.Count);
        Assert.Equal((new Armed(0, 0, 0, 0, 0), 1, 0.75), (built[0].Arms, built[0].Wards, built[0].Chance));
        Assert.Equal([51], built[0].Spells);
        Assert.Equal((new Armed(301, 0, 0, 0, 0), 1, 0.25), (built[1].Arms, built[1].Wards, built[1].Chance));
        Assert.Equal([51, 53], built[1].Spells);
        Assert.Equal([51u, 53u], Arms.WornSpells(world));

        // its arms are the same with or without its clothing followed
        Same(new() { [new Armed(0, 0, 0, 0, 0)] = 0.75, [new Armed(301, 0, 0, 0, 0)] = 0.25 }, Of(world));

        // one ACE lets nobody attack has nothing cast on it (Creature.TryActivateItemSpells)
        world.Numbers[(Source.Bool, 7, AceIds.Attackable)] = 0;
        world.BuiltCache.Clear();
        Assert.Empty(Arms.Built(world, 7));
    }
}
