using System.Text.Json.Nodes;
using Lifestone.Mcp.Web;

namespace Lifestone.Mcp.Tests;

/// <summary>The gear page's cantrip table (<see cref="GearCantrips"/>) over sheets written by hand, with the spell ids of ACE's spell table.</summary>
public sealed class GearCantripsTests
{
    // Spell ids: ace-world-cantrip-stat-mods.json.
    private const uint MajorQuickness = 2575;
    private const uint MajorCreatureAptitude = 2507;
    private const uint MinorLightWeapons = 2539;
    private const uint MajorLifeAptitude = 2520;
    private const uint MajorManaProwess = 2525;
    private const uint MinorManaProwess = 2560;
    private const uint MajorSprint = 2529;

    private const string Armour = """
        {"worn":[
           {"guid":"0x80000001","name":"Greaves","examined":true,"spells":["Major Creature Enchantment Aptitude","Minor Light Weapon Aptitude","Impenetrability V"],"spell_ids":[2507,2539,1486]},
           {"guid":"0x80000002","name":"Necklace","examined":true,"spells":["Minor Mana Conversion Prowess"],"spell_ids":[2560]},
           {"guid":"0x80000003","name":"Girth","examined":true,"spells":["Major Sprint"],"spell_ids":[2529]},
           {"guid":"0x80000004","name":"Cowl","examined":false,"spells":null}],
         "carried":[
           {"guid":"0x80000011","name":"Leggings","where":"side","examined":true,"spells":["Major Life Magic Aptitude"],"spell_ids":[2520],
            "wearable":{"ok":true,"why":""},"activates":{"ok":false,"why":"activation: Arcane Lore 227 < 278 (its spells would stay off)"},
            "if_worn":{"takes_off":["0x80000001"],"pinned_in_way":[],"parts":{"lower_leg":{"slash":-551,"fire":-598.9}}}},
           {"guid":"0x80000012","name":"Bracelet","where":"side","examined":true,"spells":["Major Mana Conversion Prowess"],"spell_ids":[2525],
            "wearable":{"ok":true,"why":""},"activates":{"ok":false,"why":"activation: Arcane Lore 227 < 231"},"if_worn":{"takes_off":[],"parts":{}}},
           {"guid":"0x80000013","name":"Tunic","where":"main","examined":true,"spells":["Major Quickness"],"spell_ids":[2575],
            "wearable":{"ok":true,"why":""},"activates":{"ok":true,"why":""},"if_worn":{"takes_off":[],"parts":{}}}]}
        """;

    private const string Stored = """[{"guid":"0x80000021","name":"Ring","where":"koji","place":"Koji's bank #3","examined":true,"spells":["Rejuvenation Self V","Minor Invulnerability"]}]""";

    private const string Skills = """{"skills":[{"id":16,"class":2},{"id":31,"class":2},{"id":33,"class":3},{"id":45,"class":1}]}""";

    private static JsonObject Table(string armour, string? buffs, string stored = Stored) => GearCantrips.Of(
        JsonNode.Parse(armour)!.AsObject(), JsonNode.Parse(stored)!.AsArray(), buffs is null ? null : JsonNode.Parse(buffs)!.AsObject(), JsonNode.Parse(Skills)!.AsObject());

    private static string Buffs(params uint[] ids) => $$"""{"buffs":[{{string.Join(',', ids.Select(i => $$"""{"spell":{{i}}}"""))}}]}""";

    private static List<string> Families(JsonObject table) => [.. table["families"]!.AsArray().Select(f => f!["family"]!.GetValue<string>())];

    private static JsonObject Hold(JsonObject table, string piece, string spell) => table["families"]!.AsArray()
        .SelectMany(f => f!["holds"]!.AsArray()).Select(h => h!.AsObject()).Single(h => h["piece"]!.GetValue<string>() == piece && h["spell"]!.GetValue<string>() == spell);

    private static string State(JsonObject table, string piece, string spell) => Hold(table, piece, spell)["state"]!.GetValue<string>();

    private static List<string> Texts(JsonNode? list) => [.. list!.AsArray().Select(x => x!.GetValue<string>())];

    [Fact]
    public void An_older_games_buffs_tell_what_is_on_and_the_families_come_by_what_she_can_better_first()
    {
        var table = Table(Armour, Buffs(MajorCreatureAptitude, MinorManaProwess, MajorSprint));

        Assert.Equal("buffs", table["judged"]!.GetValue<string>());
        Assert.Equal(1, table["unread"]!.GetValue<int>());
        // A Major she can wear now, then those behind a requirement by how far short she is, then those already on; Minor-only families last.
        Assert.Equal(["Quickness", "Mana Conversion Prowess", "Life Magic Aptitude", "Creature Enchantment Aptitude", "Sprint", "Invulnerability", "Light Weapon Aptitude"], Families(table));

        Assert.Equal("on", State(table, "Girth", "Major Sprint"));
        Assert.Equal("off", State(table, "Greaves", "Minor Light Weapon Aptitude"));
        Assert.Equal("ready", State(table, "Tunic", "Major Quickness"));
        Assert.Equal("blocked", State(table, "Bracelet", "Major Mana Conversion Prowess"));
        Assert.Equal("stored", State(table, "Ring", "Minor Invulnerability"));

        var need = Hold(table, "Bracelet", "Major Mana Conversion Prowess")["need"]!;
        Assert.Equal(("Arcane Lore", 227, 231), (need["what"]!.GetValue<string>(), need["have"]!.GetValue<int>(), need["need"]!.GetValue<int>()));

        var mana = table["families"]!.AsArray()[1]!;
        Assert.Equal(("Mana Conversion", "trained", 2, 1), (mana["boosts"]!.GetValue<string>(), mana["class"]!.GetValue<string>(), mana["tier"]!.GetValue<int>(), mana["on"]!.GetValue<int>()));
        Assert.Equal("attribute", table["families"]!.AsArray()[0]!["class"]!.GetValue<string>());
        Assert.Equal(15, Hold(table, "Tunic", "Major Quickness")["bonus"]!.GetValue<double>());
    }

    [Fact]
    public void A_swap_names_what_it_takes_off_what_she_would_lose_and_where_her_armour_drops()
    {
        var leggings = Hold(Table(Armour, Buffs(MajorCreatureAptitude, MinorLightWeapons)), "Leggings", "Major Life Magic Aptitude");

        Assert.Equal("Greaves", leggings["takes_off"]![0]!["name"]!.GetValue<string>());
        Assert.Equal(["Major Creature Enchantment Aptitude", "Minor Light Weapon Aptitude"], Texts(leggings["loses"]));
        Assert.Equal(["lower_leg"], Texts(leggings["less_armour"]));
        Assert.Empty(Texts(leggings["more_armour"]));
    }

    [Fact]
    public void The_registry_decides_where_the_sheet_lists_it_and_with_neither_a_worn_one_is_only_worn()
    {
        var listed = Armour.Replace("{\"worn\":[", """{"cantrips_in_effect":[{"id":2529,"in_effect":true,"from":{"guid":"0x80000003"}},{"id":2560,"in_effect":false,"from":{"guid":"0x80000002"}}],"worn":[""", StringComparison.Ordinal);
        var table = Table(listed, null);
        Assert.Equal("registry", table["judged"]!.GetValue<string>());
        Assert.Equal("on", State(table, "Girth", "Major Sprint"));
        Assert.Equal("covered", State(table, "Necklace", "Minor Mana Conversion Prowess"));
        Assert.Equal("off", State(table, "Greaves", "Major Creature Enchantment Aptitude"));

        var blind = Table(Armour, null);
        Assert.Null(blind["judged"]);
        Assert.Equal("worn", State(blind, "Girth", "Major Sprint"));
    }

    [Fact]
    public void No_armour_sheet_leaves_only_what_is_put_away()
    {
        var table = GearCantrips.Of(new JsonObject { ["missing"] = "offline" }, JsonNode.Parse(Stored)!.AsArray(), null, null);
        Assert.Equal(["Invulnerability"], Families(table));
        Assert.Null(table["families"]![0]!["class"]);
    }
}
