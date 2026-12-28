using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// What an order asks the running scenario to do at its next safe point (the command registry's scenario side, <c>Commands/CommandRegistry.cs</c>). Every kind here has its own arm at each safe point; a kind with none ends
/// <c>failed:no-arm</c> at the safe point that meets it (docs/instructions.md section 8, the loud stubs), so it never blocks the next order.
/// </summary>
public enum ScenarioOrderKind
{
    /// <summary>One logistics trip now: home, the sale by the pack rules, the buys with the scroll plan, the supplies, and back (the forced trip's station).</summary>
    Trip,

    /// <summary>Her own buff pass now, from her spell bar: the start pass, which renews every line due within a buff cycle.</summary>
    Rebuff,

    /// <summary>The buff bot's stop at home (home first when she is away).</summary>
    RebuffBot,

    /// <summary>One quest's errand by the start-quest path (home first when she is away); <see cref="ScenarioOrder.Arg"/> is the key.</summary>
    Quest,

    /// <summary>
    /// Town errand items fused into one compiled quest, run from home (home first when she is away; docs/instructions.md section 3, "Compiled errands"). <see cref="ScenarioOrder.Errand"/> holds the items and
    /// <see cref="ScenarioOrder.Arg"/> is the compiled key.
    /// </summary>
    Errand,

    /// <summary>
    /// A hunt of a named ground until its end (<see cref="ScenarioOrder.Hunt"/>): the take arms the process's lease (<see cref="AutopilotOptions.Leases"/>) and ends the order; the lease then steers her rung choice to the ground
    /// (docs/instructions.md section 3, the hunt row).
    /// </summary>
    Hunt,

    /// <summary>The villa schedule's next step, or each step until the house is hers (<see cref="ScenarioOrder.Villa"/>; docs/instructions.md section 3, the villa row). A model's order never runs the purchase.</summary>
    Villa,

    /// <summary>Named pieces taken out of the villa's chests and held, pinned by its owner (<see cref="ScenarioOrder.Storage"/>; docs/instructions.md section 3, the retrieve row).</summary>
    Retrieve,

    /// <summary>Named pieces taken out of the villa's chests and held for the next town trip's drop at home (<see cref="ScenarioOrder.Storage"/>; docs/instructions.md section 3, the discard row).</summary>
    Discard,
}

/// <summary>What a hunt order asks.</summary>
/// <param name="Ground">The ground's key.</param>
/// <param name="Until">What ends it.</param>
/// <param name="Saved">The progress a restart saved in the order book, or null for a fresh order.</param>
/// <param name="Tries">How many failures of the ground end it (<see cref="HuntLine.Tries"/>); 1 when the order names none.</param>
public sealed record HuntAsk(string Ground, HuntUntil Until, LeaseProgress? Saved, int Tries = 1);

/// <summary>What a villa order asks.</summary>
/// <param name="Until">What ends it.</param>
/// <param name="ByPerson">True for a person's own line; a model's item of any role is false.</param>
/// <param name="Since">When its item was accepted (the session clock), or null: a villa step her own track ended well after it counts for <see cref="VillaUntil.Step"/>.</param>
public sealed record VillaAsk(VillaUntil Until, bool ByPerson, DateTimeOffset? Since);

/// <summary>What a retrieve or discard order asks: the pieces to take out of the villa's chests.</summary>
/// <param name="Guids">The pieces, in the order the line names them.</param>
/// <param name="Discard">True for a discard (held to be dropped at home), false for a retrieve (held and pinned).</param>
public sealed record StorageAsk(IReadOnlyList<uint> Guids, bool Discard);

/// <summary>Where an order stands in the scenario.</summary>
public enum ScenarioOrderState
{
    /// <summary>Asked; it waits for the next safe point.</summary>
    Waiting,

    /// <summary>Taken at a safe point; its work is running.</summary>
    Taken,

    /// <summary>Its work ended well (the check after passed).</summary>
    Done,

    /// <summary>It was refused at its safe point, or its work did not end well.</summary>
    Failed,
}

/// <summary>One order the scenario carries (one at a time). The scenario writes its state; its owner reads it each frame.</summary>
/// <param name="id">The order's id, for the log.</param>
/// <param name="kind">What it asks.</param>
/// <param name="arg">Its argument (a quest key), or null.</param>
/// <param name="steps">A quest's step range (<c>&lt;from&gt;-&lt;to&gt;</c>, 0-based), or null for all its steps.</param>
public sealed class ScenarioOrder(string id, ScenarioOrderKind kind, string? arg = null, string? steps = null)
{
    /// <summary>The order's id.</summary>
    public string Id { get; } = id ?? throw new ArgumentNullException(nameof(id));

    /// <summary>What it asks.</summary>
    public ScenarioOrderKind Kind { get; } = kind;

    // Only the autonomous factories set this. Commands, including ones with identical IDs, default to external.
    internal bool Automatic { get; init; }

    /// <summary>Its argument (a quest key), or null.</summary>
    public string? Arg { get; } = arg;

    /// <summary>A quest's step range, or null.</summary>
    public string? Steps { get; } = steps;

    /// <summary>Where it stands.</summary>
    public ScenarioOrderState State { get; internal set; } = ScenarioOrderState.Waiting;

    /// <summary>The outcome's token (<c>trip-done</c>, <c>failed:trip-given-up</c>, ...); null while it runs.</summary>
    public string? Outcome { get; internal set; }

    /// <summary>The outcome in words, or the last thing it did.</summary>
    public string Detail { get; internal set; } = "waiting for a safe point";

    /// <summary>The safe point it was taken at: <c>known-state</c>, <c>lull</c> or <c>errand-lull</c>; null before.</summary>
    public string? TakenAt { get; internal set; }

    /// <summary>The scenario state when it was taken (the check that it was never taken mid-cast: a station's run is never in hand there).</summary>
    public AutopilotState? TakenInState { get; internal set; }

    /// <summary>The session clock when it was taken.</summary>
    public double TakenClock { get; internal set; } = double.NaN;

    /// <summary>True when it went home first (a bot visit or a quest from the field), so the take waits for the known state at home.</summary>
    public bool WentHome { get; internal set; }

    /// <summary>True once it has ended (done or failed).</summary>
    public bool Ended => State is ScenarioOrderState.Done or ScenarioOrderState.Failed;

    internal int TripsAt { get; set; }

    internal int GiveUpsAt { get; set; }

    internal StationSpec? Spec { get; set; }

    /// <summary>
    /// M7 slice S4 (docs/instructions.md section 4, the one named recovery): true when it ended un-done because its work was cut while taken (a death in its errand or in the fight whose lull took it, its errand cut by a reconnect or a
    /// re-login, a survival leave), not because the work failed. Set where the scenario names the cut, never parsed from the outcome's name; its owner takes a cut order again once.
    /// </summary>
    public bool Cut { get; internal set; }

    /// <summary>M7 slice S4: true when its owner asked it again after a cut: a quest's <c>set-aside</c> refusal is skipped once for it (the cut's own failure is not the quest's).</summary>
    internal bool Retry { get; set; }

    /// <summary>
    /// Its kind in an outcome's name (<c>trip</c>, <c>rebuff</c>, <c>rebuff-bot</c>, <c>quest:&lt;key&gt;</c>, <c>errand:&lt;key&gt;</c>, <c>hunt:&lt;ground&gt;</c>): <c>failed:&lt;token&gt;:fight-ended</c>, and the runner's <c>&lt;token&gt;:cut-again</c>
    /// (M7 slice S4).
    /// </summary>
    public string KindToken => Kind switch
    {
        ScenarioOrderKind.Trip => "trip",
        ScenarioOrderKind.Rebuff => "rebuff",
        ScenarioOrderKind.RebuffBot => "rebuff-bot",
        ScenarioOrderKind.Quest => "quest:" + Arg,
        ScenarioOrderKind.Errand => "errand:" + Arg,
        ScenarioOrderKind.Hunt => "hunt:" + (Hunt?.Ground ?? Arg),
        ScenarioOrderKind.Villa => "villa",
        ScenarioOrderKind.Retrieve => "retrieve",
        ScenarioOrderKind.Discard => "discard",
        _ => "kind-" + ((int)Kind).ToString(CultureInfo.InvariantCulture),
    };

    /// <summary>A retrieve's or discard's pieces; null for every other kind.</summary>
    public StorageAsk? Storage { get; init; }

    /// <summary>A retrieve's or discard's pieces in her packs after its trip (the check after reads her inventory), each with its name; empty before and for every other kind.</summary>
    public IReadOnlyList<(uint Guid, string Name)> Took { get; internal set; } = [];

    /// <summary>A discard's pieces she carried and dropped where she stood, each with its name; empty before and for every other kind. The villa half of the order, if any, reads only the rest.</summary>
    public IReadOnlyList<(uint Guid, string Name)> Dropped { get; internal set; } = [];

    /// <summary>An errand order's items and compiled key (<see cref="ErrandAsk.Key"/> equals <see cref="Arg"/>); null for every other kind.</summary>
    public ErrandAsk? Errand { get; init; }

    /// <summary>A hunt order's ground, end and saved progress; null for every other kind.</summary>
    public HuntAsk? Hunt { get; init; }

    /// <summary>A villa order's end and who asked; null for every other kind.</summary>
    public VillaAsk? Villa { get; init; }

    /// <summary>A school order's school (<c>/learn school</c>): a trip order that buys every unknown spell of it; null for every other order.</summary>
    public SchoolAsk? Learn { get; init; }

    /// <summary>The school's spells her book held when the school order was taken: the check after counts what its trip learned from it.</summary>
    internal int SchoolKnownAt { get; set; }

    /// <summary>True when it ended with no work done, or after one step of <see cref="VillaUntil.Owned"/>: its owner queues it again instead of finishing it.</summary>
    public bool Again { get; internal set; }

    /// <summary>An errand order's compiled quest, set at its take (the order quest book's entry); null before, and for every other kind.</summary>
    public Quest? Plan { get; internal set; }

    /// <summary>An errand order's step map (<see cref="CompiledErrand.Map"/>), set at its take.</summary>
    internal IReadOnlyList<(string ItemId, int First, int Last)>? Map { get; set; }

    /// <summary>An errand order's per-item results, in item order; null while it runs, and when it ended without results (a death, a cut, a retreat, a sale's drop).</summary>
    public IReadOnlyList<ErrandItemResult>? Results { get; internal set; }

    /// <summary>
    /// The risks the order was carried out past, each <c>&lt;token&gt;: &lt;detail&gt;</c> (the owner's ruling 5, 2026-11-22: a model's order is never refused for a risk; a check that would refuse only for risk names a warning,
    /// such as a quest's step ground whose gate reads shut). Its owner writes each into the order's report; empty when there were none.
    /// </summary>
    public IReadOnlyList<string> Warnings => _warnings;

    /// <summary>
    /// The furthest step of an errand's compiled quest the quest run was seen in (0-based; shown from 1 in <see cref="Detail"/> while it runs, written only when it moves), or null while it was seen in none. Its owner reads it
    /// against <see cref="Map"/> after a cut or a stop: an item whose first step it had not reached never began.
    /// </summary>
    internal int? ShownStep { get; set; }

    private readonly List<string> _warnings = [];

    internal void Warn(string warning) => _warnings.Add(warning);
}

/// <summary>
/// The scenario's side of the command registry (the owner's ruling of 2026-11-17: finer-grained commands for her (a sell trip, a rebuff, a named quest)). An order is asked any time and taken only at a safe
/// point, the same ones the re-seat uses (the steer contract, section 4): the known state (present, the audit finished, no corpse owed, no trip, death or spend in flight, at home or on the ground, no hostile in reach) and the fight's lull
/// (its last arm: every survival and stop trigger ranks above it, no hostile in reach, no pull or keeper's fight-back), plus the errand fight's lull for a trip. Never mid-cast: at the known state no station runs, and at a lull the fight is
/// asked to stop and ends cleanly. Each take logs a check before, each end a check after, and each act runs an existing station (the logistics trip, the buff pass, the bot's stop, the quest station) through <see cref="BeginRun"/>.
/// </summary>
public sealed partial class AutopilotScenario
{
    /// <summary>The fight's stop reason for an order taken in a lull (routed in <see cref="FightEnded"/>).</summary>
    public static FightStopReason OrderStop { get; } = new("order");

    private ScenarioOrder? _order;
    private double _safePointAt = double.NaN;
    private (string Key, bool Ladder, string? Steps)? _resumeErrand; // an errand an order's trip cut: it runs again from home, from what she holds

    /// <summary>The order the scenario carries, or null.</summary>
    public ScenarioOrder? Order => _order;

    /// <summary>True on the frame a safe point was reached (the known state's or a lull's), whatever was asked: the pause reads it.</summary>
    public bool SafePointNow => _safePointAt == _clock;

    /// <summary>The trips this scenario has made (each counted when its station ended well).</summary>
    public int TripsMade { get; private set; }

    /// <summary>The trips this scenario has given up after their retry.</summary>
    public int TripsGivenUp { get; private set; }

    /// <summary>Asks <paramref name="order"/> at the next safe point. One at a time.</summary>
    /// <param name="order">The order.</param>
    /// <returns>Null when asked; else the refusal's token.</returns>
    public string? AskOrder(ScenarioOrder order)
    {
        ArgumentNullException.ThrowIfNull(order);
        if (_end != ScenarioStatus.Running)
        {
            return "not-running";
        }

        if (_stopAsked is not null || _finalStop is not null)
        {
            return "stopping";
        }

        if (_order is { Ended: false })
        {
            return "busy";
        }

        if (order.Kind == ScenarioOrderKind.Quest && order.Arg is { } key && QuestOrderRefusal(key, order.Retry, order.Steps) is { } refused)
        {
            return refused;
        }

        if (order.Kind == ScenarioOrderKind.Errand && (order.Errand is not { } ask || ask.Key != order.Arg))
        {
            _log.Warn(LogCategory, $"autopilot order: {order.Id} {Describe(order)}: refused: {NoErrandToken}: an errand order needs its items and its compiled key as its argument (a fault in its owner)");
            return NoErrandToken;
        }

        if (order.Kind == ScenarioOrderKind.RebuffBot && !BuffBotApplies())
        {
            return "bot-off";
        }

        if (order.Kind == ScenarioOrderKind.Villa && VillaAskRefusal(order) is { } villa)
        {
            return villa;
        }

        if (order.Kind is ScenarioOrderKind.Retrieve or ScenarioOrderKind.Discard && StorageAskRefusal(order) is { } storage)
        {
            return storage;
        }

        if (order is { Kind: ScenarioOrderKind.Trip, Learn: { } school } && SchoolRefusal(school) is { } schoolRefused)
        {
            _log.Warn(LogCategory, $"autopilot order: {order.Id} {Describe(order)}: refused: {schoolRefused.Token}: {schoolRefused.Detail}");
            return schoolRefused.Token;
        }

        _order = order;
        _log.Info(LogCategory, $"autopilot order: {order.Id} {Describe(order)}: check before: asked in the {StateName(_state)} state; it waits for the next safe point (the known state, or a lull in a fight; {LastHitNow()})");
        if (order.Errand is { } errand && _session is { } session)
        {
            HoldForSale(errand.Key, errand, session.State, () => ReferenceEquals(_order, order) && order.State == ScenarioOrderState.Waiting); // a sale that runs before its safe point never takes what it names
        }

        return null;
    }

    /// <summary>Takes back an order that has not been taken yet.</summary>
    /// <param name="why">Why, for the log.</param>
    /// <returns>True when one was waiting.</returns>
    public bool CancelOrder(string why)
    {
        if (_order is not { State: ScenarioOrderState.Waiting } order)
        {
            return false;
        }

        _order = null;
        _log.Info(LogCategory, $"autopilot order: {order.Id} {Describe(order)}: cancelled before its safe point ({why})");
        return true;
    }

    /// <summary>
    /// Why a quest order for <paramref name="key"/> is refused now, by the start-quest path's own checks with the order flag (<see cref="StartQuestRefusal"/>: the key, the quest's own level range, a once-quest done, its timer, a
    /// failure this run, a step ground with no profile; the ladder band and the run's selection are lifted), or null. The level is read live. A step ground's gate is never a refusal: it is the order's warning at its take (owner
    /// ruling 5).
    /// </summary>
    /// <param name="key">The quest's key.</param>
    public string? QuestOrderRefusal(string key) => QuestOrderRefusal(key, retry: false);

    /// <summary>
    /// <see cref="QuestOrderRefusal(string)"/> for an order asked again after a cut (M7 slice S4, docs/instructions.md section 16): with <paramref name="retry"/> the <c>set-aside</c> refusal is skipped, once, for the order's own
    /// retry (the cut, a death or a leave, set the quest aside; the retry is the one named recovery). Every other refusal stands.
    /// </summary>
    /// <param name="key">The quest's key.</param>
    /// <param name="retry">True for the order's retry after a cut.</param>
    public string? QuestOrderRefusal(string key, bool retry) => QuestOrderRefusal(key, retry, steps: null);

    /// <summary><see cref="QuestOrderRefusal(string, bool)"/> over the order's step range (<c>&lt;from&gt;-&lt;to&gt;</c>, 0-based; null for every step), which the step grounds' check reads.</summary>
    /// <param name="key">The quest's key.</param>
    /// <param name="retry">True for the order's retry after a cut.</param>
    /// <param name="steps">The order's step range, or null.</param>
    internal string? QuestOrderRefusal(string key, bool retry, string? steps)
    {
        if (QuestOf(key) is not { } quest)
        {
            if (QuestNotOffered(key) is not { } notHers)
            {
                return "unknown-quest";
            }

            _log.Info(LogCategory, $"autopilot order: quest {key}: {notHers}");
            return QuestCatalog.NotOfferedToken;
        }

        if (_session is not { } session)
        {
            return null; // nothing read yet: the take checks again
        }

        var level = session.State.Self.Qualities.TryGetInt(PlayerQualities.LevelProperty, out var read) ? read : 0;
        var token = StartQuestRefusal(key, level, session.Clock.Time.GetUtcNow(), order: true, steps) is { } why ? QuestOrderToken(why, _context.QuestTimersInUse, quest) : null;
        if (retry && token == AutopilotQuestRule.SetAsideRefusal)
        {
            _log.Info(LogCategory, $"autopilot order: quest {key}: check before: set-aside ({AsideText(key)}) is skipped once: the order is asked again after its cut (the one named recovery)");
            return QuestOrderGroundFact(quest, steps) is { } fact ? QuestOrderToken(fact, _context.QuestTimersInUse, quest) : null; // the rule after set-aside still stands for the retry
        }

        return token;
    }

    /// <summary>
    /// The owner's ruling 5 at a quest order's take: the gate of each step ground in its range (<see cref="QuestOrderWarning"/>) is named a warning on the order, logged as a warning, and the order runs. Read live at the home take, as
    /// the refusal it replaces was, so the buffs standing now are what it reads.
    /// </summary>
    private void WarnQuestGate(ScenarioOrder order, Quest quest)
    {
        if (QuestOrderWarning(quest, order.Steps) is not { } warning)
        {
            return;
        }

        order.Warn(warning);
        _log.Warn(LogCategory, $"autopilot order: {order.Id} {Describe(order)}: check before: warning {warning}: the order runs past it (owner ruling 5: a model's order is never refused for a risk)");
    }

    private static string Describe(ScenarioOrder order) => order.Kind switch
    {
        ScenarioOrderKind.Trip => order.Learn is { } school ? "trip (learn school " + school.Word + ")" : "trip",
        ScenarioOrderKind.Rebuff => "rebuff",
        ScenarioOrderKind.RebuffBot => "rebuff bot",
        ScenarioOrderKind.Quest => "quest " + order.Arg + (order.Steps is { } s ? " steps " + s : string.Empty),
        ScenarioOrderKind.Errand => string.Create(CultureInfo.InvariantCulture, $"errand {order.Arg} ({order.Errand?.Items.Count ?? 0} item(s))"),
        ScenarioOrderKind.Hunt => "hunt " + (order.Hunt?.Ground ?? order.Arg),
        ScenarioOrderKind.Villa => "villa " + (order.Villa?.Until.ToString().ToLowerInvariant() ?? "step"),
        ScenarioOrderKind.Retrieve or ScenarioOrderKind.Discard => order.KindToken + " " + StorageOrderRule.ItemsText(order.Storage?.Guids ?? []),
        _ => "kind " + order.Kind.ToString().ToLowerInvariant(), // no arm takes it (OrderNoArm): the line names the kind
    };

    /// <summary>True when the safe points have an arm for <paramref name="kind"/> (the known state's, the lull's and the fight's end's); any other kind ends <c>failed:no-arm</c> where it is met (<see cref="OrderNoArm"/>).</summary>
    private static bool HasArm(ScenarioOrderKind kind) => kind is ScenarioOrderKind.Trip or ScenarioOrderKind.Rebuff or ScenarioOrderKind.RebuffBot or ScenarioOrderKind.Quest or ScenarioOrderKind.Errand or ScenarioOrderKind.Hunt or ScenarioOrderKind.Villa or ScenarioOrderKind.Retrieve or ScenarioOrderKind.Discard;

    /// <summary>A villa order's refusal when it is asked: none with no ask (a fault in its owner, <c>no-villa</c>), or its check's refusal; null when it may wait for its safe point.</summary>
    private string? VillaAskRefusal(ScenarioOrder order)
    {
        if (order.Villa is not { } ask)
        {
            _log.Warn(LogCategory, $"autopilot order: {order.Id} {Describe(order)}: refused: {NoVillaToken}: a villa order needs its end and who asked (a fault in its owner)");
            return NoVillaToken;
        }

        return VillaVerdict(order.Id, ask) is { Answer: VillaOrderAnswer.Refuse } refused ? refused.Token : null;
    }

    /// <summary>
    /// The loud default arm (docs/instructions.md section 8): an order whose kind no arm takes is taken at the safe point that met it and ends there, <c>failed:no-arm</c>, its detail naming the kind; nothing is begun for it, so the
    /// activity goes on and the next order is asked (an order left taken would answer <c>busy</c> for good).
    /// </summary>
    private void OrderNoArm(ScenarioOrder order, string where)
    {
        if (order.State != ScenarioOrderState.Taken)
        {
            OrderTake(order, where);
        }

        _log.Warn(LogCategory, $"autopilot order: {order.Id} {Describe(order)}: no-arm: no arm at the {where} takes the order kind {order.Kind}: it ends failed:no-arm and the next order is asked");
        OrderEnd(order, ok: false, "failed:no-arm", $"check before at the {where}: no arm takes the order kind {order.Kind}; nothing was begun");
    }

    /// <summary>
    /// True when the order in hand is a taken quest order for <paramref name="key"/>, or a taken errand order whose compiled key it is (read before its check after ends it), so every way the quest station's errand ends or is dropped
    /// ends either by name.
    /// </summary>
    private bool QuestOrderInHand(string key) => _order is { State: ScenarioOrderState.Taken } order
        && order.Kind switch
        {
            ScenarioOrderKind.Quest => order.Arg == key,
            ScenarioOrderKind.Errand => order.Errand?.Key == key,
            _ => false,
        };

    /// <summary>Each frame: a taken trip's check after (its count rose, or it was given up), a taken errand's running step, and a run that ended under an order.</summary>
    private void OrderWatch()
    {
        if (_order is not { Ended: false } order)
        {
            return;
        }

        if (_end != ScenarioStatus.Running)
        {
            OrderEnd(order, ok: false, "failed:run-ended", $"the run ended ({StopName ?? "?"}) before the order's work did");
            return;
        }

        VillaOrderFetchWatch();
        CarriedDropWatch();

        if (order is { State: ScenarioOrderState.Taken, Kind: ScenarioOrderKind.Errand, Plan: { } plan } && _questKey == order.Arg && ErrandStep is { } step && step != order.ShownStep)
        {
            order.ShownStep = step;
            order.Detail = string.Create(CultureInfo.InvariantCulture, $"step {step + 1} of {plan.Steps.Count}"); // the quest run's 0-based step, shown from 1
            return;
        }

        if (order.State != ScenarioOrderState.Taken || order.Kind != ScenarioOrderKind.Trip)
        {
            return;
        }

        if (TripsGivenUp > order.GiveUpsAt)
        {
            OrderEnd(order, ok: false, "failed:trip-given-up", "check after: the trip failed twice and was given up for this cycle");
        }
    }

    private void OrderEnd(ScenarioOrder order, bool ok, string outcome, string detail)
    {
        order.State = ok ? ScenarioOrderState.Done : ScenarioOrderState.Failed;
        order.Outcome = outcome;
        order.Detail = detail;
        if (order.Learn is not null && ReferenceEquals(_context.Facts.LearnSchool, order.Learn))
        {
            _context.Facts.LearnSchool = null; // the school step buys for an order in hand only
        }
        _log.Info(LogCategory, $"autopilot order: {order.Id} {Describe(order)}: {(ok ? "done" : "failed")}: {outcome}: {detail}");
    }

    private void OrderTake(ScenarioOrder order, string where)
    {
        order.State = ScenarioOrderState.Taken;
        order.TakenAt = where;
        order.TakenInState = _state;
        order.TakenClock = _clock;
        order.TripsAt = TripsMade;
        order.GiveUpsAt = TripsGivenUp;
        _log.Info(LogCategory, OrderTakenLine(order, where, _state));
    }

    // Get-ClimbM6Verdict rejects every accepted external order, including legacy lines of unknown origin.
    internal static string OrderTakenLine(ScenarioOrder order, string where, AutopilotState state)
    {
        var source = order.Automatic ? "autopilot decision" : "autopilot order";
        return $"{source}: {order.Id} {Describe(order)}: taken at the {where} ({StateName(state)} state, no hostile in reach): act";
    }

    /// <summary>The known state's safe point (as the seat's: <see cref="SeatAtKnownState"/>): the order acts here, or null to let the known state decide.</summary>
    private ScenarioStatus? OrderAtKnownState(IGameSessionView session)
    {
        if (_carriedDrop is not null)
        {
            return CarriedDropStep(session); // a discard's drop where she stands, taken here at an earlier frame: it runs to its check after
        }

        if (!ControlAvailable || _audit is not null)
        {
            return null;
        }

        var place = Classify(session.State, _ground);
        if (!CanSwitchAt(place))
        {
            SalvageAbort();
            return null;
        }

        _safePointAt = _clock;
        if (LeaseEndAtKnownState(session))
        {
            return ScenarioStatus.Running; // the lease's end waits out the move-on run's first second here
        }

        if (ItemDropsAtKnownState(session) is { } dropping)
        {
            return dropping; // her settings file's DROP words, one item at a time (AutopilotScenario.ItemDrops.cs)
        }

        if (SalvageAtKnownState(session) is { } salvaging)
        {
            return salvaging; // her [Salvage] materials (AutopilotScenario.Salvage.cs)
        }

        WayOutPotionAtStart(session, place == AutopilotPlace.Home); // the way out's start buy (AutopilotScenario.WayOutPotion.cs): an order it asks is taken below
        if (_order is not { State: ScenarioOrderState.Waiting } order)
        {
            return ResumeCutErrand(place == AutopilotPlace.Home) ?? VillaFetchAtHome(place == AutopilotPlace.Home);
        }

        var home = place == AutopilotPlace.Home;
        switch (order.Kind)
        {
            case ScenarioOrderKind.Trip:
                if (SchoolTakeEnds(order, "known-state"))
                {
                    return null; // a school order refused or already true: the known state decides as if no order were asked
                }

                OrderTake(order, "known-state");
                return OrderBegin(order, AutopilotState.Trip, TripSpec(forced: true), order.Learn is { } school
                    ? $"order {order.Id}: one logistics trip now, buying every unknown {school.Word} spell (sale, buys, supplies, back)"
                    : $"order {order.Id}: one logistics trip now (sale, buys with the scroll plan, supplies, back)");
            case ScenarioOrderKind.Rebuff:
                OrderTake(order, "known-state");
                return OrderBegin(order, AutopilotState.Buff, home ? BuffSpec : GroundBuffSpec(start: true), $"order {order.Id}: her own pass now, from her spell bar (every line due within a buff cycle)");
            case ScenarioOrderKind.RebuffBot when home:
                OrderTake(order, "known-state");
                return OrderBegin(order, AutopilotState.Buff, BuffBotSpec, $"order {order.Id}: the buff bot's stop now");
            case ScenarioOrderKind.Quest when home:
                return OrderQuestAtHome(order);
            case ScenarioOrderKind.Errand when home || InPack(order.Errand):
                return OrderErrandTake(session, order); // an errand on what she holds runs on the ground too
            case ScenarioOrderKind.Villa when home:
                return VillaOrderTake(order);
            case ScenarioOrderKind.Discard when DiscardHere(order) is { } verdict:
                return CarriedDropTake(order, verdict); // the pieces she carries go where she stands, home or ground, before any villa half; a refusal ends it here
            case ScenarioOrderKind.Retrieve or ScenarioOrderKind.Discard when home:
                return StorageOrderTake(order);
            case var kind when OrderStartsFromHome(kind):
                return OrderGoHome(order, "known-state");
            case ScenarioOrderKind.Hunt:
                if (HuntTake(order, "known-state"))
                {
                    _ladderCycle = -1; // this frame's cycle check, which follows, reads the lease's steer
                }
                else if (home && Rating.RatedSwitch.Mine(order) && _options.FirstPick.Armed)
                {
                    // The host sees the failed take after this tick. Never leave
                    // on the old ground in the same tick as a refusal or wait.
                    return ScenarioStatus.Running;
                }

                return null;
            default:
                OrderNoArm(order, "known-state");
                return null; // the known state decides as if no order were asked
        }
    }

    /// <summary>True for an errand whose every item acts on what she holds (an equip): nothing to walk to, buy or hand over, so it runs where she stands on the ground and never takes the way home.</summary>
    internal static bool InPack(ErrandAsk? ask) => ask is { Items.Count: > 0 } && ask.Items.All(i => i.Do == "equip");

    /// <summary>True for an order the known state takes only at home, going home first from anywhere else (<see cref="OrderAtKnownState"/>; read at a trip's end too, <see cref="HomeJobAtTripEnd"/>).</summary>
    private static bool OrderStartsFromHome(ScenarioOrderKind kind) =>
        kind is ScenarioOrderKind.RebuffBot or ScenarioOrderKind.Quest or ScenarioOrderKind.Errand or ScenarioOrderKind.Villa or ScenarioOrderKind.Retrieve or ScenarioOrderKind.Discard;

    private bool ReturnForTravelOrder()
    {
        if (_state != AutopilotState.Travel || !ReferenceEquals(_spec, RungOutSpec) ||
            _order is not { State: ScenarioOrderState.Waiting } order ||
            !(order.Kind == ScenarioOrderKind.Trip || OrderStartsFromHome(order.Kind)) || !OrderLeavesTheGround(order) ||
            !ControlAvailable || _deathSeen || _finalStop is not null || _keeperBack is not null || _survivalHeld ||
            _hostiles is null || !_departureWait.Quiet(_hostiles, _clock) || !_inPlaceWait.Quiet(_hostiles, _clock))
            return false;

        // A home order must have a real way back from the intermediate place.
        return HomeDecision()?.Way is TravelWay.AtHome or TravelWay.Recall or TravelWay.RungChange;
    }

    /// <summary>
    /// The fight's lull, its last arm (as <see cref="SeatAtLull"/>): the reason the fight is asked to stop for, or null. An order that takes her off the ground leaves in a lull, as every departure does; one that acts where she
    /// stands also waits for no hostile in reach.
    /// </summary>
    private FightStopReason? OrderAtLull(IStoppableFight fight)
    {
        if (_session is { } session)
        {
            ReadPolicy(session, "lull"); // the pins and keeps, before the lull's guards (AutopilotScenario.Policy.cs)
        }

        if (!CanSwitchInFight(fight))
        {
            return null;
        }

        var clear = _inPlaceWait.Quiet(_hostiles, _clock);
        if (clear)
        {
            _safePointAt = _clock;
            if (fight is not FightScenario && _session is { } view)
            {
                ReadSettings(view, lull: true);
            }
        }

        if (_order is not { State: ScenarioOrderState.Waiting } order || !(OrderLeavesTheGround(order) ? _departureWait.Quiet(_hostiles, _clock) : clear))
        {
            return null;
        }

        if (!HasArm(order.Kind))
        {
            OrderNoArm(order, "lull");
            return null; // the fight is not asked to stop for an order nothing acts on: it goes on
        }

        _leaseStop = order.Kind == ScenarioOrderKind.Hunt;
        if (_leaseStop)
        {
            if (!HuntTake(order, "lull") || string.Equals(order.Hunt!.Ground, _ground.Key, StringComparison.Ordinal))
            {
                _leaseStop = false;
                return null; // refused, met already or waiting; or armed on the ground she fights on: the fight goes on and counts at once
            }

            _ladderCycle = -1; // however the fight ends, the next known state reads the lease's steer
            return OrderStop;
        }

        if (order.Kind == ScenarioOrderKind.Trip && SchoolTakeEnds(order, "lull"))
        {
            return null; // a school order refused or already true: the fight goes on
        }

        OrderTake(order, "lull");
        return OrderStop;
    }

    /// <summary>True for an order whose take in the fight sends her off the ground (<see cref="OrderAfterFight"/>'s arms); the others act where she stands.</summary>
    private bool OrderLeavesTheGround(ScenarioOrder order) => order.Kind switch
    {
        ScenarioOrderKind.Trip or ScenarioOrderKind.RebuffBot or ScenarioOrderKind.Quest or ScenarioOrderKind.Villa or ScenarioOrderKind.Retrieve => true,
        ScenarioOrderKind.Errand => !InPack(order.Errand),
        ScenarioOrderKind.Discard => DiscardHere(order) is null,
        ScenarioOrderKind.Hunt => !string.Equals(order.Hunt?.Ground, _ground.Key, StringComparison.Ordinal),
        _ => false,
    };

    /// <summary>
    /// M7 S3 (the review's scenario#5; it predates S3): the fight asked to stop for an order taken at its lull (<see cref="OrderAtLull"/>: taken, no station of its own yet) ended in a death or failed instead of by that stop, so
    /// <see cref="OrderAfterFight"/> never runs and nothing begins the order's work (the fold's reset to waiting reads a stop the fight's end has already cleared). Check before: the order is that one, taken at the lull with no
    /// station; then it ends by name, <c>failed:&lt;kind&gt;:fight-ended</c>, and the next order is asked. Left taken, every later order was answered <c>busy</c> until the run ended.
    /// </summary>
    /// <param name="died">A death was seen in the fight's last step.</param>
    /// <param name="why">The fight's failure, when it failed.</param>
    private void OrderLullFightEnded(bool died, string? why)
    {
        if (_order is not { State: ScenarioOrderState.Taken, Spec: null, TakenAt: "lull" } order)
        {
            return;
        }

        order.Cut = died; // M7 slice S4: a death is a cut (taken once again); a fight that failed is not
        OrderEnd(order, ok: false, "failed:" + order.KindToken + ":fight-ended", died
            ? "check after: the fight it was taken in ended in a death before the order's work began; nothing begins it now"
            : $"check after: the fight it was taken in failed ({why ?? "failed"}) before the order's work began; nothing begins it now");
    }

    /// <summary>The fight stopped for an order in its lull: the order's station begins.</summary>
    private ScenarioStatus OrderAfterFight()
    {
        if (_leaseStop)
        {
            _leaseStop = false;
            EndCycle("order-hunt"); // the cycle's check takes the lease's ground: rung-moved:<rung>, a normal rung change
            return EnterKnown("the fight stopped for a hunt order whose lease is armed on another ground");
        }

        if (_order is not { State: ScenarioOrderState.Taken } order)
        {
            return EnterKnown("the fight stopped for an order that is no longer asked");
        }

        switch (order.Kind)
        {
            case ScenarioOrderKind.Trip:
                return OrderBegin(order, AutopilotState.Trip, TripSpec(forced: true), $"order {order.Id}: one logistics trip now, from the lull ({LastHitNow()})");
            case ScenarioOrderKind.Rebuff:
                return OrderBegin(order, AutopilotState.Buff, GroundBuffSpec(start: true), $"order {order.Id}: her own pass now, in the ground, from her spell bar");
            case ScenarioOrderKind.Errand when InPack(order.Errand):
                order.State = ScenarioOrderState.Waiting;
                order.Detail = "taken where she stands: every item acts on what she holds";
                return EnterKnown($"order {order.Id}: {Describe(order)} where she stands, at the lull ({LastHitNow()})");
            case ScenarioOrderKind.Discard when DiscardHere(order) is not null:
                order.State = ScenarioOrderState.Waiting; // the known state that follows takes it where she stands, or refuses it there
                return EnterKnown($"the fight stopped for the order {order.Id}: the pieces she carries are dropped where she stands");
            case ScenarioOrderKind.RebuffBot or ScenarioOrderKind.Quest or ScenarioOrderKind.Errand or ScenarioOrderKind.Villa or ScenarioOrderKind.Retrieve or ScenarioOrderKind.Discard:
                return OrderGoHome(order, "lull");
            default:
                OrderNoArm(order, "fight's end");
                return EnterKnown($"the fight stopped for the order {order.Id}, whose kind no arm takes");
        }
    }

    private ScenarioStatus OrderBegin(ScenarioOrder order, AutopilotState state, StationSpec spec, string why)
    {
        order.Spec = spec;
        order.Detail = why;
        if (order.Learn is { } school)
        {
            _context.Facts.LearnSchool = school; // the trip's school step reads it (ResupplyRun.PlanSchool); OrderEnd clears it
        }

        return BeginRun(state, spec, why);
    }

    /// <summary>
    /// An errand order at the home known state: the take's checks, the compile and the errand from home (<see cref="OrderErrandAtHome"/>); once it is taken, its compiled quest and step map are kept on the order (its plan, read
    /// from the order quest book and the take).
    /// </summary>
    private ScenarioStatus? OrderErrandTake(IGameSessionView session, ScenarioOrder order)
    {
        var started = OrderErrandAtHome(session, order, order.Errand!);
        if (order.State == ScenarioOrderState.Taken && order.Arg is { } key)
        {
            order.Plan = _context.OrderQuests.Find(key);
            order.Map = _errandTakes.GetValueOrDefault(key)?.Map;
        }

        return started;
    }

    /// <summary>The bot and a quest start from home: the way home first; the order waits again and is taken at the known state at home.</summary>
    private ScenarioStatus OrderGoHome(ScenarioOrder order, string where)
    {
        order.State = ScenarioOrderState.Waiting;
        order.WentHome = true;
        order.Detail = "the way home first; it is taken at home";
        var heard = where == "lull" ? $" ({LastHitNow()})" : string.Empty;
        _log.Info(LogCategory, $"autopilot order: {order.Id} {Describe(order)}: at the {where} away from home: the way home first; the order is taken at the known state at home{heard}");
        return BeginRun(AutopilotState.Travel, HomeSpec(), $"order {order.Id}: the way home for {Describe(order)}");
    }

    /// <summary>A quest order at home: the start-quest path's checks again (the state moved since the ask), then the errand, which waits for the stay's town stop when it has not run (<see cref="ErrandHomeFirst"/>).</summary>
    private ScenarioStatus? OrderQuestAtHome(ScenarioOrder order)
    {
        var key = order.Arg ?? string.Empty;
        if (QuestOrderRefusal(key, order.Retry, order.Steps) is { } refused)
        {
            OrderTake(order, "known-state");
            OrderEnd(order, ok: false, "refused:" + refused, $"check before at home: the start-quest path refuses {key} ({refused})");
            return null;
        }

        if (QuestOf(key) is not { } quest)
        {
            OrderTake(order, "known-state");
            OrderEnd(order, ok: false, "refused:unknown-quest", $"check before at home: no quest of the book or the catalog has the key {key} now");
            return null;
        }

        // Orders run before the level-up cycle checks her protections. A full daily
        // order can take her straight from the giver into combat. Keep it queued
        // through the same bounded recast as an automatic hunt. A turn-in can go now.
        var (first, last) = StepRange(order.Steps, quest.Steps.Count);
        if (_ladderCycle != _cycle && DailyQuests.Is(key) && _session is { } session &&
            quest.Steps.Any(s => s.Kind == QuestStepKind.Kill && s.Index >= first && s.Index <= last) &&
            GateRecastFirst(session, _ladder ??= _options.RoleLadder, session.State.Self.Qualities.Level) is { } recast)
        {
            return recast;
        }

        OrderTake(order, "known-state");
        WarnQuestGate(order, quest);
        var steps = order.Steps;
        if (steps is null && key == CrystallineCrag.Quest && _session is { } live &&
            _options.KillTasks.FirstOrDefault(t => t.Key == key) is { } crag &&
            Grounds.GroundCatalog.TryGet(crag.Ground) is { Portal: { } portal } dungeon &&
            _context.Facts.TieOf(dungeon) == PortalTie.Tied &&
            crag.CragResumeSteps(RecallReadiness.PortalRecall(live.State, _context.Facts, _context.Spells, portal.RecallSpell).Castable) is { } resume)
        {
            steps = resume;
            _log.Info(LogCategory, $"order {order.Id}: {key} has {crag.Counter}/{crag.Count} confirmed, resume steps {resume} through the tied portal");
        }
        var started = StartErrand(QuestThen.Home, forced: false, key, JourneyPlans.FromHome, ladder: quest.Ladder is not null, QuestPurpose.Order, $"order {order.Id}: the quest {key} now by the start-quest path, from home", steps);
        if (started is null)
        {
            OrderEnd(order, ok: false, "failed:held", $"the errand's own check holds {key} (the line above names it)");
            return null;
        }

        order.Detail = OrderWaitsForStop(order, key) ? TownStopWaitDetail : $"the quest {key}'s errand runs";
        return started;
    }

    /// <summary>The kept call of an order's errand started (<see cref="ErrandPendingStarts"/>): the order's detail says the errand runs, no longer that it waits for the town stop.</summary>
    /// <param name="key">The errand's quest key.</param>
    private void OrderErrandBegan(string key)
    {
        if (!QuestOrderInHand(key) || _order is not { Detail: TownStopWaitDetail } order)
        {
            return;
        }

        order.Detail = order.Kind == ScenarioOrderKind.Errand && _context.OrderQuests.Find(key) is { } booked ? ErrandRunsDetail(key, booked) : $"the quest {key}'s errand runs";
    }

    /// <summary>The quest station ended: a quest order of that key reads it as its check after.</summary>
    private void OrderQuestEnded(string key, bool done, string? why)
    {
        if (_villaOrderFetch == key && !done)
        {
            _villaOrderFetchWhy = why ?? "not-done"; // the villa order's fetch ends by this reason (VillaOrderFetchWatch); a done one ends in VillaFetchEnded or VillaOrderFetchDone
        }

        if (!QuestOrderInHand(key) || _order is not { } order)
        {
            return;
        }

        order.Cut = !done && IsCut(why); // M7 slice S4: a death, a cut or a survival leave is a cut (taken once again); a station's own failure is not
        if (order.Kind == ScenarioOrderKind.Errand)
        {
            if (ErrandStep is { } step && step > (order.ShownStep ?? -1))
            {
                order.ShownStep = step; // a step begun since the last frame's watch: the cut may have come in it
            }

            OrderErrandEnded(order, key, done, why);
            return;
        }

        OrderEnd(order, done, done ? "task-done:quest:" + key : "failed:quest:" + key + ":" + JourneyVerdict.Token(why ?? "not-done"), done ? $"check after: the quest station ended with {key} done" : $"check after: the quest station ended without {key} done ({why ?? "not done"})");
    }

    /// <summary>
    /// An errand order's check after: <c>errand-done:&lt;key&gt;</c> only when the compiled quest ended done and every item's result (<see cref="ScenarioOrder.Results"/>, named in this frame) is done; otherwise
    /// <c>failed:errand:&lt;key&gt;:&lt;token&gt;</c>, by the first failed item's result (<c>buy:purse-short</c>, <c>equip:proof</c>), else the station's own reason. A cut (a death, a reconnect, a survival leave) leaves no results.
    /// </summary>
    private void OrderErrandEnded(ScenarioOrder order, string key, bool done, string? why)
    {
        if (order.Cut)
        {
            order.Results = null; // a cut names no item: its owner takes the order again, and the take reads each item afresh
        }

        var results = order.Results;
        var failed = results?.FirstOrDefault(r => !r.Done);
        var allDone = done && results is { Count: > 0 } && failed is null;
        var each = results is null ? "no item's result was named" : string.Join(", ", results.Select(r => r.Id + " " + r.Name));
        if (allDone)
        {
            OrderEnd(order, ok: true, "errand-done:" + key, $"check after: the compiled errand {key} ended done and every item is done ({each})");
            return;
        }

        var token = failed?.Name ?? JourneyVerdict.Token(done ? "results-unread" : why ?? "not-done");
        OrderEnd(order, ok: false, "failed:" + order.KindToken + ":" + token, done
            ? $"check after: the compiled errand {key}'s station ended done, and {(failed is null ? "no item's result was read (TODO(m7-s5-errand-results-unread))" : $"item {failed.Id} is not shown done ({failed.Detail})")} ({each})"
            : $"check after: the compiled errand {key} ended without every item done ({why ?? "not done"}; {each})");
    }

    /// <summary>The errand's results are kept on its order (<see cref="ScenarioOrder.Results"/>), which its owner reads for each item's report.</summary>
    partial void OnErrandResults(ScenarioOrder order, IReadOnlyList<ErrandItemResult> results) => order.Results = results;

    /// <summary>
    /// The errand of a taken quest order for <paramref name="key"/> was dropped before its quest station began (the stock trip before it, <see cref="ErrandStocksFirst"/>, was lost, or its own check held it), so nothing starts it again
    /// for the order; left taken, every later order would be refused <c>busy</c> until the run ends. Check before the end: no quest station runs (<c>_questTripActive</c>) and no stock trip waits for an errand (<c>_errandPending</c>), so its work is truly gone; then
    /// the order ends by name, <c>failed:quest:&lt;key&gt;:&lt;token&gt;</c>. An order still waiting (for its own trip first, or the way home from a lull) is not taken and is never ended here.
    /// </summary>
    /// <param name="key">The errand's quest key.</param>
    /// <param name="token">The drop's token in the name.</param>
    /// <param name="what">The drop in words, for the detail.</param>
    private void OrderQuestDropped(string key, string token, string what)
    {
        if (!QuestOrderInHand(key) || _order is not { } order)
        {
            return;
        }

        if (_questTripActive || _errandPending is not null)
        {
            _log.Warn(LogCategory, $"autopilot order: {order.Id} {Describe(order)}: check before: {what}, but {(_questTripActive ? "a quest station runs (" + _questKey + ")" : "a stock trip still waits for the errand " + _errandPending!.Key)}: the order stays taken");
            return;
        }

        order.Results = null; // a drop names no item: the errand never began
        OrderEnd(order, ok: false, "failed:" + order.KindToken + ":" + JourneyVerdict.Token(token), $"check after: {what}: the errand never began and nothing starts it again for the order (no quest station runs and no stock trip waits for it)");
    }

    /// <summary>A station the order began ended: a buff order reads it as its check after.</summary>
    private void OrderStationEnded(bool ok, string? why)
    {
        if (_order is not { State: ScenarioOrderState.Taken } order || order.Spec is null || !ReferenceEquals(order.Spec, _spec))
        {
            return;
        }

        if (order.Kind is ScenarioOrderKind.Rebuff or ScenarioOrderKind.RebuffBot)
        {
            OrderEnd(order, ok, ok ? (order.Kind == ScenarioOrderKind.Rebuff ? "rebuff-done" : "bot-done") : "failed:buff:" + JourneyVerdict.Token(why ?? "failed"), ok ? $"check after: the {_spec!.Name} station ended well" : $"check after: the {_spec!.Name} station failed ({why ?? "failed"})");
        }
    }

    /// <summary>A logistics trip ended well (counted): a trip order's check after, at once (the trip's end may start an errand in the same step).</summary>
    private void OrderTripEnded(string fields)
    {
        if (_order is { State: ScenarioOrderState.Taken, Kind: ScenarioOrderKind.Trip, Learn: { } school } learning && TripsMade > learning.TripsAt)
        {
            SchoolTripEnded(learning, school);
            return;
        }

        if (_order is { State: ScenarioOrderState.Taken, Kind: ScenarioOrderKind.Trip } trip && TripsMade > trip.TripsAt)
        {
            OrderEnd(trip, ok: true, "trip-done", string.Create(CultureInfo.InvariantCulture, $"check after: the trip's station ended well (trips this run {trip.TripsAt} -> {TripsMade}): sold {Int(fields, "sold")}, bought {Int(fields, "bought")}, scrolls {Int(fields, "scrolls_bought")}"));
        }
    }

    /// <summary>
    /// The errand fight's lull (a trip order only; the quest station's own fight, the Trip state; <see cref="HuntLull"/>): the errand is cut where she stands with nothing in reach, the trip runs, and the errand runs again from home afterwards, from what she
    /// holds (<see cref="QuestResume"/>: a hunt-until counts the items held, so its count is kept). Null when there is no such lull.
    /// </summary>
    private ScenarioStatus? OrderAtErrandLull(IGameSessionView session)
    {
        if (_order is not { State: ScenarioOrderState.Waiting, Kind: ScenarioOrderKind.Trip } order || !_questTripActive || _run is not IStationSubFight station || station.SubFight is not { } fight)
        {
            return null;
        }

        if (fight.StopReason is not null || _stopAsked is not null || HuntLull(session, fight) is not null)
        {
            return null;
        }

        if (SchoolTakeEnds(order, "errand-lull"))
        {
            return null; // a school order refused or already true: the errand's fight goes on
        }

        var key = _questKey;
        var held = HuntHeld(key);
        var name = _spec!.Name;
        OrderTake(order, "errand-lull");
        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"autopilot order: {order.Id} trip: check before: the errand {key}'s fight is in a lull ({LastHitNow()}) at {Cell(session)} with {held} of its hunted items held: act: the errand is cut, the trip runs, and the errand runs again from home from what she holds"));
        var ladder = _questLadderErrand;
        FoldInFlight(clearFinal: false);
        _phase = RunPhase.Done;
        _context.Observer.StationEnded(name, false, _clock);
        _questTripActive = false;
        _questLadderErrand = false;
        _errandAfterTrip = ladder; // a ladder errand: the trip's end calls it again by its own rule, from where the trip ends (the path the stock's errand takes)
        _resumeErrand = ladder ? null : (key, false, null); // any other errand: from home, at the next known state there
        return OrderBegin(order, AutopilotState.Trip, TripSpec(forced: true), $"order {order.Id}: one logistics trip now, from the errand {key}'s lull ({LastHitNow()})");
    }

    /// <summary>After an order's trip cut an errand that is not a ladder errand: at home, the errand runs again by its own start, from what she holds; on the ground, the way home first. Null when none was cut.</summary>
    private ScenarioStatus? ResumeCutErrand(bool home)
    {
        if (_resumeErrand is not { } cut || _order is { Ended: false, Kind: ScenarioOrderKind.Trip })
        {
            return null;
        }

        if (!home)
        {
            _log.Info(LogCategory, $"autopilot order: the errand {cut.Key} the order's trip cut runs again from home: the way home first");
            return BeginRun(AutopilotState.Travel, HomeSpec(), $"the way home for the errand {cut.Key} the order's trip cut");
        }

        _resumeErrand = null;
        var held = HuntHeld(cut.Key);
        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"autopilot order: the errand {cut.Key} the order's trip cut runs again from home: check before: {held} of its hunted items held (its hunt counts from there)"));
        return StartErrand(QuestThen.Home, forced: false, cut.Key, JourneyPlans.FromHome, cut.Ladder, QuestPurpose.Resume, $"the errand {cut.Key} again after the order's trip (its count kept: {held} held)", cut.Steps);
    }

    // ---------------------------------------------------------------------------------------------- M7 slice S4: the reads a resumed order makes first

    /// <summary>The refusal of an errand order asked without its items, or whose argument is not its compiled key (a fault in its owner).</summary>
    private const string NoErrandToken = "no-errand";

    /// <summary>The refusal of a villa order asked without its ask (a fault in its owner).</summary>
    private const string NoVillaToken = "no-villa";

    /// <summary>M7 slice S4: a trip is owed (a death's, a cut trip's, the counters'): the run makes it first, so a resumed trip-class order waits for it.</summary>
    public bool TripPending => _tripPending;

    /// <summary>M7 slice S4 (Already for a quest): true when the quest timers in use record a completion of <paramref name="key"/> at or after <paramref name="since"/> (the order's acceptance).</summary>
    /// <param name="key">The quest's key.</param>
    /// <param name="since">When the order was accepted (UTC).</param>
    public bool QuestCompletedSince(string key, DateTimeOffset since) => _context.QuestTimersInUse.Get(key)?.LastCompleted >= since;

    /// <summary>
    /// M7 slice S4 (Already for her own rebuff): how many of her wanted buff lines are under the re-buff margin now (<c>BuffCycle.RebuffDue</c>, the read the start audit makes); null with no session yet, or while the armour
    /// memory is not seeded (the armour lines cannot be judged one by one then).
    /// </summary>
    public int? RebuffLinesDue()
    {
        if (_session is not { } session)
        {
            return null;
        }

        var cycle = BuffReads(session);
        return cycle.SeedPending ? null : cycle.RebuffDue(_clock, _buffOptions.RebuffMarginSeconds).Count;
    }

    /// <summary>True for the reasons a quest order's errand was cut rather than failed: a death, a cut (a reconnect, a re-login, a cut station), a survival leave (<c>retreat:&lt;token&gt;</c>).</summary>
    private static bool IsCut(string? why) => why is "death" or "cut" || why?.StartsWith("retreat:", StringComparison.Ordinal) == true;
}
