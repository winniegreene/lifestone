using System.Text.Json;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Threat;

namespace Lifestone.Client.Session.Autopilot.Steer;

/// <summary>The scenario counts the run tally sums: the cycles ended and the tallies of the ended cycles plus the cycle in progress.</summary>
/// <param name="Cycles">The cycles ended (<see cref="AutopilotScenario.Cycles"/>).</param>
/// <param name="Deaths">The deaths.</param>
/// <param name="Retreats">The retreats.</param>
/// <param name="Trips">The logistics trips.</param>
/// <param name="SpentXp">The experience spent on the trips.</param>
public readonly record struct SteerRunCounts(int Cycles, int Deaths, int Retreats, int Trips, long SpentXp)
{
    /// <summary>The counts of <paramref name="scenario"/>: <see cref="AutopilotScenario.Totals"/> plus <see cref="AutopilotScenario.CycleTally"/>, as the event stream sums them, the deaths from <see cref="AutopilotScenario.DeathsNow"/>.</summary>
    /// <param name="scenario">The scenario.</param>
    public static SteerRunCounts Of(AutopilotScenario scenario)
    {
        ArgumentNullException.ThrowIfNull(scenario);
        var (t, c) = (scenario.Totals, scenario.CycleTally);
        return new SteerRunCounts(scenario.Cycles, scenario.DeathsNow, t.Retreats + c.Retreats, t.Trips + c.Trips, t.SpentXp + c.SpentXp);
    }
}

/// <summary>
/// The live picture's <c>run_tally</c> block (docs/autopilot-steer-contract.md, "status.json") and the HUD's kills and deaths: what this game process did since the dial's first frame with a session. The dial owns the one
/// tally (<see cref="AutopilotHostLogic.TickPace"/>), so every desk of the process, a reopened one too, reads the same. Every count is a sum of rises only, so a source that starts again from 0 loses nothing and never counts
/// down: the scenario's tallies (a rung move builds a new scenario, a hand-back carries its tallies into one) and the bus's kill count (a new session's bus counts from 0).
/// </summary>
/// <remarks>
/// <c>kills</c> counts the server's kill notices (GameEvent 0x01AD KillerNotification, <see cref="PlayerKilledSomething"/>; ACE's WorldObjects/Creature_Death.cs sends one to the player who lands the killing blow), read from the bus's
/// own publish count. That count is exact at once, the open fight's kills included, and runs while no desk is open. <see cref="AutopilotHostLogic.RunKills"/> is not used: a fight's kills are added to the cycle
/// before the fight leaves <see cref="AutopilotScenario.CurrentRun"/>, so its sum can dip after a double count, and a sum of rises would count those kills twice.
/// </remarks>
public sealed class SteerRunTally(DateTimeOffset startedUtc)
{
    private object? _scenario;
    private AutopilotScenario? _held;
    private SteerRunCounts _counts;
    private long _killNotices = -1;
    private long _xpNow;

    /// <summary>When the dial first ran a frame with a session in this process.</summary>
    public DateTimeOffset StartedUtc { get; } = startedUtc;

    /// <summary>The cycles ended.</summary>
    public int Cycles { get; private set; }

    /// <summary>The kill notices.</summary>
    public long Kills { get; private set; }

    /// <summary>The deaths.</summary>
    public int Deaths { get; private set; }

    /// <summary>The retreats.</summary>
    public int Retreats { get; private set; }

    /// <summary>The logistics trips.</summary>
    public int Trips { get; private set; }

    /// <summary>The experience spent on the trips.</summary>
    public long SpentXp { get; private set; }

    /// <summary>The total experience when she was first seen with a level; null before.</summary>
    public long? XpStart { get; private set; }

    /// <summary>Her level then.</summary>
    public int? LevelStart { get; private set; }

    /// <summary>Her pyreals then.</summary>
    public long? PyrealsStart { get; private set; }

    /// <summary>The experience gained since <see cref="XpStart"/>, never negative; null before it.</summary>
    public long? XpGained => XpStart is { } start ? Math.Max(0, _xpNow - start) : null;

    /// <summary>When the last counted kill's notice came; null before one.</summary>
    public DateTimeOffset? LastKillUtc { get; private set; }

    /// <summary>The last counted kill's notice; null before one.</summary>
    public string? LastKill { get; private set; }

    /// <summary>
    /// The feed, once a frame: the scenario the dial holds and her sheet. A scenario the dial replaced is read once more first, so what it counted in its last frame is not lost. A second call in a frame adds nothing.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="logic">The dial.</param>
    /// <param name="utc">The time.</param>
    public void Observe(IGameSessionView session, AutopilotHostLogic logic, DateTimeOffset utc)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(logic);
        var scenario = logic.Scenario;
        if (_held is { } old && !ReferenceEquals(old, scenario))
        {
            Tallies(old, SteerRunCounts.Of(old));
        }

        Tallies(scenario, scenario is null ? default : SteerRunCounts.Of(scenario));
        _held = scenario;

        var q = session.State.Self.Qualities;
        ObserveDeaths(session.Events, session.Events.Count<PlayerDied>(),
            q.IsKnown ? q.TryGetInt(Scenarios.DeathTally.NumDeathsProperty, out var lifetime) ? lifetime : 0 : null);
        var board = ThreatBoard.For(session);
        var now = session.Clock.Now;
        DateTimeOffset? lastKillUtc = double.IsFinite(board.LastKillAt) ? utc.AddSeconds(-(now - board.LastKillAt)) : null; // the board keeps session-clock seconds
        Character(q.IsKnown ? AutopilotHostLogic.LevelOf(session) : 0, q.TotalExperience, PurseView.Coin(session.State) is >= 0 and var coin ? coin : null, session.Events.Count<PlayerKilledSomething>(), lastKillUtc, board.LastKillText.Length == 0 ? null : board.LastKillText);
    }

    private object? _deathBus;
    private long _notices;
    private int? _lifetimeBaseline;
    private int _noticeDeaths;

    // The event precedes the property update. They are two views of the same
    // deaths. Keep both high-water marks across scenario and session changes.
    internal void ObserveDeaths(object bus, long notices, int? lifetime)
    {
        if (!ReferenceEquals(bus, _deathBus))
        {
            _deathBus = bus;
            _notices = 0;
        }

        _noticeDeaths += (int)Math.Max(0, notices - _notices);
        _notices = notices;
        if (lifetime is { } total)
        {
            _lifetimeBaseline ??= Math.Max(0, total - _noticeDeaths);
            Deaths = Math.Max(Deaths, total - _lifetimeBaseline.Value);
        }

        Deaths = Math.Max(Deaths, _noticeDeaths);
    }

    /// <summary>The scenario's counts: their rises are added while <paramref name="scenario"/> is the one seen last; a different one (or none) is a new baseline and adds nothing.</summary>
    /// <param name="scenario">The scenario counted, by reference; null with none.</param>
    /// <param name="counts">Its counts now.</param>
    public void Tallies(object? scenario, in SteerRunCounts counts)
    {
        if (!ReferenceEquals(scenario, _scenario))
        {
            (_scenario, _counts) = (scenario, counts);
            return;
        }

        if (scenario is null)
        {
            return;
        }

        Cycles += Rise(_counts.Cycles, counts.Cycles);
        Retreats += Rise(_counts.Retreats, counts.Retreats);
        Trips += Rise(_counts.Trips, counts.Trips);
        SpentXp += Math.Max(0, counts.SpentXp - _counts.SpentXp);
        _counts = counts;
    }

    /// <summary>Her sheet: the start values when she is first seen with a level (the pyreals at the first read coin), the experience now, and the rise of the kill notices (a count that fell is a new bus: a new baseline).</summary>
    /// <param name="level">Her level; 0 while the server has not said.</param>
    /// <param name="xpTotal">Her total experience.</param>
    /// <param name="pyreals">Her pyreals, or null while the coin is unread.</param>
    /// <param name="killNotices">The kill notices the bus has published.</param>
    /// <param name="lastKillUtc">When the newest kill notice came, or null.</param>
    /// <param name="lastKill">Its text, or null.</param>
    public void Character(int level, long xpTotal, long? pyreals, long killNotices, DateTimeOffset? lastKillUtc, string? lastKill)
    {
        if (XpStart is null && level >= 1)
        {
            (XpStart, LevelStart) = (xpTotal, level);
        }

        if (PyrealsStart is null && level >= 1)
        {
            PyrealsStart = pyreals;
        }

        if (level >= 1)
        {
            _xpNow = xpTotal;
        }

        if (_killNotices >= 0 && killNotices > _killNotices)
        {
            Kills += killNotices - _killNotices;
            (LastKillUtc, LastKill) = (lastKillUtc, lastKill);
        }

        _killNotices = killNotices;
    }

    /// <summary>Writes the <c>run_tally</c> block.</summary>
    /// <param name="w">The writer.</param>
    /// <param name="utc">The picture's time.</param>
    /// <param name="autopilotSeconds">The dial's run seconds (<see cref="AutopilotScenario.SecondsUsed"/>, carried across rung moves), or null with no scenario.</param>
    public void Write(Utf8JsonWriter w, DateTimeOffset utc, double? autopilotSeconds)
    {
        ArgumentNullException.ThrowIfNull(w);
        w.WriteStartObject("run_tally"); // not "run": that key is the run folder's name
        w.WriteString("started_utc", SteerJson.Utc(StartedUtc));
        w.WriteNumber("seconds", Math.Round(Math.Max(0, (utc - StartedUtc).TotalSeconds), 1));
        if (autopilotSeconds is { } used)
        {
            w.WriteNumber("autopilot_seconds", Math.Round(used, 1));
        }
        else
        {
            w.WriteNull("autopilot_seconds");
        }

        w.WriteNumber("cycles", Cycles);
        w.WriteNumber("kills", Kills);
        w.WriteNumber("deaths", Deaths);
        w.WriteNumber("retreats", Retreats);
        w.WriteNumber("trips", Trips);
        w.WriteNumber("spent_xp", SpentXp);
        Nullable(w, "xp_start", XpStart);
        Nullable(w, "xp_gained", XpGained);
        Nullable(w, "level_start", LevelStart);
        Nullable(w, "pyreals_start", PyrealsStart);
        w.WriteString("last_kill_utc", LastKillUtc is { } at ? SteerJson.Utc(at) : null);
        w.WriteString("last_kill", LastKill);
        w.WriteEndObject();
    }

    private static int Rise(int was, int now) => Math.Max(0, now - was);

    private static void Nullable(Utf8JsonWriter w, string name, long? value)
    {
        if (value is { } v)
        {
            w.WriteNumber(name, v);
        }
        else
        {
            w.WriteNull(name);
        }
    }
}
