using System.Collections.Immutable;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>The swordsman as he is created: the sheet of <see cref="CharacterRole.Fighter"/> and the starter pack that follows it (docs/hazzard.md, "What his credits buy").</summary>
internal static class SwordsmanSheet
{
    // SELECT object_Id, type, value FROM ace_world.weenie_properties_int WHERE object_Id IN (628, 691, 15269, 20631) AND type IN (1, 5, 19); the counts are starterGear.json's.
    public static readonly HandItem HealingKit = new("Handy Healing Kit", 628, 0x80, 0, 50) { Value = 10 };
    public static readonly HandItem FociOfArtifice = new("Foci of Artifice", 15269, 0x80, 0, 400) { Value = 500 };
    public static readonly HandItem LeadScarabs = new("Lead Scarab", 691, 0x1000, 0, 5 * 4) { Stack = 5, Value = 5 * 10 };
    public static readonly HandItem PrismaticTapers = new("Prismatic Taper", 20631, 0x1000, 0, 25 * 6) { Stack = 25, Value = 25 * 22 };

    /// <summary>The five plate pieces of the starting chest: types 9, 4, 5 and 28 of the same table, as <c>quests/pathwarden.json</c>'s <c>armour_plate_off</c> cites them.</summary>
    public static readonly IReadOnlyList<HandItem> Plate =
    [
        new("Pathwarden Plate Hauberk", 33597, 0x2, (EquipMask)0x1E00, 2500, ArmorLevel: 120) { Coverage = 0x3C00 },
        new("Pathwarden Plate Leggings", 33601, 0x2, (EquipMask)0x6000, 2000, ArmorLevel: 120) { Coverage = 0x300 },
        new("Pathwarden Helm", 33607, 0x2, (EquipMask)0x1, 600, ArmorLevel: 120) { Coverage = 0x4000 },
        new("Pathwarden Gauntlets", 33606, 0x2, (EquipMask)0x20, 900, ArmorLevel: 120) { Coverage = 0x8000 },
        new("Pathwarden Sollerets", 33605, 0x2, (EquipMask)0x100, 540, ArmorLevel: 120) { Coverage = 0x10000 },
    ];

    /// <summary>
    /// What he wears from the chest on: the plate over the shirt and the breeches he is created with (<c>HeadlessCharacter.Intent</c>'s first styles, by the dats' CharGen), each with its protections, its own spells and its mana. SELECT
    /// object_Id, type, value FROM ace_world.weenie_properties_float (types 13 to 19) and weenie_properties_int (types 1, 4, 5, 9, 19, 28, 107, 108); SELECT object_Id, spell FROM ace_world.weenie_properties_spell_book.
    /// </summary>
    public static readonly IReadOnlyList<HandItem> Worn =
    [
        .. Plate.Zip<HandItem, uint[], HandItem>([[1328, 1482], [1350, 1482], [1422, 1446, 1482], [1374, 1482], [1398, 1482]], (piece, own) => piece with
        {
            Protections = [1.3f, 1f, 1f, 0.4f, 0.4f, 0.6f, 1f, 0.4f],
            Spells = own,
            Ints = new Dictionary<uint, int> { [107] = 1000, [108] = 1000 },
        }),
        new("Shirt", 130, 0x4, (EquipMask)0x1E, 75, ArmorLevel: 0) { Coverage = 0x68, Value = 15, Protections = [0.8f, 0.8f, 1f, 0.2f, 0.2f, 0.1f, 1f, 0.2f] },
        new("Wide Breeches", 2604, 0x4, (EquipMask)0x44, 90, ArmorLevel: 0) { Coverage = 0x13, Value = 20, Protections = [0.8f, 0.8f, 1f, 0.2f, 0.2f, 0.1f, 1f, 0.2f] },
    ];

    /// <summary>The shield of his starter pack with its protections (weenie 93; the same tables).</summary>
    public static readonly HandItem Shield = HandItem.RoundShield with { Protections = [1f, 0.8f, 1.2f, 0.6f, 0.6f, 1f, 1f, 0.6f] };

    /// <summary>His description at <paramref name="level"/>, with nothing raised, nothing held and <paramref name="coins"/> pyreals.</summary>
    public static PlayerDescriptionMsg Description(int level = 1, long experience = 0, int coins = 0)
    {
        var role = CharacterRole.Fighter;
        var a = role.CreationAttributes;
        return new PlayerDescriptionMsg
        {
            IntProperties = ImmutableDictionary<uint, int>.Empty.Add(PlayerQualities.LevelProperty, level).Add(PlayerQualities.CoinValueProperty, coins),
            Int64Properties = ImmutableDictionary<uint, long>.Empty.Add(PlayerQualities.TotalExperienceProperty, experience).Add(PlayerQualities.AvailableExperienceProperty, experience),
            Attributes = [new(1, 0, a.Strength, 0), new(2, 0, a.Endurance, 0), new(3, 0, a.Quickness, 0), new(4, 0, a.Coordination, 0), new(5, 0, a.Focus, 0), new(6, 0, a.Self, 0)],
            Vitals = [new(1, 0, 0, 0, a.Endurance / 2), new(3, 0, 0, 0, a.Endurance), new(5, 0, 0, 0, a.Self)],
            Skills =
            [
                .. role.SpecializedAtCreation.Select(s => new SkillDesc(s, 0, 1, SkillRules.SpecializedClass, 0, 10, 0, 0)),
                .. role.TrainedAtCreation.Select(s => new SkillDesc(s, 0, 1, SkillRules.TrainedClass, 0, 5, 0, 0)),
            ],
        };
    }

    /// <summary>His sheet at level 12 under the buff bot's round, folded into the numbers themselves: 61 health, 82 stamina and Healing 161 (tools/fight-sim.ps1, his <c>her</c> at 12).</summary>
    public static PlayerDescriptionMsg Grown(int coins = 0, int level = 12) => Description(level, coins: coins) with
    {
        Attributes = [new(1, 0, 161, 0), new(2, 0, 71, 0), new(3, 0, 68, 0), new(4, 0, 159, 0), new(5, 0, 150, 0), new(6, 0, 60, 0)],
        Vitals = [new(1, 25, 0, 0, 61), new(3, 11, 0, 0, 82), new(5, 0, 0, 0, 60)],
        Skills = [.. Description().Skills.Select(s => s.Id == FighterTemplate.Healing ? s with { Ranks = 53 } : s)],
    };

    /// <summary><paramref name="sheet"/> with <paramref name="max"/> Self, and so with as much mana at most, of which <paramref name="now"/> are left (null: all).</summary>
    public static PlayerDescriptionMsg WithMana(PlayerDescriptionMsg sheet, uint max, uint? now = null) => sheet with
    {
        Attributes = [.. sheet.Attributes.Select(a => a.Id == MageTemplate.Self ? a with { Start = max } : a)],
        Vitals = [.. sheet.Vitals.Select(v => v.Id == MageTemplate.MaxMana ? v with { Current = now ?? max } : v)],
    };

    /// <summary>What the lines of his kits and drinks keep on this sheet, beside the kit of his starter pack: no trip is for them and no sale takes one (values and burdens: <c>healers.json</c>).</summary>
    public static void Supplies(HandsServer hands, int kits = 6)
    {
        for (var i = 0; i < kits; i++)
        {
            hands.Give(new HandItem("Adept Healing Kit", 629, 0x80, 0, 50) { Value = 50 });
        }

        hands.Give(new HandItem("Stamina Tincture", 27326, 0x20, 0, 2 * 50) { Stack = 2, Value = 2 * 100 });
        hands.Give(new HandItem("Potion of Healing", 377, 0x20, 0, 15) { Value = 170 });
    }

    /// <summary>His starter pack, as <c>PlayerFactory</c> leaves it: everything in the pack, nothing wielded.</summary>
    public static void StarterPack(HandsServer hands)
    {
        foreach (var item in new[] { HandItem.TrainingDirk, HandItem.RoundShield, HealingKit, HandItem.TrainingWand, FociOfArtifice, LeadScarabs, PrismaticTapers })
        {
            hands.Give(item);
        }
    }
}
