using DatReaderWriter.Enums;
using System.Collections.Immutable;
using System.Text.Json;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Tests.Session.Journey;
using Lifestone.Data.Magic;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The steer sheet's <c>armour</c> section (docs/instructions.md section 16, "2026-11-26, the armour sheet") over the desk world. What this proves: the JSON shape the gear page reads, each part's armour from the worn pieces' examinations,
/// a worn piece's effects from the registry entries it cast, and for each carried armour, clothing or jewellery piece whether she can wear it, what it takes off and what the swap changes; an item never examined carries no number.
/// The <c>away</c> section says the same of a piece she does not hold, given by the order.
/// </summary>
public sealed class SteerArmourSheetTests(ITestOutputHelper output)
{
    private const uint Coat = 0x8000A001, Plate = 0x8000A002, Cap = 0x8000A003, Gloves = 0x8000A004, Ring = 0x8000A005, Potion = 0x8000A006;
    private const uint ArmorType = 0x2, JewelryType = 0x8, MiscType = 0x80;
    private const uint ChestUpperArm = (uint)(EquipMask.ChestArmor | EquipMask.UpperArmArmor);

    private static IdentifyResponseMsg Answer(uint guid, int? armour, float slash = 1.2f, uint[]? spells = null, Dictionary<uint, int>? ints = null) => new(
        guid,
        IdentifyResponseFlags.IntStatsTable | (armour is null ? IdentifyResponseFlags.None : IdentifyResponseFlags.ArmorProfile) | (spells is null ? IdentifyResponseFlags.None : IdentifyResponseFlags.SpellBook),
        true,
        (armour is { } al ? new Dictionary<uint, int> { [28] = al, [5] = 100 } : new Dictionary<uint, int> { [5] = 10 }).Concat(ints ?? []).ToImmutableDictionary(),
        ImmutableDictionary<uint, long>.Empty,
        ImmutableDictionary<uint, bool>.Empty,
        ImmutableDictionary<uint, double>.Empty,
        ImmutableDictionary<uint, string>.Empty,
        ImmutableDictionary<uint, uint>.Empty,
        [.. spells ?? []],
        armour is null ? null : new AppraisalArmorProfile(slash, 1f, 1f, 1f, 1f, 1f, 1f, 1f),
        null,
        null,
        null,
        null,
        null,
        null,
        null);

    private static readonly string[] Types = ["slash", "pierce", "bludgeon", "fire", "cold", "acid", "electric"];

    private static string[] Names(JsonElement e) => [.. e.EnumerateObject().Select(p => p.Name)];

    [Fact]
    public void The_armour_sheet_writes_the_gear_pages_shape_from_the_examinations_the_registry_and_the_wear_plan()
    {
        var world = new AutopilotRig.ApWorld(AutopilotRig.Den, output);
        var v = world.Trip.Vendor;
        var state = world.Trip.View.State;

        // what she wears: a coat on the chest and the upper arms. What she carries: a breastplate in the coat's way, a cap for her bare head, gloves never examined, a ring, and a potion the sheet leaves out
        v.Arrive(Coat, "Leather Coat", 42, ArmorType, 30, validLocations: ChestUpperArm, priority: 0x400 | 0x1000);
        v.Put(Coat);
        v.R.Server((p, s) => AceM3Writers.WieldObject(p, s, Coat, (int)ChestUpperArm));
        v.Arrive(Plate, "Breastplate", 43, ArmorType, 30, validLocations: (uint)EquipMask.ChestArmor, priority: 0x400);
        v.Arrive(Cap, "Leather Cap", 44, ArmorType, 30, validLocations: (uint)EquipMask.HeadWear, priority: 0x4000);
        v.Arrive(Gloves, "Leather Gloves", 45, ArmorType, 30, validLocations: (uint)EquipMask.HandWear, priority: 0x8000);
        v.Arrive(Ring, "Iron Ring", 46, JewelryType, 30, validLocations: (uint)(EquipMask.FingerWearLeft | EquipMask.FingerWearRight));
        v.Arrive(Potion, "Potion of Healing", 377, MiscType, 30);
        foreach (var guid in new[] { Plate, Cap, Gloves, Ring, Potion })
        {
            v.Put(guid);
        }

        v.R.Tick();
        state.Appraisals.Add(Answer(Coat, 100), 0);
        state.Appraisals.Add(Answer(Plate, 200), 0);
        state.Appraisals.Add(Answer(Cap, 50), 0);
        state.Appraisals.Add(Answer(Ring, null), 0);

        // the stated registry: the coat cast Strength +10 on her (ACE's equip spell, the coat the caster)
        var q = state.Self.Qualities;
        q.Attributes.TryAdd(1, new AttributeDesc(1, 0, 100, 0));
        q.Enchantments = [new EnchantmentDesc(1, 1, 1, 0, 100, 0, -1, Coat, 0, 0, 0, 0x9001, 1, 10, 0, EnchantmentBucket.Additive)];

        using var doc = JsonDocument.Parse(SteerPicture.Sheet(SteerPicture.ArmourSection, world.Trip.View, null));
        var root = doc.RootElement;
        output.WriteLine(root.GetRawText());
        Assert.Equal(["v", "section", "at_utc", "level", "body_armour", "cantrips_in_effect", "parts", "worn", "carried"], Names(root));
        Assert.Equal(0, root.GetProperty("body_armour").GetDouble()); // the registry holds no body armour

        // parts: the nine, each with the seven types and the same five numbers
        var parts = root.GetProperty("parts").EnumerateArray().ToList();
        Assert.Equal(["head", "chest", "abdomen", "upper_arm", "lower_arm", "hand", "upper_leg", "lower_leg", "foot"], parts.Select(p => p.GetProperty("part").GetString()));
        Assert.All(parts, p => Assert.Equal(["part", "share", "unread", "types"], Names(p)));
        Assert.All(parts, p => Assert.Equal(Types, Names(p.GetProperty("types"))));
        Assert.All(parts, p => Assert.All(p.GetProperty("types").EnumerateObject(), t => Assert.Equal(["now", "bare", "factor", "bare_factor", "resist"], Names(t.Value))));
        var chest = parts[1].GetProperty("types");
        Assert.Equal(120, chest.GetProperty("slash").GetProperty("now").GetDouble()); // the coat's 100 at slash 1.2
        Assert.Equal(100, chest.GetProperty("pierce").GetProperty("now").GetDouble());
        Assert.Equal(Math.Round(ArmorReport.FactorOf(120), 4), chest.GetProperty("slash").GetProperty("factor").GetDouble());
        Assert.Equal(0, parts[0].GetProperty("types").GetProperty("slash").GetProperty("now").GetDouble()); // a bare head meets her body armour alone

        // worn: the coat with its facts and the Strength its own enchantment gives her
        var coat = Assert.Single(root.GetProperty("worn").EnumerateArray(), w => w.GetProperty("guid").GetString() == SteerJson.Guid(Coat));
        Assert.Equal(["guid", "name", "coverage", "slot", "icon", "burden", "examined", "al", "protections", "protections_base", "spells", "spell_ids", "cantrips", "activates", "part_share", "effects"], Names(coat));
        Assert.Equal(["chest", "upper_arm"], coat.GetProperty("coverage").EnumerateArray().Select(c => c.GetString()));
        Assert.Equal("ChestArmor|UpperArmArmor", coat.GetProperty("slot").GetString());
        Assert.Equal(["id", "underlay", "overlay", "type", "effects"], Names(coat.GetProperty("icon")));
        Assert.Equal(100, coat.GetProperty("burden").GetInt32());
        Assert.Equal(ArmorType, coat.GetProperty("icon").GetProperty("type").GetUInt32());
        Assert.Equal((100, 100), (coat.GetProperty("al").GetProperty("base").GetInt32(), coat.GetProperty("al").GetProperty("now").GetInt32()));
        Assert.Equal(Types, Names(coat.GetProperty("protections")));
        Assert.Equal(1.2, coat.GetProperty("protections").GetProperty("slash").GetDouble(), 4);
        Assert.Equal(1.0, coat.GetProperty("part_share").GetProperty("chest").GetDouble()); // alone on the chest, no body armour
        Assert.Equal([("Strength", 10L)], Effects(coat.GetProperty("effects")));

        // carried: armour, clothing and jewellery only
        var carried = root.GetProperty("carried").EnumerateArray().ToDictionary(c => c.GetProperty("guid").GetString()!);
        Assert.Equal(new[] { Plate, Cap, Gloves, Ring }.Select(SteerJson.Guid).Order(StringComparer.Ordinal), carried.Keys.Order(StringComparer.Ordinal));
        Assert.All(carried.Values, c => Assert.Equal("main", c.GetProperty("where").GetString()));

        // the breastplate takes the coat off: her chest gains 240 - 120 at slash, her upper arms lose the coat's 120, and the coat's Strength goes with it
        var plate = carried[SteerJson.Guid(Plate)];
        Assert.Equal(100, plate.GetProperty("burden").GetInt32());
        Assert.True(plate.GetProperty("wearable").GetProperty("ok").GetBoolean());
        var ifPlate = plate.GetProperty("if_worn");
        Assert.Equal(["parts", "effects", "effects_unread", "takes_off", "pinned_in_way"], Names(ifPlate));
        Assert.Equal([SteerJson.Guid(Coat)], ifPlate.GetProperty("takes_off").EnumerateArray().Select(g => g.GetString()));
        Assert.Equal(["chest", "upper_arm"], Names(ifPlate.GetProperty("parts")));
        Assert.Equal(120, ifPlate.GetProperty("parts").GetProperty("chest").GetProperty("slash").GetDouble());
        Assert.Equal(-120, ifPlate.GetProperty("parts").GetProperty("upper_arm").GetProperty("slash").GetDouble());
        Assert.Equal([("Strength", -10L)], Effects(ifPlate.GetProperty("effects")));

        // the cap takes nothing off and adds its own head
        var cap = carried[SteerJson.Guid(Cap)].GetProperty("if_worn");
        Assert.Empty(cap.GetProperty("takes_off").EnumerateArray());
        Assert.Equal(["head"], Names(cap.GetProperty("parts")));
        Assert.Equal(60, cap.GetProperty("parts").GetProperty("head").GetProperty("slash").GetDouble());
        Assert.Empty(cap.GetProperty("effects").EnumerateArray());

        // the gloves were never examined: no number, no plan
        var gloves = carried[SteerJson.Guid(Gloves)];
        Assert.False(gloves.GetProperty("examined").GetBoolean());
        Assert.Equal(JsonValueKind.Null, gloves.GetProperty("al").ValueKind);
        Assert.Equal(JsonValueKind.Null, gloves.GetProperty("protections").ValueKind);
        Assert.Equal((false, "unexamined"), (gloves.GetProperty("wearable").GetProperty("ok").GetBoolean(), gloves.GetProperty("wearable").GetProperty("why").GetString()));
        Assert.Equal(JsonValueKind.Null, gloves.GetProperty("if_worn").ValueKind);
        Assert.Equal(["hand"], gloves.GetProperty("coverage").EnumerateArray().Select(c => c.GetString()));

        // the ring covers no part: no armour level, and with both rings free it takes nothing off
        var ring = carried[SteerJson.Guid(Ring)];
        Assert.True(ring.GetProperty("examined").GetBoolean());
        Assert.Equal("FingerWearLeft|FingerWearRight", ring.GetProperty("slot").GetString()); // where a carried piece may be worn
        Assert.Equal(JsonValueKind.Null, ring.GetProperty("al").ValueKind);
        Assert.Empty(ring.GetProperty("coverage").EnumerateArray());
        Assert.Empty(ring.GetProperty("if_worn").GetProperty("takes_off").EnumerateArray());
        Assert.Empty(ring.GetProperty("if_worn").GetProperty("parts").EnumerateObject());
    }

    [Fact]
    public void The_armour_sheet_counts_each_pieces_cantrips_by_tier_says_whether_its_spells_work_and_lists_the_cantrips_on_her_with_the_piece_that_cast_each()
    {
        // stand-in spell ids: the sheet reads a cantrip's tier from its name alone (CantripGrade.TierOf)
        const uint MinorFocus = 9001, MajorFocus = 9002, EpicWill = 9003, LegendaryLore = 9004, Unnamed = 9005;
        const uint Amulet = 0x8000B001, Bracelet = 0x8000B002, Stranger = 0x8000BFFF;
        var table = new Dictionary<uint, SpellInfo>
        {
            [MinorFocus] = WorldActionRig.Spell(MinorFocus, SpellType.Enchantment) with { Name = "Minor Focus" },
            [MajorFocus] = WorldActionRig.Spell(MajorFocus, SpellType.Enchantment) with { Name = "Major Focus" },
            [EpicWill] = WorldActionRig.Spell(EpicWill, SpellType.Enchantment) with { Name = "Epic Willpower" },
            [LegendaryLore] = WorldActionRig.Spell(LegendaryLore, SpellType.Enchantment) with { Name = "Legendary Arcane Prowess" },
        };
        var world = new AutopilotRig.ApWorld(AutopilotRig.Den, output);
        var v = world.Trip.Vendor;
        var state = world.Trip.View.State;
        world.Trip.View.Spells = id => table.GetValueOrDefault(id);

        // worn: a coat with no spells, an amulet with a Minor and a Major, a bracelet with a Major and an Epic that needs Arcane Lore 250 (above hers). Carried: a ring with a Legendary and no mana left, gloves never examined
        v.Arrive(Coat, "Leather Coat", 42, ArmorType, 30, validLocations: ChestUpperArm, priority: 0x400 | 0x1000);
        v.Arrive(Amulet, "Amulet", 47, JewelryType, 30, validLocations: (uint)EquipMask.NeckWear);
        v.Arrive(Bracelet, "Bracelet", 48, JewelryType, 30, validLocations: (uint)EquipMask.WristWearLeft);
        v.Arrive(Ring, "Iron Ring", 46, JewelryType, 30, validLocations: (uint)(EquipMask.FingerWearLeft | EquipMask.FingerWearRight));
        v.Arrive(Gloves, "Leather Gloves", 45, ArmorType, 30, validLocations: (uint)EquipMask.HandWear, priority: 0x8000);
        foreach (var (guid, at) in new[] { (Coat, ChestUpperArm), (Amulet, (uint)EquipMask.NeckWear), (Bracelet, (uint)EquipMask.WristWearLeft) })
        {
            v.Put(guid);
            v.R.Server((p, s) => AceM3Writers.WieldObject(p, s, guid, (int)at));
        }

        v.Put(Ring);
        v.Put(Gloves);
        v.R.Tick();
        state.Appraisals.Add(Answer(Coat, 100), 0);
        state.Appraisals.Add(Answer(Amulet, null, spells: [MinorFocus, MajorFocus, Unnamed]), 0);
        state.Appraisals.Add(Answer(Bracelet, null, spells: [MajorFocus, EpicWill], ints: new() { [AppraisalIds.ArcaneLore] = 250 }), 0);
        state.Appraisals.Add(Answer(Ring, null, spells: [LegendaryLore], ints: new() { [AppraisalIds.ManaMax] = 100, [AppraisalIds.ManaCurrent] = 0 }), 0);

        // her registry: both pieces' Major Focus (one category, one power: the later start is in effect), the amulet's Minor Focus under them, the bracelet's Epic, and a Legendary whose caster her game never saw
        static EnchantmentDesc On(uint spell, ushort category, uint power, double start, uint caster) =>
            new((ushort)spell, 1, category, 0, power, start, -1, caster, 0, 0, 0, 0, 0, 0, 0, EnchantmentBucket.Additive);
        state.Self.Qualities.Enchantments =
        [
            On(MajorFocus, 100, 2, -10, Amulet),
            On(MinorFocus, 100, 1, -10, Amulet),
            On(MajorFocus, 100, 2, 0, Bracelet),
            On(EpicWill, 101, 3, 0, Bracelet),
            On(LegendaryLore, 102, 4, 0, Stranger),
        ];

        using var doc = JsonDocument.Parse(SteerPicture.Sheet(SteerPicture.ArmourSection, world.Trip.View, null));
        var root = doc.RootElement;
        output.WriteLine(root.GetRawText());
        var pieces = root.GetProperty("worn").EnumerateArray().Concat(root.GetProperty("carried").EnumerateArray()).ToDictionary(c => c.GetProperty("guid").GetString()!);

        // each piece: its cantrips by tier (minor, major, epic, legendary; a spell the table lacks is no cantrip), whether its spells work and why not
        (uint Guid, int[]? Tiers, bool? Lit, string Why)[] rows =
        [
            (Coat, [0, 0, 0, 0], true, ""),
            (Amulet, [1, 1, 0, 0], true, ""),
            (Bracelet, [0, 1, 1, 0], false, " < 250"), // her Arcane Lore from her attributes alone is below it
            (Ring, [0, 0, 0, 1], false, "out of mana"),
            (Gloves, null, null, ""),
        ];
        foreach (var (guid, tiers, lit, why) in rows)
        {
            var p = pieces[SteerJson.Guid(guid)];
            var cantrips = p.GetProperty("cantrips");
            var activates = p.GetProperty("activates");
            if (tiers is null)
            {
                Assert.Equal((JsonValueKind.Null, JsonValueKind.Null), (cantrips.ValueKind, activates.ValueKind)); // never examined: not known
                continue;
            }

            Assert.Equal(tiers, new[] { cantrips.GetProperty("minor").GetInt32(), cantrips.GetProperty("major").GetInt32(), cantrips.GetProperty("epic").GetInt32(), cantrips.GetProperty("legendary").GetInt32() });
            Assert.Equal(lit, activates.GetProperty("ok").GetBoolean());
            Assert.Contains(why, activates.GetProperty("why").GetString(), StringComparison.Ordinal);
        }

        // the cantrips on her: highest tier first, each with whether it is in effect, what covers it, and the worn piece that cast it
        var on = root.GetProperty("cantrips_in_effect").EnumerateArray().Select(c => (
            c.GetProperty("spell").GetString(),
            c.GetProperty("tier").GetInt32(),
            c.GetProperty("in_effect").GetBoolean(),
            c.GetProperty("covered_by").ValueKind == JsonValueKind.Null ? null : c.GetProperty("covered_by").GetProperty("guid").GetString(),
            c.GetProperty("from").ValueKind == JsonValueKind.Null ? null : c.GetProperty("from").GetProperty("name").GetString(),
            c.GetProperty("from_why").GetString())).ToList();
        Assert.Equal(
            [
                ("Legendary Arcane Prowess", 4, true, null, null, "its caster is not known to her game"),
                ("Epic Willpower", 3, true, null, "Bracelet", ""),
                ("Major Focus", 2, false, SteerJson.Guid(Bracelet), "Amulet", ""),
                ("Major Focus", 2, true, null, "Bracelet", ""),
                ("Minor Focus", 1, false, SteerJson.Guid(Bracelet), "Amulet", ""),
            ],
            on);
        var from = root.GetProperty("cantrips_in_effect")[1].GetProperty("from");
        Assert.Equal(["guid", "name", "slot"], Names(from));
        Assert.Equal("WristWearLeft", from.GetProperty("slot").GetString());

        world.Trip.View.State.Self.Qualities.Ints[PlayerQualities.GenderProperty] = AutopilotVoice.Man; // the same sheet of a man
        using var his = JsonDocument.Parse(SteerPicture.Sheet(SteerPicture.ArmourSection, world.Trip.View, null));
        Assert.Equal("its caster is not known to his game", his.RootElement.GetProperty("cantrips_in_effect")[0].GetProperty("from_why").GetString());
    }

    [Fact]
    public void A_piece_held_elsewhere_is_judged_as_the_same_piece_carried_is()
    {
        const uint Banked = 0x8000A0F2, NoStats = 0x8000A0F3, NoPlace = 0x8000A0F4;
        var world = new AutopilotRig.ApWorld(AutopilotRig.Den, output);
        var v = world.Trip.Vendor;
        var state = world.Trip.View.State;

        v.Arrive(Coat, "Leather Coat", 42, ArmorType, 30, validLocations: ChestUpperArm, priority: 0x400 | 0x1000);
        v.Put(Coat);
        v.R.Server((p, s) => AceM3Writers.WieldObject(p, s, Coat, (int)ChestUpperArm));
        v.Arrive(Plate, "Breastplate", 43, ArmorType, 30, validLocations: (uint)EquipMask.ChestArmor, priority: 0x400);
        v.Put(Plate);
        v.R.Tick();
        state.Appraisals.Add(Answer(Coat, 100), 0);
        state.Appraisals.Add(Answer(Plate, 200), 0);
        state.Self.Qualities.Attributes.TryAdd(1, new AttributeDesc(1, 0, 100, 0));
        state.Self.Qualities.Enchantments = [new EnchantmentDesc(1, 1, 1, 0, 100, 0, -1, Coat, 0, 0, 0, 0x9001, 1, 10, 0, EnchantmentBucket.Additive)];

        using var mine = JsonDocument.Parse(SteerPicture.Sheet(SteerPicture.ArmourSection, world.Trip.View, null));
        var carried = Assert.Single(mine.RootElement.GetProperty("carried").EnumerateArray());

        // the same breastplate as the buff bot records it, under a guid her game has never seen; one he has not examined; one whose record does not say where it is worn
        Assert.True(state.Appraisals.TryGet(Plate, out var appraisal));
        var stats = SteerJson.Text(w => BotItemStats.Write(w, appraisal, _ => null));
        var args = $$"""
            {"section":"away","pieces":[
              {"guid":"{{SteerJson.Guid(Banked)}}","name":"Breastplate","item_type":{{ArmorType}},"valid_locations":{{(uint)EquipMask.ChestArmor}},"priority":1024,"stats":{{stats}}},
              {"guid":"{{SteerJson.Guid(NoStats)}}","name":"Cap","item_type":{{ArmorType}},"valid_locations":{{(uint)EquipMask.HeadWear}},"priority":16384},
              {"guid":"{{SteerJson.Guid(NoPlace)}}","name":"Old Record","stats":{{stats}}},
              {"name":"no guid"}]}
            """;
        var order = new SteerOrder("away-1", SteerKinds.Sheet, JsonDocument.Parse(args).RootElement.Clone(), "test", "", DateTimeOffset.UnixEpoch, 30, new SteerGuard(null, null, null, null), false);

        using var doc = JsonDocument.Parse(SteerPicture.Sheet(SteerPicture.AwaySection, world.Trip.View, null, new SteerSheetArgs(Away: SteerPicture.AwayPieces(order))));
        output.WriteLine(doc.RootElement.GetRawText());
        var pieces = doc.RootElement.GetProperty("pieces").EnumerateArray().ToList();
        Assert.Equal(new[] { Banked, NoStats, NoPlace }.Select(SteerJson.Guid), pieces.Select(p => p.GetProperty("guid").GetString()));

        var banked = pieces[0];
        Assert.Equal(Names(carried).Where(n => n != "where"), Names(banked));
        foreach (var key in new[] { "name", "coverage", "slot", "examined", "al", "protections", "protections_base", "spells", "spell_ids", "cantrips", "wearable", "activates", "if_worn" })
        {
            Assert.Equal(carried.GetProperty(key).GetRawText(), banked.GetProperty(key).GetRawText());
        }

        Assert.Equal([SteerJson.Guid(Coat)], banked.GetProperty("if_worn").GetProperty("takes_off").EnumerateArray().Select(g => g.GetString()));
        Assert.Equal((false, "unexamined"), (pieces[1].GetProperty("wearable").GetProperty("ok").GetBoolean(), pieces[1].GetProperty("wearable").GetProperty("why").GetString()));
        Assert.Equal(JsonValueKind.Null, pieces[1].GetProperty("if_worn").ValueKind);
        Assert.True(pieces[2].GetProperty("wearable").GetProperty("ok").GetBoolean());
        Assert.Equal(JsonValueKind.Null, pieces[2].GetProperty("if_worn").ValueKind); // what it would take off cannot be said
    }

    private static List<(string, long)> Effects(JsonElement effects) => [.. effects.EnumerateArray().Select(e => (e.GetProperty("stat").GetString()!, e.GetProperty("delta").GetInt64()))];
}
