using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Grounds;
using Lifestone.Data.Dat;

namespace Lifestone.Client.Session.Rating;

/// <summary>
/// The rating's tables and ground maps for any reader, with <c>--rating-in-play</c> on or off (docs/rating.md, "In play"). The tables are made once on the thinking thread; a map's first build runs on a below-normal thread of its own,
/// since it takes seconds and a walk's plan must not wait behind it (docs/thinking-thread.md, "The loads"). It asks nothing of the game thread and holds no decision.
/// </summary>
public sealed class RatingDesk
{
    private readonly DatSet _dats;
    private readonly string _account;
    private readonly ILogSink _log;
    private readonly Func<string, Action, Task> _run;
    private readonly Func<string, Action, Task> _load;
    private readonly Func<bool> _busy;
    private readonly TimeProvider _clock;
    private readonly RatedGroundMaps _maps;
    private readonly object _gate = new();
    private volatile RatingTables? _tables;
    private Task? _making;
    private (int Maps, double Milliseconds) _built;

    /// <summary>Creates it.</summary>
    /// <param name="dats">The player's dats.</param>
    /// <param name="mapStore">Where the maps are kept (the app's user data), or null to keep none.</param>
    /// <param name="accountName">Her account, for her formulas' tapers.</param>
    /// <param name="log">The log.</param>
    /// <param name="run">Hands a job to the thinking thread (<c>ThinkingThread.Run</c>).</param>
    /// <param name="load">Runs a long load on a below-normal thread of its own (<c>LowPriorityWork.Run</c>): a map's first build.</param>
    /// <param name="busy">True while the thinking thread has work: the tables wait for it to be free.</param>
    /// <param name="clock">Times the jobs for their log lines.</param>
    public RatingDesk(DatSet dats, IRatingStore? mapStore, string accountName, ILogSink log, Func<string, Action, Task> run, Func<string, Action, Task> load, Func<bool> busy, TimeProvider clock)
    {
        (_dats, _account, _log, _run, _load, _busy, _clock) = (dats ?? throw new ArgumentNullException(nameof(dats)), accountName, log ?? throw new ArgumentNullException(nameof(log)), run ?? throw new ArgumentNullException(nameof(run)), load ?? throw new ArgumentNullException(nameof(load)), busy ?? throw new ArgumentNullException(nameof(busy)), clock ?? throw new ArgumentNullException(nameof(clock)));
        _maps = new RatedGroundMaps(dats, mapStore, clock);
    }

    /// <summary>The tables, or null until they are made (<see cref="MakeTables"/>).</summary>
    public RatingTables? Tables => _tables;

    /// <summary>True while the thinking thread has work.</summary>
    public bool Busy => _busy();

    /// <summary>How many maps were built from the dats, and their summed time.</summary>
    public (int Maps, double Milliseconds) Built
    {
        get
        {
            lock (_gate)
            {
                return _built;
            }
        }
    }

    /// <summary>
    /// Hands the tables' making to the thinking thread, on the game thread: the job, or the one already running; null when the tables are made or the thinking thread is busy (ask again on a later frame).
    /// A failed job is given up, and the next ask makes another.
    /// </summary>
    public Task? MakeTables()
    {
        if (_tables is not null)
        {
            return null;
        }

        if (_making is { IsCompleted: false } running)
        {
            return running;
        }

        if (_busy())
        {
            return null;
        }

        _log.Info(RatingPlay.LogCategory, "rating-pick: the rating's tables are being made on the thinking thread");
        return _making = _run("rating tables", () =>
        {
            var made = RatingTables.FromDats(_dats, _account, _clock);
            _log.Info(RatingPlay.LogCategory, "rating-pick: " + made.Line);
            _tables = made;
        });
    }

    /// <summary>Hands a named job to the thinking thread (the outfit search's exact scores); it runs once the jobs before it are done.</summary>
    /// <param name="name">The job's name for the log.</param>
    /// <param name="job">The job: it reads nothing of the live state.</param>
    public Task Think(string name, Action job) => _run(name, job ?? throw new ArgumentNullException(nameof(job)));

    /// <summary>Hands one ground's map to a below-normal thread of its own; <paramref name="then"/> gets it there.</summary>
    /// <param name="ground">The ground.</param>
    /// <param name="then">What to do with the map, on that thread, or null.</param>
    public Task LoadMap(HuntingGround ground, Action<GroundMapRead>? then = null)
    {
        ArgumentNullException.ThrowIfNull(ground);
        return _load("rating map " + ground.Key, () =>
        {
            var map = Map(ground);
            then?.Invoke(map);
        });
    }

    /// <summary>One ground's map, read from the user data or this run's memory, or built. Never on the game thread: a first build takes seconds.</summary>
    /// <param name="ground">The ground.</param>
    public GroundMapRead Map(HuntingGround ground)
    {
        ArgumentNullException.ThrowIfNull(ground);
        var map = _maps.For(ground);
        if (map.Built)
        {
            lock (_gate)
            {
                _built = (_built.Maps + 1, _built.Milliseconds + map.Milliseconds);
            }
        }

        if (map.Built || map.Map is null || map.Milliseconds > 0)
        {
            _log.Info(RatingPlay.LogCategory, "rating-pick: map: " + map.Line);
        }

        return map;
    }
}
