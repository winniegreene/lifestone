using System.Text.Json.Nodes;
using Lifestone.Mcp.Rpc;
using Lifestone.Mcp.Tools;

namespace Lifestone.Mcp.Tests;

/// <summary>The call log: every request read and every answer written, one cleaned JSON line each, notifications with no answer.</summary>
public sealed class CallLogTests
{
    private static readonly JsonObject NoArgs = new() { ["type"] = "object", ["properties"] = new JsonObject() };

    [Fact]
    public async Task Every_call_and_its_answer_is_one_cleaned_line_and_a_notification_has_none()
    {
        ToolSpec[] tools =
        [
            new("echo", "echoes", NoArgs, true, (a, _) => Task.FromResult(new ToolAnswer(a.DeepClone()))),
            new("boom", "throws", NoArgs, true, (_, _) => throw new InvalidOperationException(@"broke at C:\Private\file.cs")),
        ];
        var log = new StringWriter();
        using var calls = new CallLog(log, new Redactor());
        var server = new JsonRpcServer(tools, new StringWriter(), new Redactor(), "1.0", "test instructions", calls);

        await server.AnswerAsync("""{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"echo","arguments":{"a":1}}}""", CancellationToken.None);
        await server.AnswerAsync("""{"jsonrpc":"2.0","method":"notifications/initialized"}""", CancellationToken.None);
        await server.AnswerAsync("""{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"boom"}}""", CancellationToken.None);

        var lines = log.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => JsonNode.Parse(l)!).ToList();
        Assert.Equal(3, lines.Count);
        Assert.Contains("\"name\":\"echo\"", lines[0]["request"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal("""{"a":1}""", JsonNode.Parse(lines[0]["response"]!.GetValue<string>())!["result"]!["content"]![0]!["text"]!.GetValue<string>());
        Assert.True(lines[0]["ms"]!.GetValue<double>() >= 0);
        Assert.NotNull(lines[0]["at"]);
        Assert.Null(lines[1]["response"]);
        Assert.DoesNotContain(@"C:\Private", lines[2]["response"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public void Open_writes_one_file_a_process_under_the_run_folder()
    {
        var run = Directory.CreateTempSubdirectory("lifestone-calllog-").FullName;
        try
        {
            using (var calls = CallLog.Open(run, new Redactor()))
            {
                calls.Record("{}", null, 0);
            }

            var file = Assert.Single(Directory.GetFiles(Path.Combine(run, "mcp-calls"), "*.ndjson"));
            Assert.EndsWith($"-{Environment.ProcessId}.ndjson", file, StringComparison.Ordinal);
            Assert.Single(File.ReadAllLines(file));
        }
        finally
        {
            Directory.Delete(run, recursive: true);
        }
    }
}
