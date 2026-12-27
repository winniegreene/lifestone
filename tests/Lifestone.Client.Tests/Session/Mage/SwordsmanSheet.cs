using System.Collections.Immutable;
using Lifestone.Client.Session.Contracts;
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

    /// <summary>His starter pack, as <c>PlayerFactory</c> leaves it: everything in the pack, nothing wielded.</summary>
    public static void StarterPack(HandsServer hands)
    {
        foreach (var item in new[] { HandItem.TrainingDirk, HandItem.RoundShield, HealingKit, HandItem.TrainingWand, FociOfArtifice, LeadScarabs, PrismaticTapers })
        {
            hands.Give(item);
        }
    }
}
