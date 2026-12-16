// Ported from ACEmulator/ACE@95ef426d Source/ACE.Server/WorldObjects/Player_Crafting.cs (MaterialSalvage, CalcNumUnits) and Source/ACE.Entity/Enum/MaterialType.cs (AGPL-3.0)
// with changes: each material's id, name and bag weenie as one table; CalcNumUnits alone of the units' rules, in single precision.

using Lifestone.Client.Session.Contracts;
using Lifestone.Data.CharacterCreation;

namespace Lifestone.Client.Session.Quartermaster;

/// <summary>A material that salvages: ACE's MaterialType id, its name and the weenie class of its bag.</summary>
public sealed record SalvageMaterial(uint Id, string Name, uint BagWcid);

/// <summary>The salvage materials with their bags, and the units a salvage gives.</summary>
public static class SalvageMaterials
{
    /// <summary>The Ust's weenie class (ACE <c>ToolIsValidUst</c> takes no other).</summary>
    public const uint UstWcid = 20646;

    /// <summary>Shopkeeper Renald the Elder, the Holtburg shop that sells the Ust (ACE-World <c>weenie_properties_create_list</c>, <c>destination_type</c> 4, of weenie 20646).</summary>
    public const uint UstSellerWcid = 718;

    /// <summary>A full bag's units: the bag weenies' MaxStructure, and ACE <c>TryAddSalvage</c>'s default.</summary>
    public const int BagUnits = 100;

    /// <summary>ACE's skill id of Salvaging.</summary>
    public const uint SalvagingSkill = 40;

    /// <summary>PropertyInt 235 AugmentationBonusSalvage (ACE).</summary>
    public const uint AugmentationBonusProperty = 235;

    /// <summary>The SkillTable's formula of Salvaging: no attribute part (pinned by <c>StandInSalvageTests.The_salvage_skill_formulas_are_the_dats</c>).</summary>
    internal static readonly SkillTableFormula Formula = new(AdditiveBonus: 0, Attribute1Multiplier: 0, Attribute2Multiplier: 0, Divisor: 1, Attribute1: 4, Attribute2: 0);

    /// <summary>Every material with a bag: ACE's category values (cloth, gem, metal, stone, wood) have none.</summary>
    public static IReadOnlyList<SalvageMaterial> All { get; } =
    [
        new(1, "Ceramic", 20983), new(2, "Porcelain", 21067), new(4, "Linen", 20987), new(5, "Satin", 20992), new(6, "Silk", 21076),
        new(7, "Velvet", 20994), new(8, "Wool", 20995), new(10, "Agate", 21034), new(11, "Amber", 21035), new(12, "Amethyst", 21036),
        new(13, "Aquamarine", 21037), new(14, "Azurite", 21038), new(15, "Black Garnet", 21039), new(16, "Black Opal", 21040), new(17, "Bloodstone", 21041),
        new(18, "Carnelian", 21043), new(19, "Citrine", 21044), new(20, "Diamond", 21046), new(21, "Emerald", 21048), new(22, "Fire Opal", 21049),
        new(23, "Green Garnet", 21050), new(24, "Green Jade", 21051), new(25, "Hematite", 21053), new(26, "Imperial Topaz", 21054), new(27, "Jet", 21056),
        new(28, "Lapis Lazuli", 21057), new(29, "Lavender Jade", 21058), new(30, "Malachite", 21060), new(31, "Moonstone", 21062), new(32, "Onyx", 21064),
        new(33, "Opal", 21065), new(34, "Peridot", 21066), new(35, "Red Garnet", 21069), new(36, "Red Jade", 21070), new(37, "Rose Quartz", 21071),
        new(38, "Ruby", 21072), new(39, "Sapphire", 21074), new(40, "Smokey Quartz", 21078), new(41, "Sunstone", 21079), new(42, "Tiger Eye", 21081),
        new(43, "Tourmaline", 21082), new(44, "Turquoise", 21083), new(45, "White Jade", 21084), new(46, "White Quartz", 21085), new(47, "White Sapphire", 21086),
        new(48, "Yellow Garnet", 21087), new(49, "Yellow Topaz", 21088), new(50, "Zircon", 21089), new(51, "Ivory", 21055), new(52, "Leather", 21059),
        new(53, "Armoredillo Hide", 20981), new(54, "Gromnie Hide", 21052), new(55, "Reedshark Hide", 20991), new(57, "Brass", 21042), new(58, "Bronze", 20982),
        new(59, "Copper", 21045), new(60, "Gold", 20984), new(61, "Iron", 20986), new(62, "Pyreal", 21068), new(63, "Silver", 21077),
        new(64, "Steel", 20993), new(66, "Alabaster", 20980), new(67, "Granite", 20985), new(68, "Marble", 21061), new(69, "Obsidian", 21063),
        new(70, "Sandstone", 21073), new(71, "Serpentine", 21075), new(73, "Ebony", 21047), new(74, "Mahogany", 20988), new(75, "Oak", 20989),
        new(76, "Pine", 20990), new(77, "Teak", 21080),
    ];

    /// <summary>The material of an id, or null.</summary>
    public static SalvageMaterial? ById(uint id) => All.FirstOrDefault(m => m.Id == id);

    /// <summary>The material of a name, whatever its case, spaces or underscores, or null.</summary>
    public static SalvageMaterial? ByName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var plain = Plain(name);
        return All.FirstOrDefault(m => Plain(m.Name) == plain);
    }

    /// <summary>ACE's <c>CalcNumUnits</c> in single precision: <c>1 + floor(skill / 194 * workmanship * (1 + 0.25 * augs))</c>.</summary>
    public static int CalcNumUnits(int skill, float workmanship, int augs) => 1 + (int)Math.Floor(skill / 194.0f * workmanship * (1.0f + (0.25f * augs)));

    /// <summary>Her current Salvaging, 0 when the read model cannot say.</summary>
    public static int SkillOf(PlayerQualities qualities)
    {
        ArgumentNullException.ThrowIfNull(qualities);
        return SkillRules.TryCurrent(qualities, SalvagingSkill, Formula, SkillRules.UntrainedClass, out var value) ? (int)Math.Min(value, int.MaxValue) : 0;
    }

    private static string Plain(string name) => new([.. name.Where(c => c is not (' ' or '_')).Select(char.ToLowerInvariant)]);
}
