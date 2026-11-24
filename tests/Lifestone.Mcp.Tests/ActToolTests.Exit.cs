using System.Text.Json.Nodes;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Mcp.Rpc;
using Lifestone.Mcp.Run;
using Lifestone.Mcp.Tools;

namespace Lifestone.Mcp.Tests;

/// <summary>
/// The owner's way out (M7 slice S3, the owner's ruling of 2026-11-22): the <c>exit</c> tool, listed for the owner's role alone, writes one <c>exit</c> order the desk's own parser reads back, spends one edit, and answers from
/// the desk's report as it moves. The desk is played by hand-written files, as in the rest of the class; no game runs.
/// </summary>
public sealed partial class ActToolTests
{
    [Fact]
    public async Task Exit_is_the_owners_alone_a_directors_call_meets_an_unknown_tool_and_its_description_and_the_help_say_what_it_does()
    {
        WriteStatus();
        foreach (var role in new[] { McpRole.Observer, McpRole.Director })
        {
            var tools = Tools(role);
            Assert.DoesNotContain(tools.All, t => t.Name == "exit");
            var server = new JsonRpcServer(tools.All, new StringWriter(), new Redactor(), "test", "test");
            var call = await server.HandleAsync("""{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"exit","arguments":{"why":"the session is over"}}}""", CancellationToken.None);
            Assert.Equal(-32602, call!["error"]!["code"]!.GetValue<int>());
            Assert.Equal("unknown tool: exit", call["error"]!["message"]!.GetValue<string>());
        }

        Assert.False(Directory.Exists(Inbox));

        var owner = Tools(McpRole.Owner);
        var exit = owner.All.Single(t => t.Name == "exit");
        Assert.False(exit.ReadOnly);
        foreach (var words in new[] { "Logs her off and closes the game", "the run then ends", "A person's stop, the kill switch", "exited-by-owner", "this server's own count" })
        {
            Assert.Contains(words, exit.Description, StringComparison.Ordinal);
        }

        Assert.Equal(["why"], exit.InputSchema["required"]!.AsArray().Select(r => r!.GetValue<string>()));
        var help = (JsonObject)(await Call(owner, "help")).Body!;
        const string ServerWords = "the exit order for the owner alone";
        const string BuiltWords = "exit, the owner's way out";
        Assert.Contains(ServerWords, help["server"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains("queue_edit, policy and exit", help["budgets"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains(BuiltWords, help["not_built"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Exit_writes_one_order_the_desk_reads_back_as_kind_exit_by_owner_with_the_guard_and_answers_from_the_desks_report_as_it_moves()
    {
        WriteStatus();
        var tools = Tools(McpRole.Owner);
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var call = Call(tools, "exit", Json("""{"why":"the session is over"}"""), cancel.Token);

        // Play the desk: read the file with the desk's own parser (strict, by its own kind), then answer as the desk does while she goes home.
        var file = await WaitForInboxFile(cancel.Token);
        var bytes = await DeskFiles.ReadAsync(file, cancel.Token);
        var order = ParseOrder(bytes, InboxWriter.Exit);
        Assert.Equal(SteerKinds.Exit, order.Kind);
        Assert.Equal("owner", order.By);
        Assert.Equal(CharacterGuid, order.Guard.CharacterGuid);
        Assert.Equal(Boot, JsonNode.Parse(bytes)!["guard"]!["boot"]!.GetValue<long>()); // the picture's boot: an exit written onto a restarted game's last picture is refused guard-boot (slice S4)
        Assert.Equal(InboxWriter.TakeBySeconds, order.ExpiresSeconds);
        Assert.False(order.DryRun);
        Assert.Equal("the session is over", order.Why);
        Assert.True(SteerFileName.TryParse(Path.GetFileName(file), out _, out var named) && named == order.Id);

        // running:asked is not final: the tool waits on, as queue_edit does, until the desk's report ends.
        WriteReport(order.Id, InboxWriter.Exit, "running", "asked", """{"exited":2}""");
        await Task.Delay(3 * McpTools.PollMilliseconds, cancel.Token);
        Assert.False(call.IsCompleted);
        WriteReport(order.Id, InboxWriter.Exit, "done", "leaving", """{"exited":2}""");

        var answer = await call.WaitAsync(cancel.Token);
        Assert.Null(answer.Refusal);
        var body = (JsonObject)answer.Body!;
        Assert.Equal(["id", "state", "name", "detail"], body.Select(p => p.Key));
        Assert.Equal((order.Id, "done", "leaving"), (body["id"]!.GetValue<string>(), body["state"]!.GetValue<string>(), body["name"]!.GetValue<string>()));
        Assert.Single(Directory.GetFiles(Inbox, "*.json"));
    }

    [Fact]
    public async Task A_missing_why_a_bad_dry_run_and_an_unknown_argument_are_refused_before_any_inbox_file_exists()
    {
        WriteStatus();
        var tools = Tools(McpRole.Owner);
        Assert.StartsWith("bad-args: why is required", (await Call(tools, "exit")).Refusal, StringComparison.Ordinal);
        Assert.StartsWith("bad-args: why is required", (await Call(tools, "exit", Json("""{"why":"  "}"""))).Refusal, StringComparison.Ordinal);
        Assert.StartsWith("bad-args: dry_run is true or false", (await Call(tools, "exit", Json("""{"why":"done","dry_run":1}"""))).Refusal, StringComparison.Ordinal);
        Assert.StartsWith("bad-args: 'by' is no argument of exit", (await Call(tools, "exit", Json("""{"why":"done","by":"person"}"""))).Refusal, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Inbox));
    }

    [Fact]
    public async Task Exit_passes_its_dry_run_to_the_order_and_spends_one_edit_of_the_shared_budget()
    {
        var clock = new TestClock(Start);
        var tools = Tools(McpRole.Owner, clock);
        var dry = await CallFresh(tools, clock, "exit", Json("""{"why":"would the game close?","dry_run":true}"""));
        Assert.Null(dry.Refusal);
        Assert.Equal((McpTools.NotTakenState, McpTools.NotTakenName), (dry.Body!["state"]!.GetValue<string>(), dry.Body!["name"]!.GetValue<string>())); // no desk answers here
        Assert.True(ParseOrder(File.ReadAllBytes(Assert.Single(Directory.GetFiles(Inbox, "*.json"))), InboxWriter.Exit).DryRun);

        // The exit was one edit: the window holds one fewer queue edit, then the edits budget refuses a queue edit and an exit alike.
        for (var n = 1; n < Budget.EditsPerWindow; n++)
        {
            Assert.Null((await CallFresh(tools, clock, "queue_edit", Json("""{"op":"stop","expect_version":2}"""))).Refusal);
        }

        Assert.StartsWith("budget: edits:", (await CallFresh(tools, clock, "queue_edit", Json("""{"op":"stop","expect_version":2}"""))).Refusal, StringComparison.Ordinal);
        Assert.StartsWith("budget: edits:", (await CallFresh(tools, clock, "exit", Json("""{"why":"again"}"""))).Refusal, StringComparison.Ordinal);
        Assert.Equal(Budget.EditsPerWindow, Directory.GetFiles(Inbox, "*.json").Length);
    }

    [Fact]
    public async Task A_stale_desk_refuses_an_exit_before_any_write()
    {
        WriteStatus(open: false);
        var tools = Tools(McpRole.Owner);
        Assert.StartsWith("desk-stale", (await Call(tools, "exit", Json("""{"why":"the session is over"}"""))).Refusal, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Inbox));
    }
}
