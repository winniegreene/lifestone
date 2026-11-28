using System.Collections.Immutable;
using DatReaderWriter.Enums;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Data.Magic;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The armour sheet's numbers (<see cref="ArmourSheet"/>). What these prove: each part's armour against each type is <see cref="ArmorReport"/>'s own number on the same pieces and lines (ArmourBaseTests' robe under her spells and the
/// leather set), a piece not examined leaves its parts unread and no other, a worn piece's effects are exactly the registry entries it cast, and a carried piece's spells become equip enchantments only where a table holds the value.
/// </summary>
public sealed class ArmourSheetTests
{
    private const uint Robe = 0x80009ED3, Gauntlets = 0x80009ED5, Helm = 0x80009ED7;
    private const uint ImpenII = 1482, ImpenIV = 1484, BludgeonBaneIV = 1514;
    private const uint E = IdentifyResponseMsg.ItemEnchantmentBit;

    private static Appraisal Appraised(uint guid, int armour, float bludgeon, uint[] book, ushort highlight = 0) => new(
        new IdentifyResponseMsg(
            guid,
            IdentifyResponseFlags.IntStatsTable | IdentifyResponseFlags.SpellBook | IdentifyResponseFlags.ArmorProfile,
            true,
            new Dictionary<uint, int> { [28] = armour, [5] = 200, [107] = 1000, [108] = 1000 }.ToImmutableDictionary(),
            ImmutableDictionary<uint, long>.Empty,
            ImmutableDictionary<uint, bool>.Empty,
            ImmutableDictionary<uint, double>.Empty,
            ImmutableDictionary<uint, string>.Empty,
            ImmutableDictionary<uint, uint>.Empty,
            [.. book],
            new AppraisalArmorProfile(1.2f, 0.8f, bludgeon, 0.6f, 0.5f, 1f, 0.4f, 1f),
            null,
            null,
            null,
            highlight == 0 ? null : new AppraisalBitfield(highlight, highlight),
            null,
            null,
            null),
        1,
        0);

    /// <summary>ArmourBaseTests' robe as run 6 read it: her Impenetrability IV and Bludgeon Bane IV over its own Impenetrability II, and the gauntlets at their shop numbers.</summary>
    private static List<WornPiece> RobeSet() =>
    [
        new(Robe, "Pathwarden Robe", 0x4, 0x7F01, 0x17F00, Appraised(Robe, 150, 1.75f, [ImpenII, ImpenII | E, ImpenIV | E, BludgeonBaneIV | E], highlight: 0x1 | 0x8)),
        new(Gauntlets, "Pathwarden Gauntlets", 0x2, 0x20, 0x8000, Appraised(Gauntlets, 120, 1f, [])),
    ];

    /// <summary>The blacksmith's set at its shop numbers (ArmourBaseTests' <c>Leather</c>).</summary>
    private static List<WornPiece> Leather() =>
        [.. LeatherSet.Default!.Pieces.Select((p, i) => new WornPiece(0x80000300 + (uint)i, p.Name, 0x2, p.Locations, p.Coverage, Appraised(0x80000300 + (uint)i, p.ArmourLevel, 1f, [])))];

    public static TheoryData<string, int, int, int> Sets => new()
    {
        { "robe", 0, 0, 0 }, // bare of her lines
        { "robe", 4, 3, 3 }, // the Lodge gate's floor (ArmourBaseTests)
        { "robe", 7, 6, 6 },
        { "leather", 0, 0, 0 },
        { "leather", 4, 4, 4 },
    };

    [Theory]
    [MemberData(nameof(Sets))]
    public void Each_parts_armour_against_each_type_is_the_armour_reports_own_number_on_the_same_pieces_and_lines(string set, int armorSelf, int impenetrability, int bane)
    {
        var worn = set == "robe" ? RobeSet() : Leather();
        double body = ArmorReport.ArmorSelfAt(armorSelf), impen = ArmorReport.ImpenetrabilityAt(impenetrability), baneValue = ArmorReport.BaneAt(bane);
        foreach (var (_, type) in ArmourSheet.DamageTypes)
        {
            var read = ArmorReport.Read(worn, type, out var unread);
            Assert.Equal(0, unread);
            var weighed = 0.0;
            foreach (var (_, coverage, share) in ArmorReport.HitShares)
            {
                var cell = ArmourSheet.Part(worn, coverage, type, body, 0.5, (_, _) => (impen, baneValue));
                Assert.Equal(ArmorReport.PartArmour(read, coverage, body, impen, baneValue), cell.Factor!.Value, 12);
                Assert.Equal(ArmorReport.PartArmourLevel(read, coverage, body, impen, baneValue), cell.Now!.Value, 9);
                Assert.Equal((body, ArmorReport.FactorOf(body), 0.5, 0), (cell.Bare, cell.BareFactor, cell.Resist, cell.Unread));
                weighed += share * cell.Factor.Value;
            }

            Assert.Equal(ArmorReport.ArmourFactor(read, body, impen, baneValue), weighed, 12);
        }
    }

    [Fact]
    public void A_covering_piece_not_examined_leaves_its_parts_unread_and_every_other_part_read()
    {
        List<WornPiece> worn = [.. RobeSet(), new(Helm, "Pathwarden Helm", 0x2, 0x1, 0x4000, null)];
        var head = ArmorReport.HitShares.Single(p => p.Part == "head");
        var hand = ArmorReport.HitShares.Single(p => p.Part == "hand");
        var unread = ArmourSheet.Part(worn, head.Coverage, 0x4, 50, 1, (_, _) => (0, 0));
        Assert.Equal((null, null, 1), (unread.Now, unread.Factor, unread.Unread));
        Assert.Equal(50, unread.Bare); // the body armour is hers, never the pieces'
        Assert.NotNull(ArmourSheet.Part(worn, hand.Coverage, 0x4, 50, 1, (_, _) => (0, 0)).Factor);
        Assert.Null(ArmourSheet.LevelNow(worn[2], (_, _) => (0, 0)));
    }

    [Fact]
    public void A_pieces_level_now_and_its_share_of_a_part_count_the_ledgers_impenetrability_on_it_alone()
    {
        var worn = RobeSet();
        (double, double) Lines(uint piece, uint type) => piece == Robe ? (ArmorReport.ImpenetrabilityAt(4), 0) : (0, 0);

        // the robe's own 50, with her Impenetrability IV (100) over its own II (50); the gauntlets' 120 with nothing on them
        Assert.Equal(50 + ArmorReport.ImpenetrabilityAt(4), ArmourSheet.LevelNow(worn[0], Lines));
        Assert.Equal(120, ArmourSheet.LevelNow(worn[1], Lines));

        var hand = ArmourSheet.PartShares(worn[1], worn, 20, Lines).Single(); // the robe covers no hand: 120 of 20 + 120
        Assert.Equal(("hand", 120.0 / 140.0), (hand.Part, hand.Share!.Value));
        var robe = ArmourSheet.PartShares(worn[0], worn, 20, Lines);
        Assert.Equal(["head", "chest", "abdomen", "upper_arm", "lower_arm", "upper_leg", "lower_leg", "foot"], robe.Select(r => r.Part));
        Assert.All(robe, r => Assert.Equal(150.0 / 170.0, r.Share!.Value, 12));
    }

    private const uint Her = 0x50000001, Coat = 0x80001001, Ring = 0x80001002;

    private static EnchantmentDesc Ench(ushort spell, ushort category, uint caster, uint type, uint key, float value) =>
        new(spell, 1, category, 0, 100, 0, -1, caster, 0, 0, 0, type, key, value, 0, EnchantmentBucket.Additive);

    private static PlayerQualities Her100()
    {
        var q = new PlayerQualities();
        for (uint id = 1; id <= 6; id++)
        {
            q.Attributes[id] = new AttributeDesc(id, 0, 100, 0);
        }

        q.Vitals[1] = new VitalDesc(1, 0, 0, 0, 50);
        q.Vitals[3] = new VitalDesc(3, 0, 0, 0, 100);
        q.Vitals[5] = new VitalDesc(5, 0, 0, 0, 100);
        q.Skills[MageTemplate.WarMagic] = new SkillDesc(MageTemplate.WarMagic, 0, 0, 2, 0, 0, 0, 0);
        q.IsKnown = true;
        return q;
    }

    [Fact]
    public void A_worn_pieces_effects_are_the_stats_its_own_registry_entries_change_and_nothing_she_cast()
    {
        var q = Her100();

        // the stated registry: the coat cast Strength +10, Self +20 and War Magic +15 on her; her own Strength +5 (another category, so both stand) and the ring's Focus +8
        ImmutableArray<EnchantmentDesc> registry =
        [
            Ench(1, 1, Coat, 0x9001, 1, 10),
            Ench(2, 2, Coat, 0x9001, 6, 20),
            Ench(3, 3, Her, 0x9001, 1, 5),
            Ench(4, 4, Coat, 0x9010, MageTemplate.WarMagic, 15),
            Ench(5, 5, Ring, 0x9001, 5, 8),
        ];
        q.Enchantments = registry;

        // War Magic is (Focus + Self) / 4 (QualitiesSkills' formula): (100 + 120) / 4 - (100 + 100) / 4 = 5, plus the coat's own 15. Mana's maximum adds Self: 120 - 100
        Assert.Equal(
            [new StatDelta("Strength", 10), new StatDelta("Self", 20), new StatDelta("Max Mana", 20), new StatDelta("skill 34", 20)],
            ArmourSheet.Deltas(q, null, registry, ArmourSheet.Without(registry, new HashSet<uint> { Coat })));
        Assert.Equal(
            [new StatDelta("Focus", 8), new StatDelta("skill 34", 2)], // (108 + 120) / 4 = 57 against 55
            ArmourSheet.Deltas(q, null, registry, ArmourSheet.Without(registry, new HashSet<uint> { Ring })));
        Assert.Empty(ArmourSheet.Deltas(q, null, registry, ArmourSheet.Without(registry, new HashSet<uint> { 0x80001003 }))); // a piece that cast nothing
    }

    [Fact]
    public void A_carried_pieces_spells_become_equip_enchantments_only_where_a_table_holds_the_value()
    {
        const uint StrengthVIII = 4325, ImpenVIII = 4407, Unknown = 999_999; // BuffStatMods: Incantation of Strength Self (0x9001, key 1); Incantation of Impenetrability (on the item)
        var row = GearScore.StatOf(StrengthVIII)!.Value;
        var spells = new Dictionary<uint, SpellInfo> { [StrengthVIII] = WorldActionRig.Spell(StrengthVIII, SpellType.Enchantment) with { Category = 7, Power = 400 } };
        var unread = new List<uint>();
        var added = ArmourSheet.WearEnchantments(Ring, [StrengthVIII, ImpenVIII, Unknown], id => spells.GetValueOrDefault(id), unread);

        var e = Assert.Single(added);
        Assert.Equal((StrengthVIII, 7, 400u, Ring, row.Type, row.Key, (float)row.Value, -1.0, EnchantmentBucket.Additive), ((uint)e.SpellId, (int)e.SpellCategory, e.PowerLevel, e.Caster, e.StatModType, e.StatModKey, e.StatModValue, e.Duration, e.Bucket));
        Assert.Equal([Unknown], unread); // the Impenetrability is on the item (the parts read it); the unknown spell is named, not guessed

        unread.Clear();
        Assert.Empty(ArmourSheet.WearEnchantments(Ring, [StrengthVIII], _ => null, unread)); // no SpellTable: no category for the duel, so unread
        Assert.Equal([StrengthVIII], unread);

        var q = Her100();
        q.Enchantments = [];
        Assert.Equal([new StatDelta("Strength", (long)row.Value)], ArmourSheet.Deltas(q, null, [.. added], []));
    }
}
