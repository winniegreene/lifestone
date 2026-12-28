using System.Diagnostics;
using System.Globalization;
using Lifestone.Client.Diagnostics;

namespace Lifestone.Client.Scheduling;

/// <summary>
/// The autopilot's thinking thread (the owner, 2026-11-22: the decision work moves off the thread that draws the game, at a lower priority so it never takes the machine; docs/thinking-thread.md):
/// one dedicated background thread at <see cref="Priority"/> that runs the work the game thread hands it, one job at a time, in order within each queue. The game thread never waits for it longer than
/// the budget it names (<see cref="Start"/>).
/// </summary>
/// <remarks>
/// <para><b>Two kinds of job.</b> A job that <i>holds</i> (<see cref="Queue{T}"/>: a walk's plan, which reads the walk map and the room graphs) is queued during the autopilot's frame and handed to the
/// thread only after that frame (<see cref="Start"/>). From its queueing until its game-thread part has run (<see cref="Pump"/>), <see cref="Computing"/> is true, and the host keeps the autopilot's
/// decisions waiting (<see cref="HoldsDecisions"/>): nothing on the game thread touches what the job reads while it runs. The frames, the network, the physics and the sound go on meanwhile. A holding job
/// queued with <c>holdsDecisions</c> false keeps only its asker waiting (the ghost pilot's plan, which reads the pilot's mirror alone): the host's decisions go on. A job that does not hold
/// (<see cref="Run"/>: work on objects no frame touches while it runs, as the rooms' warm-up was on the game's workers) is handed over at once and keeps nothing waiting.</para>
/// <para><b>Priority.</b> <see cref="ThreadPriority.BelowNormal"/>: under the game's own threads (the main and render threads, at normal), the local server's and every other program at normal priority,
/// and one thread, so the thinking never takes more than one processor. Not retail: Lifestone's own.</para>
/// <para>Thread-safe: <see cref="Run"/>. The game thread's alone: <see cref="Queue{T}"/>, <see cref="Start"/>, <see cref="Pump"/>, <see cref="Computing"/>, <see cref="HoldsDecisions"/>, <see cref="Oldest"/>.</para>
/// </remarks>
public sealed class ThinkingThread : IDisposable
{
    /// <summary>The thread's name, as a debugger and a dump show it.</summary>
    public const string ThreadName = "lifestone-thinking";

    /// <summary>The thread's stack: the world walk's planner threads' (<c>Lifestone.WorldWalk</c>, 16 MiB reserved, committed only as used).</summary>
    public const int StackBytes = 16 * 1024 * 1024;

    /// <summary>A holding job that has run this long is named once in the log: the autopilot's decisions wait for it (<c>TODO(thinking-long-job)</c>).</summary>
    public const double LongJobSeconds = 10.0;

    /// <summary>The log category.</summary>
    public const string LogCategory = "thinking";

    // A walk may be standing still until its plan returns. It can pass pending warm-ups
    // but never interrupts a job in progress or runs concurrently with one.
    internal const int MaxForegroundBurst = 8;
    private readonly Queue<ThinkingJob> _foreground = new();
    private readonly Queue<ThinkingJob> _background = new();
    private readonly List<ThinkingJob> _queued = []; // holding jobs of this frame, not yet handed over (the game thread's)
    private readonly List<ThinkingJob> _open = []; // holding jobs handed over and not yet settled (the game thread's)
    private readonly object _start = new();
    private readonly ILogSink _log;
    private readonly string _name;
    private Thread? _thread;
    private bool _disposed;

    /// <summary>A thinking thread; its thread starts with the first job.</summary>
    /// <param name="log">Where its loud lines go (a slow or a failed job, a long one).</param>
    /// <param name="name">The worker name used in diagnostics.</param>
    public ThinkingThread(ILogSink log, string name = ThreadName)
    {
        _name = name;
        ArgumentNullException.ThrowIfNull(log);
        _log = log;
    }

    /// <summary>The thread's priority.</summary>
    public static ThreadPriority Priority => ThreadPriority.BelowNormal;

    /// <summary>True from the queueing of a holding job until its game-thread part has run. The game thread's.</summary>
    public bool Computing => _queued.Count > 0 || _open.Count > 0;

    /// <summary>
    /// True while a holding job that keeps the decisions waiting is queued or not yet settled: the host runs none of the autopilot (the frames go on). False while only jobs that hold their asker alone
    /// are out. The game thread's.
    /// </summary>
    public bool HoldsDecisions => Any(_open) || Any(_queued);

    private static bool Any(List<ThinkingJob> jobs)
    {
        foreach (var job in jobs)
        {
            if (job.HoldsDecisions)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The holding jobs handed over and not yet settled, and those queued this frame. The game thread's.</summary>
    public int Holding => _queued.Count + _open.Count;

    /// <summary>The holding jobs handed over so far.</summary>
    public long Started { get; private set; }

    /// <summary>The holding jobs that were not back within the budget of the frame that handed them over (their <c>whenSlow</c> ran).</summary>
    public long Slow { get; private set; }

    /// <summary>The longest a holding job took on the thread, in milliseconds.</summary>
    public double LongestMilliseconds { get; private set; }

    /// <summary>The first holding job not yet settled (the one the host's decisions wait for first), or null. The game thread's.</summary>
    public ThinkingJob? Oldest => _open.Count > 0 ? _open[0] : _queued.Count > 0 ? _queued[0] : null;

    /// <summary>
    /// Queues a holding job (the game thread, during the autopilot's frame): <paramref name="work"/> runs on the thread once <see cref="Start"/> hands it over, after the frame.
    /// </summary>
    /// <typeparam name="T">The result's type.</typeparam>
    /// <param name="name">The job's name, for the log.</param>
    /// <param name="work">The work: it reads only what the game thread leaves alone while <see cref="Computing"/>.</param>
    /// <param name="afterOnMain">Runs on the game thread at the first <see cref="Pump"/> after the work ends, whoever asked for the job (a loan returned); null for none.</param>
    /// <param name="whenSlow">Runs on the game thread in <see cref="Start"/> when the work is not back within that frame's budget (the walk's keys released); null for none.</param>
    /// <param name="holdsDecisions">False for work that reads only what its asker alone touches: the host's decisions go on while it runs, and only the asker waits for it.</param>
    /// <returns>The job: its result is read on the game thread once <see cref="ThinkingJob.IsSettled"/>.</returns>
    public ThinkingJob<T> Queue<T>(string name, Func<T> work, Action? afterOnMain = null, Action? whenSlow = null, bool holdsDecisions = true)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var job = new ThinkingJob<T>(name, work, holds: true, afterOnMain, whenSlow) { HoldsDecisions = holdsDecisions };
        _queued.Add(job);
        return job;
    }

    /// <summary>
    /// Takes back a holding job queued in this frame (the game thread): its work never runs, and neither does its <c>afterOnMain</c>, whose part is then its asker's. False for a job handed over already.
    /// </summary>
    public bool Withdraw(ThinkingJob job) => _queued.Remove(job);

    /// <summary>
    /// Hands a job that does not hold to the thread at once (any thread): it keeps nothing waiting, so it may only touch what no frame touches while it runs.
    /// </summary>
    /// <param name="name">The job's name, for the log.</param>
    /// <param name="work">The work.</param>
    /// <returns>A task that ends when the work does, faulted with its exception.</returns>
    public Task Run(string name, Action work)
    {
        ArgumentNullException.ThrowIfNull(work);
        var job = new ThinkingJob<bool>(name, () =>
        {
            work();
            return true;
        }, holds: false, null, null);
        Hand(job);
        return job.Task;
    }

    /// <summary>
    /// After the autopilot's frame (the game thread): hands this frame's holding jobs to the thread and waits for them up to <paramref name="waitMilliseconds"/> in all, so a short plan is back
    /// before the next frame; a job not back by then runs its <c>whenSlow</c> here. Nothing to do when nothing was queued.
    /// </summary>
    /// <param name="waitMilliseconds">The most the game thread waits, in milliseconds (0: no wait).</param>
    public void Start(double waitMilliseconds)
    {
        if (_queued.Count == 0)
        {
            return;
        }

        var handed = _queued.ToArray();
        _queued.Clear();
        foreach (var job in handed)
        {
            _open.Add(job);
            Started++;
            Hand(job);
        }

        var deadline = Stopwatch.GetTimestamp() + (long)(Math.Max(0.0, waitMilliseconds) * Stopwatch.Frequency / 1000.0);
        foreach (var job in handed)
        {
            var left = (deadline - Stopwatch.GetTimestamp()) * 1000.0 / Stopwatch.Frequency;
            if (left <= 0.0 || !job.Task.Wait(TimeSpan.FromMilliseconds(left)))
            {
                break;
            }
        }

        foreach (var job in handed)
        {
            if (job.IsCompleted || job.WhenSlow is not { } slow)
            {
                continue;
            }

            Slow++;
            try
            {
                slow();
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                _log.Error(LogCategory, "a slow job's game-thread part threw", new LogField("job", job.Name), new LogField("error", e.GetBaseException().Message));
            }
        }
    }

    /// <summary>
    /// The game thread, once a frame before the autopilot's decisions: runs the game-thread part of every holding job whose work has ended (a loan returned), in the order they were handed over, and
    /// names once a job that has run past <see cref="LongJobSeconds"/>.
    /// </summary>
    public void Pump()
    {
        for (var i = 0; i < _open.Count; i++)
        {
            var job = _open[i];
            if (!job.IsCompleted)
            {
                if (!job.LongNamed && job.StartedTimestamp != 0 && Stopwatch.GetElapsedTime(job.StartedTimestamp).TotalSeconds >= LongJobSeconds)
                {
                    job.LongNamed = true;
                    _log.Warn(LogCategory, "TODO(thinking-long-job): a job on the thinking thread has run long; " + (job.HoldsDecisions ? "the autopilot's decisions wait" : "its walk waits") + " for it (the frames go on)", new LogField("job", job.Name), new LogField("s", Stopwatch.GetElapsedTime(job.StartedTimestamp).TotalSeconds));
                }

                break; // one at a time, in order: a later job cannot have ended before this one
            }

            _open.RemoveAt(i--);
            LongestMilliseconds = Math.Max(LongestMilliseconds, job.ComputeMilliseconds);
            try
            {
                job.Settle();
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                _log.Error(LogCategory, "a job's game-thread part threw", new LogField("job", job.Name), new LogField("error", e.GetBaseException().Message));
            }
        }
    }

    /// <summary>The thread's figures for a stats line.</summary>
    public string StatsLine() => string.Create(CultureInfo.InvariantCulture, $"thinking_jobs={Started} thinking_slow={Slow} thinking_longest_ms={LongestMilliseconds:0.0}");

    /// <summary>Takes no more work; the job running finishes or ends with the process (the thread is a background one).</summary>
    public void Dispose()
    {
        lock (_start)
        {
            _disposed = true;
            _queued.Clear();
            Monitor.Pulse(_start);
        }
    }

    private void Hand(ThinkingJob job)
    {
        lock (_start)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_thread is null)
            {
                _thread = new Thread(Loop, StackBytes) { IsBackground = true, Name = _name, Priority = Priority };
                _thread.Start();
            }

            job.HandedTimestamp = Stopwatch.GetTimestamp();
            (job.Holds ? _foreground : _background).Enqueue(job);
            Monitor.Pulse(_start);
        }
    }

    private void Loop()
    {
        var burst = 0;
        while (true)
        {
            ThinkingJob job;
            lock (_start)
            {
                while (_foreground.Count == 0 && _background.Count == 0)
                {
                    if (_disposed)
                    {
                        return;
                    }

                    Monitor.Wait(_start);
                }

                if (_foreground.Count > 0 && (_background.Count == 0 || burst < MaxForegroundBurst))
                {
                    job = _foreground.Dequeue();
                    burst = _background.Count == 0 ? 0 : burst + 1;
                }
                else
                {
                    job = _background.Dequeue();
                    burst = 0;
                }
            }

            job.Execute();
        }
    }
}

/// <summary>One job of the <see cref="ThinkingThread"/>.</summary>
public abstract class ThinkingJob
{
    private readonly TaskCompletionSource _done = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Exception? _error;
    private long _ended;

    private protected ThinkingJob(string name, bool holds, Action? afterOnMain, Action? whenSlow)
    {
        Name = name ?? throw new ArgumentNullException(nameof(name));
        Holds = holds;
        AfterOnMain = afterOnMain;
        WhenSlow = whenSlow;
        QueuedTimestamp = Stopwatch.GetTimestamp();
    }

    /// <summary>The job's name.</summary>
    public string Name { get; }

    /// <summary>True for a job settled on the game thread (<see cref="ThinkingThread.Queue{T}"/>): <see cref="ThinkingThread.Computing"/> is true until then.</summary>
    public bool Holds { get; }

    /// <summary>True for a holding job that keeps the host's decisions waiting while it runs; false for one only its asker waits for.</summary>
    public bool HoldsDecisions { get; internal init; }

    /// <summary>True once the work has ended on the thread (any thread may read it).</summary>
    public bool IsCompleted => _done.Task.IsCompleted;

    /// <summary>True once the game-thread part has run (<see cref="ThinkingThread.Pump"/>): the result may be read. The game thread's.</summary>
    public bool IsSettled { get; private set; }

    /// <summary>True once handed to the thread (<see cref="ThinkingThread.Start"/> for a holding job, at once for another). The game thread's.</summary>
    public bool IsHanded => HandedTimestamp != 0;

    /// <summary>The work's exception, or null; read once <see cref="IsCompleted"/>.</summary>
    public Exception? Error => IsCompleted ? _error : null;

    /// <summary>The work's time on the thread, in milliseconds (0 before it ends).</summary>
    public double ComputeMilliseconds { get; private set; }

    /// <summary>From the queueing to the end of the work, in milliseconds (0 before it ends): the wait the asker saw.</summary>
    public double TotalMilliseconds => _ended == 0 ? 0.0 : (_ended - QueuedTimestamp) * 1000.0 / Stopwatch.Frequency;

    internal long QueuedTimestamp { get; }

    internal long HandedTimestamp { get; set; }

    internal long StartedTimestamp { get; private set; }

    internal bool LongNamed { get; set; }

    internal Action? AfterOnMain { get; }

    internal Action? WhenSlow { get; }

    internal Task Task => _done.Task;

    internal void Execute()
    {
        StartedTimestamp = Stopwatch.GetTimestamp();
        try
        {
            Work();
        }
        catch (Exception e)
        {
            _error = e;
        }

        var end = Stopwatch.GetTimestamp();
        ComputeMilliseconds = (end - StartedTimestamp) * 1000.0 / Stopwatch.Frequency;
        _ended = end;
        if (_error is not null && !Holds)
        {
            _done.SetException(_error); // a job that does not hold is awaited as a task: its failure is the task's
        }
        else
        {
            _done.SetResult();
        }
    }

    internal void Settle()
    {
        if (IsSettled)
        {
            return;
        }

        IsSettled = true;
        AfterOnMain?.Invoke();
    }

    private protected abstract void Work();
}

/// <summary>A <see cref="ThinkingJob"/> with a result.</summary>
/// <typeparam name="T">The result's type.</typeparam>
public sealed class ThinkingJob<T> : ThinkingJob
{
    private readonly Func<T> _work;
    private T? _result;

    internal ThinkingJob(string name, Func<T> work, bool holds, Action? afterOnMain, Action? whenSlow)
        : base(name, holds, afterOnMain, whenSlow)
    {
        _work = work ?? throw new ArgumentNullException(nameof(work));
    }

    /// <summary>The work's result; read on the game thread once <see cref="ThinkingJob.IsSettled"/> and when <see cref="ThinkingJob.Error"/> is null.</summary>
    public T Result => !IsCompleted ? throw new InvalidOperationException($"the thinking job '{Name}' has not ended")
        : Error is { } error ? throw new InvalidOperationException($"the thinking job '{Name}' failed: {error.Message}", error)
        : _result!;

    private protected override void Work() => _result = _work();
}
