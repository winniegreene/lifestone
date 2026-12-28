using System.Globalization;
using Lifestone.Client.Diagnostics;

namespace Lifestone.Client.Session.Rating;

/// <summary>
/// The wait of a run's first departure from town for the rating's start pick (<c>--rating-in-play=on</c>; docs/rating.md, "In play", "The start pick"). A run that starts in town has made no buff cycle yet, so no
/// pick stands when she first sets off; the departure asks one (<see cref="RatingPlay.AskStart"/>) and waits for it, <see cref="BoundSeconds"/> at most. One object of the process, as the leases: only the first
/// departure and any departure after invalidation wait for a current plan. Unarmed (off, report, a job other than her own ladder) it holds nothing.
/// </summary>
public sealed class FirstPickGate
{
    /// <summary>
    /// The first build of the 18 hand dungeons' maps, in seconds: <c>RatingPlayTests.Every_hand_ground_s_map_is_built_from_the_dats_and_its_time_is_written_out</c> (Tier=Timing; a Debug build at below-normal
    /// priority on one thread, 2026-11-30; docs/rating.md, "In play").
    /// </summary>
    public const double MeasuredBuildSeconds = 132.0;

    /// <summary>The slowest single map of the same measurement (black-spawn-den-aluvian), in seconds: the margin is one more such build.</summary>
    public const double MeasuredSlowestMapSeconds = 17.2;

    /// <summary>The most her first departure waits, in seconds of the session clock: every map built anew, and one more of the slowest for a busy machine and the sums.</summary>
    public const double BoundSeconds = MeasuredBuildSeconds + MeasuredSlowestMapSeconds;

    private static readonly IReadOnlySet<uint> Empty = new HashSet<uint>();
    private bool _noCandidate;
    private bool _recheckedEmptyPick;
    private ILogSink? _log;
    private Action? _ask;
    private Action? _rateAgain;
    private double? _retryAt;
    private double _since = double.NaN;
    private double _emptySince = double.NaN; // the first wait for want of a ground since the stops at home were last asked
    private bool _open;
    private IReadOnlyDictionary<string, IReadOnlySet<uint>>? _huntKinds;
    private IReadOnlyDictionary<string, int>? _huntPacks;
    private readonly Dictionary<string, (RatedGround Row, int Cycle)> _said = new(StringComparer.Ordinal);

    internal bool Armed => _ask is not null;

    // A rejected destination invalidates the completed pick immediately. Ask
    // for a fresh ranking even if the character sheet has not changed.
    internal void Reconsider()
    {
        if (_ask is null)
        {
            return;
        }

        (_open, _since, _huntKinds, _retryAt) = (false, double.NaN, null, null);
        (_rateAgain ?? _ask)();
    }

    internal bool WaitAtHome(double now)
    {
        if (_huntKinds is null)
        {
            return false; // no completed assessment (the original timeout still applies)
        }

        if (double.IsNaN(_emptySince))
        {
            _emptySince = now;
        }

        // A town assessment can precede the last protective buffs. Check again
        // at departure once before backing off for a full map-build interval.
        if (_noCandidate && _recheckedEmptyPick)
        {
            _retryAt = now + BoundSeconds;
            _log!.Info(RatingPlay.LogCategory, "rating-pick: no safe reachable hunt. Waiting at home for a new assessment.");
        }
        else
        {
            _recheckedEmptyPick = _noCandidate;
            Reconsider();
        }

        return true;
    }

    /// <summary>
    /// True once each time the assessments have found no ground for <see cref="BoundSeconds"/> of waiting at home: what she stands with may have run down since, so the stops at home are due before the next one. The time counts over
    /// a sheet that changes while she waits, whose new assessment ends the wait for the old one.
    /// </summary>
    /// <param name="now">The session clock, which a new run may set back.</param>
    internal bool HomeStopsDue(double now)
    {
        if (!_noCandidate || _huntKinds is null || double.IsNaN(_emptySince) || (now >= _emptySince && now - _emptySince < BoundSeconds))
        {
            return false;
        }

        _emptySince = double.NaN;
        return true;
    }

    internal IReadOnlySet<uint>? HuntKinds(string ground) => _huntKinds?.GetValueOrDefault(ground);

    internal IReadOnlySet<uint>? PlanFor(string key) => _ask is null ? null : HuntKinds(key) ?? Empty;

    /// <summary>The most creatures of one pack the ground of that plan was rated with; null for no limit.</summary>
    internal int? PackFor(string key) => _huntPacks is { } packs && packs.TryGetValue(key, out var most) ? most : null;

    internal bool Unavailable(string key) => _ask is not null && (_noCandidate || PlanFor(key)?.Count == 0);

    /// <summary>True while the first departure is still to be weighed.</summary>
    public bool Holding => _ask is not null && (!_open || _retryAt is not null);

    /// <summary>What the last pick that named <paramref name="ground"/>, as the one it is on or as the best, said of it, with the pick's buff cycle; null when none did.</summary>
    internal (RatedGround Row, int Cycle)? LastSaid(string ground) => _said.TryGetValue(ground, out var said) ? said : null;

    /// <summary>Hold a departure while the previous sheet or its allowed grounds are being replaced.</summary>
    public void Invalidate()
    {
        if (_ask is not null && _huntKinds is not null)
        {
            (_huntKinds, _open, _since, _retryAt) = (null, false, double.NaN, null);
        }
    }

    /// <summary>Arms it for a run that switches ground by itself.</summary>
    /// <param name="log">The log.</param>
    /// <param name="ask">Asks the rating its start pick.</param>
    /// <param name="rateAgain">Request a fresh assessment after an unavailable hunt.</param>
    public void Arm(ILogSink log, Action ask, Action? rateAgain = null) =>
        (_log, _ask, _rateAgain) = (log ?? throw new ArgumentNullException(nameof(log)), ask ?? throw new ArgumentNullException(nameof(ask)), rateAgain);

    /// <summary>
    /// A pick was made, and her switch has read it (the host calls this after <see cref="RatedSwitch.Tick"/>, so an order the pick asks is in the run's hand before the departure goes on). A pick made before the
    /// first departure (a buff cycle's) opens it too: the departure then takes that pick, as every later one does.
    /// </summary>
    public void Picked(GroundPick pick)
    {
        ArgumentNullException.ThrowIfNull(pick);
        foreach (var row in new[] { pick.TodayRated, pick.Best })
        {
            if (row is not null)
            {
                _said[row.Key] = (row, pick.Cycle);
            }
        }

        _noCandidate = pick.Best is null;
        if (!_noCandidate)
        {
            _recheckedEmptyPick = false;
            _retryAt = null;
            _emptySince = double.NaN;
        }
        // Publish each completed snapshot, including a pass with no viable destination.
        (_huntKinds, _huntPacks) = _ask is not null && pick.Mode == RatingPlayMode.On ? (pick.HuntKinds, pick.HuntPacks) : (null, null);
        if (!Holding || _retryAt is not null)
        {
            return;
        }

        _open = true;
        if (!_noCandidate && !double.IsNaN(_since))
        {
            _log!.Info(RatingPlay.LogCategory, string.Create(CultureInfo.InvariantCulture, $"rating-pick: first-departure: picked: buff_cycle={pick.Cycle} today={pick.Today} rated={pick.Best?.Key ?? "none"} acts={pick.Acts}: the wait is over, and she sets off as the pick says (rating-switch lines)"));
        }
    }

    /// <summary>
    /// Read by the run at a departure from town: the reason she waits, or null to set off. The first read asks the start pick and logs the wait once; at <see cref="BoundSeconds"/> the wait ends and the departure check refuses an unverified plan.
    /// </summary>
    /// <param name="now">The session clock.</param>
    /// <param name="ground">Today's ground, which stands when the bound is reached.</param>
    public string? Hold(double now, string ground)
    {
        if (!Holding)
        {
            return null;
        }

        if (_retryAt is { } retry)
        {
            if (now < retry)
            {
                return "waiting at home for a reachable hunt";
            }
            Reconsider();
        }

        var c = CultureInfo.InvariantCulture;
        if (double.IsNaN(_since))
        {
            _since = now;
            _ask!();
            _log!.Info(RatingPlay.LogCategory, string.Create(c, $"rating-pick: first-departure: waits: the run has made no pick yet, so her first departure from town waits for the start pick (her sheet read now, each ground's map, the sums), {BoundSeconds:0.#} s at most ({nameof(FirstPickGate)}.{nameof(BoundSeconds)}: the maps' first build measured at {MeasuredBuildSeconds:0.#} s plus one more of the slowest, {MeasuredSlowestMapSeconds:0.#} s); a hunt on {ground} requires a safe plan"));
        }

        if (now >= _since && now - _since < BoundSeconds)
        {
            return string.Create(c, $"her first departure waits for the rating's start pick ({BoundSeconds:0.#} s at most)");
        }

        _open = true;
        _log!.Warn(RatingPlay.LogCategory, string.Create(c, $"rating-pick: first-departure: bound: no start pick within {BoundSeconds:0.#} s ({nameof(FirstPickGate)}.{nameof(BoundSeconds)}): no verified hunt on {ground}, automatic departure refused"));
        return null;
    }
}
