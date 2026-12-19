using Lifestone.Client.Diagnostics;
using Lifestone.Client.Scheduling;
using Lifestone.Client.Session.Grounds;
using Lifestone.Data.Dat;

namespace Lifestone.Client.Session.Rating;

/// <summary>
/// Shares the rating tables and maps with the outfit search. Each rating job runs on its own
/// below-normal thread so a walk can start while a pick is in progress (docs/thinking-thread.md, "The loads").
/// </summary>
public sealed class RatingDesk
{
    private readonly DatSet _dats;
    private readonly string _account;
    private readonly ILogSink _log;
    private readonly Func<string, Action, Task> _think;
    private readonly Func<string, Action, Task> _load;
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
    /// <param name="think">The thinking thread for outfit searches.</param>
    /// <param name="clock">Times the jobs for their log lines.</param>
    /// <param name="load">Schedules rating work. Tests can run it synchronously.</param>
    public RatingDesk(DatSet dats, IRatingStore? mapStore, string accountName, ILogSink log, Func<string, Action, Task> think, TimeProvider clock, Func<string, Action, Task>? load = null)
    {
        _dats = dats ?? throw new ArgumentNullException(nameof(dats));
        _account = accountName;
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _think = think ?? throw new ArgumentNullException(nameof(think));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _load = load ?? ((name, work) => LowPriorityWork.Run<object?>(name, () => { work(); return null; }));
        _maps = new RatedGroundMaps(dats, mapStore, clock);
    }

    /// <summary>The tables, or null until they are made (<see cref="MakeTables"/>).</summary>
    public RatingTables? Tables => _tables;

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
    /// Called on the game thread. Reuse the current job until it finishes. A later request can retry a failed build.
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

        _log.Info(RatingPlay.LogCategory, "rating-pick: the rating's tables are being made on their own thread");
        return _making = _load("rating tables", () =>
        {
            var made = RatingTables.FromDats(_dats, _account, _clock);
            _log.Info(RatingPlay.LogCategory, "rating-pick: " + made.Line);
            _tables = made;
        });
    }

    /// <summary>Hands a named job to the thinking thread (the outfit search's exact scores); it runs once the jobs before it are done.</summary>
    /// <param name="name">The job's name for the log.</param>
    /// <param name="job">The job: it reads nothing of the live state.</param>
    public Task Think(string name, Action job) => _think(name, job ?? throw new ArgumentNullException(nameof(job)));

    internal Task RunPick(Action pick) => _load("rating pick", pick);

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
