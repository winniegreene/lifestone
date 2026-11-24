using System.Text.Json.Nodes;
using Lifestone.Mcp.Rpc;
using Lifestone.Mcp.Tools;

namespace Lifestone.Mcp.Tests;

/// <summary>The hand-written protocol (docs/instructions.md section 7): the MCP handshake, errors by code, notifications unanswered, a slow tool never blocking a ping, a throwing tool never ending the server.</summary>
public sealed class JsonRpcServerTests
{
    private static readonly JsonObject NoArgs = new() { ["type"] = "object", ["properties"] = new JsonObject() };

    private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly JsonRpcServer _server;
    private readonly StringWriter _out = new();

    public JsonRpcServerTests()
    {
        ToolSpec[] tools =
        [
            new("echo", "echoes", NoArgs, true, (a, _) => Task.FromResult(new ToolAnswer(a.DeepClone()))),
            new("slow", "waits", NoArgs, true, async (_, c) =>
            {
                await _release.Task.WaitAsync(c);
                return new ToolAnswer(JsonValue.Create("released"));
            }),
            new("boom", "throws", NoArgs, true, (_, _) => throw new InvalidOperationException(@"broke at C:\Private\file.cs")),
            new("refuse", "refuses", NoArgs, true, (_, _) => Task.FromResult(ToolAnswer.Refused("no-log: none"))),
        ];
        _server = new JsonRpcServer(tools, _out, new Redactor(), "1.0", "test instructions");
    }

    [Fact]
    public async Task Initialize_answers_the_version_asked_when_known_and_lists_tools()
    {
        var init = await Handle("""{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-03-26"}}""");
        Assert.Equal("2025-03-26", init!["result"]!["protocolVersion"]!.GetValue<string>());
        Assert.NotNull(init["result"]!["capabilities"]!["tools"]);
        var odd = await Handle("""{"jsonrpc":"2.0","id":2,"method":"initialize","params":{"protocolVersion":"1999-01-01"}}""");
        Assert.Equal(JsonRpcServer.ProtocolVersion, odd!["result"]!["protocolVersion"]!.GetValue<string>());

        var list = await Handle("""{"jsonrpc":"2.0","id":3,"method":"tools/list"}""");
        Assert.Equal(["echo", "slow", "boom", "refuse"], list!["result"]!["tools"]!.AsArray().Select(t => t!["name"]!.GetValue<string>()));
    }

    [Theory]
    [InlineData("not json", -32700)]
    [InlineData("""{"id":1,"method":"ping"}""", -32600)]
    [InlineData("""{"jsonrpc":"2.0","id":1,"method":"nope"}""", -32601)]
    [InlineData("""{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"missing"}}""", -32602)]
    public async Task Errors_carry_their_codes(string line, int code) => Assert.Equal(code, (await Handle(line))!["error"]!["code"]!.GetValue<int>());

    [Fact]
    public async Task Notifications_are_never_answered() => Assert.Null(await Handle("""{"jsonrpc":"2.0","method":"notifications/initialized"}"""));

    [Fact]
    public async Task A_tool_answers_text_and_a_refusal_is_an_error_result()
    {
        var echo = await Handle("""{"jsonrpc":"2.0","id":5,"method":"tools/call","params":{"name":"echo","arguments":{"a":1}}}""");
        Assert.False(echo!["result"]!["isError"]!.GetValue<bool>());
        Assert.Equal("""{"a":1}""", echo["result"]!["content"]![0]!["text"]!.GetValue<string>());

        var refused = await Handle("""{"jsonrpc":"2.0","id":6,"method":"tools/call","params":{"name":"refuse"}}""");
        Assert.True(refused!["result"]!["isError"]!.GetValue<bool>());
        Assert.Equal("refused:no-log: none", refused["result"]!["content"]![0]!["text"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_throwing_tool_answers_a_cleaned_error_and_the_server_goes_on()
    {
        var boom = await Handle("""{"jsonrpc":"2.0","id":7,"method":"tools/call","params":{"name":"boom"}}""");
        Assert.True(boom!["result"]!["isError"]!.GetValue<bool>());
        Assert.Equal("error: InvalidOperationException: broke at [path]", boom["result"]!["content"]![0]!["text"]!.GetValue<string>());
        Assert.NotNull((await Handle("""{"jsonrpc":"2.0","id":8,"method":"ping"}"""))!["result"]);
    }

    [Fact]
    public async Task A_slow_tool_does_not_hold_up_a_ping_and_a_cancel_ends_it()
    {
        var slow = _server.HandleAsync("""{"jsonrpc":"2.0","id":"s1","method":"tools/call","params":{"name":"slow"}}""", CancellationToken.None);
        var ping = await _server.HandleAsync("""{"jsonrpc":"2.0","id":9,"method":"ping"}""", CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.NotNull(ping!["result"]);
        Assert.False(slow.IsCompleted);

        await _server.HandleAsync("""{"jsonrpc":"2.0","method":"notifications/cancelled","params":{"requestId":"s1"}}""", CancellationToken.None);
        var answer = await slow.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.StartsWith("cancelled", answer!["result"]!["content"]![0]!["text"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_loop_writes_one_answer_a_line()
    {
        using var input = new StringReader("""{"jsonrpc":"2.0","id":1,"method":"ping"}""" + "\n\n" + """{"jsonrpc":"2.0","method":"notifications/initialized"}""" + "\n" + """{"jsonrpc":"2.0","id":2,"method":"ping"}""" + "\n");
        await _server.RunAsync(input, CancellationToken.None);
        var lines = _out.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, lines.Length);
        Assert.All(lines, l => Assert.NotNull(JsonNode.Parse(l)!["result"]));
    }

    private Task<JsonObject?> Handle(string line) => _server.HandleAsync(line, CancellationToken.None);
}
