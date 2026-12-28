using System.Globalization;
using System.Runtime.CompilerServices;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>What the villa track knows across the runs of one session (the scenario is made again each run): the half pair the last hand-in left at the Agent, and whether this session asked the server for the house status.</summary>
public sealed class VillaMemory
{
    private static readonly ConditionalWeakTable<GameState, VillaMemory> PerSession = new();

    /// <summary>The memory of the session behind <paramref name="state"/>.</summary>
    /// <param name="state">The session's read model.</param>
    public static VillaMemory For(GameState state) => PerSession.GetOrCreateValue(state ?? throw new ArgumentNullException(nameof(state)));

    /// <summary>True when the last hand-in ended on the Agent's first-stone line (<c>half_pending=yes</c>). Lost with the session: a stone given then is only a new first stone, never a loss.</summary>
    public bool HalfPending { get; set; }

    /// <summary>True once this session sent its HouseQuery. A re-login clears it: leaving the world drops the house status (<c>GameStateReducer.DropHouseForLeave</c>).</summary>
    public bool Queried { get; set; }
}

/// <summary>
/// M6 villa, the climb's wiring (the owner's ruling, 2026-11-15: packs first, and then ideally a villa): the level up job's villa schedule (<see cref="VillaSchedule"/>) at each town trip's boundary. The pieces are the villa session's stations
/// (<c>Session/Housing</c>); this file only calls them, by rule:
/// <list type="number">
/// <item>Each tick (<see cref="VillaWatch"/>): with the house status unread, one HouseQuery a session (the steps need it read before they weigh anything).</item>
/// <item>At the logistics trip's end, after a ladder errand that waited for its trip (<see cref="VillaErrand"/>): the schedule's one step, logged with every step it weighed; a station step runs in the Trip state (<c>_villaActive</c>), a stone fetch is
/// a ladder errand of the quest station on the cave's file (<see cref="StartErrand"/>: from home, ready and buffed as an errand starts). Each step at most once a boundary; after each, the schedule is asked again, so a fetch can be followed
/// by its hand-in and the lockpick by the purchase.</item>
/// <item>A step's end (<see cref="VillaStepEnded"/>): check after by the station's own verdict line; a failure sets the step aside for one buff cycle (never a loop) and she goes home by the recovery's way, as after a failed ladder errand.</item>
/// <item>The cycle line's <c>villa=</c> (<see cref="VillaMarker"/>): the switch, the phase, the writs against their goal, the stones, the half pair, the money against the price and its trend an hour over the run.</item>
/// </list>
/// </summary>
public sealed partial class AutopilotScenario
{
    /// <summary>The seconds of the run the money's trend waits for before it is printed (Lifestone's own: under a quarter hour one sale swings it).</summary>
    public const double VillaTrendSeconds = 900;

    private readonly HashSet<VillaStep> _villaBoundary = [];
    private readonly List<uint> _villaScratch = [];
    private readonly HashSet<string> _villaStoreHeldNoted = new(StringComparer.Ordinal);
    private bool _villaActive; // the Trip state runs a villa station
    private VillaStep _villaStep;
    private string? _villaFetchKey; // the quest errand running is the villa's stone fetch
    private bool _villaFetchHome; // the way home for the next stone fetch runs: the known state at home asks the schedule again
    private Func<ScenarioStatus?>? _villaThenErrand; // the errand that waits for the chests' quest materials to be fetched (VillaFetchFirst)
    private int _villaFetchStonesBefore = -1; // the minor stones held when that fetch began
    private int _villaBoundaryFetches; // the fetches this boundary started (open or behind: one a walkable cave)
    private int _villaFetchesRun;
    private int _villaStepsRun;
    private double _villaMoneyAt = double.NaN;
    private long _villaMoney0;
    private bool _villaUnreadLogged;
    private ScenarioOrder? _villaOrder; // the villa order taken, whose step runs now
    private string? _villaOrderFetch; // the stone fetch that order runs
    private string? _villaOrderFetchWhy; // the quest station's reason when that fetch ended not done
    private (string Step, DateTimeOffset Utc)? _villaLastStep; // the last villa step that ended well this run, on the session clock
    private readonly Dictionary<string, VillaVerdictRead> _villaVerdicts = new(StringComparer.Ordinal); // by order id
    private readonly Dictionary<string, List<string>> _villaOrderSteps = new(StringComparer.Ordinal); // the steps each villa order ran this run, by order id
    private GameState? _chestState; // the read model the chests' carried views were put in
    private List<CheckpointChest>? _chestsCarried; // the chests' views last read from or written to the checkpoint

    /// <summary>The time the villa track reads as now (null: the session's clock); a test sets it.</summary>
    internal DateTimeOffset? VillaNowForTest { get; set; }

    /// <summary>M6 villa: the villa steps that ended well this run (the stone fetches counted apart).</summary>
    public int VillaSteps => _villaStepsRun;

    /// <summary>M6 villa: the stone fetches that ended with the stone this run.</summary>
    public int VillaFetches => _villaFetchesRun;

    /// <summary>The villa order whose step runs now, or null (the HUD reads it).</summary>
    internal ScenarioOrder? VillaOrderTaken => _villaOrder;

    /// <summary>
    /// A villa order's check now (<see cref="VillaOrderRule.Judge"/> over the schedule's read, the boundary as it stands), read by its owner before the take and by the take itself: the switch off refuses <see cref="VillaOrderRule.Off"/>,
    /// another job or task <see cref="VillaOrderRule.NotLevelUp"/>. Cached on what the read depends on, and logged only when the answer changes.
    /// </summary>
    /// <param name="id">The order's id, for the log.</param>
    /// <param name="ask">The order's ask.</param>
    internal VillaOrderVerdict VillaVerdict(string id, VillaAsk ask)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(ask);
        if (ask.Until == VillaUntil.Walk)
        {
            return VillaVerdictSay(id, !_options.VillaWalkOnly
                ? new(VillaOrderAnswer.Refuse, VillaOrderRule.WalkOnlyOff, "/villa walk is a test line, refused while --villa-walk-only is off (its default)", VillaStep.None)
                : new(VillaOrderAnswer.Run, "walk-only", "the purchase's walk to the guardian, never the purchase (--villa-walk-only=on)", VillaStep.Purchase));
        }

        if (!_options.Villa)
        {
            return VillaVerdictSay(id, new(VillaOrderAnswer.Refuse, VillaOrderRule.Off, "the villa schedule is off (--autopilot-villa=off)", VillaStep.None));
        }

        if (_options.Job != AutopilotJob.LevelUp || _options.Task.Kind != AutopilotTaskKind.Job)
        {
            var job = _options.Job.ToString().ToLowerInvariant();
            return VillaVerdictSay(id, new(VillaOrderAnswer.Refuse, VillaOrderRule.NotLevelUp, $"the villa schedule runs only under --autopilot-job=level-up (the job is {job}{(_options.Task.Kind == AutopilotTaskKind.Job ? string.Empty : ", with the task " + _options.Task.Name)})", VillaStep.None));
        }

        if (_session is not { } session)
        {
            return VillaVerdictSay(id, new(VillaOrderAnswer.Hold, VillaOrderRule.StatusUnread, "nothing is read yet: the run has no session", VillaStep.None));
        }

        var running = _villaActive || _villaFetchKey is not null;
        var key = new VillaVerdictKey(session.State.Version, _villaStepsRun, _villaFetchesRun, string.Join(",", QuestsAside.Keys.Order(StringComparer.Ordinal)), _villaBoundary.Count, _villaBoundaryFetches, running, _questTripActive, TripsMade, VillaNowForTest, ask);
        if (_villaVerdicts.TryGetValue(id, out var read) && read.Key == key)
        {
            return read.Verdict;
        }

        var verdict = VillaOrderRule.Judge(VillaSchedule.Decide(VillaRead(session)), ask, session.State.HouseStatus == HouseOwnership.Owned, _villaLastStep, running);
        if (verdict is { Answer: VillaOrderAnswer.Refuse, Token: VillaOrderRule.PurchaseToken } && _villaOrderSteps.TryGetValue(id, out var ran))
        {
            verdict = verdict with { Detail = verdict.Detail + "; the order ran before it: " + string.Join(", ", ran) };
        }

        return VillaVerdictSay(id, verdict, key);
    }

    /// <summary>Keeps <paramref name="verdict"/> for order <paramref name="id"/> and logs it when its answer or token changed; the purchase's refusal also logs its TODO as a warning.</summary>
    private VillaOrderVerdict VillaVerdictSay(string id, VillaOrderVerdict verdict, VillaVerdictKey? key = null)
    {
        var was = _villaVerdicts.GetValueOrDefault(id)?.Verdict;
        _villaVerdicts[id] = new VillaVerdictRead(key, verdict);
        if (was is not null && was.Answer == verdict.Answer && was.Token == verdict.Token)
        {
            return verdict;
        }

        _log.Info(LogCategory, $"villa: order {id}: {verdict.Answer.ToString().ToLowerInvariant()} {verdict.Token}: {verdict.Detail}");
        if (verdict is { Answer: VillaOrderAnswer.Refuse, Token: VillaOrderRule.PurchaseToken })
        {
            _log.Warn(LogCategory, $"villa: order {id}: TODO({VillaOrderRule.PurchaseTodo}): the schedule's next step is the purchase, which no model's order runs: refused {VillaOrderRule.PurchaseToken}; nothing was done");
        }

        return verdict;
    }

    /// <summary>What a villa order's cached check depends on: the state, the track's counts and flight, the objectives set aside now (villa steps and writ caves, by key), the trips, the test's clock and the ask.</summary>
    private sealed record VillaVerdictKey(long Version, int Steps, int Fetches, string Aside, int Boundary, int BoundaryFetches, bool Running, bool QuestTrip, int Trips, DateTimeOffset? NowForTest, VillaAsk Ask);

    private sealed record VillaVerdictRead(VillaVerdictKey? Key, VillaOrderVerdict Verdict);

    /// <summary>
    /// A villa order at the home known state, check, act, check: its check again (<see cref="VillaVerdict"/>); done and refused end it at once; a hold ends it <see cref="ScenarioOrder.Again"/> (its owner queues it again); a run takes
    /// it and starts the schedule's step with the boundary as it stands (<c>boundary: false</c>: a new boundary would clear the steps already run at this one). A step that does not start ends it again, <c>villa-pace:not-started</c>.
    /// </summary>
    private ScenarioStatus? VillaOrderTake(ScenarioOrder order)
    {
        var verdict = VillaVerdict(order.Id, order.Villa!);
        OrderTake(order, "known-state");
        switch (verdict.Answer)
        {
            case VillaOrderAnswer.Done:
                OrderEnd(order, ok: true, verdict.Token, "check before at home: " + verdict.Detail);
                return null;
            case VillaOrderAnswer.Refuse:
                OrderEnd(order, ok: false, "refused:" + verdict.Token, "check before at home: " + verdict.Detail);
                return null;
            case VillaOrderAnswer.Hold:
                order.Again = true;
                OrderEnd(order, ok: true, VillaOrderRule.HoldName(verdict.Token), "check before at home: " + verdict.Detail);
                return null;
        }

        _villaOrder = order;
        if (order.Villa!.Until == VillaUntil.Walk)
        {
            return VillaWalkOnlyTake(order);
        }

        var started = VillaErrand("order " + order.Id, boundary: false);
        if (order.Ended)
        {
            return started; // the errand's own check ended it (the purchase for a model)
        }

        if (!_villaActive && _villaFetchKey is null)
        {
            _villaOrder = null;
            order.Again = true;
            OrderEnd(order, ok: true, VillaOrderRule.HoldName(VillaOrderRule.NotStarted), "check after at home: the villa step did not start (a stop due, a quest trip, or the run taken by another; the lines above name it)");
            return started;
        }

        _villaOrderFetch = _villaFetchKey;
        order.Detail = $"the villa step {VillaSchedule.Name(_villaFetchKey is null ? _villaStep : VillaStep.WritFetch)} runs";
        return started;
    }

    /// <summary>
    /// <c>/villa walk</c> taken under <c>--villa-walk-only=on</c>: the purchase station walk-only (<see cref="VillaStations.WalkOnlySpec"/>), with no schedule read; it ends the order by the station's result as a step does
    /// (<see cref="VillaStepEnded"/>), and the station never queries the house, uses the guardian or buys.
    /// </summary>
    private ScenarioStatus? VillaWalkOnlyTake(ScenarioOrder order)
    {
        var spec = VillaStations.WalkOnlySpec(VillaHouseWanted);
        _log.Info(LogCategory, $"villa: order {order.Id}: walk-only: the {spec.Name} station walk-only, no purchase (--villa-walk-only=on)");
        _villaActive = true;
        _villaStep = VillaStep.Purchase;
        _tripPending = false;
        var started = BeginRun(AutopilotState.Trip, spec, $"order {order.Id}: the villa walk-only test");
        if (_spec is null || !ReferenceEquals(_spec, spec))
        {
            _villaActive = false;
            _villaOrder = null;
            order.Again = true;
            OrderEnd(order, ok: true, VillaOrderRule.HoldName(VillaOrderRule.NotStarted), "check after at home: the walk-only station did not start (a stop due, or the run taken by another; the lines above name it)");
            return started;
        }

        order.Detail = "the villa walk-only test runs";
        return started;
    }

    /// <summary>The taken villa order's step ended: done by <c>villa:&lt;step&gt;</c> (again for <see cref="VillaUntil.Owned"/>), or failed by <paramref name="outcome"/>, a cut when <paramref name="cut"/>.</summary>
    private void VillaOrderEnded(string step, bool ok, string outcome, string detail, bool cut = false)
    {
        if (_storageOrder is not null && !ok)
        {
            StorageOrderFailed(outcome, detail, cut); // a retrieve's or discard's storage trip ends by the same roads
            return;
        }

        if (_villaOrder is not { } order)
        {
            return;
        }

        _villaOrder = null;
        _villaOrderFetch = null;
        _villaOrderFetchWhy = null;
        if (ok)
        {
            if (!_villaOrderSteps.TryGetValue(order.Id, out var ran))
            {
                ran = [];
                _villaOrderSteps[order.Id] = ran;
            }

            ran.Add(step);
            order.Again = order.Villa?.Until == VillaUntil.Owned;
        }

        order.Cut = cut;
        OrderEnd(order, ok, outcome, detail);
    }

    /// <summary>
    /// Each frame with a villa order's stone fetch taken: a fetch that ended with no <see cref="VillaFetchEnded"/> (it failed, was cut, or a death, a leave or a drop took it) ends the order by the quest station's own reason
    /// (<see cref="OrderQuestEnded"/> keeps it); a death, a cut or a leave is a cut (taken again once).
    /// </summary>
    private void VillaOrderFetchWatch()
    {
        if (_villaOrderFetch is not { } key || _villaFetchKey == key || _villaOrder is not { Ended: false })
        {
            return;
        }

        var why = _villaOrderFetchWhy ?? "dropped";
        var name = VillaSchedule.Name(VillaStep.WritFetch);
        VillaOrderEnded(name, ok: false, "failed:villa:" + name + ":" + JourneyVerdict.Token(why), $"check after: the stone fetch {key} ended without its stone ({why})", cut: IsCut(why));
    }

    /// <summary>True when the villa track runs: the switch, the level up job's own loop (not a task, not the den run).</summary>
    private bool VillaOn => _options.Villa && _options.Job == AutopilotJob.LevelUp && _options.Task.Kind == AutopilotTaskKind.Job;

    /// <summary>Each tick: with the track on and the house status unread, the one HouseQuery of this stay in the world (the answer is read at the next boundary; an unanswered one is named there).</summary>
    private void VillaWatch(IGameSessionView session)
    {
        if (!VillaOn)
        {
            return;
        }

        var memory = VillaMemory.For(session.State);
        if (session.State.HouseStatus == HouseOwnership.Unknown && !memory.Queried)
        {
            memory.Queried = true;
            var query = session.Actions.QueryHouse(ActionSource.Automation);
            _log.Info(LogCategory, $"villa: check before: the house status is unread: one HouseQuery (action {query.Id}); the steps weigh nothing until it is answered");
        }

        if (double.IsNaN(_villaMoneyAt) && session.State.Self.Inventory.IsKnown)
        {
            _villaMoneyAt = _clock;
            _villaMoney0 = VillaReads.Price(session.State, _villaScratch).Money;
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"villa: the run's money at its start: {_villaMoney0:N0} pyreals in coins and notes (the price is {VillaFacts.PricePyreals:N0}); the cycle line's per_h is read against it"));
        }
    }

    /// <summary>The one house she wants (the settings key <c>villa_house</c>), or null for any of the block.</summary>
    private uint? VillaHouseWanted => _options.GroundRules?.Settings.VillaHouse;

    /// <summary>The schedule's inputs from the live state.</summary>
    /// <param name="session">The session.</param>
    /// <param name="newBoundary">M6 sprint (<c>m6-trip-owes-home</c>): true for the read at a trip's end, before its boundary is opened (<see cref="HomeErrandAtTripEnd"/>): the steps and fetches of the boundary before are not counted, as <see cref="VillaErrand"/> clears them at a new one.</param>
    private VillaInput VillaRead(IGameSessionView session, bool newBoundary = false)
    {
        var state = session.State;
        var owned = state.HouseStatus == HouseOwnership.Owned ? state.House : null;
        var held = VillaReads.Price(state, _villaScratch);
        var coins = PurseView.Coin(state); // M6 16 E5a1: the one coin read, -1 unread
        var notes = PurseView.NotesCounterCanChange(state);
        var merchantTakes = NoteMasks.Takes(LockpickFacts.Merchant.Wcid);
        var finds = VillaStoreList(state, act: false).Count;
        return new VillaInput(
            VillaNowForTest ?? session.Clock.Time.GetUtcNow(),
            _options.VillaOpensAt,
            VillaFacts.BlockFor(VillaHouseWanted),
            state.HouseStatus,
            owned?.IsRentPaid ?? false,
            owned?.RentDue ?? 0,
            owned?.PeriodSeconds ?? 0,
            VillaReads.Owed(owned),
            VillaReads.RentWrits(owned),
            state.Self.Qualities.Level,
            held,
            coins,
            VillaReads.Stones(state, _villaScratch),
            VillaMemory.For(state).HalfPending,
            _context.QuestTimersInUse,
            [.. WritFacts.Caves.Where(c => !AsideNow(c.QuestKey) && VillaFetchWordAllows(c.QuestKey) && CaveGuardsBeaten(session, c))],
            finds,
            PackTally.FreeReview,
            StorageTripStation.WalkEstablished(VillaReads.OwnedVilla(state)),
            VillaAside(),
            newBoundary ? new HashSet<VillaStep>() : _villaBoundary,
            newBoundary ? 0 : _villaBoundaryFetches)
        {
            FromLevel = VillaFromLevelForTest ?? VillaMinLevelForTest ?? _options.GroundRules?.Settings.VillaFromLevel ?? VillaSchedule.FromLevel,
            StoneHours = _options.GroundRules?.Settings.VillaStoneHours ?? VillaSchedule.StoneHours,
            // M6 16 E5a2: the lockpick step is judged on what the Merchant's counter can pay with: every note held, unless his mask is known to take none
            LockpickNotes = merchantTakes == false ? 0 : notes,
            LockpickNotesSay = PurseView.CounterSays(notes, "the Merchant", NoteMasks.Of(LockpickFacts.Merchant.Wcid)),
            ChestFetch = StorageRule.FetchDue(VillaReads.OwnedVilla(state), VillaChestMemory.For(state), VillaQuestMaterials(), lookUnread: false) is { May: true } fetch ? fetch.Why : null,
            SetFetch = [.. ArmourSetMemory.For(state).Plan.At(ArmourPlace.Villa).Select(p => p.Guid)],
            TakeBack = [.. VillaTakeBack(state).Union(KeepVillaTake(state, act: false))],
            ChestLook = VillaChestLook(state) ?? (VillaPacks.Due(_context, state, VillaReads.OwnedVilla(state)) ? "check the villa's pack slots" : null),
            RoomToBatch = finds is 1 or 2 && SmallErrand.Room(state, _counters),
        };
    }

    private bool CaveGuardsBeaten(IGameSessionView session, StoneCave cave) => CaveShutBy(session, cave) is null;

    /// <summary>
    /// The creatures that shut <paramref name="cave"/> to her, or null. One she cannot beat alone: its wake disc is a wall to every walk, so a fetch there would end short of the stone. One that nothing in his hand hurts shuts no
    /// cave while a weapon of his packs hurts it: the walk to the stone takes that weapon in hand first (<c>QuestStation.HandsForCave</c>). And for one who swings, the most that can be on him together, with that same weapon: he stands and
    /// fights what wakes. A caster's packs are not asked: the rating reads three of a kind there as over the bar for her, and in the live log five Gouts on her for 31 s took 2 of her 248 health. Each change is
    /// logged once.
    /// </summary>
    private IReadOnlyList<(uint Wcid, int Count)>? CaveShutBy(IGameSessionView session, StoneCave cave)
    {
        var walls = _context.Facts.Walls;
        var (guard, why) = cave.Guards.Select(g => (Guard: g, Why: walls.WhyNotAlone(session, g))).FirstOrDefault(g => g.Why is not null && !RoleHands.OnlyPackHurts(session, g.Guard));
        IReadOnlyList<(uint Wcid, int Count)>? by = why is null ? null : [(guard, 1)];
        if (by is null && session.State.Policy.Role.Attack == RoleAttack.Swing && (why = walls.WhyNotTogether(session, cave.Together, FromHisPacks(session, cave))) is not null)
        {
            by = cave.Together;
        }

        var says = by is null ? null : string.Join(" and ", by.Select(b => string.Create(CultureInfo.InvariantCulture, $"{(b.Count > 1 ? b.Count + " of " : string.Empty)}'{Bestiary.Find(b.Wcid)?.Identity.Name ?? "creature"}' (class {b.Wcid})")));
        if (_cavesShut.GetValueOrDefault(cave.QuestKey) != says)
        {
            _cavesShut[cave.QuestKey] = says;
            _log.Info(LogCategory, says is null
                ? $"villa: the cave of the {cave.StoneName} is open again: she beats its creatures"
                : string.Create(CultureInfo.InvariantCulture, $"villa: the cave of the {cave.StoneName} is passed by: {says} {(ReferenceEquals(by, cave.Together) ? "come together, and those" : "is one")} she cannot beat at level {session.State.Self.Qualities.Level} ({why})"));
        }

        return by;
    }

    /// <summary>The weapon of his packs he takes in hand for the creatures of <paramref name="cave"/>, because nothing in his hand hurts one of them, or null.</summary>
    private static GearCandidate? FromHisPacks(IGameSessionView session, StoneCave cave) =>
        cave.Guards.Where(g => RoleHands.OnlyPackHurts(session, g)).Select(g => RoleHands.InPackAgainst(session, g)).FirstOrDefault();

    private readonly Dictionary<string, string?> _cavesShut = []; // by quest key: the creatures that shut the cave as the log said them last, or null

    /// <summary>
    /// The storage trip's items: held, not worn, not a pack, a trade note or a focus (<see cref="VillaSchedule.NeverStored"/>), not rotation gear; reserve gear or workshop stock. A pinned piece and
    /// a kept weenie stay with her (<see cref="VillaSchedule.StoreList"/>), each named once in the log. With the gear keep acting, gear is stored by the keep alone, under the chests' ceiling (<see cref="GearKeep.Villa"/>).
    /// </summary>
    /// <param name="state">The session's read model.</param>
    /// <param name="act">True when a storage trip starts on this list: a spare the ceiling refuses is let go for the sale, and the keep's lines are logged. False only counts.</param>
    private IReadOnlyList<uint> VillaStoreList(GameState state, bool act)
    {
        var held = new List<uint>();
        GearInventory.Collect(state, held);
        var pins = Wardrobe.For(state);
        var keeps = OrderKeeps.For(state);
        var materials = VillaQuestMaterials();
        var set = ArmourSetMemory.For(state).Plan;
        var robe = ArmourSetRule.Robe(SelfEquipJudge.Worn(state)) is not null;
        var keep = GearKeepMemory.For(state);
        var keepActs = keep.Acts(OutfitScoreDesk.For(state).KeepMode);
        var bankOnWay = (_context.Facts.BuffBotOn?.Invoke() == true || _context.Facts.BuffBotBankOn?.Invoke() == true) && state.Policy.BanksWithBuffBot;
        var packs = SaleDesk.For(state).Packs;
        var rows = new List<(uint, bool, bool, bool, string?)>();
        var keptRows = new List<(uint, bool, bool, bool, string?)>();
        var kept = new List<(uint Guid, bool Worn, string? HeldBack)>();
        foreach (var guid in held)
        {
            if (!state.Objects.TryGet(guid, out var o) || VillaSchedule.NeverStored(o.ItemType) || GearKit.FociWcids.Contains(o.Weenie.WeenieClassId) || packs.Rotation.Contains(guid))
            {
                continue;
            }

            var quest = materials.QuestOf(o.Weenie.WeenieClassId);
            var heldBack = RareItems.Is(o) ? SaleVerdict.RareKept : pins.IsPinned(guid) ? string.Create(CultureInfo.InvariantCulture, $"pin 0x{guid:X8}") : keeps.ReasonOf(o.Weenie.WeenieClassId) ?? (quest is null ? null : $"the quest {quest} uses it");
            var worn = state.Self.Inventory.TryGetEquipped(guid, out _);
            if (set.Holds(guid))
            {
                continue; // a piece of the armour set she is putting on stays with her
            }

            if (SalvageGoals.For(state).StoresBag(o))
            {
                // a full bag of salvage goes to the bank first: into the chests when the bot is off this trip's way, or its room rule sent it here
                if (!Scenarios.WrenOffice.Paired(state) && (!bankOnWay || keep.ToVilla.Contains(guid)))
                {
                    rows.Add((guid, worn, false, true, heldBack));
                }

                continue;
            }

            if (Scenarios.WrenArmor.Held(state, o) && (!keepActs || keep.Answer(guid) is not { Held: true }))
                continue;

            if (keepActs && keep.Answer(guid) is { } answer)
            {
                // --gear-keep=on (docs/rating.md, "The gear keep"): gear goes to the villa only when the keep holds it and the bank cannot take it (off this trip's way, or full of better pieces); the rest is the sale's
                if (GearKeep.VillaTakes(answer.Held, keep.ToVilla.Contains(guid), bankOnWay, ReserveGear.MayStore(state, o, keep.Plan?.Of(guid), CantripRoom.IsUsefulGreatPiece(state, guid, _context.Spells))))
                {
                    kept.Add((guid, worn, heldBack));
                }

                continue;
            }

            if (OutfitScoreDesk.For(state).KeepMode == GearJudgeMode.On && ArmourStore.IsWeighed(state, o))
            {
                continue; // armour, clothing or jewellery no keep has judged yet: it waits for a town visit's keep, which alone stores gear
            }

            var great = (o.ItemType & 0xE) != 0 && CantripRoom.IsGreatPiece(state, guid, _context.Spells);

            // docs/autopilot-rules.md, "Gear and supplies": while she wears a robe the cantrip armour she keeps is saved, in the bot's bank first; what the bank did not take this trip goes into the chests
            var keptAside = robe && ArmourStore.IsCantripArmour(SelfEquipJudge.CandidateOf(state, o), id => _context.Spells.TryGetValue(id, out var spell) ? spell.Name : null, CantripJudge.Of(state));
            if (heldBack is not null && !worn && (great || keptAside) && _villaStoreHeldNoted.Add(string.Create(CultureInfo.InvariantCulture, $"{guid:X8}|{heldBack}")))
            {
                _log.Info(LogCategory, quest is not null && !pins.IsPinned(guid) && keeps.ReasonOf(o.Weenie.WeenieClassId) is null
                    ? $"storage: '{o.Name}' stays in the packs: the quest {quest} uses it"
                    : string.Create(CultureInfo.InvariantCulture, $"villa: storage: 0x{guid:X8} '{o.Name}' stays with her: {heldBack} (a pin or a keep is never banked)"));
            }

            rows.Add((guid, worn, great, keptAside, heldBack));
        }

        if (kept.Count > 0 && keep.Plan is { } plan)
        {
            // the chests' ceiling: a held piece that is no spare is always stored; a spare only while the chests stay at the ceiling or under
            var villa = KeepVilla(state, plan, [.. kept.Where(k => !k.Worn && k.HeldBack is null).Select(k => k.Guid)]);
            var stores = villa.Store.ToHashSet();
            keptRows.AddRange(kept.Where(k => stores.Contains(k.Guid) || k.Worn || k.HeldBack is not null).Select(k => (k.Guid, k.Worn, true, true, k.HeldBack)));
            if (act)
            {
                foreach (var line in villa.Lines)
                {
                    _log.Info(LogCategory, line);
                }

                keep.Released.UnionWith(villa.Refused);
                keep.VillaTrimmed.UnionWith(villa.Refused);
            }
        }

        return VillaSchedule.Fits(VillaSchedule.StoreList(keptRows), VillaSchedule.StoreList(rows), ChestsUsed(state), VillaChestMemory.For(state).Capacity(VillaReads.OwnedVilla(state)));
    }

    private static int? ChestsUsed(GameState state) => VillaChestMemory.For(state).Used(VillaReads.OwnedVilla(state));

    /// <summary>Revisit an unread chest only for something the last view says she can reclaim.</summary>
    private string? VillaChestLook(GameState state)
    {
        var memory = VillaChestMemory.For(state);
        if (PackView.MainPackFree(state) <= GearKeep.TakeBackFreeSlots) return null;
        var materials = VillaQuestMaterials();
        foreach (var ch in VillaReads.OwnedVilla(state)?.Chests ?? [])
        {
            if (memory.Earlier(ch.Guid) is not { } view) continue;
            if (view.Things.Any(t => VillaSchedule.ComesBack(t.ItemType) || materials.QuestOf(t.Wcid) is not null))
                return $"chest 0x{ch.Guid:X8} held a quest material, trade note or caster at the last visit";
        }
        return null;
    }

    /// <summary>
    /// The things last seen in her chests that are never kept there (<see cref="VillaSchedule.ComesBack"/>: a trade note, a caster), as many as her main pack takes while it keeps <see cref="GearKeep.TakeBackFreeSlots"/> free:
    /// the storage trip brings them back, the notes to her purse and the casters to her gear rules.
    /// </summary>
    private static IReadOnlyList<uint> VillaTakeBack(GameState state)
    {
        var memory = VillaChestMemory.For(state);
        var room = Math.Max(0, PackView.MainPackFree(state) - GearKeep.TakeBackFreeSlots);
        return [.. (VillaReads.OwnedVilla(state)?.Chests ?? []).SelectMany(ch => memory.Holding(ch.Guid)).Where(t => VillaSchedule.ComesBack(t.ItemType)).Select(t => t.Guid).Take(room)];
    }

    /// <summary>The keep's answer for the villa's chests as they were last seen (<see cref="GearKeep.Villa"/>): the chests' fill is read only when every chest of her house is read this session.</summary>
    private static GearKeepVilla KeepVilla(GameState state, GearKeepPlan plan, IReadOnlyCollection<uint> toStore)
    {
        var memory = VillaChestMemory.For(state);
        return GearKeep.Villa(plan, [.. VillaArmourBook.For(state).Pieces(memory).Select(p => p.Piece.Guid)], toStore, ChestsUsed(state), memory.Capacity(VillaReads.OwnedVilla(state)), GearKeepMemory.For(state).Released);
    }

    /// <summary>
    /// The villa pieces the gear keep lets go (<c>--gear-keep=on</c>): those it does not hold, and the lowest spares while the chests are over their ceiling (<see cref="GearKeep.Villa"/>). A storage trip takes them out, and
    /// the sale takes them at the next visit.
    /// </summary>
    /// <param name="state">The session's read model.</param>
    /// <param name="act">True when a storage trip starts on this list: a spare that comes out for the ceiling is let go, and the keep's lines are logged.</param>
    private IReadOnlyList<uint> KeepVillaTake(GameState state, bool act)
    {
        var keep = GearKeepMemory.For(state);
        if (!keep.Acts(OutfitScoreDesk.For(state).KeepMode) || keep.Plan is not { } plan)
        {
            return [];
        }

        var villa = KeepVilla(state, plan, []);
        if (act)
        {
            foreach (var line in villa.Lines)
            {
                _log.Info(LogCategory, line);
            }

            keep.Released.UnionWith(villa.Trimmed);
            keep.VillaTrimmed.UnionWith(villa.Trimmed);
        }

        return villa.TakeOut;
    }

    private QuestMaterials VillaQuestMaterials() => QuestMaterialsInUse(includeOrders: true);

    /// <summary>
    /// Before a ladder errand (or its resume) starts: when her packs are short of what the errand's quest needs from where it would start, and the villa's chests hold materials it uses, or a chest is unseen this session
    /// (<see cref="StorageRule.FetchDue"/> with the look and the cover check), the storage trip fetches
    /// them first as a step of its own, and the errand starts when it ends well (<see cref="VillaStepEnded"/>), so its resume and its hunt read the fetched count in her packs. Null: the errand goes on now.
    /// </summary>
    /// <param name="key">The errand's quest key.</param>
    /// <param name="start">Starts the errand again (the same call, after the fetch).</param>
    private ScenarioStatus? VillaFetchFirst(string key, Func<ScenarioStatus?> start)
    {
        if (!VillaOn || _villaActive || _session is not { } session || _villaFetchKey == key || QuestOf(key) is not { } quest)
        {
            return null;
        }

        var prefix = $"villa: fetch before the errand {key}:";
        if (VillaAside().TryGetValue(VillaStep.Storage, out var aside))
        {
            _log.Info(LogCategory, $"{prefix} the storage trip is set aside ({aside}): the errand goes on with what her packs hold");
            return null;
        }

        var state = session.State;
        var decision = StorageRule.FetchDue(VillaReads.OwnedVilla(state), VillaChestMemory.For(state), QuestMaterials.Of([quest]), lookUnread: true, quest, w => GearInventory.CountOf(state, _huntScratch, w));
        if (!decision.May)
        {
            if (decision.Token == "packs-cover")
            {
                _log.Info(LogCategory, $"{prefix} not needed: her packs cover it ({decision.Why})");
            }
            else if (decision.Token is not ("no-house" or "no-quest-material"))
            {
                _log.Info(LogCategory, $"{prefix} {decision.Token}: {decision.Why}");
            }

            return null;
        }

        var spec = VillaStations.Spec(VillaStep.Storage, items: [], materials: VillaQuestMaterials(), fetch: true);
        _log.Info(LogCategory, $"{prefix} {decision.Token}: {decision.Why}: the {spec.Name} station first, then the errand");
        _villaActive = true;
        _villaStep = VillaStep.Storage;
        _tripPending = false;
        _villaThenErrand = start;
        var started = BeginRun(AutopilotState.Trip, spec, $"{prefix} the villa step {spec.Name} ({decision.Token})");
        if (_spec is null || !ReferenceEquals(_spec, spec))
        {
            _villaActive = false; // a stop or the factory took the run instead
            _villaThenErrand = null;
        }

        return started;
    }

    /// <summary>
    /// A town trip's boundary (see the class): the schedule's step, or null when none runs (the caller goes on). Not with the track off, a stop due, or a station or errand already running; the first call of a boundary clears its
    /// set (<paramref name="boundary"/>).
    /// </summary>
    /// <param name="why">Who asks, for the log.</param>
    /// <param name="boundary">True at a new boundary (the logistics trip's end).</param>
    private ScenarioStatus? VillaErrand(string why, bool boundary)
    {
        if (!VillaOn || _session is not { } session || _villaActive || _questTripActive)
        {
            return null;
        }

        if (boundary)
        {
            _villaFetchHome = false;
            _villaBoundary.Clear();
            _villaBoundaryFetches = 0;
            foreach (var gated in _aside.GatedNow)
            {
                _log.Info(LogCategory, $"villa: {why}: {gated.Key} stays passed by this trip ({gated.Stop}): its portal asks a quest she does not hold ({(_gateFlags.TryGetValue(gated.Key, out var flag) ? flag : "unnamed")}), seen when `quest has` says it is held");
            }

            GateWatch(ask: true);
        }

        if (StopDue() is not null)
        {
            _log.Info(LogCategory, $"villa: {why}: a stop rule is due, so no villa step starts; the stop's own way home goes first");
            return null;
        }

        var input = VillaRead(session);
        var call = VillaSchedule.Decide(input);
        if (call.Token == "status-unread")
        {
            if (!_villaUnreadLogged)
            {
                _villaUnreadLogged = true;
                _log.Warn(LogCategory, $"villa: {why}: {call.Why} (TODO(villa-status-unanswered) when no answer ever comes: the HouseQuery is asked once a session)");
            }

            return null;
        }

        _log.Info(LogCategory, $"villa: {why}: pace: {call.Pace.Token}: {call.Pace.Why}");
        foreach (var line in call.Lines)
        {
            _log.Info(LogCategory, line);
        }

        if (!call.Runs)
        {
            _log.Info(LogCategory, $"villa: {why}: no step: {call.Why}");
            return null;
        }

        if (_villaOrder is { Villa.ByPerson: false } && call.Step == VillaStep.Purchase)
        {
            _log.Warn(LogCategory, $"villa: {why}: TODO({VillaOrderRule.PurchaseTodo}): the next step is the purchase, which no model's order runs: no step starts");
            VillaOrderEnded(VillaSchedule.Name(call.Step), ok: false, "refused:" + VillaOrderRule.PurchaseToken, "check before the step: " + VillaOrderRule.PurchaseDetail);
            return null;
        }

        if (call.Step != VillaStep.WritFetch && WaitsForVitae(SetAsides.VillaKey(VillaSchedule.Name(call.Step))))
        {
            return null; // her last failure of the step was her death and vitae is still on her (a fetch's own start reads the same of its cave)
        }

        _villaBoundary.Add(call.Step);
        if (call.Step == VillaStep.WritFetch)
        {
            var key = call.Cave!.QuestKey;
            if (!boundary && _villaOrder is null && VillaFetchHomeFirst(why, key) is { } homeFirst)
            {
                return homeFirst;
            }

            _log.Info(LogCategory, $"villa: {why}: step {VillaSchedule.Name(call.Step)} ({call.Token}): the quest station on {key} from={JourneyPlans.FromHome}: {call.Why}");
            _villaFetchKey = key;
            _villaFetchStonesBefore = VillaReads.Stones(session.State, _villaScratch); // the fetch's check after reads the stones risen (m6-villa-held-stone)
            _villaBoundaryFetches++;
            var writs = new QuestReason(QuestPurpose.VillaWrit, WritsHeld: Math.Max(0, call.Pace.Target - call.Pace.WritsShort), WritsWanted: call.Pace.Target, WritGoal: call.Pace.Goal);
            var fetch = StartErrand(QuestThen.Home, forced: false, key, JourneyPlans.FromHome, ladder: true, writs, $"{why}: the villa's writ run: {key} ({call.Token})");
            if (fetch is null)
            {
                _villaFetchKey = null;
                _log.Info(LogCategory, $"villa: {why}: the fetch {key} did not start (its errand's own check before said why); the next boundary asks again");
            }

            return fetch;
        }

        var storage = call.Step == VillaStep.Storage;
        var spec = VillaStations.Spec(call.Step, VillaMemory.For(session.State).HalfPending, storage ? VillaStoreList(session.State, act: true) : null, _options.VillaOpensAt, storage ? VillaQuestMaterials() : null, storage && (input.ChestFetch is not null || input.TakeBack.Count > 0 || input.ChestLook is not null), storage && KeepVillaTake(session.State, act: true) is var take && input.SetFetch.Count + take.Count > 0 ? [.. input.SetFetch.Union(take)] : null,
            fitPacks: storage && _context.Character == "Qwinnie", house: VillaHouseWanted);
        _log.Info(LogCategory, $"villa: {why}: step {VillaSchedule.Name(call.Step)} ({call.Token}): the {spec.Name} station: {call.Why}");
        _villaActive = true;
        _villaStep = call.Step;
        _tripPending = false;
        var started = BeginRun(AutopilotState.Trip, spec, $"{why}: the villa step {spec.Name} ({call.Token})");
        if (_spec is null || !ReferenceEquals(_spec, spec))
        {
            _villaActive = false; // a stop or the factory took the run instead
        }

        return started;
    }

    /// <summary>
    /// A fetch that chains after another in one trip starts from home (<c>from=home</c>), but she stands where the last one ended. When the travel file has no way on from there (Qwinnie, near Yinar, 2026-12-09 04:31:26 UTC in
    /// <c>cache/m6/sprint/run-fresh-m6r7c/step3-levelup.log</c>: no edge leads from yinar to west-mayoi-villas) she goes home first, and the known state at home asks the schedule again. Null: the fetch starts where she stands.
    /// </summary>
    private ScenarioStatus? VillaFetchHomeFirst(string why, string key)
    {
        if (_session is not { } session || QuestOf(key) is not { } quest || Classify(session.State, _ground) == AutopilotPlace.Home || session.State.Self.Position is null
            || TownNetworkTrip.PlaceKeyOf(AutopilotQuestRule.FirstPlace(quest).Cell >> 16, _context.Routes) is not { } cavePlace)
        {
            return null;
        }

        if (TownNetworkTrip.Reaches(TownNetworkTrip.InputOf(session.State, _context), cavePlace, _context.Routes))
        {
            return null;
        }

        if (HomeDecision() is { Way: TravelWay.AtHome })
        {
            return null;
        }

        _villaFetchHome = true;
        _log.Info(LogCategory, $"villa: {why}: the fetch {key} starts from home, and no way of travel-routes.json leads on from where she stands to {cavePlace}: the way home first, then the schedule is asked again");
        return BeginRun(AutopilotState.Travel, HomeSpec(), $"{why}: the way home for the stone fetch {key}");
    }

    /// <summary>At home after the way home for a stone fetch (<see cref="VillaFetchHomeFirst"/>): the schedule is asked again, from home. Null when none waits.</summary>
    /// <param name="home">She stands at home.</param>
    private ScenarioStatus? VillaFetchAtHome(bool home)
    {
        if (!_villaFetchHome || !home)
        {
            return null;
        }

        _villaFetchHome = false;
        return VillaErrand("at home for the next stone fetch", boundary: false);
    }

    /// <summary>
    /// The villa's stone fetch of <paramref name="key"/> stopped at a portal's quest she lacks, before any walk (<c>go:quest-gate:</c>): she stands where the fetch began, so the schedule is asked again at once and
    /// takes the next writ cave (<see cref="WritRule.NextFetch"/> never sees the gated one: it is set aside until its quest is held). Null when nothing more runs, and the way home is the failure's own.
    /// </summary>
    private ScenarioStatus? VillaGatedNext(string key)
    {
        FoldInFlight();
        _villaBoundaryFetches = Math.Max(0, _villaBoundaryFetches - 1); // it fetched nothing: the trip's count of caves still to try goes by the caves left
        _log.Info(LogCategory, $"villa: the fetch {key} stopped at its portal's quest before any walk: it is passed by until the quest is held, and this trip asks the schedule for the next cave");
        return VillaErrand("after the gated fetch " + key, boundary: false);
    }

    /// <summary>A villa station ended (the Trip state with <c>_villaActive</c>): check after by its line; well, the schedule is asked again; failed, the step is set aside for one buff cycle and she goes home by the recovery's way.</summary>
    private ScenarioStatus VillaStepEnded(bool ok, string? why, string fields)
    {
        _villaActive = false;
        _tripPending = false;
        var thenErrand = _villaThenErrand;
        _villaThenErrand = null;
        var name = VillaSchedule.Name(_villaStep);
        var reason = Token(fields, "reason") ?? "?";
        if (_villaStep == VillaStep.WritHandIn && Token(fields, "half_pending") is { } half && _session is { } s)
        {
            VillaMemory.For(s.State).HalfPending = half == "yes";
        }

        _log.Info(LogCategory, $"villa: ended step={name} ok={(ok ? "yes" : "no")} reason={reason}{(why is null ? string.Empty : " why=" + JourneyVerdict.Token(why))}: {fields}");
        var ended = $"villa: ended step={name} ok={(ok ? "yes" : "no")} reason={reason}";
        if (_deathSeen)
        {
            var died = VillaSetAside(_villaStep, "failed:villa:" + name + ":death");
            _log.Warn(LogCategory, $"villa: step {name} ended in a death: the death station first; {died.Text(_clock)}");
            VillaOrderEnded(name, ok: false, "failed:villa:" + name + ":death", "check after: " + ended + "; a death", cut: true);
            return UnscriptedDeath();
        }

        _recalledHome = false;
        if (!ok)
        {
            FoldInFlight();
            var stop = "failed:villa:" + name + ":" + JourneyVerdict.Token(reason != "?" && reason != "none" ? reason : why ?? "failed");
            var aside = VillaSetAside(_villaStep, stop);
            _log.Warn(LogCategory, $"villa: step failed: {aside.Text(_clock)}; the climb goes on by the recovery's way home");
            VillaOrderEnded(name, ok: false, stop, "check after: " + ended);
            return RecoverTo("recovery after the villa step " + name);
        }

        if (_storageOrder is { } storage)
        {
            StorageOrderDone(fields); // not a step of her villa track: neither counted nor a step an ordered villa step reads as run
            return EnterKnown($"after the {storage.KindToken} order's trip to the villa's chests"); // an order's trip never chains into a villa step
        }

        _villaStepsRun++;
        _villaLastStep = (name, VillaClockNow());
        if (thenErrand is not null)
        {
            _log.Info(LogCategory, $"villa: the fetch before the errand ended well ({reason}): the errand starts now, its count read from her packs");
            return thenErrand() ?? EnterKnown("after the villa step " + name);
        }

        if (_villaOrder is not null)
        {
            VillaOrderEnded(name, ok: true, VillaOrderRule.DonePrefix + name, "check after: " + ended);
            return EnterKnown("after the ordered villa step " + name); // an order's step never chains into the next
        }

        return VillaErrand("after the villa step " + name, boundary: false) ?? EnterKnown("after the villa step " + name);
    }

    /// <summary>A villa station was cut (a reconnect, a watchdog, a hand-back): it is not run again this boundary; the next boundary weighs it again.</summary>
    private ScenarioStatus VillaStepCut()
    {
        _villaActive = false;
        _villaThenErrand = null;
        _log.Warn(LogCategory, $"villa: the step {VillaSchedule.Name(_villaStep)} was cut: not run again at this boundary (the next town trip weighs it again)");
        VillaOrderEnded(VillaSchedule.Name(_villaStep), ok: false, "failed:villa:" + VillaSchedule.Name(_villaStep) + ":cut", "check after: the villa station was cut (a reconnect, a watchdog or a hand-back)", cut: true);
        return EnterKnown("after the cut villa step " + VillaSchedule.Name(_villaStep));
    }

    /// <summary>The survival layer's leave or a death took the villa station: the step is set aside for one buff cycle.</summary>
    /// <param name="what">What took it, for the log.</param>
    /// <param name="death">A death took it: the stop ends <c>:death</c>, so the step waits for her vitae once its cycle has passed (<see cref="AsideWaitsForVitae"/>).</param>
    private void VillaStepLeft(string what, bool death)
    {
        if (!_villaActive)
        {
            return;
        }

        _villaActive = false;
        var name = VillaSchedule.Name(_villaStep);
        var aside = VillaSetAside(_villaStep, "failed:villa:" + name + ":" + (death ? "death" : JourneyVerdict.Token(what)));
        _log.Warn(LogCategory, $"villa: step {name}: {what}: {aside.Text(_clock)}");
        VillaOrderEnded(name, ok: false, "failed:villa:" + name + (death ? ":death" : ":left"), "check after: " + what, cut: true);
    }

    /// <summary>The session's clock (the one an order's acceptance is stamped by), not the villa track's test clock.</summary>
    private DateTimeOffset VillaClockNow() => _session?.Clock.Time.GetUtcNow() ?? DateTimeOffset.MinValue;

    /// <summary>Read before the checkpoint's load, as the bank is: the chests' last views are the character's, not the run's. They go into the session's memory as an earlier session's views.</summary>
    private void RecallChests()
    {
        _chestsCarried = AutopilotCheckpoint.ReadChests(_checkpoints!, _context.Character, _characterGuid, out var note);
        if (note is not null)
        {
            _log.Info(LogCategory, note);
        }

        if (_session is { } session)
        {
            _chestState = session.State;
            CarryChests(session.State);
        }
    }

    /// <summary>A new read model (a reconnect) starts with no chest seen: the views last written are carried into it as an earlier session's, so the next write keeps them.</summary>
    private void BindChests(IGameSessionView session)
    {
        if (ReferenceEquals(_chestState, session.State))
        {
            return;
        }

        _chestState = session.State;
        CarryChests(session.State);
    }

    private void CarryChests(GameState state)
    {
        var memory = VillaChestMemory.For(state);
        foreach (var chest in _chestsCarried ?? [])
        {
            memory.Recall(chest.Guid, chest.ToView()); // a chest this session has opened keeps its own view
        }
    }

    /// <summary>Every chest's last view for the checkpoint: this session's at their times, else an earlier session's.</summary>
    private List<CheckpointChest>? ChestsForCheckpoint()
    {
        if (_session is not { } session || !ReferenceEquals(session.State, _chestState))
        {
            return _chestsCarried; // the read model is not bound yet: what was last carried or written stands
        }

        var now = session.Clock.Now;
        var utc = session.Clock.Time.GetUtcNow();
        _chestsCarried = CheckpointChest.From(VillaChestMemory.For(session.State).Views(at => utc.AddSeconds(at - now)));
        return _chestsCarried;
    }

    /// <summary>
    /// The quest station of the villa's stone fetch ended well (<see cref="QuestEnded"/>): counted, and the schedule asked again (its hand-in may follow at once); null when nothing more runs. The fetch never held the way's one
    /// errand (<see cref="ErrandSlotTake"/>: it is the boundary's, not a way home's).
    /// </summary>
    private ScenarioStatus? VillaFetchEnded(string key, bool done)
    {
        if (done)
        {
            _villaFetchesRun++;
        }

        var after = _session is { } s ? VillaReads.Stones(s.State, _villaScratch) : -1;
        var line = $"villa: check after the fetch {key}: done={(done ? "yes" : "no")}; stones held {_villaFetchStonesBefore} -> {after}";
        if (done && after <= _villaFetchStonesBefore)
        {
            _log.Warn(LogCategory, line + ": the fetch says done and no stone was gained (m6-villa-held-stone)");
        }
        else
        {
            _log.Info(LogCategory, line);
        }

        _villaFetchStonesBefore = -1;
        var name = VillaSchedule.Name(VillaStep.WritFetch);
        if (done)
        {
            _villaLastStep = (name, VillaClockNow());
        }

        if (_villaOrder is not null)
        {
            VillaOrderEnded(name, done, done ? VillaOrderRule.DonePrefix + name : "failed:villa:" + name + ":not-done", "check after: " + line);
            return null; // an order's step never chains into the next: QuestEnded's QuestThenStep takes her home by the errand's own way (QuestThenHome), as her own fetch with no step after it
        }

        return VillaErrand("after the stone fetch " + key, boundary: false);
    }

    /// <summary>
    /// The quest station of a villa order's stone fetch ended done, but <see cref="QuestEnded"/> leaves by an earlier road than <see cref="VillaFetchEnded"/> (a death seen in its last frame, the recall before a stop): the order
    /// ends by the station's own result, <c>done:villa:writ-fetch</c>, before that road is taken.
    /// </summary>
    private void VillaOrderFetchDone(string key, string fields)
    {
        if (_villaOrderFetch != key || _villaOrder is not { Ended: false })
        {
            return;
        }

        var name = VillaSchedule.Name(VillaStep.WritFetch);
        _villaLastStep = (name, VillaClockNow());
        VillaOrderEnded(name, ok: true, VillaOrderRule.DonePrefix + name, $"check after: the stone fetch {key} ended done=yes (timer={Token(fields, "timer") ?? "?"}){(_deathSeen ? "; a death followed it" : string.Empty)}");
    }

    /// <summary>The cycle line's <c>villa=</c> (see <see cref="VillaSchedule.Marker"/>).</summary>
    private string VillaMarker()
    {
        if (!VillaOn || _session is not { } session || !session.State.Self.Inventory.IsKnown)
        {
            return VillaSchedule.Marker(VillaOn, null, null);
        }

        return VillaSchedule.Marker(true, VillaRead(session), VillaMoneyPerHour(session));
    }

    /// <summary>The run's money trend in pyreals an hour, against the money at its start; null until <see cref="VillaTrendSeconds"/> have passed or while the pack is unread.</summary>
    private double? VillaMoneyPerHour(IGameSessionView session) =>
        VillaOn && session.State.Self.Inventory.IsKnown && !double.IsNaN(_villaMoneyAt) && _clock - _villaMoneyAt >= VillaTrendSeconds
            ? (VillaReads.Price(session.State, _villaScratch).Money - _villaMoney0) * 3600.0 / (_clock - _villaMoneyAt)
            : null;

    /// <summary>M6 14 (the every-spell rule): the cycle line's <c>every_spell=</c>: <c>off</c>, or the switch and the last trip's numbers (<see cref="EverySpellMemory.Marker"/>), from the trips' session memory.</summary>
    private string EverySpellMarker() => (_session is { } s ? EverySpellMemory.For(SaleDesk.For(s.State).Memory) : new EverySpellMemory()).Marker(_context.Facts.EverySpell);
}
