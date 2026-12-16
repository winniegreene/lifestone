using System.Collections.Concurrent;
using System.Reflection;
using System.Threading;
using Godot;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Hosting;
using Lifestone.Client.Session.Mage;
using Lifestone.Game.Core;

namespace Lifestone.Game.Sessions;

/// <summary>
/// The steer desk's host (<c>--autopilot-steer-dir</c>): resolves the run folder by the output-path rule, owns the real files and the one background thread that does all the file work, and ticks the <see cref="OrderDesk"/> once a frame between the stop file and
/// the dial. With the option absent nothing here exists and every hook returns at once. The desk has its own <c>try</c>: a throw inside the host's disposes the dial, and steering must never take the autopilot down.
/// </summary>
public sealed partial class AutopilotHost
{
    /// <summary>How long the spool's thread waits between two turns, in milliseconds.</summary>
    private const int SteerTurnMilliseconds = 100;

    /// <summary>How long the game waits for the spool's last writes when it closes, in milliseconds.</summary>
    private const int SteerCloseMilliseconds = 1000;

    /// <summary>How long after the character is in the world the desk opens, in seconds.</summary>
    private const double SteerOpenDelaySeconds = 5;

    /// <summary>The seconds before the desk opens whose worst frame is logged at close, against the same after it.</summary>
    private const double SteerFrameWatchBeforeSeconds = 2;

    /// <summary>The seconds after the desk opens whose worst frame is logged at close.</summary>
    private const double SteerFrameWatchAfterSeconds = 3;

    /// <summary>
    /// <c>TODO(m7-log-flush-s)</c>, the owner's decided default (docs/instructions.md section 14, default 6: 2 s): how often the spool's thread flushes the log file, so the MCP's
    /// log tool reads lines seconds old. The game thread never flushes for it: an Info line otherwise reaches the disk only when the 4 KB buffer fills or a warning flushes it.
    /// </summary>
    internal const double LogFlushSeconds = 2;

    /// <summary>M7 slice S4 (decision E10): why the runner holds desk items when this run has no desk at all.</summary>
    private const string NoDeskThisRun = "no desk in this run";

    /// <summary>
    /// M7 slice S4 (the review, desk-spool#2): why the runner holds the desk items a book brought back when this run's desk takes no command orders (the orders switch off, observe-only or not): the desk would neither
    /// follow a model's saved order nor take its cancel, so they wait <c>held:desk-closed</c> for their life. A person's chat items are not desk items and are not held.
    /// </summary>
    private const string NoCommandOrdersThisRun = "this run takes no command orders: start it with --autopilot-steer-orders=on";

    /// <summary>M7 slice S4 (the review, host-threads#6): why a faulted desk stays closed for the process when its spool's thread did not stop within <see cref="SteerCloseMilliseconds"/>.</summary>
    private const string SteerThreadLeft = "its spool's thread did not stop when asked, so it is closed for this run (two spool threads must never work one inbox)";

    private string? _steerFolder;
    private DateTimeOffset _steerClientStarted;
    private OrderDesk? _desk;
    private SteerSpool? _spool;
    private Thread? _steerThread;
    private SteerLoopStop? _steerStop;
    private Thread? _steerThreadLeft; // M7 slice S4 (the review): a spool thread that did not stop within its bound; no reopen starts while it lives
    private readonly DeskReopen _steerReopen = DeskReopen.FromLimits();
    private OrderDesk? _steerFaultNoted;
    private double _steerInWorldAt = double.NaN;
    private double _steerOpenedAt = double.NaN;
    private double _steerWorstBeforeMs;
    private double _steerWorstAfterMs;
    private double _steerOpenMs;
    private double _steerWorstMs;
    private Func<Lifestone.Client.Session.Quests.QuestTimers?> _steerTimers = () => null;
    private bool _steerObserveOnly;
    private bool _steerOrders;
    private SteerCamera? _steerCamera;
    private double _steerPriorFrameMs;
    private long _steerLastTick;
    private string? _statsRoot;
    private StatsRecord? _stats;

    /// <summary>The steer desk, or null when the option is absent or the desk has not opened (the checks read it).</summary>
    internal OrderDesk? Desk => _desk;

    /// <summary>
    /// The desk's options. M7 slice S4: the boot is taken in <c>Setup</c> (with or without a desk), and with no desk at all, or a desk that takes no command orders (the review), the runner holds the desk items a book
    /// brought back (<c>held:desk-closed</c>).
    /// </summary>
    private void SetupSteer(AutopilotHostOptions hostOptions)
    {
        if (hostOptions.SteerDirectory is not { } path)
        {
            SetDeskClosed(NoDeskThisRun);
            return;
        }

        if (!Lifestone.Client.Diagnostics.OutputPaths.TryResolve(path, Diagnostics.ScreenshotWriter.RepositoryRoot, out var full, out var problem))
        {
            Log.Error(LogCategory, $"autopilot: --autopilot-steer-dir {problem}; no desk is opened");
            SetDeskClosed(NoDeskThisRun + " (the steer folder cannot be used)");
            return;
        }

        _steerFolder = full;
        _statsRoot = StatsRoot(hostOptions.StatsDirectory, full);
        _steerObserveOnly = hostOptions.SteerObserveOnly;
        _steerOrders = hostOptions.SteerOrders;
        if (!_steerOrders)
        {
            SetDeskClosed(NoCommandOrdersThisRun); // a previous run's saved model orders wait for their life; with orders on (observe-only or not) nothing is held
        }
    }

    /// <summary>The stats root: <c>--autopilot-stats-dir</c> by the output-path rule, else <c>stats</c> beside the run folder; null (no record) when the option's path cannot be used.</summary>
    private string? StatsRoot(string? option, string steerFolder)
    {
        if (option is null)
        {
            return StatsRecord.DefaultRoot(steerFolder);
        }

        if (!Lifestone.Client.Diagnostics.OutputPaths.TryResolve(option, Diagnostics.ScreenshotWriter.RepositoryRoot, out var full, out var problem))
        {
            Log.Error(LogCategory, $"autopilot: --autopilot-stats-dir {problem}; no stats record is kept");
            return null;
        }

        return full;
    }

    /// <summary>One frame of the desk: opens it once the character has been in the world for <see cref="SteerOpenDelaySeconds"/> (the server must be on this computer), then answers what the spool read.</summary>
    private void TickSteer(IGameSessionView session, double delta)
    {
        if (_steerFolder is null)
        {
            return;
        }

        // Measured, not the engine's delta: with delta smoothing that is snapped to the refresh rate and hides a slow frame.
        var tick = System.Diagnostics.Stopwatch.GetTimestamp();
        var frameMs = _steerLastTick == 0 ? delta * 1000 : System.Diagnostics.Stopwatch.GetElapsedTime(_steerLastTick, tick).TotalMilliseconds;
        _steerLastTick = tick;
        NoteSteerFrame(session.Clock.Now, frameMs);
        if (_desk is null && !SteerOpenDue(session))
        {
            return;
        }

        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        var opening = _desk is null;
        try
        {
            if (_desk is null)
            {
                OpenSteer(session);
            }
            else if (!_desk.Open && SteerReopenDue(session))
            {
                ReopenSteer(session); // M7 slice S4: the one reopen after a fault (owner decision 8)
            }

            _desk?.Tick(session, _logic);
            if (_desk is { Open: false, ClosedByFault: true } faulted && !ReferenceEquals(faulted, _steerFaultNoted))
            {
                NoteDeskFault(faulted, faulted.ClosedWhy ?? "a fault", session.Clock.Now); // the spool gave up: the desk closed itself
            }
            else if (_desk is { Open: false })
            {
                StopSteerThread();
            }
        }
        catch (Exception e) when (LegFaultGuard.Guards(e))
        {
            Log.Error(LogCategory, $"autopilot steer: the desk faulted ({e.GetType().Name}: {e.Message}); the run carries on");
            var why = $"desk fault: {e.GetType().Name}";
            _desk?.Close(why, null);
            NoteDeskFault(_desk, why, session.Clock.Now); // a throw in the reopen itself is the desk's second fault
        }

        var ms = System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        if (opening)
        {
            _steerOpenMs = ms;
        }
        else if (ms > _steerWorstMs)
        {
            _steerWorstMs = ms;
        }
    }

    /// <summary>The desk's first work (its first status, its thread, the first use of the JSON code) stays out of the login, where every frame is already tight.</summary>
    private void NoteSteerFrame(double now, double ms)
    {
        _steerCamera?.NoteFrame(ms);
        _steerDoll?.NoteFrame(ms);
        _steerPriorFrameMs = ms;
        if (_desk is null && !double.IsNaN(_steerInWorldAt) && now - _steerInWorldAt >= SteerOpenDelaySeconds - SteerFrameWatchBeforeSeconds)
        {
            _steerWorstBeforeMs = Math.Max(_steerWorstBeforeMs, ms);
        }
        else if (_desk is not null && now - _steerOpenedAt <= SteerFrameWatchAfterSeconds)
        {
            _steerWorstAfterMs = Math.Max(_steerWorstAfterMs, ms);
        }
    }

    private bool SteerOpenDue(IGameSessionView session)
    {
        if (!Lifestone.Client.Session.RetailChecks.KeepAcrossLogins.InWorld(session))
        {
            _steerInWorldAt = double.NaN;
            return false;
        }

        if (double.IsNaN(_steerInWorldAt))
        {
            _steerInWorldAt = session.Clock.Now;
        }

        return session.Clock.Now - _steerInWorldAt >= SteerOpenDelaySeconds;
    }

    /// <summary>M7 slice S4: the closed desk's reopen is due (its delay passed) and the character is in the world, so the reopen's first work stays out of a login, as the first open's does.</summary>
    private bool SteerReopenDue(IGameSessionView session) => _steerReopen.Due(session.Clock.Now) && Lifestone.Client.Session.RetailChecks.KeepAcrossLogins.InWorld(session);

    /// <summary>
    /// M7 slice S4 (owner decision 8; the checklist's B28 and E17): a desk closed by a fault. Its thread stops and the runner holds the desk items not yet started (<c>held:desk-closed</c>; the active one finishes); the desk opens
    /// again once, <c>InstructionLimits.DeskReopenDelay</c> later. A fault after that, or one with no desk to hand over (the open itself), closes the desk for the process, and the runner's hold stays. The review: so does
    /// a fault whose spool thread did not stop within <see cref="SteerCloseMilliseconds"/> (two spool threads must never work one inbox), and the reopen reads the dead spool only after its thread stopped.
    /// </summary>
    /// <param name="desk">The desk that faulted, or null when it faulted before it existed.</param>
    /// <param name="why">The fault, in words.</param>
    /// <param name="now">The session's clock.</param>
    private void NoteDeskFault(OrderDesk? desk, string why, double now)
    {
        StopSteerThread(out var stopped);
        _steerFaultNoted = desk;
        _steerReopen.Faulted(now, stopped);
        if (desk is null || _steerReopen.ClosedForGood)
        {
            _steerFolder = null; // closed for the process: TickSteer returns at once from now on
            SetDeskClosed(stopped ? $"the desk faulted ({why}) and is closed for this run" : $"the desk faulted ({why}) and {SteerThreadLeft}");
            Log.Error(LogCategory, $"autopilot steer: the desk is closed for this run after {_steerReopen.Faults} fault(s){(stopped ? string.Empty : $" ({SteerThreadLeft}; it was given {SteerCloseMilliseconds} ms)")} (TODO(m7-desk-reopens): {_steerReopen.Reopens} reopen(s) a run); desk items not yet started wait held:desk-closed until their life ends");
        }
        else
        {
            SetDeskClosed($"the desk faulted ({why}); it opens again {_steerReopen.DelaySeconds:0} s after the fault");
            Log.Warn(LogCategory, $"autopilot steer: the desk opens again {_steerReopen.DelaySeconds:0} s after its fault (TODO(m7-desk-reopen-s); TODO(m7-desk-reopens): {_steerReopen.Reopens} reopen(s) a run); desk items not yet started wait held:desk-closed, the active one finishes");
        }
    }

    /// <summary>M7 slice S4: tells the runner why the desk cannot follow desk items now (null: it can again).</summary>
    private void SetDeskClosed(string? why)
    {
        if (_orders is { } orders)
        {
            orders.DeskClosed = why;
        }
    }

    private void OpenSteer(IGameSessionView session)
    {
        var folder = _steerFolder!;
        if (!OrderDesk.ServerIsLocal(session))
        {
            Log.Error(LogCategory, "autopilot steer: the session's server is not on this computer; no desk is opened");
            _steerFolder = null;
            SetDeskClosed(NoDeskThisRun + " (the session's server is not on this computer)");
            return;
        }

        SteerDiskFiles disk;
        try
        {
            disk = new SteerDiskFiles(folder);
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            Log.Error(LogCategory, $"autopilot steer: the run folder cannot be made ({e.GetType().Name}); no desk is opened");
            _steerFolder = null;
            SetDeskClosed(NoDeskThisRun + " (the run folder cannot be made)");
            return;
        }

        // M7 slice S4: the start sweep leaves the book's desk ids (decision E11), and the desk adopts the book's desk entries: it follows them again and posts each one's report once.
        var spool = new SteerSpool(disk, _steerClientStarted, keep: _orders?.BookDeskIds);
        _spool = spool;
        _steerCamera = new SteerCamera(this, System.IO.Path.Combine(folder, "shots"));
        _steerDoll = new SteerDoll(this, folder);
        if (_statsRoot is { } statsRoot)
        {
            _stats ??= new StatsRecord(new StatsFiles(statsRoot), GodotLogSink.Instance, statsRoot); // one a process, as the run tally: a reopened desk is handed it
        }

        _desk = NewDesk(spool, disk, folder, DeskHandover.FromEntries(_orders?.BookDeskEntries ?? []));
        _steerOpenedAt = session.Clock.Now;
        StartSteerThread(spool);
        Log.Info(LogCategory, "autopilot steer: the desk is open", ("folder", System.IO.Path.GetRelativePath(Diagnostics.ScreenshotWriter.RepositoryRoot, folder).Replace('\\', '/')), ("build", SteerBuild), ("observe_only", _steerObserveOnly), ("orders", _steerOrders), ("boot", _steerClientStarted.ToUnixTimeMilliseconds()), ("kept_ids", _orders?.BookDeskIds.Count ?? 0));
    }

    /// <summary>
    /// M7 slice S4 (decision E17): the desk's one reopen after a fault. The closed desk hands over what it followed (its orders, the ids it answered, its event and picture sequences); a new spool over new files makes no start
    /// sweep and treats the answered ids as duplicates; a new desk follows the same orders and goes on with the same sequences; a new thread with its own stop flag runs the same loop. The runner's desk items are released
    /// (in a run that takes no command orders they stay held). The review: the dead spool's writes it never made (<see cref="SteerSpool.Unwritten"/>) go to the new spool; they are read here, after its thread stopped
    /// (<see cref="NoteDeskFault"/> leaves no reopen otherwise).
    /// </summary>
    private void ReopenSteer(IGameSessionView session)
    {
        var folder = _steerFolder!;
        if (!OrderDesk.ServerIsLocal(session))
        {
            Log.Error(LogCategory, "autopilot steer: the session's server is not on this computer; the desk stays closed for this run");
            _steerFolder = null;
            SetDeskClosed("the desk is closed for this run (the session's server is not on this computer)");
            return;
        }

        _steerReopen.Reopened(); // spent first: a throw below is the desk's second fault, never a second reopen
        var handover = _desk!.Handover();
        _steerDoll?.Abandon(); // the handover ends its order by name; the next desk starts with no render under way
        var carry = _spool!.Unwritten(); // the dead spool's thread has stopped: what it never wrote is read once, now
        var disk = new SteerDiskFiles(folder);
        var spool = new SteerSpool(disk, _steerClientStarted, seen: handover.Answered, recover: false, carry: carry);
        _spool = spool;
        _desk = NewDesk(spool, disk, folder, handover);
        _steerOpenedAt = session.Clock.Now;
        StartSteerThread(spool);
        SetDeskClosed(_steerOrders ? null : NoCommandOrdersThisRun);
        Log.Info(LogCategory, "autopilot steer: the desk is open again after its fault (its one reopen)", ("faults", _steerReopen.Faults), ("answered_ids", handover.Answered.Count), ("carried_writes", carry.Writes.Count), ("carried_sweep_owed", !carry.Swept), ("events_seq", handover.EventsSeq), ("picture_seq", handover.PictureSeq), ("boot", _steerClientStarted.ToUnixTimeMilliseconds()));
    }

    /// <summary>The build's version, as the desk's picture names it.</summary>
    private static string SteerBuild => typeof(AutopilotHost).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";

    /// <summary>A desk over <paramref name="spool"/>, handed <paramref name="handover"/> (the book's desk entries at the first open, the closed desk's at a reopen).</summary>
    private OrderDesk NewDesk(SteerSpool spool, SteerDiskFiles disk, string folder, DeskHandover handover)
    {
        var margin = _jobOptions?.Buff?.RebuffMarginSeconds ?? BuffOptions.DefaultRebuffMarginSeconds;
        return new OrderDesk(spool, System.IO.Path.GetFileName(folder.TrimEnd('/', '\\')), SteerBuild, margin, _steerTimers, GodotLogSink.Instance, startedBy => Press(startedBy), disk.ReadOverlay(), WithdrawSteerPress, _steerObserveOnly, _steerCamera, _orders, _steerOrders, _steerClientStarted.ToUnixTimeMilliseconds(), handover: handover, stats: _stats, doll: _steerDoll, dollUi: new Lifestone.Client.RetailUi.Panels.SteerDollWindows(() => _ui?.Screens?.Flow.CurrentScreen as Lifestone.Client.RetailUi.Screens.GamePlayScreen));
    }

    /// <summary>The spool's thread, with its own stop flag (M7 slice S4: a reopen starts a second thread, so the flag is the loop's, never the host's, and an old loop's stop never stops the new one).</summary>
    private void StartSteerThread(SteerSpool spool)
    {
        var stop = new SteerLoopStop();
        _steerStop = stop;
        _steerThread = new Thread(() => SteerLoop(spool, stop)) { IsBackground = true, Name = "autopilot-steer" };
        _steerThread.Start();
    }

    /// <summary>Takes back a press the desk made that is still waiting for the journey's parts.</summary>
    private void WithdrawSteerPress()
    {
        if (_pressPending && _pendingStartedBy == OrderDesk.StartedBy)
        {
            (_pressPending, _pendingStartedBy, _pendingReason) = (false, null, null);
            Log.Info(LogCategory, "autopilot steer: the press waiting for the parts is taken back");
        }
    }

    private void SteerLoop(SteerSpool spool, SteerLoopStop stop)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var lastFlush = 0.0;
        try
        {
            while (!stop.Requested)
            {
                spool.Step(clock.Elapsed.TotalSeconds);
                _steerCamera?.SaveWaiting();
                _steerDoll?.SaveWaiting();
                if (clock.Elapsed.TotalSeconds - lastFlush >= LogFlushSeconds)
                {
                    lastFlush = clock.Elapsed.TotalSeconds;
                    FlushLogFromSpool();
                }

                Thread.Sleep(SteerTurnMilliseconds);
            }

            spool.Step(clock.Elapsed.TotalSeconds); // what the desk posted as it closed
            _steerCamera?.SaveWaiting();
            _steerDoll?.SaveWaiting();
            FlushLogFromSpool();
        }
        catch (Exception e) when (LegFaultGuard.Guards(e))
        {
            spool.Fail($"the spool's thread ended on {e.GetType().Name}: {e.Message}"); // the desk reads it and closes; an exception leaving a thread would end the process
        }
    }

    /// <summary>
    /// M7 slice S2: the log file's flush, on the spool's thread (it takes the log's file lock for one buffered write, so the game thread never pays for it). A flush that fails is
    /// noted once and the desk carries on: a full disk must not close steering.
    /// </summary>
    private void FlushLogFromSpool()
    {
        try
        {
            Log.FlushFile();
        }
        catch (Exception e) when (e is System.IO.IOException or ObjectDisposedException or UnauthorizedAccessException)
        {
            if (!_steerFlushFailed)
            {
                _steerFlushFailed = true;
                try
                {
                    // A warning flushes the same file, so on a full disk the note itself can throw: it is tried once and dropped, and the desk carries on either way.
                    Log.Warn(LogCategory, $"autopilot steer: the log flush on the spool's thread failed ({e.GetType().Name}); it is tried again every {LogFlushSeconds:0.#} s and not noted again");
                }
                catch (Exception again) when (again is System.IO.IOException or ObjectDisposedException or UnauthorizedAccessException)
                {
                    GD.PushWarning($"[autopilot steer] the log flush failed ({e.GetType().Name}) and so did its note ({again.GetType().Name})");
                }
            }
        }
    }

    private volatile bool _steerFlushFailed;

    private void StopSteerThread() => StopSteerThread(out _);

    /// <summary>
    /// Stops the spool's thread, waiting <see cref="SteerCloseMilliseconds"/> at most. M7 slice S4 (the review, host-threads#6): a thread that does not stop in that bound (a file call under way) is kept and named in the log,
    /// and <paramref name="stopped"/> is false while it lives, so no reopen starts a second spool thread beside it.
    /// </summary>
    private void StopSteerThread(out bool stopped)
    {
        _steerStop?.Request();
        if (_steerThread is { } thread)
        {
            if (!thread.Join(SteerCloseMilliseconds))
            {
                _steerThreadLeft = thread;
                Log.Warn(LogCategory, $"autopilot steer: the spool's thread did not stop within {SteerCloseMilliseconds} ms (a file call under way); it is left to end by itself, and no second spool thread starts while it lives");
            }

            _steerThread = null;
        }

        stopped = _steerThreadLeft is not { IsAlive: true };
    }

    /// <summary>M7 slice S4: one spool loop's stop flag (a reopen's thread gets its own; the host's old flag was never reset, so no second thread could run).</summary>
    private sealed class SteerLoopStop
    {
        private volatile bool _requested;

        /// <summary>True once the loop is asked to end.</summary>
        public bool Requested => _requested;

        /// <summary>Asks the loop to end after its turn.</summary>
        public void Request() => _requested = true;
    }

    private void CloseSteer()
    {
        try
        {
            if (_host?.Session is { } session)
            {
                _desk?.Close("the game is closing", session, fault: false);
            }
        }
        catch (Exception e) when (LegFaultGuard.Guards(e))
        {
            Log.Error(LogCategory, $"autopilot steer: closing the desk failed ({e.GetType().Name}: {e.Message})"); // the dial's own disposal comes next and must still run
        }

        if (_desk is not null)
        {
            Log.Info(LogCategory, "autopilot steer: the desk's cost on the game thread", ("open_ms", _steerOpenMs), ("worst_frame_ms", _steerWorstMs), ("whole_frame_worst_2s_before_open_ms", _steerWorstBeforeMs), ("whole_frame_worst_3s_after_open_ms", _steerWorstAfterMs));
        }

        _steerCamera?.LogCost();
        _steerDoll?.Abandon();
        StopSteerThread();
    }

    /// <summary>The <c>capture</c> order's camera: the read-back on the game thread, the PNG on the spool's thread, and what each cost.</summary>
    private sealed class SteerCamera(AutopilotHost host, string folder) : ISteerCamera
    {
        private readonly ConcurrentQueue<(SteerShot Shot, Image Image, string Path)> _waiting = new();
        private SteerShot? _unmeasured;
        private int _count;
        private double _readbackTotal;
        private double _readbackWorst;
        private double _frameWorst;
        private double _priorWorst;

        public SteerShot? Take(string name)
        {
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            Image? image;
            try
            {
                image = host.GetViewport().GetTexture()?.GetImage();
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException)
            {
                Log.Warn(LogCategory, $"autopilot steer: no frame could be read ({e.GetType().Name})");
                return null;
            }

            if (image is null || image.IsEmpty())
            {
                image?.Dispose();
                return null;
            }

            var readback = System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            var shot = new SteerShot(readback, host._steerPriorFrameMs, image.GetWidth(), image.GetHeight());
            _waiting.Enqueue((shot, image, System.IO.Path.Combine(folder, name + ".png")));
            _unmeasured = shot;
            _count++;
            _readbackTotal += readback;
            _readbackWorst = Math.Max(_readbackWorst, readback);
            _priorWorst = Math.Max(_priorWorst, host._steerPriorFrameMs);
            return shot;
        }

        /// <summary>Game thread, at the start of a frame: the frame just ended is the one that paid for a read-back made in it.</summary>
        public void NoteFrame(double milliseconds)
        {
            if (_unmeasured is { } shot)
            {
                shot.FrameMilliseconds = milliseconds;
                _frameWorst = Math.Max(_frameWorst, milliseconds);
                _unmeasured = null;
            }
        }

        /// <summary>The spool's thread.</summary>
        public void SaveWaiting()
        {
            while (_waiting.TryDequeue(out var job))
            {
                try
                {
                    System.IO.Directory.CreateDirectory(folder);
                    var error = job.Image.SavePng(job.Path);
                    if (error == Error.Ok)
                    {
                        job.Shot.MarkSaved();
                    }
                    else
                    {
                        job.Shot.MarkFailed($"saving the PNG answered {error}");
                    }
                }
                catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
                {
                    job.Shot.MarkFailed(e.GetType().Name);
                }
                finally
                {
                    job.Image.Dispose();
                }
            }
        }

        public void LogCost()
        {
            if (_count > 0)
            {
                Log.Info(LogCategory, "autopilot steer: the screenshots' cost on the game thread", ("captures", _count), ("readback_mean_ms", _readbackTotal / _count), ("readback_worst_ms", _readbackWorst), ("whole_frame_worst_with_capture_ms", _frameWorst), ("whole_frame_worst_before_capture_ms", _priorWorst));
            }
        }
    }

    /// <summary>
    /// The stats record's real files under the stats root (docs/autopilot-steer-contract.md, "The stats record"), written on the game thread: a summary is a temporary file flushed to the disk, then a move over the old one, so
    /// a crash leaves the last whole summary.
    /// </summary>
    private sealed class StatsFiles(string root) : IStatsStore
    {
        private static readonly System.Text.UTF8Encoding NoBom = new(encoderShouldEmitUTF8Identifier: false);

        public string? ReadSummary(string folder)
        {
            var path = System.IO.Path.Combine(root, folder, StatsRecord.SummaryFile);
            return System.IO.File.Exists(path) ? System.IO.File.ReadAllText(path, NoBom) : null;
        }

        public void ReplaceSummary(string folder, string json)
        {
            var dir = System.IO.Directory.CreateDirectory(System.IO.Path.Combine(root, folder)).FullName;
            var path = System.IO.Path.Combine(dir, StatsRecord.SummaryFile);
            var temporary = path + ".tmp";
            using (var stream = new System.IO.FileStream(temporary, System.IO.FileMode.Create, System.IO.FileAccess.Write, System.IO.FileShare.None))
            {
                stream.Write(NoBom.GetBytes(json));
                stream.Flush(flushToDisk: true);
            }

            System.IO.File.Move(temporary, path, overwrite: true);
        }

        public void AppendSample(string folder, string line)
        {
            var dir = System.IO.Directory.CreateDirectory(System.IO.Path.Combine(root, folder)).FullName;
            System.IO.File.AppendAllText(System.IO.Path.Combine(dir, StatsRecord.SamplesFile), line + "\n", NoBom);
        }
    }

    /// <summary>
    /// The steer folder's real files (the steer contract, section 2). Called only on the spool's thread, after the folders are made here. A replace is a temporary file, then a move over the old one, as <see cref="UserDataCheckpointStore"/> does it.
    /// </summary>
    private sealed class SteerDiskFiles : ISteerDisk
    {
        private readonly string _root;
        private readonly string _inbox;
        private readonly string _taken;
        private readonly string _outbox;

        public SteerDiskFiles(string root)
        {
            _root = root;
            _inbox = System.IO.Path.Combine(root, "inbox");
            _taken = System.IO.Path.Combine(root, "taken");
            _outbox = System.IO.Path.Combine(root, "outbox");
            System.IO.Directory.CreateDirectory(_inbox);
            System.IO.Directory.CreateDirectory(_taken);
            System.IO.Directory.CreateDirectory(_outbox);
            System.IO.Directory.CreateDirectory(System.IO.Path.Combine(root, "sheets"));
            System.IO.Directory.CreateDirectory(System.IO.Path.Combine(root, "shots"));
        }

        public IReadOnlyList<string> InboxNames() => [.. System.IO.Directory.EnumerateFiles(_inbox, "*.json").Select(p => System.IO.Path.GetFileName(p)!)];

        public long InboxSize(string name) => new System.IO.FileInfo(System.IO.Path.Combine(_inbox, name)).Length;

        public DateTimeOffset InboxWritten(string name) => new(System.IO.File.GetLastWriteTimeUtc(System.IO.Path.Combine(_inbox, name)), TimeSpan.Zero);

        public byte[] ReadInbox(string name) => System.IO.File.ReadAllBytes(System.IO.Path.Combine(_inbox, name));

        public void TakeInbox(string name) => System.IO.File.Move(System.IO.Path.Combine(_inbox, name), System.IO.Path.Combine(_taken, name), overwrite: true);

        public bool HasReport(string id) => System.IO.File.Exists(System.IO.Path.Combine(_outbox, id + ".json"));

        public void Replace(string path, string text)
        {
            var target = System.IO.Path.Combine(_root, path);
            var temporary = target + ".tmp";
            System.IO.File.WriteAllText(temporary, text);
            System.IO.File.Move(temporary, target, overwrite: true);
        }

        public void Append(string path, string text) => System.IO.File.AppendAllText(System.IO.Path.Combine(_root, path), text);

        public void SetAside(string path)
        {
            var source = System.IO.Path.Combine(_root, path);
            if (!System.IO.File.Exists(source))
            {
                return;
            }

            var target = source + ".aside";
            for (var n = 2; System.IO.File.Exists(target); n++)
            {
                target = source + ".aside" + n.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            System.IO.File.Move(source, target);
        }

        public IReadOnlyList<SteerReportStamp> ReportStamps() => [.. new System.IO.DirectoryInfo(_outbox).EnumerateFiles("*.json").Select(f => new SteerReportStamp(System.IO.Path.GetFileNameWithoutExtension(f.Name), new DateTimeOffset(f.LastWriteTimeUtc, TimeSpan.Zero)))];

        public void DeleteReport(string id) => System.IO.File.Delete(System.IO.Path.Combine(_outbox, id + ".json"));

        public string ReadReport(string id) => System.IO.File.ReadAllText(System.IO.Path.Combine(_outbox, id + ".json"));

        /// <summary>The overlay's text, read once on the game thread before the spool's thread starts; null when there is none or it cannot be read yet.</summary>
        public string? ReadOverlay()
        {
            try
            {
                var path = System.IO.Path.Combine(_root, SteerOverlay.FileName);
                return System.IO.File.Exists(path) ? System.IO.File.ReadAllText(path) : null;
            }
            catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }
    }
}
