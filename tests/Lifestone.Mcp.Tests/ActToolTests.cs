using System.Text.Json.Nodes;
using Lifestone.Client.Session.Autopilot.Commands;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Mcp.Rpc;
using Lifestone.Mcp.Run;
using Lifestone.Mcp.Tools;

namespace Lifestone.Mcp.Tests;

/// <summary>
/// Slice S3's tools (docs/instructions.md sections 3, 4 and 7): the role's own tool table, the act tools' orders as the desk's own readers
/// read them, the desk's reports in their answers, the budgets on a test clock, the wait's cap and its cancel, the writer lock, and the queue
/// mirror. The tests play the desk by hand-written files in a scratch folder (the RunFolderTests pattern); no game runs.
/// </summary>
public sealed partial class ActToolTests : IDisposable
{
    private const long Boot = 1764000000000;
    private const uint CharacterGuid = 0x50000A12;
    private static readonly DateTimeOffset Start = new(2026, 11, 21, 10, 0, 0, TimeSpan.Zero);

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "lifestone-mcp-act-" + Guid.NewGuid().ToString("N"));
    private readonly List<RunFolder> _runs = [];

    public ActToolTests() => Directory.CreateDirectory(_dir);

    private string Inbox => Path.Combine(_dir, "inbox");

    public void Dispose()
    {
        _runs.ForEach(r => r.Dispose());
        Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void No_tool_description_renders_an_empty_list_slot()
    {
        // An empty join leaves a label with nothing after it (":  (", ": ;", ": ."), two separators in a row (", ,"), empty brackets, or a doubled space; an ellipsis ("...") is text.
        var empty = new System.Text.RegularExpressions.Regex(@"[:,]\s*(?:[,;)]|\.(?!\.))|\(\s*\)|\[\s*\]|\s{2,}");
        foreach (var role in new[] { McpRole.Observer, McpRole.Director, McpRole.Owner })
        {
            foreach (var tool in Tools(role).All)
            {
                var texts = new List<(string Where, string Text)> { (tool.Name, tool.Description) };
                if (tool.InputSchema["properties"] is JsonObject properties)
                {
                    texts.AddRange(properties.Where(p => p.Value?["description"] is not null).Select(p => (tool.Name + "." + p.Key, p.Value!["description"]!.GetValue<string>())));
                }

                foreach (var (where, text) in texts)
                {
                    var hit = empty.Match(text);
                    Assert.False(hit.Success, $"{role} {where}: an empty slot at {hit.Index}: ...{(hit.Success ? text[Math.Max(0, hit.Index - 40)..Math.Min(text.Length, hit.Index + 20)] : string.Empty)}...");
                }
            }
        }
    }

    [Fact]
    public async Task Each_role_lists_only_its_own_tools_and_an_observer_calling_instruct_meets_an_unknown_tool()
    {
        string[] read = ["digest", "status", "sheet", "events", "log", "catalog", "settings", "stats", "career", "storage", "rate", "simulate", "route", "queue", "wait", "help"];
        string[] act = ["instruct", "queue_edit", "policy"];
        string[] owners = ["exit", "storage_order", "doll_render", "set_setting"]; // the owner's way out (the owner's ruling of 2026-11-22), discards, the doll's picture and her settings file: listed for the owner alone
        foreach (var role in new[] { McpRole.Observer, McpRole.Director, McpRole.Owner })
        {
            var tools = Tools(role);
            var server = new JsonRpcServer(tools.All, new StringWriter(), new Redactor(), "test", "test");
            var listed = (await server.HandleAsync("""{"jsonrpc":"2.0","id":1,"method":"tools/list"}""", CancellationToken.None))!["result"]!["tools"]!.AsArray().Select(t => t!["name"]!.GetValue<string>()).ToList();
            string[] expected = role switch
            {
                McpRole.Observer => read,
                McpRole.Director => [.. read, .. act],
                _ => [.. read, .. act, .. owners],
            };
            Assert.Equal(expected.Order(StringComparer.Ordinal), listed.Order(StringComparer.Ordinal));
            Assert.All(tools.All, t => Assert.Equal(!act.Contains(t.Name) && !owners.Contains(t.Name), t.ReadOnly));

            // help lists exactly the role's tools.
            var help = (JsonObject)(await Call(tools, "help")).Body!;
            Assert.Equal(tools.All.Select(t => t.Name), help["tools"]!.AsArray().Select(t => t!["name"]!.GetValue<string>()));
            Assert.Equal(role.ToString().ToLowerInvariant(), help["role"]!.GetValue<string>());
        }

        var observer = new JsonRpcServer(Tools(McpRole.Observer).All, new StringWriter(), new Redactor(), "test", "test");
        var call = await observer.HandleAsync("""{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"instruct","arguments":{"items":[{"do":"trip"}],"why":"a trip"}}}""", CancellationToken.None);
        Assert.Equal(-32602, call!["error"]!["code"]!.GetValue<int>());
        Assert.Equal("unknown tool: instruct", call["error"]!["message"]!.GetValue<string>());
        Assert.False(Directory.Exists(Inbox));
    }

    [Fact]
    public async Task Instruct_writes_one_order_the_desks_readers_read_back_answers_from_the_desks_reports_and_wait_until_final_matches_when_they_end()
    {
        WriteStatus();
        var tools = Tools(McpRole.Director);
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var call = Call(tools, "instruct", Json("""{"items":[{"do":"trip"},{"do":"rebuff"},{"do":"quest","key":"tusk-female"}],"why":"a trip, a buff pass and the tusk quest"}"""), cancel.Token);

        // Play the desk: read the file with the desk's own readers.
        var file = await WaitForInboxFile(cancel.Token);
        var bytes = await DeskFiles.ReadAsync(file, cancel.Token);
        var order = ParseOrder(bytes, InboxWriter.Instruct);
        Assert.Equal("director", order.By);
        Assert.Equal(CharacterGuid, order.Guard.CharacterGuid);
        Assert.Equal(Boot, JsonNode.Parse(bytes)!["guard"]!["boot"]!.GetValue<long>()); // the picture's boot: the desk refuses guard-boot an order whose boot is not its own game's (slice S4)
        Assert.Equal(InboxWriter.TakeBySeconds, order.ExpiresSeconds);
        Assert.False(order.DryRun);
        Assert.Equal("a trip, a buff pass and the tusk quest", order.Why);
        Assert.True(SteerFileName.TryParse(Path.GetFileName(file), out _, out var named) && named == order.Id);
        var read = InstructBody.Read(order.Args, order.By);
        Assert.Null(read.Refusal);
        Assert.Equal(["trip", "rebuff self", "quest tusk-female"], read.Items.Select(i => i.Line));
        Assert.Equal(InstructBody.StopGroup, read.OnFail);

        // The items' own reports for two of them; the third only in the envelope's evidence. The envelope's report last, as accepted.
        var id = order.Id;
        WriteReport(id + ".1", "trip", "running", "waiting");
        WriteReport(id + ".2", "rebuff", "running", "queued");
        WriteReport(id, InboxWriter.Instruct, "running", "accepted", Evidence(id, 7, 5, ("trip", "running", "waiting"), ("rebuff", "running", "queued"), ("quest", "running", "queued")));

        var answer = await call;
        Assert.Null(answer.Refusal);
        var body = (JsonObject)answer.Body!;
        Assert.Equal(id, body["id"]!.GetValue<string>());
        Assert.Equal("running", body["state"]!.GetValue<string>());
        Assert.Equal("accepted", body["name"]!.GetValue<string>());
        Assert.Equal(7, body["queue_version"]!.GetValue<long>());
        Assert.Equal(5, body["edit_version"]!.GetValue<long>());
        var items = body["items"]!.AsArray().Select(i => (Id: i!["id"]!.GetValue<string>(), Do: i["do"]!.GetValue<string>(), State: i["state"]!.GetValue<string>(), Name: i["name"]!.GetValue<string>())).ToList();
        Assert.Equal([(id + ".1", "trip", "running", "waiting"), (id + ".2", "rebuff", "running", "queued"), (id + ".3", "quest", "running", "queued")], items);

        // wait until final: still running a few polls in, then matched once the desk ends every report.
        var wait = Call(tools, "wait", new JsonObject { ["ids"] = new JsonArray(id, id + ".3"), ["until"] = "final", ["timeout_s"] = 30 }, cancel.Token);
        await Task.Delay(3 * McpTools.PollMilliseconds, cancel.Token);
        Assert.False(wait.IsCompleted);
        WriteReport(id + ".1", "trip", "done", "trip-done");
        WriteReport(id + ".2", "rebuff", "done", "rebuff-done");
        WriteReport(id + ".3", "quest", "done", "task-done:quest:tusk-female");
        WriteReport(id, InboxWriter.Instruct, "done", "done", Evidence(id, 9, 6, ("trip", "done", "trip-done"), ("rebuff", "done", "rebuff-done"), ("quest", "done", "task-done:quest:tusk-female")));

        var waited = await wait.WaitAsync(cancel.Token);
        Assert.Null(waited.Refusal);
        var result = (JsonObject)waited.Body!;
        Assert.True(result["matched"]!.GetValue<bool>());
        Assert.Equal([(id, "done", "done"), (id + ".3", "done", "task-done:quest:tusk-female")], result["items"]!.AsArray().Select(i => (i!["id"]!.GetValue<string>(), i["state"]!.GetValue<string>(), i["name"]!.GetValue<string>())));
        Assert.StartsWith("g", result["cursor"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Single(Directory.GetFiles(Inbox, "*.json"));
    }

    [Fact]
    public async Task An_unknown_quest_a_villa_end_it_has_not_and_a_missing_why_are_refused_before_any_inbox_file_exists()
    {
        WriteStatus();
        var tools = Tools(McpRole.Director);
        var unknown = await Call(tools, "instruct", Json("""{"items":[{"do":"trip"},{"do":"quest","key":"no-such-quest"}],"why":"a quest that is not there"}"""));
        Assert.StartsWith("unknown-quest: item 2 (quest)", unknown.Refusal, StringComparison.Ordinal);

        // The villa kind is built: its row's catalog check refuses an end other than step or owned, before any file.
        var villa = await Call(tools, "instruct", Json("""{"items":[{"do":"villa","until":"never"}],"why":"the villa"}"""));
        Assert.StartsWith("bad-args: item 1 (villa)", villa.Refusal, StringComparison.Ordinal);
        Assert.DoesNotContain("not-built", villa.Refusal, StringComparison.Ordinal);

        var ground = await Call(tools, "instruct", Json("""{"items":[{"do":"hunt","ground":"no-such-ground","until":"kills","n":10}],"why":"a hunt"}"""));
        Assert.StartsWith("unknown: item 1 (hunt): no-such-ground has no ground profile", ground.Refusal, StringComparison.Ordinal); // the hunt row's catalog check

        foreach (var tries in new[] { "0", "11", "-2", "2.5", "\"three\"" })
        {
            var bad = await Call(tools, "instruct", Json($$"""{"items":[{"do":"hunt","ground":"no-such-ground","until":"kills","n":10,"tries":{{tries}}}],"why":"a hunt"}"""));
            Assert.StartsWith("bad-args: item 1 (hunt)", bad.Refusal, StringComparison.Ordinal); // a bad count is refused by name, before the ground is looked at
            Assert.Contains("tries", bad.Refusal, StringComparison.Ordinal);
        }

        var counted = await Call(tools, "instruct", Json("""{"items":[{"do":"hunt","ground":"no-such-ground","until":"kills","n":10,"tries":3}],"why":"a hunt"}"""));
        Assert.StartsWith("unknown: item 1 (hunt): no-such-ground has no ground profile", counted.Refusal, StringComparison.Ordinal); // a good count passes, and the ground is what refuses

        var why = await Call(tools, "instruct", Json("""{"items":[{"do":"trip"}],"why":"  "}"""));
        Assert.StartsWith("bad-args: why is required", why.Refusal, StringComparison.Ordinal);

        var extra = await Call(tools, "instruct", Json("""{"items":[{"do":"trip"}],"why":"a trip","by":"owner"}"""));
        Assert.StartsWith("bad-args: 'by' is no argument of instruct", extra.Refusal, StringComparison.Ordinal);

        Assert.False(Directory.Exists(Inbox));
    }

    [Fact]
    public async Task Position_front_is_the_owners_alone_and_reaches_the_order_with_dry_run()
    {
        WriteStatus(Start);
        var director = await Call(Tools(McpRole.Director, new TestClock(Start)), "instruct", Json("""{"items":[{"do":"trip"}],"why":"a trip first","position":"front"}"""));
        Assert.StartsWith("owner-only", director.Refusal, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Inbox));

        // The owner's order goes in; no desk answers it, so on the test clock the call answers at once that it was sent and not yet taken.
        var owner = await Call(Tools(McpRole.Owner, new TestClock(Start)), "instruct", Json("""{"items":[{"do":"trip"}],"why":"a trip first","position":"front","dry_run":true}"""));
        Assert.Null(owner.Refusal);
        Assert.Equal(McpTools.NotTakenState, owner.Body!["state"]!.GetValue<string>());
        Assert.Equal(McpTools.NotTakenName, owner.Body!["name"]!.GetValue<string>());
        var order = ParseOrder(await DeskFiles.ReadAsync(Assert.Single(Directory.GetFiles(Inbox, "*.json")), CancellationToken.None), InboxWriter.Instruct);
        Assert.Equal("owner", order.By);
        Assert.True(order.DryRun);
        Assert.True(InstructBody.Read(order.Args, order.By).Front);
    }

    [Fact]
    public async Task The_seventh_instruct_in_the_clocks_hour_answers_budget_and_the_next_hour_frees_it()
    {
        var clock = new TestClock(Start);
        var tools = Tools(McpRole.Director, clock);
        for (var n = 1; n <= Budget.InstructsPerWindow; n++)
        {
            Assert.Null((await CallFresh(tools, clock, "instruct", Json("""{"items":[{"do":"trip"}],"why":"a trip"}"""))).Refusal);
        }

        var seventh = await CallFresh(tools, clock, "instruct", Json("""{"items":[{"do":"trip"}],"why":"a trip"}"""));
        Assert.StartsWith("budget: instructs:", seventh.Refusal, StringComparison.Ordinal);
        Assert.Equal(Budget.InstructsPerWindow, Directory.GetFiles(Inbox, "*.json").Length);

        clock.Advance(Budget.InstructWindow);
        Assert.Null((await CallFresh(tools, clock, "instruct", Json("""{"items":[{"do":"trip"}],"why":"a trip"}"""))).Refusal);
    }

    [Fact]
    public async Task The_forty_first_item_in_the_clocks_hour_answers_budget()
    {
        var clock = new TestClock(Start);
        var tools = Tools(McpRole.Director, clock);
        var eight = new JsonObject { ["items"] = new JsonArray([.. Enumerable.Range(0, 8).Select(_ => (JsonNode)new JsonObject { ["do"] = "trip" })]), ["why"] = "eight trips" };
        for (var n = 0; n < Budget.ItemsPerWindow / 8; n++)
        {
            Assert.Null((await CallFresh(tools, clock, "instruct", (JsonObject)eight.DeepClone())).Refusal);
        }

        var one = await CallFresh(tools, clock, "instruct", Json("""{"items":[{"do":"trip"}],"why":"one more trip"}"""));
        Assert.StartsWith("budget: items:", one.Refusal, StringComparison.Ordinal);
        Assert.Equal(Budget.ItemsPerWindow / 8, Directory.GetFiles(Inbox, "*.json").Length);
    }

    [Fact]
    public async Task The_twenty_first_edit_in_the_clocks_ten_minutes_answers_budget_queue_edits_and_policies_together()
    {
        var clock = new TestClock(Start);
        var tools = Tools(McpRole.Director, clock);
        for (var n = 0; n < Budget.EditsPerWindow; n++)
        {
            var answer = n % 4 == 0
                ? await CallFresh(tools, clock, "policy", Json("""{"set":"default","value":"ladder","why":"the ladder's loop"}"""))
                : await CallFresh(tools, clock, "queue_edit", Json("""{"op":"pause","expect_version":2}"""));
            Assert.Null(answer.Refusal);
        }

        Assert.StartsWith("budget: edits:", (await CallFresh(tools, clock, "queue_edit", Json("""{"op":"resume","expect_version":2}"""))).Refusal, StringComparison.Ordinal);
        Assert.StartsWith("budget: edits:", (await CallFresh(tools, clock, "policy", Json("""{"set":"default","value":"ladder","why":"again"}"""))).Refusal, StringComparison.Ordinal);
        Assert.Equal(Budget.EditsPerWindow, Directory.GetFiles(Inbox, "*.json").Length);

        clock.Advance(Budget.EditWindow);
        Assert.Null((await CallFresh(tools, clock, "queue_edit", Json("""{"op":"resume","expect_version":2}"""))).Refusal);
    }

    [Fact]
    public async Task Queue_edit_and_policy_are_read_here_first_then_written_and_the_desks_report_is_their_answer()
    {
        WriteStatus();
        var tools = Tools(McpRole.Director);
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        Assert.StartsWith("unknown-op", (await Call(tools, "queue_edit", Json("""{"op":"fly","expect_version":2}"""))).Refusal, StringComparison.Ordinal);
        Assert.StartsWith("bad-args", (await Call(tools, "queue_edit", Json("""{"op":"cancel","expect_version":2}"""))).Refusal, StringComparison.Ordinal);
        Assert.StartsWith("bad-args: pin takes value: a held piece's guid", (await Call(tools, "policy", Json("""{"set":"pin","why":"keep the hat on"}"""))).Refusal, StringComparison.Ordinal); // built, so a pin with no guid is the body's bad-args
        Assert.StartsWith("bad-args: have is a keep's count alone", (await Call(tools, "policy", Json("""{"set":"pin","value":"0x80001234","have":2,"why":"keep the hat on"}"""))).Refusal, StringComparison.Ordinal);
        Assert.StartsWith("not-built: TODO(m7-instr-hold-home)", (await Call(tools, "policy", Json("""{"set":"default","value":"hold-home","why":"hold at home"}"""))).Refusal, StringComparison.Ordinal);
        Assert.StartsWith("bad-args: why is required", (await Call(tools, "policy", Json("""{"set":"default","value":"ladder"}"""))).Refusal, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Inbox));

        var edit = Call(tools, "queue_edit", Json("""{"op":"cancel","ids":["mcp-1.3"],"expect_version":2}"""), cancel.Token);
        var file = await WaitForInboxFile(cancel.Token);
        var order = ParseOrder(await DeskFiles.ReadAsync(file, cancel.Token), InboxWriter.QueueEdit);
        Assert.Equal("director", order.By);
        var read = QueueEditBody.Read(order.Args);
        Assert.Null(read.Refusal);
        Assert.Equal(("cancel", "mcp-1.3", 2L), (read.Op, Assert.Single(read.Ids), read.ExpectVersion));
        WriteReport(order.Id, InboxWriter.QueueEdit, "done", "cancelled:mcp-1.3", """{"queue_version":8,"edit_version":3}""");
        var answer = (JsonObject)(await edit).Body!;
        Assert.Equal(("done", "cancelled:mcp-1.3", 3L), (answer["state"]!.GetValue<string>(), answer["name"]!.GetValue<string>(), answer["evidence"]!["edit_version"]!.GetValue<long>()));
        await DeskFiles.DeleteAsync(file, cancel.Token);

        var policy = Call(tools, "policy", Json("""{"set":"default","value":"ladder","why":"the ladder's loop when the queue empties"}"""), cancel.Token);
        file = await WaitForInboxFile(cancel.Token);
        order = ParseOrder(await DeskFiles.ReadAsync(file, cancel.Token), InboxWriter.Policy);
        var policyRead = PolicyBody.Read(order.Args);
        Assert.Null(policyRead.Refusal);
        Assert.Equal("default", policyRead.Set);
        Assert.Equal("ladder", policyRead.Value);
        Assert.Equal("the ladder's loop when the queue empties", order.Why);
        WriteReport(order.Id, InboxWriter.Policy, "done", "default:ladder");
        Assert.Equal("done", (await policy).Body!["state"]!.GetValue<string>());
        await DeskFiles.DeleteAsync(file, cancel.Token);

        var keep = Call(tools, "policy", Json("""{"set":"keep","value":"2434","have":5,"why":"keep the bought tapers"}"""), cancel.Token); // the body carries have to the desk
        file = await WaitForInboxFile(cancel.Token);
        order = ParseOrder(await DeskFiles.ReadAsync(file, cancel.Token), InboxWriter.Policy);
        var keepRead = PolicyBody.Read(order.Args);
        Assert.Equal(((string?)null, "keep", "2434", 5), (keepRead.Refusal, keepRead.Set, keepRead.Value, keepRead.Have));
        WriteReport(order.Id, InboxWriter.Policy, "refused", "owner-only"); // the desk is the role's authority
        var kept = (JsonObject)(await keep).Body!;
        Assert.Equal(("refused", "owner-only"), (kept["state"]!.GetValue<string>(), kept["name"]!.GetValue<string>()));
        await DeskFiles.DeleteAsync(file, cancel.Token);

        // a pin's lifetime (docs/instructions.md section 16, "2026-11-26, pin lifetimes"): until_level and until_hours reach the desk by these names; both, or a bad one, are refused here and nothing is written
        Assert.StartsWith("bad-until: name until_level or until_hours, not both", (await Call(tools, "policy", Json("""{"set":"pin","value":"0x80000101","until_level":40,"until_hours":2,"why":"keep the robe"}"""))).Refusal, StringComparison.Ordinal);
        Assert.StartsWith("bad-until: until_hours must be a number above 0", (await Call(tools, "policy", Json("""{"set":"pin","value":"0x80000101","until_hours":0,"why":"keep the robe"}"""))).Refusal, StringComparison.Ordinal);
        var timed = Call(tools, "policy", Json("""{"set":"pin","value":"0x80000101","until_hours":6,"why":"keep the robe for the evening"}"""), cancel.Token);
        file = await WaitForInboxFile(cancel.Token);
        order = ParseOrder(await DeskFiles.ReadAsync(file, cancel.Token), InboxWriter.Policy);
        var timedRead = PolicyBody.Read(order.Args);
        Assert.Equal(((string?)null, "pin", (int?)null, (double?)6), (timedRead.Refusal, timedRead.Set, timedRead.Until.Level, timedRead.Until.Hours));
        WriteReport(order.Id, InboxWriter.Policy, "done", "stored");
        Assert.Equal("done", (await timed).Body!["state"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_wait_of_500_seconds_is_capped_at_100_on_the_clock()
    {
        var clock = new TestClock(Start);
        var tools = Tools(McpRole.Observer, clock);
        var before = clock.GetUtcNow();
        var answer = await Call(tools, "wait", Json("""{"ids":["mcp-1"],"until":"final","timeout_s":500}"""));
        Assert.Null(answer.Refusal);
        Assert.True(answer.Body!["timed_out"]!.GetValue<bool>());
        Assert.Equal(McpTools.WaitCapSeconds, answer.Body!["timeout_s"]!.GetValue<long>());
        Assert.Equal(TimeSpan.FromSeconds(McpTools.WaitCapSeconds), clock.GetUtcNow() - before);
        Assert.Null(answer.Body!["items"]![0]!["state"]);
    }

    [Fact]
    public async Task A_wait_ends_on_notifications_cancelled_and_a_ping_meanwhile_is_answered()
    {
        var server = new JsonRpcServer(Tools(McpRole.Observer).All, new StringWriter(), new Redactor(), "test", "test");
        var wait = server.HandleAsync("""{"jsonrpc":"2.0","id":"w1","method":"tools/call","params":{"name":"wait","arguments":{"ids":["mcp-1"],"until":"final","timeout_s":100}}}""", CancellationToken.None);
        var ping = await server.HandleAsync("""{"jsonrpc":"2.0","id":9,"method":"ping"}""", CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.NotNull(ping!["result"]);
        Assert.False(wait.IsCompleted);

        await server.HandleAsync("""{"jsonrpc":"2.0","method":"notifications/cancelled","params":{"requestId":"w1"}}""", CancellationToken.None);
        var answer = await wait.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.StartsWith("cancelled", answer!["result"]!["content"]![0]!["text"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_wait_until_change_answers_the_new_events_after_its_cursor()
    {
        File.WriteAllText(Path.Combine(_dir, SteerSpool.EventsFile), """{"seq":1,"kind":"order","text":"an old event"}""" + "\n");
        var tools = Tools(McpRole.Observer);
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var wait = Call(tools, "wait", Json("""{"cursor":"g1:1","until":"change","timeout_s":30}"""), cancel.Token);
        await Task.Delay(3 * McpTools.PollMilliseconds, cancel.Token);
        Assert.False(wait.IsCompleted);

        File.AppendAllText(Path.Combine(_dir, SteerSpool.EventsFile), """{"seq":2,"kind":"item","text":"mcp-1.1 trip: done:trip-done"}""" + "\n");
        var body = (JsonObject)(await wait.WaitAsync(cancel.Token)).Body!;
        Assert.True(body["matched"]!.GetValue<bool>());
        Assert.Equal(2, Assert.Single(body["events"]!.AsArray())!["seq"]!.GetValue<int>());
        Assert.Equal("g1:2", body["cursor"]!.GetValue<string>());

        Assert.StartsWith("bad-args", (await Call(tools, "wait", Json("""{"until":"change","timeout_s":1}"""))).Refusal, StringComparison.Ordinal);
        Assert.StartsWith("bad-args", (await Call(tools, "wait", Json("""{"cursor":"g1:1","until":"final","timeout_s":1}"""))).Refusal, StringComparison.Ordinal);
        Assert.StartsWith("bad-args", (await Call(tools, "wait", Json("""{"ids":["..\\outside"],"until":"final","timeout_s":1}"""))).Refusal, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_second_server_on_the_folder_answers_not_writer_and_writes_nothing()
    {
        WriteStatus();
        var first = Folder();
        Assert.True(first.TryTakeWriter());
        var second = new McpTools(Folder(), null, new Redactor(), McpRole.Director);
        Assert.StartsWith("not-writer", (await Call(second, "instruct", Json("""{"items":[{"do":"trip"}],"why":"a trip"}"""))).Refusal, StringComparison.Ordinal);
        Assert.StartsWith("not-writer", (await Call(second, "queue_edit", Json("""{"op":"pause","expect_version":2}"""))).Refusal, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Inbox));
    }

    [Fact]
    public async Task No_character_guid_in_the_picture_is_desk_stale()
    {
        var tools = Tools(McpRole.Director);
        Assert.StartsWith("desk-stale", (await Call(tools, "instruct", Json("""{"items":[{"do":"trip"}],"why":"a trip"}"""))).Refusal, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Inbox));
    }

    [Fact]
    public async Task The_queue_reads_queue_json_with_history_only_when_asked_and_answers_desk_stale_without_it()
    {
        var tools = Tools(McpRole.Observer);
        Assert.StartsWith("desk-stale", (await Call(tools, "queue")).Refusal, StringComparison.Ordinal);

        File.WriteAllText(Path.Combine(_dir, RunFolder.QueueFile), """
            {"v":1,"section":"queue","at_utc":"2026-11-21T10:00:00.000Z","runner":true,"version":4,"edit_version":2,"active":null,"paused":null,
             "queued":[{"id":"mcp-1.1","kind":"trip","state":"queued","name":"held:not-running"}],
             "history":[{"id":"mcp-0.1","kind":"trip","state":"done","name":"trip-done"}],"held":{"not-running":1},"default":null}
            """);
        var brief = (JsonObject)(await Call(tools, "queue")).Body!;
        Assert.Equal(2, brief["edit_version"]!.GetValue<int>());
        Assert.Equal("held:not-running", brief["queued"]![0]!["name"]!.GetValue<string>());
        Assert.False(brief.ContainsKey("history"));

        var whole = (JsonObject)(await Call(tools, "queue", Json("""{"history":true}"""))).Body!;
        Assert.Equal("trip-done", whole["history"]![0]!["name"]!.GetValue<string>());
    }

    [Fact]
    public async Task The_instructions_catalog_holds_the_registrys_kinds_with_their_args()
    {
        var tools = Tools(McpRole.Observer);
        var list = (JsonObject)(await Call(tools, "catalog", Json("""{"kind":"instructions"}"""))).Body!;
        Assert.Equal(InstructionKinds.All.Select(k => k.Name), list["rows"]!.AsArray().Select(r => r!["key"]!.GetValue<string>()));
        var quest = (JsonObject)(await Call(tools, "catalog", Json("""{"kind":"instructions","key":"quest"}"""))).Body!["card"]!;
        Assert.Equal(["key", "from_step"], quest["args"]!.AsArray().Select(a => a!["name"]!.GetValue<string>()));
        Assert.True(quest["built"]!.GetValue<bool>());
        var hunt = (JsonObject)(await Call(tools, "catalog", Json("""{"kind":"instructions","key":"hunt"}"""))).Body!["card"]!;
        Assert.Equal(["ground", "until", "n", "wcid", "tries"], hunt["args"]!.AsArray().Select(a => a!["name"]!.GetValue<string>()));
        var tries = hunt["args"]!.AsArray().Single(a => a!["name"]!.GetValue<string>() == "tries")!;
        Assert.Equal(("integer", false), (tries["type"]!.GetValue<string>(), tries["required"]!.GetValue<bool>())); // the item's field for the order's tries, optional, a whole number
        Assert.True(hunt["built"]!.GetValue<bool>());
        Assert.Null(hunt["todo"]);
        var villa = (JsonObject)(await Call(tools, "catalog", Json("""{"kind":"instructions","key":"villa"}"""))).Body!["card"]!;
        Assert.Equal(["until"], villa["args"]!.AsArray().Select(a => a!["name"]!.GetValue<string>()));
        Assert.True(villa["built"]!.GetValue<bool>());
        Assert.Null(villa["todo"]);
    }

    // M7 slice S4: after is built (the body reads the id, the runner judges it live) and the desk reads guard.boot. The instruct tool says both, with the
    // names the model meets in a report, and those names are the registry's own refusals of every built kind.
    [Fact]
    public void The_instruct_schema_states_after_and_the_guard_boot_answer()
    {
        var instruct = Tools(McpRole.Director).All.Single(t => t.Name == "instruct");
        var after = instruct.InputSchema["properties"]!["after"]!["description"]!.GetValue<string>();
        var heldAfter = CommandRunner.HeldPrefix + CommandRunner.AfterPrefix + "<id>";
        var failed = CommandRunner.DependencyFailedPrefix + "<id>";
        var unknown = CommandRunner.DependencyUnknownPrefix + "<id>";
        foreach (var words in new[] { "a lone order, an instruction, or one of its items", heldAfter + " until it ends done", "refused " + failed + " if it ended any other way", unknown + " if none is known" })
        {
            Assert.Contains(words, after, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("not built", after, StringComparison.Ordinal);

        // The description: one clause for after, one for the guard-boot answer, and the model's next step.
        foreach (var words in new[] { "after names an order the group waits for", "refused:guard-boot", "the game restarted since the status you read: read it again" })
        {
            Assert.Contains(words, instruct.Description, StringComparison.Ordinal);
        }

        Assert.All(InstructionKinds.All.Where(k => k.Built), k => Assert.Contains("guard-boot", k.Refusals));
        Assert.All(InstructionKinds.All.Where(k => k.Built), k => Assert.Contains(failed, k.Refusals));
        Assert.All(InstructionKinds.All.Where(k => k.Built), k => Assert.Contains(unknown, k.Refusals));
    }

    // M7 slice S4: an order written onto the picture of a game that has since restarted is refused guard-boot by the desk. That is the game judging it, so it
    // reaches the model as a normal answer (its state, name and detail; never isError), and the call's after reaches the desk's reader as written.
    [Fact]
    public async Task A_desk_refused_guard_boot_reaches_the_model_as_an_answer()
    {
        WriteStatus();
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var server = new JsonRpcServer(Tools(McpRole.Director).All, new StringWriter(), new Redactor(), "test", "test");
        var call = server.HandleAsync("""{"jsonrpc":"2.0","id":"b1","method":"tools/call","params":{"name":"instruct","arguments":{"items":[{"do":"trip"},{"do":"rebuff"}],"why":"a trip and a buff pass","after":"mcp-0"}}}""", CancellationToken.None);

        var file = await WaitForInboxFile(limit.Token);
        var bytes = await DeskFiles.ReadAsync(file, limit.Token);
        var order = ParseOrder(bytes, InboxWriter.Instruct);
        Assert.Equal(Boot, JsonNode.Parse(bytes)!["guard"]!["boot"]!.GetValue<long>());
        var read = InstructBody.Read(order.Args, order.By);
        Assert.Null(read.Refusal);
        Assert.Equal("mcp-0", read.After);

        // The desk's answer, as its guard check writes it for a boot that is not its own (the fixture's words, not the desk's code).
        const string Detail = "written for boot 1763999000000; this game started at 1764000000000: it restarted since; read status again";
        WriteReport(order.Id, InboxWriter.Instruct, "refused", "guard-boot", detail: Detail);

        var result = (await call.WaitAsync(limit.Token))!["result"]!;
        Assert.False(result["isError"]!.GetValue<bool>());
        var body = JsonNode.Parse(result["content"]![0]!["text"]!.GetValue<string>())!;
        Assert.Equal((order.Id, "refused", "guard-boot", Detail), (body["id"]!.GetValue<string>(), body["state"]!.GetValue<string>(), body["name"]!.GetValue<string>(), body["detail"]!.GetValue<string>()));
        Assert.Equal([order.Id + ".1", order.Id + ".2"], body["items"]!.AsArray().Select(i => i!["id"]!.GetValue<string>()));
        Assert.All(body["items"]!.AsArray(), i => Assert.Null(i!["state"]));
        Assert.Single(Directory.GetFiles(Inbox, "*.json"));
    }

    // The desk's own parser, strict: the desk knows the three kinds (SteerKinds.All, M7 slice S3), so the bytes are parsed as written, never with their
    // kind swapped for one it knows (M7 slice S3 review, mcp#7: such a fallback would pass were a kind ever dropped from the desk's table). Each kind's
    // class is the one the desk routes by: instruct and queue_edit are jobs, policy a policy, never a control (section 16, S3 amendment 1).
    private static SteerOrder ParseOrder(byte[] bytes, string kind)
    {
        Assert.Equal(kind is InboxWriter.Policy or InboxWriter.Settings ? SteerClass.Policy : SteerClass.Job, SteerKinds.All[kind]);
        var parsed = SteerOrder.Parse(bytes);
        Assert.Null(parsed.Refusal);
        Assert.Equal(kind, parsed.Order!.Kind);
        return parsed.Order;
    }

    private RunFolder Folder(TimeProvider? clock = null, int? processId = null)
    {
        var run = new RunFolder(_dir, clock, processId);
        _runs.Add(run);
        return run;
    }

    private McpTools Tools(McpRole role, TimeProvider? clock = null, int? processId = null) => new(Folder(clock, processId), null, new Redactor(), role, clock);

    // The desk's picture as an open desk writes it: at_utc is when it was written (the system clock's now unless a test clock's time is given), desk.open
    // says the desk takes orders.
    private void WriteStatus(DateTimeOffset? at = null, bool open = true, bool withAt = true) => File.WriteAllText(Path.Combine(_dir, SteerSpool.StatusFile), $$$"""
        {"v":1,{{{(withAt ? $"\"at_utc\":\"{SteerJson.Utc(at ?? TimeProvider.System.GetUtcNow())}\"," : string.Empty)}}}"boot":{{{Boot}}},"observe_only":true,"character":{"name":"Test Mage","guid":"0x{{{CharacterGuid:X8}}}"},"desk":{"open":{{{(open ? "true" : "false")}}},"waiting":[]},"queue":{"version":3,"edit_version":2,"queued_n":0}}
        """);

    // A call on a test clock with the picture written fresh at the clock's time first: each act call waits for its report on the clock, which moves it on,
    // so a run of calls would otherwise meet a picture older than InboxWriter.StaleSeconds.
    private Task<ToolAnswer> CallFresh(McpTools tools, TestClock clock, string name, JsonObject args)
    {
        WriteStatus(clock.GetUtcNow());
        return Call(tools, name, args);
    }

    // A report as the desk writes one (SteerReport.ToJson), moved into place whole.
    private void WriteReport(string id, string kind, string state, string name, string? evidence = null, string detail = "")
    {
        var outbox = Path.Combine(_dir, "outbox");
        Directory.CreateDirectory(outbox);
        var temp = Path.Combine(outbox, id + ".json.tmp");
        File.WriteAllText(temp, new SteerReport(id, kind, state, name, detail, Start, 24, null, 1, evidence).ToJson());
        File.Move(temp, Path.Combine(outbox, id + ".json"), overwrite: true);
    }

    private static string Evidence(string id, long queueVersion, long editVersion, params (string Do, string State, string Name)[] items) => new JsonObject
    {
        ["items"] = new JsonArray([.. items.Select((item, i) => (JsonNode)new JsonObject { ["id"] = $"{id}.{i + 1}", ["do"] = item.Do, ["state"] = item.State, ["name"] = item.Name })]),
        ["queue_version"] = queueVersion,
        ["edit_version"] = editVersion,
    }.ToJsonString();

    private async Task<string> WaitForInboxFile(CancellationToken cancel)
    {
        while (true)
        {
            if (Directory.Exists(Inbox) && Directory.GetFiles(Inbox, "*.json") is [var file])
            {
                return file;
            }

            await Task.Delay(20, cancel);
        }
    }

    private static JsonObject Json(string text) => JsonNode.Parse(text)!.AsObject();

    private static Task<ToolAnswer> Call(McpTools tools, string name, JsonObject? args = null, CancellationToken cancel = default) => tools.All.Single(t => t.Name == name).Run(args ?? [], cancel);
}
