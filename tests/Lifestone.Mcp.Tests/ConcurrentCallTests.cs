using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Mcp.Run;
using Lifestone.Mcp.Tools;

namespace Lifestone.Mcp.Tests;

/// <summary>
/// The server answers calls at once (JsonRpcServer runs each request on its own task), so the digest, events and log tools share
/// one reader of each growing file. Many calls at once against files still being written never throw, never count a line twice
/// and never number a line wrongly. Hand-made run folder only.
/// </summary>
public sealed class ConcurrentCallTests : IDisposable
{
    private const int Lines = 5000;
    private const int Readers = 6;
    private static readonly DateTimeOffset Start = new(2026, 11, 21, 10, 0, 0, TimeSpan.Zero);

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "lifestone-mcp-concurrent-" + Guid.NewGuid().ToString("N"));
    private readonly string _log;
    private readonly RunFolder _run;
    private readonly McpTools _tools;

    public ConcurrentCallTests()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, SteerSpool.StatusFile), """{"v":1,"seq":1,"character":{"name":"Test Mage","guid":"0x50000A12"},"level":24}""");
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
    public async Task Many_digest_events_and_log_calls_at_once_against_growing_files_stay_consistent()
    {
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var announced = 0; // lines that may be visible: raised before each batch is written, so a reader never sees more
        var done = false;
        File.WriteAllText(_run.EventsPath, string.Empty);
        File.WriteAllText(_log, string.Empty);

        var writer = Task.Run(
            () =>
            {
                using var events = new FileStream(_run.EventsPath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                using var log = new FileStream(_log, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                for (var n = 0; n < Lines;)
                {
                    var batch = Math.Min(1 + (n % 7), Lines - n);
                    Volatile.Write(ref announced, n + batch);
                    var e = new StringBuilder();
                    var l = new StringBuilder();
                    for (var i = n; i < n + batch; i++)
                    {
                        e.Append(CultureInfo.InvariantCulture, $$"""{"seq":{{i + 1}},"kind":"state","text":"event {{i + 1}}"}""").Append('\n');
                        l.Append(Start.AddMilliseconds(i).UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture)).Append(CultureInfo.InvariantCulture, $" INFO  [autopilot] line n={i}\n");
                    }

                    events.Write(Encoding.UTF8.GetBytes(e.ToString()));
                    events.Flush();
                    log.Write(Encoding.UTF8.GetBytes(l.ToString()));
                    log.Flush();
                    n += batch;
                    Thread.SpinWait(500);
                }

                Volatile.Write(ref done, true);
            },
            cancel.Token);

        var readers = Enumerable.Range(0, Readers).Select(r => Task.Run(
            async () =>
            {
                var seen = 0; // the last event seq this reader has read, in order
                var logNext = 0;
                var digestLines = 0;
                while (true)
                {
                    var finished = Volatile.Read(ref done);

                    var digest = await Call("digest");
                    Assert.Null(digest.Refusal);
                    var lines = EventsCursorLine(digest.Body!.GetValue<string>());
                    Assert.InRange(lines, digestLines, Volatile.Read(ref announced));
                    digestLines = lines;

                    var events = (JsonObject)(await Call("events", new JsonObject { ["cursor"] = $"g1:{seen}", ["limit"] = 200 })).Body!;
                    Assert.False(events["new_generation"]!.GetValue<bool>());
                    foreach (var e in events["events"]!.AsArray())
                    {
                        Assert.Equal(seen + 1, e!["seq"]!.GetValue<int>());
                        seen++;
                    }

                    Assert.Equal($"g1:{seen}", events["cursor"]!.GetValue<string>());
                    Assert.InRange(seen, 0, Volatile.Read(ref announced));

                    var log = (JsonObject)(await Call("log", new JsonObject { ["mode"] = "read", ["from_line"] = logNext, ["count"] = 200 })).Body!;
                    Assert.Equal(1, log["generation"]!.GetValue<int>());
                    foreach (var line in log["lines"]!.AsArray())
                    {
                        var number = line!["line"]!.GetValue<int>();
                        Assert.Equal(logNext, number);
                        Assert.EndsWith(" n=" + number.ToString(CultureInfo.InvariantCulture), line["text"]!.GetValue<string>(), StringComparison.Ordinal);
                        logNext++;
                    }

                    if (r % 2 == 0)
                    {
                        Assert.Null((await Call("log", new JsonObject { ["mode"] = "search", ["text"] = "n=1", ["limit"] = 5 })).Refusal);
                        Assert.Null((await Call("log", new JsonObject { ["mode"] = "read", ["from_utc"] = Start.AddMilliseconds(seen).ToString("O", CultureInfo.InvariantCulture), ["count"] = 1 })).Refusal);
                    }

                    if (finished && seen == Lines && logNext == Lines)
                    {
                        return;
                    }

                    // Once the writer is done every line is whole, so a call that brings nothing new while lines are left is stuck.
                    Assert.False(finished && events["events"]!.AsArray().Count == 0 && seen < Lines, $"reader {r} stopped at event {seen} of {Lines}");
                    Assert.False(finished && log["lines"]!.AsArray().Count == 0 && logNext < Lines, $"reader {r} stopped at log line {logNext} of {Lines}");
                    cancel.Token.ThrowIfCancellationRequested();
                }
            },
            cancel.Token)).ToList();

        await writer;
        await Task.WhenAll(readers);

        // After the storm, one reader from the start sees every event once, in order, and the digest counts every line.
        var all = new List<int>();
        for (var cursor = "g1:0"; ;)
        {
            var page = (JsonObject)(await Call("events", new JsonObject { ["cursor"] = cursor, ["limit"] = 200 })).Body!;
            all.AddRange(page["events"]!.AsArray().Select(e => e!["seq"]!.GetValue<int>()));
            cursor = page["cursor"]!.GetValue<string>();
            if (!page["more"]!.GetValue<bool>())
            {
                break;
            }
        }

        Assert.Equal(Enumerable.Range(1, Lines), all);
        Assert.Equal(Lines, EventsCursorLine((await Call("digest")).Body!.GetValue<string>()));
        Assert.Equal(Lines, ((JsonObject)(await Call("log", new JsonObject { ["mode"] = "read", ["count"] = 1 })).Body!)["lines_total"]!.GetValue<int>());
    }

    // The line number in the digest's "cursors events=g<generation>:<line>" field.
    private static int EventsCursorLine(string digest)
    {
        var line = digest.Split('\n').Single(l => l.StartsWith("cursors ", StringComparison.Ordinal));
        var field = line.Split(' ').Single(f => f.StartsWith("events=g1:", StringComparison.Ordinal));
        return int.Parse(field["events=g1:".Length..], CultureInfo.InvariantCulture);
    }

    private Task<ToolAnswer> Call(string name, JsonObject? args = null) => _tools.All.Single(t => t.Name == name).Run(args ?? [], CancellationToken.None);
}
