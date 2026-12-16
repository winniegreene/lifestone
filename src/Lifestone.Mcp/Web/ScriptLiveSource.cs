using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace Lifestone.Mcp.Web;

/// <summary>
/// The live view's capture (docs/gear-page.md, "The live view"): <c>tools/live-view.ps1</c>, which finds her game window with
/// <c>tools/WindowCapture.psm1</c> and has ffmpeg encode it as fragmented H.264, started with a loopback port to connect to. This class listens on
/// that port, 127.0.0.1 only, and passes on what arrives; it ends the script's whole process tree when the capture stops.
/// </summary>
public sealed class ScriptLiveSource : ILiveSource
{
    /// <summary>How long the script has to connect: its start, finding her window and the encoder's start.</summary>
    public static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(30);

    private const int TailLines = 12;

    private readonly string _script;
    private readonly string _match;
    private readonly string _shell;

    /// <summary>Creates the source.</summary>
    /// <param name="script">The script, <c>tools/live-view.ps1</c>.</param>
    /// <param name="match">The text her game's command line holds, which names her window.</param>
    /// <param name="shell">The PowerShell to run it with; null: <c>pwsh</c>.</param>
    public ScriptLiveSource(string script, string match, string? shell = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(script);
        ArgumentException.ThrowIfNullOrWhiteSpace(match);
        _script = script;
        _match = match;
        _shell = shell ?? "pwsh";
    }

    /// <inheritdoc/>
    public async Task RunAsync(Func<ReadOnlyMemory<byte>, ValueTask> sink, CancellationToken stop)
    {
        ArgumentNullException.ThrowIfNull(sink);
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var tail = new Queue<string>();
        Process? process = null;
        try
        {
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var info = new ProcessStartInfo(_shell)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            foreach (var argument in new[] { "-NoProfile", "-File", _script, "-Port", port.ToString(CultureInfo.InvariantCulture), "-Match", _match })
            {
                info.ArgumentList.Add(argument);
            }

            process = Process.Start(info) ?? throw new InvalidOperationException("the capture script could not be started");
            void Note(object? sender, DataReceivedEventArgs e)
            {
                if (string.IsNullOrWhiteSpace(e.Data))
                {
                    return;
                }

                lock (tail)
                {
                    tail.Enqueue(e.Data.Trim());
                    while (tail.Count > TailLines)
                    {
                        tail.Dequeue();
                    }
                }
            }

            process.OutputDataReceived += Note;
            process.ErrorDataReceived += Note;
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            using var connecting = CancellationTokenSource.CreateLinkedTokenSource(stop);
            connecting.CancelAfter(ConnectTimeout);
            var accepted = listener.AcceptTcpClientAsync(connecting.Token).AsTask();
            var exited = process.WaitForExitAsync(stop);
            try
            {
                var first = await Task.WhenAny(accepted, exited).ConfigureAwait(false);
                stop.ThrowIfCancellationRequested();
                if (first == exited && !accepted.IsCompleted)
                {
                    throw new InvalidOperationException("the capture script ended before it connected" + Said(tail));
                }

                using var client = await accepted.ConfigureAwait(false);
                var stream = client.GetStream();
                var buffer = new byte[64 * 1024];
                int read;
                while ((read = await stream.ReadAsync(buffer, stop).ConfigureAwait(false)) > 0)
                {
                    await sink(buffer.AsMemory(0, read)).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (!stop.IsCancellationRequested)
            {
                throw new InvalidOperationException("the capture script did not connect within " + ConnectTimeout.TotalSeconds + " s" + Said(tail));
            }

            stop.ThrowIfCancellationRequested();
            await Task.WhenAny(exited, Task.Delay(TimeSpan.FromSeconds(2), CancellationToken.None)).ConfigureAwait(false);
            throw new InvalidOperationException("the capture of her game ended" + Said(tail));
        }
        finally
        {
            listener.Stop();
            if (process is { HasExited: false })
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException)
                {
                    // It ended between the check and the kill.
                }
            }

            process?.Dispose();
        }
    }

    private static string Said(Queue<string> tail)
    {
        lock (tail)
        {
            return tail.Count == 0 ? string.Empty : ": " + string.Join(" ", tail);
        }
    }
}
