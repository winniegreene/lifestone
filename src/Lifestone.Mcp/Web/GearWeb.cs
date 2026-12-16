using System.Net;
using System.Net.Sockets;

namespace Lifestone.Mcp.Web;

/// <summary>
/// The gear page's listener (docs/gear-page.md, "The server"): a <see cref="TcpListener"/> on 127.0.0.1 only, never a wider address and
/// never http.sys. One request a connection, read under a timeout, answered and closed; a bad request, a slow client or a handler that
/// throws ends only its own connection. Past <see cref="MaxConnections"/> at once a new connection is closed unanswered.
/// </summary>
public sealed class GearWeb : IAsyncDisposable
{
    /// <summary>Connections served at once at most.</summary>
    public const int MaxConnections = 16;

    /// <summary>How long a client has to send its whole request.</summary>
    public static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(10);

    /// <summary>How long one answer may take: a state reads up to three sheets, each a probe of up to 10 s, at once.</summary>
    public static readonly TimeSpan AnswerTimeout = TimeSpan.FromSeconds(45);

    private readonly TcpListener _listener;
    private readonly Func<PageRequest, CancellationToken, Task<PageResponse>> _answer;
    private readonly TextWriter _note;
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _slots = new(MaxConnections, MaxConnections);
    private readonly Task _loop;

    private GearWeb(TcpListener listener, Func<PageRequest, CancellationToken, Task<PageResponse>> answer, TextWriter note)
    {
        _listener = listener;
        _answer = answer;
        _note = note;
        _loop = Task.Run(AcceptAsync);
    }

    /// <summary>The address the page listens on: always 127.0.0.1.</summary>
    public IPEndPoint Endpoint => (IPEndPoint)_listener.LocalEndpoint;

    /// <summary>Connections served so far, answered or refused.</summary>
    public long Served => Interlocked.Read(ref _served);

    private long _served;

    /// <summary>Starts listening on 127.0.0.1.</summary>
    /// <param name="port">The port; 0 takes a free one (the tests').</param>
    /// <param name="answer">Answers one request.</param>
    /// <param name="note">Where a failed connection is said (the server's stderr).</param>
    public static GearWeb Start(int port, Func<PageRequest, CancellationToken, Task<PageResponse>> answer, TextWriter note)
    {
        ArgumentNullException.ThrowIfNull(answer);
        ArgumentNullException.ThrowIfNull(note);
        ArgumentOutOfRangeException.ThrowIfNegative(port);
        var listener = new TcpListener(IPAddress.Loopback, port);
        listener.Start();
        return new GearWeb(listener, answer, note);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync().ConfigureAwait(false);
        _listener.Stop();
        try
        {
            await _loop.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }

        _stop.Dispose();
    }

    private async Task AcceptAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(_stop.Token).ConfigureAwait(false);
            }
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException)
            {
                return;
            }
            catch (SocketException e)
            {
                await _note.WriteLineAsync("lifestone-mcp: the gear page could not take a connection (" + e.SocketErrorCode + ")").ConfigureAwait(false);
                continue;
            }

            if (!await _slots.WaitAsync(0).ConfigureAwait(false))
            {
                client.Dispose(); // too many at once: closed unanswered
                continue;
            }

            _ = Task.Run(() => ServeAsync(client));
        }
    }

    private static async Task WatchAsync(Stream stream, CancellationTokenSource writing)
    {
        try
        {
            var one = new byte[1];
            while (await stream.ReadAsync(one, writing.Token).ConfigureAwait(false) > 0)
            {
            }

            await writing.CancelAsync().ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
        {
            // The client is gone, or the stream ended first.
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        try
        {
            using (client)
            {
                client.NoDelay = true;
                var stream = client.GetStream();
                PageResponse response;
                using (var reading = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token))
                {
                    reading.CancelAfter(ReadTimeout);
                    PageRead read;
                    try
                    {
                        read = await PageRequestReader.ReadAsync(stream, reading.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (!_stop.IsCancellationRequested)
                    {
                        read = PageRead.Refused(408, "the request did not arrive within " + ReadTimeout.TotalSeconds + " s");
                    }

                    if (read.Request is not { } request)
                    {
                        response = PageResponse.Text(read.Status, "refused: " + read.Problem);
                    }
                    else
                    {
                        using var answering = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
                        answering.CancelAfter(AnswerTimeout);
                        try
                        {
                            response = await _answer(request, answering.Token).ConfigureAwait(false);
                        }
                        catch (OperationCanceledException) when (!_stop.IsCancellationRequested)
                        {
                            response = PageResponse.Text(503, "the answer took over " + AnswerTimeout.TotalSeconds + " s");
                        }
                        catch (Exception e) when (e is not OperationCanceledException)
                        {
                            await _note.WriteLineAsync("lifestone-mcp: the gear page's answer failed (" + e.GetType().Name + ")").ConfigureAwait(false);
                            response = PageResponse.Text(500, "error: " + e.GetType().Name);
                        }
                    }
                }

                using var writing = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
                if (response.Live is null)
                {
                    writing.CancelAfter(ReadTimeout);
                    await response.WriteAsync(stream, writing.Token).ConfigureAwait(false);
                }
                else
                {
                    // A stream has no time limit. A client sends nothing more after its request, so a read that ends is the client leaving.
                    var watching = WatchAsync(stream, writing);
                    try
                    {
                        await response.WriteAsync(stream, writing.Token).ConfigureAwait(false);
                    }
                    finally
                    {
                        await writing.CancelAsync().ConfigureAwait(false);
                        await watching.ConfigureAwait(false);
                    }
                }
            }
        }
        catch (Exception e) when (e is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
        {
            // The client went away or the server is stopping: only this connection ends.
        }
        finally
        {
            Interlocked.Increment(ref _served);
            _slots.Release();
        }
    }
}
