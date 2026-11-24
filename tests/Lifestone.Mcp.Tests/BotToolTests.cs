using System.Text.Json.Nodes;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Mcp.Run;
using Lifestone.Mcp.Tools;

namespace Lifestone.Mcp.Tests;

/// <summary>
/// M7 (docs/bot-orders.md section 5): the buff bot's tools. They are listed only with a bot folder, and the order tool only for the owner's role. His picture is read as his client wrote it, with its age; an order is read with his
/// desk's own reader before anything is written, carries his guard and the owner's token, and answers from his report. His desk is played by hand-written files; no game runs.
/// </summary>
public sealed class BotToolTests : IDisposable
{
    private const string Koji = "0x5000010C";
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "lifestone-bot-tools-" + Guid.NewGuid().ToString("N"));
    private readonly List<IDisposable> _open = [];

    public BotToolTests()
    {
        Directory.CreateDirectory(RunDir);
        Directory.CreateDirectory(BotDir);
    }

    private string RunDir => Path.Combine(_dir, "run");

    private string BotDir => Path.Combine(_dir, "bot");

    private string Inbox => Path.Combine(BotDir, "inbox");

    public void Dispose()
    {
        _open.ForEach(o => o.Dispose());
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private McpTools Tools(McpRole role, bool bot = true)
    {
        var run = new RunFolder(RunDir);
        _open.Add(run);
        BotFolder? folder = null;
        if (bot)
        {
            folder = new BotFolder(BotDir);
            _open.Add(folder);
        }

        return new McpTools(run, null, new Redactor(), role, bot: folder);
    }

    private static Task<ToolAnswer> Call(McpTools tools, string name, JsonObject? args = null, CancellationToken cancel = default) =>
        tools.All.Single(t => t.Name == name).Run(args ?? [], cancel);

    private void WriteStatus(DateTimeOffset? at = null, bool open = true, string? closedWhy = null)
    {
        var status = new JsonObject
        {
            ["v"] = 1,
            ["at_utc"] = SteerJson.Utc(at ?? DateTimeOffset.UtcNow),
            ["desk"] = new JsonObject { ["open"] = open, ["closed_why"] = closedWhy },
            ["character"] = new JsonObject { ["guid"] = Koji, ["name"] = "Koji the Enchanter", ["level"] = 196 },
            ["stage"] = "idle",
        };
        File.WriteAllText(Path.Combine(BotDir, BotPicture.StatusFile), status.ToJsonString());
    }

    private void WriteInventory(int extra = 0)
    {
        var items = new JsonArray
        {
            new JsonObject { ["guid"] = "0x80002002", ["name"] = "Reed Shark Hide Shoes", ["kind"] = "banked", ["stack"] = 1, ["appraised"] = true, ["stats"] = new JsonObject { ["armor_level"] = 120, ["spells"] = new JsonArray { new JsonObject { ["id"] = 2101, ["name"] = "Impenetrability VII" } } } },
            new JsonObject { ["guid"] = "0x80001001", ["name"] = "Prismatic Taper", ["kind"] = "material", ["stack"] = 300 },
            new JsonObject { ["guid"] = "0x80003003", ["name"] = "Training Wand", ["kind"] = "worn", ["stack"] = 1 },
        };
        for (var i = 0; i < extra; i++)
        {
            items.Add(new JsonObject { ["guid"] = $"0x8001{i:X4}", ["name"] = $"Rusty Pan {i}", ["kind"] = "other", ["stack"] = 1 });
        }

        var inventory = new JsonObject { ["v"] = 1, ["at_utc"] = SteerJson.Utc(DateTimeOffset.UtcNow), ["version"] = 4, ["character"] = new JsonObject { ["guid"] = Koji }, ["items"] = items };
        File.WriteAllText(Path.Combine(BotDir, BotPicture.InventoryFile), inventory.ToJsonString());
    }

    private async Task<string> InboxFile(CancellationToken cancel)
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

    [Fact]
    public void The_bot_tools_are_listed_only_with_a_bot_folder_and_the_order_tool_only_for_the_owner()
    {
        Assert.DoesNotContain(Tools(McpRole.Owner, bot: false).All, t => t.Name.StartsWith("bot_", StringComparison.Ordinal));
        foreach (var role in new[] { McpRole.Observer, McpRole.Director })
        {
            var names = Tools(role).All.Select(t => t.Name).ToList();
            Assert.Contains("bot_status", names);
            Assert.Contains("bot_inventory", names);
            Assert.Contains("bot_report", names);
            Assert.DoesNotContain("bot_order", names);
        }

        var order = Tools(McpRole.Owner).All.Single(t => t.Name == "bot_order");
        Assert.False(order.ReadOnly);
        Assert.Equal(["kind"], order.InputSchema["required"]!.AsArray().Select(r => r!.GetValue<string>()));
        foreach (var words in new[] { "kind=credit", "kind=drop", "kind=give", "drops any one item", "needs force=true", "the owner's role only" })
        {
            Assert.Contains(words, order.Description, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task His_status_is_read_with_its_age_and_an_old_one_reads_stale()
    {
        var tools = Tools(McpRole.Observer);
        Assert.StartsWith("bot-stale:", (await Call(tools, "bot_status")).Refusal, StringComparison.Ordinal);

        WriteStatus();
        var fresh = (JsonObject)(await Call(tools, "bot_status")).Body!;
        Assert.Equal(("Koji the Enchanter", false), (fresh["character"]!["name"]!.GetValue<string>(), fresh["stale"]!.GetValue<bool>()));
        Assert.True(fresh["age_s"]!.GetValue<double>() < BotFolder.StaleSeconds);

        WriteStatus(DateTimeOffset.UtcNow.AddMinutes(-5));
        Assert.True(((JsonObject)(await Call(tools, "bot_status")).Body!)["stale"]!.GetValue<bool>());
    }

    [Fact]
    public async Task His_inventory_is_filtered_by_kind_and_name_and_comes_in_pages()
    {
        var tools = Tools(McpRole.Observer);
        Assert.StartsWith("bot-stale:", (await Call(tools, "bot_inventory")).Refusal, StringComparison.Ordinal);
        WriteInventory(extra: McpTools.BotInventoryPage + 5);

        var banked = (JsonObject)(await Call(tools, "bot_inventory", new JsonObject { ["kind"] = "banked" })).Body!;
        Assert.Equal(("Reed Shark Hide Shoes", 1), (banked["items"]![0]!["name"]!.GetValue<string>(), banked["matching"]!.GetValue<int>()));

        var tapers = (JsonObject)(await Call(tools, "bot_inventory", new JsonObject { ["query"] = "TAPER" })).Body!;
        Assert.Equal("0x80001001", tapers["items"]![0]!["guid"]!.GetValue<string>());

        var second = (JsonObject)(await Call(tools, "bot_inventory", new JsonObject { ["page"] = 2 })).Body!;
        Assert.Equal((2, 2, 8), (second["page"]!.GetValue<int>(), second["pages"]!.GetValue<int>(), second["items"]!.AsArray().Count));
        Assert.StartsWith("bad-args:", (await Call(tools, "bot_inventory", new JsonObject { ["kind"] = "gold" })).Refusal, StringComparison.Ordinal);
    }

    [Fact]
    public async Task One_items_full_stats_come_by_its_guid_and_a_listing_carries_them_only_when_asked_in_smaller_pages()
    {
        var tools = Tools(McpRole.Observer);
        WriteInventory(extra: McpTools.BotStatsPage + 2);

        var one = (JsonObject)(await Call(tools, "bot_inventory", new JsonObject { ["item"] = "0x80002002" })).Body!;
        Assert.Equal((120, "Impenetrability VII"), (one["item"]!["stats"]!["armor_level"]!.GetValue<int>(), one["item"]!["stats"]!["spells"]![0]!["name"]!.GetValue<string>()));
        Assert.StartsWith("not-carried:", (await Call(tools, "bot_inventory", new JsonObject { ["item"] = "0x80009999" })).Refusal, StringComparison.Ordinal);
        Assert.StartsWith("bad-args:", (await Call(tools, "bot_inventory", new JsonObject { ["item"] = "Shoes" })).Refusal, StringComparison.Ordinal);

        var plain = (JsonObject)(await Call(tools, "bot_inventory", new JsonObject { ["kind"] = "banked" })).Body!;
        Assert.Null(plain["items"]![0]!["stats"]); // the listing is brief unless asked
        Assert.True(plain["items"]![0]!["appraised"]!.GetValue<bool>());

        var full = (JsonObject)(await Call(tools, "bot_inventory", new JsonObject { ["stats"] = true })).Body!;
        Assert.Equal((true, McpTools.BotStatsPage, 2), (full["stats"]!.GetValue<bool>(), full["items"]!.AsArray().Count, full["pages"]!.GetValue<int>()));
        Assert.Equal(120, full["items"]!.AsArray().Single(i => i!["guid"]!.GetValue<string>() == "0x80002002")!["stats"]!["armor_level"]!.GetValue<int>());
    }

    [Fact]
    public async Task A_forced_drop_is_written_with_force_and_force_on_a_give_is_refused_here()
    {
        WriteStatus();
        var tools = Tools(McpRole.Owner);
        Assert.Null((await Call(tools, "bot_order", new JsonObject { ["kind"] = "drop", ["item"] = "0x80003003", ["force"] = true, ["why"] = "the old wand goes", ["wait_s"] = 0 })).Refusal);
        var order = BotOrders.Parse(File.ReadAllBytes(Directory.GetFiles(Inbox, "*.json").Single())).Order!;
        Assert.Equal((BotOrderKinds.Drop, 0x80003003u, true), (order.Kind, order.Item, order.Force));
        Assert.StartsWith("bad-args:", (await Call(tools, "bot_order", new JsonObject { ["kind"] = "give", ["item"] = "0x80003003", ["character"] = "Q", ["force"] = true, ["why"] = "x" })).Refusal, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_credit_order_is_written_for_his_desk_reader_with_his_guard_and_the_owners_token_and_answers_from_his_report()
    {
        WriteStatus();
        var tools = Tools(McpRole.Owner);
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var call = Call(tools, "bot_order", new JsonObject { ["kind"] = "credit", ["character"] = "Qwinnie", ["count"] = 5, ["why"] = "a gift for the climb" }, cancel.Token);

        var file = await InboxFile(cancel.Token);
        var order = BotOrders.Parse(await DeskFiles.ReadAsync(file, cancel.Token)).Order!;
        Assert.Equal((BotOrderKinds.Credit, BotOrders.OwnerToken, (uint?)0x5000010C, "Qwinnie", 5, McpTools.BotTakeBySeconds, false), (order.Kind, order.By, order.Guard, order.Character, order.Count!.Value, order.ExpiresSeconds, order.DryRun));
        Assert.True(SteerFileName.TryParse(Path.GetFileName(file), out _, out var named) && named == order.Id);

        Directory.CreateDirectory(Path.Combine(BotDir, "outbox"));
        await File.WriteAllTextAsync(Path.Combine(BotDir, "outbox", order.Id + ".json"), new BotOrderReport(order.Id, "credit", BotOrderStates.Done, "credited", "5 credit(s) added", DateTimeOffset.UtcNow, [new("credits_after", 5)]).ToJson(), cancel.Token);
        var answer = await call.WaitAsync(cancel.Token);
        Assert.Null(answer.Refusal);
        var body = (JsonObject)answer.Body!;
        Assert.Equal((order.Id, true, "credited", 5), (body["id"]!.GetValue<string>(), body["final"]!.GetValue<bool>(), body["report"]!["name"]!.GetValue<string>(), body["report"]!["evidence"]!["credits_after"]!.GetValue<int>()));

        var report = (JsonObject)(await Call(tools, "bot_report", new JsonObject { ["id"] = order.Id })).Body!;
        Assert.Equal("done", report["state"]!.GetValue<string>());
        Assert.StartsWith("no-report:", (await Call(tools, "bot_report", new JsonObject { ["id"] = "mcp-1-1" })).Refusal, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_order_his_desk_would_refuse_or_a_stale_or_closed_desk_writes_nothing()
    {
        var tools = Tools(McpRole.Owner);
        var credit = new JsonObject { ["kind"] = "credit", ["character"] = "Qwinnie", ["count"] = 1, ["why"] = "a test", ["wait_s"] = 0 };
        Assert.StartsWith("bot-stale:", (await Call(tools, "bot_order", credit)).Refusal, StringComparison.Ordinal);

        WriteStatus(DateTimeOffset.UtcNow.AddMinutes(-5));
        Assert.StartsWith("bot-stale:", (await Call(tools, "bot_order", credit)).Refusal, StringComparison.Ordinal);

        WriteStatus(open: false, closedWhy: "the brain stopped");
        Assert.Contains("the brain stopped", (await Call(tools, "bot_order", credit)).Refusal, StringComparison.Ordinal);

        WriteStatus();
        Assert.StartsWith("bad-args:", (await Call(tools, "bot_order", new JsonObject { ["kind"] = "give", ["item"] = "0x80001001", ["why"] = "x", ["wait_s"] = 0 })).Refusal, StringComparison.Ordinal); // no character: his reader refuses it
        Assert.StartsWith("bad-args:", (await Call(tools, "bot_order", new JsonObject { ["kind"] = "drop", ["item"] = "0x80001001", ["character"] = "Q", ["why"] = "x" })).Refusal, StringComparison.Ordinal);
        Assert.StartsWith("bad-args:", (await Call(tools, "bot_order", new JsonObject { ["kind"] = "credit", ["character"] = "Q", ["count"] = BotOrders.MaxCredits + 1, ["why"] = "x" })).Refusal, StringComparison.Ordinal);
        Assert.StartsWith("bad-args:", (await Call(tools, "bot_order", new JsonObject { ["kind"] = "credit", ["character"] = "Q", ["count"] = 1 })).Refusal, StringComparison.Ordinal); // no why
        Assert.StartsWith("bad-args:", (await Call(tools, "bot_order", new JsonObject { ["kind"] = "ping", ["wait_s"] = McpTools.BotWaitMaxSeconds + 1 })).Refusal, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Inbox) && Directory.GetFiles(Inbox).Length > 0);
    }

    [Fact]
    public async Task A_dry_run_is_marked_and_the_budget_stops_a_loop_and_a_refusal_spends_nothing()
    {
        WriteStatus();
        var tools = Tools(McpRole.Owner);
        var dry = (JsonObject)(await Call(tools, "bot_order", new JsonObject { ["kind"] = "drop", ["item"] = "0x80001001", ["count"] = 10, ["why"] = "a check", ["dry_run"] = true, ["wait_s"] = 0 })).Body!;
        Assert.False(dry["final"]!.GetValue<bool>()); // he has not answered: no report yet
        var file = Directory.GetFiles(Inbox, "*.json").Single();
        var order = BotOrders.Parse(File.ReadAllBytes(file)).Order!;
        Assert.Equal((true, 0x80001001u, (int?)10), (order.DryRun, order.Item, order.Count));

        for (var i = 1; i < McpTools.BotOrdersPerWindow; i++)
        {
            Assert.Null((await Call(tools, "bot_order", new JsonObject { ["kind"] = "ping", ["wait_s"] = 0 })).Refusal);
            if (i == 5)
            {
                Assert.StartsWith("bad-args:", (await Call(tools, "bot_order", new JsonObject { ["kind"] = "credit", ["character"] = "Q", ["why"] = "x", ["wait_s"] = 0 })).Refusal, StringComparison.Ordinal); // refused here: spends nothing
            }
        }

        Assert.StartsWith("budget:", (await Call(tools, "bot_order", new JsonObject { ["kind"] = "ping", ["wait_s"] = 0 })).Refusal, StringComparison.Ordinal);
        Assert.Equal(McpTools.BotOrdersPerWindow, Directory.GetFiles(Inbox, "*.json").Length);
    }

    [Fact]
    public void The_command_line_takes_the_bot_folder()
    {
        Assert.Null(McpOptions.TryParse(["--mcp-run-dir=r", "--mcp-bot-dir=server/runtime/buffbot/desk"], out var options));
        Assert.Equal("server/runtime/buffbot/desk", options!.BotDirectory);
        Assert.Null(McpOptions.TryParse(["--mcp-run-dir=r"], out var none));
        Assert.Null(none!.BotDirectory);
    }
}
