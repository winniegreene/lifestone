using System.Text.Json.Nodes;
using Lifestone.Mcp.Rpc;
using Lifestone.Mcp.Run;
using Lifestone.Mcp.Tools;
using Lifestone.Mcp.Web;

namespace Lifestone.Mcp.Tests;

public sealed partial class GearPageTests
{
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
        var report = state["workshop"]!;
        Assert.Equal(9, report["salvaged"]!.GetValue<int>());
        Assert.Equal(310, report["wren"]!["armor_tinkering"]!.GetValue<int>());
        Assert.Equal("destroyed", report["tinkers"]![0]!["outcome"]!.GetValue<string>());
        Assert.Equal(0.27, report["tinkers"]![0]!["chance"]!.GetValue<double>());
        Assert.Equal(4, report["materials"]![0]!["wren"]!.GetValue<int>());
    }
}
