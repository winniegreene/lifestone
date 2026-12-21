using System.Diagnostics;
using System.Text;
using Godot;
using Lifestone.Client.Avatars;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Game.Core;
using Lifestone.Game.World.ServerObjects;

namespace Lifestone.Game.Diagnostics;

/// <summary>
/// The soak's in-process line (M5 item 0 c3, <c>m5-memory-soak</c>; DoD 13): one INFO line <c>[soak] ws_mb=... private_mb=...</c> every
/// <c>--soak-line-s</c> seconds (default 60; 0 = none), so a run of a day leaves a time series of memory, collections, frames, the object
/// counts, the link, Godot's errors and the log size in <c>lifestone.log</c>, whatever happens to the run (the summaries that other systems
/// write at exit are lost to a timeout kill). The fields and their sources are cache/m5/longrun-risks.md section 4's table;
/// <see cref="SoakLineFormat"/> builds the line.
/// </summary>
/// <remarks>
/// <para>A child of the world beside <see cref="World.Objects.ObjectsSystem"/> (<c>ObjectsLayer.Install</c>). The frame path does one
/// <see cref="SoakFrameWindow.Add"/> and one clock read: no allocation. Everything else (the process, the collector, Godot's monitors, the
/// counts, the string) happens once per interval, into one reused <see cref="StringBuilder"/> and <see cref="SoakSnapshot"/>.</para>
/// <para>M6 16 Eperf2: the frame path also steps the <see cref="LongFrameWatch"/> with the frame's length (its reads of a few running totals, no allocation); a frame over 50 ms writes the
/// <c>[play] long frame</c> line, at most one every few seconds.</para>
/// <para>Play mode binds the session, the avatar set and the light table with <see cref="Bind"/>; until then (and in a scene without a session) their fields read
/// <c>n/a</c>. An exception while sampling or logging is logged once as an error and never reaches the frame.</para>
/// <para><c>kills</c>, <c>deaths</c> and <c>cycles</c> are the autopilot's (<see cref="BindAutopilot"/>, <see cref="SoakTallies"/>; M5 4 h1, <c>m5-soak-tallies</c>) and read <c>n/a</c> when none runs (logged once at the start).</para>
/// </remarks>
public partial class SoakLine : Node
{
    private const double Mb = 1024.0 * 1024.0;
    private const ulong SilenceSampleMilliseconds = 250;

    private readonly SoakSnapshot _snapshot = new();
    private readonly SoakFrameWindow _frames = new();
    private readonly FrameWallClock _frameClock = new();
    private readonly LongFrameWatch _longFrames = new(); // M6 16 Eperf2: a frame over 50 ms names what it was made of
    private readonly StringBuilder _builder = new(768);
    private double _intervalSeconds;
    private ulong _intervalMilliseconds;
    private ulong _nextLineAt;
    private ulong _nextSilenceSampleAt;
    private double _silenceMaxSeconds;
    private bool _silenceSeen;
    private bool _failureLogged;
    private GameSession? _session;
    private Func<AvatarSet?>? _avatars;
    private ObjectLightTable? _lightTable;
    private AutopilotScenario? _autopilot;
    private Lifestone.Client.Caching.IResourceCacheStats? _textures;
    private Lifestone.Client.Caching.IResourceCacheStats? _meshes;

    /// <summary>The seconds between two lines (0 = none).</summary>
    public double IntervalSeconds => _intervalSeconds;

    /// <summary>Lines written so far.</summary>
    public int Lines { get; private set; }

    /// <summary>Starts the clock: the first line comes <paramref name="intervalSeconds"/> from now. 0 or less turns the node off.</summary>
    /// <param name="intervalSeconds"><c>--soak-line-s</c>.</param>
    public void Configure(double intervalSeconds)
    {
        _intervalSeconds = Math.Max(0.0, intervalSeconds);
        _intervalMilliseconds = (ulong)Math.Max(1.0, _intervalSeconds * 1000.0);
        _nextLineAt = Time.GetTicksMsec() + _intervalMilliseconds;
        _nextSilenceSampleAt = 0;
        _silenceMaxSeconds = 0.0;
        _silenceSeen = false;
        _frames.Reset();
        SetProcess(_intervalSeconds > 0.0);
        if (_intervalSeconds > 0.0 && IsInsideTree())
        {
            FramePhases.HookDraw(GetTree());
        }
    }

    /// <summary>Gives the line its play-mode sources: the live session, the avatar set (a function: a log off builds a new one), and the object light table. Any may be null.</summary>
    /// <param name="session">The session.</param>
    /// <param name="avatars">The current avatar set.</param>
    /// <param name="lightTable">The light table.</param>
    public void Bind(GameSession? session, Func<AvatarSet?>? avatars, ObjectLightTable? lightTable)
    {
        _session = session;
        _avatars = avatars;
        _lightTable = lightTable;
    }

    /// <summary>Gives the line the autopilot whose kills, deaths and cycles it reports (null: they read n/a). A host binds it when its autopilot starts; reading is three integer reads a sample.</summary>
    /// <param name="autopilot">The running autopilot, or null.</param>
    public void BindAutopilot(AutopilotScenario? autopilot) => _autopilot = autopilot;

    /// <summary>M5 7 P7d (D139 row e): the render caches whose counts and bytes the line reports (null: n/a). Reading is a few property reads a sample.</summary>
    /// <param name="textures">The texture cache's statistics.</param>
    /// <param name="meshes">The mesh cache's statistics.</param>
    public void BindCaches(Lifestone.Client.Caching.IResourceCacheStats? textures, Lifestone.Client.Caching.IResourceCacheStats? meshes)
    {
        _textures = textures;
        _meshes = meshes;
    }

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always; // a paused tree is still part of the soak
        SetProcess(_intervalSeconds > 0.0);
        if (_intervalSeconds > 0.0)
        {
            FramePhases.HookDraw(GetTree()); // M6 16 Eperf2: the draw's share of a frame and the engine's after it, for the long-frame line
            Log.Info(
                SoakLineFormat.Category,
                "soak line on",
                ("every_s", _intervalSeconds),
                ("todo_na", string.Join(',', SoakLineFormat.Todo.Select(t => t.Field + ":" + t.Todo))),
                ("godot_errors", GodotErrorLogger.Installed ? "counted" : "n/a TODO(m5-soak-godot-errors)"));
        }
    }

    public override void _ExitTree() => FramePhases.UnhookDraw();

    public override void _Process(double delta)
    {
        try
        {
            var frameMs = _frameClock.Next((long)Engine.GetProcessFrames(), delta * 1000.0); // M6 14 hub plan: the wall time between frames; the engine's delta does not show a long hold
            var now = Time.GetTicksMsec();
            _longFrames.Step(frameMs, now, _autopilot); // M6 16 Eperf2: the long-frame line, at most one every few seconds
            // Step closes the phase counters for the frame we just timed.
            _frames.Add(frameMs, FramePhases.Times.Closed(FramePhase.Draw) * 1000.0 / Stopwatch.Frequency);
            if (now >= _nextSilenceSampleAt)
            {
                _nextSilenceSampleAt = now + SilenceSampleMilliseconds;
                if ((_session as Lifestone.Client.Session.Contracts.IGameSessionView)?.SecondsSinceLastServerPacket is { } silence)
                {
                    _silenceSeen = true;
                    _silenceMaxSeconds = Math.Max(_silenceMaxSeconds, silence);
                }
            }

            if (now >= _nextLineAt)
            {
                _nextLineAt = now + _intervalMilliseconds;
                WriteLine();
            }
        }
        catch (Exception ex)
        {
            // Never the frame's problem: logged once, and the next interval tries again.
            if (!_failureLogged)
            {
                _failureLogged = true;
                Log.Error(SoakLineFormat.Category, $"the soak line threw ({ex.GetType().Name}: {ex.Message}); logged once, the frame goes on", ("stack", ex.StackTrace));
            }
        }
    }

    private void WriteLine()
    {
        var s = _snapshot;
        using (var process = Process.GetCurrentProcess())
        {
            s.WsMb = process.WorkingSet64 / Mb;
            s.PrivateMb = process.PrivateMemorySize64 / Mb;
        }

        var info = GC.GetGCMemoryInfo(GCKind.Any);
        s.ManagedMb = GC.GetTotalMemory(false) / Mb;
        s.CommittedMb = info.TotalCommittedBytes / Mb;
        s.FragMb = info.FragmentedBytes / Mb;
        s.LohMb = info.GenerationInfo.Length > 3 ? info.GenerationInfo[3].SizeAfterBytes / Mb : null; // generation 3 is the large object heap
        s.Gen0 = GC.CollectionCount(0);
        s.Gen1 = GC.CollectionCount(1);
        s.Gen2 = GC.CollectionCount(2);
        s.GcPauseMs = GC.GetTotalPauseDuration().TotalMilliseconds;

        s.StaticMb = OS.GetStaticMemoryUsage() / Mb;
        s.VideoMb = RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.VideoMemUsed) / Mb;
        s.TexMb = RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TextureMemUsed) / Mb;
        s.Nodes = (long)Performance.GetMonitor(Performance.Monitor.ObjectNodeCount);
        s.Orphans = (long)Performance.GetMonitor(Performance.Monitor.ObjectOrphanNodeCount);
        s.Resources = (long)Performance.GetMonitor(Performance.Monitor.ObjectResourceCount);

        var session = _session;
        s.Objects = session?.State.Objects.Count;
        s.CullPending = session?.Cull.Pending; // M5 0 fix 0-R11: what 0-R1's ghosts would show in the 24 h series
        s.Culled = session?.Cull.Culled;
        s.Phase = session?.State.Phase.ToString();
        s.Reconnects = session?.Reconnects;
        s.TickMs = session?.LastTickMs;
        s.PumpMsgs = session?.LastPumpMessages;
        if (session is null)
        {
            s.Sent = s.Recv = s.Resends = s.Naks = s.Dup = s.Gaps = null;
            s.LossPct = null;
        }
        else
        {
            var link = session.Link;
            s.Sent = link.PacketsSent;
            s.Recv = link.PacketsReceived;
            s.Resends = link.Resends;
            s.Naks = link.NaksSent;
            s.Dup = link.DuplicatesDropped;
            s.Gaps = link.GapSkips;
            s.LossPct = link.LossPercent;
        }

        s.SilenceMaxS = _silenceSeen ? _silenceMaxSeconds : null;

        if (_avatars?.Invoke() is { } avatars)
        {
            var all = avatars.All;
            var inCell = 0;
            for (var i = 0; i < all.Count; i++)
            {
                if (all[i].Body.InCell)
                {
                    inCell++;
                }
            }

            s.Avatars = all.Count;
            s.InCell = inCell;
        }
        else
        {
            s.Avatars = null;
            s.InCell = null;
        }

        s.LightRows = _lightTable?.InUse;
        s.FrameMaxMs = _frames.Max;
        s.FrameP99Ms = _frames.P99();
        s.Over50 = _frames.Over50;
        s.Over75 = _frames.Over75;
        s.Frames = _frames.Frames; // M6 16 Eperf: the interval's frame count and mean frame, the line's last two fields
        s.FrameMeanMs = _frames.Mean;
        SoakTallies.Read(s, _autopilot); // M5 4 h1: n/a unless an autopilot is bound
        s.TexCacheCount = _textures?.Count; // M5 7 P7d (D139 rows e, f): the render caches, the arrival trims and the orphans
        s.TexCacheMb = _textures is { } textures ? textures.TotalBytes / Mb : null;
        s.TexIdleMb = _textures is { } idle ? idle.IdleBytes / Mb : null;
        s.MeshCacheCount = _meshes?.Count;
        s.MeshCacheMb = _meshes is { } meshes ? meshes.TotalBytes / Mb : null;
        s.CacheTrims = Lifestone.Client.Rendering.ArrivalCacheTrim.Trims;
        s.OrphansDropped = session?.Cull.OrphansDropped;
        s.GodotErrors = GodotErrorLogger.Installed ? GodotErrorLogger.Count : null;
        s.LogBytes = Log.FileLength();

        _builder.Clear();
        SoakLineFormat.Append(_builder, s);
        Log.Info(SoakLineFormat.Category, _builder.ToString());
        // Keep the soak schema stable. One summary per interval also covers the hitches below the long-frame gate.
        Log.Info("play", "frame pacing", ("frames", _frames.Frames), ("over_20_ms", _frames.Over20),
            ("over_33_33_ms", _frames.OverTwoRefreshes), ("over_20_with_draw_over_16_67_ms", _frames.SlowDraws));
        Lines++;
        _frames.Reset();
        _silenceMaxSeconds = 0.0;
        _silenceSeen = false;
    }
}
