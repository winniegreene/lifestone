using System.Text.Json.Nodes;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Mcp.Rpc;
using Lifestone.Mcp.Run;
using Lifestone.Mcp.Tools;
using Lifestone.ServerTools;

namespace Lifestone.Mcp.Tests;

/// <summary>
/// M7 (docs/bot-orders.md sections 4 and 5): his picture end to end. His own writer (<see cref="BotOrderDesk.Picture"/>) fills a scratch desk folder from a ledger and a notebook read back from their own file formats, and a model's
/// JSON-RPC lines (initialize, tools/list, tools/call) read his status and inventory through the server, with a hide list in force. No game runs.
/// </summary>
public sealed class BotStdioTests : IDisposable
{
    private const uint Koji = 0x5000010C;
    private const uint Qwinnie = 0x50000A12;
    private const uint SidePack = 0x80004004;
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "lifestone-bot-stdio-" + Guid.NewGuid().ToString("N"));

    public BotStdioTests()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "run"));
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private sealed class DeskOnDisk(string root) : IBotDeskFiles
    {
        public IReadOnlyList<string> InboxNames() => [];

        public long InboxSize(string name) => 0;

        public DateTimeOffset InboxWritten(string name) => DateTimeOffset.MinValue;

        public byte[] ReadInbox(string name) => [];

        public void TakeInbox(string name)
        {
        }

        public IReadOnlyList<string> ReportIds() => [];

        public string ReadReport(string id) => string.Empty;

        public void Replace(string path, string text)
        {
            var target = Path.Combine(root, path);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllText(target + ".tmp", text);
            File.Move(target + ".tmp", target, overwrite: true);
        }
    }

    // His files as his host keeps them, read back through their own readers, then his picture written by his own writer.
    private string WriteDesk(DateTimeOffset at)
    {
        var ledger = new BuffBotLedger { Tapers = 80, Scarabs = 12, Pyreals = 5000 };
        ledger.AddCredit(Qwinnie, "Qwinnie");
        var bank = new BotBank();
        bank.Deposit(Qwinnie, "Qwinnie", 0x80002002, 1234, "Reed Shark Hide Shoes", new DateTime(2026, 11, 22, 6, 51, 0, DateTimeKind.Utc), "reed shark hide major sprint shoes");
        bank.Deposit(Qwinnie, "Qwinnie", 0x80002003, 2345, "Major Focus Bracelet", new DateTime(2026, 11, 22, 6, 52, 0, DateTimeKind.Utc));
        ledger = BuffBotLedger.FromJson(ledger.ToJson(at.UtcDateTime));
        bank = BotBank.FromJson(bank.ToJson(at.UtcDateTime));

        IReadOnlyList<BotCarried> items =
        [
            new(0x80002002, 1234, "Reed Shark Hide Shoes", 1, BotCarriedWhere.Main, 0, false, 200, 5000),
            new(0x80002003, 2345, "Major Focus Bracelet", 1, BotCarriedWhere.Main, 0, false, 30, 9000),
            new(SidePack, 136, "Pack", 1, BotCarriedWhere.Main, 0, true, 100, 50),
            new(0x80001001, BuffBotWire.TaperWcid, BuffBotWire.TaperName, 80, BotCarriedWhere.Side, SidePack, false, 80, 480),
            new(0x80001002, BuffBotWire.FeeWcid, BuffBotWire.ScarabName, 12, BotCarriedWhere.Side, SidePack, false, 12, 1200),
            new(0x80003003, 12748, "Training Wand", 1, BotCarriedWhere.Worn, 0, false, 50, 10),
        ];
        var snapshot = new BotSnapshot(
            Koji, "Koji the Enchanter", 196, at, at.AddHours(-1), "round", "Busy", 41, 0xA9B40031, 0.4, false,
            new BotVital(400, 400), new BotVital(380, 400), new BotVital(612, 900),
            new BotRoundView("Qwinnie", "tusker", 6, 17), ledger, bank, 99, 102, items, 0, null,
            Packs: [new BotPackView(0, "main pack", 3, 102), new BotPackView(SidePack, "Pack", 2, 24)]);
        var folder = Path.Combine(_dir, "desk");
        new BotOrderDesk(new DeskOnDisk(folder), at.AddHours(-1), _ => { }).Picture(snapshot);
        return folder;
    }

    private static async Task<JsonObject> Line(JsonRpcServer server, string line) => (await server.HandleAsync(line, CancellationToken.None))!;

    private static JsonObject Body(JsonObject answer)
    {
        Assert.False(answer["result"]!["isError"]!.GetValue<bool>(), answer.ToJsonString());
        return (JsonObject)JsonNode.Parse(answer["result"]!["content"]![0]!["text"]!.GetValue<string>())!;
    }

    [Fact]
    public async Task A_model_reads_his_status_and_inventory_over_json_rpc_from_what_his_own_writer_wrote_with_names_hidden()
    {
        var folder = WriteDesk(DateTimeOffset.UtcNow);
        using var run = new RunFolder(Path.Combine(_dir, "run"));
        using var bot = new BotFolder(folder);
        var redact = new Redactor(["Qwinnie"]);
        var tools = new McpTools(run, null, redact, McpRole.Observer, bot: bot);
        var server = new JsonRpcServer(tools.All, new StringWriter(), redact, "test", "test");

        await Line(server, """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"t","version":"1"}}}""");
        var list = await Line(server, """{"jsonrpc":"2.0","id":2,"method":"tools/list"}""");
        var names = list["result"]!["tools"]!.AsArray().Select(t => t!["name"]!.GetValue<string>()).ToList();
        Assert.Contains("bot_status", names);
        Assert.Contains("bot_inventory", names);
        Assert.DoesNotContain("bot_order", names); // an observer reads only

        var status = Body(await Line(server, """{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"bot_status","arguments":{}}}"""));
        Assert.Equal((true, false, "Koji the Enchanter", 196), (status["online"]!.GetValue<bool>(), status["stale"]!.GetValue<bool>(), status["character"]!["name"]!.GetValue<string>(), status["character"]!["level"]!.GetValue<int>()));
        Assert.Equal("buffing [hidden]: 'tusker', line 7 of 17", status["doing"]!.GetValue<string>());
        Assert.Equal(("[hidden]", "tusker", 6, 17), (status["round"]!["for"]!.GetValue<string>(), status["round"]!["profile"]!.GetValue<string>(), status["round"]!["line"]!.GetValue<int>(), status["round"]!["lines"]!.GetValue<int>()));
        Assert.Equal(("0xA9B40031", 0.4), (status["place"]!["cell"]!.GetValue<string>(), status["place"]!["metres_off_post"]!.GetValue<double>()));
        Assert.Equal([612, 900], status["vitals"]!["mana"]!.AsArray().Select(v => v!.GetValue<int>()));
        var ledger = status["ledger"]!;
        Assert.Equal((80, 12, 5000L, true, BuffBotWire.RestockUnder), (ledger["tapers"]!.GetValue<int>(), ledger["scarabs"]!.GetValue<int>(), ledger["pyreals"]!.GetValue<long>(), ledger["tapers_low"]!.GetValue<bool>(), ledger["tapers_restock_under"]!.GetValue<int>()));
        var giver = status["bank"]!["by_giver"]![0]!;
        Assert.Equal(("[hidden]", 2), (giver["name"]!.GetValue<string>(), giver["pieces"]!.GetValue<int>()));
        Assert.Equal(["Reed Shark Hide Shoes", "Major Focus Bracelet"], giver["held"]!.AsArray().Select(h => h!["name"]!.GetValue<string>()));
        Assert.Equal(["reed shark hide major sprint shoes", ""], giver["held"]!.AsArray().Select(h => h!["inscription"]!.GetValue<string>()));
        Assert.Equal((99, 102), (status["pack"]!["main_free"]!.GetValue<int>(), status["pack"]!["main_capacity"]!.GetValue<int>()));
        Assert.Equal(22, status["pack"]!["packs"]![1]!["free"]!.GetValue<int>());

        var inventory = Body(await Line(server, """{"jsonrpc":"2.0","id":4,"method":"tools/call","params":{"name":"bot_inventory","arguments":{}}}"""));
        Assert.Equal((6, 6), (inventory["items_total"]!.GetValue<int>(), inventory["matching"]!.GetValue<int>()));
        // The burden: 200 + 30 + 100 + 80 + 12 + 50.
        Assert.Equal((80, 12, 2, 472L), (inventory["totals"]!["tapers"]!.GetValue<int>(), inventory["totals"]!["scarabs"]!.GetValue<int>(), inventory["totals"]!["banked"]!.GetValue<int>(), inventory["totals"]!["burden"]!.GetValue<long>()));
        var shoes = inventory["items"]!.AsArray().Single(i => i!["guid"]!.GetValue<string>() == "0x80002002")!;
        Assert.Equal(("banked", 200, "[hidden]", 1), (shoes["kind"]!.GetValue<string>(), shoes["burden"]!.GetValue<int>(), shoes["banked"]!["giver"]!.GetValue<string>(), shoes["banked"]!["number"]!.GetValue<int>()));
        Assert.Equal("reed shark hide major sprint shoes", shoes["banked"]!["inscription"]!.GetValue<string>());
        var tapers = inventory["items"]!.AsArray().Single(i => i!["wcid"]!.GetValue<uint>() == BuffBotWire.TaperWcid)!;
        Assert.Equal(("material", 80, "side", "0x80004004"), (tapers["kind"]!.GetValue<string>(), tapers["stack"]!.GetValue<int>(), tapers["where"]!.GetValue<string>(), tapers["container"]!.GetValue<string>()));
        Assert.Equal("worn", inventory["items"]!.AsArray().Single(i => i!["name"]!.GetValue<string>() == "Training Wand")!["kind"]!.GetValue<string>());

        var bySprint = Body(await Line(server, """{"jsonrpc":"2.0","id":5,"method":"tools/call","params":{"name":"bot_inventory","arguments":{"query":"MAJOR SPRINT"}}}"""));
        Assert.Equal("0x80002002", Assert.Single(bySprint["items"]!.AsArray())!["guid"]!.GetValue<string>()); // the query reads a banked piece's inscription too

        var everything = status.ToJsonString() + inventory.ToJsonString();
        Assert.DoesNotContain("Qwinnie", everything, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_old_picture_reads_offline_and_stale()
    {
        var folder = WriteDesk(DateTimeOffset.UtcNow.AddMinutes(-10));
        using var run = new RunFolder(Path.Combine(_dir, "run"));
        using var bot = new BotFolder(folder);
        var tools = new McpTools(run, null, new Redactor(), McpRole.Observer, bot: bot);
        var status = (JsonObject)(await tools.All.Single(t => t.Name == "bot_status").Run([], CancellationToken.None)).Body!;
        Assert.Equal((false, true), (status["online"]!.GetValue<bool>(), status["stale"]!.GetValue<bool>()));
        Assert.True(status["age_s"]!.GetValue<double>() >= 600);
    }
}
