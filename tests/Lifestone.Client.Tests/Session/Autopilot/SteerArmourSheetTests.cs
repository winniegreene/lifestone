using System.Collections.Immutable;
using System.Text.Json;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The steer sheet's <c>armour</c> section (docs/instructions.md section 16, "2026-11-26, the armour sheet") over the desk world. What this proves: the JSON shape the gear page reads, each part's armour from the worn pieces' examinations,
/// a worn piece's effects from the registry entries it cast, and for each carried armour, clothing or jewellery piece whether she can wear it, what it takes off and what the swap changes; an item never examined carries no number.
/// </summary>
public sealed class SteerArmourSheetTests(ITestOutputHelper output)
{
    private const uint Coat = 0x8000A001, Plate = 0x8000A002, Cap = 0x8000A003, Gloves = 0x8000A004, Ring = 0x8000A005, Potion = 0x8000A006;
    private const uint ArmorType = 0x2, JewelryType = 0x8, MiscType = 0x80;
    private const uint ChestUpperArm = (uint)(EquipMask.ChestArmor | EquipMask.UpperArmArmor);

    private static IdentifyResponseMsg Answer(uint guid, int? armour, float slash = 1.2f) => new(
        guid,
        IdentifyResponseFlags.IntStatsTable | (armour is null ? IdentifyResponseFlags.None : IdentifyResponseFlags.ArmorProfile),
        true,
        (armour is { } al ? new Dictionary<uint, int> { [28] = al, [5] = 100 } : new Dictionary<uint, int> { [5] = 10 }).ToImmutableDictionary(),
        ImmutableDictionary<uint, long>.Empty,
        ImmutableDictionary<uint, bool>.Empty,
        ImmutableDictionary<uint, double>.Empty,
        ImmutableDictionary<uint, string>.Empty,
        ImmutableDictionary<uint, uint>.Empty,
        [],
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
        Assert.Equal(["v", "section", "at_utc", "level", "body_armour", "parts", "worn", "carried"], Names(root));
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
        Assert.Equal(["guid", "name", "coverage", "icon", "examined", "al", "protections", "protections_base", "spells", "spell_ids", "slot", "part_share", "effects"], Names(coat));
        Assert.Equal(["chest", "upper_arm"], coat.GetProperty("coverage").EnumerateArray().Select(c => c.GetString()));
        Assert.Equal("ChestArmor|UpperArmArmor", coat.GetProperty("slot").GetString());
        Assert.Equal(["id", "underlay", "overlay", "type", "effects"], Names(coat.GetProperty("icon")));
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
        Assert.Equal(JsonValueKind.Null, ring.GetProperty("al").ValueKind);
        Assert.Empty(ring.GetProperty("coverage").EnumerateArray());
        Assert.Empty(ring.GetProperty("if_worn").GetProperty("takes_off").EnumerateArray());
        Assert.Empty(ring.GetProperty("if_worn").GetProperty("parts").EnumerateObject());
    }

    private static List<(string, long)> Effects(JsonElement effects) => [.. effects.EnumerateArray().Select(e => (e.GetProperty("stat").GetString()!, e.GetProperty("delta").GetInt64()))];
}
