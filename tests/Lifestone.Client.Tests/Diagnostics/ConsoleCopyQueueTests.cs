using Lifestone.Client.Diagnostics;
using Lifestone.Client.Scheduling;

namespace Lifestone.Client.Tests.Diagnostics;

/// <summary>
/// The console copy on a thread of its own (<see cref="ConsoleCopyQueue"/>, docs/thinking-thread.md): every line printed in the order offered, by one thread below normal priority; a console that stops reading never holds
/// the line's writer, and lines past the backlog are counted and named once it caught up; the close prints what waits, then nothing; a print that throws is counted. And the loads' own low-priority threads (<see cref="LowPriorityWork"/>).
/// </summary>
public sealed class ConsoleCopyQueueTests
{
    [Fact]
    public void Lines_from_many_threads_are_all_printed_each_threads_in_order_by_one_thread_below_normal()
    {
        var printed = new List<string>();
        var printers = new HashSet<int>();
        ThreadPriority? priority = null;
        using var copy = new ConsoleCopyQueue(line =>
        {
            lock (printed)
            {
                printed.Add(line);
                printers.Add(Environment.CurrentManagedThreadId);
                priority = Thread.CurrentThread.Priority;
            }
        });
        var writers = Enumerable.Range(0, 4).Select(w => new Thread(() =>
        {
            for (var i = 0; i < 500; i++)
            {
                Assert.True(copy.Offer($"{w}:{i}"));
            }
        })).ToList();
        writers.ForEach(t => t.Start());
        writers.ForEach(t => t.Join());

        Assert.True(copy.Drain(TimeSpan.FromSeconds(10)));
        Assert.Equal(2000, printed.Count);
        Assert.Single(printers);
        Assert.DoesNotContain(Environment.CurrentManagedThreadId, printers);
        Assert.Equal(ThreadPriority.BelowNormal, priority);
        for (var w = 0; w < 4; w++)
        {
            Assert.Equal(Enumerable.Range(0, 500).Select(i => $"{w}:{i}"), printed.Where(l => l.StartsWith($"{w}:", StringComparison.Ordinal)));
        }

        Assert.Equal(2000, copy.Printed);
        Assert.Equal(0, copy.Dropped);
    }

    [Fact]
    public void A_console_that_stops_reading_never_holds_the_writer_and_the_lines_past_the_backlog_are_named_once_it_caught_up()
    {
        using var reading = new ManualResetEventSlim(false);
        var printed = new List<string>();
        using var copy = new ConsoleCopyQueue(line =>
        {
            reading.Wait(TimeSpan.FromSeconds(30)); // a selection in the console window: the write blocks
            lock (printed)
            {
                printed.Add(line);
            }
        }, backlogLines: 10);

        var offered = System.Diagnostics.Stopwatch.StartNew();
        var kept = 0;
        for (var i = 0; i < 100; i++)
        {
            kept += copy.Offer("line " + i) ? 1 : 0;
        }

        offered.Stop();
        Assert.True(offered.Elapsed < TimeSpan.FromSeconds(1), $"100 offers took {offered.Elapsed.TotalMilliseconds:F0} ms with the console blocked");
        Assert.InRange(kept, 10, 11); // the backlog, and the line the printer holds
        Assert.Equal(100 - kept, copy.Dropped);

        reading.Set();
        Assert.True(copy.Drain(TimeSpan.FromSeconds(10)));
        Assert.Equal(ConsoleCopyQueue.DroppedNote(100 - kept), printed[^1]);
        Assert.Equal(kept + 1, printed.Count);
    }

    [Fact]
    public void The_close_prints_what_waits_then_nothing_and_a_print_that_throws_is_counted()
    {
        var printed = new List<string>();
        var copy = new ConsoleCopyQueue(line =>
        {
            if (line == "bad")
            {
                throw new IOException("the pipe broke");
            }

            lock (printed)
            {
                printed.Add(line);
            }
        });
        copy.Offer("one");
        copy.Offer("bad");
        copy.Offer("two");
        Assert.True(copy.Close(TimeSpan.FromSeconds(10)));
        Assert.False(copy.Offer("late"));

        Assert.Equal(["one", "two"], printed);
        Assert.Equal(1, copy.Failed);
        Assert.Equal(2, copy.Printed);
    }

    [Fact]
    public async Task A_load_runs_on_its_own_thread_below_normal_and_its_failure_is_its_tasks()
    {
        var ok = await LowPriorityWork.Run("test-load", () => (Thread.CurrentThread.Name, Thread.CurrentThread.Priority, Thread.CurrentThread.IsBackground)).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(("lifestone-test-load", ThreadPriority.BelowNormal, true), ok);

        var bad = LowPriorityWork.Run<int>("test-load", () => throw new InvalidDataException("no rooms"));
        var thrown = await Assert.ThrowsAsync<InvalidDataException>(() => bad.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal("no rooms", thrown.Message);
    }
}
