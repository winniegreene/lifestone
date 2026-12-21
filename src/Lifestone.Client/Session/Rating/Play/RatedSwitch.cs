using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Grounds;

namespace Lifestone.Client.Session.Rating;

/// <summary>What the rating weighed when she switched ground by herself, kept on the hunt's end (<see cref="HuntUntil.Rated"/>) for the log and the HUD.</summary>
/// <param name="From">The ground she would otherwise have set off for.</param>
/// <param name="FromName">Its name.</param>
/// <param name="FromXpPerHour">Its rated experience an hour.</param>
/// <param name="To">The ground she switched to.</param>
/// <param name="ToName">Its name.</param>
/// <param name="ToXpPerHour">Its rated experience an hour.</param>
/// <param name="Gain">The second over the first, less one.</param>
/// <param name="Generated">True when the solver made the ground.</param>
/// <param name="Cycle">The buff cycle whose sums these are.</param>
public sealed record RatedSwitchFacts(string From, string FromName, double FromXpPerHour, string To, string ToName, double ToXpPerHour, double Gain, bool Generated, int Cycle)
{
    /// <summary>The gain in whole percent, rounded down, so the screen never says more than the sums.</summary>
    public int GainPercent => (int)Math.Floor((Gain * 100) + 1e-9);
}

/// <summary>What <see cref="RatedSwitch.Tick"/> reads each frame.</summary>
/// <param name="Pick">The rating's last pick (<see cref="RatingPlay.Last"/>), or null before the first.</param>
/// <param name="Ground">The ground the run is built on.</param>
/// <param name="OwnGround">The ground she would otherwise set off for: the run's, or under her switch the one her own rung choice names; null when no rung read has said.</param>
/// <param name="Level">Her live level.</param>
/// <param name="AtHome">True while she stands in her home town.</param>
/// <param name="LevelUp">True for the level up job with no other task.</param>
/// <param name="InHand">The order the run carries (<see cref="AutopilotScenario.Order"/>), or null.</param>
/// <param name="Ask">Asks the run a hunt order (<see cref="AutopilotScenario.AskOrder"/>): null when asked, else the refusal.</param>
/// <param name="Cancel">Takes back a waiting order (<see cref="AutopilotScenario.CancelOrder"/>).</param>
/// <param name="RateAgain">Asks the rating one more pass on her live sheet (<see cref="RatingPlay.RateAgain"/>).</param>
public readonly record struct RatedSwitchNow(GroundPick? Pick, string Ground, string? OwnGround, int Level, bool AtHome, bool LevelUp, ScenarioOrder? InHand, Func<ScenarioOrder, string?> Ask, Func<string, bool> Cancel, Action RateAgain);

/// <summary>
/// Her own switch of ground (<c>--rating-in-play=on</c>; docs/rating.md, "In play"; docs/autopilot-rules.md, section Picking a dungeon). It holds no travel of its own: at a departure from town it asks the
/// run a hunt order for the rating's pick, the run takes it as any hunt order (<c>AutopilotScenario.HuntTake</c>), and the lease that arms steers her rung choice in <see cref="RungOwner.Decide"/>. The lease ends when
/// a later weighing no longer picks the ground by the margin (asked in town), when a hold refuses it, at a death, or when an order's hunt takes its place.
/// </summary>
public sealed class RatedSwitch(RatingPlayMode mode, OrderLeases leases, ILogSink log)
{
    /// <summary>What her own hunt orders' ids begin with.</summary>
    public const string OrderPrefix = "rating-";

    /// <summary>The lease's end when a later weighing no longer picks its ground.</summary>
    public const string WeighedOut = "rating";

    private readonly Dictionary<string, int> _failed = new(StringComparer.Ordinal); // ground -> the last pass before which it failed her: a later pass may pick it again
    private ScenarioOrder? _order;
    private RatedSwitchFacts? _facts;
    private HuntLease? _lease;
    private (int Pass, string Why)? _endDue;
    private int _acted; // the pass whose pick was asked, armed or refused
    private int _weighed; // the pass last weighed against the lease
    private int _seen;
    private int _orders;
    private int _staleLevel;
    private string? _said;

    /// <summary>The lease her switch holds, or null.</summary>
    public HuntLease? Lease => _lease;

    // Bring the supply visit forward only for a fresh level gate. The order itself still
    // goes through the usual checks at home, including a changed rating or a new order.
    internal GroundPick? EarlierTrip { get; private set; }

    internal static bool JustOpened(GroundPick pick, int level, string current) =>
        pick is { Mode: RatingPlayMode.On, Wants: true, Best: { Open: true, Survives: true } best, Gain: { } gain }
        && pick.Level == level && best.Key != current && gain >= GroundPickRule.LeaveGain - 1e-9
        && GroundCatalog.TryGet(best.Key)?.Entry?.MinLevel == level;

    /// <summary>True for a hunt order that is her own switch.</summary>
    public static bool Mine(ScenarioOrder? order) => order is { Kind: ScenarioOrderKind.Hunt, Hunt.Until.Kind: HuntUntilKind.Rating };

    /// <summary>
    /// Why a trip's end in town makes no way back: her own switch waits to be taken, or its end is asked, and both are made at the known state at home so that she changes ground only when setting off from town. Null:
    /// neither.
    /// </summary>
    public static string? HomeJob(ScenarioOrder? order, OrderLeases leases)
    {
        ArgumentNullException.ThrowIfNull(leases);
        if (order is { State: ScenarioOrderState.Waiting } && Mine(order))
        {
            return $"her own switch to {order.Hunt!.Ground} (order {order.Id}) is taken at home";
        }

        return leases.Current is { Steers: true, Until.Kind: HuntUntilKind.Rating, EndAsked: not null } lease ? $"her own switch to {lease.Ground} is over ({lease.EndAsked}): she sets off for her own ground from home" : null;
    }

    /// <summary>One step, on the game thread, each frame of the autopilot.</summary>
    public void Tick(in RatedSwitchNow now)
    {
        EarlierTrip = null;
        if (mode != RatingPlayMode.On)
        {
            return;
        }

        _seen = Math.Max(_seen, now.Pick?.Pass ?? 0);
        if (_lease is { } lease)
        {
            Held(lease, now);
        }
        else if (_order is { } order)
        {
            Asked(order, now);
        }
        else
        {
            Idle(now);
        }
    }

    private void Idle(in RatedSwitchNow now)
    {
        if (now.Pick is not { Wants: true, Best: { } best, TodayRated: { XpPerHour: { } fromXp } from } pick || pick.Pass <= _acted || !now.LevelUp)
        {
            return;
        }

        var c = CultureInfo.InvariantCulture;
        if (leases.Current is { Steers: true } other)
        {
            Say(string.Create(c, $"rating-switch: waits: buff_cycle={pick.Cycle} to={best.Key}: the hunt {other.Id} on {other.Ground} steers her: an order outranks her own pick"));
            return;
        }

        if (pick.Today != now.Ground)
        {
            Say(string.Create(c, $"rating-switch: waits: buff_cycle={pick.Cycle} to={best.Key}: the sums were weighed against {pick.Today} and she now sets off for {now.Ground}: the next sums decide"));
            return;
        }

        if (pick.Level != now.Level)
        {
            if (_staleLevel != now.Level)
            {
                _staleLevel = now.Level;
                now.RateAgain();
                log.Info(RatingPlay.LogCategory, string.Create(c, $"rating-switch: stale: buff_cycle={pick.Cycle} to={best.Key}: the sums were made at level {pick.Level} and she is level {now.Level}: no switch on them; the grounds are rated again on her live sheet"));
            }

            return;
        }

        if (_failed.TryGetValue(best.Key, out var failedAt) && pick.Pass <= failedAt)
        {
            Say(string.Create(c, $"rating-switch: waits: buff_cycle={pick.Cycle} to={best.Key}: the ground failed her as a switch since these sums: a later buff cycle's sums may pick it again"));
            return;
        }

        if (!now.AtHome)
        {
            if (now.InHand is null && !GatesIgnored && JustOpened(pick, now.Level, now.Ground))
            {
                EarlierTrip = pick;
            }

            Say(string.Create(c, $"rating-switch: waits: buff_cycle={pick.Cycle} to={best.Key} gain={pick.Gain * 100:+0;-0}%: she picks a ground only when setting off from town: taken at her next departure"));
            return;
        }

        var facts = new RatedSwitchFacts(from.Key, from.Name, fromXp, best.Key, best.Name, best.XpPerHour!.Value, pick.Gain ?? 0, best.Generated, pick.Cycle);
        var order = Autopilot.Instructions.RatedSwitchHunt.Order(string.Create(c, $"{OrderPrefix}{pick.Cycle}-{++_orders}"), facts);
        if (now.Ask(order) is { } refused)
        {
            _orders--;
            Say(string.Create(c, $"rating-switch: waits: buff_cycle={pick.Cycle} to={best.Key}: the run takes no order now ({refused}): asked again while she is in town"));
            return;
        }

        (_order, _facts, _said) = (order, facts, null);
        log.Info(RatingPlay.LogCategory, string.Create(c, $"rating-switch: asked: {Numbers(facts, best)}: the hunt order {order.Id} is asked of the run, and taken at its next safe point in town as any hunt order is (AutopilotScenario.HuntTake)"));
    }

    private void Asked(ScenarioOrder order, in RatedSwitchNow now)
    {
        var facts = _facts!;
        var c = CultureInfo.InvariantCulture;
        if (order.Ended)
        {
            (_order, _acted) = (null, Math.Max(_acted, _seen));
            if (order.Outcome?.StartsWith("lease-armed:", StringComparison.Ordinal) == true && leases.Current is { Steers: true } armed && armed.Id == order.Id)
            {
                (_lease, _weighed, _endDue) = (armed, _seen, null);
                var profile = GroundCatalog.TryGet(facts.To);
                var stock = profile is null ? "unread" : string.Join(", ", profile.Supplies.Stock.Select(s => string.Create(c, $"{s.Name} keep {s.Keep} trip under {s.TripUnder}")));
                log.Info(RatingPlay.LogCategory, string.Create(c, $"rating-switch: switched: {Numbers(facts, now.Pick?.Best)} order={order.Id}: her rung choice is steered to {facts.To} by the lease the hunt order armed ({order.Detail}); the ground's own stock lines: {stock} (the run's taper line replaces the file's); warnings at the take: {(order.Warnings.Count == 0 ? "none" : string.Join("; ", order.Warnings))}"));
                return;
            }

            _failed[facts.To] = _seen;
            log.Warn(RatingPlay.LogCategory, string.Create(c, $"rating-switch: refused: from={facts.From} to={facts.To} order={order.Id}: the take ended {order.Outcome} ({order.Detail}): the next assessment chooses among the remaining eligible grounds"));
            return;
        }

        if (!ReferenceEquals(now.InHand, order))
        {
            _order = null;
            log.Info(RatingPlay.LogCategory, $"rating-switch: dropped: to={facts.To} order={order.Id}: the run that held the order ended before its take: asked again while she is in town");
            return;
        }

        if (order.State == ScenarioOrderState.Waiting && now.AtHome &&
            (now.Pick is not { Wants: true } current || current.Level != now.Level || current.Best?.Key != facts.To || !now.LevelUp))
        {
            if (now.Cancel("rating changed before the hunt was taken"))
            {
                _order = null;
            }
            return;
        }

        if (order.State == ScenarioOrderState.Waiting && !now.AtHome)
        {
            const string Why = "she left town before the take: a ground is picked only when setting off from town";
            now.Cancel(Why);
            _order = null;
            log.Info(RatingPlay.LogCategory, $"rating-switch: dropped: to={facts.To} order={order.Id}: {Why}; asked again at her next departure");
        }
    }

    private void Held(HuntLease lease, in RatedSwitchNow now)
    {
        var c = CultureInfo.InvariantCulture;
        if (lease.Phase == LeasePhase.Ended || !ReferenceEquals(leases.Current, lease))
        {
            var failed = lease.Outcome?.StartsWith("failed:", StringComparison.Ordinal) == true;
            if (failed)
            {
                _failed[lease.Ground] = _seen;
            }

            log.Info(RatingPlay.LogCategory, string.Create(c, $"rating-switch: over: ground={lease.Ground} outcome={lease.Outcome ?? "lease-lost"} ({lease.OutcomeDetail ?? "the lease holder no longer holds it"}) kills={lease.Kills} fight_s={lease.FightSeconds:0}: {(failed ? "the ground is not switched to again while held. Choosing from the remaining hunts" : "her own rung next")}"));
            if (ReferenceEquals(leases.Current, lease))
            {
                leases.Clear();
            }

            (_lease, _endDue, _acted) = (null, null, Math.Max(_acted, _seen));
            if (now.AtHome && now.Pick is { Wants: true, Best: { } replacement } && replacement.Key != lease.Ground)
            {
                now.RateAgain(); // the next choice may be a third area, outside the ladder too
            }

            return;
        }

        if (lease.EndAsked is not null)
        {
            return;
        }

        var own = now.OwnGround ?? _facts!.From;
        if (now.Pick is not { } pick || pick.Level != now.Level || pick.Today != own)
        {
            if (now.Pick is { } stale && stale.Pass > _weighed)
            {
                _weighed = stale.Pass;
                now.RateAgain();
                log.Info(RatingPlay.LogCategory, $"rating-switch: re-based: waiting for a current comparison with {own}");
            }
            return;
        }

        if (pick.Pass > _weighed)
        {
            _endDue = null; // a fresh town reading can supersede a field verdict
            _weighed = pick.Pass;
            if (pick.Wants && pick.Best?.Key == lease.Ground)
            {
                log.Info(RatingPlay.LogCategory, string.Create(c, $"rating-switch: stays: buff_cycle={pick.Cycle} ground={lease.Ground} xp_h={pick.Best.XpPerHour:0} own={own} own_xp_h={pick.TodayRated?.XpPerHour:0} gain={pick.Gain * 100:+0;-0}% bar=+{GroundPickRule.LeaveGain * 100:0}% survives=yes: retained as the preferred hunt"));
            }
            else
            {
                var why = string.Create(c, $"buff_cycle={pick.Cycle}: {lease.Ground} is no longer the preferred eligible hunt (rated={pick.Best?.Key ?? "none"} rated_xp_h={pick.Best?.XpPerHour:0} own_xp_h={pick.TodayRated?.XpPerHour:0} gain={(pick.Gain is { } g ? (g * 100).ToString("+0;-0", c) + "%" : "unknown")} why={pick.Why})");
                _endDue = (pick.Pass, why);
                log.Info(RatingPlay.LogCategory, $"rating-switch: ends: {why}: the switch ends when she next sets off from town");
            }
        }

        if (_endDue is not null && !now.AtHome && now.LevelUp && now.InHand is null && !GatesIgnored
            && JustOpened(pick, now.Level, now.Ground))
        {
            EarlierTrip = pick;
        }

        if (_endDue is { } due && now.AtHome)
        {
            lease.AskEnd($"done:hunt:{lease.Ground}:{WeighedOut}", due.Why);
        }
    }

    /// <summary>Her settings file's <c>gates = ignore</c>: the pick was made with no survive verdict (<see cref="GroundPickRule.IgnoredDeathBar"/>), and the lines say so.</summary>
    public bool GatesIgnored { get; init; }

    private string Numbers(RatedSwitchFacts f, RatedGround? to) => string.Create(CultureInfo.InvariantCulture,
        $"buff_cycle={f.Cycle} from={f.From} from_xp_h={f.FromXpPerHour:0} to={f.To} to_xp_h={f.ToXpPerHour:0} gain={f.Gain * 100:+0;-0}% bar=+{GroundPickRule.LeaveGain * 100:0}% {(GatesIgnored ? "survives=not-judged (gates = ignore in her settings file)" : $"survives=yes (death bar {GroundPickRule.DeathBar}, rated strict)")} generated={(f.Generated ? "yes" : "no")} why={to?.Why ?? "the rating's pick"}");

    private void Say(string line)
    {
        if (_said != line)
        {
            _said = line;
            log.Info(RatingPlay.LogCategory, line);
        }
    }
}
