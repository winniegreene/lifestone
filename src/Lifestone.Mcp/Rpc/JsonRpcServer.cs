using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lifestone.Mcp.Tools;

namespace Lifestone.Mcp.Rpc;

/// <summary>
/// The Model Context Protocol over stdio, hand-written (docs/instructions.md section 7; no package): newline-delimited
/// JSON-RPC 2.0. It handles <c>initialize</c>, <c>ping</c>, <c>tools/list</c>, <c>tools/call</c> and the
/// <c>notifications/initialized</c> and <c>notifications/cancelled</c> notifications. Each request runs on its own task, so a
/// tool that waits on the desk never holds up a <c>ping</c>. Answers go out whole, one a line, under one lock. A tool that
/// throws answers an error result and the server keeps running.
/// </summary>
public sealed class JsonRpcServer
{
    /// <summary>The protocol version this server speaks when the client asks for one it does not know.</summary>
    public const string ProtocolVersion = "2025-06-18";

    private static readonly string[] KnownVersions = ["2025-06-18", "2025-03-26", "2024-11-05"];

    private readonly IReadOnlyDictionary<string, ToolSpec> _tools;
    private readonly IReadOnlyList<ToolSpec> _order;
    private readonly TextWriter _output;
    private readonly Redactor _redact;
    private readonly string _version;
    private readonly string _instructions;
    private readonly SemaphoreSlim _write = new(1, 1);
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _running = new(StringComparer.Ordinal);
    private readonly CallLog? _calls;

    /// <summary>Creates a server.</summary>
    /// <param name="tools">The tools, in the order they are listed.</param>
    /// <param name="output">Where answers are written (stdout).</param>
    /// <param name="redact">Cleans error text.</param>
    /// <param name="version">The server's version for <c>serverInfo</c>.</param>
    /// <param name="instructions">Text for the client's model, sent at <c>initialize</c>.</param>
    /// <param name="calls">Where every request and answer is recorded, or null.</param>
    public JsonRpcServer(IReadOnlyList<ToolSpec> tools, TextWriter output, Redactor redact, string version, string instructions, CallLog? calls = null)
    {
        _calls = calls;
        ArgumentNullException.ThrowIfNull(tools);
        _order = tools;
        _tools = tools.ToDictionary(t => t.Name, StringComparer.Ordinal);
        _output = output ?? throw new ArgumentNullException(nameof(output));
        _redact = redact ?? throw new ArgumentNullException(nameof(redact));
        _version = version;
        _instructions = instructions;
    }

    /// <summary>Reads requests until the input ends, then waits for the answers still running.</summary>
    /// <param name="input">Where requests are read (stdin).</param>
    /// <param name="cancel">Ends the loop.</param>
    public async Task RunAsync(TextReader input, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(input);
        var pending = new List<Task>();
        while (!cancel.IsCancellationRequested && await input.ReadLineAsync(cancel).ConfigureAwait(false) is { } line)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            pending.Add(Task.Run(() => AnswerAsync(line, cancel), CancellationToken.None));
            pending.RemoveAll(t => t.IsCompleted);
        }

        await Task.WhenAll(pending).ConfigureAwait(false);
    }

    /// <summary>Handles one line and writes its answer, if it has one.</summary>
    /// <param name="line">The request.</param>
    /// <param name="cancel">Cancels the work.</param>
    internal async Task AnswerAsync(string line, CancellationToken cancel)
    {
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        var answer = await HandleAsync(line, cancel).ConfigureAwait(false);
        var text = answer?.ToJsonString();
        _calls?.Record(line, text, System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        if (text is null)
        {
            return;
        }

        await _write.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        try
        {
            await _output.WriteLineAsync(text).ConfigureAwait(false);
            await _output.FlushAsync(CancellationToken.None).ConfigureAwait(false);
        }
        finally
        {
            _write.Release();
        }
    }

    /// <summary>The answer to one line, or null for a notification.</summary>
    /// <param name="line">The request.</param>
    /// <param name="cancel">Cancels the work.</param>
    internal async Task<JsonObject?> HandleAsync(string line, CancellationToken cancel)
    {
        JsonObject? request;
        try
        {
            request = JsonNode.Parse(line) as JsonObject;
        }
        catch (JsonException)
        {
            return Error(null, -32700, "parse error: not JSON");
        }

        if (request is null || request["jsonrpc"]?.GetValue<string>() != "2.0" || request["method"] is not JsonValue methodValue || !methodValue.TryGetValue<string>(out var method))
        {
            return Error(request?["id"]?.DeepClone(), -32600, "invalid request: a JSON-RPC 2.0 object with a method is needed");
        }

        var id = request["id"]?.DeepClone();
        var parameters = request["params"] as JsonObject ?? [];
        if (id is null)
        {
            if (method == "notifications/cancelled" && parameters["requestId"] is { } cancelled && _running.TryGetValue(cancelled.ToJsonString(), out var source))
            {
                await source.CancelAsync().ConfigureAwait(false);
            }

            return null; // notifications are never answered
        }

        try
        {
            return method switch
            {
                "initialize" => Result(id, Initialize(parameters)),
                "ping" => Result(id, []),
                "tools/list" => Result(id, new JsonObject { ["tools"] = new JsonArray([.. _order.Select(Describe)]) }),
                "tools/call" => await CallAsync(id, parameters, cancel).ConfigureAwait(false),
                _ => Error(id, -32601, "method not found: " + method),
            };
        }
        catch (Exception e) when (e is not OperationCanceledException || !cancel.IsCancellationRequested)
        {
            return Result(id, ToolResult("error: " + e.GetType().Name + ": " + _redact.Clean(e.Message), isError: true));
        }
    }

    private JsonObject Initialize(JsonObject parameters)
    {
        var asked = parameters["protocolVersion"] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
        return new JsonObject
        {
            ["protocolVersion"] = asked is not null && KnownVersions.Contains(asked) ? asked : ProtocolVersion,
            ["capabilities"] = new JsonObject { ["tools"] = new JsonObject { ["listChanged"] = false } },
            ["serverInfo"] = new JsonObject { ["name"] = "lifestone", ["version"] = _version },
            ["instructions"] = _instructions,
        };
    }

    private async Task<JsonObject> CallAsync(JsonNode id, JsonObject parameters, CancellationToken cancel)
    {
        var name = parameters["name"] is JsonValue n && n.TryGetValue<string>(out var s) ? s : null;
        if (name is null || !_tools.TryGetValue(name, out var tool))
        {
            return Error(id, -32602, "unknown tool: " + (name ?? "(none)"));
        }

        var args = parameters["arguments"] as JsonObject ?? [];
        using var source = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        var key = id.ToJsonString();
        _running[key] = source;
        try
        {
            var answer = await tool.Run(args, source.Token).ConfigureAwait(false);
            return Result(id, answer.Refusal is { } refused
                ? ToolResult("refused:" + _redact.Clean(refused), isError: true)
                : ToolResult(answer.Body is JsonValue value && value.TryGetValue<string>(out var text) ? text : answer.Body?.ToJsonString() ?? "null", isError: false));
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested && !cancel.IsCancellationRequested)
        {
            return Result(id, ToolResult("cancelled: the client cancelled this call", isError: true));
        }
        finally
        {
            _running.TryRemove(key, out _);
        }
    }

    private static JsonNode Describe(ToolSpec tool) => new JsonObject
    {
        ["name"] = tool.Name,
        ["description"] = tool.Description,
        ["inputSchema"] = tool.InputSchema.DeepClone(),
        ["annotations"] = new JsonObject { ["readOnlyHint"] = tool.ReadOnly, ["openWorldHint"] = false },
    };

    private static JsonObject ToolResult(string text, bool isError) => new()
    {
        ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }),
        ["isError"] = isError,
    };

    private static JsonObject Result(JsonNode id, JsonObject result) => new() { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result };

    private static JsonObject Error(JsonNode? id, int code, string message) => new() { ["jsonrpc"] = "2.0", ["id"] = id, ["error"] = new JsonObject { ["code"] = code, ["message"] = message } };
}
