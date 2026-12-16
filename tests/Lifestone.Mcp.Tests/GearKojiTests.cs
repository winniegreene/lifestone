using System.Text.Json.Nodes;
using Lifestone.Mcp.Rpc;
using Lifestone.Mcp.Tools;
using Lifestone.Mcp.Web;

namespace Lifestone.Mcp.Tests;

/// <summary>The gear page's pieces in Koji's bank: what the Arcane Lore they need says (<see cref="GearKoji"/>), and the window layout they borrow.</summary>
public sealed class GearKojiTests
{
    private const string Stored = """
        [{"guid":"0x80004B92","name":"Beret","where":"koji","place":"Koji's bank #22","examined":true,"lore_needed":269,"spells":["Armor Self V","Major Focus"]},
         {"guid":"0x80004B93","name":"Ring","where":"koji","place":"Koji's bank #25","examined":true,"lore_needed":51,"spells":["Major Magic Resistance"]},
         {"guid":"0x80004B94","name":"Wand","where":"koji","place":"Koji's bank #14","examined":true,"lore_needed":null,"spells":["Major Arcane Prowess"]},
         {"guid":"0x80004B95","name":"Gold Ring","where":"villa","place":"chest 1","examined":true,"lore_needed":900,"spells":["Major Strength"]}]
        """;

    private static JsonObject Skills(int lore) => JsonNode.Parse($$"""{"skills":[{"id":14,"name":"Arcane Lore","class":2,"current":{{lore}}}]}""")!.AsObject();

    [Fact]
    public void A_piece_in_kojis_bank_is_judged_against_her_arcane_lore_and_the_table_says_what_it_needs()
    {
        var stored = JsonNode.Parse(Stored)!.AsArray();
        GearKoji.Judge(stored, Skills(239));

        var by = stored.Select(r => r!.AsObject()).ToDictionary(r => r["name"]!.GetValue<string>());
        Assert.Equal("activation: Arcane Lore 239 < 269", by["Beret"]["activates"]!["why"]!.GetValue<string>());
        Assert.False(by["Beret"]["activates"]!["ok"]!.GetValue<bool>());
        Assert.Null(by["Ring"]["activates"]); // met: nothing is claimed
        Assert.Null(by["Wand"]["activates"]); // no requirement named
        Assert.False(by["Gold Ring"].ContainsKey("activates")); // a villa piece is not Koji's

        var table = GearCantrips.Of(new JsonObject { ["worn"] = new JsonArray(), ["carried"] = new JsonArray() }, stored, null, Skills(239));
        var hold = table["families"]!.AsArray().SelectMany(f => f!["holds"]!.AsArray()).Select(h => h!.AsObject()).Single(h => h["spell"]!.GetValue<string>() == "Major Focus");
        Assert.Equal("stored", hold["state"]!.GetValue<string>());
        Assert.Equal(("Arcane Lore", 239, 269), (hold["need"]!["what"]!.GetValue<string>(), hold["need"]!["have"]!.GetValue<int>(), hold["need"]!["need"]!.GetValue<int>()));

        // Her skills unread: the rows are left as they were, claiming nothing.
        var unread = JsonNode.Parse(Stored)!.AsArray();
        GearKoji.Judge(unread, null);
        Assert.All(unread.Select(r => r!.AsObject()), r => Assert.False(r.ContainsKey("activates")));
    }

    [Fact]
    public async Task A_banked_row_carries_what_her_game_judged_of_it_and_keeps_that_while_her_game_cannot_be_asked()
    {
        var clock = new TestClock(new DateTimeOffset(2026, 11, 24, 12, 0, 0, TimeSpan.Zero));
        var asked = 0;
        var running = true;
        static ToolSpec Tool(string name, Func<JsonObject, ToolAnswer> run) => new(name, name, [], false, (args, _) => Task.FromResult(run(args)));
        var api = new GearApi(
        [
            Tool("sheet", args => args["section"]!.GetValue<string>() switch
            {
                "armour" => new ToolAnswer(new JsonObject { ["worn"] = new JsonArray(), ["carried"] = new JsonArray(), ["cantrips_in_effect"] = new JsonArray() }),
                "away" when running && ++asked > 0 => new ToolAnswer(JsonNode.Parse("""
                    {"pieces":[{"guid":"0x80004B92","name":"Beret","examined":true,"slot":"HeadWear","wearable":{"ok":false,"why":"level 80 < 150"},"if_worn":null,"icon":null},
                               {"guid":"0x80004B93","name":"Ring","examined":false,"slot":"FingerWearLeft|FingerWearRight"}]}
                    """)!.AsObject()),
                _ => ToolAnswer.Refused("offline: not running"),
            }),
            Tool("storage", _ => new ToolAnswer(new JsonObject
            {
                ["items"] = JsonNode.Parse("""
                    [{"guid":"0x80004B92","name":"Beret","where":"koji","examined":true,"icon":{"id":7}},
                     {"guid":"0x80004B93","name":"Ring","where":"koji","examined":false}]
                    """),
            })),
        ], null, clock);

        async Task<Dictionary<string, JsonObject>> Rows() => (await api.StateAsync(CancellationToken.None))["storage"]!["items"]!.AsArray().Select(r => r!.AsObject()).ToDictionary(r => r["name"]!.GetValue<string>());

        var rows = await Rows();
        Assert.Equal(("HeadWear", "level 80 < 150", 7), (rows["Beret"]["slot"]!.GetValue<string>(), rows["Beret"]["wearable"]!["why"]!.GetValue<string>(), rows["Beret"]["icon"]!["id"]!.GetValue<int>())); // the icon stays his
        Assert.False(rows["Ring"].ContainsKey("slot")); // her game judged nothing of a piece he has not appraised

        await Rows();
        Assert.Equal(1, asked); // once a minute, not at every read of the page

        running = false;
        clock.Advance(GearApi.AwayKept);
        Assert.Equal("HeadWear", (await Rows())["Beret"]["slot"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_piece_the_game_does_not_hold_borrows_the_window_layout_of_a_worn_one_once_under_its_own_title()
    {
        var asked = new List<string>();
        var sheet = new ToolSpec("sheet", "sheet", [], false, (args, _) =>
        {
            var section = args["section"]!.GetValue<string>();
            var guid = args["guid"]?.GetValue<string>();
            asked.Add(section + " " + guid);
            JsonObject body = (section, guid) switch
            {
                ("armour", _) => new JsonObject { ["worn"] = new JsonArray(new JsonObject { ["guid"] = "0x80000001", ["name"] = "Cap", ["examined"] = true }), ["carried"] = new JsonArray() },
                ("examine", "0x80000001") => new JsonObject { ["guid"] = guid, ["name"] = "Cap", ["window"] = new JsonObject { ["w"] = 300, ["h"] = 400, ["title"] = "Cap" }, ["lines"] = new JsonArray() },
                _ => new JsonObject { ["guid"] = guid, ["name"] = "Beret", ["window"] = null, ["held_by"] = "koji", ["lines"] = new JsonArray() },
            };
            return Task.FromResult(new ToolAnswer(body));
        });
        var api = new GearApi([sheet], null);
        await api.LookAsync(CancellationToken.None);

        var first = (await api.ExamineAsync("0x80004B92", false, CancellationToken.None)).Body["answer"]!;
        Assert.Equal((300, 400, "Beret"), (first["window"]!["w"]!.GetValue<int>(), first["window"]!["h"]!.GetValue<int>(), first["window"]!["title"]!.GetValue<string>()));
        var second = (await api.ExamineAsync("0x80004B92", false, CancellationToken.None)).Body["answer"]!;
        Assert.Equal(300, second["window"]!["w"]!.GetValue<int>());
        Assert.Equal(1, asked.Count(a => a == "examine 0x80000001")); // the layout was asked for once
    }
}
