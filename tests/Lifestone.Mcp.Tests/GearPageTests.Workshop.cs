using System.Text.Json.Nodes;
using Lifestone.Mcp.Rpc;
using Lifestone.Mcp.Run;
using Lifestone.Mcp.Tools;
using Lifestone.Mcp.Web;

namespace Lifestone.Mcp.Tests;

public sealed partial class GearPageTests
{
    [Fact]
    public async Task The_gear_markup_separates_tinkering_and_status_carries_the_displayed_session_and_revisions()
    {
        using var reader = new StreamReader(typeof(GearSite).Assembly.GetManifestResourceStream(GearSite.PageResource)!);
        var page = await reader.ReadToEndAsync();
        Assert.Contains("id=\"tabtinker\" aria-controls=\"tinkerview\"", page, StringComparison.Ordinal);
        Assert.Contains("id=\"tinkerview\" class=\"hidden\" role=\"tabpanel\" aria-labelledby=\"tabtinker\"", page, StringComparison.Ordinal);
        Assert.Contains("id=\"profilecheck\"", page, StringComparison.Ordinal);
        Assert.Contains("id=\"profilereload\"", page, StringComparison.Ordinal);
        Assert.Contains("/api/autopilot/check", page, StringComparison.Ordinal);
        Assert.Contains("/api/autopilot/reload", page, StringComparison.Ordinal);
        Assert.DoesNotContain("tinkerHistory(", page[page.IndexOf("function renderWorkshop()", StringComparison.Ordinal)..page.IndexOf("function renderTinkering(", StringComparison.Ordinal)], StringComparison.Ordinal);

        var tools = new[] { "status", "storage", "sheet" }.Select(name => new ToolSpec(name, name, [], false, (_, _) =>
            Task.FromResult(new ToolAnswer(name == "status"
                ? JsonNode.Parse("""{"orders":true,"character":{"guid":"0x50000A12"},"autopilot_reload":{"boot":"123","revision":3,"read_revision":2,"pending":true}}""")!
                : new JsonObject())))).ToArray();
        var result = await new GearApi(tools, null).StateAsync(CancellationToken.None);
        var info = result["autopilot_reload"]!;
        Assert.Equal("123", info["boot"]!.GetValue<string>());
        Assert.Equal(3, info["revision"]!.GetValue<int>());
        Assert.Equal(2, info["read_revision"]!.GetValue<int>());
        Assert.True(info["pending"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Old_games_show_only_visible_bags_and_count_each_guid_once_across_transfers()
    {
        var inventory = JsonNode.Parse("""
            {"lists_complete":true,"pack":[{"guid":"A","name":"Salvage (100)","wcid":21050}],
             "side_packs":[{"items":[{"guid":"B","name":"Salvage (34)","wcid":21050},
                {"guid":"C","name":"Salvage (5)","wcid":21050},{"guid":"D","name":"Salvage (100)","wcid":1}]}]}
            """)!;
        var storage = JsonNode.Parse("""
            {"items":[{"guid":"a","name":"Salvage (100)","wcid":21050,"where":"koji"},
                      {"guid":"E","name":"Salvage (100)","wcid":21050,"where":"villa"}]}
            """)!;
        var tools = new[] { "status", "storage", "sheet" }.Select(name => new ToolSpec(name, name, [], false, (args, _) =>
            Task.FromResult(new ToolAnswer(name switch
            {
                "status" => JsonNode.Parse("""{"character":{"guid":"0x50000A12"}}""")!,
                "storage" => storage,
                _ => args["section"]?.ToString() == "inventory" ? inventory : new JsonObject(),
            })))).ToArray();
        var api = new GearApi(tools, null);
        var workshop = (await api.StateAsync(CancellationToken.None))["workshop"]!;
        var row = Assert.Single(workshop["materials"]!.AsArray())!;
        Assert.Equal("Green Garnet", row["name"]!.GetValue<string>());
        Assert.Equal(1, row["held"]!.GetValue<int>());
        Assert.Equal(1, row["stored"]!.GetValue<int>());
        Assert.Equal(39, row["partial"]!.GetValue<int>());
        Assert.Null(workshop["paired"]);
        Assert.Null(workshop["salvaged"]);
        inventory["lists_complete"] = false;
        row = Assert.Single((await api.StateAsync(CancellationToken.None))["workshop"]!["materials"]!.AsArray())!;
        Assert.Null(row["held"]);
        Assert.Null(row["partial"]);
    }

    [Theory]
    [InlineData("0x50000020", true)]
    [InlineData("0x50000021", false)]
    public async Task The_Wren_tab_keeps_the_selected_characters_items_separate_from_her_partners(string owner, bool matches)
    {
        var folder = Path.Combine(_dir, "run");
        File.WriteAllText(Path.Combine(folder, "status.json"), """
            {"v":1,"at_utc":"2020-01-01T00:00:00Z","character":{"name":"Qwinnie","guid":"0x50000A12"},
             "workshop":{"paired":true,"wren":{"guid":"0x50000020","level":42,"armor_tinkering":310}}}
            """);
        File.WriteAllText(Path.Combine(folder, "sheets", "wren.json"), $$$"""
            {"section":"wren","wren":{"guid":"{{{owner}}}","name":"Wren the Blurry","skills":[{"name":"Armor Tinkering","current":310}],
             "equipped":[{"name":"Work ring"}],"pack":[{"name":"Steel"}],"side_packs":[{"items":[{"name":"Iron"}]}]}}
            """);
        using var run = new RunFolder(folder);
        var api = new GearApi(new McpTools(run, null, new Redactor(), McpRole.Owner).All, null);
        var state = await api.StateAsync(CancellationToken.None);
        Assert.Equal("Cap", state["equipped"]!["equipped"]![0]!["name"]!.GetValue<string>());
        var wren = state["wren"];
        if (!matches) { Assert.Null(wren); return; }
        Assert.NotNull(wren);
        Assert.Equal("Work ring", wren["equipped"]![0]!["name"]!.GetValue<string>());
        Assert.Equal("Steel", wren["pack"]![0]!["name"]!.GetValue<string>());
        Assert.Equal("Iron", wren["side_packs"]![0]!["items"]![0]!["name"]!.GetValue<string>());
        Assert.Equal(310, wren["skills"]![0]!["current"]!.GetValue<int>());
    }

    [Fact]
    public async Task Workshop_is_read_from_the_selected_character_alongside_gear_even_for_a_saved_picture()
    {
        var folder = Path.Combine(_dir, "run");
        File.WriteAllText(Path.Combine(folder, "status.json"), """
            {"v":1,"at_utc":"2020-01-01T00:00:00Z","character":{"name":"Test Mage","guid":"0x50000A12"},
             "workshop":{"paired":true,"salvaged":9,"wren":{"level":42,"armor_tinkering":310},
                         "tinkers":[{"item":"Helm","skill":314,"chance":0.27,"outcome":"destroyed"}],
                         "materials":[{"name":"Steel","wren":4,"held":2,"partial":8,"target":9}]}}
            """);
        using var run = new RunFolder(folder);
        var api = new GearApi(new McpTools(run, null, new Redactor(), McpRole.Owner).All, null);
        var state = await api.StateAsync(CancellationToken.None);
        Assert.NotNull(state["offline"]);
        Assert.Null(state["wren"]); // Older builds report only the workshop summary.
        var report = state["workshop"]!;
        Assert.Equal(9, report["salvaged"]!.GetValue<int>());
        Assert.Equal(310, report["wren"]!["armor_tinkering"]!.GetValue<int>());
        Assert.Equal("destroyed", report["tinkers"]![0]!["outcome"]!.GetValue<string>());
        Assert.Equal(0.27, report["tinkers"]![0]!["chance"]!.GetValue<double>());
        Assert.Equal(4, report["materials"]![0]!["wren"]!.GetValue<int>());
    }
}
