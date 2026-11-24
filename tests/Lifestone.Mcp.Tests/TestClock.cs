namespace Lifestone.Mcp.Tests;

/// <summary>
/// A hand-written clock for the tests (no package): its time moves only when the test moves it or when a timer made from it comes due.
/// A timer comes due at once, on the thread pool, and moves the clock on by its due time first, so a <c>Task.Delay</c> on this clock
/// returns at once with the clock moved by the delay: a five-second wait of a tool runs in no real time and leaves the clock five
/// seconds on. Timers fire once (the tools' waits ask for no period).
/// </summary>
internal sealed class TestClock(DateTimeOffset start) : TimeProvider
{
    private long _ticks = start.UtcTicks;

    public override DateTimeOffset GetUtcNow() => new(Interlocked.Read(ref _ticks), TimeSpan.Zero);

    /// <summary>Moves the clock on.</summary>
    public void Advance(TimeSpan by) => Interlocked.Add(ref _ticks, by.Ticks);

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new DueTimer(this, callback, state);
        timer.Change(dueTime, period);
        return timer;
    }

    private sealed class DueTimer(TestClock clock, TimerCallback callback, object? state) : ITimer
    {
        private int _generation;
        private int _disposed;

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                return false;
            }

            var mine = Interlocked.Increment(ref _generation);
            if (dueTime == Timeout.InfiniteTimeSpan)
            {
                return true; // stopped
            }

            ThreadPool.QueueUserWorkItem(_ =>
            {
                if (Volatile.Read(ref _disposed) != 0 || Volatile.Read(ref _generation) != mine)
                {
                    return;
                }

                clock.Advance(dueTime);
                callback(state);
            });
            return true;
        }

        public void Dispose() => Interlocked.Exchange(ref _disposed, 1);

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
