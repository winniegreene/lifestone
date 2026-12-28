using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Data.CharacterCreation;
using Lifestone.ServerTools;

namespace Lifestone.Client.Tests.Session.Scenarios;

/// <summary>
/// A character loaded from a file (<see cref="DoraCopy"/>, docs/character-file.md, docs/session.md section 219, "A copy of a climber"): the file as the reader parses it, the plan built from it, the steps it asks of her
/// ordinary build (<see cref="DoraBuildSteps.Next"/>), the clear of what the file does not hold, and the field-by-field check of her Done step. The XpTable is the scripted tests' synthetic one; nothing here draws a
/// creature or needs a backend.
/// </summary>
public sealed class DoraCopyTests
{
    private const uint Held = 0x01000000, Cloak = 0x08000000, Chest = 0x00000200;
    private const uint Wand = 46128, Mantle = 44853, Taper = 20631, Scarab = 686, PackWcid = 5000, Untrained = 21;
    private const uint SourceGuid = 0x50000184, WandGuid = 0x8000163D, CloakGuid = 0x80001700, TaperGuid = 0x80002002, PackGuid = 0x80002000, ScarabGuid = 0x80002001;
    private static readonly XpTableData Xp = StandInStatsTests.SyntheticTable();

    /// <summary>Her creation: War Magic specialised and Life Magic trained at creation; Item Enchantment left to the levels' credits at 8.</summary>
    private static readonly MageTemplate.ClimberCreationPlan Creation = new(
        52, [new MageTemplate.ClimberPick(MageTemplate.WarMagic, 3, 20), new MageTemplate.ClimberPick(MageTemplate.LifeMagic, 2, 8)], [new MageTemplate.ClimberUnpaid(MageTemplate.ItemEnchantment, 2, 8, 0)]);

    private static ItemRow Int(ushort id, long value) => new(ItemRowKind.Int, id, value);

    /// <summary>The file's items in the order a load builds them: tapers in the main pack, a side pack, scarabs in it, then the wand and the cloak worn.</summary>
    private static readonly CharacterItem[] Items =
    [
        new(TaperGuid, Taper, 32, "Prismatic Taper", CharacterItemPlace.Main, SourceGuid, 0, false, 0, [Int(12, 1493), new ItemRow(ItemRowKind.Iid, 2, SourceGuid)]),
        new(PackGuid, PackWcid, 21, "Pack", CharacterItemPlace.Main, SourceGuid, 0, true, 0, [Int(5, 300)]),
        new(ScarabGuid, Scarab, 32, "Copper Scarab", CharacterItemPlace.Pack, PackGuid, 0, false, 0, [Int(12, 50)]),
        new(WandGuid, Wand, 35, "Minor Smoldering Atlan Wand", CharacterItemPlace.Worn, 0, Held, false, 0, [Int(10, Held), new ItemRow(ItemRowKind.Iid, 3, SourceGuid), new ItemRow(ItemRowKind.Spell, 2783, Real: 2)]),
        new(CloakGuid, Mantle, 2, "Bordered Cloak", CharacterItemPlace.Worn, 0, Cloak, false, 1, [Int(10, Cloak)]),
    ];

    /// <summary>A climber's file: Aluvian innate attributes summing to 330, spent experience off any rank boundary, a wand and a cloak worn, tapers and a pack of scarabs carried, the heritage's innate augmentation.</summary>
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
        Items = Items,
        Worn = [.. Items.Where(i => i.Place == CharacterItemPlace.Worn).Select(i => new DoraCopyItem(i.Guid, i.Wcid, i.Name, i.Slot))],
        Supplies = DoraCopySheet.SuppliesOf(Items),
        Carried = DoraCopySheet.CarriedOf(Items.Where(i => i.Place != CharacterItemPlace.Worn).Select(i => (i.Wcid, i.Stack))),
        Augmentations = new Dictionary<string, long> { ["int 326"] = 1 },
    };

    private static DoraBuildPlan Plan => DoraCopy.Plan(Source, Creation, 330, "tusker-armory");

    [Fact]
    public void The_plan_is_the_source_sheet_to_the_point_and_builds_every_item_of_the_file()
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
        Assert.Empty(plan.Items); // no supply line is granted by count: the tapers and scarabs are items of the file
        Assert.Empty(plan.Outfit);
        Assert.Equal(0u, plan.CasterWcid);
        Assert.Equal(Items, plan.Built);
        Assert.Contains("a copy of Qwinnie (0x50000184): 5 items built from the file's rows (2 worn: Minor Smoldering Atlan Wand at 0x1000000, Bordered Cloak at 0x8000000)", plan.Describe(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_copy_trains_skills_learned_outside_the_creation_plan_before_spending_the_saved_xp()
    {
        var sheet = Source with
        {
            Skills = [.. Source.Skills,
                new DoraCopyStat(MageTemplate.MeleeDefense, 5, 120, 12_345_678, 2),
                new DoraCopyStat(MageTemplate.Lockpick, 5, 0, 0, 2),
                new DoraCopyStat(MageTemplate.Alchemy, 0, 0, 0, 1)],
        };
        var plan = DoraCopy.Plan(sheet, Creation, 330, "tusker-armory", trainedCost: id => id switch
        {
            MageTemplate.MeleeDefense => 10,
            MageTemplate.Lockpick => 6,
            _ => throw new InvalidOperationException("Only additional trained skills need a price."),
        });

        Assert.Equal([new CreditLine(MageTemplate.ItemEnchantment, 8), new CreditLine(MageTemplate.MeleeDefense, 10),
            new CreditLine(MageTemplate.Lockpick, 6)], plan.Train);
        Assert.Equal(12_345_678u, plan.Spent![(MageStatKind.Skill, MageTemplate.MeleeDefense)]);
        Assert.Contains(MageTemplate.Alchemy, plan.Untrained);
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

    /// <summary>Dora with the copy's level, skills, raises to the source's experience and spells, but <paramref name="warSpent"/> on War Magic.</summary>
    private static DoraSnapshot Her(uint warSpent, IReadOnlyList<DoraHeld> held, IReadOnlyDictionary<uint, uint>? built, IReadOnlyList<DoraClearLine>? clear = null)
    {
        var plan = Plan;
        var stats = plan.Raises.ToDictionary(r => (r.Kind, r.Id), r => new DoraStat(r.Ranks, plan.Spent![(r.Kind, r.Id)], false));
        stats[(MageStatKind.Skill, MageTemplate.WarMagic)] = new DoraStat(181, warSpent, false);
        stats[(MageStatKind.Skill, Untrained)] = new DoraStat(0, 0, true);
        return new DoraSnapshot(86, plan.TotalXp, Source.AvailableXp, 5, plan.Build.Start.ToDictionary(), stats, [], 3, held, Clear: clear, Built: built);
    }

    private static readonly DoraHeld TaperMade = new(0x80009003, Taper, 1493, 0, 0), PackMade = new(0x80009005, PackWcid, 1, 0, 0), ScarabMade = new(0x80009004, Scarab, 50, 0, 0);
    private static readonly DoraHeld WandMade = new(0x80009001, Wand, 1, Held, Held), CloakMade = new(0x80009002, Mantle, 1, Cloak, Cloak);
    private static readonly Dictionary<uint, uint> AllBuilt = new() { [TaperGuid] = TaperMade.Guid, [PackGuid] = PackMade.Guid, [ScarabGuid] = ScarabMade.Guid, [WandGuid] = WandMade.Guid, [CloakGuid] = CloakMade.Guid };

    [Fact]
    public void A_raise_ends_at_the_source_experience_not_at_its_ranks()
    {
        // She has War Magic's 181 ranks, and 1,618 experience short of the source's: a rank boundary is not a copy.
        var step = DoraBuildSteps.Next(Plan, Xp, Her(59_260_000, [TaperMade, PackMade, ScarabMade, WandMade, CloakMade], AllBuilt));

        Assert.Equal(DoraStepKind.Raise, step.Kind);
        Assert.Equal(1_618, step.Amount);
        Assert.Contains("to 59,261,618 spent, Qwinnie's", step.Label, StringComparison.Ordinal);

        var over = DoraBuildSteps.Next(Plan, Xp, Her(59_300_000, [TaperMade, PackMade, ScarabMade, WandMade, CloakMade], AllBuilt));
        Assert.Equal(DoraStepKind.Recreate, over.Kind); // experience above the source's cannot be taken back
    }

    public static TheoryData<string, DoraStepKind, uint, uint> BuildCases() => new()
    {
        { "pack-unread", DoraStepKind.Sort, 0, 0 },
        { "starter-garment-worn", DoraStepKind.Unwield, 0x80000003, 0 },
        { "starter-in-pack", DoraStepKind.Clear, 0x80000002, 0 },
        { "none-built", DoraStepKind.Build, TaperGuid, 0 },
        { "tapers-built", DoraStepKind.Build, PackGuid, 0 },
        { "pack-built", DoraStepKind.Build, ScarabGuid, 0 },
        { "scarabs-built", DoraStepKind.Build, WandGuid, Held },
        { "wand-in-pack", DoraStepKind.Wield, 0x80009001, Held },
        { "starter-in-hand", DoraStepKind.Unwield, 0x80000001, 0 },
        { "cloak-in-pack", DoraStepKind.Wear, 0x80009002, Cloak },
        { "foreign-in-pack-unread", DoraStepKind.Sort, 0, 0 },
        { "foreign-in-pack", DoraStepKind.Clear, 0x80000002, 0 },
        { "whole", DoraStepKind.Done, 0, 0 },
    };

    [Theory]
    [MemberData(nameof(BuildCases))]
    public void What_her_creation_gave_her_is_cleared_first_then_each_item_is_built_in_the_files_order_and_the_worn_ones_are_put_in_their_slots(string state, DoraStepKind kind, uint item, uint mask)
    {
        var starter = new DoraHeld(0x80000001, 12748, 1, Held, Held);
        var foreign = new DoraHeld(0x80000002, 11111, 1, 0, 0);
        var garment = new DoraHeld(0x80000003, 2590, 1, 0x1E, 0x1E);
        IReadOnlyList<DoraClearLine> read = [];
        var clearForeign = new DoraClearLine(new DoraPackItem(foreign.Guid, foreign.Wcid, "Starter Food", 1, 10, false, default!), true, DoraBuild.NotInFileRule, "the character file does not hold it");
        var (held, built, clear) = state switch
        {
            "pack-unread" => ((IReadOnlyList<DoraHeld>)[foreign], (IReadOnlyDictionary<uint, uint>?)null, (IReadOnlyList<DoraClearLine>?)null),
            "starter-garment-worn" => ([garment, foreign], null, null),
            "starter-in-pack" => ([foreign], null, [clearForeign]),
            "none-built" => ([], null, read),
            "tapers-built" => ([TaperMade], Pick(TaperGuid), read),
            "pack-built" => ([TaperMade, PackMade], Pick(TaperGuid, PackGuid), read),
            "scarabs-built" => ([TaperMade, PackMade, ScarabMade], Pick(TaperGuid, PackGuid, ScarabGuid), read),
            "wand-in-pack" => ([TaperMade, PackMade, ScarabMade, WandMade with { Location = 0 }], Pick(TaperGuid, PackGuid, ScarabGuid, WandGuid), read),
            "starter-in-hand" => ([starter, TaperMade, PackMade, ScarabMade, WandMade with { Location = 0 }], Pick(TaperGuid, PackGuid, ScarabGuid, WandGuid), read),
            "cloak-in-pack" => ([TaperMade, PackMade, ScarabMade, WandMade, CloakMade with { Location = 0 }], AllBuilt, read),
            "foreign-in-pack-unread" => ([TaperMade, PackMade, ScarabMade, WandMade, CloakMade, foreign], AllBuilt, null),
            "foreign-in-pack" => ([TaperMade, PackMade, ScarabMade, WandMade, CloakMade, foreign], AllBuilt, [clearForeign]),
            _ => ([TaperMade, PackMade, ScarabMade, WandMade, CloakMade], AllBuilt, read),
        };

        var step = DoraBuildSteps.Next(Plan, Xp, Her(59_261_618, held, built, clear));

        Assert.Equal(kind, step.Kind);
        if (kind is DoraStepKind.Build or DoraStepKind.Wield or DoraStepKind.Unwield or DoraStepKind.Wear or DoraStepKind.Clear)
        {
            Assert.Equal((item, mask), (step.Item, step.Mask));
        }
    }

    private static IReadOnlyDictionary<uint, uint> Pick(params uint[] fileGuids) => AllBuilt.Where(p => fileGuids.Contains(p.Key)).ToDictionary();

    [Fact]
    public void A_worn_piece_the_file_does_not_wear_comes_off_before_the_pack_is_cleared()
    {
        // Her creation's garment in a slot the file leaves empty: the file is the whole of her, so it goes back to the pack first (the pack clear never drops a worn piece).
        var garment = new DoraHeld(0x80000003, 2590, 1, 0x1E, 0x1E);

        var step = DoraBuildSteps.Next(Plan, Xp, Her(59_261_618, [TaperMade, PackMade, ScarabMade, WandMade, CloakMade, garment], AllBuilt, []));

        Assert.Equal((DoraStepKind.Unwield, garment.Guid), (step.Kind, step.Item));
        Assert.Contains("file does not wear it", step.Label, StringComparison.Ordinal);
    }

    [Fact]
    public void A_built_item_she_does_not_hold_is_a_fault()
    {
        var step = DoraBuildSteps.Next(Plan, Xp, Her(59_261_618, [TaperMade, PackMade, ScarabMade, CloakMade], AllBuilt, []));

        Assert.Equal(DoraStepKind.Fault, step.Kind);
        Assert.Contains("is not among what she holds", step.Label, StringComparison.Ordinal);
    }

    [Fact]
    public void The_pack_clear_of_a_load_drops_what_the_file_does_not_hold_and_removes_what_ACE_refuses_to_drop_and_leaves_what_it_built()
    {
        var built = new HashSet<uint> { 0x80009003 };
        DoraPackItem Item(uint guid, bool attuned) => new(guid, 7, "Item", 1, 5, attuned, default!);

        var focus = new DoraPackItem(0x80000012, 15270, "Foci of Verdancy", 1, 0, true, default, InPackSlot: true);
        var sack = focus with { Guid = 0x80000013, Wcid = 166, Name = "Sack", Attuned = false };
        var builtPack = sack with { Guid = 0x80009005 };

        var lines = DoraBuild.PurgeOf([Item(0x80009003, false), Item(0x80000010, false), Item(0x80000011, true), focus, sack, builtPack], built.Append(0x80009005).ToHashSet());

        Assert.Equal([false, true, true, true, true, false], lines.Select(l => l.Goes));
        Assert.Equal([DoraBuild.BuildLineRule, DoraBuild.NotInFileRule, DoraBuild.AttunedRemoveRule, DoraBuild.AttunedRemoveRule, DoraBuild.PackSlotRemoveRule, DoraBuild.BuildLineRule], lines.Select(l => l.Rule));
        Assert.Equal([false, false, true, true, true, false], lines.Select(l => l.Removes)); // dropped: what ACE lets her drop; removed: what it refuses, a pack slot
    }

    [Fact]
    public void The_rows_a_build_sends_are_the_files_less_the_five_the_pack_sets_with_the_source_re_pointed_to_her()
    {
        var wand = Items.Single(i => i.Guid == WandGuid);
        const uint her = 0x5000018E;

        var sent = wand.SentRows(SourceGuid, her);

        Assert.Equal([new ItemRow(ItemRowKind.Spell, 2783, Real: 2)], sent); // int 10 (the slot) and iid 3 (the wielder) are the wear's
        var bonded = new CharacterItem(1, 2, 3, "X", CharacterItemPlace.Main, SourceGuid, 0, false, 0, [new ItemRow(ItemRowKind.Iid, 8, SourceGuid), new ItemRow(ItemRowKind.Iid, 9, 77), Int(53, 4), Int(5, 9)]);
        Assert.Equal([new ItemRow(ItemRowKind.Iid, 8, her), new ItemRow(ItemRowKind.Iid, 9, 77), Int(5, 9)], bonded.SentRows(SourceGuid, her));
        Assert.Equal(1493, Items.Single(i => i.Guid == TaperGuid).Stack);
        Assert.Equal(1, wand.Stack);
        Assert.Equal(
            new HashSet<(ItemRowKind, ushort)> { (ItemRowKind.Iid, 1), (ItemRowKind.Iid, 2), (ItemRowKind.Iid, 3), (ItemRowKind.Int, 10), (ItemRowKind.Int, 53) },
            CharacterItem.NotSent);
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
            Carried = new Dictionary<uint, int> { [Taper] = 1, [11111] = 2 },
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
                "carried Copper Scarab (686): source 50, Dora 0",
                "carried Pack (5000): source 1, Dora 0",
                "carried weenie (11111): source 0, Dora 2",
                "carried Prismatic Taper (20631): source 1493, Dora 1",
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

    private const string FileJson = """
        {"format":"lifestone-character","version":1,"saved":"2026-12-18T01:38:19Z",
         "source":{"name":"Qwinnie","guid":1342177668,"level":86,"commit":"ad4848daad8353de32aeecd00519fef16b0ecf92"},
         "notCarried":[{"field":"quest flags","why":"no verb sets one exactly"}],
         "sheet":{"level":86,"totalXp":697544401,"availableXp":2307414,"skillCredits":5,
           "attributes":[{"id":1,"init":10,"ranks":139,"spent":100}],"vitals":[{"id":5,"init":0,"ranks":143,"spent":7}],
           "skills":[{"id":34,"class":3,"init":10,"ranks":181,"spent":59261618}],"spells":[27,28],"augmentations":{"int 326":1}},
         "items":[
           {"guid":2147489000,"wcid":20631,"type":32,"name":"Prismatic Taper","where":"main","container":1342177668,"slot":0,"pack":false,"order":0,"enchantments":0,"positions":0,"spells":[],"rows":{"int 12":"1493","string 1":"Prismatic Taper","float 96":"1.5","bool 23":"1","did 8":"100671889","iid 2":"1342177668"}},
           {"guid":2147489341,"wcid":416,"type":2,"name":"Chainmail Pauldrons","where":"worn","container":0,"slot":2048,"pack":false,"order":0,"enchantments":8,"positions":0,"spells":["2783 2"],"rows":{"int 1":"2","int 10":"2048","int64 4":"12345678901"}}],
         "load":{"createdWithBuffBot":true}}
        """;

    [Fact]
    public void The_file_reads_back_with_every_row_typed_and_a_missing_or_foreign_part_is_named()
    {
        var sheet = DoraCopySheet.Parse(FileJson);

        Assert.Equal(("Qwinnie", 0x50000184u, 86, 697_544_401L, 2_307_414L, 5), (sheet.Name, sheet.Guid, sheet.Level, sheet.TotalXp, sheet.AvailableXp, sheet.SkillCredits));
        Assert.Equal(new DoraCopyStat(34, 10, 181, 59_261_618, 3), sheet.Skills.Single());
        Assert.Equal(new DoraCopyItem(2147489341, 416, "Chainmail Pauldrons", 2048), sheet.Worn.Single());
        Assert.Equal(1, sheet.Augmentations!["int 326"]);
        Assert.Equal(("2026-12-18T01:38:19Z", "ad4848daad8353de32aeecd00519fef16b0ecf92", true), (sheet.Saved, sheet.Commit, sheet.CreatedWithBuffBot));
        Assert.Equal([new DoraCopySupply(20631, "Prismatic Taper", 1493)], sheet.Supplies);
        Assert.Equal(new Dictionary<uint, int> { [20631] = 1493 }, sheet.Carried);
        var taper = sheet.Items[0];
        Assert.Equal(CharacterItemPlace.Main, taper.Place);
        Assert.Contains(new ItemRow(ItemRowKind.Float, 96, Real: 1.5), taper.Rows);
        Assert.Contains(new ItemRow(ItemRowKind.Bool, 23, 1), taper.Rows);
        Assert.Contains(new ItemRow(ItemRowKind.String, 1, Text: "Prismatic Taper"), taper.Rows);
        Assert.Contains(new ItemRow(ItemRowKind.Did, 8, 100_671_889), taper.Rows);
        var pauldrons = sheet.Items[1];
        Assert.Contains(new ItemRow(ItemRowKind.Int64, 4, 12_345_678_901), pauldrons.Rows);
        Assert.Contains(new ItemRow(ItemRowKind.Spell, 2783, Real: 2), pauldrons.Rows);
        Assert.Equal(CharacterItemPlace.Worn, pauldrons.Place);

        var missing = Assert.Throws<FormatException>(() => DoraCopySheet.Parse(FileJson.Replace("\"items\"", "\"things\"", StringComparison.Ordinal)));
        Assert.Contains("\"items\"", missing.Message, StringComparison.Ordinal);
        var foreign = Assert.Throws<FormatException>(() => DoraCopySheet.Parse(FileJson.Replace("lifestone-character", "something-else", StringComparison.Ordinal)));
        Assert.Contains("is not a lifestone-character file", foreign.Message, StringComparison.Ordinal);
        var future = Assert.Throws<FormatException>(() => DoraCopySheet.Parse(FileJson.Replace("\"version\":1", "\"version\":2", StringComparison.Ordinal)));
        Assert.Contains("version 2", future.Message, StringComparison.Ordinal);
        var badRow = Assert.Throws<FormatException>(() => DoraCopySheet.Parse(FileJson.Replace("\"int 12\":\"1493\"", "\"int 12\":\"many\"", StringComparison.Ordinal)));
        Assert.Contains("'int 12'", badRow.Message, StringComparison.Ordinal);
        var badName = Assert.Throws<FormatException>(() => DoraCopySheet.Parse(FileJson.Replace("\"int 12\"", "\"integer 12\"", StringComparison.Ordinal)));
        Assert.Contains("'integer 12'", badName.Message, StringComparison.Ordinal);
    }
}
