using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using Lifestone.Client.Options;
using Lifestone.Mcp.Rpc;
using Lifestone.Mcp.Run;
using Lifestone.Mcp.Tools;
using Lifestone.Mcp.Web;

namespace Lifestone.Mcp.Tests;

// The live view's routes over a real connection (docs/gear-page.md, "The live view"), the streaming answer and the options.
public sealed partial class GearPageTests
{
    // A capture that sends the init segment at once and a fragment every 50 ms until it is stopped.
    private sealed class TickingSource : ILiveSource
    {
        public async Task RunAsync(Func<ReadOnlyMemory<byte>, ValueTask> sink, CancellationToken stop)
        {
            await sink(Mp4Boxes.Init());
            for (byte n = 1; ; n++)
            {
                await Task.Delay(50, stop);
                await sink(Mp4Boxes.Fragment(n));
            }
        }
    }

    private static string TokenOf(string html) => System.Text.RegularExpressions.Regex.Match(html, "name=\"gear-token\" content=\"([0-9a-f]+)\"").Groups[1].Value;

    [Fact]
    public async Task The_live_view_is_offered_only_when_the_server_has_one_asks_for_the_pages_token_and_streams_the_init_segment_then_fragments_with_the_codec_in_a_header()
    {
        using var run = new RunFolder(Path.Combine(_dir, "run"));
        var tools = new McpTools(run, null, new Redactor(), McpRole.Owner).All;

        await using (var without = GearPage.Start(0, tools, null, new StringWriter(), Path.Combine(_dir, "checkout"), Path.Combine(_dir, "no-dats")))
        {
            var port = without!.Endpoint.Port;
            Assert.False(JsonNode.Parse((await Send(port, $"GET /api/live HTTP/1.1\r\nHost: 127.0.0.1:{port}\r\n\r\n")).Body)!["available"]!.GetValue<bool>());
            var none = await Send(port, $"GET /live.mp4 HTTP/1.1\r\nHost: 127.0.0.1:{port}\r\nX-Gear-Token: {TokenOf((await Send(port, $"GET / HTTP/1.1\r\nHost: 127.0.0.1:{port}\r\n\r\n")).Body)}\r\n\r\n");
            Assert.Equal(404, none.Status);
            Assert.Contains("--mcp-live-script", none.Body, StringComparison.Ordinal);
        }

        await using var page = GearPage.Start(0, tools, null, new StringWriter(), Path.Combine(_dir, "checkout"), Path.Combine(_dir, "no-dats"), live: new TickingSource());
        var live = page!.Endpoint.Port;
        var home = await Send(live, $"GET / HTTP/1.1\r\nHost: 127.0.0.1:{live}\r\n\r\n");
        Assert.Contains("media-src blob:", home.Headers["content-security-policy"], StringComparison.Ordinal); // the Media Source's object URL, and nothing from elsewhere
        Assert.True(JsonNode.Parse((await Send(live, $"GET /api/live HTTP/1.1\r\nHost: 127.0.0.1:{live}\r\n\r\n")).Body)!["available"]!.GetValue<bool>());
        Assert.Equal(403, (await Send(live, $"GET /live.mp4 HTTP/1.1\r\nHost: 127.0.0.1:{live}\r\n\r\n")).Status); // no token: a page of another site cannot start the capture
        Assert.Equal(403, (await Send(live, $"GET /live.mp4 HTTP/1.1\r\nHost: 127.0.0.1:{live}\r\nX-Gear-Token: wrong\r\n\r\n")).Status);

        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, live, cancel.Token);
        var stream = client.GetStream();
        await stream.WriteAsync(Encoding.Latin1.GetBytes($"GET /live.mp4 HTTP/1.1\r\nHost: 127.0.0.1:{live}\r\nX-Gear-Token: {TokenOf(home.Body)}\r\n\r\n"), cancel.Token);

        var received = new List<byte>();
        var wanted = Mp4Boxes.Init().Length + (3 * Mp4Boxes.Fragment(1).Length);
        var buffer = new byte[4096];
        while (HeadEnd(received) is var end && (end < 0 || received.Count - (end + 4) < wanted))
        {
            var read = await stream.ReadAsync(buffer, cancel.Token);
            Assert.True(read > 0, "the stream ended before three fragments came");
            received.AddRange(buffer.AsSpan(0, read).ToArray());
        }

        var head = Encoding.ASCII.GetString([.. received.Take(HeadEnd(received))]);
        Assert.StartsWith("HTTP/1.1 200 OK", head, StringComparison.Ordinal);
        Assert.Contains("Content-Type: video/mp4", head, StringComparison.Ordinal);
        Assert.Contains("X-Video-Codec: avc1.4D4028", head, StringComparison.Ordinal);
        Assert.Contains("Connection: close", head, StringComparison.Ordinal);
        Assert.DoesNotContain("Content-Length", head, StringComparison.Ordinal); // a body that ends when the connection does
        var body = received.Skip(HeadEnd(received) + 4).ToArray();
        Assert.Equal(Mp4Boxes.Init(), body[..Mp4Boxes.Init().Length]); // the init segment first, then whole fragments
        var fragment = Mp4Boxes.Fragment(1).Length;
        for (var n = 0; n < 3; n++)
        {
            var piece = body[(Mp4Boxes.Init().Length + (n * fragment))..(Mp4Boxes.Init().Length + ((n + 1) * fragment))];
            Assert.Equal("moof", Encoding.ASCII.GetString(piece, 4, 4));
        }
    }

    private static int HeadEnd(List<byte> received) => received.Count < 4 ? -1 : System.Runtime.InteropServices.CollectionsMarshal.AsSpan(received).IndexOf("\r\n\r\n"u8);

    private sealed class Released : IAsyncDisposable
    {
        public TaskCompletionSource Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ValueTask DisposeAsync()
        {
            Done.TrySetResult();
            return ValueTask.CompletedTask;
        }
    }

    [Fact]
    public async Task A_streamed_answer_has_no_time_limit_and_ends_with_its_owner_released_when_the_client_leaves()
    {
        var owner = new Released();
        var pumped = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var web = GearWeb.Start(0, (_, _) => Task.FromResult(PageResponse.Streaming("video/mp4", new PageStream(async (stream, cancel) =>
        {
            await stream.WriteAsync("first"u8.ToArray(), cancel);
            await stream.FlushAsync(cancel);
            pumped.TrySetResult(cancel);
            await Task.Delay(Timeout.Infinite, cancel);
        }, new Dictionary<string, string> { ["X-Video-Codec"] = "avc1.test" }, owner))), TextWriter.Null);

        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, web.Endpoint.Port);
        var stream = client.GetStream();
        await stream.WriteAsync(Encoding.Latin1.GetBytes("GET /live.mp4 HTTP/1.1\r\nHost: x\r\n\r\n"));
        var received = new List<byte>();
        var buffer = new byte[1024];
        using var reading = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!Encoding.Latin1.GetString([.. received]).EndsWith("first", StringComparison.Ordinal))
        {
            var read = await stream.ReadAsync(buffer, reading.Token);
            Assert.True(read > 0);
            received.AddRange(buffer.AsSpan(0, read).ToArray());
        }

        var token = await pumped.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.False(token.IsCancellationRequested);
        Assert.False(owner.Done.Task.IsCompleted); // still streaming

        client.Dispose(); // the client leaves
        await owner.Done.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(token.IsCancellationRequested); // the pump was told to stop
    }

    [Fact]
    public void The_live_options_go_together_and_need_the_page()
    {
        Assert.Null(McpOptions.TryParse(["--mcp-runs-root=r", "--mcp-role=owner", "--mcp-web=8787", "--mcp-live-script=tools/live-view.ps1", "--mcp-live-match=account=qwinnie"], out var options));
        Assert.Equal(("tools/live-view.ps1", "account=qwinnie"), (options!.LiveScript, options.LiveMatch));
        Assert.Null(McpOptions.TryParse(["--mcp-run-dir=r"], out options));
        Assert.Equal((null, null), (options!.LiveScript, options.LiveMatch));

        Assert.StartsWith("live-needs-both", McpOptions.TryParse(["--mcp-run-dir=r", "--mcp-role=owner", "--mcp-web=8787", "--mcp-live-script=s"], out _), StringComparison.Ordinal);
        Assert.StartsWith("live-needs-both", McpOptions.TryParse(["--mcp-run-dir=r", "--mcp-role=owner", "--mcp-web=8787", "--mcp-live-match=m"], out _), StringComparison.Ordinal);
        Assert.StartsWith("live-needs-port", McpOptions.TryParse(["--mcp-run-dir=r", "--mcp-live-script=s", "--mcp-live-match=m"], out _), StringComparison.Ordinal);

        var names = OptionCatalog.Mcp().Options.Select(o => o.Name).ToList();
        Assert.Contains("--mcp-live-script", names);
        Assert.Contains("--mcp-live-match", names);
    }

    [Fact]
    public async Task The_capture_script_connects_to_the_loopback_port_and_what_it_sends_is_passed_on_and_when_it_ends_or_never_connects_the_reason_is_its_own()
    {
        var scripts = Path.Combine(_dir, "scripts");
        Directory.CreateDirectory(scripts);
        var sends = Path.Combine(scripts, "sends.ps1");
        File.WriteAllText(sends, """
            param([int]$Port, [string]$Match)
            $c = [Net.Sockets.TcpClient]::new('127.0.0.1', $Port)
            $s = $c.GetStream()
            $b = [Text.Encoding]::ASCII.GetBytes("hello $Match")
            $s.Write($b, 0, $b.Length); $s.Flush(); $c.Close()
            [Console]::Error.WriteLine('the encoder said goodbye')
            """);
        var never = Path.Combine(scripts, "never.ps1");
        File.WriteAllText(never, """
            param([int]$Port, [string]$Match)
            [Console]::Error.WriteLine('live-view: no game window of her was found (is she running?)')
            exit 3
            """);
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(60));

        var got = new MemoryStream();
        var ended = await Assert.ThrowsAsync<InvalidOperationException>(() => new ScriptLiveSource(sends, "account=x").RunAsync(chunk =>
        {
            got.Write(chunk.Span);
            return ValueTask.CompletedTask;
        }, cancel.Token));
        Assert.Equal("hello account=x", Encoding.ASCII.GetString(got.ToArray()));
        Assert.StartsWith("the capture of her game ended", ended.Message, StringComparison.Ordinal);

        var silent = await Assert.ThrowsAsync<InvalidOperationException>(() => new ScriptLiveSource(never, "account=x").RunAsync(_ => ValueTask.CompletedTask, cancel.Token));
        Assert.Contains("ended before it connected", silent.Message, StringComparison.Ordinal);
        Assert.Contains("no game window of her was found", silent.Message, StringComparison.Ordinal);

        using var stopped = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
        var forever = Path.Combine(scripts, "forever.ps1");
        File.WriteAllText(forever, "param([int]$Port, [string]$Match)\nStart-Sleep -Seconds 120\n");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new ScriptLiveSource(forever, "account=x").RunAsync(_ => ValueTask.CompletedTask, stopped.Token));
    }
}
