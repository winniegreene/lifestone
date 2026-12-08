using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Mcp.Run;
using Lifestone.Mcp.Tools;

namespace Lifestone.Mcp.Tests;

/// <summary>
/// The sheet tool's optional since and limit (docs/instructions.md section 6: the sheet order gains them): they reach the probe
/// order's args as numbers, only when given, and a bad value is refused before anything is written. The test plays the desk.
/// </summary>
public sealed class SheetToolTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "lifestone-mcp-sheet-" + Guid.NewGuid().ToString("N"));
    private readonly RunFolder _run;
    private readonly McpTools _tools;

    public SheetToolTests()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, SteerSpool.StatusFile), """{"v":1,"character":{"name":"Test Mage","guid":"0x50000A12"}}""");
        _run = new RunFolder(_dir);
        _tools = new McpTools(_run, null, new Redactor(), McpRole.Observer);
    }

    public void Dispose()
    {
        _run.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public async Task Since_and_limit_reach_the_orders_args_as_numbers_and_the_sheet_comes_back()
    {
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var call = Call(new JsonObject { ["section"] = "chat", ["since"] = 120, ["limit"] = 25 });

        var (args, id) = await TakeOrder(cancel.Token);
        Assert.Equal(["section", "since", "limit"], args.Select(p => p.Key));
        Assert.Equal(JsonValueKind.Number, args["since"]!.GetValueKind());
        Assert.Equal(JsonValueKind.Number, args["limit"]!.GetValueKind());
        Assert.Equal(120, args["since"]!.GetValue<long>());
        Assert.Equal(25, args["limit"]!.GetValue<int>());

        await Answer(id, "chat", """{"section":"chat","next":145,"gap":false,"lines":[]}""", cancel.Token);
        var answer = await call;
        Assert.Null(answer.Refusal);
        Assert.Equal(145, answer.Body!["next"]!.GetValue<int>());
    }

    [Fact]
    public async Task Without_since_and_limit_the_args_name_only_the_section()
    {
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var call = Call(new JsonObject { ["section"] = "skills" });

        var (args, id) = await TakeOrder(cancel.Token);
        Assert.Equal(["section"], args.Select(p => p.Key));

        await Answer(id, "skills", """{"section":"skills","skills":[]}""", cancel.Token);
        Assert.Null((await call).Refusal);
    }

    [Fact]
    public async Task The_examine_sections_guid_and_appraise_reach_the_order_as_given()
    {
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var call = Call(new JsonObject { ["section"] = "examine", ["guid"] = "0x80001234", ["appraise"] = true });

        var (args, id) = await TakeOrder(cancel.Token);
        Assert.Equal(["section", "guid", "appraise"], args.Select(p => p.Key));
        Assert.Equal("0x80001234", args["guid"]!.GetValue<string>());
        Assert.True(args["appraise"]!.GetValue<bool>());

        await Answer(id, "examine", """{"section":"examine","guid":"0x80001234","appraised":true,"lines":[]}""", cancel.Token);
        Assert.Null((await call).Refusal);
    }

    [Theory]
    [InlineData("""{"section":"armour","guid":"0x80001234"}""")]
    [InlineData("""{"section":"doll","appraise":true}""")]
    [InlineData("""{"section":"chat","since":-1}""")]
    [InlineData("""{"section":"chat","since":"12"}""")]
    [InlineData("""{"section":"chat","since":1.5}""")]
    [InlineData("""{"section":"chat","limit":0}""")]
    [InlineData("""{"section":"chat","limit":"all"}""")]
    public async Task A_since_or_limit_that_is_not_a_whole_number_in_range_is_refused_before_any_order(string json)
    {
        var answer = await Call(JsonNode.Parse(json)!.AsObject());
        Assert.StartsWith("bad-args", answer.Refusal, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(_dir, "inbox")));
    }

    [Fact]
    public void The_sheet_tool_offers_since_and_limit_as_integers()
    {
        var sheet = _tools.All.Single(t => t.Name == "sheet");
        Assert.Equal("integer", sheet.InputSchema["properties"]!["since"]!["type"]!.GetValue<string>());
        Assert.Equal("integer", sheet.InputSchema["properties"]!["limit"]!["type"]!.GetValue<string>());
        Assert.Contains("since", sheet.Description, StringComparison.Ordinal);
        Assert.Contains("limit", sheet.Description, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Two_calls_at_once_for_one_section_each_get_the_sheet_their_own_order_asked_for()
    {
        // The desk writes sheets/chat.json for each order. It answers every order it finds in one pass, as a real desk tick does, and
        // waits a little for a second order to arrive first; so two calls in flight at once would each read the last sheet written.
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var desk = PlayDesk(2, order => $$"""{"section":"chat","since":{{order["args"]!["since"]!.GetValue<long>()}},"lines":[]}""", cancel.Token);
        var first = Call(new JsonObject { ["section"] = "chat", ["since"] = 100 });
        var second = Call(new JsonObject { ["section"] = "chat", ["since"] = 200 });

        var answers = await Task.WhenAll(first, second);
        await desk;
        Assert.All(answers, a => Assert.Null(a.Refusal));
        Assert.Equal(100, answers[0].Body!["since"]!.GetValue<long>());
        Assert.Equal(200, answers[1].Body!["since"]!.GetValue<long>());
    }

    [Fact]
    public async Task A_sheet_is_redacted_on_its_decoded_strings_so_an_escaped_quote_hides_nothing_and_the_answer_stays_json()
    {
        // The desk's file escapes a quote inside a name and an apostrophe as '. Over the file's text, the hide list would miss both
        // names and the URL rule would eat the backslash of the escaped quote that follows it, breaking the JSON.
        var tools = new McpTools(_run, null, new Redactor(["Jo \"Bear\" Hidden", "O'Hidden"]), McpRole.Observer);
        var sheet = """{"section":"chat","next":3,"lines":[{"from":"Jo \"Bear\" Hidden","text":"see https://example.org/a\" and O'Hidden here","n":7,"data":true}]}""";
        var answer = await CallAnswered(tools, new JsonObject { ["section"] = "chat" }, sheet);

        Assert.Null(answer.Refusal);
        var body = answer.Body!.AsObject();
        Assert.Null(body["pages"]); // the sheet itself, not the text form a broken parse falls back to
        var line = body["lines"]![0]!;
        Assert.Equal("[hidden]", line["from"]!.GetValue<string>());
        Assert.Equal("see [url]\" and [hidden] here", line["text"]!.GetValue<string>());
        Assert.Equal(7, line["n"]!.GetValue<int>());
        Assert.True(line["data"]!.GetValue<bool>());
        var json = body.ToJsonString();
        Assert.NotNull(JsonNode.Parse(json));
        Assert.DoesNotContain("Bear", json, StringComparison.Ordinal);
        Assert.DoesNotContain("O'Hidden", json, StringComparison.Ordinal);
        Assert.DoesNotContain("O\\u0027Hidden", json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Pages_are_counted_on_the_redacted_text_when_redaction_shortens_it_below_one_page()
    {
        // About 61,000 characters as written, about 32,000 once each name is [hidden]: one page, so any page asked for is the sheet.
        var tools = new McpTools(_run, null, new Redactor(["Hidden Long Person"]), McpRole.Observer);
        var sheet = """{"section":"chat","lines":[""" + string.Join(',', Enumerable.Repeat("\"Hidden Long Person\"", 2900)) + "]}";
        Assert.True(sheet.Length > McpTools.SheetPageChars);

        foreach (var page in new[] { 2, 1 })
        {
            var answer = await CallAnswered(tools, new JsonObject { ["section"] = "chat", ["page"] = page }, sheet);
            Assert.Null(answer.Refusal);
            Assert.Null(answer.Body!["pages"]);
            Assert.Equal(2900, answer.Body!["lines"]!.AsArray().Count);
            Assert.All(answer.Body!["lines"]!.AsArray(), l => Assert.Equal("[hidden]", l!.GetValue<string>()));
        }
    }

    [Fact]
    public async Task Pages_are_counted_on_the_redacted_text_when_redaction_lengthens_it_past_one_page()
    {
        // About 54,000 characters as written, about 99,000 once each name is [hidden]: two pages of the cleaned text, which join whole.
        var tools = new McpTools(_run, null, new Redactor(["Abc"]), McpRole.Observer);
        var sheet = """{"section":"chat","lines":[""" + string.Join(',', Enumerable.Repeat("\"Abc\"", 9000)) + "]}";
        Assert.True(sheet.Length < McpTools.SheetPageChars);

        var text = new StringBuilder();
        for (var page = 1; page <= 3; page++)
        {
            var answer = await CallAnswered(tools, new JsonObject { ["section"] = "chat", ["page"] = page }, sheet);
            Assert.Null(answer.Refusal);
            Assert.Equal(2, answer.Body!["pages"]!.GetValue<int>());
            Assert.Equal(Math.Min(page, 2), answer.Body!["page"]!.GetValue<int>());
            var slice = answer.Body!["text"]!.GetValue<string>();
            Assert.InRange(slice.Length, 1, McpTools.SheetPageChars);
            if (page <= 2)
            {
                text.Append(slice);
            }
        }

        var whole = JsonNode.Parse(text.ToString())!;
        Assert.Equal(9000, whole["lines"]!.AsArray().Count);
        Assert.All(whole["lines"]!.AsArray(), l => Assert.Equal("[hidden]", l!.GetValue<string>()));
    }

    [Fact]
    public async Task A_caller_in_this_process_reads_a_long_sheet_whole_where_the_protocol_gets_pages()
    {
        var tools = new McpTools(_run, null, new Redactor(), McpRole.Observer);
        var sheet = """{"section":"chat","lines":[""" + string.Join(',', Enumerable.Repeat("\"a line\"", 9000)) + "]}";
        Assert.True(sheet.Length > McpTools.SheetPageChars);

        Assert.Equal(2, (await CallAnswered(tools, new JsonObject { ["section"] = "chat" }, sheet)).Body!["pages"]!.GetValue<int>());
        var whole = await CallAnswered(tools, new JsonObject { ["section"] = "chat" }, sheet, whole: true);
        Assert.Null(whole.Body!["pages"]);
        Assert.Equal(9000, whole.Body!["lines"]!.AsArray().Count);
    }

    private Task<ToolAnswer> Call(JsonObject args) => _tools.All.Single(t => t.Name == "sheet").Run(args, CancellationToken.None);

    // One sheet call through the given tools, with the desk playing its part: it answers the one order with this sheet text.
    private async Task<ToolAnswer> CallAnswered(McpTools tools, JsonObject args, string sheet, bool whole = false)
    {
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var spec = tools.All.Single(t => t.Name == "sheet");
        var call = (whole ? spec.Whole! : spec.Run)(args, cancel.Token);
        var (_, id) = await TakeOrder(cancel.Token);
        await Answer(id, "chat", sheet, cancel.Token);
        await DeskFiles.DeleteAsync(Directory.GetFiles(Path.Combine(_dir, "inbox"), "*.json").Single(), cancel.Token);
        return await call;
    }

    // Plays the desk for a number of orders: each pass takes every order in the inbox (in file order, after a short wait for more),
    // writes the sheet the order's args make and then its report, and removes the order from the inbox.
    private Task PlayDesk(int orders, Func<JsonObject, string> sheetFor, CancellationToken cancel) => Task.Run(
        async () =>
        {
            var inbox = Path.Combine(_dir, "inbox");
            var answered = 0;
            while (answered < orders)
            {
                var files = Directory.Exists(inbox) ? Directory.GetFiles(inbox, "*.json").Order(StringComparer.Ordinal).ToList() : [];
                if (files.Count == 0)
                {
                    await Task.Delay(20, cancel);
                    continue;
                }

                if (files.Count < orders - answered)
                {
                    await Task.Delay(300, cancel); // a second order sent at the same moment is in the inbox by now
                    files = [.. Directory.GetFiles(inbox, "*.json").Order(StringComparer.Ordinal)];
                }

                foreach (var file in files)
                {
                    var order = JsonNode.Parse(await DeskFiles.ReadAsync(file, cancel))!.AsObject();
                    await Answer(order["id"]!.GetValue<string>(), order["args"]!["section"]!.GetValue<string>(), sheetFor(order), cancel);
                    await DeskFiles.DeleteAsync(file, cancel);
                    answered++;
                }
            }
        },
        cancel);

    // Plays the desk's intake: waits for inbox/<seq>-<id>.json, checks the desk's own parser takes it, and returns its args and id.
    private async Task<(JsonObject Args, string Id)> TakeOrder(CancellationToken cancel)
    {
        var inbox = Path.Combine(_dir, "inbox");
        while (!(Directory.Exists(inbox) && Directory.GetFiles(inbox, "*.json").Length == 1))
        {
            await Task.Delay(20, cancel);
        }

        var bytes = await DeskFiles.ReadAsync(Directory.GetFiles(inbox, "*.json")[0], cancel);
        var parsed = SteerOrder.Parse(bytes);
        Assert.Null(parsed.Refusal);
        Assert.Equal(SteerKinds.Sheet, parsed.Order!.Kind);
        var order = JsonNode.Parse(bytes)!.AsObject();
        return (order["args"]!.AsObject(), parsed.Order.Id);
    }

    // Plays the desk's answer: the sheet file first, then the final report the probe waits for.
    private async Task Answer(string id, string section, string sheet, CancellationToken cancel)
    {
        Directory.CreateDirectory(Path.Combine(_dir, "sheets"));
        await File.WriteAllTextAsync(Path.Combine(_dir, "sheets", section + ".json"), sheet, new UTF8Encoding(false), cancel);
        Directory.CreateDirectory(Path.Combine(_dir, "outbox"));
        await File.WriteAllTextAsync(Path.Combine(_dir, "outbox", id + ".json"), $$"""{"v":1,"id":"{{id}}","kind":"sheet","state":"done","name":"sheet:{{section}}","detail":"sheets/{{section}}.json"}""", new UTF8Encoding(false), cancel);
    }
}
