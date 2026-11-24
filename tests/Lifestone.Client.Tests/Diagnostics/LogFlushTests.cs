using System.Diagnostics;
using System.Text;
using Lifestone.Client.Diagnostics;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Diagnostics;

/// <summary>
/// M7 slice S2 (docs/instructions.md sections 6 and 13, "log flush contention"): the spool's thread flushes the game's log every 2 s under the log's one file lock, and the game thread
/// never flushes for it. The game's <c>Log</c> needs Godot, so the timed test runs the same path offline: one lock, the real <see cref="LogRoller"/>, a <see cref="StreamWriter"/> with
/// no auto-flush (as <c>Log.Initialize</c> opens it), a writer thread standing for the game thread and a second thread flushing under the lock. The wiring is pinned on the host's text.
/// </summary>
public sealed class LogFlushTests(ITestOutputHelper output)
{
    /// <summary>How often the test's flusher runs: twenty times the game's rate (2 s), to gather many flushes in a short test.</summary>
    private const int FlushEveryMilliseconds = 100;

    /// <summary>
    /// The longest one flush may hold the lock: a quarter of a 60 fps frame. That hold is what a game-thread log line can wait behind; the writer's own measured wait also holds the
    /// time the machine took it off the processor, so it is reported, not judged. A busy disk stretches the hold (a Timing test: rerun alone, report the numbers).
    /// </summary>
    private const double WorstHoldMilliseconds = 4;

    [Fact]
    public void The_spool_thread_flushes_the_game_log_on_its_period_and_once_at_its_end_and_the_game_thread_never_does()
    {
        var host = File.ReadAllText(RepositoryFiles.PathOf("src", "Lifestone.Game", "scripts", "Session", "AutopilotHost.Steer.cs")).Replace("\r\n", "\n", StringComparison.Ordinal);
        Assert.Contains("internal const double LogFlushSeconds = 2;", host, StringComparison.Ordinal); // the owner's decided default (section 14, default 6)
        var loopAt = host.IndexOf("private void SteerLoop(", StringComparison.Ordinal);
        var stopAt = host.IndexOf("private void StopSteerThread(", StringComparison.Ordinal);
        Assert.True(loopAt > 0 && stopAt > loopAt);
        var loop = host[loopAt..stopAt];
        Assert.Contains("if (clock.Elapsed.TotalSeconds - lastFlush >= LogFlushSeconds)", loop, StringComparison.Ordinal);
        Assert.Contains("Log.FlushFile();", loop, StringComparison.Ordinal);
        Assert.Equal(3, loop.Split("FlushLogFromSpool()").Length - 1); // the period's call, the last one after the loop, and its definition
        var tickAt = host.IndexOf("private void TickSteer(", StringComparison.Ordinal);
        var tickEnd = host.IndexOf("private void NoteSteerFrame(", StringComparison.Ordinal);
        Assert.DoesNotContain("Flush", host[tickAt..tickEnd], StringComparison.Ordinal); // the game thread's tick never flushes
    }

    [Fact]
    [Trait("Tier", "Timing")] // m7-s2-log-flush: a wall-clock measure of the lock under a flushing thread; a busy machine or disk stretches it
    public void A_flush_on_the_spool_thread_holds_the_log_lock_for_one_small_write()
    {
        var folder = Path.Combine(Path.GetTempPath(), "lifestone-log-flush-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var gate = new Lock();
            using var file = new StreamWriter(Path.Combine(folder, "lifestone.log"), append: false, new UTF8Encoding(false)) { AutoFlush = false };
            var roller = new LogRoller(0, new Writer(file), rolls => "rolled " + rolls);
            var stop = 0;
            var flushes = new List<double>();
            var flusher = new Thread(() =>
            {
                while (Volatile.Read(ref stop) == 0)
                {
                    Thread.Sleep(FlushEveryMilliseconds);
                    double held;
                    lock (gate)
                    {
                        var began = Stopwatch.GetTimestamp(); // inside the lock: the time the flush holds it
                        file.Flush();
                        held = Stopwatch.GetElapsedTime(began).TotalMilliseconds;
                    }

                    flushes.Add(held);
                }
            }) { IsBackground = true, Name = "test-log-flush" };
            flusher.Start();

            var waits = new List<double>();
            var clock = Stopwatch.StartNew();
            var n = 0;
            while (clock.Elapsed < TimeSpan.FromSeconds(2))
            {
                var line = "2026-11-22T00:00:00.000Z INFO  [autopilot fight] a line the size of a fight's tally line " + n++.ToString(System.Globalization.CultureInfo.InvariantCulture) + " key=value other=value another=value";
                var began = Stopwatch.GetTimestamp();
                lock (gate)
                {
                    roller.WriteLine(line);
                }

                waits.Add(Stopwatch.GetElapsedTime(began).TotalMilliseconds);
                if (n % 2 == 0)
                {
                    Thread.Sleep(1); // about a thousand lines a second, far more than a run logs
                }
            }

            Volatile.Write(ref stop, 1);
            flusher.Join();
            waits.Sort();
            List<double> sortedFlushes = [.. flushes.Order()];
            var worst = waits[^1];
            output.WriteLine($"{waits.Count} lines, {sortedFlushes.Count} flushes; the lock held by a flush: median {sortedFlushes[sortedFlushes.Count / 2]:0.####} ms, worst {sortedFlushes[^1]:0.####} ms; the writer's measured wait (scheduling included): median {waits[waits.Count / 2]:0.####} ms, worst {worst:0.####} ms");
            Assert.True(sortedFlushes.Count >= 10);
            Assert.True(sortedFlushes[^1] < WorstHoldMilliseconds, $"a flush held the log's lock {sortedFlushes[^1]:0.###} ms at worst");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private sealed class Writer(StreamWriter file) : ILogRollWriter
    {
        public void WriteLine(string line) => file.WriteLine(line);

        public bool Roll() => false;
    }
}
