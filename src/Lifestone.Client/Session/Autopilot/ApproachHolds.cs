using System.Collections.Concurrent;
using Lifestone.Client.Session.Scenarios;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// The grounds held back this process, the one store of them: a way out's approach holds, a ground that failed her (<see cref="GroundFailure"/>) and a ground held at launch. The rungs' move-on and every way out read it
/// (<see cref="RungAsk.AheadHeld"/>), so no run takes a held ground back and loops. It lives in <see cref="AutopilotOptions.ApproachHolds"/>, which the host's restarts share; a plain journey's facts keep their own.
/// </summary>
public sealed class ApproachHolds
{
    private readonly ConcurrentDictionary<string, string> _held = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, GiveUpRecord> _givenUp = new(StringComparer.Ordinal);
    private readonly ConcurrentQueue<string> _news = new();
    private readonly ConcurrentDictionary<string, double> _restUntil = new(StringComparer.Ordinal);

    // A retreat moves the ladder to another ground and replaces the scenario. Keep the
    // one observed loss beside the cooldown, for this launch only. Only the fight
    // thread reads it. The room still checks the player, level, route and group.
    private FightScenario.LostRoom? _lostRoom;

    internal void RememberLostRoom(FightScenario.LostRoom? room) => _lostRoom = room;

    internal FightScenario.LostRoom? RetryRoom()
    {
        if (_lostRoom is { } room && (room.Used || Clock() >= room.Until))
        {
            _lostRoom = null;
        }

        return _lostRoom;
    }

    // Give the encounter generators time to repopulate while hunting elsewhere.
    // This is not a failed approach, retreat or calibration miss.
    internal void RestHunt(string key) => _restUntil[key] = Clock() + 300;

    internal bool Resting(string key) => _restUntil.TryGetValue(key, out var until) && Clock() < until;

    private sealed class GiveUpRecord(string why, double until, GroundFailure kind)
    {
        public string Why { get; } = why;

        public double Until { get; } = until;

        public GroundFailure Kind { get; } = kind;

        public int Missed; // 1 once the calibration miss of this give-up was taken (TakeMiss)
    }

    /// <summary>
    /// The session clock a give-up runs on (docs/session.md section 213.4): the autopilot sets it to its own, and the host's restarts share the one session clock. Unset it reads 0, where a give-up stands until something sets a
    /// clock.
    /// </summary>
    public Func<double> Clock { get; set; } = static () => 0;

    /// <summary>M6 sprint (the owner, 2026-11-18): the vitae burn after a death and its owed corpse (<see cref="VitaeBurn"/>), one a process like the holds, so the ladder's restarts carry it.</summary>
    public VitaeBurn Vitae { get; } = new();

    /// <summary>
    /// Gives a ground up for one buff cycle (docs/session.md section 213.4): a failure to reach or hold it, whatever its kind (<see cref="GroundFailure"/>), which outweighs a way out's price. While a give-up stands the first
    /// reason and the first kind stand.
    /// </summary>
    /// <param name="groundKey">The ground.</param>
    /// <param name="why">The measure, the retreat or the death, in words.</param>
    /// <param name="overReport">True when it holds under <c>gates = ignore</c> too (<see cref="OverReportOf"/>).</param>
    /// <param name="kind">How the ground failed her.</param>
    public void GiveUp(string groundKey, string why, bool overReport = false, GroundFailure kind = GroundFailure.TripOutRetreat)
    {
        if (GivenUpOf(groundKey) is null)
        {
            _overReport.TryRemove(groundKey, out _); // a lapsed give-up's mark does not ride on this one
            _givenUp[groundKey] = new GiveUpRecord(why, Clock() + SetAsides.CycleSeconds, kind);
            if (LaunchHeldOf(groundKey) is null)
            {
                _news.Enqueue(groundKey);
            }
        }

        if (overReport)
        {
            _overReport.TryAdd(groundKey, why);
        }
    }

    /// <summary>Why <paramref name="groundKey"/> was given up (<see cref="GiveUp"/>), while that stands, or null. A ground held at launch alone is not given up.</summary>
    /// <param name="groundKey">The ground.</param>
    public string? GivenUpOf(string groundKey) => _givenUp.TryGetValue(groundKey, out var a) && Clock() < a.Until ? a.Why : null;

    /// <summary>How <paramref name="groundKey"/> failed her, while its give-up stands, or null.</summary>
    /// <param name="groundKey">The ground.</param>
    public GroundFailure? KindOf(string groundKey) => _givenUp.TryGetValue(groundKey, out var a) && Clock() < a.Until ? a.Kind : null;

    /// <summary>
    /// Why <paramref name="groundKey"/> was given up for a reason her corpse's way does not share, or null: a death's give-up stands for the way out and the ladder, but the trip for the body she left there is not held by it.
    /// </summary>
    /// <param name="groundKey">The ground.</param>
    public string? GivenUpOfBeforeCorpse(string groundKey) => KindOf(groundKey) == GroundFailure.Death ? null : GivenUpOf(groundKey);

    /// <summary>
    /// The kind and the reason of <paramref name="groundKey"/>'s standing give-up, the first time this is asked for it, else null: the one chance to log the calibration miss of a set-aside (docs/autopilot-rules.md,
    /// "A ground that fails her is set aside once for a buff cycle"), whoever gave the ground up and whoever asks first.
    /// </summary>
    /// <param name="groundKey">The ground.</param>
    public (GroundFailure Kind, string Why)? TakeMiss(string groundKey) =>
        _givenUp.TryGetValue(groundKey, out var a) && Clock() < a.Until && Interlocked.Exchange(ref a.Missed, 1) == 0 ? (a.Kind, a.Why) : null;

    /// <summary>Why no crossing to <paramref name="groundKey"/> is made: its give-up while one stands, else its launch hold, else null.</summary>
    /// <param name="groundKey">The ground.</param>
    public string? AbandonedOf(string groundKey) => GivenUpOf(groundKey) ?? LaunchHeldOf(groundKey);

    /// <summary>The whole minutes until <paramref name="groundKey"/>'s give-up lapses, rounded up; null when none stands.</summary>
    /// <param name="groundKey">The ground.</param>
    public int? MinutesLeft(string groundKey) => _givenUp.TryGetValue(groundKey, out var a) && Clock() < a.Until ? (int)Math.Ceiling((a.Until - Clock()) / 60) : null;

    /// <summary>The grounds given up since the last call, each told once while its give-up stands; a ground held at launch has no news.</summary>
    public IReadOnlyList<(string Ground, string Why, int Minutes, GroundFailure Kind)> SetAsideNews()
    {
        List<(string, string, int, GroundFailure)>? news = null;
        while (_news.TryDequeue(out var ground))
        {
            if (GivenUpOf(ground) is { } why && MinutesLeft(ground) is { } minutes && KindOf(ground) is { } kind)
            {
                (news ??= []).Add((ground, why, minutes, kind));
            }
        }

        return news is null ? [] : news;
    }

    /// <summary>The give-ups whose time has passed, each handed back once and forgotten with its report-only exception: the next way out weighs the crossing again. A ground also held at launch is not handed back.</summary>
    public IReadOnlyList<(string Ground, string Why, GroundFailure Kind)> TakeBack()
    {
        List<(string, string, GroundFailure)>? back = null;
        var now = Clock();
        foreach (var (ground, a) in _givenUp)
        {
            if (now >= a.Until && _givenUp.TryRemove(ground, out _))
            {
                _overReport.TryRemove(ground, out _);
                if (LaunchHeldOf(ground) is null)
                {
                    (back ??= []).Add((ground, a.Why, a.Kind));
                }
            }
        }

        return back is null ? [] : back;
    }

    private readonly ConcurrentDictionary<string, string> _launch = new(StringComparer.Ordinal);
    private volatile IReadOnlyDictionary<string, string> _fileHolds = new Dictionary<string, string>();

    // Replacing just the file's restrictions preserves launch switches and failures in the world.
    internal void SetFileHolds(IReadOnlyDictionary<string, string> holds) => _fileHolds = holds;

    /// <summary>
    /// A ground held for the process by <c>--autopilot-hold-grounds</c> or her settings file: an order, not a judgement, with no end, so it binds at every way out under <c>gates = ignore</c> too
    /// (<see cref="LaunchHeldOf"/>).
    /// </summary>
    /// <param name="groundKey">The ground held.</param>
    /// <param name="why">The hold in words.</param>
    public void NoteLaunch(string groundKey, string why) => _launch[groundKey] = why;

    /// <summary>Why <paramref name="groundKey"/> is held for the process by <c>--autopilot-hold-grounds</c> (<see cref="NoteLaunch"/>), or null.</summary>
    /// <param name="groundKey">The ground.</param>
    public string? LaunchHeldOf(string groundKey) => _launch.TryGetValue(groundKey, out var why) ? why : _fileHolds.GetValueOrDefault(groundKey);

    private readonly ConcurrentDictionary<string, string> _overReport = new(StringComparer.Ordinal);

    /// <summary>
    /// Why <paramref name="groundKey"/>'s give-up holds under <c>gates = ignore</c> too, while it stands, or null. Every ground that failed her (<see cref="GroundFailure"/>) is the named exception to report-only.
    /// </summary>
    /// <param name="groundKey">The ground.</param>
    public string? OverReportOf(string groundKey) => GivenUpOf(groundKey) is not null && _overReport.TryGetValue(groundKey, out var why) ? why : null;

    /// <summary>
    /// True when <paramref name="key"/> is held: by a way out's approach (a rung's key, or an alternate's ground key), or a ground given up now or held at launch (<see cref="AbandonedOf"/>). Every check reads the same holds, so a
    /// held ground is never picked to be refused at the way out.
    /// </summary>
    /// <param name="key">The ladder rung's key, or a ground's key.</param>
    public bool IsHeld(string key) => _held.ContainsKey(key) || AbandonedOf(key) is not null;

    /// <summary>Notes a rung the way out held by its approach (M6 14 armory: or an alternate's ground key, <see cref="RungChoice.HeldAlternates"/>); true the first time (the caller logs it once).</summary>
    /// <param name="rungKey">The ladder rung's key, or an alternate's ground key.</param>
    /// <param name="reason">The way out's reason (<c>approach-costly:&lt;rung&gt;</c> and the like).</param>
    public bool Note(string rungKey, string reason) => _held.TryAdd(rungKey, reason);

    /// <summary>
    /// M6 14 armory: forgets the hold of a rung or an alternate's ground that a way out judged open again (<see cref="RungChoice.ApproachOpened"/>), so the checks that read no approach take it again; true when one was held.
    /// </summary>
    /// <param name="key">The rung's key or the alternate's ground key.</param>
    public bool Release(string key) => _held.TryRemove(key, out _);

    /// <summary>The rung a way-out reason names when it is an approach hold (<c>approach-held:</c>, <c>approach-costly:</c>, <c>approach-abandoned:</c>), else null.</summary>
    /// <param name="reason">The rung choice's reason.</param>
    public static string? HeldRungOf(string? reason)
    {
        if (reason is null)
        {
            return null;
        }

        foreach (var prefix in (string[])["approach-held:", "approach-costly:", "approach-abandoned:"])
        {
            if (reason.StartsWith(prefix, StringComparison.Ordinal))
            {
                var rest = reason[prefix.Length..];
                var end = rest.IndexOfAny([' ', ';', ',']);
                return end < 0 ? rest : rest[..end];
            }
        }

        return null;
    }

    /// <summary>Forgets every hold (the tests).</summary>
    internal void Clear()
    {
        _restUntil.Clear();
        _held.Clear();
        _givenUp.Clear();
        _news.Clear();
        _overReport.Clear();
        _launch.Clear();
        _fileHolds = new Dictionary<string, string>();
    }
}
