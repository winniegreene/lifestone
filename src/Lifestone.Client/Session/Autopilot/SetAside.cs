using System.Globalization;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>One objective set aside after a failure (docs/session.md section 213): until <see cref="Until"/> it is not called, and then it is weighed again by its own rules.</summary>
/// <param name="Key">The objective: a quest's key, or a villa step's (<see cref="SetAsides.VillaKey"/>).</param>
/// <param name="Stop">The stop name of the failure that set it aside.</param>
/// <param name="At">The session clock when it was set aside, in seconds.</param>
/// <param name="Until">The session clock from which it is weighed again, in seconds.</param>
/// <param name="Failures">The times it has failed this run, this one counted.</param>
/// <param name="Gated">True when a portal on its way asks a quest she does not hold: it stands until <see cref="SetAsides.Release"/>, not for a buff cycle (ACE Portal.CheckUseRequirements, Portal.cs:246-257).</param>
public sealed record SetAside(string Key, string Stop, double At, double Until, int Failures, bool Gated = false)
{
    /// <summary>True while it is set aside at <paramref name="now"/>.</summary>
    public bool Stands(double now) => now < Until;

    /// <summary>The seconds left at <paramref name="now"/>.</summary>
    public double SecondsLeft(double now) => Math.Max(0, Until - now);

    /// <summary>The whole minutes left at <paramref name="now"/>, rounded up.</summary>
    public int MinutesLeft(double now) => Gated ? int.MaxValue : (int)Math.Ceiling(SecondsLeft(now) / 60);

    /// <summary>The set-aside in a log's words at <paramref name="now"/>: the stop name, the failure's count and the minutes left.</summary>
    public string Text(double now) => Gated
        ? string.Create(CultureInfo.InvariantCulture, $"{Stop}, failure {Failures} of this run; set aside until the quest its portal asks is held")
        : string.Create(CultureInfo.InvariantCulture, $"{Stop}, failure {Failures} of this run; set aside for one buff cycle and weighed again in {MinutesLeft(now)} min");
}

/// <summary>A set-aside as a restart or a re-seat carries it: the time left, not a clock reading, so the next run counts it on its own clock.</summary>
/// <param name="Key">The objective.</param>
/// <param name="Stop">The failure's stop name.</param>
/// <param name="SecondsLeft">The seconds left when the carry was taken; 0 for one already weighed again (carried for its count).</param>
/// <param name="Failures">The times it has failed this run.</param>
public sealed record SetAsideCarry(string Key, string Stop, double SecondsLeft, int Failures);

/// <summary>
/// The run's memory of failed objectives (docs/session.md section 213): a failure sets its objective aside for one buff cycle (<see cref="CycleSeconds"/>), never for the run. While it stands the objective is not
/// called; when the time has passed it is handed back once (<see cref="TakeBack"/>) and its own rules weigh it as if fresh. The failure counts stay for the run.
/// </summary>
public sealed class SetAsides
{
    /// <summary>The seconds an objective is set aside for: the code's own buff cycle.</summary>
    public const double CycleSeconds = BuffOptions.OneBuffCycleSeconds;

    private const string VillaPrefix = "villa:";

    private readonly Dictionary<string, SetAside> _all = new(StringComparer.Ordinal);
    private readonly HashSet<string> _back = new(StringComparer.Ordinal); // handed back by TakeBack: kept for the failure's count

    /// <summary>The key of a villa step named <paramref name="step"/> (<c>VillaSchedule.Name</c>).</summary>
    public static string VillaKey(string step) => VillaPrefix + step;

    /// <summary>The villa step's name of <paramref name="key"/>, or null for a quest's key.</summary>
    public static string? VillaStepOf(string key) => (key ?? throw new ArgumentNullException(nameof(key))).StartsWith(VillaPrefix, StringComparison.Ordinal) ? key[VillaPrefix.Length..] : null;

    /// <summary>Sets <paramref name="key"/> aside from <paramref name="now"/> for one buff cycle after the failure <paramref name="stop"/>; a second failure counts on and starts the time again.</summary>
    public SetAside Fail(string key, string stop, double now)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        ArgumentNullException.ThrowIfNull(stop);
        var aside = new SetAside(key, stop, now, now + CycleSeconds, Failures(key) + 1);
        _all[key] = aside;
        _back.Remove(key);
        return aside;
    }

    /// <summary>Sets <paramref name="key"/> aside after a portal on its way refused for a quest she does not hold: no buff cycle hands it back, only <see cref="Release"/>.</summary>
    public SetAside FailGated(string key, string stop, double now)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        ArgumentNullException.ThrowIfNull(stop);
        var aside = new SetAside(key, stop, now, double.PositiveInfinity, Failures(key) + 1, Gated: true);
        _all[key] = aside;
        _back.Remove(key);
        return aside;
    }

    /// <summary>Ends a gated set-aside of <paramref name="key"/> now (its quest is seen held): the next <see cref="TakeBack"/> hands it back; false when none stands.</summary>
    public bool Release(string key)
    {
        if (!_all.TryGetValue(key, out var aside) || !aside.Gated)
        {
            return false;
        }

        _all[key] = aside with { Until = 0, Gated = false };
        _back.Add(key); // the caller says so in its own line: no buff-cycle hand-back follows
        return true;
    }

    /// <summary>The gated set-asides standing now, by key.</summary>
    public IReadOnlyList<SetAside> GatedNow => [.. _all.Values.Where(a => a.Gated)];

    /// <summary>The set-aside of <paramref name="key"/> standing at <paramref name="now"/>, or null.</summary>
    public SetAside? Standing(string key, double now) => _all.TryGetValue(key, out var aside) && aside.Stands(now) ? aside : null;

    /// <summary>True while <paramref name="key"/> is set aside at <paramref name="now"/>.</summary>
    public bool Stands(string key, double now) => Standing(key, now) is not null;

    /// <summary>The last set-aside of <paramref name="key"/> this run, standing or passed, or null when it never failed.</summary>
    public SetAside? Last(string key) => _all.GetValueOrDefault(key);

    /// <summary>The times <paramref name="key"/> has failed this run.</summary>
    public int Failures(string key) => _all.TryGetValue(key, out var aside) ? aside.Failures : 0;

    /// <summary>Every set-aside standing at <paramref name="now"/>, by key, in a log's words (<see cref="SetAside.Text"/>).</summary>
    public IReadOnlyDictionary<string, string> Texts(double now)
    {
        var texts = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var aside in _all.Values)
        {
            if (aside.Stands(now))
            {
                texts[aside.Key] = aside.Text(now);
            }
        }

        return texts;
    }

    /// <summary>The set-asides whose time has passed at <paramref name="now"/>, each handed back once: the caller says so in one line and its rules weigh the objective again.</summary>
    public IReadOnlyList<SetAside> TakeBack(double now)
    {
        List<SetAside>? back = null;
        foreach (var aside in _all.Values)
        {
            if (!aside.Stands(now) && _back.Add(aside.Key))
            {
                (back ??= []).Add(aside);
            }
        }

        return back is null ? [] : back;
    }

    /// <summary>What a restart or a re-seat carries at <paramref name="now"/>: every set-aside with its time left and its count; null when nothing ever failed.</summary>
    public IReadOnlyList<SetAsideCarry>? Carry(double now) =>
        _all.Count == 0 ? null : [.. _all.Values.OrderBy(a => a.Key, StringComparer.Ordinal).Select(a => new SetAsideCarry(a.Key, a.Stop, Math.Min(a.SecondsLeft(now), CycleSeconds), a.Failures))];

    /// <summary>
    /// Takes <paramref name="carried"/> at <paramref name="now"/>: each key this memory does not hold yet gets its time left and its count. The time left is the carry's less <paramref name="elapsed"/>, the seconds
    /// of the same clock gone since the carry was taken, so the set-aside ends when it would have. One whose time ran out in that gap is handed back by the next <see cref="TakeBack"/>, with its line. Returns those
    /// taken that still stand.
    /// </summary>
    public IReadOnlyList<SetAside> Restore(IReadOnlyList<SetAsideCarry>? carried, double now, double elapsed = 0)
    {
        var gone = double.IsFinite(elapsed) ? Math.Max(0, elapsed) : 0;
        var taken = new List<SetAside>();
        foreach (var c in carried ?? [])
        {
            if (_all.ContainsKey(c.Key))
            {
                continue;
            }

            var left = Math.Clamp(c.SecondsLeft - gone, 0, CycleSeconds);
            var aside = new SetAside(c.Key, c.Stop, now - (CycleSeconds - left), now + left, Math.Max(1, c.Failures));
            _all[c.Key] = aside;
            if (aside.Stands(now))
            {
                taken.Add(aside);
            }
            else if (c.SecondsLeft <= 0)
            {
                _back.Add(c.Key); // weighed again before the hand-over: only its count is carried
            }
        }

        return taken;
    }
}
