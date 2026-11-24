using System.Text.Json.Nodes;
using Lifestone.Client.Session.Autopilot.Commands;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Mcp.Rpc;
using Lifestone.Mcp.Run;
using Lifestone.Mcp.Tools;

namespace Lifestone.Mcp.Tests;

/// <summary>
/// The MCP findings of slice S3's review (mcp#0 to mcp#6; mcp#7 is the strict <c>ParseOrder</c>): each test fails on the code before its fix. The desk is
/// played by hand-written files, as in the rest of the class; no game runs.
/// </summary>
public sealed partial class ActToolTests
{
    // mcp#0: until=final never counts the events it reads as a match, yet the cursor it answers is after them; a timed-out answer must carry them.
    [Fact]
    public async Task A_wait_until_final_that_times_out_answers_the_events_it_read_and_the_cursor_after_them()
    {
        var events = Path.Combine(_dir, SteerSpool.EventsFile);
        File.WriteAllText(events, """{"seq":1,"kind":"order","text":"an old event"}""" + "\n");
        File.AppendAllText(events, """{"seq":2,"kind":"death","text":"she died"}""" + "\n" + """{"seq":3,"kind":"item","text":"mcp-1-7.1 trip: failed:died"}""" + "\n");
        var tools = Tools(McpRole.Observer, new TestClock(Start));

        var body = (JsonObject)(await Call(tools, "wait", Json("""{"ids":["mcp-1-7"],"cursor":"g1:1","until":"final","timeout_s":1}"""))).Body!;
        Assert.True(body["timed_out"]!.GetValue<bool>());
        Assert.Equal([2, 3], body["events"]!.AsArray().Select(e => e!["seq"]!.GetValue<int>()));
        Assert.Equal("g1:3", body["cursor"]!.GetValue<string>());

        // Carrying on from the answered cursor finds nothing it was not given.
        Assert.Empty((await Call(tools, "events", new JsonObject { ["cursor"] = body["cursor"]!.GetValue<string>() })).Body!["events"]!.AsArray());
    }

    // mcp#1: a probe takes no writer lock, so an observer's sheet never shuts a director out, and a director's lock never stops an observer's probe.
    [Fact]
    public async Task An_observers_sheet_takes_no_writer_lock_so_a_director_on_the_folder_still_sends_and_its_lock_stops_no_probe()
    {
        WriteStatus(Start);
        var observerRun = Folder(new TestClock(Start), processId: 101);
        var observer = new McpTools(observerRun, null, new Redactor(), McpRole.Observer, new TestClock(Start));
        Assert.StartsWith("timed-out", (await Call(observer, "sheet", Json("""{"section":"skills"}"""))).Refusal, StringComparison.Ordinal); // no desk answers here
        Assert.False(observerRun.IsWriter);
        Assert.Single(Directory.GetFiles(Inbox, "*.json"));

        var directorRun = Folder(new TestClock(Start), processId: 202);
        var director = new McpTools(directorRun, null, new Redactor(), McpRole.Director, new TestClock(Start));
        var sent = await Call(director, "instruct", Json("""{"items":[{"do":"trip"}],"why":"a trip"}"""));
        Assert.Null(sent.Refusal);
        Assert.Equal(McpTools.NotTakenState, sent.Body!["state"]!.GetValue<string>());
        Assert.True(directorRun.IsWriter);

        // The director holds the lock for its life; the observer's next probe still goes in, and its id is the observer process's own.
        Assert.StartsWith("timed-out", (await Call(observer, "sheet", Json("""{"section":"skills"}"""))).Refusal, StringComparison.Ordinal);
        var ids = Directory.GetFiles(Inbox, "*.json").Select(f => SteerOrder.Parse(File.ReadAllBytes(f)).Order!.Id).ToList();
        Assert.Equal(3, ids.Distinct().Count());
        Assert.Equal(2, ids.Count(id => id.EndsWith("-101", StringComparison.Ordinal)));
        Assert.Single(ids, id => id.EndsWith("-202", StringComparison.Ordinal));
    }

    // mcp#1: two servers on one folder that take an id in the same millisecond name different orders and files, and the longest id an item can carry is an id.
    [Fact]
    public void Ids_name_their_process_so_two_servers_in_one_millisecond_never_meet_and_the_longest_item_id_is_an_id()
    {
        var clock = new TestClock(Start);
        var (seqA, idA) = Folder(clock, processId: 4040).NextId();
        var (seqB, idB) = Folder(clock, processId: 5050).NextId();
        Assert.Equal(seqA, seqB);
        Assert.NotEqual(idA, idB);
        Assert.True(SteerFileName.TryParse($"{seqA}-{idA}.json", out _, out var namedA) && namedA == idA);
        Assert.True(SteerFileName.TryParse($"{seqB}-{idB}.json", out _, out var namedB) && namedB == idB);

        var (seqMax, idMax) = Folder(new TestClock(DateTimeOffset.MaxValue), processId: int.MaxValue).NextId();
        Assert.True(seqMax.ToString(System.Globalization.CultureInfo.InvariantCulture).Length <= 18);
        Assert.True(SteerOrder.IsId(idMax + "." + InstructionLimits.QueueCap.ToString(System.Globalization.CultureInfo.InvariantCulture)), idMax);
    }

    // mcp#2: the budgets are this server's own count, and the act tools and the help say so.
    [Fact]
    public async Task The_act_tools_and_the_help_say_the_budgets_are_this_servers_own_count()
    {
        var director = Tools(McpRole.Director);
        foreach (var name in new[] { "instruct", "queue_edit", "policy" })
        {
            Assert.Contains("this server's own count", director.All.Single(t => t.Name == name).Description, StringComparison.Ordinal);
        }

        Assert.Contains("this server's own count", (await Call(director, "help")).Body!["budgets"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.StartsWith("none", (await Call(Tools(McpRole.Observer), "help")).Body!["budgets"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    // mcp#3: an order the desk would refuse unread for its size is refused here, before any write and before the budget is spent.
    [Fact]
    public async Task An_order_over_the_desks_size_limit_is_refused_too_large_before_any_write_and_spends_nothing()
    {
        var clock = new TestClock(Start);
        var tools = Tools(McpRole.Director, clock);
        var huge = new JsonObject { ["op"] = "cancel", ["ids"] = new JsonArray(new string('a', (int)SteerSpool.MaxOrderBytes + 1)), ["expect_version"] = 2 };
        Assert.StartsWith("too-large", (await CallFresh(tools, clock, "queue_edit", huge)).Refusal, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Inbox));

        // Nothing was spent: the window's whole edit budget is still there.
        for (var n = 0; n < Budget.EditsPerWindow; n++)
        {
            Assert.Null((await CallFresh(tools, clock, "queue_edit", Json("""{"op":"stop","expect_version":2}"""))).Refusal);
        }

        Assert.Equal(Budget.EditsPerWindow, Directory.GetFiles(Inbox, "*.json").Length);
    }

    // mcp#4: a closed desk, a picture with no time, or one older than the stale limit on the injected clock is desk-stale, before any write or spend.
    [Fact]
    public async Task A_closed_desk_or_a_picture_with_no_time_or_older_than_the_stale_limit_is_desk_stale_before_any_write_or_spend()
    {
        var clock = new TestClock(Start);
        var tools = Tools(McpRole.Director, clock);
        var trip = Json("""{"items":[{"do":"trip"}],"why":"a trip"}""");

        WriteStatus(Start, open: false);
        Assert.StartsWith("desk-stale: status.json does not say the desk is open", (await Call(tools, "instruct", (JsonObject)trip.DeepClone())).Refusal, StringComparison.Ordinal);
        WriteStatus(withAt: false);
        Assert.StartsWith("desk-stale: status.json has no at_utc", (await Call(tools, "instruct", (JsonObject)trip.DeepClone())).Refusal, StringComparison.Ordinal);
        WriteStatus(Start - TimeSpan.FromSeconds(InboxWriter.StaleSeconds + 1));
        Assert.StartsWith("desk-stale: status.json is 21 s old", (await Call(tools, "instruct", (JsonObject)trip.DeepClone())).Refusal, StringComparison.Ordinal);
        Assert.StartsWith("desk-stale", (await Call(tools, "queue_edit", Json("""{"op":"stop","expect_version":2}"""))).Refusal, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Inbox));

        // At the limit the picture is fresh; and nothing was spent: the hour's whole instruct budget is still there.
        WriteStatus(Start - TimeSpan.FromSeconds(InboxWriter.StaleSeconds));
        Assert.Null((await Call(tools, "instruct", (JsonObject)trip.DeepClone())).Refusal);
        for (var n = 1; n < Budget.InstructsPerWindow; n++)
        {
            Assert.Null((await CallFresh(tools, clock, "instruct", (JsonObject)trip.DeepClone())).Refusal);
        }

        Assert.Equal(Budget.InstructsPerWindow, Directory.GetFiles(Inbox, "*.json").Length);
    }

    // mcp#5: a pause or resume waits for her safe point and lives by its take-by, so it carries the runner's own wait; every other op keeps the short one.
    [Fact]
    public async Task A_pause_or_resume_carries_the_runners_own_wait_as_its_take_by_and_the_other_ops_the_short_one()
    {
        var clock = new TestClock(Start);
        var tools = Tools(McpRole.Director, clock);
        foreach (var op in new[] { "pause", "resume", "stop" })
        {
            Assert.Null((await CallFresh(tools, clock, "queue_edit", Json($$"""{"op":"{{op}}","expect_version":2}"""))).Refusal);
        }

        var takeBy = Directory.GetFiles(Inbox, "*.json").Select(f => ParseOrder(File.ReadAllBytes(f), InboxWriter.QueueEdit)).ToDictionary(o => QueueEditBody.Read(o.Args).Op, o => o.ExpiresSeconds, StringComparer.Ordinal);
        Assert.Equal((int)CommandRunner.MaxWaitSeconds, takeBy["pause"]);
        Assert.Equal((int)CommandRunner.MaxWaitSeconds, takeBy["resume"]);
        Assert.Equal(InboxWriter.TakeBySeconds, takeBy["stop"]);
        Assert.Contains($"take-by is {(int)CommandRunner.MaxWaitSeconds} s", tools.All.Single(t => t.Name == "queue_edit").Description, StringComparison.Ordinal);
    }

    // mcp#6: a cancel that comes after the order's file is in the inbox ends only the wait: the call answers the order's id and state sent, never cancelled.
    [Fact]
    public async Task A_cancel_after_the_order_is_written_answers_its_id_and_sent_and_the_order_stands()
    {
        WriteStatus();
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var tools = Tools(McpRole.Director);
        var server = new JsonRpcServer(tools.All, new StringWriter(), new Redactor(), "test", "test");
        var call = server.HandleAsync("""{"jsonrpc":"2.0","id":"i1","method":"tools/call","params":{"name":"instruct","arguments":{"items":[{"do":"trip"}],"why":"a trip"}}}""", CancellationToken.None);
        var file = await WaitForInboxFile(limit.Token);
        await server.HandleAsync("""{"jsonrpc":"2.0","method":"notifications/cancelled","params":{"requestId":"i1"}}""", CancellationToken.None);

        var result = (await call.WaitAsync(limit.Token))!["result"]!;
        Assert.False(result["isError"]!.GetValue<bool>());
        var body = JsonNode.Parse(result["content"]![0]!["text"]!.GetValue<string>())!;
        var order = ParseOrder(await DeskFiles.ReadAsync(file, limit.Token), InboxWriter.Instruct);
        Assert.Equal(order.Id, body["id"]!.GetValue<string>());
        Assert.Equal((McpTools.NotTakenState, McpTools.StandsName), (body["state"]!.GetValue<string>(), body["name"]!.GetValue<string>()));
        Assert.Equal(order.Id + ".1", body["items"]![0]!["id"]!.GetValue<string>());
        Assert.True(File.Exists(file));
        await DeskFiles.DeleteAsync(file, limit.Token);

        // A queue edit cancelled the same way answers the same.
        using var cancel = new CancellationTokenSource();
        var edit = Call(tools, "queue_edit", Json("""{"op":"stop","expect_version":2}"""), cancel.Token);
        var editFile = await WaitForInboxFile(limit.Token);
        await cancel.CancelAsync();
        var answer = await edit.WaitAsync(limit.Token);
        Assert.Null(answer.Refusal);
        Assert.Equal(ParseOrder(await DeskFiles.ReadAsync(editFile, limit.Token), InboxWriter.QueueEdit).Id, answer.Body!["id"]!.GetValue<string>());
        Assert.Equal((McpTools.NotTakenState, McpTools.StandsName), (answer.Body!["state"]!.GetValue<string>(), answer.Body!["name"]!.GetValue<string>()));
    }
}
