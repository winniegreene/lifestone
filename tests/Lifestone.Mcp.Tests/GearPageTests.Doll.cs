using System.Text;
using System.Text.Json.Nodes;
using Lifestone.Data.Dat;
using Lifestone.Data.Tests;
using Lifestone.Mcp.Run;
using Lifestone.Mcp.Tools;
using Lifestone.Mcp.Web;

namespace Lifestone.Mcp.Tests;

/// <summary>
/// The gear page's doll view (docs/gear-page.md, "The doll"): each doll endpoint's tool call and its refusals, the picture's once-a-minute rule, and the
/// endpoints over a fixture run folder with hand-written doll and examine sheets, through the guard and a real connection. No test draws from the dats
/// but the one marked for them.
/// </summary>
public sealed partial class GearPageTests
{
    private const string DollSheet = """
        {"section":"doll","panel":{"w":300,"h":400,"background":"0x06001000"},"figure":{"x":60,"y":40,"w":180,"h":300},"gear":"g2",
         "slots":[{"slot":"head","x":130,"y":10,"w":32,"h":32,"background":"0x06001001","guid":"0x80000001","name":"Cap","icon":{"id":100663296,"underlay":0,"overlay":0,"type":2,"effects":0}},
                  {"slot":"neck","x":10,"y":10,"w":32,"h":32,"background":null,"guid":null,"name":null,"icon":null}]}
        """;

    private const string ExamineSheet = """
        {"section":"examine","guid":"0x80000001","name":"Cap","appraised":true,"appraised_utc":"2020-01-01T00:00:00Z","icon":{"id":100663296},
         "window":{"w":300,"h":360,"background":"0x06002000","title":"Cap"},"lines":[{"text":"Value: 20","color":null},{"text":"Armor Level: 10","color":"#ffffff"}]}
        """;

    [Fact]
    public async Task The_doll_and_examine_endpoints_call_the_sheet_tool_with_these_arguments()
    {
        var seen = new List<(string Tool, string Args)>();
        var api = new GearApi(Recording(seen), null);
        var doll = await api.DollAsync(CancellationToken.None);
        Assert.NotNull(doll["sheet"]);
        Assert.Null(doll["picture"]);
        Assert.Equal(200, (await api.ExamineAsync("0x80000001", false, CancellationToken.None)).Status);
        Assert.Equal(200, (await api.ExaminePostAsync("""{"guid":"0x80000001","appraise":true}"""u8.ToArray(), CancellationToken.None)).Status);
        Assert.Equal(
            [("sheet", """{"section":"doll"}"""), ("sheet", """{"section":"examine","guid":"0x80000001"}"""), ("sheet", """{"section":"examine","guid":"0x80000001","appraise":true}""")],
            seen);
    }

    [Theory]
    [InlineData("""{"guid":"0x80000001"}""")]
    [InlineData("""{"guid":"0x80000001","appraise":false}""")]
    [InlineData("""{"guid":"80000001","appraise":true}""")]
    [InlineData("""{"guid":"0x80000001","appraise":true,"why":"x"}""")]
    [InlineData("""[1]""")]
    [InlineData("""not json""")]
    public async Task A_bad_examine_is_refused_before_any_tool_is_called(string body)
    {
        var seen = new List<(string Tool, string Args)>();
        var (status, answer) = await new GearApi(Recording(seen), null).ExaminePostAsync(Encoding.UTF8.GetBytes(body), CancellationToken.None);
        Assert.Equal(400, status);
        Assert.StartsWith("bad-request:", answer["refused"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal(400, (await new GearApi(Recording(seen), null).ExamineAsync("../x", false, CancellationToken.None)).Status);
        Assert.Empty(seen);
    }

    [Fact]
    public async Task A_picture_is_asked_for_at_most_once_a_minute_and_a_drawn_ones_report_is_the_dolls_picture()
    {
        var seen = new List<(string Tool, string Args)>();
        var drawn = new ToolSpec("doll_render", "doll_render", [], false, (args, _) =>
        {
            seen.Add(("doll_render", args.ToJsonString()));
            return Task.FromResult(new ToolAnswer(JsonNode.Parse("""{"id":"mcp-1-1","state":"done","name":"drawn","detail":"","evidence":{"file":"shots/doll-combat.png","stance":"combat","width":400,"height":600,"utc":"2026-11-26T10:00:00Z","gear":"g2","main_thread_ms":12}}""")));
        });
        var sheet = new ToolSpec("sheet", "sheet", [], true, (_, _) => Task.FromResult(new ToolAnswer(new JsonObject())));
        var clock = new TestClock(new DateTimeOffset(2026, 11, 26, 10, 0, 0, TimeSpan.Zero));
        var api = new GearApi([drawn, sheet], null, clock);

        Assert.Equal(400, (await api.DollRenderAsync("""{"stance":"sitting"}"""u8.ToArray(), CancellationToken.None)).Status);
        Assert.Equal(400, (await api.DollRenderAsync("""{"why":"x"}"""u8.ToArray(), CancellationToken.None)).Status);
        var (status, answer) = await api.DollRenderAsync("{}"u8.ToArray(), CancellationToken.None);
        Assert.Equal(200, status);
        Assert.True(answer["ok"]!.GetValue<bool>());
        Assert.Equal("doll_render", Assert.Single(seen).Tool);
        Assert.True(JsonNode.DeepEquals(new JsonObject { ["why"] = GearApi.Why }, JsonNode.Parse(seen[0].Args)), seen[0].Args);
        var picture = (await api.DollAsync(CancellationToken.None))["picture"]!;
        Assert.Equal(("g2", "shots/doll-combat.png"), (picture["gear"]!.GetValue<string>(), picture["file"]!.GetValue<string>()));
        Assert.Null(picture["main_thread_ms"]);

        clock.Advance(GearApi.DollRenderEvery - TimeSpan.FromSeconds(1));
        var (_, soon) = await api.DollRenderAsync("""{"stance":"combat"}"""u8.ToArray(), CancellationToken.None);
        Assert.StartsWith("too-soon:", soon["refused"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Single(seen);

        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.True((await api.DollRenderAsync("""{"stance":"combat"}"""u8.ToArray(), CancellationToken.None)).Body["ok"]!.GetValue<bool>());
        Assert.True(JsonNode.DeepEquals(new JsonObject { ["why"] = GearApi.Why, ["stance"] = "combat" }, JsonNode.Parse(seen[1].Args)), seen[1].Args);
    }

    [Fact]
    public async Task A_render_that_ends_after_its_call_answered_is_read_from_the_outbox_and_a_new_process_finds_the_last_picture_there()
    {
        var runDir = Path.Combine(_dir, "run");
        var outbox = Path.Combine(runDir, "outbox");
        Directory.CreateDirectory(outbox);
        const string Id = "mcp-1000-7";
        var sent = new ToolSpec("doll_render", "doll_render", [], false, (_, _) => Task.FromResult(new ToolAnswer(new JsonObject { ["id"] = Id, ["state"] = McpTools.NotTakenState, ["name"] = McpTools.NotTakenName })));
        var sheet = new ToolSpec("sheet", "sheet", [], true, (_, _) => Task.FromResult(new ToolAnswer(new JsonObject())));
        var api = new GearApi([sent, sheet], null, null, () => runDir);

        Assert.True((await api.DollRenderAsync("{}"u8.ToArray(), CancellationToken.None)).Body["ok"]!.GetValue<bool>());
        Assert.Null((await api.DollAsync(CancellationToken.None))["picture"]);

        // The desk's report comes later: the next doll read takes the picture's facts from it.
        File.WriteAllText(Path.Combine(outbox, Id + ".json"), $$$"""{"v":1,"id":"{{{Id}}}","kind":"doll_render","state":"done","name":"doll:combat","evidence":{"file":"shots/doll-combat.png","stance":"combat","width":400,"height":600,"utc":"2026-11-26T10:00:00Z","gear":"g7"}}""");
        Assert.Equal("g7", (await api.DollAsync(CancellationToken.None))["picture"]!["gear"]!.GetValue<string>());

        // A new process has seen no render: it reads the run's newest drawn picture from the outbox, and a refused one is no picture.
        File.WriteAllText(Path.Combine(outbox, "mcp-1001-7.json"), """{"v":1,"id":"mcp-1001-7","kind":"doll_render","state":"refused","name":"too-soon"}""");
        var fresh = new GearApi([sheet], null, null, () => runDir);
        Assert.Equal("g7", (await fresh.DollAsync(CancellationToken.None))["picture"]!["gear"]!.GetValue<string>());
        Assert.Null((await new GearApi([sheet], null, null, () => Path.Combine(_dir, "elsewhere")).DollAsync(CancellationToken.None))["picture"]);
    }

    [Theory]
    [InlineData("0x06001234.png", true, 0x06001234u)]
    [InlineData("0x06ABCDEF.png", true, 0x06ABCDEFu)]
    [InlineData("0X06abcdef.png", true, 0x06ABCDEFu)]
    [InlineData("0x05001234.png", false, 0u)]
    [InlineData("0x0600123.png", false, 0u)]
    [InlineData("0x060012345.png", false, 0u)]
    [InlineData("0x0600123G.png", false, 0u)]
    [InlineData("0x06001234.jpg", false, 0u)]
    [InlineData("0x06001234", false, 0u)]
    [InlineData("0x06+01234.png", false, 0u)]
    public void A_ui_picture_id_is_0x06_and_six_hex_digits(string name, bool ok, uint did)
    {
        Assert.Equal(ok, GearIcons.TryParseUi(name, out var read));
        Assert.Equal(did, read);
    }

    [Fact]
    public async Task Over_the_listener_the_doll_endpoints_pass_the_guard_and_answer_the_fixture_sheets_the_picture_and_the_ui_pictures()
    {
        var runDir = Path.Combine(_dir, "run");
        File.WriteAllText(Path.Combine(runDir, "sheets", "doll.json"), DollSheet);
        File.WriteAllText(Path.Combine(runDir, "sheets", "examine.json"), ExamineSheet);
        using var run = new RunFolder(runDir);
        var note = new StringWriter();
        await using var page = GearPage.Start(0, new McpTools(run, null, new Redactor(), McpRole.Owner).All, null, note, Path.Combine(_dir, "checkout"), Path.Combine(_dir, "no-dats"), () => runDir);
        var port = page!.Endpoint.Port;
        var host = $"Host: 127.0.0.1:{port}\r\n";
        var token = System.Text.RegularExpressions.Regex.Match((await Send(port, "GET / HTTP/1.1\r\n" + host + "\r\n")).Body, "name=\"gear-token\" content=\"([0-9a-f]{64})\"").Groups[1].Value;

        foreach (var path in new[] { "/api/doll", "/api/examine?guid=0x80000001", "/doll.png", "/ui/0x06001000.png" })
        {
            Assert.Equal(403, (await Send(port, $"GET {path} HTTP/1.1\r\nHost: rebound.example\r\n\r\n")).Status);
        }

        foreach (var path in new[] { "/api/examine", "/api/doll-render" })
        {
            Assert.Equal(403, (await Send(port, $"POST {path} HTTP/1.1\r\n{host}Content-Length: 2\r\n\r\n{{}}")).Status);
            Assert.Equal(403, (await Send(port, $"POST {path} HTTP/1.1\r\n{host}X-Gear-Token: wrong\r\nContent-Length: 2\r\n\r\n{{}}")).Status);
        }

        // Offline, the sheet tool answers the saved copies.
        var doll = JsonNode.Parse((await Send(port, "GET /api/doll HTTP/1.1\r\n" + host + "\r\n")).Body)!;
        Assert.Equal("g2", doll["sheet"]!["gear"]!.GetValue<string>());
        Assert.Equal("Cap", doll["sheet"]!["slots"]![0]!["name"]!.GetValue<string>());
        Assert.NotNull(doll["sheet"]!["offline"]);
        Assert.Null(doll["picture"]);

        var looked = JsonNode.Parse((await Send(port, "GET /api/examine?guid=0x80000001 HTTP/1.1\r\n" + host + "\r\n")).Body)!;
        Assert.True(looked["ok"]!.GetValue<bool>());
        Assert.Equal("#ffffff", looked["answer"]!["lines"]![1]!["color"]!.GetValue<string>());
        var other = JsonNode.Parse((await Send(port, "GET /api/examine?guid=0x80000002 HTTP/1.1\r\n" + host + "\r\n")).Body)!;
        Assert.False(other["ok"]!.GetValue<bool>());
        Assert.Contains("another piece", other["refused"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal(400, (await Send(port, "GET /api/examine HTTP/1.1\r\n" + host + "\r\n")).Status);

        var examine = """{"guid":"0x80000001","appraise":true}""";
        var appraised = await Send(port, $"POST /api/examine HTTP/1.1\r\n{host}X-Gear-Token: {token}\r\nContent-Length: {examine.Length}\r\n\r\n{examine}");
        Assert.Equal(200, appraised.Status);
        Assert.True(JsonNode.Parse(appraised.Body)!["ok"]!.GetValue<bool>());

        var render = await Send(port, $"POST /api/doll-render HTTP/1.1\r\n{host}X-Gear-Token: {token}\r\nContent-Length: 2\r\n\r\n{{}}");
        Assert.Equal(200, render.Status);
        Assert.StartsWith("desk-stale", JsonNode.Parse(render.Body)!["refused"]!.GetValue<string>(), StringComparison.Ordinal);

        // The picture: none yet, then the run folder's bytes as written, never kept; a file that is not a PNG is not served.
        var absent = await Send(port, "GET /doll.png HTTP/1.1\r\n" + host + "\r\n");
        Assert.Equal(404, absent.Status);
        Assert.StartsWith("no picture of her yet", absent.Body, StringComparison.Ordinal);
        Directory.CreateDirectory(Path.Combine(runDir, "shots"));
        var png = PngWriter.Encode(2, 3, new byte[2 * 3 * 4]);
        File.WriteAllBytes(Path.Combine(runDir, GearSite.DollPicture), png);
        var (status, headers, _, body) = await Exchange(port, "GET /doll.png?v=1 HTTP/1.1\r\n" + host + "\r\n");
        Assert.Equal(200, status);
        Assert.Equal("image/png", headers["content-type"]);
        Assert.Equal("no-store", headers["cache-control"]);
        Assert.Equal(png, body);
        File.WriteAllText(Path.Combine(runDir, GearSite.DollPicture), "not a picture");
        Assert.Equal(404, (await Send(port, "GET /doll.png HTTP/1.1\r\n" + host + "\r\n")).Status);

        // No dats here: a UI picture is the icons' placeholder; a bad id is refused.
        var ui = await SendBytes(port, "GET /ui/0x06001000.png HTTP/1.1\r\n" + host + "\r\n");
        Assert.Equal(PngWriter.Signature.ToArray(), ui[..8]);
        Assert.Equal(await SendBytes(port, "GET /icon/0x06001234 HTTP/1.1\r\n" + host + "\r\n"), ui);
        foreach (var bad in new[] { "/ui/0x05001000.png", "/ui/0x06001000", "/ui/zz.png", "/ui/" })
        {
            Assert.Equal(400, (await Send(port, $"GET {bad} HTTP/1.1\r\n{host}\r\n")).Status);
        }

        var html = (await Send(port, "GET / HTTP/1.1\r\n" + host + "\r\n")).Body;
        foreach (var needed in new[] { "id=\"dollpanel\"", "id=\"inspect\"", "/api/doll-render", "Inspect it", "Armour pieces", "backgrounds" })
        {
            Assert.Contains(needed, html, StringComparison.Ordinal);
        }

        Assert.DoesNotContain(".innerHTML", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task With_no_run_the_picture_is_a_plain_404()
    {
        using var run = new RunFolder(Path.Combine(_dir, "run"));
        await using var page = GearPage.Start(0, new McpTools(run, null, new Redactor(), McpRole.Owner).All, null, new StringWriter(), Path.Combine(_dir, "checkout"), Path.Combine(_dir, "no-dats"));
        var port = page!.Endpoint.Port;
        var answer = await Send(port, $"GET /doll.png HTTP/1.1\r\nHost: 127.0.0.1:{port}\r\n\r\n");
        Assert.Equal(404, answer.Status);
        Assert.StartsWith("no picture of her yet", answer.Body, StringComparison.Ordinal);
    }

    [RequiresDatsFact]
    public void With_the_dats_a_ui_picture_is_the_games_own_and_is_kept_on_disk_and_an_unknown_one_is_none()
    {
        // A picture the dats surely hold: the type background the icon composer draws for a weapon (enum group 0x10000004, entry 1).
        uint did;
        using (var dats = DatSet.Open())
        {
            Assert.True(dats.EnumMaps.TryResolve(new EnumGroup(0x10000004), 1, out did));
        }

        var cache = Path.Combine(_dir, "ui");
        using var icons = new GearIcons(null, TextWriter.Null, null, cache);
        var png = icons.UiPng(did);
        Assert.NotNull(png);
        Assert.NotEqual(icons.Placeholder, png);
        Assert.Equal(png, File.ReadAllBytes(Assert.Single(Directory.GetFiles(cache, "*.png"))));
        Assert.Null(icons.UiPng(0x06FFFFFF));

        // A cache that cannot be written is said once, and the picture is still served.
        var blocked = Path.Combine(_dir, "blocked");
        File.WriteAllText(blocked, "a file where the cache folder would be");
        var note = new StringWriter();
        using var unwritable = new GearIcons(null, note, null, blocked);
        Assert.Equal(png, unwritable.UiPng(did));
        Assert.Equal(png, unwritable.UiPng(did));
        Assert.Single(note.ToString().Split('\n'), l =>l.Contains("cannot write its picture cache", StringComparison.Ordinal));
    }
}
