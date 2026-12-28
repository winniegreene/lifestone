using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// Pieces the server's own loot, quests and shops made: SELECT type, value FROM ace_shard.biota_properties_int (types 1, 4, 5, 9, 19, 28, 106 to 109 and 158 to 160) and biota_properties_float (13 to 19 and 165), and
/// SELECT spell FROM ace_shard.biota_properties_spell_book, WHERE object_Id = the number beside each.
/// </summary>
internal static class LootRows
{
    private const uint Armour = 0x2, Clothing = 0x4, Jewellery = 0x8;
    private static readonly float[] Chain = [1.2f, 1f, 0.8f, 0.6f, 0.6f, 0.5f, 1f, 0.4f];

    /// <summary>2147514584: its Minor lines ask Arcane Lore 267.</summary>
    public static readonly HandItem Hauberk = Piece("Chainmail Hauberk", 71, Armour, 0x1E00, 0x3C00, 1143, 25681, 256, Chain, lore: 267, 1486, 1528, 2574);

    /// <summary>2147508418: it leaves the lower arms bare, which the plate's hauberk covers.</summary>
    public static readonly HandItem ShirtOfMail = Piece("Chainmail Shirt", 96, Armour, 0xE00, 0x1C00, 1132, 23365, 233, Chain, lore: 254, 1486, 1552, 2577);

    /// <summary>2147484752.</summary>
    public static readonly HandItem Bracers = Piece("Bracers of Leikotha's Tears", 30523, Armour, 0x1000, 0x2000, 480, 50000, 525, [1.3f, 1.1f, 1.1f, 0.9f, 0.9f, 0.9f, 1f, 1f], lore: 0, 3965, 4407, 4692);

    /// <summary>2147484756: he may wear it from level 40 on.</summary>
    public static readonly HandItem AncientGauntlets = Piece("Ancient Armored Gauntlets", 27912, Armour, 0x20, 0x8000, 225, 6000, 260, [1.3f, 0.8f, 1.3f, 1f, 1f, 1.1f, 0f, 0.5f], lore: 0, 3094, 3312) with
    {
        Ints = new Dictionary<uint, int> { [106] = 275, [107] = 1000, [108] = 1000, [158] = 7, [159] = 1, [160] = 40 },
    };

    /// <summary>2147492143.</summary>
    public static readonly HandItem PlateGauntlets = Piece("Platemail Gauntlets", 57, Armour, 0x20, 0x8000, 578, 14584, 304, [1.3f, 1f, 1f, 0.4f, 0.4f, 0.6f, 1f, 0.4f], lore: 278, 1486, 1516, 2564, 2572);

    /// <summary>2147496326 and 2147483836, plain ones.</summary>
    public static readonly HandItem StuddedBoots = Piece("Studded Leather Boots", 116, Armour, 0x180, 0x10000, 670, 7134, 181, [1.2f, 1.1f, 1f, 0.4f, 0.7f, 0.3f, 1f, 0.4f], lore: 0);
    public static readonly HandItem LeatherBoots = Piece("Leather Boots", 115, Armour, 0x180, 0x10000, 420, 1100, 130, [1f, 0.8f, 1f, 0.5f, 0.5f, 0.3f, 1f, 0.6f], lore: 0);

    /// <summary>2147484745.</summary>
    public static readonly HandItem Helm = Piece("Helm of Leikotha's Tears", 30528, Armour, 0x1, 0x4000, 600, 50000, 525, [1.3f, 1.1f, 1.1f, 1f, 0.9f, 0.9f, 1f, 0.9f], lore: 0, 3964, 4407, 4705);

    /// <summary>2147579940: a Minor Strength.</summary>
    public static readonly HandItem PoetsShirt = Piece("Poet's Shirt", 28608, Clothing, 0x1E, 0x68, 75, 1302, 0, [0.8f, 0.8f, 1f, 0.2f, 0.2f, 0.1f, 1f, 0.2f], lore: 76, 516, 1134, 2583);

    /// <summary>2147484776: an Epic Coordination and an Epic Focus.</summary>
    public static readonly HandItem ProwessRing = Piece("Unchained Prowess Ring", 30363, Jewellery, 0xC0000, 0, 15, 50000, null, null, lore: 0, 3963, 3964, 4506, 4526, 4552, 4586);

    /// <summary>2147484778: mana alone, its pool, its return and its conversion.</summary>
    public static readonly HandItem ManaBangle = Piece("Dreamseer Bangle", 30353, Jewellery, 0x30000, 0, 60, 50000, null, null, lore: 0, 2014, 4494, 4602, 4681, 4705);

    /// <summary>2147484706: Mana Renewal Self III.</summary>
    public static readonly HandItem ManaNecklace = Piece("Necklace", 622, Jewellery, 0x8000, 0, 45, 1777, null, null, lore: 102, 214);

    /// <summary>2147487171: Quickness Self III.</summary>
    public static readonly HandItem QuicknessRing = Piece("Ring", 297, Jewellery, 0xC0000, 0, 15, 2177, null, null, lore: 103, 1399);

    /// <summary>2147485040, 2147499095 and 2147503140: each has a Major of no use to him: Item Enchantment, and Arcane Lore on the buckler.</summary>
    public static readonly HandItem KiteShield = Piece("Kite Shield", 91, Armour, 0x200000, 0, 690, 10886, 149, [1f, 0.8f, 1.2f, 0.6f, 0.6f, 1f, 1f, 0.89f], lore: 244, 1485, 1497, 1516, 2516);
    public static readonly HandItem MajorRoundShield = Piece("Major Round Shield", 93, Armour, 0x200000, 0, 690, 9811, 161, [1f, 0.8f, 1.2f, 0.6f, 0.6f, 1.31f, 1f, 0.6f], lore: 273, 1486, 2516);
    public static readonly HandItem Buckler = Piece("Buckler", 44, Armour, 0x200000, 0, 420, 11543, 146, [1f, 0.8f, 1.2f, 0.6f, 0.6f, 1f, 1f, 1.27f], lore: 219, 950, 1485, 2524);

    /// <summary>2147595126, as the shard held it: Blood Drinker III on its wielder, for a Heavy Weapons of 128 (biota_properties_d_i_d 37).</summary>
    public static readonly HandItem FlamingTakuba = new("Flaming Takuba", 3895, 0x1, EquipMask.MeleeWeapon, 650, 14, 45, 44)
    {
        DamageType = 0x10,
        Value = 1390,
        Spells = [1613],
        Ints = new Dictionary<uint, int> { [47] = 6, [107] = 193, [108] = 201, [109] = 44, [115] = 128, [176] = 44, [353] = 2 },
        Floats = new Dictionary<uint, double> { [22] = 0.5, [29] = 1.03, [62] = 1.02 },
    };

    /// <summary>2147487857, as the shard held it: Blood Drinker III and Swift Killer I on its wielder, for a Heavy Weapons of 118.</summary>
    public static readonly HandItem Mace = new("Mace", 331, 0x1, EquipMask.MeleeWeapon, 665, 13, 40, 44)
    {
        DamageType = 0x4,
        Value = 870,
        Spells = [1613, 1623],
        Ints = new Dictionary<uint, int> { [47] = 4, [107] = 267, [108] = 267, [109] = 39, [115] = 118, [176] = 44, [353] = 4 },
        Floats = new Dictionary<uint, double> { [22] = 0.37, [29] = 1.02, [62] = 1.01 },
    };

    /// <summary>2147500157, a plain one.</summary>
    public static readonly HandItem PlainKiteShield = Piece("Plain Kite Shield", 91, Armour, 0x200000, 0, 690, 120, 20, [1f, 0.8f, 1.2f, 0.6f, 0.6f, 1f, 1f, 0.6f], lore: 0);

    public static readonly IReadOnlyList<HandItem> All =
    [
        Hauberk, ShirtOfMail, Bracers, AncientGauntlets, PlateGauntlets, StuddedBoots, LeatherBoots, Helm, PoetsShirt, ProwessRing, ManaBangle, ManaNecklace, QuicknessRing,
    ];

    private static HandItem Piece(string name, uint wcid, uint type, uint valid, uint coverage, uint burden, uint value, int? armour, float[]? protections, int lore, params uint[] spells) =>
        new(name, wcid, type, (EquipMask)valid, burden, ArmorLevel: armour)
        {
            Coverage = coverage,
            Value = value,
            Protections = protections,
            Spells = spells,
            Ints = spells.Length == 0 ? new Dictionary<uint, int>() : new() { [107] = 1000, [108] = 1000, [109] = lore },
        };
}
