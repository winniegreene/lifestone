using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Tests.RetailUi.TestSupport;
using Lifestone.Client.Tests.Session;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The item window's lines retail adds that Lifestone lacked (<see cref="GameExaminePanel.ItemLines"/> with an <see cref="ExamineItemContext"/>), over scripted 00C9 answers: <c>ItemExamineUI::Appraisal_ShowSpecialProperties</c>
/// (11.6096 0x004B07E0), <c>ShowLevelLimitInfo</c> 0x004B2FC0, <c>ShowUsageLimitInfo</c> 0x004B3110, <c>ShowItemLevelInfo</c> 0x004B4300, <c>ShowCapacity</c> 0x004B2D20, <c>ShowLockAppraiseInfo</c> 0x004B2E30,
/// <c>ShowCraftsman</c> 0x004B1440, <c>ShowRareInfo</c> 0x004B4200, <c>ShowDescription</c> 0x004B75B0 and the missing pieces of <c>ShowWeaponAndArmorData</c> 0x004B1780, in <c>SetAppraiseInfo</c>'s (0x004B7ED0) order.
/// </summary>
public sealed class GameExaminePanelPropertiesTests
{
    private const uint Guid = 0x80000A02;

    private static Appraisal Answered(AceAppraisal info)
    {
        var r = new WorldActionRig();
        r.Server((p, s) => AceVendorWriters.IdentifyResponse(p, s, Guid, info));
        Assert.True(r.H.State.Appraisals.TryGet(Guid, out var appraisal));
        return appraisal;
    }

    private static ExamineItemContext Context(uint? valid = null, uint priority = 0, int ammo = 0, int items = 0, int containers = 0, int? shield = null, int shieldClass = 0, Func<int, double?>? cooldown = null, Func<int, string?>? material = null) =>
        new(valid, priority, ammo, items, containers, id => id switch { 6 => "Melee Defense", 0x2C => "Heavy Weapons", 0x22 => "War Magic", _ => null }, material, shield, shieldClass, cooldown);

    private static string? Names(uint map, uint value) => (map, value) switch { (GameExaminePanel.CreatureTypeEnumMap, 22) => "Olthoi", (GameExaminePanel.CreatureTypeEnumMap, 31) => "Shadow", _ => null };

    private static IReadOnlyList<string> Lines(AceAppraisal info, ExamineItemContext? context = null, RecordingLogSink? log = null) =>
        GameExaminePanel.ItemLines(Answered(info), log ?? new RecordingLogSink(), null, Names, 0, null, context ?? Context());

    [Fact]
    public void Special_properties_list_the_slayer_the_imbues_and_the_flags_then_the_imbue_note_and_an_empty_row()
    {
        var lines = Lines(new AceAppraisal
        {
            Success = true,
            Ints = new Dictionary<uint, int> { [AppraisalIds.Value] = 10, [166] = 22, [179] = 0x1, [303] = 0x4000, [114] = 1, [33] = 1, [36] = 9999, [47] = 0x20 },
            Bools = new Dictionary<uint, bool> { [91] = true, [100] = true },
            Floats = new Dictionary<uint, double> { [136] = 2.0, [157] = 0.5 },
            DataIds = new Dictionary<uint, uint> { [55] = 0x00000F00 },
        });
        var at = lines.ToList().FindIndex(static l => l.StartsWith("Properties: ", StringComparison.Ordinal));
        Assert.Equal(
            "Properties: Olthoi slayer, Multi-Strike, Critical Strike, Nether Rending, Unenchantable, Attuned, Bonded, Retained, Crushing Blow, Cast on Strike, Dyeable",
            lines[at]); // Resistance Cleaving needs its damage type (PropertyInt 263) too
        Assert.Equal(string.Empty, lines[at - 1]); // the function's opening empty row
        Assert.Equal("This item cannot be further imbued.", lines[at + 1]);
        Assert.Equal(string.Empty, lines[at + 2]);
    }

    [Fact]
    public void The_slayer_of_type_31_is_Bael_Zharons_Hate_and_resistance_cleaving_names_its_type()
    {
        var lines = Lines(new AceAppraisal
        {
            Success = true,
            Ints = new Dictionary<uint, int> { [166] = 31, [263] = 0x10 },
            Floats = new Dictionary<uint, double> { [157] = 0.5 },
            Bools = new Dictionary<uint, bool> { [130] = true },
        });
        Assert.Contains("Properties: Bael'Zharon's Hate, Resistance Cleaving: Fire", lines);
        var at = lines.ToList().IndexOf("This item is tethered to the left side.");
        Assert.Equal(string.Empty, lines[at + 1]);
    }

    [Fact]
    public void Unique_cooldown_and_cleave_come_first_in_the_special_properties()
    {
        var lines = Lines(
            new AceAppraisal
            {
                Success = true,
                Ints = new Dictionary<uint, int> { [279] = 1, [280] = 7, [292] = 3 },
                Floats = new Dictionary<uint, double> { [167] = 600.0 },
            },
            Context(cooldown: id => id == 7 ? 125.0 : null));
        var list = lines.ToList();
        var unique = list.IndexOf("You can only carry 1 of these items.");
        Assert.True(unique > 0);
        Assert.Equal(string.Empty, list[unique - 1]);
        Assert.StartsWith("Cooldown When Used: ", list[unique + 1], StringComparison.Ordinal);
        Assert.Equal("Cooldown When Used: " + ExamineCreatureLines.DeltaTimeText(600), list[unique + 1]);
        Assert.Equal("Cooldown Remaining: " + ExamineCreatureLines.DeltaTimeText(125), list[unique + 2]);
        Assert.Equal(string.Empty, list[unique + 3]);
        Assert.Equal("Cleave: 3 enemies in front arc.", list[unique + 4]);
    }

    [Theory]
    [InlineData(0, 50, "Restricted to characters of Level 50 or below.")]
    [InlineData(30, 0, "Restricted to characters of Level 30 or greater.")]
    [InlineData(40, 40, "Restricted to characters of Level 40.")]
    [InlineData(30, 60, "Restricted to characters of Levels 30 to 60.")]
    public void The_level_limit(int min, int max, string line)
    {
        var ints = new Dictionary<uint, int>();
        if (min != 0)
        {
            ints[86] = min;
        }

        if (max != 0)
        {
            ints[87] = max;
        }

        Assert.Contains(line, Lines(new AceAppraisal { Success = true, Ints = ints }));
    }

    [Fact]
    public void A_portal_shows_its_destination_and_its_restrictions_last()
    {
        var lines = Lines(new AceAppraisal
        {
            Success = true,
            Ints = new Dictionary<uint, int> { [111] = 0x2 | 0x4 | 0x8 | 0x10 },
            Strings = new Dictionary<uint, string> { [38] = "Holtburg", [16] = "A swirling portal." },
        });
        Assert.Contains("Destination: Holtburg", lines);
        Assert.Equal(
            ["", "A swirling portal.", "", "Player Killers may not use this portal.", "Lite Player Killers may not use this portal.", "Non-Player Killers may not use this portal.", "This portal cannot be summoned.", ""],
            lines.TakeLast(8)); // each bit is tested on its own (Appraisal_ShowDescription 0x004B75B0)
    }

    [Fact]
    public void The_augmentation_cost_is_a_named_todo_with_or_without_a_portal_bitfield()
    {
        var log = new RecordingLogSink();
        Lines(new AceAppraisal { Success = true, Ints = new Dictionary<uint, int> { [111] = 0x2 }, Int64s = new Dictionary<uint, long> { [3] = 5 } }, log: log);
        Assert.Contains(log.Lines, static l => l.Contains("TODO(examine-augmentation-cost)", StringComparison.Ordinal));
    }

    [Fact]
    public void Usage_limits_name_skills_from_the_skill_table_after_one_empty_row()
    {
        var lines = Lines(new AceAppraisal { Success = true, Ints = new Dictionary<uint, int> { [369] = 100, [366] = 0x22, [367] = 250, [368] = 99 } }).ToList();
        var at = lines.IndexOf("Use requires level 100.");
        Assert.Equal(string.Empty, lines[at - 1]);
        Assert.Equal("Use requires War Magic of at least 250.", lines[at + 1]);
        Assert.Equal("Use requires specialized Unknown Skill.", lines[at + 2]); // the table lacks 99
    }

    [Fact]
    public void Item_level_and_xp_with_their_empty_row_and_the_cloak_line()
    {
        var lines = Lines(new AceAppraisal
        {
            Success = true,
            Ints = new Dictionary<uint, int> { [319] = 5, [320] = 2, [352] = 2 },
            Int64s = new Dictionary<uint, long> { [5] = 1_000_000_000, [4] = 3_500_000_000 },
        }).ToList();

        // Doubling: 1e9, 2e9, 4e9 (totals 1e9, 3e9, 7e9); 3.5e9 reaches level 2, the next is level 3 at 7e9.
        var at = lines.IndexOf("Item Level: 2 / 5");
        Assert.Equal("Item XP: 3,500,000,000 / 7,000,000,000", lines[at + 1]);
        Assert.Equal(string.Empty, lines[at + 2]);
        Assert.Equal("This cloak has a chance to reduce an incoming attack by 200 damage.", lines[at + 3]);
    }

    [Fact]
    public void Capacity_pages_lock_craftsman_and_rare()
    {
        var chest = Lines(new AceAppraisal { Success = true, Ints = new Dictionary<uint, int> { [38] = 120, [173] = 40 }, Bools = new Dictionary<uint, bool> { [3] = true } }, Context(items: 24, containers: 2));
        Assert.Contains("Can hold up to 24 items and 2 containers.", chest);
        Assert.Contains("Locked", chest);
        Assert.Contains("The lock looks difficult to pick (Resistance 120).", chest);

        var book = Lines(new AceAppraisal { Success = true, Ints = new Dictionary<uint, int> { [175] = 10, [174] = 3 } });
        Assert.Contains("3 of 10 pages full.", book);

        var pick = Lines(new AceAppraisal { Success = true, Ints = new Dictionary<uint, int> { [38] = 15 }, Strings = new Dictionary<uint, string> { [25] = "Tester" } });
        Assert.Contains("Bonus to Lockpick Skill: +15", pick);
        Assert.Contains("Created by Tester.", pick);

        var rare = Lines(new AceAppraisal { Success = true, Ints = new Dictionary<uint, int> { [17] = 1234 }, Bools = new Dictionary<uint, bool> { [108] = true, [3] = false } });
        Assert.Contains("Unlocked", rare);
        Assert.Contains("Rare #1234", rare);
        Assert.Contains(rare, static l => l.StartsWith("This rare item has a timer restriction of 3 minutes.", StringComparison.Ordinal));
    }

    // ItemExamineUI::AddItemInfo (11.6096 0x004AE020) with its last argument 0 writes "\n\n" before the line once the text holds anything: a blank row, whatever came before. Every double-spaced line retail writes, one row
    // each (the 11.4186 calls' last arguments): the capacity and pages, the lock lines, the level limit and destination, the rare lines, the use cost, the failed roll's spells and uses, the potion's boost.
    [Theory]
    [InlineData("capacity", "Can hold up to 24 items.")]
    [InlineData("pages", "3 of 10 pages full.")]
    [InlineData("locked", "Locked")]
    [InlineData("lock word", "The lock looks difficult to pick (Resistance 120).")]
    [InlineData("unlocked", "Unlocked")]
    [InlineData("lockpick", "Bonus to Lockpick Skill: +15")]
    [InlineData("level", "Restricted to characters of Level 30 or greater.")]
    [InlineData("destination", "Destination: Holtburg")]
    [InlineData("rare", "Rare #1234")]
    [InlineData("use cost", "Mana Cost: 20.")]
    [InlineData("failed spells", "Spells: unknown.")]
    [InlineData("failed uses", "Number of uses remaining:  Unknown")]
    [InlineData("boost", "Restores 30 Health when used.")]
    public void A_double_spaced_line_has_a_blank_row_before_it(string kind, string line)
    {
        var info = kind switch
        {
            "capacity" => new AceAppraisal { Success = true },
            "pages" => new AceAppraisal { Success = true, Ints = new Dictionary<uint, int> { [175] = 10, [174] = 3 } },
            "locked" or "lock word" => new AceAppraisal { Success = true, Ints = new Dictionary<uint, int> { [38] = 120, [173] = 40 }, Bools = new Dictionary<uint, bool> { [3] = true } },
            "unlocked" => new AceAppraisal { Success = true, Bools = new Dictionary<uint, bool> { [3] = false } },
            "lockpick" => new AceAppraisal { Success = true, Ints = new Dictionary<uint, int> { [38] = 15 } },
            "level" => new AceAppraisal { Success = true, Ints = new Dictionary<uint, int> { [86] = 30 } },
            "destination" => new AceAppraisal { Success = true, Strings = new Dictionary<uint, string> { [38] = "Holtburg" } },
            "rare" => new AceAppraisal { Success = true, Ints = new Dictionary<uint, int> { [17] = 1234 } },
            "use cost" => new AceAppraisal { Success = true, Ints = new Dictionary<uint, int> { [GameExaminePanel.ItemManaCostId] = 20 }, SpellBook = [3000] },
            "failed spells" => new AceAppraisal { Success = false, SpellBook = [3000] },
            "failed uses" => new AceAppraisal { Success = false, Ints = new Dictionary<uint, int> { [AppraisalIds.Value] = 10 } },
            _ => new AceAppraisal { Success = true, Ints = new Dictionary<uint, int> { [90] = 30, [89] = 2 } },
        };
        var lines = kind == "failed uses"
            ? GameExaminePanel.ItemLines(Answered(info), new RecordingLogSink(), null, Names, GameExaminePanel.HealerOrLockpickFlags, null, Context()).ToList()
            : Lines(info, Context(items: kind == "capacity" ? 24 : 0)).ToList();
        var at = lines.IndexOf(line);
        Assert.True(at > 0, kind + ": " + string.Join(" | ", lines));
        Assert.Equal(string.Empty, lines[at - 1]);
    }
    [Fact]
    public void The_description_takes_the_workmanship_and_the_material_prefix_and_the_gems_and_drops_the_materials_name_from_the_text()
    {
        var lines = Lines(
            new AceAppraisal
            {
                Success = true,
                Ints = new Dictionary<uint, int> { [172] = 1 | 4, [105] = 6, [131] = 60, [177] = 3, [178] = 38 },
                Strings = new Dictionary<uint, string> { [16] = "Silver Ring of Silver" },
            },
            Context(material: id => id switch { 60 => "Silver", 38 => "Ruby", _ => null }));
        Assert.Equal("Nearly flawless Silver Ring of, set with 3 Rubies", lines[^1]); // every "Silver" removed, the rest trimmed, then the prefix and the gems
    }

    [Fact]
    public void A_material_the_uis_lookup_cannot_name_is_left_out_of_the_decoration_with_its_todo_and_the_short_description_stands_in()
    {
        // The shell's own lookup (UiServices.MaterialName), here of a host without dats: it names nothing and logs each type once.
        var log = new RecordingLogSink();
        var services = new UiServices { Descs = new FakeDescSource([]), Log = log };
        var lines = Lines(
            new AceAppraisal { Success = true, Ints = new Dictionary<uint, int> { [172] = 1 | 4, [105] = 6, [131] = 60, [177] = 2, [178] = 38 }, Strings = new Dictionary<uint, string> { [16] = "A ring." } },
            Context(material: ExamineItemWords.MaterialLookup(services.MaterialName)));
        Assert.Equal("Nearly flawless A ring.", lines[^1]); // the workmanship stays; the material and the gems the lookup cannot name are left out
        Assert.Contains(log.Lines, static l => l.Contains("TODO(material-name)", StringComparison.Ordinal) && l.Contains("material 60 ", StringComparison.Ordinal));
        Assert.Contains(log.Lines, static l => l.Contains("TODO(material-name)", StringComparison.Ordinal) && l.Contains("material 38 ", StringComparison.Ordinal));

        var shortOnly = Lines(new AceAppraisal { Success = true, Strings = new Dictionary<uint, string> { [15] = "A short line." } });
        Assert.Equal(["", "A short line."], shortOnly.TakeLast(2));

        var expiring = Lines(new AceAppraisal { Success = true, Ints = new Dictionary<uint, int> { [267] = 3600, [98] = 1, [268] = 61 } });
        Assert.Contains("This item expires in 1 minutes, 1 seconds.", expiring);
    }

    [Fact]
    public void A_bow_shows_its_skill_with_type_its_damage_bonus_its_modifier_its_range_and_its_arrows_and_no_attack_bonus()
    {
        var lines = Lines(
            new AceAppraisal
            {
                Success = true,
                Ints = new Dictionary<uint, int> { [353] = 8 },
                Weapon = new AceWeaponProfile(0, 35, 0x2F, 6, 0.0, 2.2, 0, 20.0, 1.1, 1),
            },
            Context(valid: 0x400000, ammo: 1)).ToList();
        Assert.Contains("Skill: Missile Weapons (Bow)", lines);
        Assert.Contains("Damage Bonus: 6", lines);
        Assert.Contains("Damage Modifier: +120%.", lines);
        Assert.Contains("Speed: Average (35)", lines);
        Assert.Equal("Range: 40 yds. (based on STRENGTH 100)", lines[lines.IndexOf("Speed: Average (35)") + 1]);
        Assert.Contains("Uses arrows as ammunition.", lines);
        Assert.DoesNotContain(lines, static l => l.StartsWith("Bonus to Attack Skill", StringComparison.Ordinal)); // a launcher with ammunition
    }

    [Fact]
    public void A_sword_shows_unknown_type_and_its_attack_bonus_and_a_two_digit_low_end()
    {
        var lines = Lines(new AceAppraisal { Success = true, Weapon = new AceWeaponProfile(0, 20, 0x2D, 17, 0.25, 1.0, 0, 0, 1.125, 0) }, Context(valid: 0x100000));
        Assert.Contains("Damage: 12.75 - 17, unknown type", lines);
        Assert.Contains("Bonus to Attack Skill: +13%.", lines);
    }

    [Fact]
    public void A_shield_shows_its_levels_with_the_players_shield_skill_and_armour_shows_what_it_covers()
    {
        var shield = Lines(new AceAppraisal { Success = true, Ints = new Dictionary<uint, int> { [AppraisalIds.ArmorLevel] = 200 } }, Context(valid: 0x200000, shield: 300, shieldClass: 2));
        Assert.Contains("Base Shield Level: 200", shield);
        Assert.Contains("Effective Shield Level : 150 (with Shield skill)", shield); // 300 halved below specialised, under the base 200

        var unknown = Lines(new AceAppraisal { Success = true }, Context(valid: 0x200000));
        Assert.Contains("Shield Level: Unknown", unknown);

        var hauberk = Lines(new AceAppraisal { Success = true }, Context(valid: 0x200, priority: 0x400 | 0x800));
        Assert.Contains("Covers Chest, Abdomen", hauberk);
    }

    [Fact]
    public void An_item_of_known_slots_without_a_weapon_profile_shows_no_weapon_lines()
    {
        var lines = Lines(new AceAppraisal { Success = true, Ints = new Dictionary<uint, int> { [AppraisalIds.Damage] = 10 } }, Context(valid: 0x800000, ammo: 2));
        Assert.DoesNotContain(lines, static l => l.StartsWith("Damage", StringComparison.Ordinal));
        Assert.Contains("Used as ammunition by crossbows.", lines);
    }

    [Fact]
    public void The_lines_come_in_set_appraise_infos_order()
    {
        var lines = Lines(new AceAppraisal
        {
            Success = true,
            Ints = new Dictionary<uint, int> { [AppraisalIds.Value] = 5, [36] = 9999, [86] = 10, [369] = 20, [17] = 7 },
            Strings = new Dictionary<uint, string> { [25] = "Maker", [16] = "Desc." },
        }).ToList();
        int At(string l) => lines.IndexOf(l);
        Assert.True(At("Properties: Unenchantable") < At("Restricted to characters of Level 10 or greater."));
        Assert.True(At("Restricted to characters of Level 10 or greater.") < At("Use requires level 20."));
        Assert.True(At("Use requires level 20.") < At("Created by Maker."));
        Assert.True(At("Created by Maker.") < At("Rare #7"));
        Assert.True(At("Rare #7") < At("Desc."));
    }
}
