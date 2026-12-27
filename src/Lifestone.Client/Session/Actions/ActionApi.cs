using System.Globalization;
using System.Diagnostics.CodeAnalysis;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Actions.Trackers;
using Lifestone.Client.Session.Bus;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Recording;
using Lifestone.Client.Session.StandIn;
using Lifestone.Client.Session.State;
using Lifestone.Net.Session;

namespace Lifestone.Client.Session.Actions;

/// <summary>
/// The Action API (A0's action layer; steps ST9 to ST12; docs/session.md §7): every action a person or a bot takes
/// becomes a tracked handle, waits in its lane, is sent within its rate limit, and completes on the server's confirmation,
/// the server's error, its timeout or a refusal. It also owns the movement sink (<see cref="MovementChannel"/>), the
/// automation movement intents (<see cref="MoveIntents"/>) and the player tools (<see cref="PlayerTools"/>).
/// </summary>
/// <remarks>
/// <para><b>When a call is made</b> it returns the handle at once. These checks run first, in order, and complete it
/// there and then: the kill switch (automation only), the arguments, the loopback gate (automation and the tools, live
/// sessions), dry run (automation only), and an offline session's refusal of every server action. Otherwise the handle is
/// queued.</para>
/// <para><b><see cref="Update"/></b> runs once per tick, after the network session's messages went through the reducer and
/// the bus: (1) confirmations observed this tick resolve their trackers; (2) trackers in flight past their timeout end as
/// <see cref="ActionOutcomeKind.TimedOut"/>; (3) queued actions are sent in call order, a quit first, one session-phase
/// action in flight at a time, the others within their lane's rate limit, each after its precondition is checked again;
/// (4) the handles completed by these steps complete, in that order, so their continuations run here, on the game thread,
/// and may issue new actions (they wait for the next tick).</para>
/// <para><b>Every completion</b> goes to the <see cref="ActionLog"/> and writes one <c>session</c> log line with the id, the
/// kind, the source, the outcome and the milliseconds it took (an ERROR for a loud stub, a WARNING for a timeout, INFO
/// otherwise). Summaries and details never hold a secret or the text the player typed.</para>
/// <para>Game thread only.</para>
/// </remarks>
internal sealed partial class ActionApi : IActionApi, IDisposable
{
    /// <summary>The refusal every server action gets in an offline session.</summary>
    internal const string OfflineRefusal = "offline session: there is no server (stand-in data only)";

    /// <summary>The refusal and cancellation of automation actions under the kill switch.</summary>
    internal const string KillSwitchRefusal = "the kill switch is on";

    /// <summary>How long after an action ended without its UseDone a UseDone is still taken for that action's (session-clock seconds; M3 1.2 fix R1).</summary>
    internal const double OwedUseDoneWindowSeconds = 5;

    /// <summary>
    /// ACE's <c>WeenieError.YoureTooBusy</c> as a UseDone code. ACE sends it at once, as the refusal of the action it just received (<c>VerifyBusy</c>, <c>Player_Magic.cs</c> 375-383; <c>Player_Use.cs</c> 154-157 and 199-202
    /// @95ef426d), so it is never an older action's late end and never pays an owed UseDone (M6 14 recall unblock).
    /// </summary>
    internal const uint BusyUseDoneCode = WeenieErrorText.YoureTooBusy;

    /// <summary>True for <c>--retail-cast-any-mode</c>: the cast guard is off for this session (<see cref="Trackers.StanceGuards"/>). Default false.</summary>
    internal bool RetailCastAnyMode { get; set; }

    /// <summary>M6 15: the player's rules on the automation (every spell it casts is on a spell bar, every drink on the shortcut bar); <c>--autopilot-player-rules=off</c> turns <see cref="PlayerRulesGate.On"/> off.</summary>
    internal PlayerRulesGate PlayerRules { get; }

    private readonly GameStateReducer _reducer;
    private readonly EventBus _bus;

    // The attacks accepted but not yet sent, by handle: SendGuarded publishes AttackRequested for the one that reaches the wire (M4 1.3 s1).
    private readonly Dictionary<ActionHandle, AttackRequested> _attackSends = new();
    private readonly ActionLog _actionLog;
    private readonly GameThreadBinding? _thread;
    private readonly RateLimiter?[] _limiters = new RateLimiter?[ActionPolicy.LaneCount];
    private readonly bool[] _laneWaiting = new bool[ActionPolicy.LaneCount];
    private readonly List<ActionTracker> _queued = [];
    private readonly List<ActionTracker> _inFlight = [];

    // The shortcut rows whose item left the inventory, waiting for their one RemoveShortcut (M4 3.2 h1, OpenAC #219).
    private readonly ShortcutEvictions _shortcutEvictions = new();
    private bool _shortcutEligibilityNoted;

    // Trackers whose action is complete but whose lane is still busy (a cast until its UseDone); see ActionTracker.HoldsLane.
    private readonly List<ActionTracker> _laneHolds = [];

    // The UseDones still owed by actions that ended without one (a cast or use that timed out, a hold let go at its timeout or bound): one arriving before Until is dropped, not given to the next action (M3 1.2 fix R1),
    // unless an action sent after the debt began claims it (M6 14 recall unblock: ClaimsUseDone), or it is a busy refusal.
    private readonly List<OwedUseDone> _owedUseDones = [];
    private readonly Action<ActionHandle, Exception> _onHandlerError;
    private readonly List<Action> _logOffSaves = [];
    private readonly List<ActionTracker> _quitSaves = [];
    private readonly MovementChannel _movement;
    private readonly bool _serverIsLoopback;
    private List<(ActionTracker Tracker, ActionOutcome Outcome)> _completing = [];
    private List<(ActionTracker Tracker, ActionOutcome Outcome)> _completingSpare = [];
    private long _nextId;
    private bool _killSwitch;
    private bool _dryRun;
    private string? _killSwitchRequest;
    private bool _updating;
    private bool _quitting;
    private bool _disposed;
    private int _arrival;

    // Retail's house query at the player's setup (docs/retail-ui.md section 23.15.1): owed when this world entry's PlayerDescription arrives, sent once the player is in the world.
    private bool _houseQueryOwed;
    private bool _houseQueried;
    private int _loginCompleteArrival;
    private double _teleportQuietUntil = double.NegativeInfinity;
    private double _teleportArrivedAt = double.NegativeInfinity;
    private bool _teleportAwaitsLoginComplete;
    private bool _teleportCapLogged;

    /// <summary>The Action API of a session.</summary>
    /// <param name="reducer">The session's reducer (its state, clock, local notices and recorder).</param>
    /// <param name="bus">The session's bus (the trackers' observations; <see cref="LogOffRequested"/>).</param>
    /// <param name="actionLog">The session's action log.</param>
    /// <param name="log">Where completions and refusals are logged.</param>
    /// <param name="link">The live session's link, or null for an offline session.</param>
    /// <param name="thread">The session's game-thread binding, or null (tests).</param>
    internal ActionApi(GameStateReducer reducer, EventBus bus, ActionLog actionLog, ILogSink log, ActionLink? link, GameThreadBinding? thread)
    {
        ArgumentNullException.ThrowIfNull(reducer);
        ArgumentNullException.ThrowIfNull(bus);
        ArgumentNullException.ThrowIfNull(actionLog);
        ArgumentNullException.ThrowIfNull(log);
        _reducer = reducer;
        _bus = bus;
        _actionLog = actionLog;
        Log = log;
        Link = link;
        _thread = thread;
        _serverIsLoopback = link is null || LoopbackGate.IsAllowed(link.Server, out _);
        _onHandlerError = OnHandlerError;
        for (var lane = 0; lane < ActionPolicy.LaneCount; lane++)
        {
            _limiters[lane] = ActionPolicy.CreateLimiter((ActionLane)lane);
        }

        _movement = new MovementChannel(reducer.State, link is null ? null : () => link.Session, log, thread);
        Move = new MoveIntents(this);
        Tools = new PlayerTools(this);
        PlayerRules = new PlayerRulesGate(this);

        // The subscriptions live as long as the session's bus: the Action API is the session's own.
        bus.Subscribe<SessionPhaseChanged>(OnPhase);
        bus.Subscribe<CharacterListChanged>(OnCharacterList);
        bus.Subscribe<CharacterCreateResult>(OnCreateResult);
        bus.Subscribe<CharacterErrorReceived>(OnCharacterError);
        bus.Subscribe<SelfTravelChanged>(OnTravel);
        bus.Subscribe<PlayerTeleportAnnounced>(OnTeleport);
        bus.Subscribe<UseDone>(OnUseDone);
        bus.Subscribe<HealthUpdated>(OnHealth);
        bus.Subscribe<ChatReceived>(OnChat);
        bus.Subscribe<QualitiesChanged>(OnQualities);
        bus.Subscribe<InventoryChanged>(OnInventory);
        bus.Subscribe<InventoryFailed>(OnInventoryFailed);
        bus.Subscribe<CombatModeChanged>(OnCombatMode);
        bus.Subscribe<EnchantmentChanged>(OnEnchantment);
        bus.Subscribe<FellowshipChanged>(OnFellowship);
        bus.Subscribe<FriendsChanged>(OnFriends);
        bus.Subscribe<ObjectCreated>(OnObjectCreated);
        bus.Subscribe<ToolsUnavailable>(OnToolsUnavailable);
        bus.Subscribe<ObjectMotionChanged>(OnMotion);
        bus.Subscribe<CombatEvent>(OnCombat);
        bus.Subscribe<PlayerKilledSomething>(OnKilled);
        bus.Subscribe<AttackChanged>(OnAttack);
        bus.Subscribe<ObjectSoundPlayed>(OnSound);
        bus.Subscribe<ShortcutsChanged>(_shortcutEvictions.OnChanged);
        bus.Subscribe<ShortcutsChanged>(OnShortcutsForRules);
        reducer.ToolReplyRouted = OnToolReply;
    }

    /// <inheritdoc/>
    public IMovementSink Movement => _movement;

    /// <inheritdoc/>
    public MoveIntents Move { get; }

    /// <summary>The player tools (<see cref="IGameSessionView.Tools"/>).</summary>
    internal PlayerTools Tools { get; }

    /// <inheritdoc/>
    public string? BusyReason => ActionBusyReason ?? TeleportWait();

    /// <inheritdoc/>
    public string? ActionBusyReason
    {
        get
        {
            // Index loops and constant strings: callers ask every frame (RecallHome's busy wait, the fight's walk gate), and this must not allocate.
            for (var i = 0; i < _inFlight.Count; i++)
            {
                if (_inFlight[i].State == TrackerState.InFlight && BusyLaneText(_inFlight[i].Lane, held: false) is { } inFlight)
                {
                    return inFlight;
                }
            }

            for (var i = 0; i < _laneHolds.Count; i++)
            {
                if (_laneHolds[i].HoldsLane && BusyLaneText(_laneHolds[i].Lane, held: true) is { } held)
                {
                    return held;
                }
            }

            return null;
        }
    }

    /// <inheritdoc/>
    public uint PickUpUnanswered
    {
        get
        {
            // Index loops: closers ask every frame while they wait (the preempt, the fight's loot step), and this must not allocate.
            for (var i = 0; i < _inFlight.Count; i++)
            {
                if (_inFlight[i] is PickUpTracker { State: TrackerState.InFlight } sent)
                {
                    return sent.MovedItem;
                }
            }

            for (var i = 0; i < _queued.Count; i++)
            {
                if (_queued[i] is PickUpTracker { State: TrackerState.Queued } waiting)
                {
                    return waiting.MovedItem;
                }
            }

            return 0;
        }
    }

    public IReadOnlyList<PendingActions> PendingByKind()
    {
        var groups = new Dictionary<ActionKind, (int Count, double First)>();
        void Add(ActionTracker tracker)
        {
            var handle = tracker.Handle;
            groups[handle.Kind] = groups.TryGetValue(handle.Kind, out var old)
                ? (old.Count + 1, Math.Min(old.First, handle.QueuedAt)) : (1, handle.QueuedAt);
        }

        foreach (var tracker in _inFlight)
        {
            if (tracker.State == TrackerState.InFlight)
            {
                Add(tracker);
            }
        }

        foreach (var tracker in _queued)
        {
            if (tracker.State == TrackerState.Queued)
            {
                Add(tracker);
            }
        }

        var now = Clock.Now;
        return [.. groups.Select(pair => new PendingActions(pair.Key.ToString(), pair.Value.Count, now - pair.Value.First))];
    }

    /// <inheritdoc/>
    public string PendingText
    {
        get
        {
            const int Most = 8;
            var now = Clock.Now;
            var text = new System.Text.StringBuilder();
            var count = 0;
            void Add(ActionTracker tracker, string state, double? since)
            {
                if (++count > Most)
                {
                    return;
                }

                text.Append(text.Length > 0 ? "; " : string.Empty).Append('#').Append(tracker.Handle.Id).Append(' ').Append(tracker.Handle.Kind).Append(' ').Append(state);
                if (since is { } from)
                {
                    text.Append(' ').Append((now - from).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)).Append(" s");
                }
            }

            foreach (var tracker in _inFlight)
            {
                if (tracker.State == TrackerState.InFlight)
                {
                    Add(tracker, "sent, unanswered", tracker.Handle.SentAt);
                }
            }

            foreach (var hold in _laneHolds)
            {
                if (hold.HoldsLane)
                {
                    Add(hold, "holds the " + hold.Lane + " lane", null);
                }
            }

            foreach (var tracker in _queued)
            {
                if (tracker.State == TrackerState.Queued && tracker.Lane != ActionLane.Move)
                {
                    Add(tracker, "not sent, waiting", tracker.Handle.QueuedAt);
                }
            }

            if (count > Most)
            {
                text.Append("; and ").Append(count - Most).Append(" more");
            }

            return count == 0 ? "nothing" : text.ToString();
        }
    }

    /// <summary>The <see cref="BusyReason"/> text for a lane whose actions keep ACE's player busy (Inventory, Heal, Use, Magic), or null for a lane that does not (chat, queries, tools, movement, stats, session).</summary>
    private static string? BusyLaneText(ActionLane lane, bool held) => lane switch
    {
        ActionLane.Inventory => held ? "the Inventory lane holds a move's chain (ACE's pickup motion, the return stance and one more motion length)" : "an item move is in flight",
        ActionLane.Heal => held ? "the Heal lane holds until the player's Ready after a heal or a potion" : "a heal or a potion is in flight",
        ActionLane.Use => held ? "the Use lane holds until ACE's UseDone (a container or a vendor)" : "a use is in flight",
        ActionLane.Magic => held ? "the Magic lane holds until ACE's UseDone ends the cast" : "a cast or a combat-mode change is in flight",
        _ => null,
    };

    /// <inheritdoc/>
    public bool KillSwitch
    {
        get => _killSwitch;
        set
        {
            CheckThread("IActionApi.KillSwitch");
            if (value == _killSwitch)
            {
                return;
            }

            if (value)
            {
                Engage("set by the host");
            }
            else
            {
                _killSwitch = false;
                _actionLog.Touch(); // the inspector shows it
                Log.Info(SessionLog.Category, "kill switch off: automation actions are accepted again");
            }
        }
    }

    /// <inheritdoc/>
    public bool DryRun
    {
        get => _dryRun;
        set
        {
            CheckThread("IActionApi.DryRun"); // the change notice below is raised on the game thread
            if (value != _dryRun)
            {
                _dryRun = value;
                _actionLog.Touch(); // the inspector shows it
            }
        }
    }

    /// <summary>The movement channel (its counters, for the inspector and the tests).</summary>
    internal MovementChannel Channel => _movement;

    /// <summary>Where completions and refusals are logged.</summary>
    internal ILogSink Log { get; }

    /// <summary>The live session's link, or null offline.</summary>
    internal ActionLink? Link { get; }

    /// <summary>True for an offline session's Action API.</summary>
    internal bool IsOffline => Link is null;

    /// <summary>True when the server is a loopback endpoint (always, offline: there is none).</summary>
    internal bool ServerIsLoopback => _serverIsLoopback;

    /// <summary>The session's state.</summary>
    internal GameState State => _reducer.State;

    /// <summary>The reducer, for a tracker that updates the read model as it sends (the favourite spell bars).</summary>
    internal GameStateReducer Reducer => _reducer;

    /// <summary>The session clock.</summary>
    internal SessionClock Clock => _reducer.Clock;

    /// <summary>
    /// The SpellTable (0x0E00000E) the cast tracker classifies a spell by (a projectile spell, a self enchantment, anything else); the host sets it from the dats
    /// (<c>SpellTableData.Load</c>). Null: a cast's kind is unknown and the tracker accepts either the enchantment or a projectile (<c>TODO(m3-cast-no-spell-table)</c>).
    /// </summary>
    internal Lifestone.Data.Magic.SpellTableData? SpellTable { get; set; }

    /// <summary>A lookup that takes the place of <see cref="SpellTable"/> (tests, and hosts that hold the spells another way).</summary>
    internal Func<uint, Lifestone.Data.Magic.SpellInfo?>? SpellLookup { get; set; }

    /// <summary>
    /// The Setup of the projectile a war spell launches (the ACE world extract; <c>SpellTableHost.ProjectileSetup</c>), or null for a spell it has none for: the cast tracker takes only a projectile wearing that Setup
    /// for the cast's (<c>TODO(m3-cast-projectile-attribution)</c>). Null lookup: the Setup is not checked.
    /// </summary>
    internal Func<uint, uint?>? ProjectileSetupLookup { get; set; }

    /// <summary>M6 8 L: the check both fights ask before a bolt is paid for, or null on a host with no physics (the wasted-cast count is then the only guard).</summary>
    public Lifestone.Client.Session.Casting.IShotCheck? Shots { get; private set; }

    /// <inheritdoc/>
    public Lifestone.Client.Session.Casting.CastAnswerMeasure CastAnswers { get; } = new();

    /// <summary>M6 8 L: gives the fights their shot check (the host that owns the player's physics world).</summary>
    /// <param name="shots">The check.</param>
    public void UseShots(Lifestone.Client.Session.Casting.IShotCheck shots) => Shots = shots;

    /// <summary>
    /// The player's motion tables, by id, for her mirrored sequence (<see cref="Avatars.SelfMotionMirror"/>, <see cref="HandsBusySeconds"/>); the host sets it and
    /// <see cref="Animations"/> from the dats. Null: an automation cast does not wait for her hands (<c>TODO(m6-cast-hands-no-dats)</c>, logged once).
    /// </summary>
    internal Func<uint, Lifestone.Data.Animation.MotionTableData?>? MotionTableLookup { get; set; }

    /// <summary>The animations <see cref="MotionTableLookup"/>'s tables play.</summary>
    internal Lifestone.Data.Animation.IAnimationSource? Animations { get; set; }

    private Avatars.SelfMotionMirror? _hands;
    private Lifestone.Data.Motion.WireMotionItem[] _handsActions = new Lifestone.Data.Motion.WireMotionItem[Lifestone.Data.Motion.MotionInterpreter.MaxActions];
    private bool _handsNoDataTold;
    private Task<(Lifestone.Data.Animation.MotionTableData? Table, string? Error)>? _handsLoad;
    private uint _handsLoadId;
    private bool _handsLoadTold;

    /// <summary>
    /// The decode of her motion table and its animations for the mirror, on a worker (45 ms cold for the human table in one measurement over the dats:
    /// too long for the game's thread); null before her table is known. Tests await it.
    /// </summary>
    internal Task? HandsLoading => _handsLoad;

    private Func<Lifestone.Data.Animation.AnimSequence?>? _handsBody;

    /// <inheritdoc/>
    public void UseHands(Func<Lifestone.Data.Animation.AnimSequence?> body)
    {
        ArgumentNullException.ThrowIfNull(body);
        _handsBody = body;
    }

    /// <summary>
    /// Seconds of gesture, return to Ready or stance change her sequence still has to play before it is back on its cyclic animation, at this tick: her drawn
    /// body's (<see cref="UseHands"/>) when the host has one, else the mirror's (<see cref="Avatars.SelfMotionMirror.LinksLeftSeconds"/>). 0 when she is at rest,
    /// and when the motion data or her motion table is not known (<see cref="MotionTableLookup"/>).
    /// </summary>
    internal double HandsBusySeconds() => HandsBodySeconds() ?? HandsMirrorSeconds();

    /// <summary>Her drawn body's links left (<see cref="UseHands"/>), or null without a body.</summary>
    internal double? HandsBodySeconds() => _handsBody?.Invoke() is { } sequence ? Avatars.SelfMotionMirror.LinksLeft(sequence) : null;

    /// <summary>The mirror's links left (<see cref="Avatars.SelfMotionMirror.LinksLeftSeconds"/>), stepped to now; 0 without a mirror.</summary>
    internal double HandsMirrorSeconds()
    {
        if (_hands is not { } hands)
        {
            if (MotionTableLookup is null && !_handsNoDataTold)
            {
                _handsNoDataTold = true;
                Log.Warn(SessionLog.Category, "TODO(m6-cast-hands-no-dats): no motion tables were given to the Action API, so an automation cast does not wait for her hands to come back to Ready");
            }

            return 0.0;
        }

        hands.AdvanceTo(Clock.Now);
        return hands.LinksLeftSeconds;
    }

    /// <summary>
    /// True while the server has not yet ended her last cast with Ready (<see cref="Avatars.SelfMotionMirror.AwaitsReady"/>): a cast the client ended early,
    /// at a fizzle's WeenieError, before ACE's Ready for it came. False without a mirror.
    /// </summary>
    internal bool HandsAwaitReady() => _hands?.AwaitsReady == true;

    /// <summary>The SpellComponentTable a cast's plan reads (<see cref="CastHandsNow"/>); the host sets it from the dats. Null: a cast in flight is not timed by ACE's plan.</summary>
    internal Func<Lifestone.Data.Magic.SpellComponentTableData?>? SpellComponentsLookup { get; set; }

    private readonly Dictionary<uint, double> _planSeconds = [];
    private readonly HashSet<uint> _castHandsTold = [];

    /// <summary>
    /// Her hands committed to the cast the server was sent and has not ended with its UseDone. ACE gives a non-PK player no way to cancel it: the wind-up's move check fires only for a PK (<c>Player.DoCastSpell_Inner</c>,
    /// Player_Magic.cs @95ef426d), and <c>FinishCast</c> keeps her busy through the recoil. The seconds left are the cast's length less the seconds since its send, never under her drawn links (<see cref="HandsBusySeconds"/>).
    /// The length is the spell's measured send-to-UseDone mean this session (<see cref="Casting.CastAnswerMeasure.FreedOf"/>), else ACE's plan of it (<see cref="Rating.HerTables.ServerCastSeconds"/>: the wind-up, the gesture and the
    /// return to Ready, the turn to the target not counted). With neither, only the drawn links count, and <c>TODO(race-busy-hands-unknown)</c> logs once a spell. Default when no such cast is out.
    /// </summary>
    /// <param name="accountName">Her account, whose name orders her formula's tapers (<c>SpellFormula.GetPlayerFormula</c>), or null.</param>
    internal CastHands CastHandsNow(string? accountName)
    {
        var cast = UnendedCast();
        if (cast?.Handle.SentAt is not { } sent)
        {
            return default;
        }

        var spell = cast.SpellId;
        var since = Math.Max(0, Clock.Now - sent);
        var links = HandsBusySeconds();
        var (count, mean) = CastAnswers.FreedOf(spell);
        if (count > 0)
        {
            return new CastHands(spell, since, Math.Max(links, mean - since), string.Create(CultureInfo.InvariantCulture, $"its {count} cast(s) measured this session, {mean:0.00} s from the send to ACE's end"), cast.TargetGuid);
        }

        if (PlanSeconds(spell, accountName) is { } plan)
        {
            return new CastHands(spell, since, Math.Max(links, plan - since), string.Create(CultureInfo.InvariantCulture, $"ACE's plan of it, {plan:0.00} s (the wind-up, the gesture and the return to Ready; the turn to the target not counted)"), cast.TargetGuid);
        }

        if (_castHandsTold.Add(spell))
        {
            Log.Warn(SessionLog.Category, string.Create(CultureInfo.InvariantCulture, $"TODO(race-busy-hands-unknown): the cast of spell {spell} in flight has no measured length and no plan (no SpellTable, SpellComponentTable or motion table at hand): only her drawn links, {links:0.00} s, count"));
        }

        return new CastHands(spell, since, links, string.Create(CultureInfo.InvariantCulture, $"her drawn links only, {links:0.00} s: its length is not known (TODO(race-busy-hands-unknown))"), cast.TargetGuid);
    }

    // The cast sent and not yet ended by ACE: in flight, or settled and holding the Magic lane until its UseDone. Index loops: the race reads it every pick.
    private CastTracker? UnendedCast()
    {
        for (var i = 0; i < _inFlight.Count; i++)
        {
            if (_inFlight[i] is CastTracker { State: TrackerState.InFlight, HoldsLane: true } c && c.Handle.SentAt is not null)
            {
                return c;
            }
        }

        for (var i = 0; i < _laneHolds.Count; i++)
        {
            if (_laneHolds[i] is CastTracker { HoldsLane: true } c && c.Handle.SentAt is not null)
            {
                return c;
            }
        }

        return null;
    }

    // ACE's plan of one cast of the spell (HerTables.ServerCastSeconds), once a spell; null while her motion table is still loading or a table is missing. Her table and its
    // animations are already in the source's cache once the hands mirror is made (LoadHands), so no decode runs here.
    private double? PlanSeconds(uint spell, string? accountName)
    {
        if (_planSeconds.TryGetValue(spell, out var known))
        {
            return double.IsNaN(known) ? null : known;
        }

        if (_hands is null || _handsLoad is not { IsCompletedSuccessfully: true } load || load.Result.Table is not { } table || Animations is not { } animations
            || SpellComponentsLookup?.Invoke() is not { } components || FindSpell(spell) is not { } info)
        {
            return null;
        }

        try
        {
            known = Rating.HerTables.ServerCastSeconds(info, components, table, animations, accountName ?? string.Empty);
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or KeyNotFoundException or InvalidDataException)
        {
            known = double.NaN; // a spell no player casts (no gesture in her motion table): the unknown's TODO names it
        }

        _planSeconds[spell] = known;
        return double.IsNaN(known) ? null : known;
    }

    // Keeps her mirrored sequence on her current motion table: when the table is first known or changes, it is decoded on a worker with every animation it plays
    // (HandsLoading), and the mirror is made, settled in her last known motion, at the first tick after; it is stepped to now each tick. Until then no cast waits.
    private void UpdateHands(double now)
    {
        if (MotionTableLookup is not { } lookup || Animations is not { } animations || !State.Objects.TryGet(State.Self.Guid, out var self) || self.Physics.MotionTableId is not (> 0 and var tableId))
        {
            return;
        }

        if (_hands is null || _hands.TableId != tableId)
        {
            if (_handsLoad is null || _handsLoadId != tableId)
            {
                _handsLoadId = tableId;
                _handsLoad = StartHandsLoad(lookup, animations, tableId); // its own method: a lambda here would allocate its closure on every tick
                return;
            }

            if (!_handsLoad.IsCompleted)
            {
                return;
            }

            if (_handsLoad.Result is not { Table: { } table })
            {
                if (!_handsLoadTold)
                {
                    _handsLoadTold = true;
                    Log.Warn(SessionLog.Category, string.Create(CultureInfo.InvariantCulture, $"TODO(m6-cast-hands-no-dats): motion table 0x{tableId:X8} did not load ({_handsLoad.Result.Error ?? "absent"}), so an automation cast does not wait for her hands"));
                }

                return;
            }

            _hands = new Avatars.SelfMotionMirror(table, animations, now);
            if (self.Motion is { } motion)
            {
                ApplyHands(motion, autonomous: false);
                _hands.Settle();
            }
        }

        _hands.AdvanceTo(now);
    }

    private static Task<(Lifestone.Data.Animation.MotionTableData? Table, string? Error)> StartHandsLoad(Func<uint, Lifestone.Data.Animation.MotionTableData?> lookup, Lifestone.Data.Animation.IAnimationSource animations, uint tableId) =>
        Task.Run(() => LoadHands(lookup, animations, tableId));

    // The worker's part: the table and every animation its cycles, links and modifiers play, into the source's thread-safe cache. It catches every exception (the dats
    // closed under it, a bad record): nothing could observe one escaping the worker, so the game's thread logs it instead.
    private static (Lifestone.Data.Animation.MotionTableData? Table, string? Error) LoadHands(Func<uint, Lifestone.Data.Animation.MotionTableData?> lookup, Lifestone.Data.Animation.IAnimationSource animations, uint tableId)
    {
        try
        {
            if (lookup(tableId) is not { } table)
            {
                return (null, null);
            }

            foreach (var data in table.Cycles.Values.Concat(table.Modifiers.Values).Concat(table.Links.Values.SelectMany(l => l.Values)))
            {
                foreach (var anim in data.Anims)
                {
                    animations.GetAnimation(anim.AnimId);
                }
            }

            return (table, null);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            return (null, e.GetType().Name + ": " + e.Message);
        }
    }

    private void ApplyHands(Lifestone.Net.Types.ServerMotionState motion, bool autonomous)
    {
        var count = Avatars.AvatarWire.CopyActions(motion, _handsActions);
        if (count > _handsActions.Length)
        {
            _handsActions = new Lifestone.Data.Motion.WireMotionItem[count];
            Avatars.AvatarWire.CopyActions(motion, _handsActions);
        }

        _hands!.Apply(Avatars.AvatarWire.ToMovement(motion), _handsActions.AsSpan(0, count), autonomous);
    }

    /// <summary>The spell <paramref name="id"/> as the host's table holds it, or null (no table, or no such spell).</summary>
    internal Lifestone.Data.Magic.SpellInfo? FindSpell(uint id) =>
        SpellLookup is { } lookup ? lookup(id) : SpellTable is { } table && table.Spells.TryGetValue(id, out var info) ? info : null;

    /// <summary>The frame time of the current (or last) <see cref="Update"/>: the host's frame clock.</summary>
    internal double FrameTime { get; private set; }

    /// <summary>Actions waiting for their turn (tests, the inspector).</summary>
    internal int QueuedCount => CountIn(_queued, TrackerState.Queued);

    /// <summary>Actions sent and waiting for their confirmation (tests, the inspector).</summary>
    internal int InFlightCount => CountIn(_inFlight, TrackerState.InFlight);

    /// <summary>M5 7 P7n (D145): the actions of <paramref name="source"/> waiting for their turn or sent and waiting for their confirmation (the autopilot's audit waits for a stopped run's own to end).</summary>
    /// <param name="source">Who asked.</param>
    internal (int Queued, int InFlight) PendingOf(ActionSource source)
    {
        var (queued, inFlight) = (0, 0);
        foreach (var tracker in _queued)
        {
            queued += tracker.State == TrackerState.Queued && tracker.Handle.Source == source ? 1 : 0;
        }

        foreach (var tracker in _inFlight)
        {
            inFlight += tracker.State == TrackerState.InFlight && tracker.Handle.Source == source ? 1 : 0;
        }

        return (queued, inFlight);
    }

    /// <summary>True when LoginComplete was already sent for the player's current arrival.</summary>
    internal bool LoginCompleteSentThisArrival => _arrival > 0 && _loginCompleteArrival == _arrival;

    /// <inheritdoc/>
    public ActionHandle Login(ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.Login");
        return Accept(new LoginTracker(NewHandle(ActionKind.Login, source, "Login")));
    }

    /// <inheritdoc/>
    public ActionHandle SelectCharacter(uint guid, ActionSource source)
    {
        CheckThread("IActionApi.SelectCharacter");
        return Accept(new SelectCharacterTracker(NewHandle(ActionKind.SelectCharacter, source, "SelectCharacter guid=" + ActionText.Hex(guid)), guid), now: true);
    }

    /// <inheritdoc/>
    public ActionHandle CreateCharacter(CharacterCreateIntent intent, ActionSource source)
    {
        CheckThread("IActionApi.CreateCharacter");
        var handle = NewHandle(ActionKind.CreateCharacter, source, "CreateCharacter chars=" + ActionText.Count(intent?.Name?.Length ?? 0));
        string? problem = null;
        if (intent is null)
        {
            problem = "no character to create";
        }
        else if (!intent.TryValidate(out var invalid))
        {
            problem = invalid;
        }

        return Accept(new CreateCharacterTracker(handle, intent), problem is null ? null : Refused(problem));
    }

    /// <inheritdoc/>
    public ActionHandle DeleteCharacter(uint guid, ActionSource source)
    {
        CheckThread("IActionApi.DeleteCharacter");
        return Accept(new DeleteCharacterTracker(NewHandle(ActionKind.DeleteCharacter, source, "DeleteCharacter guid=" + ActionText.Hex(guid)), guid));
    }

    /// <inheritdoc/>
    public ActionHandle RestoreCharacter(uint guid, ActionSource source)
    {
        CheckThread("IActionApi.RestoreCharacter");
        return Accept(new RestoreCharacterTracker(NewHandle(ActionKind.RestoreCharacter, source, "RestoreCharacter guid=" + ActionText.Hex(guid)), guid));
    }

    /// <inheritdoc/>
    public ActionHandle EnterWorld(uint guid, ActionSource source)
    {
        CheckThread("IActionApi.EnterWorld");
        return Accept(new EnterWorldTracker(NewHandle(ActionKind.EnterWorld, source, "EnterWorld guid=" + ActionText.Hex(guid)), guid));
    }

    /// <inheritdoc/>
    public ActionHandle LoginComplete(ActionSource source = ActionSource.Client)
    {
        CheckThread("IActionApi.LoginComplete");
        return Accept(new LoginCompleteTracker(NewHandle(ActionKind.LoginComplete, source, "LoginComplete")));
    }

    /// <inheritdoc/>
    public ActionHandle Use(uint guid, ActionSource source)
    {
        CheckThread("IActionApi.Use");
        if (SalvageRules.IsSalvageToolUse(State, guid))
        {
            return OpenSalvagePanel(guid, source); // DetermineUseResult 6 sends nothing and opens the salvage window
        }

        var handle = NewHandle(ActionKind.Use, source, "Use guid=" + ActionText.Hex(guid));
        return Accept(new UseTracker(handle, guid), guid == 0 ? Refused("no object to use") : SalvageRules.UseSkipsTradeTest(State, guid) ? null : TradeLock(guid, TradeLockText.UseFormat));
    }

    /// <inheritdoc/>
    public HealHandle UseWithTarget(uint item, uint target, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.UseWithTarget");
        var handle = new HealHandle(NextId(), ActionKind.UseWithTarget, source, "UseWithTarget item=" + ActionText.Hex(item) + " target=" + ActionText.Hex(target), Clock.Now);
        var problem = item == 0 ? "no item to use" : target == 0 ? "no target to use the item on" : null;
        return (HealHandle)Accept(new HealTracker(handle, item, target), problem is null ? TargetedTradeLock(item, target) : Refused(problem));
    }

    /// <inheritdoc/>
    public HealHandle Drink(uint item, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.Drink");
        item = PlayerRules.BeforeDrink(item, source); // M6 15: the automation drinks the item its kind's shortcut holds, after putting the kind on the bar
        var handle = new HealHandle(NextId(), ActionKind.Drink, source, "Drink item=" + ActionText.Hex(item), Clock.Now);
        return (HealHandle)Accept(new PotionTracker(handle, item), item == 0 ? Refused("no item to drink") : null);
    }

    /// <inheritdoc/>
    public ActionHandle UseManaStone(uint stone, uint target, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.UseManaStone");
        var handle = NewHandle(ActionKind.UseManaStone, source, "UseManaStone stone=" + ActionText.Hex(stone) + " target=" + ActionText.Hex(target));
        var problem = stone == 0 ? "no stone to use" : target == 0 ? "no target to use the stone on" : null;
        return Accept(new ManaStoneTracker(handle, stone, target), problem is null ? TargetedTradeLock(stone, target) : Refused(problem));
    }

    /// <inheritdoc/>
    public ActionHandle UseRecipe(uint sourceItem, uint targetItem, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.UseRecipe");
        var handle = NewHandle(ActionKind.UseRecipe, source, "UseRecipe source=" + ActionText.Hex(sourceItem) + " target=" + ActionText.Hex(targetItem));
        var problem = sourceItem == 0 ? "no source item" : targetItem == 0 ? "no target item" : sourceItem == targetItem ? "the item cannot be used on itself" : null;
        return Accept(new RecipeTracker(handle, sourceItem, targetItem), problem is null ? TargetedTradeLock(sourceItem, targetItem) : Refused(problem));
    }

    /// <inheritdoc/>
    public ActionHandle UseOnTarget(uint item, uint target, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.UseOnTarget");
        var handle = NewHandle(ActionKind.UseOnTarget, source, "UseOnTarget item=" + ActionText.Hex(item) + " target=" + ActionText.Hex(target));
        var problem = item == 0 ? "no item to use" : target == 0 ? "no target to use the item on" : null;
        return Accept(new UseOnTargetTracker(handle, item, target), problem is null ? TargetedTradeLock(item, target) : Refused(problem));
    }

    /// <inheritdoc/>
    public ActionHandle QueryHealth(uint guid, ActionSource source)
    {
        CheckThread("IActionApi.QueryHealth");
        return Accept(new QueryHealthTracker(NewHandle(ActionKind.QueryHealth, source, "QueryHealth guid=" + ActionText.Hex(guid)), guid));
    }

    /// <inheritdoc/>
    public ActionHandle Talk(string text, ActionSource source)
    {
        CheckThread("IActionApi.Talk");
        var handle = NewHandle(ActionKind.Talk, source, "Talk chars=" + ActionText.Count(text?.Length ?? 0));
        return Accept(new TalkTracker(handle, text ?? string.Empty), string.IsNullOrEmpty(text) ? Refused("nothing to say") : null);
    }

    /// <inheritdoc/>
    public ActionHandle Tell(string target, string text, ActionSource source)
    {
        CheckThread("IActionApi.Tell");
        var handle = NewHandle(ActionKind.Tell, source, "Tell chars=" + ActionText.Count(text?.Length ?? 0));
        var problem = string.IsNullOrWhiteSpace(target) ? "no one to tell" : string.IsNullOrEmpty(text) ? "nothing to tell" : null;
        return Accept(new TellTracker(handle, target ?? string.Empty, text ?? string.Empty), problem is null ? null : Refused(problem));
    }

    /// <inheritdoc/>
    public ActionHandle TalkDirect(uint target, string text, ActionSource source)
    {
        CheckThread("IActionApi.TalkDirect");
        var handle = NewHandle(ActionKind.TalkDirect, source, "TalkDirect target=" + ActionText.Hex(target) + " chars=" + ActionText.Count(text?.Length ?? 0));
        var problem = target == 0 ? "no one to tell" : string.IsNullOrEmpty(text) ? "nothing to tell" : null;
        return Accept(new TalkDirectTracker(handle, target, text ?? string.Empty), problem is null ? null : Refused(problem));
    }

    /// <inheritdoc/>
    public ActionHandle CommandAction(CommandMessage message, ActionSource source = ActionSource.Ui)
    {
        CheckThread("IActionApi.CommandAction");
        ArgumentNullException.ThrowIfNull(message);
        var action = new Lifestone.Net.Messages.CommandAction(message.Opcode, [.. message.Fields.Select(static f => f.IsText ? Lifestone.Net.Messages.CommandArg.Str(f.Text!) : Lifestone.Net.Messages.CommandArg.U32(f.Number))]);
        var handle = NewHandle(ActionKind.CommandAction, source, "CommandAction " + action.Name + " " + action.Shape);
        var problem = Lifestone.Net.Messages.CommandActions.Problem(action);
        return Accept(new CommandActionTracker(handle, action), problem is null ? null : Refused(problem));
    }

    /// <inheritdoc/>
    public ActionHandle ChatChannel(uint channel, string text, ActionSource source = ActionSource.Ui)
    {
        CheckThread("IActionApi.ChatChannel");
        var handle = NewHandle(ActionKind.ChatChannel, source, "ChatChannel channel=" + ActionText.Hex(channel) + " chars=" + ActionText.Count(text?.Length ?? 0));
        var problem = channel == 0 ? "no channel" : string.IsNullOrEmpty(text) ? "nothing to say" : null;
        return Accept(new ChatChannelTracker(handle, channel, text ?? string.Empty), problem is null ? null : Refused(problem));
    }

    /// <inheritdoc/>
    public ActionHandle TurbineChat(uint room, uint chatType, string text, ActionSource source = ActionSource.Ui)
    {
        CheckThread("IActionApi.TurbineChat");
        var handle = NewHandle(ActionKind.TurbineChat, source, "TurbineChat room=" + room + " type=" + chatType + " chars=" + ActionText.Count(text?.Length ?? 0));
        var problem = room == 0 ? "no room" : string.IsNullOrEmpty(text) ? "nothing to say" : text.Length > Lifestone.Net.Messages.TurbineChatCodec.MaxTextLength ? "the line is too long" : null;
        return Accept(new TurbineChatTracker(handle, room, chatType, text ?? string.Empty), problem is null ? null : Refused(problem));
    }

    /// <inheritdoc/>
    public ActionHandle RaiseAttribute(uint attribute, uint xpToSpend, ActionSource source)
    {
        CheckThread("IActionApi.RaiseAttribute");
        var handle = NewHandle(ActionKind.RaiseAttribute, source, "RaiseAttribute attribute=" + attribute + " xp=" + xpToSpend);
        var problem = attribute is < 1 or > 6 ? "attribute " + attribute + " is not a primary attribute (1 to 6)" : xpToSpend == 0 ? "no experience to spend" : null;
        return Accept(new RaiseAttributeTracker(handle, attribute, xpToSpend), problem is null ? null : Refused(problem));
    }

    /// <inheritdoc/>
    public ActionHandle RaiseVital(uint vital, uint xpToSpend, ActionSource source)
    {
        CheckThread("IActionApi.RaiseVital");
        var handle = NewHandle(ActionKind.RaiseVital, source, "RaiseVital vital=" + vital + " xp=" + xpToSpend);
        var problem = vital is not (1 or 3 or 5) ? "vital " + vital + " is not a vital's maximum id (1, 3 or 5)" : xpToSpend == 0 ? "no experience to spend" : null;
        return Accept(new RaiseVitalTracker(handle, vital, xpToSpend), problem is null ? null : Refused(problem));
    }

    /// <inheritdoc/>
    public ActionHandle RaiseSkill(uint skill, uint xpToSpend, ActionSource source)
    {
        CheckThread("IActionApi.RaiseSkill");
        var handle = NewHandle(ActionKind.RaiseSkill, source, "RaiseSkill skill=" + skill + " xp=" + xpToSpend);
        var problem = skill == 0 ? "no skill to raise" : xpToSpend == 0 ? "no experience to spend" : null;
        return Accept(new RaiseSkillTracker(handle, skill, xpToSpend), problem is null ? null : Refused(problem));
    }

    /// <inheritdoc/>
    public ActionHandle TrainSkill(uint skill, int creditsToSpend, ActionSource source)
    {
        CheckThread("IActionApi.TrainSkill");
        var handle = NewHandle(ActionKind.TrainSkill, source, "TrainSkill skill=" + skill + " credits=" + creditsToSpend);
        var problem = skill == 0 ? "no skill to train" : creditsToSpend < 0 ? "a negative number of credits" : null;
        return Accept(new TrainSkillTracker(handle, skill, creditsToSpend), problem is null ? null : Refused(problem));
    }

    /// <inheritdoc/>
    public uint LastAttackTarget { get; private set; }

    /// <inheritdoc/>
    public double LastAttackTargetAt { get; private set; } = double.NaN;

    // A targeted cast, a melee or a missile attack names its object (M5 7: --examine-capture-creatures follows the fight's targets); the player's own guid (a self cast by guid) is not one.
    private void NoteTarget(uint target)
    {
        if (target != 0 && target != State.Self.Guid)
        {
            LastAttackTarget = target;
            LastAttackTargetAt = FrameTime;
        }
    }

    /// <inheritdoc/>
    public ActionHandle Cast(uint spellId, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.Cast");
        PlayerRules.BeforeCast(spellId, source); // M6 15: the automation's spell goes on a spell bar before its cast
        var handle = NewHandle(ActionKind.CastSpell, source, "Cast spell=" + spellId);
        return Accept(new CastTracker(handle, spellId, 0), spellId == 0 ? Refused("no spell to cast") : null);
    }

    /// <inheritdoc/>
    public ActionHandle Cast(uint spellId, uint target, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.Cast");
        var problem = spellId == 0 ? "no spell to cast" : target == 0 ? "no target to cast at" : null;
        if (problem is null)
        {
            PlayerRules.BeforeCast(spellId, source); // M6 15: the automation's spell goes on a spell bar before its cast
        }

        var handle = NewHandle(ActionKind.CastSpell, source, "Cast spell=" + spellId + " target=" + ActionText.Hex(target));
        NoteTarget(target);
        return Accept(new CastTracker(handle, spellId, target), problem is null ? null : Refused(problem));
    }

    /// <inheritdoc/>
    public ActionHandle Cast(uint spellId, int target, ActionSource source = ActionSource.Host) =>
        target != 0 ? Cast(spellId, unchecked((uint)target), source) : Cast(spellId, 0u, source); // M3 1.2 review R7: only 0 is "no target"; 0x80000000 and up are guids

    /// <inheritdoc/>
    public ActionHandle SetCombatMode(CombatMode mode, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.SetCombatMode");
        var handle = NewHandle(ActionKind.SetCombatMode, source, "SetCombatMode mode=" + (uint)mode);
        var defined = mode is CombatMode.NonCombat or CombatMode.Melee or CombatMode.Missile or CombatMode.Magic;
        return Accept(new SetCombatModeTracker(handle, mode), defined ? null : Refused("combat mode " + (uint)mode + " is not one of 1, 2, 4 or 8"));
    }

    /// <inheritdoc/>
    public ActionHandle Attack(uint target, AttackHeight height, float power, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.Attack");
        NoteTarget(target);
        var handle = NewHandle(ActionKind.Attack, source, "Attack target=" + ActionText.Hex(target) + " height=" + (uint)height + " power=" + power.ToString("0.###", CultureInfo.InvariantCulture));
        var problem = AttackProblem(target, height, power, "power");
        if (problem is null)
        {
            _attackSends[handle] = new AttackRequested(target, height, power, false, source, 0);
        }

        return Accept(new MeleeAttackTracker(handle, target, height, power), problem is null ? null : Refused(problem));
    }

    /// <inheritdoc/>
    public ActionHandle MissileAttack(uint target, AttackHeight height, float accuracy, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.MissileAttack");
        NoteTarget(target);
        var handle = NewHandle(ActionKind.MissileAttack, source, "MissileAttack target=" + ActionText.Hex(target) + " height=" + (uint)height + " accuracy=" + accuracy.ToString("0.###", CultureInfo.InvariantCulture));
        var problem = AttackProblem(target, height, accuracy, "accuracy");
        if (problem is null)
        {
            _attackSends[handle] = new AttackRequested(target, height, accuracy, true, source, 0);
        }

        return Accept(new MissileAttackTracker(handle, target, height, accuracy), problem is null ? null : Refused(problem));
    }

    /// <inheritdoc/>
    public ActionHandle CancelAttack(ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.CancelAttack");
        return Accept(new CancelAttackTracker(NewHandle(ActionKind.CancelAttack, source, "CancelAttack")), null);
    }

    private static string? AttackProblem(uint target, AttackHeight height, float bar, string barName) =>
        target == 0 ? "no target to attack"
        : height is not (AttackHeight.High or AttackHeight.Medium or AttackHeight.Low) ? "attack height " + (uint)height + " is not one of 1, 2 or 3"
        : !float.IsFinite(bar) || bar < 0f || bar > 1f ? barName + " must be a number from 0 to 1 (ACE clamps it)"
        : null;

    /// <inheritdoc/>
    public ActionHandle Wield(uint item, EquipMask location, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.Wield");
        var handle = NewHandle(ActionKind.Wield, source, "Wield item=" + ActionText.Hex(item) + " location=" + ActionText.Hex((uint)location));
        var problem = item == 0 ? "no item to wield" : location == EquipMask.None ? "no location to wield it at" : null;
        if (problem is null && !State.Self.Inventory.Find(item).Held && ItemMoveVisibility.InSight(this, item))
        {
            // Retail-gap S10: an item the player sees but does not hold is picked up and wielded by ACE (GetAndWieldItem's world branch), as retail's paperdoll asks.
            return Accept(new WieldFromWorldTracker(handle, item, location));
        }

        return Accept(new WieldTracker(handle, item, location), problem is null ? null : Refused(problem));
    }

    /// <inheritdoc/>
    public ActionHandle Unwield(uint item, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.Unwield");
        var handle = NewHandle(ActionKind.Unwield, source, "Unwield item=" + ActionText.Hex(item));
        return Accept(new UnwieldTracker(handle, item), item == 0 ? Refused("no item to unwield") : null);
    }

    /// <inheritdoc/>
    public ActionHandle MoveToPack(uint item, uint container = 0, uint placement = 0, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.MoveToPack");
        if (source != ActionSource.Ui)
        {
            placement = (uint)RareItems.SlotFor(State, item, container, (int)Math.Min(placement, int.MaxValue)); // the rares hold a side pack's first slots
        }

        var handle = NewHandle(
            ActionKind.MoveToPack,
            source,
            "MoveToPack item=" + ActionText.Hex(item) + " container=" + ActionText.Hex(container) + " placement=" + placement);
        if (item != 0 && !State.Self.Inventory.Find(item).Held)
        {
            // M4 2.1 s2 closes TODO(m3-pickup): an item the player does not hold is picked up (the same GameAction 0x0019; the pick-up tracker, with its walk, its 0022 and its busy chain).
            return Accept(new PickUpTracker(handle, item, container, (int)Math.Min(placement, int.MaxValue)), ContainerTradeLock(container));
        }

        return Accept(new MoveToTracker(handle, item, container, placement), item == 0 ? Refused("no item to move") : ContainerTradeLock(container));
    }

    /// <inheritdoc/>
    public ActionHandle OpenContainer(uint container, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.OpenContainer");
        var handle = NewHandle(ActionKind.OpenContainer, source, "OpenContainer container=" + ActionText.Hex(container));
        return Accept(new OpenContainerTracker(handle, container), container == 0 ? Refused("no container to open") : null);
    }

    /// <inheritdoc/>
    public ActionHandle CloseContainer(uint container, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.CloseContainer");
        var handle = NewHandle(ActionKind.CloseContainer, source, "CloseContainer container=" + ActionText.Hex(container));
        return Accept(new CloseContainerTracker(handle, container), container == 0 ? Refused("no container to close") : null);
    }

    /// <inheritdoc/>
    public ActionHandle PickUp(uint item, uint container = 0, int placement = 0, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.PickUp");
        if (source != ActionSource.Ui)
        {
            placement = RareItems.SlotFor(State, item, container, placement); // the rares hold a side pack's first slots
        }

        var handle = NewHandle(ActionKind.PickUp, source, "PickUp item=" + ActionText.Hex(item) + " container=" + ActionText.Hex(container) + " placement=" + placement);
        var problem = item == 0 ? "no item to pick up" : placement < 0 ? "the placement must be 0 or more" : null;
        return Accept(new PickUpTracker(handle, item, container, placement), problem is null ? null : Refused(problem));
    }

    /// <inheritdoc/>
    public ActionHandle Drop(uint item, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.Drop");
        var handle = NewHandle(ActionKind.Drop, source, "Drop item=" + ActionText.Hex(item));
        // Recheck all automated discards, including town and stale pack plans.
        if (source == ActionSource.Automation && State.Objects.TryGet(item, out var carried)
            && (Quartermaster.SalvageGoals.For(State).Protects(State, carried) || Scenarios.WrenCasters.Held(State, carried)
                || Scenarios.WrenArmor.Held(State, carried)))
        {
            return Accept(new DropTracker(handle, item), Refused("reserved for salvage or tinkering"));
        }

        return Accept(new DropTracker(handle, item), item == 0 ? Refused("no item to drop") : TradeLock(item, TradeLockText.DropFormat, anyState: true));
    }

    /// <inheritdoc/>
    public ActionHandle SplitToContainer(uint stack, uint container, int placement, int amount, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.SplitToContainer");
        var handle = NewHandle(
            ActionKind.SplitToContainer,
            source,
            "SplitToContainer stack=" + ActionText.Hex(stack) + " container=" + ActionText.Hex(container) + " placement=" + placement + " amount=" + amount);
        var problem = stack == 0 ? "no stack to split" : placement < 0 ? "the placement must be 0 or more" : amount <= 0 ? "the amount must be at least 1 (ACE refuses 0 or less)" : null;
        return Accept(new SplitToContainerTracker(handle, stack, container, placement, amount, SplitSeconds(stack)), problem is null ? ContainerTradeLock(container) : Refused(problem));
    }

    /// <inheritdoc/>
    public ActionHandle SplitTo3D(uint stack, int amount, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.SplitTo3D");
        var handle = NewHandle(ActionKind.SplitTo3D, source, "SplitTo3D stack=" + ActionText.Hex(stack) + " amount=" + amount);
        var problem = stack == 0 ? "no stack to split" : amount <= 0 ? "the amount must be at least 1 (ACE refuses 0 or less)" : null;
        return Accept(new SplitTo3DTracker(handle, stack, amount), problem is null ? TradeLock(stack, TradeLockText.DropFormat, anyState: true) : Refused(problem));
    }

    /// <inheritdoc/>
    public ActionHandle SplitToWield(uint stack, EquipMask location, int amount, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.SplitToWield");
        var handle = NewHandle(
            ActionKind.SplitToWield,
            source,
            "SplitToWield stack=" + ActionText.Hex(stack) + " location=" + ActionText.Hex((uint)location) + " amount=" + amount);
        var problem = stack == 0 ? "no stack to split" : location == EquipMask.None ? "no location to wield it at" : amount <= 0 ? "the amount must be at least 1 (ACE refuses 0 or less)" : null;
        return Accept(new SplitToWieldTracker(handle, stack, location, amount, SplitSeconds(stack)), problem is null ? null : Refused(problem));
    }

    // A held stack splits at once (ActionPolicy.ItemMoveSeconds); one in the open container is walked to and picked up first, so it waits as a pick-up does.
    private double SplitSeconds(uint stack) => State.Self.Inventory.Find(stack).Held ? ActionPolicy.ItemMoveSeconds : ActionPolicy.PickUpSeconds;

    /// <inheritdoc/>
    public ActionHandle Give(uint target, uint item, int amount, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.Give");
        var handle = NewHandle(ActionKind.Give, source, "Give target=" + ActionText.Hex(target) + " item=" + ActionText.Hex(item) + " amount=" + amount);
        var problem = target == 0 ? "no one to give to" : item == 0 ? "no item to give" : amount <= 0 ? "the amount must be at least 1 (ACE refuses 0 or less)" : null;
        return Accept(new GiveTracker(handle, target, item, amount), problem is null ? TradeLock(item, TradeLockText.DropFormat, anyState: true) : Refused(problem));
    }

    /// <summary>
    /// Why a move or a give must wait for the server (M4 2.1 s2, capture C4): ACE refuses one while it is teleporting the player, until the post-teleport LoginComplete is handled (<see cref="ActionPolicy.TeleportLoginCompleteCapSeconds"/>). Null when it may go.
    /// </summary>
    internal string? TeleportWait()
    {
        if (State.Self.Travel == SelfTravel.TeleportAnnounced)
        {
            return "an own teleport is under way";
        }

        var now = Clock.Now;
        if (_teleportAwaitsLoginComplete)
        {
            if (now - _teleportArrivedAt < ActionPolicy.TeleportLoginCompleteCapSeconds)
            {
                return "waiting for the LoginComplete after an own teleport (ACE is busy until it handles it)";
            }

            if (!_teleportCapLogged)
            {
                _teleportCapLogged = true;
                Log.Warn(SessionLog.Category, "no LoginComplete was sent within " + ActionText.Count((long)ActionPolicy.TeleportLoginCompleteCapSeconds) + " s of the own teleport's arrival: the move goes without it (ACE may refuse it as busy, 0x001D)");
            }

            return null;
        }

        return now < _teleportQuietUntil ? "within " + ActionText.Count((long)(ActionPolicy.LoginCompleteBusyMarginSeconds * 1000)) + " ms of the LoginComplete after an own teleport" : null;
    }

    /// <summary>
    /// Why a move or a give must wait for her last cast: ACE keeps her busy from the cast's start to the end of its recoil, a fixed second after the spell lands, and sends the UseDone there (<c>MagicState.OnCastStart</c> sets
    /// <c>IsBusy</c>, <c>Player.FinishCast</c> clears it and sends the UseDone, Player_Magic.cs 935-995 @95ef426d), while <c>HandleActionPutItemInContainer_Verify</c> answers a move with "You're too busy!" (0x001D) while it is
    /// set (Player_Inventory.cs 800-815). The wait ends with the cast's lane hold, which the cast's own timeout bounds. Null when none is out.
    /// </summary>
    internal string? CastEndWait() => UnendedCast() is null ? null : "her last cast has not ended: ACE keeps her busy until its UseDone, and refuses an item move with 0x001D until then";

    /// <inheritdoc/>
    public ActionHandle MergeStack(uint from, uint to, int amount, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.MergeStack");
        var handle = NewHandle(
            ActionKind.MergeStack,
            source,
            "MergeStack from=" + ActionText.Hex(from) + " to=" + ActionText.Hex(to) + " amount=" + amount);
        var problem = from == 0 || to == 0 ? "no stack to merge" : amount <= 0 ? "the amount must be at least 1 (ACE refuses 0 or less)" : null;
        return Accept(new MergeStackTracker(handle, from, to, amount), problem is null ? TradeLock(from, TradeLockText.Merge) ?? TradeLock(to, TradeLockText.Merge) : Refused(problem));
    }

    /// <inheritdoc/>
    public ActionHandle Suicide(ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.Suicide");
        return Accept(new SuicideTracker(NewHandle(ActionKind.Suicide, source, "Suicide")));
    }

    /// <inheritdoc/>
    public ActionHandle RemoveSpellFavorite(uint spellId, int bar, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.RemoveSpellFavorite");
        var handle = NewHandle(ActionKind.RemoveSpellFavorite, source, "RemoveSpellFavorite spell=" + spellId + " bar=" + bar);
        var problem = spellId == 0 ? "no spell to remove" : bar is < 0 or > 7 ? "the bar must be 0 to 7" : null;
        return Accept(new RemoveSpellFavoriteTracker(handle, spellId, bar), problem is null ? null : Refused(problem));
    }

    /// <inheritdoc/>
    public ActionHandle SetInscription(uint item, string inscription, ActionSource source = ActionSource.Ui)
    {
        CheckThread("IActionApi.SetInscription");
        var text = inscription ?? string.Empty;
        var handle = NewHandle(ActionKind.SetInscription, source, "SetInscription item=0x" + item.ToString("X8", System.Globalization.CultureInfo.InvariantCulture) + " chars=" + ActionText.Count(text.Length));
        return Accept(new SetInscriptionTracker(handle, item, text), item == 0 ? Refused("no item to inscribe") : null);
    }

    /// <inheritdoc/>
    public ActionHandle RemoveSpell(uint spellId, ActionSource source = ActionSource.Ui)
    {
        CheckThread("IActionApi.RemoveSpell");
        var handle = NewHandle(ActionKind.RemoveSpell, source, "RemoveSpell spell=" + spellId);
        return Accept(new RemoveSpellTracker(handle, spellId), spellId == 0 ? Refused("no spell to remove") : null);
    }

    /// <inheritdoc/>
    public ActionHandle SetSpellbookFilters(uint filters, ActionSource source = ActionSource.Ui)
    {
        CheckThread("IActionApi.SetSpellbookFilters");
        var handle = NewHandle(ActionKind.SetSpellbookFilters, source, "SetSpellbookFilters filters=0x" + filters.ToString("X", System.Globalization.CultureInfo.InvariantCulture));
        return Accept(new SpellbookFiltersTracker(handle, filters), null);
    }

    /// <inheritdoc/>
    public ActionHandle SetDesiredComponentLevel(uint wcid, int amount, ActionSource source = ActionSource.Ui)
    {
        CheckThread("IActionApi.SetDesiredComponentLevel");
        var handle = NewHandle(ActionKind.SetDesiredComponentLevel, source, "SetDesiredComponentLevel wcid=" + wcid + " amount=" + amount);
        var clear = wcid == 0 && amount == Spellbook.ClearDesiredComponentsAmount; // retail's /fillcomps clear
        var problem = clear ? null : wcid == 0 ? "no component" : amount < 0 || amount > Spellbook.MaxDesiredComponentLevel ? "the amount must be 0 to " + Spellbook.MaxDesiredComponentLevel : null;
        return Accept(new DesiredComponentLevelTracker(handle, wcid, amount), problem is null ? null : Refused(problem));
    }

    /// <inheritdoc/>
    public void PlaceOnBar(uint spellId, string when, ActionSource source = ActionSource.Automation)
    {
        CheckThread("IActionApi.PlaceOnBar");
        PlayerRules.BeforeCast(spellId, source, when);
    }

    /// <inheritdoc/>
    public ActionHandle AddSpellFavorite(uint spellId, int index, int bar, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.AddSpellFavorite");
        var handle = NewHandle(ActionKind.AddSpellFavorite, source, "AddSpellFavorite spell=" + spellId + " index=" + index + " bar=" + bar);
        var problem = spellId == 0 ? "no spell to add" : index < 0 ? "a negative position on the bar" : bar is < 0 or > 7 ? "the bar must be 0 to 7 (ACE ignores a bar above 7)" : null;
        return Accept(new AddSpellFavoriteTracker(handle, spellId, index, bar), problem is null ? null : Refused(problem));
    }

    /// <inheritdoc/>
    public ActionHandle LogOff(ActionSource source)
    {
        CheckThread("IActionApi.LogOff");
        foreach (var save in _logOffSaves.ToArray())
        {
            save(); // CPlayerSystem::LogOffCharacter (0x005642C0) saves the player module before the log off
        }

        return Accept(new LogOffTracker(NewHandle(ActionKind.LogOff, source, "LogOff")));
    }

    /// <inheritdoc/>
    public IDisposable BeforeLogOff(Action save)
    {
        CheckThread("IActionApi.BeforeLogOff");
        ArgumentNullException.ThrowIfNull(save);
        _logOffSaves.Add(save);
        return new LogOffSave(_logOffSaves, save);
    }

    private sealed class LogOffSave(List<Action> saves, Action save) : IDisposable
    {
        public void Dispose() => saves.Remove(save);
    }

    /// <inheritdoc/>
    public void SetSessionOption(int word, uint mask, bool value)
    {
        CheckThread("IActionApi.SetSessionOption");
        if (word is not (1 or 2) || mask == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(word), $"session option word {word} mask 0x{mask:X}: want word 1 or 2 and a non-zero mask");
        }

        ApplyLocal(SessionNotices.SessionOptionSet, mask, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{word}:{(value ? 1 : 0)}"));
    }

    /// <inheritdoc/>
    public ActionHandle RespondToConfirmation(uint type, uint context, bool accepted, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.RespondToConfirmation");
        var handle = NewHandle(ActionKind.RespondToConfirmation, source, "RespondToConfirmation type=" + type + " context=" + context + " accepted=" + (accepted ? 1 : 0));
        return Accept(new RespondToConfirmationTracker(handle, type, context, accepted));
    }

    /// <inheritdoc/>
    public ActionHandle SetCharacterOptions(uint options1, uint options2, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.SetCharacterOptions");
        var handle = NewHandle(ActionKind.SetCharacterOptions, source, "SetCharacterOptions options1=" + ActionText.Hex(options1) + " options2=" + ActionText.Hex(options2));
        return Accept(new SetCharacterOptionsTracker(handle, options1, options2));
    }

    /// <inheritdoc/>
    public ActionHandle SetCharacterOption(uint option, bool value, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.SetCharacterOption");
        var handle = NewHandle(ActionKind.SetCharacterOption, source, "SetCharacterOption option=" + ActionText.Hex(option) + " value=" + (value ? "1" : "0"));
        var problem = Lifestone.Client.RetailUi.Options.PlayerOptionTable.ById(option) is null ? "unknown option id " + ActionText.Hex(option) : null;
        return Accept(new SetSingleOptionTracker(handle, option, value), problem is null ? null : Refused(problem));
    }

    /// <inheritdoc/>
    public ActionHandle RecallLifestone(ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.RecallLifestone");
        return Accept(new RecallTracker(NewHandle(ActionKind.RecallLifestone, source, "RecallLifestone"), marketplace: false));
    }

    /// <inheritdoc/>
    public ActionHandle BuyHouse(uint guardian, IReadOnlyList<uint> items, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.BuyHouse");
        ArgumentNullException.ThrowIfNull(items);
        uint[] placed = [.. items];
        return Accept(new HousePaymentTracker(NewHandle(ActionKind.BuyHouse, source, "BuyHouse guardian=" + ActionText.Hex(guardian) + " items=" + string.Join(",", placed.Select(ActionText.Hex))), guardian, placed, buy: true));
    }

    /// <inheritdoc/>
    public ActionHandle PayRent(uint guardian, IReadOnlyList<uint> items, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.PayRent");
        ArgumentNullException.ThrowIfNull(items);
        uint[] placed = [.. items];
        return Accept(new HousePaymentTracker(NewHandle(ActionKind.PayRent, source, "PayRent guardian=" + ActionText.Hex(guardian) + " items=" + string.Join(",", placed.Select(ActionText.Hex))), guardian, placed, buy: false));
    }

    /// <inheritdoc/>
    public ActionHandle RecallHouse(ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.RecallHouse");
        return Accept(new HouseRecallTracker(NewHandle(ActionKind.RecallHouse, source, "RecallHouse")));
    }

    /// <inheritdoc/>
    public ActionHandle QueryHouse(ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.QueryHouse");
        return Accept(new HouseQueryTracker(NewHandle(ActionKind.QueryHouse, source, "QueryHouse")));
    }

    // Retail-gap S07 (allegiance).

    /// <inheritdoc/>
    public ActionHandle RequestAllegianceUpdate(bool on, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.RequestAllegianceUpdate");
        return Accept(new AllegianceUpdateRequestTracker(NewHandle(ActionKind.RequestAllegianceUpdate, source, on ? "RequestAllegianceUpdate on" : "RequestAllegianceUpdate off"), on));
    }

    /// <inheritdoc/>
    public ActionHandle SwearAllegiance(uint target, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.SwearAllegiance");
        return Accept(new SwearAllegianceTracker(NewHandle(ActionKind.SwearAllegiance, source, $"SwearAllegiance 0x{target:X8}"), target));
    }

    /// <inheritdoc/>
    public ActionHandle BreakAllegiance(uint target, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.BreakAllegiance");
        return Accept(new BreakAllegianceTracker(NewHandle(ActionKind.BreakAllegiance, source, $"BreakAllegiance 0x{target:X8}"), target));
    }

    /// <inheritdoc/>
    public ActionHandle RequestPing(ActionSource source = ActionSource.Client)
    {
        CheckThread("IActionApi.RequestPing");
        return Accept(new PingTracker(NewHandle(ActionKind.RequestPing, source, "RequestPing")));
    }

    /// <inheritdoc/>
    public ActionHandle ReportAbuse(string name, string complaint, ActionSource source = ActionSource.Ui)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(complaint);
        CheckThread("IActionApi.ReportAbuse");
        return Accept(new AbuseReportTracker(NewHandle(ActionKind.ReportAbuse, source, "ReportAbuse"), name, complaint));
    }

    /// <inheritdoc/>
    public ActionHandle AbandonContract(uint contractId, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.AbandonContract");
        return Accept(new AbandonContractTracker(NewHandle(ActionKind.AbandonContract, source, "AbandonContract contract=" + contractId), contractId));
    }

    // Retail-gap S12: the books page's requests (BookTrackers.cs).

    /// <inheritdoc/>
    public ActionHandle ReadBook(uint book, ActionSource source = ActionSource.Ui)
    {
        CheckThread("IActionApi.ReadBook");
        var handle = NewHandle(ActionKind.ReadBook, source, "ReadBook book=" + ActionText.Hex(book));
        return Accept(new BookTracker(handle, BookRequest.Data, book, 0, null), book == 0 ? Refused("no book to read") : null);
    }

    /// <inheritdoc/>
    public ActionHandle ReadBookPage(uint book, int page, ActionSource source = ActionSource.Ui)
    {
        CheckThread("IActionApi.ReadBookPage");
        var handle = NewHandle(ActionKind.ReadBookPage, source, "ReadBookPage book=" + ActionText.Hex(book) + " page=" + page);
        var problem = book == 0 ? "no book to read" : page < 0 ? "the page must be 0 or more" : null;
        return Accept(new BookTracker(handle, BookRequest.PageData, book, page, null), problem is null ? null : Refused(problem));
    }

    /// <inheritdoc/>
    public ActionHandle AddBookPage(uint book, ActionSource source = ActionSource.Ui)
    {
        CheckThread("IActionApi.AddBookPage");
        var handle = NewHandle(ActionKind.AddBookPage, source, "AddBookPage book=" + ActionText.Hex(book));
        return Accept(new BookTracker(handle, BookRequest.AddPage, book, 0, null), book == 0 ? Refused("no book to add a page to") : null);
    }

    /// <inheritdoc/>
    public ActionHandle ModifyBookPage(uint book, int page, string text, ActionSource source = ActionSource.Ui)
    {
        CheckThread("IActionApi.ModifyBookPage");
        var body = text ?? string.Empty;
        var handle = NewHandle(ActionKind.ModifyBookPage, source, "ModifyBookPage book=" + ActionText.Hex(book) + " page=" + page + " chars=" + ActionText.Count(body.Length));
        var problem = book == 0 ? "no book to write" : page < 0 ? "the page must be 0 or more" : null;
        return Accept(new BookTracker(handle, BookRequest.ModifyPage, book, page, body), problem is null ? null : Refused(problem));
    }

    /// <inheritdoc/>
    public ActionHandle DeleteBookPage(uint book, int page, ActionSource source = ActionSource.Ui)
    {
        CheckThread("IActionApi.DeleteBookPage");
        var handle = NewHandle(ActionKind.DeleteBookPage, source, "DeleteBookPage book=" + ActionText.Hex(book) + " page=" + page);
        var problem = book == 0 ? "no book to delete a page of" : page < 0 ? "the page must be 0 or more" : null;
        return Accept(new BookTracker(handle, BookRequest.DeletePage, book, page, null), problem is null ? null : Refused(problem));
    }


    /// <inheritdoc/>
    public ActionHandle SetDisplayTitle(uint titleId, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.SetDisplayTitle");
        return Accept(new SetDisplayTitleTracker(NewHandle(ActionKind.SetDisplayTitle, source, "SetDisplayTitle title=" + titleId), titleId));
    }

    /// <inheritdoc/>
    public ActionHandle CreateFellowship(string name, bool shareXp, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.CreateFellowship");
        return Accept(new CreateFellowshipTracker(NewHandle(ActionKind.CreateFellowship, source, "CreateFellowship name=" + name), name, shareXp));
    }

    /// <inheritdoc/>
    public ActionHandle QuitFellowship(bool disband, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.QuitFellowship");
        return Accept(new QuitFellowshipTracker(NewHandle(ActionKind.QuitFellowship, source, "QuitFellowship disband=" + (disband ? 1 : 0)), disband));
    }

    /// <inheritdoc/>
    public ActionHandle DismissFellow(uint guid, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.DismissFellow");
        return Accept(new DismissFellowTracker(NewHandle(ActionKind.DismissFellow, source, "DismissFellow guid=" + ActionText.Hex(guid)), guid));
    }

    /// <inheritdoc/>
    public ActionHandle RecruitFellow(uint guid, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.RecruitFellow");
        return Accept(new RecruitFellowTracker(NewHandle(ActionKind.RecruitFellow, source, "RecruitFellow guid=" + ActionText.Hex(guid)), guid));
    }

    /// <inheritdoc/>
    public ActionHandle FellowshipUpdateRequest(bool panelOpen, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.FellowshipUpdateRequest");
        return Accept(new FellowshipUpdateRequestTracker(NewHandle(ActionKind.FellowshipUpdateRequest, source, "FellowshipUpdateRequest open=" + (panelOpen ? 1 : 0)), panelOpen));
    }

    /// <inheritdoc/>
    public ActionHandle AssignFellowshipLeader(uint guid, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.AssignFellowshipLeader");
        return Accept(new AssignFellowshipLeaderTracker(NewHandle(ActionKind.AssignFellowshipLeader, source, "AssignFellowshipLeader guid=" + ActionText.Hex(guid)), guid));
    }

    /// <inheritdoc/>
    public ActionHandle SetFellowshipOpenness(bool open, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.SetFellowshipOpenness");
        return Accept(new SetFellowshipOpennessTracker(NewHandle(ActionKind.SetFellowshipOpenness, source, "SetFellowshipOpenness open=" + (open ? 1 : 0)), open));
    }

    /// <inheritdoc/>
    public ActionHandle AddFriend(string name, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.AddFriend");
        return Accept(new AddFriendTracker(NewHandle(ActionKind.AddFriend, source, "AddFriend name=" + name), name));
    }

    /// <inheritdoc/>
    public ActionHandle RemoveFriend(uint friendId, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.RemoveFriend");
        return Accept(new RemoveFriendTracker(NewHandle(ActionKind.RemoveFriend, source, "RemoveFriend id=" + ActionText.Hex(friendId)), friendId));
    }

    /// <inheritdoc/>
    public ActionHandle RemoveAllFriends(ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.RemoveAllFriends");
        return Accept(new RemoveAllFriendsTracker(NewHandle(ActionKind.RemoveAllFriends, source, "RemoveAllFriends")));
    }

    // Secure trade (Trackers/TradeTrackers.cs).

    /// <inheritdoc/>
    public ActionHandle OpenTrade(uint partner, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.OpenTrade");
        return Accept(new OpenTradeTracker(NewHandle(ActionKind.OpenTrade, source, "OpenTrade partner=" + ActionText.Hex(partner)), partner));
    }

    /// <inheritdoc/>
    public ActionHandle AddToTrade(uint item, uint slot = 0, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.AddToTrade");
        return Accept(new AddToTradeTracker(NewHandle(ActionKind.AddToTrade, source, "AddToTrade item=" + ActionText.Hex(item) + " slot=" + slot), item, slot));
    }

    /// <inheritdoc/>
    public ActionHandle AcceptTrade(ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.AcceptTrade");
        return Accept(new AcceptTradeTracker(NewHandle(ActionKind.AcceptTrade, source, "AcceptTrade")));
    }

    /// <inheritdoc/>
    public ActionHandle DeclineTrade(ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.DeclineTrade");
        return Accept(new TradeStepTracker(NewHandle(ActionKind.DeclineTrade, source, "DeclineTrade"), ActionKind.DeclineTrade));
    }

    /// <inheritdoc/>
    public ActionHandle ResetTrade(ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.ResetTrade");
        return Accept(new TradeStepTracker(NewHandle(ActionKind.ResetTrade, source, "ResetTrade"), ActionKind.ResetTrade));
    }

    /// <inheritdoc/>
    public ActionHandle CloseTrade(ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.CloseTrade");
        return Accept(new TradeStepTracker(NewHandle(ActionKind.CloseTrade, source, "CloseTrade"), ActionKind.CloseTrade));
    }

    /// <inheritdoc/>
    public ActionHandle FinishBarber(in BarberIds appearance, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.FinishBarber");
        return Accept(new FinishBarberTracker(NewHandle(ActionKind.FinishBarber, source, $"FinishBarber setup=0x{appearance.SetupId:X8}"), appearance));
    }

    /// <inheritdoc/>
    public ActionHandle ChessJoin(uint board, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.ChessJoin");
        return Accept(new ChessJoinTracker(NewHandle(ActionKind.ChessJoin, source, "ChessJoin board=" + ActionText.Hex(board)), board));
    }

    /// <inheritdoc/>
    public ActionHandle ChessMove(int x0, int y0, int x1, int y1, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.ChessMove");
        return Accept(new ChessMoveTracker(NewHandle(ActionKind.ChessMove, source, $"ChessMove from={x0},{y0} to={x1},{y1}"), x0, y0, x1, y1));
    }

    /// <inheritdoc/>
    public ActionHandle ChessMovePass(ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.ChessMovePass");
        return Accept(new ChessSignalTracker(NewHandle(ActionKind.ChessMovePass, source, "ChessMovePass"), Lifestone.Net.Messages.GameActionTypes.ChessMovePass, false));
    }

    /// <inheritdoc/>
    public ActionHandle ChessQuit(ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.ChessQuit");
        return Accept(new ChessSignalTracker(NewHandle(ActionKind.ChessQuit, source, "ChessQuit"), Lifestone.Net.Messages.GameActionTypes.ChessQuit, false));
    }

    /// <inheritdoc/>
    public ActionHandle ChessStalemate(bool on, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.ChessStalemate");
        return Accept(new ChessSignalTracker(NewHandle(ActionKind.ChessStalemate, source, "ChessStalemate on=" + (on ? 1 : 0)), Lifestone.Net.Messages.GameActionTypes.ChessStalemate, on));
    }

    /// <inheritdoc/>
    public ActionHandle FriendsOld(ActionSource source = ActionSource.Ui)
    {
        CheckThread("IActionApi.FriendsOld");
        return Accept(new FriendsOldTracker(NewHandle(ActionKind.FriendsOld, source, "FriendsOld command=0")));
    }

    /// <inheritdoc/>
    public ActionHandle RecallMarketplace(ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.RecallMarketplace");
        return Accept(new RecallTracker(NewHandle(ActionKind.RecallMarketplace, source, "RecallMarketplace"), marketplace: true));
    }

    /// <inheritdoc/>
    public ActionHandle Emote(string text, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.Emote");
        var handle = NewHandle(ActionKind.Emote, source, "Emote (" + ActionText.Count((text ?? string.Empty).Length) + " characters)");
        return Accept(new EmoteTracker(handle, text ?? string.Empty), string.IsNullOrWhiteSpace(text) ? Refused("nothing to emote") : null);
    }

    /// <inheritdoc/>
    public ActionHandle SetAfk(bool afk, string? message, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.SetAfk");
        var handle = NewHandle(ActionKind.SetAfk, source, "SetAfk afk=" + (afk ? 1 : 0) + (afk && message is not null ? " with a message" : string.Empty));
        return Accept(new SetAfkTracker(handle, afk, message));
    }

    /// <inheritdoc/>
    public ActionHandle SetAfkMessage(string message, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.SetAfkMessage");
        var handle = NewHandle(ActionKind.SetAfk, source, "SetAfkMessage (" + ActionText.Count((message ?? string.Empty).Length) + " characters)");
        return Accept(new SetAfkMessageTracker(handle, message ?? string.Empty));
    }

    /// <inheritdoc/>
    public ActionHandle Quit(ActionSource source)
    {
        CheckThread("IActionApi.Quit");
        if (State.Phase == SessionPhase.InWorld && !_quitting)
        {
            // The epilogue's gmEpilogueUI calls CPlayerSystem::LogOffCharacter(1) (11.6096 0x005642C0), which saves the player module before it ends the session: what the saves queue
            // goes out ahead of the quit instead of being cancelled with the rest (DispatchQuit).
            var before = _queued.Count;
            foreach (var save in _logOffSaves.ToArray())
            {
                save();
            }

            for (var i = before; i < _queued.Count; i++)
            {
                _quitSaves.Add(_queued[i]);
            }
        }

        return Accept(new QuitTracker(NewHandle(ActionKind.Quit, source, "Quit")));
    }

    /// <summary>
    /// Runs the action layer for one tick (see the remarks for the order). The session calls it from
    /// <c>GameSession.Tick</c>, after the reducer took the tick's messages.
    /// </summary>
    /// <param name="frameTime">The tick's frame time (the host's frame clock), for <see cref="LogOffRequested"/> and the jump bar.</param>
    internal void Update(double frameTime)
    {
        CheckThread("ActionApi.Update");
        if (_updating)
        {
            throw new InvalidOperationException("the Action API's update was re-entered (a continuation ticked the session)");
        }

        _updating = true;
        try
        {
            FrameTime = frameTime;
            if (_killSwitchRequest is { } reason)
            {
                _killSwitchRequest = null;
                if (!_killSwitch)
                {
                    Engage(reason);
                }
            }

            var now = Clock.Now;
            ResolveObserved();
            ExpireTimeouts(now);
            Tools.Update(); // the gear spawn's next merge, queued here so this tick's dispatch sends it
            QueryHouseAtSetup(); // the player's setup's HouseQuery, queued here so this tick's dispatch sends it
            _shortcutEvictions.Flush(this); // a row whose item left goes first: an add for its slot queued in the same update must find the slot already freed on the server (3.2-R2)
            UpdateHands(now);
            Dispatch(now);
            PlayerRules.Update(); // M6 15: the adds asked before this dispatch are out; the held drinks with no shortcut get one
            ResolveObserved();
            CompletePending();
            _shortcutEvictions.Flush(this);
        }
        finally
        {
            _updating = false;
        }
    }

    /// <inheritdoc/>
    public bool Withdraw(ActionHandle handle, string why)
    {
        CheckThread("IActionApi.Withdraw");
        ArgumentNullException.ThrowIfNull(handle);
        for (var i = 0; i < _queued.Count; i++)
        {
            var tracker = _queued[i];
            if (tracker.Handle != handle || tracker.State != TrackerState.Queued)
            {
                continue;
            }

            var outcome = new ActionOutcome(ActionOutcomeKind.Cancelled, 0, "withdrawn before it was sent: " + why);
            if (_updating)
            {
                tracker.State = TrackerState.Done;
                _completing.Add((tracker, outcome)); // a continuation's withdraw completes in this update's last step
            }
            else
            {
                Complete(tracker, outcome);
                Compact();
            }

            return true;
        }

        return false;
    }

    /// <summary>
    /// Cancels every action waiting or in flight with <paramref name="reason"/> (<see cref="ActionOutcomeKind.Cancelled"/>):
    /// the session ended or was reset.
    /// </summary>
    internal void CancelAll(string reason)
    {
        var cancelled = new ActionOutcome(ActionOutcomeKind.Cancelled, 0, reason);
        CancelIn(_queued, TrackerState.Queued, cancelled);
        CancelIn(_inFlight, TrackerState.InFlight, cancelled);
        _laneHolds.Clear();
        _owedUseDones.Clear();
        _shortcutEvictions.Clear();

        // Settled but not completed yet (outside an update this is empty): they complete with what they settled on.
        for (var i = 0; i < _completing.Count; i++)
        {
            var (tracker, outcome) = _completing[i];
            Complete(tracker, outcome);
        }

        _completing.Clear();
        if (!_updating)
        {
            Compact();
        }
    }

    /// <summary>
    /// After a reconnect: every pending action is cancelled, the rate limits refill, and what the server said about the
    /// tools and the arrivals is forgotten. The movement controller stays bound.
    /// </summary>
    internal void Reset()
    {
        CancelAll("the session was reset (reconnect)");
        foreach (var limiter in _limiters)
        {
            limiter?.Reset();
        }

        _quitting = false;
        _arrival = 0;
        _loginCompleteArrival = 0;
        _killSwitchRequest = null;
        _movement.Reset();
        Tools.Reset();
        PlayerRules.Reset();
    }

    /// <summary>
    /// Ends the Action API with its session: every pending action is cancelled (on the calling thread, as the session's
    /// <c>Dispose</c> allows), later calls complete as cancelled, and the tool replies stop being routed here.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        CancelAll("the session ended");
        if (_reducer.ToolReplyRouted == OnToolReply)
        {
            _reducer.ToolReplyRouted = null;
        }
    }

    /// <summary>
    /// Applies a recorded notice of the Action API's own (<see cref="ActionNotices"/>; a replay): it publishes again what
    /// the Action API published live.
    /// </summary>
    /// <exception cref="InvalidDataException">The code is not one the Action API knows.</exception>
    internal void ApplyRecordedNotice(in RecordingNotice notice) => ActionNotices.Publish(_bus, notice, FrameTime);

    /// <summary>Throws when called off the session's game thread (once the session is bound).</summary>
    internal void CheckThread(string member) => _thread?.Check(member);

    /// <summary>The next handle id (rising from 1; actions, tools and intents share it).</summary>
    internal long NextId() => ++_nextId;

    /// <summary>A queued handle with the next id.</summary>
    internal ActionHandle NewHandle(ActionKind kind, ActionSource source, string summary) => new(NextId(), kind, source, summary, Clock.Now);

    /// <summary>
    /// Accepts <paramref name="tracker"/>: runs the call-time checks (see the class remarks), completing the handle when
    /// one applies, and otherwise queues it, or with <paramref name="now"/> sends it at once (a local action).
    /// </summary>
    /// <param name="tracker">The action.</param>
    /// <param name="early">An outcome decided by the caller (bad arguments, a loud stub), applied after the kill switch.</param>
    /// <param name="now">True to dispatch it now instead of queueing it.</param>
    /// <param name="loopbackChecked">True when the caller already applied the loopback gate (the tools).</param>
    internal ActionHandle Accept(ActionTracker tracker, ActionOutcome? early = null, bool now = false, bool loopbackChecked = false)
    {
        var handle = tracker.Handle;
        if (_disposed)
        {
            return CompleteNow(tracker, new ActionOutcome(ActionOutcomeKind.Cancelled, 0, "the session ended"));
        }

        var automation = handle.Source == ActionSource.Automation;
        if (automation)
        {
            PlayerRules.AutomationSeen(); // M6 15: while the automation is at work its drinks are kept on the shortcut bar
        }

        if (automation && _killSwitch)
        {
            return CompleteNow(tracker, Refused(KillSwitchRefusal));
        }

        if (early is { } decided)
        {
            return CompleteNow(tracker, decided);
        }

        if (automation && !loopbackChecked && !CheckLoopback("IActionApi." + handle.Kind + " (automation)", out var refusal))
        {
            return CompleteNow(tracker, Refused(refusal));
        }

        if (automation && DryRun)
        {
            var offline = IsOffline && tracker.NeedsSession ? " (offline: nothing could be sent)" : string.Empty;
            Log.Info(SessionLog.Category, "dry run: " + handle.Summary + ": would send " + tracker.WouldSend + offline);
            return CompleteNow(tracker, new ActionOutcome(ActionOutcomeKind.DryRun, 0, "would send " + tracker.WouldSend));
        }

        if (IsOffline && tracker.NeedsSession && LocalSession(tracker) is null)
        {
            return CompleteNow(tracker, Refused(OfflineRefusal));
        }

        tracker.Accepted(this); // M5 7 D141: what the before-check compares with at the action's turn (an object seen now and gone then)
        if (now)
        {
            if (tracker.CheckRefusal(this) is { } notNow)
            {
                return CompleteNow(tracker, Refused(notNow, tracker.RefusalReason));
            }

            tracker.State = TrackerState.InFlight;
            return CompleteNow(tracker, SendGuarded(tracker, null) ?? Refused("TODO(state): a local action did not complete at once"));
        }

        _queued.Add(tracker);
        return handle;
    }

    /// <summary>
    /// The offline stand-in responder's network-session face when this is an offline session that opted in and <paramref name="tracker"/>'s
    /// action is one it answers (delete, restore, create); null otherwise, so every other offline action stays refused and a live
    /// session never reaches it.
    /// </summary>
    private IAcSession? LocalSession(ActionTracker tracker) =>
        Link is null && _reducer.LocalResponder is { } responder && responder.Handles(tracker.Handle.Kind) ? responder.Session : null;

    /// <summary>True for an offline session whose stand-in answers the world's actions (the play-mode checks: tools, Use, log off), so the tools work there.</summary>
    internal bool StandInAnswersWorld => Link is null && _reducer.LocalResponder is { World: not null };

    /// <summary>
    /// The loopback gate for automation and the tools (A0's R1, S8): true when the server is a loopback endpoint (always
    /// offline); otherwise one WARNING naming <paramref name="runner"/> and false with the reason.
    /// </summary>
    internal bool CheckLoopback(string runner, [NotNullWhen(false)] out string? refusal)
    {
        refusal = null;
        if (_serverIsLoopback)
        {
            return true;
        }

        if (!LoopbackGate.TryRequire(Link!.Server, runner, Log, out _, out refusal))
        {
            return false;
        }

        // Unreachable: the gate's rule and IsAllowed are the same rule.
        refusal = "TODO(state): the loopback gate disagreed with itself";
        Log.Error(SessionLog.Category, refusal);
        return false;
    }

    /// <summary>Applies a local change through the reducer (a <see cref="SessionNotices"/> code), so the recording keeps it.</summary>
    internal void ApplyLocal(ushort code, uint value = 0, string? text = null) => _reducer.ApplyLocal(new RecordingNotice(code, value, text));

    /// <summary>
    /// Publishes <see cref="LogOffRequested"/> with the frame time, after recording notice
    /// <see cref="ActionNotices.LogOffRequested"/> so a replay publishes it again.
    /// </summary>
    internal void PublishLogOffRequested(bool playerKillerDelay)
    {
        _reducer.Recorder?.Notice(Clock.Now, new RecordingNotice(ActionNotices.LogOffRequested, playerKillerDelay ? 1u : 0u, null));
        _bus.Publish(new LogOffRequested(FrameTime, playerKillerDelay));
    }

    /// <summary>M6 15: true while a cast of <paramref name="spellId"/> waits for its turn (asked, not sent yet): the player's rule does not take that spell off its bar under it.</summary>
    internal bool CastWaiting(uint spellId)
    {
        for (var i = 0; i < _queued.Count; i++)
        {
            if (_queued[i] is CastTracker { State: TrackerState.Queued } cast && cast.SpellId == spellId)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>M6 15: publishes <see cref="SpellBarCast"/>: the automation's cast went out from this bar and position (the spellcasting panel shows the tab and selects the spell).</summary>
    internal void PublishSpellBarCast(uint spellId, int bar, int index) => _bus.Publish(new SpellBarCast(spellId, bar, index));

    /// <summary>Publishes <see cref="SpellCastSent"/>: a cast went out.</summary>
    internal void PublishCastSent(uint spellId, uint target, ActionSource source) => _bus.Publish(new SpellCastSent(spellId, target, source));

    /// <summary>Publishes <see cref="SpellFizzled"/>: the cast in flight fizzled.</summary>
    internal void PublishFizzled(uint spellId) => _bus.Publish(new SpellFizzled(spellId));

    /// <summary>The bound controller's jump bar began or ended (<see cref="JumpBarChanged"/>; <see cref="MoveIntents"/>).</summary>
    internal void PublishJumpBar(bool charging, bool rebound) => _bus.Publish(new JumpBarChanged(charging, rebound, FrameTime));

    /// <summary>M6 15: publishes <see cref="ShortcutUsed"/>: the automation's drink went out as the use of this slot's item (the toolbar shows the slot busy until the action completes).</summary>
    internal void PublishShortcutUsed(int slot, uint item, ActionHandle action) => _bus.Publish(new ShortcutUsed(slot, item, action));

    private void OnShortcutsForRules(in ShortcutsChanged e) => PlayerRules.Touch();

    /// <summary>Publishes <see cref="ToolsUnavailable"/> for a reason the reducer does not see (a non-loopback server).</summary>
    internal void PublishToolsUnavailable(ToolAvailability availability, string reason) => _bus.Publish(new ToolsUnavailable(availability, reason));

    private bool _giveChainNoted;

    /// <summary>Logs the give-chain note once per session, the first time a give holds the Inventory lane after its confirmation (2.1-R7).</summary>
    internal void NoteGiveChain()
    {
        if (_giveChainNoted)
        {
            return;
        }

        _giveChainNoted = true;
        Log.Warn(SessionLog.Category, "give-chain: a give holds the Inventory lane for " + ActionText.Count((long)(ActionPolicy.BusyChainGiveSeconds * 1000)) + " ms after its confirmation, the cautious reading: ACE sets no busy state for a give (Player_Inventory.cs HandleActionGiveObjectRequest sets no IsBusy; only StartPickup does, :762)");
    }

    /// <summary>LoginComplete went out for the current arrival.</summary>
    internal void MarkLoginCompleteSent()
    {
        _loginCompleteArrival = _arrival;
        if (_teleportAwaitsLoginComplete)
        {
            _teleportAwaitsLoginComplete = false;
            _teleportQuietUntil = Clock.Now + ActionPolicy.LoginCompleteBusyMarginSeconds;
        }
    }

    /// <summary>
    /// Asks for the kill switch at the start of the next update (a server reply must not complete handles during the
    /// reducer's dispatch). The first reason wins.
    /// </summary>
    internal void RequestKillSwitch(string reason) => _killSwitchRequest ??= reason;

    private static ActionOutcome Refused(string why) => new(ActionOutcomeKind.Refused, 0, why);

    // M5 7 D141: a tracker's before-check refusal carries the reason it named.
    private static ActionOutcome Refused(string why, ActionReason reason) => new(ActionOutcomeKind.Refused, 0, why, reason);

    private static int CountIn(List<ActionTracker> list, TrackerState state)
    {
        var count = 0;
        foreach (var tracker in list)
        {
            if (tracker.State == state)
            {
                count++;
            }
        }

        return count;
    }

    private void Engage(string reason)
    {
        _killSwitch = true;
        _actionLog.Touch(); // the inspector shows it
        var cancelled = new ActionOutcome(ActionOutcomeKind.Cancelled, 0, KillSwitchRefusal);
        var count = 0;
        for (var i = 0; i < _queued.Count; i++)
        {
            // An index loop: a completion runs continuations, which may queue new actions.
            var tracker = _queued[i];
            if (tracker.State == TrackerState.Queued && tracker.Handle.Source == ActionSource.Automation)
            {
                Complete(tracker, cancelled);
                count++;
            }
        }

        var released = Move.ReleaseAutomation();
        Log.Warn(
            SessionLog.Category,
            "kill switch on: " + reason + "; automation actions are refused",
            new LogField("cancelled", count),
            new LogField("movementReleased", released));
    }

    /// <summary>
    /// M5 7 D145 (/stop): cancels every automation action still waiting in its lane (<see cref="ActionOutcomeKind.Cancelled"/> with <paramref name="reason"/>), as the kill switch does, without turning the switch on: the autopilot
    /// stood down and the person's own actions go on being accepted. An action already sent is left to finish (it cannot be called back). Returns how many were cancelled.
    /// </summary>
    internal int CancelQueuedAutomation(string reason)
    {
        var cancelled = new ActionOutcome(ActionOutcomeKind.Cancelled, 0, reason);
        var count = 0;
        var queued = _queued.Count;
        for (var i = 0; i < queued; i++)
        {
            // An index loop over the actions there now: a completion runs continuations, which may queue new actions (counted by QueuedAutomation after).
            var tracker = _queued[i];
            if (tracker.State == TrackerState.Queued && tracker.Handle.Source == ActionSource.Automation)
            {
                Complete(tracker, cancelled);
                count++;
            }
        }

        if (!_updating)
        {
            Compact();
        }

        return count;
    }

    /// <summary>M5 7 D145: the automation actions waiting in their lanes now (the check after a /stop: none should be left).</summary>
    internal int QueuedAutomation
    {
        get
        {
            var n = 0;
            foreach (var tracker in _queued)
            {
                if (tracker.State == TrackerState.Queued && tracker.Handle.Source == ActionSource.Automation)
                {
                    n++;
                }
            }

            return n;
        }
    }

    private ActionHandle CompleteNow(ActionTracker tracker, ActionOutcome outcome)
    {
        Complete(tracker, outcome);
        return tracker.Handle;
    }

    /// <summary>Completes a tracker's handle: the action log, the log line, then the handle (its continuations run now).</summary>
    private void Complete(ActionTracker tracker, ActionOutcome outcome)
    {
        tracker.State = TrackerState.Done;
        var handle = tracker.Handle;
        _attackSends.Remove(handle); // an attack completed without ever being sent (refused later, cancelled) publishes nothing
        if (handle.IsCompleted)
        {
            return;
        }

        if (outcome.Kind == ActionOutcomeKind.ServerError && outcome.Reason == ActionReason.None && ActionReasons.FromCode(outcome.Code) is var typed and not ActionReason.None)
        {
            outcome = outcome with { Reason = typed }; // M5 7 D141: a server code with one meaning is typed for every action, whatever its tracker
        }

        var now = Clock.Now;
        _actionLog.Add(new ActionLogEntry(handle.Id, handle.Kind, handle.Source, handle.Summary, outcome, handle.QueuedAt, now, tracker.RateLimited));
        if (tracker is CastTracker cast && handle.SentAt is { } sent && CastRanToItsAnswer(in outcome))
        {
            CastAnswers.Note(cast.SpellId, now - sent); // M6 sprint (m6-cast-wait): the spell's own answer time, sent to answered
        }

        var line = "action #" + ActionText.Count(handle.Id) + " " + handle.Kind + " (" + handle.Source + ") " + outcome.Kind + ": " + handle.Summary +
            (outcome.Detail is null ? string.Empty : ": " + outcome.Detail) +
            (outcome.Reason == ActionReason.None ? string.Empty : " [reason=" + outcome.Reason + "]"); // M5 7 D141: the typed reason, for the log's grep
        var milliseconds = Math.Round((now - handle.QueuedAt) * 1000.0, 1);
        switch (outcome.Kind)
        {
            case ActionOutcomeKind.NotImplemented:
                Log.Error(SessionLog.Category, line, new LogField("source", handle.Source), new LogField("ms", milliseconds));
                break;
            case ActionOutcomeKind.TimedOut:
                Log.Warn(SessionLog.Category, line, new LogField("source", handle.Source), new LogField("ms", milliseconds));
                break;
            default:
                Log.Info(SessionLog.Category, line, new LogField("source", handle.Source), new LogField("ms", milliseconds));
                break;
        }

        tracker.CompleteHandle(outcome, now, _onHandlerError);
    }

    /// <summary>
    /// M6 sprint (m6-cast-wait): an outcome that ends a cast ACE ran through (its effect, its UseDone, a fizzle at the release, the effect missing at the end), not one refused before the wind-up (mana, components, busy, the
    /// target gone) or never answered.
    /// </summary>
    private static bool CastRanToItsAnswer(in ActionOutcome outcome) => outcome.Kind switch
    {
        ActionOutcomeKind.Confirmed or ActionOutcomeKind.Sent => true,
        ActionOutcomeKind.ServerError => outcome.Code is 0 or CastTracker.FizzleCode,
        _ => false,
    };

    private void OnHandlerError(ActionHandle handle, Exception e) =>
        Log.Error(SessionLog.Category, $"a Completed handler of action #{handle.Id} threw {e.GetType().Name}: {e.Message}");

    /// <summary>Step 1: trackers in flight whose confirmation (or error) was observed are handed to the completion step.</summary>
    private void ResolveObserved()
    {
        for (var i = 0; i < _inFlight.Count; i++)
        {
            var tracker = _inFlight[i];
            if (tracker.State != TrackerState.InFlight)
            {
                continue;
            }

            if (tracker.Resolution is null)
            {
                tracker.Poll(this);
            }

            if (tracker.Resolution is null && State.Phase == SessionPhase.Failed)
            {
                // A failure reported without its reason, or raised by the send itself before the tracker listened.
                tracker.Resolve(tracker.SessionFailed(State.Failure));
            }

            if (tracker.Resolution is { } outcome)
            {
                tracker.State = TrackerState.Done;
                if (tracker.HoldsLane)
                {
                    _laneHolds.Add(tracker);
                }

                _completing.Add((tracker, tracker.Finish(outcome)));
            }
        }

        Compact();
    }

    /// <summary>Step 2: trackers in flight past their timeout end as timed out.</summary>
    private void ExpireTimeouts(double now)
    {
        // A held lane is let go at the tracker's timeout, counted from the send, when the server never ended the action.
        // ACE's UseDone for it may still arrive: it is owed, and dropped within OwedUseDoneWindowSeconds, not taken by the next action.
        // An index loop, not RemoveAll with a lambda: this runs every tick and a closure over now and this would allocate each time (the retail-ui idle-frame check).
        for (var i = _laneHolds.Count - 1; i >= 0; i--)
        {
            var hold = _laneHolds[i];
            var timedOut = hold.Handle.SentAt is not { } heldSince || now - heldSince >= hold.TimeoutSeconds;
            if (!hold.HoldsLane)
            {
                if (hold.AwaitsUseDone)
                {
                    // M6 14 recall unblock: a hold its own rule ended before ACE's UseDone (an opened container whose view was closed): named; nothing is owed (ACE sent the open's UseDone right behind its 0196).
                    Log.Info(SessionLog.Category, "the " + hold.Lane + " lane hold of #" + ActionText.Count(hold.Handle.Id) + " " + hold.Handle.Kind + " ended before ACE's UseDone came" +
                        (hold.Handle.Kind == ActionKind.OpenContainer ? ": its container's view was closed" : string.Empty) + "; none is owed (m6-owed-usedone)");
                }

                _laneHolds.RemoveAt(i);
            }
            else if (timedOut || hold.HoldBoundPassed(now))
            {
                if (hold.ConsumesUseDone) // an item move holds the lane but takes no UseDone, so none is owed for it (2.1-R9)
                {
                    EndedWithoutUseDone(hold, now, timedOut ? "its hold was let go at its timeout" : "its hold was let go at its own bound");
                }

                _laneHolds.RemoveAt(i);
            }
        }

        foreach (var tracker in _inFlight)
        {
            if (tracker.State == TrackerState.InFlight && tracker.Handle.SentAt is { } sent && now - sent >= tracker.TimeoutSeconds)
            {
                if (tracker.ConsumesUseDone)
                {
                    EndedWithoutUseDone(tracker, now, "it timed out");
                }

                tracker.State = TrackerState.Done;
                tracker.OnTimedOut(this);
                _completing.Add((tracker, new ActionOutcome(
                    ActionOutcomeKind.TimedOut,
                    0,
                    "no confirmation within " + ActionText.Count((long)tracker.TimeoutSeconds) + " s")));
            }
        }

        Compact();
    }

    /// <summary>Step 3: queued actions go out in call order, a quit first, within the lanes' rules.</summary>
    private void Dispatch(double now)
    {
        Array.Clear(_laneWaiting);
        var count = _queued.Count;
        for (var i = 0; i < count && i < _queued.Count; i++)
        {
            if (_queued[i] is QuitTracker { State: TrackerState.Queued } quit)
            {
                DispatchQuit(quit, now);
            }
        }

        for (var i = 0; i < count && i < _queued.Count; i++)
        {
            var tracker = _queued[i];
            if (tracker.State != TrackerState.Queued)
            {
                continue;
            }

            var lane = (int)tracker.Lane;
            if (_laneWaiting[lane])
            {
                continue;
            }

            if ((tracker.Lane is ActionLane.Session or ActionLane.Stats or ActionLane.Magic or ActionLane.Inventory or ActionLane.Attack or ActionLane.Heal) && LaneActionInFlight(tracker.Lane))
            {
                _laneWaiting[lane] = true;
                continue;
            }

            if (tracker.ConsumesUseDone && UseDoneAmbiguous(tracker))
            {
                // A Use and a Cast are never out together: ACE's UseDone names no request (M3 1.2 fix R1).
                _laneWaiting[lane] = true;
                continue;
            }

            if (tracker.CheckRefusal(this) is { } refusal)
            {
                tracker.State = TrackerState.Done;
                _completing.Add((tracker, Refused(refusal, tracker.RefusalReason)));
                continue;
            }

            if (tracker.WaitReason(this) is not null)
            {
                if (tracker.Lane is ActionLane.Inventory or ActionLane.Magic)
                {
                    _laneWaiting[lane] = true; // moves, and casts and stance changes, leave in call order: a later one does not pass the one that waits
                }

                continue;
            }

            if (_limiters[lane] is { } limiter && !limiter.TryTake(now))
            {
                tracker.RateLimited = true;
                _laneWaiting[lane] = true;
                continue;
            }

            Send(tracker, now);
        }

        Compact();
    }

    private void DispatchQuit(QuitTracker quit, double now)
    {
        if (_quitting)
        {
            quit.State = TrackerState.Done;
            _completing.Add((quit, Refused("the session is already quitting")));
            return;
        }

        if (quit.Refusal(this) is { } refusal)
        {
            quit.State = TrackerState.Done;
            _completing.Add((quit, Refused(refusal)));
            return;
        }

        _quitting = true;
        foreach (var save in _quitSaves)
        {
            if (save.State != TrackerState.Queued)
            {
                continue;
            }

            if (save.CheckRefusal(this) is { } saveRefusal)
            {
                save.State = TrackerState.Done;
                _completing.Add((save, Refused(saveRefusal, save.RefusalReason)));
                continue;
            }

            Send(save, now); // the log off's save goes first, past the lane's rate as the quit itself does
        }

        _quitSaves.Clear();
        var cancelled = new ActionOutcome(ActionOutcomeKind.Cancelled, 0, "the session is quitting");
        foreach (var tracker in _queued)
        {
            if (tracker != quit && tracker.State == TrackerState.Queued)
            {
                tracker.State = TrackerState.Done;
                _completing.Add((tracker, cancelled));
            }
        }

        foreach (var tracker in _inFlight)
        {
            if (tracker.State == TrackerState.InFlight)
            {
                tracker.State = TrackerState.Done;
                _completing.Add((tracker, cancelled));
            }
        }

        _laneHolds.Clear();
        _owedUseDones.Clear();
        Send(quit, now);
    }

    /// <summary>
    /// True when an action that ends with ACE's UseDone, of another lane than <paramref name="candidate"/>'s, is in flight or holds its lane. The UseDone carries no request id, so the Use lane and a Cast wait for each other
    /// (several Uses may be out together: ACE answers them in order). M3 1.2 fix R1; chosen over "the first sent takes it" because a cast's own UseDone comes seconds after its effect, and a Use sent in that window could not
    /// be told from the cast's end.
    /// </summary>
    private bool UseDoneAmbiguous(ActionTracker candidate)
    {
        foreach (var hold in _laneHolds)
        {
            if (hold.ConsumesUseDone && hold.HoldsLane && hold.Lane != candidate.Lane)
            {
                return true;
            }
        }

        foreach (var tracker in _inFlight)
        {
            if (tracker.State == TrackerState.InFlight && tracker.ConsumesUseDone && tracker.Lane != candidate.Lane)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>A UseDone an action that ended without one may still be sent: who owes it, since when, and until when one arriving is dropped for it.</summary>
    private readonly record struct OwedUseDone(long ActionId, ActionKind Kind, double Since, double Until);

    /// <summary>
    /// An action that ends with ACE's UseDone ended without its outcome or its hold's end (<paramref name="how"/>). ACE's UseDone for it may still come: it is owed, and dropped within <see cref="OwedUseDoneWindowSeconds"/>
    /// (M3 1.2 fix R1), unless the action took its UseDone already, or an owed UseDone was paid while it waited (the cascade guard): then none is owed (M6 14 recall unblock, m6-owed-usedone). Every case is one log line.
    /// </summary>
    private void EndedWithoutUseDone(ActionTracker tracker, double now, string how)
    {
        var who = "#" + ActionText.Count(tracker.Handle.Id) + " " + tracker.Handle.Kind;
        if (!tracker.AwaitsUseDone)
        {
            Log.Info(SessionLog.Category, who + " ended (" + how + ") after it took its UseDone: none is owed (m6-owed-usedone)");
            return;
        }

        if (tracker.UseDoneDebtPaid)
        {
            Log.Warn(SessionLog.Category, who + " ended (" + how + ") without its UseDone, but a UseDone that came while it waited paid an older action's debt and may have been this one's: none is owed, so the next action's UseDone is not dropped too (the cascade guard, m6-owed-usedone)");
            return;
        }

        _owedUseDones.Add(new OwedUseDone(tracker.Handle.Id, tracker.Handle.Kind, now, now + OwedUseDoneWindowSeconds));
        Log.Info(SessionLog.Category, string.Create(CultureInfo.InvariantCulture, $"{who} ended ({how}) without its UseDone: one is owed for {OwedUseDoneWindowSeconds:0} s (dropped if it comes, unless an action sent after it claims it; M3 1.2 fix R1, m6-owed-usedone)"));
    }

    /// <summary>True when an action of a serialised lane (Session, Stats, Magic, Inventory) is in flight, or its lane is held (a cast not yet ended by the server).</summary>
    private bool LaneActionInFlight(ActionLane lane)
    {
        foreach (var hold in _laneHolds)
        {
            if (hold.Lane == lane && hold.HoldsLane)
            {
                return true;
            }
        }

        foreach (var tracker in _inFlight)
        {
            if (tracker.State == TrackerState.InFlight && tracker.Lane == lane)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Sends <paramref name="tracker"/>: in flight before the send (so a failure the send raises at once is observed),
    /// completed at once for an immediate outcome or a refused send.
    /// </summary>
    private void Send(ActionTracker tracker, double now)
    {
        IAcSession? session = null;
        if (tracker.NeedsSession)
        {
            session = Link is null ? LocalSession(tracker) : Link.Session;
            if (session is null)
            {
                tracker.State = TrackerState.Done;
                _completing.Add((tracker, Refused("there is no network session")));
                return;
            }
        }

        tracker.State = TrackerState.InFlight;
        _inFlight.Add(tracker);
        var immediate = SendGuarded(tracker, session);
        if (immediate is { } outcome)
        {
            if (outcome.Kind == ActionOutcomeKind.Sent)
            {
                tracker.Handle.MarkSent(now);
            }

            tracker.State = TrackerState.Done;
            _completing.Add((tracker, outcome));
        }
        else
        {
            tracker.Handle.MarkSent(now);
        }
    }

    /// <summary>The tracker's send, with net's exceptions as outcomes: a refused send, a closed session, a net loud stub.</summary>
    private ActionOutcome? SendGuarded(ActionTracker tracker, IAcSession? session)
    {
        try
        {
            var outcome = tracker.Send(session, this);
            if (_attackSends.Remove(tracker.Handle, out var sent))
            {
                _bus.Publish(sent with { Time = FrameTime }); // the send reached the wire (Send did not throw): M4 1.3 s1
            }

            return outcome;
        }
        catch (ObjectDisposedException)
        {
            return new ActionOutcome(ActionOutcomeKind.Cancelled, 0, "the network session is closed");
        }
        catch (NotSupportedException e)
        {
            return new ActionOutcome(ActionOutcomeKind.NotImplemented, 0, e.Message);
        }
        catch (InvalidOperationException e)
        {
            return Refused("the network session refused it: " + e.Message);
        }
        catch (ArgumentException e)
        {
            return Refused(e.Message);
        }
    }

    /// <summary>Step 4: the handles of this update complete, in the order the steps settled them.</summary>
    private void CompletePending()
    {
        while (_completing.Count > 0)
        {
            (_completing, _completingSpare) = (_completingSpare, _completing);
            foreach (var (tracker, outcome) in _completingSpare)
            {
                Complete(tracker, outcome);
            }

            _completingSpare.Clear();
        }
    }

    private void CancelIn(List<ActionTracker> list, TrackerState state, ActionOutcome outcome)
    {
        // An index loop over the actions there now: a completion runs continuations, which may queue new actions, and
        // those are not cancelled with the old ones.
        var count = list.Count;
        for (var i = 0; i < count; i++)
        {
            var tracker = list[i];
            if (tracker.State == state)
            {
                Complete(tracker, outcome);
            }
        }
    }

    private void Compact()
    {
        _queued.RemoveAll(static t => t.State != TrackerState.Queued);
        _inFlight.RemoveAll(static t => t.State != TrackerState.InFlight);
        _laneHolds.RemoveAll(static t => !t.HoldsLane && !t.AwaitsUseDone); // M6 14: a hold that ended before its UseDone stays until ExpireTimeouts names it (every reader asks HoldsLane)
    }

    private void OnPhase(in SessionPhaseChanged e)
    {
        for (var i = 0; i < _inFlight.Count; i++)
        {
            if (_inFlight[i].State == TrackerState.InFlight)
            {
                _inFlight[i].OnPhase(in e, this);
            }
        }
    }

    private void OnCharacterList(in CharacterListChanged e)
    {
        for (var i = 0; i < _inFlight.Count; i++)
        {
            if (_inFlight[i].State == TrackerState.InFlight)
            {
                _inFlight[i].OnCharacterList(in e);
            }
        }
    }

    private void OnCreateResult(in CharacterCreateResult e)
    {
        for (var i = 0; i < _inFlight.Count; i++)
        {
            if (_inFlight[i].State == TrackerState.InFlight)
            {
                _inFlight[i].OnCreateResult(in e);
            }
        }
    }

    private void OnCharacterError(in CharacterErrorReceived e)
    {
        for (var i = 0; i < _inFlight.Count; i++)
        {
            if (_inFlight[i].State == TrackerState.InFlight)
            {
                _inFlight[i].OnCharacterError(in e);
            }
        }
    }

    private void OnTravel(in SelfTravelChanged e)
    {
        if (e.Travel is SelfTravel.Arriving or SelfTravel.TeleportArrived)
        {
            _arrival++;
        }

        if (e.Travel == SelfTravel.TeleportArrived)
        {
            _teleportArrivedAt = Clock.Now;
            _teleportAwaitsLoginComplete = true;
            _teleportCapLogged = false;
        }

        _movement.OnTravel(in e);
        for (var i = 0; i < _inFlight.Count; i++)
        {
            if (_inFlight[i].State == TrackerState.InFlight)
            {
                _inFlight[i].OnTravel(in e);
            }
        }

        if (_disposed)
        {
            return;
        }

        if (e.Previous == SelfTravel.NotInWorld && e.Travel == SelfTravel.Arriving)
        {
            Tools.OnEnteringWorld();
        }
        else if (e.Travel == SelfTravel.NotInWorld)
        {
            Tools.OnLeftWorld();
            _houseQueryOwed = false; // the next entry's setup asks again
            _houseQueried = false;
        }
    }

    /// <summary>
    /// Retail's house query at the player's setup: <c>CPlayerSystem::Handle_PlayerDescription</c> runs <c>CPlayerSystem::InitializePlayer</c> (11.6096 0x00564310) once per world entry, which ends with
    /// <c>CM_House::Event_QueryHouse</c> (0x006AB960), so the server says at once whether the player owns a house (HouseData 0x0225 or HouseStatus 0x0226) and the map page's house tab and marker have it. ACE sends
    /// the PlayerDescription with the player's PlayerCreate and CreateObject (<c>Player_Networking.SendSelf</c>), so the query waits for the world (<see cref="WorldTrackers.NotInWorld"/>) before it is asked.
    /// An offline stand-in that answers no world actions has no server to ask.
    /// </summary>
    private void QueryHouseAtSetup()
    {
        if (!_houseQueryOwed || WorldTrackers.NotInWorld(this) is not null)
        {
            return;
        }

        _houseQueryOwed = false;
        _houseQueried = true;
        if (IsOffline && !StandInAnswersWorld)
        {
            return;
        }

        QueryHouse(ActionSource.Client);
    }

    private void OnTeleport(in PlayerTeleportAnnounced e)
    {
        for (var i = 0; i < _inFlight.Count; i++)
        {
            if (_inFlight[i].State == TrackerState.InFlight)
            {
                _inFlight[i].OnTeleport(in e);
            }
        }
    }

    private void OnUseDone(in UseDone e)
    {
        // A UseDone owed by a cast or use that already ended (timed out, or its hold let go) is the late one: dropped, so it does not fail the action after it.
        var now = Clock.Now;
        for (var i = _owedUseDones.Count - 1; i >= 0; i--)
        {
            if (_owedUseDones[i].Until <= now)
            {
                _owedUseDones.RemoveAt(i);
            }
        }

        if (_owedUseDones.Count > 0 && OwedUseDoneTakes(in e, now))
        {
            return;
        }

        // A cast whose lane is held (its outcome is in) takes the server's end of the cast before any action in flight does.
        for (var i = 0; i < _laneHolds.Count; i++)
        {
            if (_laneHolds[i].HoldsLane && _laneHolds[i].OnUseDone(in e)) // M6 14: a hold that ended (a closed container's) takes no UseDone
            {
                _laneHolds[i].UseDoneTaken = true;
                NoteFreed(_laneHolds[i], in e, now);
                return;
            }
        }

        for (var i = 0; i < _inFlight.Count; i++)
        {
            var tracker = _inFlight[i];

            // A cast that settled in this tick but has not been handed to the hold yet (its effect and ACE's UseDone arrived together) still takes the UseDone.
            if (tracker.State == TrackerState.InFlight && (tracker.Resolution is null || tracker.HoldsLane) && tracker.OnUseDone(in e))
            {
                tracker.UseDoneTaken = true;
                NoteFreed(tracker, in e, now);
                return;
            }
        }
    }

    // A cast ACE ran to its end (UseDone 0): her hands were on it from the send to now (CastHandsNow's measured length).
    private void NoteFreed(ActionTracker tracker, in UseDone e, double now)
    {
        if (tracker is CastTracker cast && e.WeenieError == 0 && cast.Handle.SentAt is { } sent)
        {
            CastAnswers.NoteFreed(cast.SpellId, now - sent);
        }
    }

    /// <summary>
    /// M6 14 recall unblock (live 2026-11-14 17:25:09 to 17:32:21 UTC: one wrong debt dropped the next action's UseDone, that action timed out and owed one in turn, and 42 UseDones were dropped in seven minutes while
    /// every cast, drink and the recall waited behind the casualties, to her death). True when an owed UseDone takes this one (dropped, logged); false when it goes to the actions as ever:
    /// <list type="bullet">
    /// <item>a busy refusal (0x001D) is the answer to the action just sent, never a late end (<see cref="BusyUseDoneCode"/>);</item>
    /// <item>an action sent after a debt began, which the server has visibly answered (<see cref="ActionTracker.ClaimsUseDone"/>), voids that debt: ACE answers a player's actions in order and refuses or queues a new cast or use
    /// while busy, so the old action's UseDone, if ACE ever sent it, came before; the UseDone is the claimant's;</item>
    /// <item>else the oldest debt is paid, and every action still waiting for its own UseDone is marked (<see cref="ActionTracker.UseDoneDebtPaid"/>): if it then ends without one it owes none (the cascade guard).</item>
    /// </list>
    /// </summary>
    private bool OwedUseDoneTakes(in UseDone e, double now)
    {
        var oldest = _owedUseDones[0];
        if (e.WeenieError == BusyUseDoneCode)
        {
            Log.Info(SessionLog.Category, "a UseDone 0x001D (You're too busy) is the refusal of the action just sent, never a late end: #" + ActionText.Count(oldest.ActionId) + " " + oldest.Kind + "'s owed UseDone does not take it (m6-owed-usedone)");
            return false;
        }

        if (Claimant(oldest.Since) is { } claimant)
        {
            var voided = new System.Text.StringBuilder();
            for (var i = _owedUseDones.Count - 1; i >= 0; i--)
            {
                if (_owedUseDones[i].Since <= claimant.Handle.SentAt)
                {
                    voided.Insert(0, (voided.Length > 0 ? "#" + ActionText.Count(_owedUseDones[i].ActionId) + " " + _owedUseDones[i].Kind + ", " : "#" + ActionText.Count(_owedUseDones[i].ActionId) + " " + _owedUseDones[i].Kind));
                    _owedUseDones.RemoveAt(i);
                }
            }

            Log.Info(SessionLog.Category, "a UseDone (code " + e.WeenieError + ") is #" + ActionText.Count(claimant.Handle.Id) + " " + claimant.Handle.Kind + "'s own: the server answered it since its send, after the debt of " + voided +
                " began; ACE answers a player's actions in order, so that debt is void (m6-owed-usedone)");
            return false;
        }

        _owedUseDones.RemoveAt(0);
        var waiting = MarkDebtPaid();
        Log.Info(SessionLog.Category, string.Create(CultureInfo.InvariantCulture, $"a late UseDone 0x01C7 (code {e.WeenieError}) belongs to an action that already ended; dropped (M3 1.2 fix R1): #{ActionText.Count(oldest.ActionId)} {oldest.Kind}'s, owed since {now - oldest.Since:0.0} s ago{(waiting.Length > 0 ? "; " + waiting + " waits for its own and, ending without one, owes none (the cascade guard)" : string.Empty)}"));
        return true;
    }

    /// <summary>The action out that claims the UseDone arriving now and was sent at or after <paramref name="since"/> (a hold first, then the actions in flight), or null.</summary>
    private ActionTracker? Claimant(double since)
    {
        for (var i = 0; i < _laneHolds.Count; i++)
        {
            var hold = _laneHolds[i];
            if (hold.HoldsLane && hold.AwaitsUseDone && hold.Handle.SentAt >= since && hold.ClaimsUseDone(this))
            {
                return hold;
            }
        }

        for (var i = 0; i < _inFlight.Count; i++)
        {
            var tracker = _inFlight[i];
            if (tracker.State == TrackerState.InFlight && tracker.AwaitsUseDone && tracker.Handle.SentAt >= since && tracker.ClaimsUseDone(this))
            {
                return tracker;
            }
        }

        return null;
    }

    /// <summary>Marks every action out that still waits for its own UseDone (<see cref="ActionTracker.UseDoneDebtPaid"/>); returns them for the log.</summary>
    private string MarkDebtPaid()
    {
        var text = string.Empty;
        foreach (var hold in _laneHolds)
        {
            if (hold.HoldsLane && hold.AwaitsUseDone)
            {
                hold.UseDoneDebtPaid = true;
                text += (text.Length > 0 ? ", #" : "#") + ActionText.Count(hold.Handle.Id) + " " + hold.Handle.Kind;
            }
        }

        foreach (var tracker in _inFlight)
        {
            if (tracker.State == TrackerState.InFlight && tracker.AwaitsUseDone)
            {
                tracker.UseDoneDebtPaid = true;
                text += (text.Length > 0 ? ", #" : "#") + ActionText.Count(tracker.Handle.Id) + " " + tracker.Handle.Kind;
            }
        }

        return text;
    }

    private void OnHealth(in HealthUpdated e)
    {
        for (var i = 0; i < _inFlight.Count; i++)
        {
            var tracker = _inFlight[i];
            if (tracker.State == TrackerState.InFlight && tracker.Resolution is null && tracker.OnHealth(in e))
            {
                return;
            }
        }
    }

    private void OnQualities(in QualitiesChanged e)
    {
        if (e.Change == QualityChange.Description && !_houseQueried)
        {
            _houseQueryOwed = true; // CPlayerSystem::Handle_PlayerDescription: the setup, once per world entry
        }

        for (var i = 0; i < _inFlight.Count; i++)
        {
            if (_inFlight[i].State == TrackerState.InFlight)
            {
                _inFlight[i].OnQuality(in e, this);
            }
        }
    }

    private void OnInventory(in InventoryChanged e)
    {
        if (e.Kind is InventoryChangeKind.Dropped or InventoryChangeKind.Removed or InventoryChangeKind.Added)
        {
            var ledger = Quartermaster.SalvageGoals.For(State).Ledger;
            if (ledger.Tracking(e.Guid))
            {
                void Audit(string line) => Log.Info(SessionLog.Category, line);
                if (e.Kind == InventoryChangeKind.Added)
                {
                    ledger.PickedUp(State, e.Guid, Audit);
                }
                else
                {
                    // Removal alone does not prove a successful press. Finish checks for new bag units.
                    ledger.Record(e.Guid, e.Kind == InventoryChangeKind.Dropped ? "dropped" : "unconfirmed", "inventory", Audit);
                }
            }
        }

        PlayerRules.Touch(); // M6 15: a drink that is now held gets its shortcut
        for (var i = 0; i < _inFlight.Count; i++)
        {
            if (_inFlight[i].State == TrackerState.InFlight)
            {
                _inFlight[i].OnInventory(in e, this);
            }
        }
    }

    private void OnInventoryFailed(in InventoryFailed e)
    {
        for (var i = 0; i < _inFlight.Count; i++)
        {
            if (_inFlight[i].State == TrackerState.InFlight)
            {
                _inFlight[i].OnInventoryFailed(in e);
            }
        }
    }

    private void OnCombatMode(in CombatModeChanged e)
    {
        for (var i = 0; i < _inFlight.Count; i++)
        {
            if (_inFlight[i].State == TrackerState.InFlight)
            {
                _inFlight[i].OnCombatMode(in e);
            }
        }
    }

    private void OnEnchantment(in EnchantmentChanged e)
    {
        for (var i = 0; i < _inFlight.Count; i++)
        {
            if (_inFlight[i].State == TrackerState.InFlight)
            {
                _inFlight[i].OnEnchantment(in e);
            }
        }
    }

    private void OnFellowship(in FellowshipChanged e)
    {
        for (var i = 0; i < _inFlight.Count; i++)
        {
            if (_inFlight[i].State == TrackerState.InFlight)
            {
                _inFlight[i].OnFellowship(in e, this);
            }
        }
    }

    private void OnFriends(in FriendsChanged e)
    {
        for (var i = 0; i < _inFlight.Count; i++)
        {
            if (_inFlight[i].State == TrackerState.InFlight)
            {
                _inFlight[i].OnFriends(in e, this);
            }
        }
    }

    private void OnObjectCreated(in ObjectCreated e)
    {
        for (var i = 0; i < _inFlight.Count; i++)
        {
            if (_inFlight[i].State == TrackerState.InFlight)
            {
                _inFlight[i].OnObjectCreated(in e, this);
            }
        }
    }

    private void OnChat(in ChatReceived e)
    {
        for (var i = 0; i < _inFlight.Count; i++)
        {
            var tracker = _inFlight[i];
            if (tracker.State == TrackerState.InFlight && tracker.Resolution is null && tracker.OnChat(in e, this))
            {
                return;
            }
        }
    }

    private void OnSound(in ObjectSoundPlayed e)
    {
        for (var i = 0; i < _inFlight.Count; i++)
        {
            if (_inFlight[i].State == TrackerState.InFlight)
            {
                _inFlight[i].OnSound(in e, this);
            }
        }
    }

    private void OnMotion(in ObjectMotionChanged e)
    {
        if (e.IsSelf && _hands is not null)
        {
            ApplyHands(e.Motion, e.Autonomous);
        }

        // A move that is complete but whose chain still runs (the Inventory lane's hold) waits for the own return-stance F74C (M4 2.1 s2), and a heal that is complete for the own Ready F74C (the Heal lane's hold, M4 3.1 s1).
        for (var i = 0; i < _laneHolds.Count; i++)
        {
            if (_laneHolds[i].Lane is ActionLane.Inventory or ActionLane.Heal && _laneHolds[i].HoldsLane)
            {
                _laneHolds[i].OnMotion(in e, this);
            }
        }

        for (var i = 0; i < _inFlight.Count; i++)
        {
            if (_inFlight[i].State == TrackerState.InFlight)
            {
                _inFlight[i].OnMotion(in e, this);
            }
        }
    }

    private void OnCombat(in CombatEvent e)
    {
        for (var i = 0; i < _inFlight.Count; i++)
        {
            if (_inFlight[i].State == TrackerState.InFlight)
            {
                _inFlight[i].OnCombat(in e, this);
            }
        }
    }

    private void OnKilled(in PlayerKilledSomething e)
    {
        for (var i = 0; i < _inFlight.Count; i++)
        {
            if (_inFlight[i].State == TrackerState.InFlight)
            {
                _inFlight[i].OnKilled(in e, this);
            }
        }
    }

    private void OnAttack(in AttackChanged e)
    {
        for (var i = 0; i < _inFlight.Count; i++)
        {
            if (_inFlight[i].State == TrackerState.InFlight)
            {
                _inFlight[i].OnAttack(in e, this);
            }
        }
    }

    private void OnToolsUnavailable(in ToolsUnavailable e)
    {
        if (e.Availability == ToolAvailability.ModMissing)
        {
            Tools.OnModMissing();
        }

        for (var i = 0; i < _inFlight.Count; i++)
        {
            if (_inFlight[i].State == TrackerState.InFlight)
            {
                _inFlight[i].OnToolsUnavailable(in e);
            }
        }
    }

    private void OnToolReply(ToolReplyLine reply)
    {
        Tools.OnReply();
        for (var i = 0; i < _inFlight.Count; i++)
        {
            var tracker = _inFlight[i];
            if (tracker.State == TrackerState.InFlight && tracker.Resolution is null && tracker.OnToolReply(reply, this))
            {
                return;
            }
        }
    }

    // ---- M4 3.2 h1: the shortcut bar's actions (appended) ----

    /// <inheritdoc/>
    public ActionHandle AddShortcut(int slot, uint item, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.AddShortcut");
        var handle = NewHandle(ActionKind.AddShortcut, source, "AddShortcut slot=" + slot + " item=" + ActionText.Hex(item));
        var problem = item == 0 ? "no item to put on the bar" : slot != ShortcutBar.AutoSlot && !ShortcutBar.InRange(slot) ? "the slot must be 0 to 17 (or -1 for the first empty slot)" : null;
        return Accept(new AddShortcutTracker(handle, slot, item), problem is null ? null : Refused(problem));
    }

    /// <inheritdoc/>
    public ActionHandle RemoveShortcut(int slot, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.RemoveShortcut");
        var handle = NewHandle(ActionKind.RemoveShortcut, source, "RemoveShortcut slot=" + slot);
        return Accept(new RemoveShortcutTracker(handle, slot), ShortcutBar.InRange(slot) ? null : Refused("the slot must be 0 to 17"));
    }

    /// <inheritdoc/>
    public ActionHandle UseShortcut(int slot, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.UseShortcut");
        var self = State.Self;
        var row = self.Shortcuts[slot];
        string? problem = null;
        WorldObject? item = null;
        if (!ShortcutBar.InRange(slot))
        {
            problem = "the slot must be 0 to 17";
        }
        else if (row.IsEmpty)
        {
            problem = "nothing is on shortcut slot " + slot;
        }
        else if (row.IsItem && (!self.Inventory.Contains(row.ObjectId) || !State.Objects.TryGet(row.ObjectId, out item)))
        {
            problem = "the item on shortcut slot " + slot + " is not carried (object " + ActionText.Hex(row.ObjectId) + ")";
        }

        if (problem is not null || row.IsSpell)
        {
            var refused = NewHandle(ActionKind.UseShortcut, source, "UseShortcut slot=" + slot);
            var outcome = Refused(problem ?? "a spell-only shortcut row (spell " + row.Spell + "): retail's toolbar uses a row's object only (gmToolbarUI::UseShortcut 0x004BDFE0; UpdateFromPlayerDesc 0x004C04A0 adds no cell for it), so nothing is used");
            return Accept(new UseShortcutTracker(refused), outcome);
        }

        return ShortcutRouting.Of(item!) switch
        {
            ShortcutRouting.Route.Kit => UseWithTarget(row.ObjectId, self.Guid, source),
            ShortcutRouting.Route.Drink => Drink(row.ObjectId, source),
            _ => Use(row.ObjectId, source),
        };
    }

    /// <summary>Logs <c>TODO(m4-shortcut-eligible-flags)</c> once per session, the first time an item is put on the bar (the part of <c>IsShortcutEligible</c> the decompile does not name).</summary>
    internal void NoteShortcutEligibilityGap()
    {
        if (_shortcutEligibilityNoted)
        {
            return;
        }

        _shortcutEligibilityNoted = true;
        Log.Info(SessionLog.Category, "TODO(m4-shortcut-eligible-flags): gmToolbarUI::IsShortcutEligible also tests the weenie's stuck flag and a virtual answer the decompile does not name; only the held and not-pyreal rules are applied");
    }

    /// <inheritdoc/>
    public IdentifyHandle Identify(uint guid, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.Identify");
        var handle = new IdentifyHandle(NextId(), ActionKind.Identify, source, "Identify guid=" + ActionText.Hex(guid), Clock.Now);
        return (IdentifyHandle)Accept(
            new IdentifyTracker(handle, guid),
            guid == 0 ? Refused("no object to identify (guid 0 clears the server's target and the server answers nothing)") : null);
    }

    /// <summary>True when another Identify of <paramref name="guid"/> is in flight and still waiting for its answer (the next one waits its turn, so each takes its own 0x00C9; M4 3.2 s2).</summary>
    internal bool IdentifyAwaiting(uint guid, ActionTracker except)
    {
        for (var i = 0; i < _inFlight.Count; i++)
        {
            if (_inFlight[i] is IdentifyTracker tracker && !ReferenceEquals(tracker, except) && tracker.Guid == guid && tracker.State == TrackerState.InFlight && tracker.Resolution is null)
            {
                return true;
            }
        }

        return false;
    }

    // --- M4 3.2 s1: the vendor actions ---------------------------------------------------------------------------------------------------------------------------------------------------------------

    /// <inheritdoc/>
    public ActionHandle OpenVendor(uint vendor, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.OpenVendor");
        var handle = NewHandle(ActionKind.OpenVendor, source, "OpenVendor vendor=" + ActionText.Hex(vendor));
        return Accept(new OpenVendorTracker(handle, vendor), vendor == 0 ? Refused("no vendor to open") : null);
    }

    /// <inheritdoc/>
    public VendorTradeHandle Buy(uint vendor, IReadOnlyList<(uint item, uint amount)> items, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.Buy");
        ArgumentNullException.ThrowIfNull(items);
        var handle = new VendorTradeHandle(NextId(), ActionKind.Buy, source, "Buy vendor=" + ActionText.Hex(vendor) + " items=" + ActionText.Count(items.Count), Clock.Now);
        string? problem = vendor == 0 ? "no vendor to buy from" : items.Count == 0 ? "nothing to buy" : null;
        foreach (var (item, amount) in items)
        {
            if (problem is not null)
            {
                break;
            }

            problem = item == 0 ? "a guid of 0 in the items to buy" : amount == 0 ? "an amount of 0 to buy of " + ActionText.Hex(item) : amount > int.MaxValue ? "an amount above Int32.MaxValue to buy of " + ActionText.Hex(item) : null;
        }

        return (VendorTradeHandle)Accept(new BuyTracker(handle, vendor, [.. items]), problem is null ? null : Refused(problem));
    }

    /// <inheritdoc/>
    public VendorTradeHandle Sell(uint vendor, IReadOnlyList<uint> items, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.Sell");
        ArgumentNullException.ThrowIfNull(items);
        var handle = new VendorTradeHandle(NextId(), ActionKind.Sell, source, "Sell vendor=" + ActionText.Hex(vendor) + " items=" + ActionText.Count(items.Count), Clock.Now);
        string? problem = vendor == 0 ? "no vendor to sell to" : items.Count == 0 ? "nothing to sell" : null;
        var sends = new List<(uint item, uint amount)>(items.Count);
        foreach (var item in items)
        {
            if (item == 0)
            {
                problem ??= "a guid of 0 in the items to sell";
                continue;
            }

            // ACE sells and pays the whole stack whatever the amount says (W/Player_Commerce.cs 261, 296), but rejects an amount of 0 or above the stack: send the stack.
            sends.Add((item, State.Objects.TryGet(item, out var held) && held.Weenie.StackSize is { } stack and > 0 ? stack : 1u));
        }

        return (VendorTradeHandle)Accept(new SellTracker(handle, vendor, sends), problem is null ? null : Refused(problem));
    }

    /// <summary>True when a vendor action other than <paramref name="self"/> is in flight (or holds its lane): the vendor actions go one at a time, as ACE's one UseDone names no request.</summary>
    internal bool VendorActionPending(ActionTracker self)
    {
        foreach (var tracker in _inFlight)
        {
            if (tracker != self && tracker is VendorLaneTracker && tracker.State == TrackerState.InFlight)
            {
                return true;
            }
        }

        foreach (var hold in _laneHolds)
        {
            if (hold != self && hold is VendorLaneTracker && hold.HoldsLane)
            {
                return true;
            }
        }

        return false;
    }
}
