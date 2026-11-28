using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Lifestone.Client.Session.Autopilot.Commands;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Travel;
using Lifestone.Mcp.Run;
using Lifestone.Mcp.Tools;

namespace Lifestone.Mcp.Tests;

/// <summary>The S1 tools over a hand-made run folder: the digest, events with cursors, the log, and the catalogs equal to the game's own.</summary>
public sealed class McpToolsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "lifestone-mcp-tools-" + Guid.NewGuid().ToString("N"));
    private readonly string _log;
    private readonly RunFolder _run;
    private readonly McpTools _tools;

    public McpToolsTests()
    {
        Directory.CreateDirectory(_dir);
        _log = Path.Combine(_dir, "lifestone.log");
        _run = new RunFolder(_dir);
        _tools = new McpTools(_run, _log, new Redactor(), McpRole.Observer);
    }

    public void Dispose()
    {
        _run.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public async Task The_digest_reads_the_live_picture_in_short_lines()
    {
        File.WriteAllText(Path.Combine(_dir, SteerSpool.StatusFile), """
            {"v":1,"at_utc":"2026-11-21T10:00:00.000Z","seq":7,"character":{"name":"Test Mage","guid":"0x50000A12"},"session":{"phase":"InWorld"},
             "dial":{"mode":"running","state":"fight:den-fight","decision":"hunt the cave","next_trigger":"trip at 3 free slots","cycle":3,"job":"level up","person_hold":false,"kill_switch":false},
             "place":{"class":"ground","cell":"0x5C4300F1"},"level":24,"xp":{"total":1,"unassigned":2,"to_next":3},"vitae":1.0,
             "vitals":{"health":[90,120],"stamina":[100,100],"mana":[40,200]},"rung":{"key":"cave","ground":"tusker-cave"},
             "stock":[{"name":"Taper","held":2,"trip_under":5,"stop_under":1},{"name":"Scarab","held":9,"trip_under":3,"stop_under":1}],
             "burden":0.5,"free_slots":12,"pyreals":3456,"buffs":{"up":10,"due":1},"desk":{"open":true,"running":null}}
            """);
        File.WriteAllText(_run.EventsPath, """{"seq":1,"kind":"level","text":"level 24 C:\\Private\\x"}""" + "\n");
        var digest = Text(await Call("digest"));
        Assert.Contains("who name=\"Test Mage\" level=24", digest, StringComparison.Ordinal);
        Assert.Contains("vitals health=90/120 stamina=100/100 mana=40/200", digest, StringComparison.Ordinal);
        Assert.Contains("low_stock n=1 lines=\"Taper 2/5\"", digest, StringComparison.Ordinal);
        Assert.Contains("event seq=1 kind=level text=\"level 24 [path]\"", digest, StringComparison.Ordinal);
        Assert.Contains("cursors events=g1:1", digest, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"steer-20261121-0007\"", "running=steer-20261121-0007")] // the shape SteerPicture.Status writes today
    [InlineData("{\"id\":\"steer-20261121-0007\"}", "running=steer-20261121-0007")]
    [InlineData("null", "running=null")]
    public async Task The_digest_reads_the_running_desk_order_in_either_shape(string running, string expected)
    {
        File.WriteAllText(Path.Combine(_dir, SteerSpool.StatusFile), "{\"v\":1,\"seq\":1,\"desk\":{\"open\":true,\"running\":" + running + "}}");
        var answer = await Call("digest");
        Assert.Null(answer.Refusal);
        Assert.Contains("desk open=true " + expected, Text(answer), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_status_is_redacted_on_its_decoded_strings_so_an_escaped_quote_hides_nothing_and_the_answer_stays_json()
    {
        // As written by a JSON writer: a quote inside the name is \" and an apostrophe is '. Cleaning the serialized text would
        // miss both names, and the URL rule would take the backslash of the escaped quote after it, so the answer would not parse.
        File.WriteAllText(Path.Combine(_dir, SteerSpool.StatusFile), """
            {"v":1,"seq":3,"character":{"name":"Jo \"Bear\" Hidden","guid":"0x50000A12"},"dial":{"decision":"ask https://example.org/a\" then O'Hidden"},"level":24,"desk":{"open":true}}
            """);
        var tools = new McpTools(_run, _log, new Redactor(["Jo \"Bear\" Hidden", "O'Hidden"]), McpRole.Observer);
        var answer = await tools.All.Single(t => t.Name == "status").Run([], CancellationToken.None);

        Assert.Null(answer.Refusal);
        var body = answer.Body!.AsObject();
        Assert.Equal("[hidden]", body["character"]!["name"]!.GetValue<string>());
        Assert.Equal("ask [url]\" then [hidden]", body["dial"]!["decision"]!.GetValue<string>());
        Assert.Equal(24, body["level"]!.GetValue<int>());
        Assert.True(body["desk"]!["open"]!.GetValue<bool>());
        var json = body.ToJsonString();
        Assert.NotNull(JsonNode.Parse(json));
        Assert.DoesNotContain("Bear", json, StringComparison.Ordinal);
        Assert.DoesNotContain("O\\u0027Hidden", json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_status_is_refused_by_name()
    {
        var answer = await Call("digest");
        Assert.StartsWith("desk-stale", answer.Refusal, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Events_after_a_cursor_are_only_the_new_ones_and_a_new_file_starts_again()
    {
        File.WriteAllText(_run.EventsPath, Events(1, 3));
        var first = (JsonObject)(await Call("events", new JsonObject { ["cursor"] = "g1:0" })).Body!;
        Assert.Equal(3, first["events"]!.AsArray().Count);
        var cursor = first["cursor"]!.GetValue<string>();
        Assert.Equal("g1:3", cursor);

        File.AppendAllText(_run.EventsPath, Events(4, 2));
        var second = (JsonObject)(await Call("events", new JsonObject { ["cursor"] = cursor })).Body!;
        Assert.Equal([4, 5], second["events"]!.AsArray().Select(e => e!["seq"]!.GetValue<int>()));

        File.WriteAllText(_run.EventsPath, Events(1, 1).Replace("event", "after restart", StringComparison.Ordinal));
        var third = (JsonObject)(await Call("events", new JsonObject { ["cursor"] = second["cursor"]!.GetValue<string>() })).Body!;
        Assert.True(third["new_generation"]!.GetValue<bool>());
        Assert.Single(third["events"]!.AsArray());
    }

    [Fact]
    public async Task The_log_reads_searches_and_digests()
    {
        var b = new StringBuilder();
        for (var n = 0; n < 30; n++)
        {
            var level = n % 10 == 9 ? "WARN " : "INFO ";
            b.Append(CultureInfo.InvariantCulture, $"2026-11-21T10:00:{n:00}.000Z {level} [{(n % 2 == 0 ? "fight" : "journey")}] line n={n}\n");
        }

        File.WriteAllText(_log, b.ToString());
        var read = (JsonObject)(await Call("log", new JsonObject { ["mode"] = "read", ["from_utc"] = "2026-11-21T10:00:20Z", ["count"] = 3 })).Body!;
        Assert.Equal(20, read["from_line"]!.GetValue<int>());
        Assert.Equal(3, read["lines"]!.AsArray().Count);

        var search = (JsonObject)(await Call("log", new JsonObject { ["mode"] = "search", ["category"] = "journey", ["level"] = "WARN", ["from_line"] = 0 })).Body!;
        Assert.Equal([9, 19, 29], search["matches"]!.AsArray().Select(m => m!["line"]!.GetValue<int>()));

        var digest = (JsonObject)(await Call("log", new JsonObject { ["mode"] = "digest", ["from_line"] = 0 })).Body!;
        Assert.Equal(3, digest["by_level"]!["WARN"]!.GetValue<int>());
        Assert.Equal(15, digest["top_categories"]!["fight"]!.GetValue<int>());
    }

    [Fact]
    public async Task The_catalogs_hold_exactly_the_games_own_keys()
    {
        Assert.Equal(QuestCatalog.All.Select(q => q.Key).Order(StringComparer.Ordinal), await Keys("quests"));
        Assert.Equal(GroundCatalog.All.Select(g => g.Key).Order(StringComparer.Ordinal), await Keys("grounds"));
        Assert.Equal(TravelRoutes.Default.Places.Select(p => p.Key).Order(StringComparer.Ordinal), await Keys("places"));
        Assert.Equal(LadderLoader.WarMage.Rungs.Select(r => r.Key).Order(StringComparer.Ordinal), await Keys("rungs"));
        Assert.Equal(CommandRegistry.Default.All.Select(c => c.Name).Order(StringComparer.Ordinal), await Keys("commands"));
        Assert.Equal(InstructionKinds.All.Select(k => k.Name).Order(StringComparer.Ordinal), await Keys("instructions"));
        Assert.Equal(McpTools.SheetSections.Order(StringComparer.Ordinal), await Keys("sections"));
    }

    [Fact]
    public async Task A_catalog_card_and_an_unknown_key()
    {
        var key = GroundCatalog.All[0].Key;
        var card = (JsonObject)(await Call("catalog", new JsonObject { ["kind"] = "grounds", ["key"] = key })).Body!;
        Assert.Equal(key, card["card"]!["key"]!.GetValue<string>());
        Assert.StartsWith("unknown-key", (await Call("catalog", new JsonObject { ["kind"] = "grounds", ["key"] = "no-such-ground" })).Refusal, StringComparison.Ordinal);
        Assert.StartsWith("unknown-kind", (await Call("catalog", new JsonObject { ["kind"] = "nothing" })).Refusal, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Every_tool_reads_only_and_help_names_them_all()
    {
        Assert.All(_tools.All, t => Assert.True(t.ReadOnly, t.Name));
        var help = (JsonObject)(await Call("help")).Body!;
        Assert.Equal(_tools.All.Select(t => t.Name), help["tools"]!.AsArray().Select(t => t!["name"]!.GetValue<string>()));
    }

    private async Task<List<string>> Keys(string kind)
    {
        var keys = new List<string>();
        for (var page = 1; ; page++)
        {
            var body = (JsonObject)(await Call("catalog", new JsonObject { ["kind"] = kind, ["page"] = page })).Body!;
            keys.AddRange(body["rows"]!.AsArray().Select(r => r!["key"]!.GetValue<string>()));
            if (page >= body["pages"]!.GetValue<int>())
            {
                return [.. keys.Order(StringComparer.Ordinal)];
            }
        }
    }

    private Task<ToolAnswer> Call(string name, JsonObject? args = null) => _tools.All.Single(t => t.Name == name).Run(args ?? [], CancellationToken.None);

    private static string Text(ToolAnswer answer) => answer.Body!.GetValue<string>();

    private static string Events(int from, int count) =>
        string.Concat(Enumerable.Range(from, count).Select(n => string.Create(CultureInfo.InvariantCulture, $$"""{"seq":{{n}},"kind":"state","text":"event {{n}}"}""") + "\n"));
}
