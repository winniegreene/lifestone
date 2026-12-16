using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Data.CharacterCreation;

namespace Lifestone.Client.Tests.Session.Scenarios;

/// <summary>
/// Dora as a copy of a climber (<see cref="DoraCopy"/>, docs/session.md section 219, "A copy of a climber"): the sheet the launcher writes, the plan built from it, the steps it asks of her ordinary
/// build (<see cref="DoraBuildSteps.Next"/>), and the field-by-field check of her Done step. The XpTable is the scripted tests' synthetic one; nothing here draws a creature or needs a backend.
/// </summary>
public sealed class DoraCopyTests
{
    private const uint Held = 0x01000000, Cloak = 0x08000000, Chest = 0x00000200;
    private const uint Wand = 46128, Mantle = 44853, Taper = 20631, Untrained = 21;
    private const uint SourceGuid = 0x50000184, WandGuid = 0x8000163D, CloakGuid = 0x80001700;
    private static readonly XpTableData Xp = StandInStatsTests.SyntheticTable();

    /// <summary>Her creation: War Magic specialised and Life Magic trained at creation; Item Enchantment left to the levels' credits at 8.</summary>
    private static readonly MageTemplate.ClimberCreationPlan Creation = new(
        52, [new MageTemplate.ClimberPick(MageTemplate.WarMagic, 3, 20), new MageTemplate.ClimberPick(MageTemplate.LifeMagic, 2, 8)], [new MageTemplate.ClimberUnpaid(MageTemplate.ItemEnchantment, 2, 8, 0)]);

    /// <summary>A climber's sheet: Aluvian innate attributes summing to 330, spent experience off any rank boundary, a wand and a cloak worn, tapers carried, the heritage's innate augmentation.</summary>
    private static DoraCopySheet Source => new("Qwinnie", SourceGuid, 86, 697_544_401, 2_307_414, 5)
    {
        Attributes = [.. CharacterBuild.AttributeNames.Select(a => new DoraCopyStat(a.Id, a.Id is 2 or 5 or 6 ? 100u : 10u, 130, 1_000_000 + a.Id))],
        Vitals = [new DoraCopyStat(MageTemplate.MaxHealth, 0, 135, 2_000_001), new DoraCopyStat(MageTemplate.MaxStamina, 0, 130, 2_000_003), new DoraCopyStat(MageTemplate.MaxMana, 0, 143, 2_000_005)],
        Skills =
        [
            new DoraCopyStat(MageTemplate.WarMagic, 10, 181, 59_261_618, 3), new DoraCopyStat(MageTemplate.LifeMagic, 10, 181, 59_000_001, 2),
            new DoraCopyStat(MageTemplate.ItemEnchantment, 5, 114, 9_000_000, 2), new DoraCopyStat(Untrained, 0, 0, 0, 1),
        ],
        Spells = [27, 28, 29, 28],
        Worn = [new DoraCopyItem(WandGuid, Wand, "Minor Smoldering Atlan Wand", Held), new DoraCopyItem(CloakGuid, Mantle, "Bordered Cloak", Cloak)],
        Supplies = [new DoraCopySupply(Taper, "Prismatic Taper", 1493), new DoraCopySupply(686, "Copper Scarab", 50)],
        Augmentations = new Dictionary<string, long> { ["int 326"] = 1 },
    };

    private static DoraBuildPlan Plan => DoraCopy.Plan(Source, Creation, 330, "tusker-armory");

    [Fact]
    public void The_plan_is_the_source_sheet_to_the_point()
    {
        var plan = Plan;

        Assert.Equal(Source.Attributes.ToDictionary(a => a.Id, a => a.Init), plan.Build.Start);
        Assert.Equal((86, 697_544_401L, "tusker-armory"), (plan.Level, plan.TotalXp, plan.GroundKey));
        Assert.Equal(Source.Attributes.Count + Source.Vitals.Count + 3, plan.Raises.Count); // the untrained skill is not raised
        Assert.Equal(59_261_618u, plan.Spent![(MageStatKind.Skill, MageTemplate.WarMagic)]);
        Assert.True(plan.Raises.Single(r => r.Id == MageTemplate.WarMagic && r.Kind == MageStatKind.Skill).Specialized);
        Assert.Equal([new CreditLine(MageTemplate.ItemEnchantment, 8)], plan.Train); // trained by the source, not by her creation: her credits buy it at the creation's price
        Assert.Equal([Untrained], plan.Untrained);
        Assert.Equal([27u, 28u, 29u], plan.Spells);
        Assert.Equal([(Taper, 1493, false), (686u, 50, false)], plan.Items.Select(i => (i.Wcid, i.Count, i.Supply))); // the source's counts, not her supply fit
        Assert.Empty(plan.Outfit);
        Assert.Equal(0u, plan.CasterWcid);
        Assert.Equal(Source.Worn, plan.Clones);
        Assert.Contains("a copy of Qwinnie (0x50000184): 2 worn items cloned", plan.Describe(), StringComparison.Ordinal);
    }

    public static TheoryData<string, string> Refusals() => new()
    {
        { "specialised", "TODO(dora-copy-specialise)" },
        { "under-creation", "her creation trains Life Magic" },
        { "augmented", "TODO(dora-copy-augmentations): Qwinnie holds int 218 = 1" },
        { "luminance", "TODO(dora-copy-augmentations): Qwinnie holds int64 6 = 1000" },
        { "over-credits", "over the heritage's 330" },
    };

    [Theory]
    [MemberData(nameof(Refusals))]
    public void A_source_no_build_of_hers_can_copy_is_refused_by_name(string kind, string why)
    {
        var s = Source;
        var sheet = kind switch
        {
            "specialised" => s with { Skills = [.. s.Skills.Select(k => k.Id == MageTemplate.LifeMagic ? k with { Class = 3 } : k)] },
            "under-creation" => s with { Skills = [.. s.Skills.Select(k => k.Id == MageTemplate.LifeMagic ? k with { Class = 1 } : k)] },
            "augmented" => s with { Augmentations = new Dictionary<string, long> { ["int 326"] = 1, ["int 218"] = 1 } },
            "luminance" => s with { Augmentations = new Dictionary<string, long> { ["int64 6"] = 1000 } },
            _ => s with { Attributes = [.. s.Attributes.Select(a => a with { Init = 100 })] },
        };

        var refused = Assert.Throws<ArgumentException>(() => DoraCopy.Plan(sheet, Creation, 330, "tusker-armory"));
        Assert.Contains(why, refused.Message, StringComparison.Ordinal);
    }

    /// <summary>Dora with the copy's level, skills, raises to the source's experience, spells and clones worn, but <paramref name="warSpent"/> on War Magic.</summary>
    private static DoraSnapshot Her(uint warSpent, IReadOnlyList<DoraHeld> held, IReadOnlyDictionary<uint, uint>? cloned)
    {
        var plan = Plan;
        var stats = plan.Raises.ToDictionary(r => (r.Kind, r.Id), r => new DoraStat(r.Ranks, plan.Spent![(r.Kind, r.Id)], false));
        stats[(MageStatKind.Skill, MageTemplate.WarMagic)] = new DoraStat(181, warSpent, false);
        stats[(MageStatKind.Skill, Untrained)] = new DoraStat(0, 0, true);
        return new DoraSnapshot(86, plan.TotalXp, Source.AvailableXp, 5, plan.Build.Start.ToDictionary(), stats, [], 3, held, Cloned: cloned);
    }

    private static readonly DoraHeld WandClone = new(0x80009001, Wand, 1, Held, Held), CloakClone = new(0x80009002, Mantle, 1, Cloak, Cloak);
    private static readonly DoraHeld Tapers = new(0x80009003, Taper, 1493, 0, 0), Scarabs = new(0x80009004, 686, 50, 0, 0);
    private static readonly Dictionary<uint, uint> Clones = new() { [WandGuid] = WandClone.Guid, [CloakGuid] = CloakClone.Guid };

    [Fact]
    public void A_raise_ends_at_the_source_experience_not_at_its_ranks()
    {
        // She has War Magic's 181 ranks, and 1,618 experience short of the source's: a rank boundary is not a copy.
        var step = DoraBuildSteps.Next(Plan, Xp, Her(59_260_000, [WandClone, CloakClone, Tapers, Scarabs], Clones));

        Assert.Equal(DoraStepKind.Raise, step.Kind);
        Assert.Equal(1_618, step.Amount);
        Assert.Contains("to 59,261,618 spent, Qwinnie's", step.Label, StringComparison.Ordinal);

        var over = DoraBuildSteps.Next(Plan, Xp, Her(59_300_000, [WandClone, CloakClone, Tapers, Scarabs], Clones));
        Assert.Equal(DoraStepKind.Recreate, over.Kind); // experience above the source's cannot be taken back
    }

    public static TheoryData<string, DoraStepKind, uint, uint> CloneCases() => new()
    {
        { "none-cloned", DoraStepKind.Clone, WandGuid, Held },
        { "wand-in-pack", DoraStepKind.Wield, 0x80009001, Held },
        { "starter-in-hand", DoraStepKind.Unwield, 0x80000001, 0 },
        { "cloak-in-pack", DoraStepKind.Wear, 0x80009002, Cloak },
        { "tapers-short", DoraStepKind.Spawn, 0, 0 },
        { "whole", DoraStepKind.Done, 0, 0 },
    };

    [Theory]
    [MemberData(nameof(CloneCases))]
    public void Each_worn_item_is_cloned_then_put_in_the_source_slot(string state, DoraStepKind kind, uint item, uint mask)
    {
        var starter = new DoraHeld(0x80000001, 12748, 1, Held, Held);
        var (held, cloned) = state switch
        {
            "none-cloned" => ((IReadOnlyList<DoraHeld>)[Tapers, Scarabs], (IReadOnlyDictionary<uint, uint>?)null),
            "wand-in-pack" => ([WandClone with { Location = 0 }, CloakClone, Tapers, Scarabs], Clones),
            "starter-in-hand" => ([starter, WandClone with { Location = 0 }, CloakClone, Tapers, Scarabs], Clones),
            "cloak-in-pack" => ([WandClone, CloakClone with { Location = 0 }, Tapers, Scarabs], Clones),
            "tapers-short" => ([WandClone, CloakClone, Tapers with { Stack = 1000 }, Scarabs], Clones),
            _ => ([WandClone, CloakClone, Tapers, Scarabs], Clones),
        };

        var step = DoraBuildSteps.Next(Plan, Xp, Her(59_261_618, held, cloned));

        Assert.Equal(kind, step.Kind);
        if (kind is DoraStepKind.Clone or DoraStepKind.Wield or DoraStepKind.Unwield or DoraStepKind.Wear)
        {
            Assert.Equal((item, mask), (step.Item, step.Mask));
        }

        if (kind == DoraStepKind.Spawn)
        {
            Assert.Equal((Taper, 493L), (step.Id, step.Amount));
        }
    }

    [Fact]
    public void A_clone_she_does_not_hold_is_a_fault()
    {
        var step = DoraBuildSteps.Next(Plan, Xp, Her(59_261_618, [CloakClone, Tapers, Scarabs], Clones));

        Assert.Equal(DoraStepKind.Fault, step.Kind);
        Assert.Contains("is not among what she holds", step.Label, StringComparison.Ordinal);
    }

    [Fact]
    public void Experience_her_casts_earned_by_use_stands_when_every_point_is_accounted_for()
    {
        // ACE Proficiency.OnSuccessUse: 300 points into a skill add 330 to her total, the 30 unspent. Live: Life Magic and Mana Conversion +300 each, total +660, unspent +60.
        var her = Source with { Name = "Dora", Guid = 0x5000018E, Augmentations = null };
        DoraCopySheet Used(long total, long unspent) => her with
        {
            TotalXp = her.TotalXp + total,
            AvailableXp = her.AvailableXp + unspent,
            Skills = [.. her.Skills.Select(k => k.Id is MageTemplate.LifeMagic or MageTemplate.ItemEnchantment ? k with { Spent = k.Spent + 300 } : k)],
        };

        Assert.Empty(DoraCopy.Compare(Source, Used(660, 60)));
        Assert.Equal(["experience gained by use: source 660 in her stats and unspent, Dora 661 in her total"], DoraCopy.Compare(Source, Used(661, 60)).Select(d => d.Text));
        Assert.Equal(["unspent experience: source 8737107, Dora 8737106"], DoraCopy.Compare(Source with { AvailableXp = 8_737_107 }, her with { AvailableXp = 8_737_106 }).Select(d => d.Text));
    }

    [Fact]
    public void The_compare_names_every_field_that_differs()
    {
        var her = Source with { Name = "Dora", Guid = 0x5000018E, Augmentations = null };
        Assert.Empty(DoraCopy.Compare(Source, her)); // name, guid and an unread augmentation list are not compared

        var off = her with
        {
            TotalXp = her.TotalXp - 1,
            Attributes = [.. her.Attributes.Select(a => a.Id == 1 ? a with { Init = 11 } : a)],
            Vitals = [.. her.Vitals.Select(v => v.Id == MageTemplate.MaxMana ? v with { Spent = 1 } : v)],
            Skills = [.. her.Skills.Where(k => k.Id != MageTemplate.ItemEnchantment).Select(k => k.Id == MageTemplate.WarMagic ? k with { Ranks = 180 } : k)],
            Spells = [27, 28, 30],
            Worn = [her.Worn[0] with { Slot = Chest }, her.Worn[1]],
            Supplies = [her.Supplies[0] with { Count = 1 }],
        };

        Assert.Equal(
            [
                "total experience: source 697544401, Dora 697544400",
                "attribute Strength innate: source 10, Dora 11",
                "vital Max Mana experience: source 2000005, Dora 1",
                "skill Item Enchantment class: source 2, Dora 1",
                "skill War Magic ranks: source 181, Dora 180",
                "spells: source 1 she lacks (29), Dora lacks them",
                "spells: source lacks them, Dora 1 more (30)",
                "worn: source Minor Smoldering Atlan Wand (46128) at 0x1000000, Dora Minor Smoldering Atlan Wand (46128) at 0x200",
                "supply Copper Scarab (686): source 50, Dora 0",
                "supply Prismatic Taper (20631): source 1493, Dora 1",
            ],
            DoraCopy.Compare(Source, off).Select(d => d.Text));

        var augmented = DoraCopy.Compare(Source, her with { Augmentations = new Dictionary<string, long>() });
        Assert.Equal(["augmentation int 326: source 1, Dora 0"], augmented.Select(d => d.Text));
    }

    [Fact]
    public void Dora_never_banks_with_the_buff_bot_and_the_climbers_do()
    {
        Assert.False(Policies.TestClimber().BanksWithBuffBot);
        Assert.True(Policies.ModelClimber().BanksWithBuffBot);
        Assert.True(Policies.Climber().BanksWithBuffBot);
        Assert.False(CharacterPolicy.Other.BanksWithBuffBot);
    }

    [Fact]
    public void The_sheet_reads_the_launcher_json_and_names_a_missing_field()
    {
        const string json = """
            {"name":"Qwinnie","guid":1342177668,"level":86,"totalXp":697544401,"availableXp":2307414,"skillCredits":5,
             "attributes":[{"id":1,"init":10,"ranks":139,"spent":100}],"vitals":[{"id":5,"init":0,"ranks":143,"spent":7}],
             "skills":[{"id":34,"class":3,"init":10,"ranks":181,"spent":59261618}],"spells":[27,28],
             "worn":[{"guid":2147489341,"wcid":416,"type":2,"name":"Chainmail Pauldrons","slot":2048,"enchantments":8,"spells":[],"rows":{"int 1":"2"}}],
             "supplies":[{"wcid":20631,"name":"Prismatic Taper","count":1493}],"augmentations":{"int 326":1}}
            """;

        var sheet = DoraCopySheet.Parse(json);

        Assert.Equal(("Qwinnie", 0x50000184u, 86, 697_544_401L, 2_307_414L, 5), (sheet.Name, sheet.Guid, sheet.Level, sheet.TotalXp, sheet.AvailableXp, sheet.SkillCredits));
        Assert.Equal(new DoraCopyStat(34, 10, 181, 59_261_618, 3), sheet.Skills.Single());
        Assert.Equal(new DoraCopyItem(2147489341, 416, "Chainmail Pauldrons", 2048), sheet.Worn.Single());
        Assert.Equal(1, sheet.Augmentations!["int 326"]);
        var missing = Assert.Throws<FormatException>(() => DoraCopySheet.Parse(json.Replace("\"supplies\"", "\"stock\"", StringComparison.Ordinal)));
        Assert.Contains("\"supplies\"", missing.Message, StringComparison.Ordinal);
    }
}
