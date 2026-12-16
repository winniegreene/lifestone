using System.Threading.Channels;
using Lifestone.Mcp.Web;

namespace Lifestone.Mcp.Tests;

/// <summary>The live view's hub (<see cref="GearLive"/>): one shared capture, started by the first viewer and ended after the last, over a source the test drives.</summary>
public sealed class GearLiveTests
{
    private static readonly TimeSpan Bound = TimeSpan.FromSeconds(10);

    // A capture the test drives: it hands over what is written to Send, and ends when Finish is called, when it throws what Fail names, or when it is stopped.
    private sealed class DrivenSource : ILiveSource
    {
        private readonly Channel<byte[]> _chunks = Channel.CreateUnbounded<byte[]>();
        private readonly TaskCompletionSource _stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _started;
        public Exception? Fail { get; set; }

        public int Started => Volatile.Read(ref _started);

        public Task Stopped => _stopped.Task;

        public void Send(byte[] bytes) => _chunks.Writer.TryWrite(bytes);

        public void Finish() => _chunks.Writer.TryComplete();

        public async Task RunAsync(Func<ReadOnlyMemory<byte>, ValueTask> sink, CancellationToken stop)
        {
            Interlocked.Increment(ref _started);
            try
            {
                if (Fail is { } fail)
                {
                    throw fail;
                }

                await foreach (var chunk in _chunks.Reader.ReadAllAsync(stop))
                {
                    await sink(chunk);
                }
            }
            finally
            {
                if (stop.IsCancellationRequested)
                {
                    _stopped.TrySetResult();
                }
            }
        }
    }

    private static async Task<T> Within<T>(Task<T> task) => await task.WaitAsync(Bound);

    private static async Task<byte[]> Next(LiveViewer viewer)
    {
        using var cancel = new CancellationTokenSource(Bound);
        return await viewer.Fragments.ReadAsync(cancel.Token);
    }

    private static async Task<LiveViewer> Join(GearLive hub, DrivenSource source)
    {
        var opening = hub.OpenAsync(CancellationToken.None);
        source.Send(Mp4Boxes.Init());
        var result = await Within(opening);
        Assert.Equal(200, result.Status);
        return result.Viewer!;
    }

    [Fact]
    public async Task The_first_viewer_starts_the_capture_and_every_viewer_gets_the_init_segment_then_the_fragments_that_come_after_it_joins()
    {
        var source = new DrivenSource();
        await using var hub = new GearLive(source);

        await using var first = await Join(hub, source);
        Assert.Equal("avc1.4D4028", first.Codec);
        Assert.Equal(Mp4Boxes.Init(), first.Init);

        source.Send(Mp4Boxes.Fragment(1));
        Assert.Equal(Mp4Boxes.Fragment(1), await Next(first));

        var opened = await Within(hub.OpenAsync(CancellationToken.None)); // the capture is running: no new one
        await using var second = opened.Viewer!;
        Assert.Equal(1, source.Started);
        Assert.Equal(Mp4Boxes.Init(), second.Init);
        source.Send(Mp4Boxes.Fragment(2));
        Assert.Equal(Mp4Boxes.Fragment(2), await Next(second)); // joined after fragment 1: starts with the next one
        Assert.Equal(Mp4Boxes.Fragment(2), await Next(first));
        Assert.Equal(2, hub.Viewers);
    }

    [Fact]
    public async Task The_capture_outlives_its_last_viewer_by_the_grace_and_a_viewer_who_returns_inside_it_keeps_it()
    {
        var source = new DrivenSource();
        await using var hub = new GearLive(source, idleGrace: TimeSpan.FromMilliseconds(300));

        var first = await Join(hub, source);
        await first.DisposeAsync();
        Assert.Equal(0, hub.Viewers);
        await using var back = (await Within(hub.OpenAsync(CancellationToken.None))).Viewer!; // inside the grace: the same capture
        Assert.Equal(1, source.Started);
        await Task.Delay(500); // past the first grace: a viewer is there, so it goes on
        Assert.False(source.Stopped.IsCompleted);
        Assert.True(hub.Capturing);

        await back.DisposeAsync();
        await source.Stopped.WaitAsync(Bound); // nobody came back: the capture is ended
        Assert.Equal(0, hub.Viewers);

        var again = hub.OpenAsync(CancellationToken.None);
        for (var wait = 0; source.Started < 2 && wait < 200; wait++)
        {
            await Task.Delay(25);
        }

        Assert.Equal(2, source.Started); // a viewer after it ended starts a new capture
        source.Send(Mp4Boxes.Init());
        await using var viewer = (await Within(again)).Viewer!;
        Assert.NotNull(viewer);
    }

    [Fact]
    public async Task A_capture_that_fails_before_its_first_picture_refuses_the_viewer_with_its_reason_and_leaves_no_viewer()
    {
        var source = new DrivenSource { Fail = new InvalidOperationException("no game window of her was found (is she running?)") };
        await using var hub = new GearLive(source);

        var opening = await Within(hub.OpenAsync(CancellationToken.None));

        Assert.Null(opening.Viewer);
        Assert.Equal(503, opening.Status);
        Assert.Contains("no game window of her was found", opening.Why, StringComparison.Ordinal);
        Assert.Equal(0, hub.Viewers);

        var late = new DrivenSource();
        await using var slow = new GearLive(late, startTimeout: TimeSpan.FromMilliseconds(200));
        var timedOut = await Within(slow.OpenAsync(CancellationToken.None)); // no init ever comes
        Assert.Equal(503, timedOut.Status);
        Assert.Contains("no picture of her game came within", timedOut.Why, StringComparison.Ordinal);
        Assert.Equal(0, slow.Viewers);

        var corrupt = new DrivenSource();
        await using var broken = new GearLive(corrupt);
        var reading = broken.OpenAsync(CancellationToken.None);
        corrupt.Send([0, 0, 0, 0, (byte)'m', (byte)'d', (byte)'a', (byte)'t']);
        Assert.Contains("could not be read", (await Within(reading)).Why, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_viewer_that_falls_behind_is_dropped_while_the_others_go_on_and_a_capture_that_ends_ends_every_stream()
    {
        var source = new DrivenSource();
        await using var hub = new GearLive(source);
        var slow = await Join(hub, source);
        await using var fast = (await Within(hub.OpenAsync(CancellationToken.None))).Viewer!;

        for (byte n = 1; n <= GearLive.Backlog + 2; n++)
        {
            source.Send(Mp4Boxes.Fragment(n));
            Assert.Equal(Mp4Boxes.Fragment(n), await Next(fast)); // one that reads is never behind
        }

        Assert.Equal(1, hub.Viewers); // the one that read none was dropped at the backlog
        var held = 0;
        using var draining = new CancellationTokenSource(Bound);
        while (await slow.Fragments.WaitToReadAsync(draining.Token) && slow.Fragments.TryRead(out _))
        {
            held++;
        }

        Assert.Equal(GearLive.Backlog, held); // it kept the backlog, then its stream ended

        source.Finish();
        using var cancel = new CancellationTokenSource(Bound);
        Assert.False(await fast.Fragments.WaitToReadAsync(cancel.Token)); // the capture ended: the stream ends
    }

    [Fact]
    public async Task No_more_than_the_most_may_watch_at_once()
    {
        var source = new DrivenSource();
        await using var hub = new GearLive(source);
        var viewers = new List<LiveViewer> { await Join(hub, source) };
        for (var n = 1; n < GearLive.MaxViewers; n++)
        {
            viewers.Add((await Within(hub.OpenAsync(CancellationToken.None))).Viewer!);
        }

        var over = await Within(hub.OpenAsync(CancellationToken.None));

        Assert.Null(over.Viewer);
        Assert.Equal(503, over.Status);
        Assert.Contains(GearLive.MaxViewers.ToString(System.Globalization.CultureInfo.InvariantCulture), over.Why, StringComparison.Ordinal);
        foreach (var viewer in viewers)
        {
            await viewer.DisposeAsync();
        }
    }
}
