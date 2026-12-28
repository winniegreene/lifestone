using System.Text.Json.Nodes;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Mcp.Run;
using Lifestone.Mcp.Tools;
using Lifestone.Mcp.Web;

namespace Lifestone.Mcp.Tests;

/// <summary>
/// Her settings file through the MCP (docs/session.md section 220, "Changed in play"): <c>settings</c> reads the desk's <c>settings</c> sheet for every role, and <c>set_setting</c>, the owner's alone, reads the line here
/// with the game's own reader (a bad one writes nothing) and writes one <c>settings</c> order the desk's own parser reads back. The desk is played by hand-written files, as in the rest of the class; no game runs.
/// </summary>
public sealed partial class ActToolTests
{
    [Fact]
    public async Task Gear_refresh_is_private_to_the_owner_page_and_sends_no_path_or_edit()
    {
        WriteStatus();
        var tools = Tools(McpRole.Owner);
        Assert.DoesNotContain(tools.All, t => t.Name == "gear_reload");
        var api = new GearApi([.. tools.All, tools.GearReload], null);
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var body = """{"guid":"0x50000001","boot":"23"}"""u8.ToArray();
        Assert.Equal(400, (await api.PostAsync("/api/autopilot/reload", """{"guid":"0x50000001","boot":"23","path":"elsewhere"}"""u8.ToArray(), cancel.Token)).Status);
        var other = Tools(McpRole.Director);
        var denied = await new GearApi([other.GearReload], null).PostAsync("/api/autopilot/reload", body, cancel.Token);
        Assert.False(denied.Body["ok"]!.GetValue<bool>());

        foreach (var preview in new[] { true, false })
        {
            var post = api.PostAsync(preview ? "/api/autopilot/check" : "/api/autopilot/reload", body, cancel.Token);
            var file = await WaitForInboxFile(cancel.Token);
            var order = ParseOrder(await DeskFiles.ReadAsync(file, cancel.Token), InboxWriter.Settings);
            Assert.Equal(("owner", GearApi.Why, preview), (order.By, order.Why, order.DryRun));
            Assert.Equal(("reload", "0x50000001", "23"), (order.ArgText("action"), order.ArgText("character"), order.ArgText("boot")));
            Assert.Null(order.ArgText("key"));
            WriteReport(order.Id, InboxWriter.Settings, preview ? "checked" : "done", preview ? "dry-run" : "queued", """{"lines":["Saved settings"],"revision":1}""");
            Assert.Equal("Saved settings", (await post).Body["answer"]!["evidence"]!["lines"]![0]!.GetValue<string>());
            await DeskFiles.DeleteAsync(file, cancel.Token);
        }
    }

    [Fact]
    public async Task Set_setting_reads_the_line_here_first_then_writes_one_settings_order_and_the_desks_report_is_its_answer()
    {
        WriteStatus();
        var tools = Tools(McpRole.Owner);
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        Assert.StartsWith("settings:not-a-word", (await Call(tools, "set_setting", Json("""{"section":"Grounds","key":"tusker-armory","value":"sometimes","why":"hold it"}"""))).Refusal, StringComparison.Ordinal);
        Assert.StartsWith("settings:unknown-section", (await Call(tools, "set_setting", Json("""{"section":"Weather","key":"rain","value":"yes","why":"rain"}"""))).Refusal, StringComparison.Ordinal);
        Assert.StartsWith("settings:bad-band", (await Call(tools, "set_setting", Json("""{"section":"Grounds","key":"tusker-armory","value":"80-50","why":"the top"}"""))).Refusal, StringComparison.Ordinal);
        Assert.StartsWith("settings:bad-band", (await Call(tools, "set_setting", Json("""{"section":"Quests","key":"atlan-wand","value":"0","why":"the wand"}"""))).Refusal, StringComparison.Ordinal);
        Assert.StartsWith("settings:not-a-word", (await Call(tools, "set_setting", Json("""{"section":"Quests","key":"atlan-wand","value":"never","why":"the wand"}"""))).Refusal, StringComparison.Ordinal);
        Assert.StartsWith("bad-args: why is required", (await Call(tools, "set_setting", Json("""{"section":"Grounds","key":"tusker-armory","value":"never"}"""))).Refusal, StringComparison.Ordinal);
        Assert.StartsWith("bad-args: value is text", (await Call(tools, "set_setting", Json("""{"section":"Grounds","key":"tusker-armory","value":3,"why":"x"}"""))).Refusal, StringComparison.Ordinal);
        Assert.StartsWith("bad-args: 'by' is no argument of set_setting", (await Call(tools, "set_setting", Json("""{"section":"Grounds","key":"tusker-armory","value":"never","why":"x","by":"person"}"""))).Refusal, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Inbox));

        var set = Call(tools, "set_setting", Json("""{"section":"Grounds","key":"tusker-armory","value":"never","why":"she died there twice"}"""), cancel.Token);
        var file = await WaitForInboxFile(cancel.Token);
        var order = ParseOrder(await DeskFiles.ReadAsync(file, cancel.Token), InboxWriter.Settings);
        Assert.Equal(("owner", "she died there twice"), (order.By, order.Why));
        Assert.Equal(("Grounds", "tusker-armory", "never"), (order.ArgText("section"), order.ArgText("key"), order.ArgText("value")));
        WriteReport(order.Id, InboxWriter.Settings, "done", "written", """{"file":"Autopilot-Test Mage.ini","revision":1,"read_revision":0}""");
        var answer = (JsonObject)(await set).Body!;
        Assert.Equal(("done", "written", 1L), (answer["state"]!.GetValue<string>(), answer["name"]!.GetValue<string>(), answer["evidence"]!["revision"]!.GetValue<long>()));
        await DeskFiles.DeleteAsync(file, cancel.Token);

        var quest = Call(tools, "set_setting", Json("""{"section":"Quests","key":"atlan-wand","value":"65","why":"the wand from 65"}"""), cancel.Token);
        file = await WaitForInboxFile(cancel.Token);
        order = ParseOrder(await DeskFiles.ReadAsync(file, cancel.Token), InboxWriter.Settings);
        Assert.Equal(("Quests", "atlan-wand", "65"), (order.ArgText("section"), order.ArgText("key"), order.ArgText("value")));
        WriteReport(order.Id, InboxWriter.Settings, "done", "written", """{"file":"Autopilot-Test Mage.ini","revision":2,"read_revision":1}""");
        Assert.Equal("written", (await quest).Body!["name"]!.GetValue<string>());
        await DeskFiles.DeleteAsync(file, cancel.Token);

        var removed = Call(tools, "set_setting", Json("""{"section":"Grounds","key":"tusker-holding","why":"not listed: command","dry_run":true}"""), cancel.Token); // no value takes the line out
        file = await WaitForInboxFile(cancel.Token);
        order = ParseOrder(await DeskFiles.ReadAsync(file, cancel.Token), InboxWriter.Settings);
        Assert.Equal((true, string.Empty), (order.DryRun, order.ArgText("value")));
        WriteReport(order.Id, InboxWriter.Settings, "checked", "dry-run");
        Assert.Equal("checked", (await removed).Body!["state"]!.GetValue<string>());
        await DeskFiles.DeleteAsync(file, cancel.Token);
    }

    [Fact]
    public async Task Settings_reads_the_desks_settings_sheet_for_every_role()
    {
        WriteStatus();
        var tools = Tools(McpRole.Observer);
        Assert.Contains(SteerPicture.SettingsSection, McpTools.SheetSections);
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var call = Call(tools, "settings", null, cancel.Token);
        var file = await WaitForInboxFile(cancel.Token);
        var probe = JsonNode.Parse(await DeskFiles.ReadAsync(file, cancel.Token))!;
        Assert.Equal(("sheet", SteerPicture.SettingsSection), (probe["kind"]!.GetValue<string>(), probe["args"]!["section"]!.GetValue<string>()));
        var id = probe["id"]!.GetValue<string>();
        Directory.CreateDirectory(Path.Combine(_dir, "sheets"));
        await File.WriteAllTextAsync(Path.Combine(_dir, "sheets", "settings.json"), """{"section":"settings","file":"Autopilot-Test Mage.ini","revision":0,"read_revision":0,"grounds":{"tusker-armory":"auto"}}""", cancel.Token);
        WriteReport(id, SteerKinds.Sheet, "done", "sheet:settings");
        await DeskFiles.DeleteAsync(file, cancel.Token);
        var answer = await call;
        Assert.Null(answer.Refusal);
        Assert.Contains("tusker-armory", answer.Body!.ToJsonString(), StringComparison.Ordinal);
    }
}
