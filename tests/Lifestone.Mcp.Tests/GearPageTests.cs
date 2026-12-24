using System.Buffers.Binary;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using Lifestone.Client.Options;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Data.Dat;
using Lifestone.Data.Tests;
using Lifestone.Mcp.Rpc;
using Lifestone.Mcp.Run;
using Lifestone.Mcp.Tools;
using Lifestone.Mcp.Web;

namespace Lifestone.Mcp.Tests;

/// <summary>
/// The gear page (docs/gear-page.md): the request reader's caps, the guard's Host, login and token refusals, each endpoint's tool call, the
/// endpoints over a fixture run folder, the listener on 127.0.0.1 over a real connection, the PNG encoder and the options.
/// </summary>
public sealed partial class GearPageTests : IDisposable
{
    private const string Token = "test-token-0123456789";
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "lifestone-mcp-gear-" + Guid.NewGuid().ToString("N"));

    public GearPageTests()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "run", "sheets"));
        // Offline on purpose: an at_utc years old, so the sheets read their saved copies and no order is sent (desk-stale).
        File.WriteAllText(Path.Combine(_dir, "run", "status.json"), """
            {"v":1,"at_utc":"2020-01-01T00:00:00Z","character":{"name":"Test Mage","guid":"0x50000A12"},
             "queue":{"policy":{"pins":[{"guid":"0x80000001","name":"Cap","worn":true,"by":["owner"],"until":null,"ends_in":null}],"discards":[]}}}
            """);
        File.WriteAllText(Path.Combine(_dir, "run", "sheets", "equipped.json"), """{"section":"equipped","equipped":[{"guid":"0x80000001","location":1,"priority":0,"name":"Cap","wcid":42}]}""");
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    // ---- the request reader ----

    [Fact]
    public async Task A_get_with_a_query_and_a_post_with_a_body_are_read()
    {
        var get = await Read("GET /api/wait?id=abc%2Dd&x=1&id=second HTTP/1.1\r\nHost: 127.0.0.1:8787\r\nX-A: one\r\nX-A: two\r\n\r\n");
        Assert.Null(get.Problem);
        Assert.Equal("/api/wait", get.Request!.Path);
        Assert.Equal("abc-d", get.Request.Query["id"]); // the first of a name given twice
        Assert.Equal(2, get.Request.HeaderCount("x-a"));
        Assert.Null(get.Request.Header("X-A"));

        var post = await Read("POST /api/pin HTTP/1.1\r\nHost: localhost:8787\r\nContent-Length: 13\r\n\r\n{\"guid\":\"x\"}\n");
        Assert.Null(post.Problem);
        Assert.Equal("{\"guid\":\"x\"}\n", Encoding.UTF8.GetString(post.Request!.Body));
    }

    [Theory]
    [InlineData(405, "PUT / HTTP/1.1\r\nHost: h\r\n\r\n")]
    [InlineData(400, "GET / HTTP/2\r\nHost: h\r\n\r\n")]
    [InlineData(400, "GET\r\nHost: h\r\n\r\n")]
    [InlineData(400, "GET http://elsewhere/ HTTP/1.1\r\nHost: h\r\n\r\n")]
    [InlineData(400, "GET / HTTP/1.1\r\n folded: x\r\n\r\n")]
    [InlineData(400, "GET / HTTP/1.1\r\nno colon here\r\n\r\n")]
    [InlineData(411, "POST /api/pin HTTP/1.1\r\nHost: h\r\n\r\n")]
    [InlineData(400, "POST /api/pin HTTP/1.1\r\nHost: h\r\nContent-Length: 2\r\nContent-Length: 2\r\n\r\n{}")]
    [InlineData(400, "POST /api/pin HTTP/1.1\r\nHost: h\r\nContent-Length: -2\r\n\r\n{}")]
    [InlineData(413, "POST /api/pin HTTP/1.1\r\nHost: h\r\nContent-Length: 16385\r\n\r\n")]
    [InlineData(501, "POST /api/pin HTTP/1.1\r\nHost: h\r\nTransfer-Encoding: chunked\r\n\r\n")]
    [InlineData(400, "POST /api/pin HTTP/1.1\r\nHost: h\r\nContent-Length: 10\r\n\r\n{}")]
    [InlineData(400, "GET / HTTP/1.1\r\nHost: h\r\n")]
    [InlineData(400, "GET /?a=%zz HTTP/1.1\r\nHost: h\r\n\r\n")]
    public async Task A_bad_request_is_refused_by_status(int status, string raw)
    {
        var read = await Read(raw);
        Assert.Null(read.Request);
        Assert.Equal(status, read.Status);
        Assert.False(string.IsNullOrEmpty(read.Problem));
    }

    [Fact]
    public async Task A_head_over_the_cap_or_too_many_headers_is_refused()
    {
        var big = await Read("GET / HTTP/1.1\r\nHost: h\r\nX-Big: " + new string('a', PageRequestReader.MaxHeadBytes) + "\r\n\r\n");
        Assert.Equal(431, big.Status);
        var many = await Read("GET / HTTP/1.1\r\n" + string.Concat(Enumerable.Range(0, PageRequestReader.MaxHeaders + 1).Select(i => $"X-{i}: v\r\n")) + "\r\n");
        Assert.Equal(431, many.Status);
    }

    // ---- the guard ----

    [Theory]
    [InlineData(null, "GET", "127.0.0.1:8787", null, null, null)]
    [InlineData(null, "GET", "LOCALHOST:8787", null, null, null)]
    [InlineData(null, "GET", "127.0.0.1:9999", null, null, "host")]
    [InlineData(null, "GET", "evil.example:8787", null, null, "host")]
    [InlineData(null, "GET", "", null, null, "host")]
    [InlineData(null, "GET", "127.0.0.1:8787", "owner@example.org", null, "login")] // no settings: the tailnet header is refused
    [InlineData("box.tail1.ts.net", "GET", "box.tail1.ts.net", "owner@example.org", null, null)]
    [InlineData("box.tail1.ts.net", "GET", "box.tail1.ts.net:443", "OWNER@example.org", null, null)]
    [InlineData("box.tail1.ts.net", "GET", "box.tail1.ts.net", "other@example.org", null, "login")]
    [InlineData("box.tail1.ts.net", "GET", "box.tail1.ts.net", null, null, "login")] // the tailnet name without an identity
    [InlineData("box.tail1.ts.net", "GET", "127.0.0.1:8787", "owner@example.org", null, null)]
    [InlineData(null, "POST", "127.0.0.1:8787", null, Token, null)]
    [InlineData(null, "POST", "127.0.0.1:8787", null, null, "token")]
    [InlineData(null, "POST", "127.0.0.1:8787", null, "wrong", "token")]
    [InlineData("box.tail1.ts.net", "POST", "box.tail1.ts.net", "owner@example.org", "wrong", "token")]
    public void The_guard_checks_the_host_the_login_and_the_token(string? tailnet, string method, string host, string? login, string? token, string? refusal)
    {
        var config = tailnet is null ? GearPageConfig.LocalOnly : new GearPageConfig(tailnet, "owner@example.org");
        var guard = new PageGuard(8787, config, Token);
        var headers = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
        if (host.Length > 0)
        {
            headers["Host"] = [host];
        }

        if (login is not null)
        {
            headers[PageGuard.LoginHeader] = [login];
        }

        if (token is not null)
        {
            headers[PageGuard.TokenHeader] = [token];
        }

        var why = guard.Refuse(new PageRequest(method, "/", new Dictionary<string, string>(), headers, []));
        if (refusal is null)
        {
            Assert.Null(why);
        }
        else
        {
            Assert.StartsWith(refusal + ":", why, StringComparison.Ordinal);
            Assert.DoesNotContain("owner@example.org", why, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(Token, why, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void The_tailnet_name_is_accepted_with_the_port_the_settings_name_and_with_443_only_otherwise()
    {
        var served = new PageGuard(8787, new GearPageConfig("box.tail1.ts.net", "owner@example.org", 8787), Token);
        var plain = new PageGuard(8787, new GearPageConfig("box.tail1.ts.net", "owner@example.org"), Token);
        string? Ask(PageGuard guard, string host)
        {
            var headers = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase) { ["Host"] = [host], [PageGuard.LoginHeader] = ["owner@example.org"] };
            return guard.Refuse(new PageRequest("GET", "/", new Dictionary<string, string>(), headers, []));
        }

        Assert.Null(Ask(served, "box.tail1.ts.net:8787"));
        Assert.Null(Ask(served, "box.tail1.ts.net:443"));
        Assert.Null(Ask(served, "box.tail1.ts.net"));
        Assert.StartsWith("host:", Ask(served, "box.tail1.ts.net:9999"), StringComparison.Ordinal);
        Assert.StartsWith("host:", Ask(plain, "box.tail1.ts.net:8787"), StringComparison.Ordinal);
    }

    [Fact]
    public void Two_host_headers_or_two_logins_are_refused()
    {
        var guard = new PageGuard(8787, new GearPageConfig("box.tail1.ts.net", "owner@example.org"), Token);
        var twoHosts = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase) { ["Host"] = ["127.0.0.1:8787", "127.0.0.1:8787"] };
        Assert.StartsWith("host:", guard.Refuse(new PageRequest("GET", "/", new Dictionary<string, string>(), twoHosts, [])), StringComparison.Ordinal);
        var twoLogins = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase) { ["Host"] = ["box.tail1.ts.net"], [PageGuard.LoginHeader] = ["owner@example.org", "owner@example.org"] };
        Assert.StartsWith("login:", guard.Refuse(new PageRequest("GET", "/", new Dictionary<string, string>(), twoLogins, [])), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("X-Forwarded-For", null, "login")]
    [InlineData("Forwarded", null, "login")]
    [InlineData("Via", null, "login")]
    [InlineData("X-Forwarded-For", "owner@example.org", null)]
    public void A_proxied_request_to_the_local_host_needs_the_login(string forward, string? login, string? refusal)
    {
        foreach (var config in new[] { GearPageConfig.LocalOnly, new GearPageConfig("box.tail1.ts.net", "owner@example.org") })
        {
            var guard = new PageGuard(8787, config, Token);
            var headers = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase) { ["Host"] = ["127.0.0.1:8787"], [forward] = ["a-proxy"] };
            if (login is not null)
            {
                headers[PageGuard.LoginHeader] = [login];
            }

            var why = guard.Refuse(new PageRequest("GET", "/", new Dictionary<string, string>(), headers, []));
            var expected = config.AllowedLogin is null && login is not null ? "login" : refusal;
            if (expected is null)
            {
                Assert.Null(why);
            }
            else
            {
                Assert.StartsWith(expected + ":", why, StringComparison.Ordinal);
            }
        }
    }

    [Theory]
    [InlineData(null, null, null)]
    [InlineData("""{"tailnet_host":"box.tail1.ts.net","allowed_login":"owner@example.org"}""", null, "box.tail1.ts.net")]
    [InlineData("""{"tailnet_host":"box.tail1.ts.net"}""", "bad-gear-config", null)]
    [InlineData("""{"tailnet_host":"https://box","allowed_login":"a"}""", "bad-gear-config", null)]
    [InlineData("""{"tailnet_host":"box","allowed_login":"a","extra":1}""", "bad-gear-config", null)]
    [InlineData("""{"tailnet_host":"box.tail1.ts.net","allowed_login":"owner@example.org","tailnet_port":8787}""", null, "box.tail1.ts.net")]
    [InlineData("""{"tailnet_host":"box","allowed_login":"a","tailnet_port":"8787"}""", "bad-gear-config", null)]
    [InlineData("""{"tailnet_host":"box","allowed_login":"a","tailnet_port":0}""", "bad-gear-config", null)]
    [InlineData("""{"tailnet_host":"box","allowed_login":"a","tailnet_port":70000}""", "bad-gear-config", null)]
    [InlineData("""{"tailnet_port":8787}""", "bad-gear-config", null)]
    [InlineData("""[1]""", "bad-gear-config", null)]
    [InlineData("""not json""", "bad-gear-config", null)]
    public void The_settings_file_is_read_strictly_and_its_absence_is_local_only(string? text, string? refusal, string? host)
    {
        var path = Path.Combine(_dir, GearPageConfig.FileName);
        if (text is not null)
        {
            File.WriteAllText(path, text);
        }

        var why = GearPageConfig.TryLoad(path, out var config);
        if (refusal is null)
        {
            Assert.Null(why);
            Assert.Equal(host, config.TailnetHost);
        }
        else
        {
            Assert.StartsWith(refusal, why, StringComparison.Ordinal);
            Assert.DoesNotContain("owner@example.org", why, StringComparison.Ordinal);
            Assert.Same(GearPageConfig.LocalOnly, config);
        }
    }

    // ---- the endpoints' tool calls ----

    [Theory]
    [InlineData("/api/wear", """{"guid":"0x80001234"}""", "instruct", """{"items":[{"do":"equip","guid":"0x80001234"}],"why":"the owner's gear page"}""")]
    [InlineData("/api/wear", """{"guid":"0x80001234","pin":{}}""", "instruct", """{"items":[{"do":"equip","guid":"0x80001234","pin":"yes"}],"why":"the owner's gear page"}""")]
    [InlineData("/api/wear", """{"guid":"0x80001234","pin":{"level":40}}""", "instruct", """{"items":[{"do":"equip","guid":"0x80001234","until_level":40,"pin":"yes"}],"why":"the owner's gear page"}""")]
    [InlineData("/api/wear", """{"guid":"0x80001234","pin":{"hours":1.5}}""", "instruct", """{"items":[{"do":"equip","guid":"0x80001234","until_hours":1.5,"pin":"yes"}],"why":"the owner's gear page"}""")]
    [InlineData("/api/pin", """{"guid":"0x80001234"}""", "policy", """{"set":"pin","value":"0x80001234","why":"the owner's gear page"}""")]
    [InlineData("/api/pin", """{"guid":"0x80001234","level":40}""", "policy", """{"set":"pin","value":"0x80001234","why":"the owner's gear page","until_level":40}""")]
    [InlineData("/api/pin", """{"guid":"0x80001234","hours":0.01}""", "policy", """{"set":"pin","value":"0x80001234","why":"the owner's gear page","until_hours":0.01}""")]
    [InlineData("/api/unpin", """{"guid":"0x80001234"}""", "policy", """{"set":"unpin","value":"0x80001234","why":"the owner's gear page"}""")]
    [InlineData("/api/discard", """{"guids":["0x80001234","0x80005678"]}""", "storage_order", """{"op":"discard","items":["0x80001234","0x80005678"],"why":"the owner's gear page"}""")]
    public async Task Each_order_calls_its_tool_with_these_arguments(string path, string body, string tool, string args)
    {
        var seen = new List<(string Tool, string Args)>();
        var api = new GearApi(Recording(seen), null);
        var (status, answer) = await api.PostAsync(path, Encoding.UTF8.GetBytes(body), CancellationToken.None);
        Assert.Equal(200, status);
        Assert.True(answer["ok"]!.GetValue<bool>());
        Assert.Equal(tool, Assert.Single(seen).Tool);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(args), JsonNode.Parse(seen[0].Args)), seen[0].Args);
        Assert.Equal(JsonNode.Parse(args)!.ToJsonString(), seen[0].Args); // the order of the arguments too
    }

    [Theory]
    [InlineData("/api/wear", """{"guid":"80001234"}""")]
    [InlineData("/api/wear", """{"guid":"0x80001234","pin":true}""")]
    [InlineData("/api/wear", """{"guid":"0x80001234","pin":{"level":0}}""")]
    [InlineData("/api/pin", """{"guid":"0x80001234","level":40,"hours":2}""")]
    [InlineData("/api/pin", """{"guid":"0x80001234","level":"40"}""")]
    [InlineData("/api/pin", """{"guid":"0x80001234","level":40.5}""")]
    [InlineData("/api/pin", """{"guid":"0x80001234","hours":0}""")]
    [InlineData("/api/pin", """{"guid":"0x80001234","hours":-1}""")]
    [InlineData("/api/unpin", """{}""")]
    [InlineData("/api/discard", """{"guids":[]}""")]
    [InlineData("/api/discard", """{"guids":["0x8000123"]}""")]
    [InlineData("/api/discard", """{"guid":"0x80001234"}""")]
    [InlineData("/api/pin", """[1]""")]
    [InlineData("/api/pin", """not json""")]
    public async Task A_bad_order_is_refused_before_any_tool_is_called(string path, string body)
    {
        var seen = new List<(string Tool, string Args)>();
        var (status, answer) = await new GearApi(Recording(seen), null).PostAsync(path, Encoding.UTF8.GetBytes(body), CancellationToken.None);
        Assert.Equal(400, status);
        Assert.StartsWith("bad-request:", answer["refused"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Empty(seen);
    }

    [Fact]
    public async Task A_discard_of_more_than_a_chest_holds_is_refused()
    {
        var seen = new List<(string Tool, string Args)>();
        var guids = new JsonArray([.. Enumerable.Range(0, McpTools.StorageOrderMax + 1).Select(i => (JsonNode)$"0x8000{i:X4}")]);
        var (status, _) = await new GearApi(Recording(seen), null).PostAsync("/api/discard", Encoding.UTF8.GetBytes(new JsonObject { ["guids"] = guids }.ToJsonString()), CancellationToken.None);
        Assert.Equal(400, status);
        Assert.Empty(seen);
    }

    [Fact]
    public async Task The_state_reads_its_sheets_the_status_and_the_storage_and_the_wait_follows_one_id()
    {
        var seen = new List<(string Tool, string Args)>();
        var api = new GearApi(Recording(seen), null);
        await api.StateAsync(CancellationToken.None);
        // The recorded armour sheet lists no cantrips on her, as an older game's does, so the buffs are read too.
        Assert.Equal(
            ["sheet {\"section\":\"armour\"}", "sheet {\"section\":\"buffs\"}", "sheet {\"section\":\"equipped\"}", "sheet {\"section\":\"skills\"}", "status {}", "storage {\"where\":\"all\",\"page\":1}"],
            seen.Select(s => s.Tool + " " + s.Args).Order(StringComparer.Ordinal));

        seen.Clear();
        using var folder = new RunFolder(Path.Combine(_dir, "run"));
        var id = folder.NextId().Id;
        Assert.Equal(200, (await api.WaitAsync(id, CancellationToken.None)).Status);
        Assert.Equal([("wait", $$"""{"ids":["{{id}}"],"until":"final","timeout_s":{{GearApi.WaitSeconds}}}""")], seen);
        Assert.Equal(400, (await api.WaitAsync("../x", CancellationToken.None)).Status);
    }

    [Fact]
    public async Task The_call_log_keeps_an_orders_answer_and_not_a_reads()
    {
        var tools = new[] { "sheet", "status", "storage", "career", "policy", "wait" }
            .Select(name => new ToolSpec(name, name, [], false, (_, _) => Task.FromResult(new ToolAnswer(new JsonObject { ["said"] = "answer-of-" + name }))))
            .ToList();
        var written = new StringWriter();
        using var calls = new CallLog(written, new Redactor());
        var api = new GearApi(tools, calls);
        await api.StateAsync(CancellationToken.None);
        await api.StatsAsync(CancellationToken.None);
        await api.PostAsync("/api/unpin", Encoding.UTF8.GetBytes("""{"guid":"0x80000001"}"""), CancellationToken.None);
        using var folder = new RunFolder(Path.Combine(_dir, "run"));
        await api.WaitAsync(folder.NextId().Id, CancellationToken.None);

        var kept = written.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(l => JsonNode.Parse(l)!)
            .Select(l => (Tool: JsonNode.Parse(l["request"]!.GetValue<string>())!["name"]!.GetValue<string>(), Answer: l["response"]!.GetValue<string>()))
            .ToLookup(c => c.Answer.Contains("answer-of-" + c.Tool, StringComparison.Ordinal), c => c.Tool);
        Assert.Equal(["policy", "wait"], kept[true].Distinct().Order(StringComparer.Ordinal));
        Assert.Equal(["career", "sheet", "status", "storage"], kept[false].Distinct().Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task The_stats_call_the_career_tool_once_and_answer_its_body_or_its_refusal_as_missing()
    {
        var seen = new List<(string Tool, string Args)>();
        Assert.NotNull(await new GearApi(Recording(seen), null).StatsAsync(CancellationToken.None));
        Assert.Equal([("career", "{}")], seen);

        var refused = new ToolSpec("career", "career", [], true, (_, _) => Task.FromResult(ToolAnswer.Refused("no-stats: none")));
        Assert.Equal("no-stats: none", (await new GearApi([refused], null).StatsAsync(CancellationToken.None))["missing"]!.GetValue<string>());
        Assert.StartsWith("not-listed", (await new GearApi([], null).StatsAsync(CancellationToken.None))["missing"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    // ---- the endpoints over a fixture run folder, through the server's own tools ----

    [Fact]
    public async Task Over_the_listener_the_stats_pass_the_guard_say_when_there_is_no_record_answer_the_record_and_are_in_the_call_log()
    {
        using var run = new RunFolder(Path.Combine(_dir, "run"));
        using (var calls = CallLog.Open(run.Directory, new Redactor()))
        {
            await using var page = GearPage.Start(0, new McpTools(run, null, new Redactor(), McpRole.Owner).All, calls, new StringWriter(), Path.Combine(_dir, "checkout"), Path.Combine(_dir, "no-dats"));
            var port = page!.Endpoint.Port;
            var request = $"GET /api/stats HTTP/1.1\r\nHost: 127.0.0.1:{port}\r\n\r\n";

            Assert.Equal(403, (await Send(port, "GET /api/stats HTTP/1.1\r\nHost: rebound.example\r\n\r\n")).Status);
            var none = await Send(port, request);
            Assert.Equal(200, none.Status);
            Assert.StartsWith("no-stats:", JsonNode.Parse(none.Body)!["missing"]!.GetValue<string>(), StringComparison.Ordinal);

            var folder = Path.Combine(_dir, McpTools.StatsFolder, "50000A12");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "summary.json"), """{"version":1,"guid":"0x50000A12","name":"Test Mage","kills":{"total":3,"by_creature":{"Drudge":{"n":1},"Mosswart":{"n":2}}}}""");
            var some = await Send(port, request);
            var stats = JsonNode.Parse(some.Body)!;
            Assert.Equal(200, some.Status);
            foreach (var key in new[] { "character", "since_utc", "updated_utc", "hours_in_world", "kills", "deaths", "biggest_hit", "top_hits", "one_hit_kills_unknown", "hits", "spells", "xp", "series", "sources" })
            {
                Assert.True(stats.AsObject().ContainsKey(key), key);
            }

            Assert.Equal("Mosswart", stats["kills"]!["by_creature"]![0]!["name"]!.GetValue<string>());
            Assert.Null(stats["deaths"]);

            var html = (await Send(port, $"GET / HTTP/1.1\r\nHost: 127.0.0.1:{port}\r\n\r\n")).Body;
            Assert.Contains("id=\"packsummary\"", html, StringComparison.Ordinal);
            Assert.Contains("id=\"heavy\"", html, StringComparison.Ordinal);
            Assert.Contains("id=\"chestfilter\"", html, StringComparison.Ordinal);
            Assert.Contains("id=\"currentstats\"", html, StringComparison.Ordinal);
            Assert.Contains("id=\"tabstats\"", html, StringComparison.Ordinal);
            Assert.Contains("id=\"tabwren\" aria-controls=\"wrenview\"", html, StringComparison.Ordinal);
            Assert.Contains("id=\"wrenview\"", html, StringComparison.Ordinal);
            Assert.Contains("id=\"wrenfind\"", html, StringComparison.Ordinal);
            Assert.Contains("/api/stats", html, StringComparison.Ordinal);
        }

        var logged = File.ReadAllLines(Directory.GetFiles(Path.Combine(_dir, "run", "mcp-calls")).Single())
            .Select(l => JsonNode.Parse(JsonNode.Parse(l)!["request"]!.GetValue<string>())!)
            .Where(r => r["name"]!.GetValue<string>() == "career")
            .ToList();
        Assert.Equal(2, logged.Count);
        Assert.All(logged, r => Assert.Equal("gear-page", r["via"]!.GetValue<string>()));
    }

    [Fact]
    public async Task Over_a_run_folder_with_no_armour_sheet_the_state_says_why_and_carries_the_equipped_sheet_and_the_pins()
    {
        using var run = new RunFolder(Path.Combine(_dir, "run"));
        var api = new GearApi(new McpTools(run, null, new Redactor(), McpRole.Owner).All, null);
        var state = await api.StateAsync(CancellationToken.None);

        // The fixture's desk writes no armour sheet and cannot be probed, so the sheet tool's own refusal is what the page shows.
        Assert.StartsWith("offline", state["armour"]!["missing"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal("Cap", state["equipped"]!["equipped"]![0]!["name"]!.GetValue<string>());
        Assert.Equal("0x80000001", state["policy"]!["pins"]![0]!["guid"]!.GetValue<string>());
        Assert.Equal("Test Mage", state["character"]!["name"]!.GetValue<string>());
        Assert.NotNull(state["offline"]);
        Assert.NotNull(state["storage"]!["items"]);
        Assert.Equal(24, state["slots"]!.AsArray().Count);
    }

    [Fact]
    public async Task Saved_stats_keep_the_current_run_separate_from_the_career_and_report_unknown_load_as_unknown()
    {
        var folder = Path.Combine(_dir, "run");
        File.WriteAllText(Path.Combine(folder, "status.json"), """
            {"v":1,"at_utc":"2020-01-01T00:00:00Z","character":{"name":"Qwinnie","guid":"0x50000A12"},
             "level":81,"orders":false,"burden":12345,"capacity":15000,"free_slots":0,"pyreals":135,
             "xp":{"level_share":0.75,"to_next":3412,"unassigned":400},"vitals":{"health":[101,202]},
             "run_tally":{"xp_gained":456,"kills":3,"deaths":0,"trips":2,"last_kill":"not needed by the page"}}
            """);
        File.WriteAllText(Path.Combine(folder, "sheets", "armour.json"), """
            {"section":"armour","worn":[],"carried":[{"name":"Plate","guid":"0x80000002","burden":800},
             {"name":"Old cloak","guid":"0x80000003"}]}
            """);
        using var run = new RunFolder(folder);
        var api = new GearApi(new McpTools(run, null, new Redactor(), McpRole.Owner).All, null);
        var state = await api.StateAsync(CancellationToken.None);
        Assert.NotNull(state["offline"]);
        Assert.False(state["orders"]!.GetValue<bool>());
        Assert.Equal(81, state["level"]!.GetValue<int>());
        Assert.Equal(12345, state["burden"]!.GetValue<int>());
        Assert.Equal(15000, state["capacity"]!.GetValue<int>());
        Assert.Equal(0, state["free_slots"]!.GetValue<int>());
        Assert.Equal(135, state["pyreals"]!.GetValue<int>());
        Assert.Equal(0.75, state["xp"]!["level_share"]!.GetValue<double>());
        Assert.Equal(101, state["vitals"]!["health"]![0]!.GetValue<int>());
        Assert.Equal(456, state["run_tally"]!["xp_gained"]!.GetValue<int>());
        Assert.Null(state["run_tally"]!["last_kill"]);
        Assert.Equal(800, state["armour"]!["carried"]![0]!["burden"]!.GetValue<int>());
        Assert.Null(state["armour"]!["carried"]![1]!["burden"]);
    }

    [Fact]
    public async Task Over_a_run_folder_an_order_reaches_the_tool_and_the_wait_reads_the_desks_report()
    {
        using var run = new RunFolder(Path.Combine(_dir, "run"));
        var api = new GearApi(new McpTools(run, null, new Redactor(), McpRole.Owner).All, null);

        // Offline, the tool's own writer refuses: the page shows the tool's answer, not one of its own.
        var (status, answer) = await api.PostAsync("/api/unpin", """{"guid":"0x80000001"}"""u8.ToArray(), CancellationToken.None);
        Assert.Equal(200, status);
        Assert.StartsWith("desk-stale", answer["refused"]!.GetValue<string>(), StringComparison.Ordinal);

        var id = run.NextId().Id;
        Directory.CreateDirectory(Path.Combine(_dir, "run", "outbox"));
        File.WriteAllText(Path.Combine(_dir, "run", "outbox", id + ".json"), $$"""{"v":1,"id":"{{id}}","kind":"policy","state":"done","name":"done:stored"}""");
        var (_, waited) = await api.WaitAsync(id, CancellationToken.None);
        Assert.True(waited["answer"]!["matched"]!.GetValue<bool>());
        Assert.Equal("done", waited["answer"]!["items"]![0]!["state"]!.GetValue<string>());
    }

    // ---- the listener ----

    [Fact]
    public async Task The_page_listens_on_127_0_0_1_and_serves_its_token_refuses_a_stranger_and_outlives_a_bad_request()
    {
        using var run = new RunFolder(Path.Combine(_dir, "run"));
        var note = new StringWriter();
        var checkout = Path.Combine(_dir, "checkout");
        await using var page = GearPage.Start(0, new McpTools(run, null, new Redactor(), McpRole.Owner).All, null, note, checkout, Path.Combine(_dir, "no-dats"));
        Assert.NotNull(page);
        Assert.Equal(IPAddress.Loopback, page!.Endpoint.Address);
        var port = page.Endpoint.Port;
        var host = $"Host: 127.0.0.1:{port}\r\n";

        var (status, headers, body) = await Send(port, "GET / HTTP/1.1\r\n" + host + "\r\n");
        Assert.Equal(200, status);
        Assert.Contains("placeholder figure", body, StringComparison.Ordinal);
        var token = System.Text.RegularExpressions.Regex.Match(body, "name=\"gear-token\" content=\"([0-9a-f]{64})\"").Groups[1].Value;
        Assert.Equal(64, token.Length);
        Assert.Contains("default-src 'none'", headers["content-security-policy"], StringComparison.Ordinal);
        Assert.Equal("close", headers["connection"]);
        Assert.DoesNotContain("http://", body.Replace("http://127.0.0.1", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.DoesNotContain("https://", body, StringComparison.Ordinal);

        Assert.Equal(403, (await Send(port, "GET /api/state HTTP/1.1\r\nHost: rebound.example\r\n\r\n")).Status);
        Assert.Equal(400, (await Send(port, "GARBAGE\r\n\r\n")).Status);
        Assert.Equal(403, (await Send(port, "POST /api/unpin HTTP/1.1\r\n" + host + "Content-Length: 2\r\n\r\n{}")).Status);

        var order = "{\"guid\":\"0x80000001\"}";
        var posted = await Send(port, $"POST /api/unpin HTTP/1.1\r\n{host}X-Gear-Token: {token}\r\nContent-Length: {order.Length}\r\n\r\n{order}");
        Assert.Equal(200, posted.Status);
        Assert.StartsWith("desk-stale", JsonNode.Parse(posted.Body)!["refused"]!.GetValue<string>(), StringComparison.Ordinal);

        var state = await Send(port, "GET /api/state HTTP/1.1\r\n" + host + "\r\n");
        Assert.Equal(200, state.Status);
        Assert.Equal("Test Mage", JsonNode.Parse(state.Body)!["character"]!["name"]!.GetValue<string>());

        // No dats here: the icon is the plain placeholder, said once.
        var first = await SendBytes(port, "GET /icon/0x06001234?u=0&o=0x06000000&t=2&e=0 HTTP/1.1\r\n" + host + "\r\n");
        var second = await SendBytes(port, "GET /icon/0x06001235 HTTP/1.1\r\n" + host + "\r\n");
        Assert.Equal(PngWriter.Signature.ToArray(), first[..8]);
        Assert.Equal(first, second);
        Assert.Equal(1, note.ToString().Split('\n').Count(l => l.Contains("found no dats", StringComparison.Ordinal)));
        Assert.Equal(400, (await Send(port, "GET /icon/zz HTTP/1.1\r\n" + host + "\r\n")).Status);
        Assert.DoesNotContain(token, note.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_bad_settings_file_stops_the_page_by_name()
    {
        var checkout = Path.Combine(_dir, "checkout");
        Directory.CreateDirectory(Path.Combine(checkout, "server", "runtime"));
        File.WriteAllText(Path.Combine(checkout, "server", "runtime", GearPageConfig.FileName), """{"tailnet_host":"box"}""");
        var note = new StringWriter();
        Assert.Null(GearPage.Start(0, [], null, note, checkout));
        Assert.Contains("bad-gear-config", note.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_explicit_backend_supplies_the_access_settings_across_checkouts()
    {
        var checkout = Path.Combine(_dir, "client");
        var runtime = Directory.CreateDirectory(Path.Combine(_dir, "backend", "server", "runtime")).FullName;
        var config = Path.Combine(runtime, GearPageConfig.FileName);
        File.WriteAllText(config, """{"tailnet_host":"gear.example.ts.net","allowed_login":"owner@example.org"}""");
        using var run = new RunFolder(Path.Combine(_dir, "run"));
        var note = new StringWriter();
        await using var page = GearPage.Start(0, new McpTools(run, null, new Redactor(), McpRole.Owner).All, null, note,
            checkout, Path.Combine(_dir, "no-dats"), serverRuntime: runtime);
        Assert.NotNull(page);
        Assert.Equal(IPAddress.Loopback, page.Endpoint.Address);
        Assert.Contains("through tailscale serve", note.ToString(), StringComparison.Ordinal);

        File.WriteAllText(config, """{"tailnet_host":"gear.example.ts.net"}""");
        Assert.Null(GearPage.Start(0, [], null, note, checkout, serverRuntime: runtime));
        Assert.Contains("bad-gear-config", note.ToString(), StringComparison.Ordinal);
        Assert.Null(GearPage.Start(0, [], null, note, checkout, serverRuntime: "relative"));
        Assert.Contains("LIFESTONE_SERVER_RUNTIME", note.ToString(), StringComparison.Ordinal);
    }

    // ---- the PNG encoder ----

    [Fact]
    public void A_png_decodes_back_to_its_pixels()
    {
        var pixels = new byte[5 * 3 * 4];
        for (var i = 0; i < pixels.Length; i++)
        {
            pixels[i] = (byte)(i * 37);
        }

        var png = PngWriter.Encode(5, 3, pixels);
        Assert.Equal(PngWriter.Signature.ToArray(), png[..8]);
        var chunks = new List<(string Type, byte[] Data)>();
        for (var at = 8; at < png.Length;)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(at));
            var typed = png.AsSpan(at + 4, 4 + length);
            Assert.Equal(PngWriter.Crc32(typed), BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(at + 8 + length)));
            chunks.Add((Encoding.ASCII.GetString(typed[..4]), typed[4..].ToArray()));
            at += 12 + length;
        }

        Assert.Equal(["IHDR", "IDAT", "IEND"], chunks.Select(c => c.Type));
        Assert.Equal(new byte[] { 0, 0, 0, 5, 0, 0, 0, 3, 8, 6, 0, 0, 0 }, chunks[0].Data);
        using var unpacked = new MemoryStream();
        using (var zlib = new ZLibStream(new MemoryStream(chunks[1].Data), CompressionMode.Decompress))
        {
            zlib.CopyTo(unpacked);
        }

        var rows = unpacked.ToArray();
        Assert.Equal(3 * (1 + (5 * 4)), rows.Length);
        for (var y = 0; y < 3; y++)
        {
            Assert.Equal(0, rows[y * 21]); // filter None
            Assert.Equal(pixels.AsSpan(y * 20, 20).ToArray(), rows.AsSpan((y * 21) + 1, 20).ToArray());
        }

        Assert.Equal(0xAE426082u, PngWriter.Crc32("IEND"u8)); // the CRC every PNG's IEND chunk carries
    }

    [RequiresDatsFact]
    public void With_the_dats_an_icon_is_the_games_own_picture_and_is_kept_on_disk()
    {
        // A picture the dats surely hold: the type background the composer itself draws for a weapon (enum group 0x10000004, entry 1).
        uint did;
        using (var dats = DatSet.Open())
        {
            Assert.True(dats.EnumMaps.TryResolve(new EnumGroup(0x10000004), 1, out did));
        }

        var cache = Path.Combine(_dir, "icons");
        using var icons = new GearIcons(cache, TextWriter.Null);
        var png = icons.Png(new UiItemIcon(did, 0, 0, 1, 0));
        Assert.True(icons.HasDats);
        Assert.NotEqual(icons.Placeholder, png);
        Assert.Equal(new byte[] { 0, 0, 0, 32, 0, 0, 0, 32 }, png[16..24]); // IHDR: 32 by 32
        Assert.Equal(png, File.ReadAllBytes(Assert.Single(Directory.GetFiles(cache, "*.png"))));
        Assert.Equal(png, new GearIcons(cache, TextWriter.Null, Path.Combine(_dir, "no-dats")).Png(new UiItemIcon(did, 0, 0, 1, 0))); // read back from the cache
    }

    // ---- the options ----

    [Fact]
    public void The_web_options_parse_and_need_the_owner_and_a_port()
    {
        Assert.Null(McpOptions.TryParse(["--mcp-runs-root=cache/avatar", "--mcp-role=owner", "--mcp-web=8787", "--mcp-web-only"], out var options));
        Assert.Equal(8787, options!.WebPort);
        Assert.True(options.WebOnly);
        Assert.Null(McpOptions.TryParse(["--mcp-run-dir=r"], out options));
        Assert.Null(options!.WebPort);
        Assert.False(options.WebOnly);

        Assert.StartsWith("web-needs-owner", McpOptions.TryParse(["--mcp-run-dir=r", "--mcp-web=8787"], out _), StringComparison.Ordinal);
        Assert.StartsWith("web-needs-owner", McpOptions.TryParse(["--mcp-run-dir=r", "--mcp-role=director", "--mcp-web=8787"], out _), StringComparison.Ordinal);
        Assert.StartsWith("web-only-needs-port", McpOptions.TryParse(["--mcp-run-dir=r", "--mcp-role=owner", "--mcp-web-only"], out _), StringComparison.Ordinal);
        foreach (var bad in new[] { "0", "65536", "x", "", "-1", "+80" })
        {
            Assert.StartsWith("bad-port", McpOptions.TryParse(["--mcp-run-dir=r", "--mcp-role=owner", "--mcp-web=" + bad], out _), StringComparison.Ordinal);
        }

        var names = OptionCatalog.Mcp().Options.Select(o => o.Name).ToList();
        Assert.Contains("--mcp-web", names);
        Assert.Contains("--mcp-web-only", names);
    }

    private static Task<PageRead> Read(string raw) => PageRequestReader.ReadAsync(new MemoryStream(Encoding.Latin1.GetBytes(raw)), CancellationToken.None);

    // Tools that record each call as (name, arguments) and answer an empty object.
    private static List<ToolSpec> Recording(List<(string Tool, string Args)> seen)
    {
        var gate = new Lock();
        return [.. new[] { "sheet", "status", "storage", "wait", "instruct", "policy", "storage_order", "career", "doll_render" }.Select(name => new ToolSpec(name, name, [], false, (args, _) =>
        {
            lock (gate)
            {
                seen.Add((name, args.ToJsonString()));
            }

            return Task.FromResult(new ToolAnswer(new JsonObject()));
        }))];
    }

    private static async Task<byte[]> SendBytes(int port, string raw)
    {
        var (_, _, _, body) = await Exchange(port, raw);
        return body;
    }

    private static async Task<(int Status, Dictionary<string, string> Headers, string Body)> Send(int port, string raw)
    {
        var (status, headers, _, body) = await Exchange(port, raw);
        return (status, headers, Encoding.UTF8.GetString(body));
    }

    // One request over a real connection to 127.0.0.1; the server closes it after its answer.
    private static async Task<(int Status, Dictionary<string, string> Headers, string Head, byte[] Body)> Exchange(int port, string raw)
    {
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, port, cancel.Token);
        var stream = client.GetStream();
        await stream.WriteAsync(Encoding.Latin1.GetBytes(raw), cancel.Token);
        using var all = new MemoryStream();
        await stream.CopyToAsync(all, cancel.Token);
        var bytes = all.ToArray();
        var end = bytes.AsSpan().IndexOf("\r\n\r\n"u8);
        var head = Encoding.ASCII.GetString(bytes, 0, end);
        var lines = head.Split("\r\n");
        var headers = lines.Skip(1).Select(l => l.Split(':', 2)).ToDictionary(p => p[0].ToLowerInvariant(), p => p[1].Trim());
        return (int.Parse(lines[0].Split(' ')[1], System.Globalization.CultureInfo.InvariantCulture), headers, head, bytes[(end + 4)..]);
    }
}
