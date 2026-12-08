using System.Text.Json.Nodes;
using Lifestone.Mcp.Web;

namespace Lifestone.Mcp.Tests;

/// <summary>The gear page's memory of pieces her game no longer knows (<see cref="GearSeen"/>), over sheets written by hand.</summary>
public sealed class GearSeenTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 8, 15, 5, 4, TimeSpan.Zero);

    // Two carried pieces behind Arcane Lore, examined, as the armour sheet lists them.
    private const string Examined = """
        {"worn":[{"guid":"0x80000001","name":"Girth","examined":true,"spells":["Major Sprint"],"spell_ids":[2529]}],
         "carried":[
           {"guid":"0x80000011","name":"Tunic","where":"side","examined":true,"spells":["Major Quickness"],"spell_ids":[2575],"al":null,
            "wearable":{"ok":true,"why":""},"activates":{"ok":false,"why":"activation: Arcane Lore 218 < 226 (its spells would stay off)"},"if_worn":{"takes_off":[],"parts":{}}},
           {"guid":"0x80000012","name":"Bracelet","where":"side","examined":true,"spells":["Major Mana Conversion Prowess"],"spell_ids":[2525],"al":{"base":200,"now":400},
            "wearable":{"ok":true,"why":""},"activates":{"ok":false,"why":"activation: Arcane Lore 218 < 231 (its spells would stay off)"},"if_worn":{"takes_off":[],"parts":{}}}]}
        """;

    // The same pieces once her game has let their appraisals go, and one it never knew.
    private static string Forgotten(string wornGuid) => $$"""
        {"worn":[{"guid":"{{wornGuid}}","name":"Girth","examined":true,"spells":["Major Sprint"],"spell_ids":[2529]}],
         "carried":[
           {{Unread("0x80000011", "Tunic")}},{{Unread("0x80000012", "Bracelet")}},{{Unread("0x80000013", "Turban")}}]}
        """;

    private static string Unread(string guid, string name) =>
        $$"""{"guid":"{{guid}}","name":"{{name}}","where":"side","examined":false,"spells":null,"spell_ids":null,"al":null,"wearable":{"ok":false,"why":"unexamined"},"activates":null,"if_worn":null}""";

    private static readonly JsonObject Skills = JsonNode.Parse("""{"skills":[{"id":14,"name":"Arcane Lore","class":2,"current":227}]}""")!.AsObject();

    private static JsonObject Parse(string sheet) => JsonNode.Parse(sheet)!.AsObject();

    private static JsonObject Row(JsonObject sheet, string name) => sheet["carried"]!.AsArray().Select(p => p!.AsObject()).Single(p => p["name"]!.GetValue<string>() == name);

    [Fact]
    public void A_piece_her_game_has_let_go_shows_as_last_seen_with_its_requirement_judged_against_her_skill_now()
    {
        var seen = new GearSeen();
        seen.Apply(Parse(Examined), null, Skills, At);
        // Koji's list says less about a piece than her sheet did: it does not replace the look.
        seen.Apply(null, JsonNode.Parse("""[{"guid":"0x80000012","name":"Bracelet","where":"koji","examined":true,"spells":["Major Mana Conversion Prowess"]}]""")!.AsArray(), Skills, At.AddMinutes(10));

        var sheet = Parse(Forgotten("0x80000001"));
        seen.Apply(sheet, null, Skills, At.AddMinutes(40));

        var tunic = Row(sheet, "Tunic");
        Assert.True(tunic["examined"]!.GetValue<bool>());
        Assert.Equal("2026-12-08T15:05:04Z", tunic["seen_utc"]!.GetValue<string>());
        Assert.Null(tunic["activates"]); // 227 meets the 226 it needed; whether anything else stands behind it is not claimed
        Assert.NotNull(tunic["if_worn"]);
        var bracelet = Row(sheet, "Bracelet");
        Assert.Equal("activation: Arcane Lore 227 < 231 (its spells would stay off)", bracelet["activates"]!["why"]!.GetValue<string>());
        Assert.Equal("""{"base":200}""", bracelet["al"]!.ToJsonString()); // not what her buffs made of it then
        Assert.False(Row(sheet, "Turban")["examined"]!.GetValue<bool>());

        var table = GearCantrips.Of(sheet, null, null, Skills);
        Assert.Equal(1, table["unread"]!.GetValue<int>());
        var states = table["families"]!.AsArray().SelectMany(f => f!["holds"]!.AsArray())
            .ToDictionary(h => h!["piece"]!.GetValue<string>(), h => h!["state"]!.GetValue<string>(), StringComparer.Ordinal);
        Assert.Equal(("ready", "blocked"), (states["Tunic"], states["Bracelet"]));

        // Once she wears something else, what wearing it would have changed no longer holds.
        var swapped = Parse(Forgotten("0x80000002"));
        seen.Apply(swapped, null, Skills, At.AddMinutes(60));
        Assert.Null(Row(swapped, "Tunic")["if_worn"]);
    }
}
