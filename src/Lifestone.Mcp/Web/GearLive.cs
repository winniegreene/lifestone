using System.Threading.Channels;

namespace Lifestone.Mcp.Web;

/// <summary>Where the live view's video comes from: one capture of her game window, as a fragmented MP4 stream.</summary>
public interface ILiveSource
{
    /// <summary>Runs the capture, handing each read of the stream to <paramref name="sink"/>, until it ends.</summary>
    /// <param name="sink">Takes the bytes.</param>
    /// <param name="stop">Ends the capture; the call then ends with <see cref="OperationCanceledException"/>.</param>
    /// <exception cref="InvalidOperationException">The capture could not start or ended by itself; the message says why, in plain words.</exception>
    Task RunAsync(Func<ReadOnlyMemory<byte>, ValueTask> sink, CancellationToken stop);
}

/// <summary>What opening the live view gave: a viewer, or the status and the plain reason it did not.</summary>
/// <param name="Viewer">The viewer, or null.</param>
/// <param name="Status">The HTTP status of the refusal.</param>
/// <param name="Why">The reason.</param>
public sealed record LiveOpening(LiveViewer? Viewer, int Status, string Why);

/// <summary>One person watching: the init segment and codec, then the fragments as they come, until the capture ends or this viewer falls behind.</summary>
public sealed class LiveViewer : IAsyncDisposable
{
    private readonly GearLive _hub;
    private readonly Channel<byte[]> _fragments = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(GearLive.Backlog) { SingleReader = true, SingleWriter = false, FullMode = BoundedChannelFullMode.Wait });

    internal LiveViewer(GearLive hub)
    {
        _hub = hub;
    }

    /// <summary>The init segment: <c>ftyp</c> and <c>moov</c>.</summary>
    public byte[] Init { get; internal set; } = [];

    /// <summary>The codec string of the video, for the browser's Media Source.</summary>
    public string Codec { get; internal set; } = string.Empty;

    /// <summary>The fragments after the init segment, each starting at a keyframe; complete when the capture ends.</summary>
    public ChannelReader<byte[]> Fragments => _fragments.Reader;

    internal bool TryWrite(byte[] fragment) => _fragments.Writer.TryWrite(fragment);

    internal void Complete() => _fragments.Writer.TryComplete();

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
    {
        _hub.Close(this);
        return ValueTask.CompletedTask;
    }
}

/// <summary>
/// The live view's hub (docs/gear-page.md, "The live view"): one capture of her window shared by everyone watching. It starts with the first viewer,
/// stops <see cref="DefaultIdleGrace"/> after the last one leaves, and cuts the stream into the init segment and fragments with <see cref="Mp4FragmentReader"/>.
/// A viewer that falls <see cref="Backlog"/> fragments behind is dropped, so one slow connection never holds the others back.
/// </summary>
public sealed class GearLive : IAsyncDisposable
{
    /// <summary>The most people watching at once.</summary>
    public const int MaxViewers = 4;

    /// <summary>Fragments held for one viewer before it is dropped: twelve seconds of video at two seconds each.</summary>
    public const int Backlog = 6;

    /// <summary>How long a capture goes on with nobody watching, so a page that reconnects does not restart it.</summary>
    public static readonly TimeSpan DefaultIdleGrace = TimeSpan.FromSeconds(5);

    /// <summary>How long a viewer waits for the first picture.</summary>
    public static readonly TimeSpan DefaultStartTimeout = TimeSpan.FromSeconds(30);

    private readonly ILiveSource _source;
    private readonly TimeSpan _idleGrace;
    private readonly TimeSpan _startTimeout;
    private readonly Lock _gate = new();
    private readonly List<LiveViewer> _viewers = [];
    private Capture? _capture;
    private bool _disposed;

    /// <summary>Creates the hub.</summary>
    /// <param name="source">The capture.</param>
    /// <param name="idleGrace">How long a capture outlives its last viewer; null: <see cref="DefaultIdleGrace"/>.</param>
    /// <param name="startTimeout">How long a viewer waits for the first picture; null: <see cref="DefaultStartTimeout"/>.</param>
    public GearLive(ILiveSource source, TimeSpan? idleGrace = null, TimeSpan? startTimeout = null)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _idleGrace = idleGrace ?? DefaultIdleGrace;
        _startTimeout = startTimeout ?? DefaultStartTimeout;
    }

    /// <summary>The people watching now.</summary>
    public int Viewers
    {
        get
        {
            lock (_gate)
            {
                return _viewers.Count;
            }
        }
    }

    /// <summary>True while a capture is running.</summary>
    public bool Capturing
    {
        get
        {
            lock (_gate)
            {
                return _capture is { Ended: false };
            }
        }
    }

    /// <summary>Joins the live view, starting the capture when this is the first viewer.</summary>
    /// <param name="cancel">Ends the wait for the first picture.</param>
    public async Task<LiveOpening> OpenAsync(CancellationToken cancel)
    {
        LiveViewer viewer;
        Capture capture;
        lock (_gate)
        {
            if (_disposed)
            {
                return new LiveOpening(null, 503, "the live view is shutting down");
            }

            if (_viewers.Count >= MaxViewers)
            {
                return new LiveOpening(null, 503, $"{MaxViewers} people are already watching");
            }

            viewer = new LiveViewer(this);
            _viewers.Add(viewer);
            if (_capture is not { Ended: false, Stopping: false })
            {
                _capture = StartCapture();
            }

            capture = _capture;
        }

        try
        {
            using var waiting = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            waiting.CancelAfter(_startTimeout);
            try
            {
                await capture.Ready.Task.WaitAsync(waiting.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
            {
                Close(viewer);
                return new LiveOpening(null, 503, "no picture of her game came within " + _startTimeout.TotalSeconds + " s");
            }
        }
        catch
        {
            Close(viewer);
            throw;
        }

        if (capture.Failure is { } failure)
        {
            Close(viewer);
            return new LiveOpening(null, 503, failure);
        }

        viewer.Init = capture.Init!;
        viewer.Codec = capture.Codec!;
        return new LiveOpening(viewer, 200, string.Empty);
    }

    internal void Close(LiveViewer viewer)
    {
        Capture? idle = null;
        lock (_gate)
        {
            if (!_viewers.Remove(viewer))
            {
                return;
            }

            if (_viewers.Count == 0)
            {
                idle = _capture;
            }
        }

        viewer.Complete();
        if (idle is not null)
        {
            _ = StopAfterGraceAsync(idle);
        }
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        Capture? capture;
        lock (_gate)
        {
            _disposed = true;
            capture = _capture;
        }

        if (capture is not null)
        {
            await capture.StopAsync().ConfigureAwait(false);
        }
    }

    private Capture StartCapture()
    {
        var capture = new Capture();
        capture.Task = Task.Run(() => RunAsync(capture));
        return capture;
    }

    private async Task StopAfterGraceAsync(Capture capture)
    {
        try
        {
            await Task.Delay(_idleGrace, capture.Stop.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        lock (_gate)
        {
            if (_viewers.Count > 0 || !ReferenceEquals(_capture, capture))
            {
                return;
            }

            capture.Stopping = true;
        }

        await capture.StopAsync().ConfigureAwait(false);
    }

    private async Task RunAsync(Capture capture)
    {
        var reader = new Mp4FragmentReader();
        try
        {
            await _source.RunAsync(chunk =>
            {
                foreach (var piece in reader.Feed(chunk.Span))
                {
                    if (piece.IsInit)
                    {
                        capture.Init = piece.Bytes;
                        capture.Codec = piece.Codec;
                        capture.Ready.TrySetResult();
                    }
                    else
                    {
                        Broadcast(piece.Bytes);
                    }
                }

                return ValueTask.CompletedTask;
            }, capture.Stop.Token).ConfigureAwait(false);
            capture.Failure ??= "the capture of her game ended";
        }
        catch (OperationCanceledException) when (capture.Stop.IsCancellationRequested)
        {
        }
        catch (Exception e) when (e is InvalidOperationException or FormatException or IOException)
        {
            capture.Failure = e is FormatException ? "the video from her game could not be read: " + e.Message : e.Message;
        }
        finally
        {
            lock (_gate)
            {
                capture.Ended = true;
                foreach (var viewer in _viewers)
                {
                    viewer.Complete();
                }
            }

            capture.Ready.TrySetResult();
        }
    }

    private void Broadcast(byte[] fragment)
    {
        List<LiveViewer> slow = [];
        lock (_gate)
        {
            foreach (var viewer in _viewers)
            {
                if (!viewer.TryWrite(fragment))
                {
                    slow.Add(viewer);
                }
            }
        }

        foreach (var viewer in slow)
        {
            Close(viewer);
        }
    }

    private sealed class Capture
    {
        public CancellationTokenSource Stop { get; } = new();

        public TaskCompletionSource Ready { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Task { get; set; } = Task.CompletedTask;

        public byte[]? Init { get; set; }

        public string? Codec { get; set; }

        public string? Failure { get; set; }

        public bool Ended { get; set; }

        public bool Stopping { get; set; }

        public async Task StopAsync()
        {
            await Stop.CancelAsync().ConfigureAwait(false);
            try
            {
                await Task.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
        }
    }
}
