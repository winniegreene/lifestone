using Lifestone.Client.Scheduling;

namespace Lifestone.Client.Tests;

/// <summary>
/// The thinking thread (docs/thinking-thread.md, the owner 2026-11-22): a holding job runs on its one thread below normal priority, keeps the host's decisions waiting from its queueing until its game-thread part ran,
/// jobs run one at a time in order within each queue, a job not back within the frame's budget runs its slow part, a failure is the job's and never the thread's, and a job that does not hold keeps nothing waiting.
/// </summary>
public sealed class ThinkingThreadTests
{
    [Fact]
    public void A_holding_job_runs_on_the_thinking_thread_below_normal_and_settles_on_the_thread_that_pumps()
    {
        using var thinking = new ThinkingThread(new RecordingLogSink());
        var caller = Environment.CurrentManagedThreadId;
        int? ranOn = null;
        ThreadPriority? priority = null;
        string? name = null;
        int? settledOn = null;
        var job = thinking.Queue("test", () =>
        {
            ranOn = Environment.CurrentManagedThreadId;
            priority = Thread.CurrentThread.Priority;
            name = Thread.CurrentThread.Name;
            return 42;
        }, afterOnMain: () => settledOn = Environment.CurrentManagedThreadId);

        Assert.True(thinking.Computing); // from the queueing: the host holds its decisions before the job is even handed over
        Assert.False(job.IsHanded);
        Assert.Same(job, thinking.Oldest);
        thinking.Start(waitMilliseconds: 10_000);
        Assert.True(job.IsHanded);
        Assert.True(job.IsCompleted); // back within the budget
        Assert.False(job.IsSettled);
        Assert.True(thinking.Computing); // until its game-thread part ran
        thinking.Pump();

        Assert.True(job.IsSettled);
        Assert.False(thinking.Computing);
        Assert.Null(thinking.Oldest);
        Assert.Equal(42, job.Result);
        Assert.NotEqual(caller, ranOn);
        Assert.Equal(ThreadPriority.BelowNormal, priority);
        Assert.Equal(ThinkingThread.ThreadName, name);
        Assert.Equal(caller, settledOn);
        Assert.Equal(1, thinking.Started);
        Assert.Equal(0, thinking.Slow);
        Assert.True(job.ComputeMilliseconds >= 0.0);
        Assert.True(job.TotalMilliseconds >= job.ComputeMilliseconds);
    }

    [Fact]
    public void A_job_only_its_asker_waits_for_computes_without_holding_the_decisions()
    {
        using var thinking = new ThinkingThread(new RecordingLogSink());
        using var gate = new ManualResetEventSlim();
        var walk = thinking.Queue("walk", () =>
        {
            gate.Wait();
            return 1;
        }, holdsDecisions: false);

        Assert.True(thinking.Computing);
        Assert.False(thinking.HoldsDecisions);
        Assert.False(walk.HoldsDecisions);
        thinking.Start(waitMilliseconds: 0);
        Assert.False(walk.IsCompleted);
        Assert.False(thinking.HoldsDecisions); // out there, and the host goes on deciding

        var plan = thinking.Queue("plan", () => 2); // a job that holds the decisions, queued behind it: they wait from its queueing
        Assert.True(thinking.HoldsDecisions);
        Assert.True(plan.HoldsDecisions);
        gate.Set();
        thinking.Start(waitMilliseconds: 10_000);
        thinking.Pump();

        Assert.False(thinking.Computing);
        Assert.False(thinking.HoldsDecisions);
        Assert.Equal((1, 2), (walk.Result, plan.Result));
    }

    [Fact]
    public async Task A_route_can_finish_while_the_gear_worker_is_busy()
    {
        using var routes = new ThinkingThread(new RecordingLogSink());
        using var gear = new ThinkingThread(new RecordingLogSink(), "lifestone-gear");
        using var release = new ManualResetEventSlim();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var limit = TimeSpan.FromSeconds(10);
        var search = gear.Run("outfit search", () =>
        {
            started.SetResult();
            if (!release.Wait(limit))
            {
                throw new TimeoutException("Gear worker was never released");
            }
        });

        try
        {
            await started.Task.WaitAsync(limit);
            var route = routes.Queue("first plan", () => 42);
            routes.Start(waitMilliseconds: 0);
            await route.Task.WaitAsync(limit);
            routes.Pump();
            Assert.Equal(42, route.Result);
            Assert.False(routes.HoldsDecisions);
            Assert.False(search.IsCompleted);
        }
        finally
        {
            release.Set();
            await search.WaitAsync(limit);
        }
    }

    [Fact]
    public void Jobs_run_one_at_a_time_in_the_order_given()
    {
        using var thinking = new ThinkingThread(new RecordingLogSink());
        var order = new List<int>();
        var running = 0;
        var most = 0;
        var jobs = Enumerable.Range(0, 6).Select(i => thinking.Queue("job-" + i, () =>
        {
            var now = Interlocked.Increment(ref running);
            InterlockedMax(ref most, now);
            Thread.Sleep(2);
            lock (order)
            {
                order.Add(i);
            }

            Interlocked.Decrement(ref running);
            return i;
        })).ToList();
        _ = thinking.Run("between", () => Thread.Sleep(1)); // one that does not hold, handed over at once: still one at a time

        thinking.Start(waitMilliseconds: 10_000);
        thinking.Pump();

        Assert.All(jobs, j => Assert.True(j.IsSettled));
        Assert.Equal([0, 1, 2, 3, 4, 5], order);
        Assert.Equal(1, most);
        Assert.Equal([0, 1, 2, 3, 4, 5], jobs.Select(j => j.Result));
    }

    [Fact]
    public async Task Route_plans_pass_pending_map_builds_without_starving_them_or_interrupting_the_active_build()
    {
        using var thinking = new ThinkingThread(new RecordingLogSink());
        using var started = new ManualResetEventSlim();
        using var resume = new ManualResetEventSlim();
        var order = new List<int>();
        var first = thinking.Run("current map", () =>
        {
            started.Set();
            if (!resume.Wait(TimeSpan.FromSeconds(10)))
            {
                throw new TimeoutException();
            }

            order.Add(-1);
        });
        Assert.True(started.Wait(TimeSpan.FromSeconds(10)));
        var next = thinking.Run("future map", () => order.Add(-2));
        const int limit = ThinkingThread.MaxForegroundBurst;
        var plans = Enumerable.Range(0, limit + 1).Select(i => thinking.Queue("walk", () =>
        {
            order.Add(i);
            return i;
        })).ToList();
        thinking.Start(0);
        resume.Set();
        await Task.WhenAll(first, next, plans[^1].Task).WaitAsync(TimeSpan.FromSeconds(10));
        thinking.Pump();
        Assert.Equal(new[] { -1 }.Concat(Enumerable.Range(0, limit)).Concat([-2, limit]), order);
        Assert.All(plans, plan => Assert.True(plan.IsSettled));
    }

    [Fact]
    public void A_job_not_back_within_the_budget_runs_its_slow_part_and_the_decisions_wait_until_it_is()
    {
        using var thinking = new ThinkingThread(new RecordingLogSink());
        using var gate = new ManualResetEventSlim(false);
        var slow = 0;
        var job = thinking.Queue("slow", () =>
        {
            gate.Wait(TimeSpan.FromSeconds(30));
            return 1;
        }, whenSlow: () => slow++);

        thinking.Start(waitMilliseconds: 20);
        Assert.Equal(1, slow);
        Assert.False(job.IsCompleted);
        thinking.Pump();
        Assert.True(thinking.Computing); // still out there: the host keeps waiting
        Assert.False(job.IsSettled);

        gate.Set();
        Assert.True(SpinWait.SpinUntil(() => job.IsCompleted, TimeSpan.FromSeconds(10)));
        thinking.Pump();
        Assert.False(thinking.Computing);
        Assert.Equal(1, job.Result);
        Assert.Equal(1, thinking.Slow);

        var fast = thinking.Queue("fast", () => 2, whenSlow: () => slow++);
        thinking.Start(waitMilliseconds: 10_000);
        Assert.Equal(1, slow); // back within the budget: no slow part
        thinking.Pump();
        Assert.Equal(2, fast.Result);
    }

    [Fact]
    public void A_job_that_throws_settles_with_its_error_and_the_thread_goes_on()
    {
        using var thinking = new ThinkingThread(new RecordingLogSink());
        var failing = thinking.Queue<int>("throws", () => throw new InvalidOperationException("boom"));
        var after = thinking.Queue("after", () => 7);
        thinking.Start(waitMilliseconds: 10_000);
        thinking.Pump();

        Assert.True(failing.IsSettled);
        Assert.IsType<InvalidOperationException>(failing.Error);
        var read = Assert.Throws<InvalidOperationException>(() => failing.Result);
        Assert.Contains("boom", read.Message, StringComparison.Ordinal);
        Assert.Null(after.Error);
        Assert.Equal(7, after.Result);
        Assert.False(thinking.Computing);
    }

    [Fact]
    public async Task A_job_that_does_not_hold_is_handed_over_at_once_keeps_nothing_waiting_and_faults_its_task()
    {
        using var thinking = new ThinkingThread(new RecordingLogSink());
        ThreadPriority? priority = null;
        var ok = thinking.Run("warm-up", () => priority = Thread.CurrentThread.Priority);
        Assert.False(thinking.Computing);
        await ok.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(ThreadPriority.BelowNormal, priority);

        var bad = thinking.Run("warm-up", () => throw new InvalidOperationException("no rooms"));
        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => bad.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal("no rooms", thrown.Message);
        Assert.False(thinking.Computing);
    }

    [Fact]
    public void A_frame_that_queued_nothing_hands_over_nothing_and_a_disposed_thread_takes_no_job()
    {
        var thinking = new ThinkingThread(new RecordingLogSink());
        thinking.Start(waitMilliseconds: 10);
        thinking.Pump();
        Assert.False(thinking.Computing);
        Assert.Equal(0, thinking.Started);

        thinking.Dispose();
        Assert.Throws<ObjectDisposedException>(() => thinking.Queue("late", () => 1));
        Assert.Throws<ObjectDisposedException>(() => { _ = thinking.Run("late", () => { }); });
    }

    private static void InterlockedMax(ref int target, int value)
    {
        int seen;
        while (value > (seen = Volatile.Read(ref target)) && Interlocked.CompareExchange(ref target, value, seen) != seen)
        {
        }
    }
}
