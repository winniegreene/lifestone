using System.Text.Json.Nodes;
using Lifestone.Mcp.Rpc;
using Lifestone.Mcp.Run;
using Lifestone.Mcp.Tools;
using Lifestone.Mcp.Web;

namespace Lifestone.Mcp.Tests;

/// <summary>
/// The gear page's doll (docs/gear-page.md, "The doll"): <c>doll_render</c>, the owner's alone, writes one order of its kind under the writer lock and
/// answers from the desk's report with its evidence; the sheet tool's examine arguments are refused by name before any probe. The desk is played by
/// hand-written files, as in the rest of the class.
/// </summary>
public sealed partial class ActToolTests
{
    [Fact]
    public async Task Doll_render_is_the_owners_alone_and_writes_one_order_whose_report_and_evidence_are_its_answer()
    {
        WriteStatus();
        foreach (var role in new[] { McpRole.Observer, McpRole.Director })
        {
            Assert.DoesNotContain(Tools(role).All, t => t.Name == "doll_render");
        }

        var tools = Tools(McpRole.Owner);
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var call = Call(tools, "doll_render", new JsonObject { ["why"] = GearApi.Why, ["stance"] = "rest" }, cancel.Token);

        var file = await WaitForInboxFile(cancel.Token);
        var order = JsonNode.Parse(await DeskFiles.ReadAsync(file, cancel.Token))!;
        Assert.Equal(InboxWriter.DollRender, order["kind"]!.GetValue<string>());
        Assert.Equal("owner", order["by"]!.GetValue<string>());
        Assert.Equal("rest", order["args"]!["stance"]!.GetValue<string>());
        Assert.Equal(GearApi.Why, order["why"]!.GetValue<string>());
        Assert.True(File.Exists(Path.Combine(_dir, RunFolder.WriterLockFile)));

        var id = order["id"]!.GetValue<string>();
        WriteReport(id, InboxWriter.DollRender, "done", "drawn", """{"file":"shots/doll-rest.png","stance":"rest","width":400,"height":600,"gear":"g1"}""");
        var answer = await call.WaitAsync(cancel.Token);
        Assert.Null(answer.Refusal);
        Assert.Equal(["id", "state", "name", "detail", "evidence"], answer.Body!.AsObject().Select(p => p.Key));
        Assert.Equal(("done", "g1"), (answer.Body!["state"]!.GetValue<string>(), answer.Body!["evidence"]!["gear"]!.GetValue<string>()));
    }

    [Theory]
    [InlineData("""{}""", "bad-args: why is required")]
    [InlineData("""{"why":"a picture","stance":"sitting"}""", "bad-args: stance is combat or rest")]
    [InlineData("""{"why":"a picture","stance":1}""", "bad-args: stance is combat or rest")]
    [InlineData("""{"why":"a picture","name":"x"}""", "bad-args: 'name' is no argument of doll_render")]
    public async Task A_bad_doll_render_is_refused_before_any_inbox_file_exists(string args, string refusal)
    {
        WriteStatus();
        Assert.StartsWith(refusal, (await Call(Tools(McpRole.Owner), "doll_render", Json(args))).Refusal, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Inbox));
    }

    [Fact]
    public async Task A_doll_render_on_a_closed_desk_is_refused_desk_stale()
    {
        WriteStatus(open: false);
        Assert.StartsWith("desk-stale", (await Call(Tools(McpRole.Owner), "doll_render", Json("""{"why":"a picture"}"""))).Refusal, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Inbox));
    }

    [Theory]
    [InlineData("""{"section":"examine"}""", "bad-args: examine needs guid")]
    [InlineData("""{"section":"examine","guid":"80001234"}""", "bad-args: examine needs guid")]
    [InlineData("""{"section":"examine","guid":"0x80001234","appraise":"yes"}""", "bad-args: appraise is true or false")]
    [InlineData("""{"section":"doll","guid":"0x80001234"}""", "bad-args: guid and appraise belong to section examine")]
    [InlineData("""{"section":"armour","appraise":true}""", "bad-args: guid and appraise belong to section examine")]
    public async Task The_sheet_tools_examine_arguments_are_refused_by_name_before_any_probe(string args, string refusal)
    {
        WriteStatus();
        Assert.StartsWith(refusal, (await Call(Tools(McpRole.Observer), "sheet", Json(args))).Refusal, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Inbox));
        Assert.Contains("doll", McpTools.SheetSections);
        Assert.Contains("examine", McpTools.SheetSections);
    }
}
