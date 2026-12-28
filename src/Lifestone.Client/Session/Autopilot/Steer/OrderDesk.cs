using System.Globalization;
using System.Text;
using System.Text.Json;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.Autopilot.Commands;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Travel;

namespace Lifestone.Client.Session.Autopilot.Steer;

/// <summary>
/// The steer desk's game-thread side (the steer contract): answers the probes and the Control orders, writes the live picture and the event stream, and refuses every kind not built yet by name, <c>not-built</c>. Ticked once a frame by the play host between
/// the stop file and the dial, only when <c>--autopilot-steer-dir</c> was given. A person wins: the kill switch and a person's stop refuse every order that would move the character.
/// </summary>
public sealed partial class OrderDesk
{
    /// <summary>The log category.</summary>
    public const string LogCategory = "autopilot steer";

    /// <summary>The most orders answered in one frame (a backlog must not cost a visible hitch).</summary>
    public const int MaxOrdersPerFrame = 8;

    /// <summary>Seconds between two writes of the live picture when nothing changed.</summary>
    public const double StatusSeconds = 2;

    /// <summary>The fewest seconds between two writes of the live picture when the dial keeps changing.</summary>
    public const double StatusMinSeconds = 0.25;

    /// <summary>The fewest seconds between two screenshots: one asked for sooner is refused by name (<c>too-soon</c>) and nothing is read back.</summary>
    public const double MinCaptureSeconds = 10;

    /// <summary>The fewest seconds between two doll renders (docs/autopilot-steer-contract.md, "The doll picture"): one asked for sooner is refused by name (<c>too-soon</c>) and nothing is drawn.</summary>
    public const double MinDollSeconds = 10;

    /// <summary>
    /// The longest a doll render may stay under way before its order fails by name and frees the slot, in seconds of the session's clock. The host bounds the drawing at 30 frames, and the spool's thread saves a waiting
    /// picture on every 100 ms turn, so a render still open after this has lost its thread (a stopped or faulted spool); it equals <see cref="MinDollSeconds"/>, so a lost render blocks no more than one interval.
    /// </summary>
    public const double MaxDollSeconds = 10;

    /// <summary>What a <c>start</c> presses the dial as: the run stays unattended, with the soak's tested ends.</summary>
    public const string StartedBy = "steer";

    /// <summary>
    /// The queue's mirror in the run folder (M7 slice S3, docs/instructions.md section 7: the MCP's <c>queue</c> tool reads it with no round trip): the <c>queue</c> sheet's body, by the same writer, written whenever the queue's
    /// version moved and at most at the live picture's cadence.
    /// </summary>
    public const string QueueFile = "queue.json";

    /// <summary>
    /// Seconds between two starts of the timed save, which writes every section of <see cref="SavedSections"/> to <c>sheets/</c> so a reader has a recent copy while the game is not running (docs/autopilot-steer-contract.md,
    /// section 2). Not a game number. Measured by <c>SteerDeskTests.The_timed_sheet_save_stays_inside_the_desks_budget</c> (the den rig fighting, full chat and action rings, 30 warm passes): a whole pass costs 0.73 ms
    /// median on the game thread, and its dearest frame (<c>quests</c>) 0.18 ms median, so one sheet a frame keeps each frame far inside docs/instructions.md section 9's 2 ms for a sheet. A pass a minute keeps the copies
    /// at most a minute old after a crash for under 1 ms of game-thread time a minute.
    /// </summary>
    public const double SheetSaveSeconds = 60;

    /// <summary>The most sheets the timed save builds in one frame: a pass is spread over frames so no frame holds more than one sheet's build.</summary>
    public const int SheetsSavedPerFrame = 1;

    /// <summary>The event kind of an instruction item's move (M7 slice S3): <c>&lt;id&gt;.&lt;n&gt; &lt;do&gt;: &lt;state&gt;:&lt;name&gt;</c>.</summary>
    public const string ItemEvent = "item";

    /// <summary>The runner's name for an instruction item still queued or held past its life (its state is cancelled; its report says <c>expired</c>).</summary>
    private const string ExpiredName = "expired";

    /// <summary>The <c>by</c> token of the role that may edit any model's item (the instruction body reads the same token for a group at the front).</summary>
    private const string OwnerBy = CommandRunner.OwnerBy;

    /// <summary>
    /// M7 slice S4 (the review, desk-spool#5): how far above its closed predecessor's each <c>sec</c> counter of a reopened desk starts. Nothing heard the bus while the desk was closed, so the gap reads as a change: a reader
    /// reads each sheet again rather than trusting one that may differ. Not a game number.
    /// </summary>
    private const long SecReopenStep = 1;

    private readonly SteerSpool _spool;
    private readonly ILogSink _log;
    private readonly string _run;
    private readonly string _build;
    private readonly double _rebuffMarginSeconds;
    private readonly Func<QuestTimers?> _timers;
    private readonly Action<string> _press;
    private readonly Action? _withdrawPress;
    private readonly bool _observeOnly;
    private readonly ISteerCamera? _camera;
    private (SteerOrder Order, SteerShot Shot)? _shot;
    private readonly ISteerDollUi? _dollUi;

    /// <summary>The <c>examine</c> order waiting for its appraisal: the item, the Identify sent, the appraisal count before it and when the wait ends (session seconds).</summary>
    private (SteerOrder Order, uint Guid, IdentifyHandle Handle, long Before, double Until)? _appraising;
    private double _lastCapture = double.NegativeInfinity;
    private readonly ISteerDoll? _doll;
    private (SteerOrder Order, SteerDollRender Render, string Gear, double Started)? _dollRender;
    private double _lastDoll = double.NegativeInfinity;
    private readonly List<SteerOrder> _running = [];
    private readonly HashSet<string> _answered = new(StringComparer.Ordinal);

    // Every instruction item whose report this desk wrote (its id, outbox/<id>.<n>.json, to its group's id): an order with one of these ids would share that report and replace it, so it is refused bad-id (M7 slice S3).
    private readonly Dictionary<string, string> _itemIds = new(StringComparer.Ordinal);
    private string? _overlayText;
    private SteerOverlay? _overlay;
    public SteerOverlay? CurrentOverlay => _overlay;
    private int? _seatedOverlay;
    private AutopilotScenario? _seatedScenario;
    private readonly SteerEventStream _events;
    private AutopilotHostLogic? _logic;
    private bool _dirty = true;
    private double _lastStatus = double.NegativeInfinity;
    private long _sequence;
    private readonly CommandRunner? _orders;
    private readonly bool _ordersOn;
    private readonly List<(SteerOrder Order, CommandEntry Entry, int Version)> _commands = [];
    private readonly List<InstructGroup> _instructs = [];
    private readonly long _boot;
    private readonly DeskHandover _handover;
    private readonly IReadOnlyList<string> _built;
    private readonly List<SteerWaiting> _waiting = [];
    private long _queueSeen = -1;
    private long _queueWritten = -1;
    private SubscriptionSet? _bus;
    private IGameSessionView? _busSession;
    private long _secInv, _secEq, _secSpells, _secBars, _secBuffs, _secSkills, _secQuests;
    private QuestTimers? _timersSeen;
    private int _timersVersion;
    private bool _timersRead;
    private double _lastNearby = double.NegativeInfinity;
    private SteerRunTally? _runTally;
    private readonly StatsRecord? _stats;

    // The timed save: when the next pass starts (NaN until the first frame), the next section of the pass under way (-1: none), and when a probe last wrote each section.
    private double _nextSave = double.NaN;
    private int _savePos = -1;
    private readonly Dictionary<string, double> _probedAt = new(StringComparer.Ordinal);

    // M7 slice S4: the dial's three handlers, kept so that Close takes them off (a closed desk no longer hears the dial); whether the handed-over orders' reports are still to post; the order book's notes told.
    private Action? _onChanged;
    private Action<string>? _onStopped;
    private Action<string>? _onNotice;
    private bool _handedPending;
    private int _bookNotesSeen;

    // M7 slice S4 (the review, desk-spool#6): the handed ids this desk (or its closed predecessor) left standing: each one's entry ended and its final report on the disk was not written over, nor its end told again. Only
    // ids it never writes: a reopen's desk is handed them (the spool's sweep set itself is not, since a later write of one of its ids must still land).
    private readonly HashSet<string> _standing = new(StringComparer.Ordinal);

    /// <summary>A desk over <paramref name="spool"/>.</summary>
    /// <param name="spool">The files.</param>
    /// <param name="run">The run folder's name, for the live picture.</param>
    /// <param name="build">This build's version, for the live picture.</param>
    /// <param name="rebuffMarginSeconds">The seconds left under which a buff counts as due.</param>
    /// <param name="timers">The quest timers in memory, or null when none are known.</param>
    /// <param name="log">The log.</param>
    /// <param name="press">The host's press of the dial, with who asked: it reads the journey's parts first when it must.</param>
    /// <param name="overlayText">The overlay file's text as the host read it before the spool started, or null when there is none.</param>
    /// <param name="withdrawPress">Takes back a press still waiting for the journey's parts, when its order's life has ended.</param>
    /// <param name="observeOnly">True: every order that is not a probe is refused by name (<c>observe-only</c>) and logged, whatever else would have allowed it.</param>
    /// <param name="camera">The host's camera for <c>capture</c>; null: refused by name (<c>no-camera</c>).</param>
    /// <param name="orders">
    /// The command runner the <c>command</c>, <c>trip</c>, <c>run_quest</c>, <c>instruct</c> and <c>queue_edit</c> orders go to (the chat's own); null: they are refused by name (<c>no-runner</c>), and <c>stop_home</c> stops the dial
    /// without emptying a queue.
    /// </param>
    /// <param name="ordersOn"><c>--autopilot-steer-orders=on</c>: the command orders (and <c>instruct</c>, <c>queue_edit</c>, <c>policy</c>, <c>exit</c>) are taken, observe-only or not; off: refused by name (<c>orders-off</c>, or <c>observe-only</c> under it).</param>
    /// <param name="boot">This process's boot id, from the host: the client's start in epoch milliseconds (the session reads no wall clock). It stamps the live picture and every event, so <c>(boot, seq)</c> is unique across restarts.</param>
    /// <param name="handover">
    /// M7 slice S4: what this desk takes over, or null for none: a fresh process's desk gets the order book's desk entries (<see cref="DeskHandover.FromEntries"/>), a reopened desk its closed predecessor's
    /// <see cref="Handover"/>. The desk follows its orders as its own (their ids answered, their item ids guarded), posts each one's current report once on its first frame, and numbers its events and pictures on from the
    /// handover's sequences.
    /// </param>
    /// <param name="stats">The process's stats record (<c>--autopilot-stats-dir</c>, docs/autopilot-steer-contract.md "The stats record"), or null for none; a reopened desk takes its predecessor's from the handover.</param>
    /// <param name="doll">The host's off-screen figure for <c>doll_render</c>; null: refused by name (<c>no-doll</c>).</param>
    /// <param name="dollUi">The game's paper doll and examination window, for the <c>doll</c> and <c>examine</c> sheets; null: the doll sheet has no layout and an <c>examine</c> order is refused <c>no-window</c>.</param>
    public OrderDesk(SteerSpool spool, string run, string build, double rebuffMarginSeconds, Func<QuestTimers?> timers, ILogSink log, Action<string> press, string? overlayText = null, Action? withdrawPress = null, bool observeOnly = false, ISteerCamera? camera = null, CommandRunner? orders = null, bool ordersOn = false, long boot = 0, DeskHandover? handover = null, StatsRecord? stats = null, ISteerDoll? doll = null, ISteerDollUi? dollUi = null)
    {
        _dollUi = dollUi;
        _boot = boot;
        _handover = handover ?? DeskHandover.Empty;
        foreach (var (order, entry) in _handover.Commands)
        {
            _commands.Add((order, entry, entry.Version));
        }

        foreach (var group in _handover.Groups)
        {
            _instructs.Add(new InstructGroup(group.Order, [.. group.Rows.Select(static r => new InstructRow(r.Id, r.Kind, r.Entry))]));
        }

        _running.AddRange(_handover.Running);
        _answered.UnionWith(_handover.Answered);
        foreach (var (item, group) in _handover.ItemIds)
        {
            _itemIds[item] = group;
        }

        _sequence = _handover.PictureSeq;
        _bookNotesSeen = _handover.BookNotesSeen;
        _handedPending = _handover.Count > 0;
        _standing.UnionWith(_handover.Standing);
        _runTally = _handover.Run; // one run tally a process: a reopened desk counts on in its predecessor's
        _stats = _handover.Stats ?? stats; // the same for the stats record
        if (_handover.Sec is { } sec)
        {
            // M7 slice S4 (the review, desk-spool#5): a reopened desk's counters go on from its predecessor's under the same boot, never back to 0 (a counter only rises), one step above for what no desk heard meanwhile
            (_secInv, _secEq, _secSpells, _secBars, _secBuffs, _secSkills, _secQuests) =
                (sec.Inv + SecReopenStep, sec.Eq + SecReopenStep, sec.Spells + SecReopenStep, sec.Bars + SecReopenStep, sec.Buffs + SecReopenStep, sec.Skills + SecReopenStep, sec.Quests + SecReopenStep);
        }

        _built = [.. (orders?.Registry ?? CommandRegistry.Default).All.Where(s => s.Built).Select(s => s.Name)];
        _orders = orders;
        _ordersOn = ordersOn;
        _observeOnly = observeOnly;
        _camera = camera;
        _doll = doll;
        _withdrawPress = withdrawPress;
        _press = press ?? throw new ArgumentNullException(nameof(press));
        _overlayText = overlayText;
        _spool = spool ?? throw new ArgumentNullException(nameof(spool));
        _run = run ?? throw new ArgumentNullException(nameof(run));
        _build = build ?? throw new ArgumentNullException(nameof(build));
        _timers = timers ?? throw new ArgumentNullException(nameof(timers));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _rebuffMarginSeconds = rebuffMarginSeconds;
        _events = new SteerEventStream(line => _spool.Post(new SteerWrite(SteerWriteKind.Append, SteerSpool.EventsFile, line + "\n")), boot, _handover.EventsSeq, _handover.LinesSeen);
        _log.Warn(LogCategory, SteerLimits.Undecided());
    }

    /// <summary>
    /// The sections the timed save writes: every one but <c>nearby</c> and <c>vendor</c>, which describe only the moment (what stands near her now, a vendor window open now) and would say nothing true to a reader once the
    /// game has stopped. The close writes those two as well.
    /// </summary>
    public static IReadOnlyList<string> SavedSections { get; } = [.. SteerPicture.Sections.Where(static s => s is not ("nearby" or "vendor"))];

    /// <summary>True while the desk answers orders.</summary>
    public bool Open { get; private set; } = true;

    /// <summary>Why the desk closed; null while it is open.</summary>
    public string? ClosedWhy { get; private set; }

    /// <summary>M7 slice S4: true when it closed on a fault (not the game's close), as <see cref="Close"/> was told.</summary>
    public bool ClosedByFault { get; private set; }

    /// <summary>M7 slice S4: what this desk was handed at its construction (<see cref="DeskHandover.Empty"/> when nothing was).</summary>
    internal DeskHandover Seeded => _handover;

    /// <summary>
    /// M7 slice S4 (E17): a closed desk's orders, ids and sequences for the next desk of this process (the reopen): the lone commands and the instruction groups it still followed, the Control orders still running, a screenshot
    /// still being saved (the next desk ends it by name), every id it answered and every item id it wrote, the event stream's and the picture's last <c>seq</c>, and the order book's notes it told. Its entries are the runner's
    /// live ones, so nothing is rebuilt. The review: also how many of the run's lines its stream told, its <c>sec</c> counters, and the ids whose final report it left standing. The reports and takes it asked for and the
    /// spool never wrote are the spool's to hand over (<see cref="SteerSpool.Unwritten"/>), not the desk's.
    /// </summary>
    /// <exception cref="InvalidOperationException">The desk is still open: two desks would follow the same orders.</exception>
    public DeskHandover Handover()
    {
        if (Open)
        {
            throw new InvalidOperationException("a desk hands its orders over only once it is closed: two open desks would follow the same orders");
        }

        return DeskHandover.OfClosedDesk(
            [.. _commands.Select(static c => (c.Order, c.Entry))],
            [.. _instructs.Where(static g => !g.Ended).Select(static g => new DeskHandover.HandedGroup(g.Order, [.. g.Rows.Select(static r => new DeskHandover.HandedRow(r.Id, r.Kind, r.Entry))]))],
            [.. _running],
            [.. (_shot is { } shot ? [shot.Order] : Array.Empty<SteerOrder>()), .. (_dollRender is { } doll ? [doll.Order] : Array.Empty<SteerOrder>()), .. (_appraising is { } appraising ? [appraising.Order] : Array.Empty<SteerOrder>())], // an awaited appraisal's Identify is this desk's: the reopened one ends it desk-fault
            new HashSet<string>(_answered, StringComparer.Ordinal),
            new Dictionary<string, string>(_itemIds, StringComparer.Ordinal),
            _events.Sequence,
            _sequence,
            _bookNotesSeen,
            _events.LinesSeen,
            new SteerSec(_secInv, _secEq, _secSpells, _secBars, _secBuffs, _secSkills, _secQuests),
            new HashSet<string>(_standing, StringComparer.Ordinal),
            _runTally,
            _stats);
    }

    /// <summary>How many orders the desk has answered, for the checks.</summary>
    public int Answered { get; private set; }

    /// <summary>Rule 4 of the contract: the desk opens only against a server on this computer (or an offline session), by the check the automation already uses.</summary>
    /// <param name="session">The session.</param>
    public static bool ServerIsLocal(IGameSessionView session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session.State.IsOffline || session.Actions is ActionApi { ServerIsLoopback: true };
    }

    /// <summary>One frame.</summary>
    /// <param name="session">The session.</param>
    /// <param name="logic">The dial.</param>
    public void Tick(IGameSessionView session, AutopilotHostLogic logic)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(logic);
        if (!Open)
        {
            return;
        }

        Attach(logic);
        if (_spool.Fault is { } fault)
        {
            Close(fault, session);
            return;
        }

        SubscribeCounters(session);
        if (_orders is not null && _orders.QueueVersion != _queueSeen)
        {
            _queueSeen = _orders.QueueVersion; // one compare a frame: the queue moved (a chat command queued behind another raises nothing else), so the picture is written at the quick cadence
            _dirty = true;
        }

        var utc = session.Clock.Time.GetUtcNow();
        TickBookNote();
        var handed = PostHanded(session, logic, utc);
        EnsureOverlay(session);
        NoteSeated(logic);
        if (handed)
        {
            // M7 slice S4 (the review): while the handed orders' reports wait for the spool's start sweep, nothing is answered and no followed order is written: their first reports are PostHanded's (the inbox is not read
            // before the sweep either, so this holds back at most what a poll read between this frame's two looks)
            for (var i = 0; i < MaxOrdersPerFrame && _spool.TryTake(out var inbound); i++)
            {
                Answer(inbound, session, logic, utc);
            }

            TickRunning(session, logic, utc);
            TickCommands(session, logic, utc);
            TickInstructs(session, logic, utc);
        }

        TickCapture(session, logic, utc);
        TickDoll(session, logic, utc);
        TickAppraise(session, logic, utc);
        ObserveRun(session, logic, utc);
        _events.Tick(session, logic, utc);
        WriteStatusIfDue(session, logic, utc);
        TickSave(session, logic, utc);
    }

    /// <summary>
    /// Closes the desk: it answers nothing more and the run carries on (rule 7). Says so in the log, the event stream and a last live picture. A normal close (<paramref name="fault"/> false) in the world first saves every
    /// section to <c>sheets/</c>, so the run folder keeps the character as she was when the game stopped.
    /// </summary>
    /// <param name="why">Why.</param>
    /// <param name="session">The session when one is known: the last picture's source.</param>
    /// <param name="fault">False for the desk's normal end when the game closes: an information line and a <c>notice</c>, not an error and a <c>fault</c>.</param>
    public void Close(string why, IGameSessionView? session, bool fault = true)
    {
        if (!Open)
        {
            return;
        }

        Open = false;
        ClosedWhy = why;
        ClosedByFault = fault;
        Detach(); // M7 slice S4: a closed desk no longer hears the dial (a reopened desk attaches its own)
        try
        {
            _bus?.Dispose();
        }
        catch (InvalidOperationException)
        {
            // not the game thread: the handlers stand aside once the desk is closed (they read Open first)
        }

        _bus = null;
        var line = "autopilot steer: desk-closed: " + why;
        if (fault)
        {
            _log.Error(LogCategory, line + " (the run carries on)");
        }
        else
        {
            _log.Info(LogCategory, line);
        }

        if (session is not null && _logic is { } logic)
        {
            var utc = session.Clock.Time.GetUtcNow();
            if (!fault)
            {
                SaveEverySheet(session, logic, utc); // a fault's folder is failing: nothing posted now would land
            }

            _events.Add(fault ? "fault" : "notice", "desk-closed: " + why);
            ObserveRun(session, logic, utc);
            _events.Tick(session, logic, utc);
            PostStatus(session, logic, utc);
        }

        CloseStats(session, fault);
    }

    /// <summary>The stats record is written at every close (its folder is not the run folder, so a fault's does not stop it); the game's close also stops its hearing the bus.</summary>
    private void CloseStats(IGameSessionView? session, bool fault)
    {
        if (_stats is not { } stats)
        {
            return;
        }

        stats.Save(session, session?.Clock.Time.GetUtcNow());
        if (!fault)
        {
            try
            {
                stats.Dispose();
            }
            catch (InvalidOperationException)
            {
                // not the game thread: the subscriptions go with the session
            }
        }
    }

    /// <summary>
    /// The dial's history and run tally (one for the HUD and the live picture) and the stats record, fed once a frame: the desk ticks before the dial in a frame, so its picture reads this frame's counts; the dial's own tick
    /// after it adds nothing.
    /// </summary>
    private void ObserveRun(IGameSessionView session, AutopilotHostLogic logic, DateTimeOffset utc)
    {
        logic.TickPace(session);
        _runTally = logic.RunTally;
        _stats?.Observe(session, utc);
    }

    /// <summary>The stats record this desk feeds, or null for none (the checks read it).</summary>
    internal StatsRecord? Stats => _stats;

    private void Attach(AutopilotHostLogic logic)
    {
        if (ReferenceEquals(_logic, logic))
        {
            return;
        }

        Detach();
        _logic = logic;
        (_onChanged, _onStopped, _onNotice) = (() => _dirty = true, why => _events.Add("stop", why), line => _events.Add("notice", line));
        logic.Changed += _onChanged;
        logic.Stopped += _onStopped;
        logic.ChatNotice += _onNotice;
    }

    /// <summary>Takes this desk's three handlers off the dial it heard (M7 slice S4); the dial itself stays known, for the last picture.</summary>
    private void Detach()
    {
        if (_logic is { } logic)
        {
            logic.Changed -= _onChanged;
            logic.Stopped -= _onStopped;
            logic.ChatNotice -= _onNotice;
        }

        (_onChanged, _onStopped, _onNotice) = (null, null, null);
    }

    /// <summary>
    /// M7 slice S4 (E16): the order book's note (read, set aside, another character's) as a <c>notice</c> event: at open when the book gave one, and on each later note (<see cref="CommandRunner.BookNotes"/> rises). One compare a
    /// frame; a reopened desk tells only the notes its predecessor did not.
    /// </summary>
    private void TickBookNote()
    {
        if (_orders is not { } runner || runner.BookNotes == _bookNotesSeen)
        {
            return;
        }

        _bookNotesSeen = runner.BookNotes;
        if (runner.BookNote is { } note)
        {
            _events.Add("notice", note);
        }
    }

    /// <summary>
    /// M7 slice S4: on the first frame of a desk handed orders (a fresh process's order book, or a closed desk's handover), each one's current report is posted once: each item, then its envelope (still running: written again
    /// with no event, as a frame's move does; final: posted, and the group is not followed); each lone command (final: posted and not followed); each running Control order, as asked, until its end is read the usual way; and a
    /// screenshot the closed desk was saving, ended by name. So every kept id has its current report, and <c>desk.waiting</c> lists them.
    /// <para>
    /// The review (desk-spool#6): it waits for the spool's start sweep (<see cref="SteerSpool.Standing"/>), and an id whose report it would post final while the disk's report of it is already final (a group's item that
    /// ended before the restart, its own detail and evidence on the disk) is left standing: nothing is posted over it and its end is not told again. Only a missing or unfinished report is posted from the entry.
    /// </para>
    /// </summary>
    /// <returns>True once nothing handed over waits (posted now, or before); false while the sweep has not run.</returns>
    private bool PostHanded(IGameSessionView session, AutopilotHostLogic logic, DateTimeOffset utc)
    {
        if (!_handedPending)
        {
            return true;
        }

        if (_spool.Standing is not { } swept)
        {
            return false; // no write lands ahead of the sweep, and what it finds on the disk decides what is posted
        }

        _handedPending = false;
        var onDisk = new HashSet<string>(swept, StringComparer.Ordinal);
        onDisk.UnionWith(_handover.Standing);
        bool Stands(string id, SteerReport report)
        {
            if (report.State == SteerState.Running || !onDisk.Contains(id))
            {
                return false;
            }

            _standing.Add(id); // left standing by this desk: a reopen's desk leaves it too
            return true;
        }

        var ids = new List<string>(_handover.Count);
        var left = new List<string>();
        foreach (var record in _instructs)
        {
            foreach (var row in record.Rows)
            {
                row.Version = row.Entry.Version;
                var report = ItemReport(row, session, logic, utc);
                if (Stands(row.Id, report))
                {
                    row.Said = report.State + ":" + report.Name; // told by the process that ended it
                    left.Add(row.Id);
                    continue;
                }

                PostItem(row, report);
            }

            var envelope = EnvelopeReport(record, session, logic, utc);
            if (envelope.State == SteerState.Running)
            {
                _spool.Post(new SteerWrite(SteerWriteKind.Replace, $"outbox/{record.Order.Id}.json", envelope.ToJson()));
            }
            else
            {
                record.Ended = true;
                if (Stands(record.Order.Id, envelope))
                {
                    left.Add(record.Order.Id);
                }
                else
                {
                    Post(record.Order, envelope);
                }
            }

            ids.Add(record.Order.Id);
        }

        _instructs.RemoveAll(static r => r.Ended);
        var kept = 0;
        for (var i = 0; i < _commands.Count; i++)
        {
            var (order, entry, _) = _commands[i];
            var report = Report(order, entry, session, logic, utc);
            if (Stands(order.Id, report))
            {
                left.Add(order.Id);
            }
            else
            {
                Post(order, report);
            }

            ids.Add(order.Id);
            if (!entry.Final)
            {
                _commands[kept++] = (order, entry, entry.Version);
            }
        }

        _commands.RemoveRange(kept, _commands.Count - kept);
        foreach (var order in _running)
        {
            if (Outcome(order, logic, utc) is null)
            {
                Post(order, Make(order, SteerState.Running, "asked", logic.Status.LastDecision, session, logic, utc)); // an end is posted by TickRunning this same frame
            }

            ids.Add(order.Id);
        }

        foreach (var order in _handover.Lost)
        {
            Post(order, Make(order, SteerState.Failed, "desk-fault", "the desk closed on a fault before this order ended, and the reopened desk cannot follow it", session, logic, utc));
            ids.Add(order.Id);
        }

        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"autopilot steer: took over {ids.Count} order(s) from {_handover.From}, each report posted again: {string.Join(", ", ids)}"));
        if (left.Count > 0)
        {
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"autopilot steer: {left.Count} handed id(s) ended before and their final report on the disk stands (nothing posted over it, its end not told again): {string.Join(", ", left)}"));
        }

        return true;
    }

    /// <summary>
    /// The <c>sec</c> counters (M7 slice S2): typed subscriptions on the session's bus, made once on the desk's first frame (the bus is the game thread's, and a reconnect keeps it),
    /// each a bare count with no allocation. The quest timers publish nothing, so their counter is read from <see cref="QuestTimers.Version"/> at each write instead.
    /// </summary>
    private void SubscribeCounters(IGameSessionView session)
    {
        if (_bus is not null || !Open)
        {
            return;
        }

        var bus = session.Events;
        _busSession = session;
        _bus = new SubscriptionSet();
        _bus.Add(bus.Subscribe<InventoryChanged>(OnInventory));
        _bus.Add(bus.Subscribe<SpellbookChanged>(OnSpellbook));
        _bus.Add(bus.Subscribe<QualitiesChanged>(OnQualities));
        _bus.Add(bus.Subscribe<ShortcutsChanged>(OnShortcuts));
        _bus.Add(bus.Subscribe<LogOffRequested>(OnLogOff));
    }

    /// <summary>
    /// A log off was just sent and she is still in the world (the phase moves only when the server answers, <c>LogOffTracker</c>): every sheet is saved now, with a last in-world picture, so the run folder keeps her as she was.
    /// Out of the world nothing overwrites them (<see cref="InWorld"/>).
    /// </summary>
    private void OnLogOff(in LogOffRequested e)
    {
        if (!Open || _busSession is not { } session || _logic is not { } logic || !InWorld(session))
        {
            return;
        }

        var utc = session.Clock.Time.GetUtcNow();
        SaveEverySheet(session, logic, utc);
        PostStatus(session, logic, utc);
    }

    // The worn set changes with a wield, an unwield, a whole description, or a worn piece leaving (a removal or drop from a worn place) or changing; everything else is the pack's.
    private void OnInventory(in InventoryChanged e)
    {
        if (!Open)
        {
            return;
        }

        var both = e.Kind is InventoryChangeKind.Reset or InventoryChangeKind.Wielded or InventoryChangeKind.Unwielded;
        var worn = both
            || (e.Kind is InventoryChangeKind.Removed or InventoryChangeKind.Dropped && e.FromLocation != 0)
            || (e.Kind is InventoryChangeKind.StackChanged or InventoryChangeKind.PropertyChanged && _busSession is { } s && s.State.Self.Inventory.TryGetEquipped(e.Guid, out _));
        if (worn)
        {
            _secEq++;
        }

        if (both || !worn)
        {
            _secInv++;
        }

        if (e.Kind is InventoryChangeKind.Added or InventoryChangeKind.Removed or InventoryChangeKind.Dropped && _busSession is { } held && held.State.Self.Shortcuts.SlotOf(e.Guid) >= 0)
        {
            _secBars++; // a hotbar slot's item came or went: the sheet's missing flag reads differently
        }

        _dirty = true;
    }

    private void OnSpellbook(in SpellbookChanged e)
    {
        if (!Open)
        {
            return;
        }

        if (e.Change == SpellbookChange.Description || (e.Change is SpellbookChange.Learned or SpellbookChange.Removed && e.IsNew))
        {
            _secSpells++;
        }

        if (e.Change is SpellbookChange.Description or SpellbookChange.Favorites) // retail gap S09: not a removal, a filter word or a buy rate (the removal's bar cleanup publishes its own Favorites)
        {
            _secBars++; // the favourite bars live in the spellbook: a description replaces them, a favourite change rewrites one
        }

        _dirty = true;
    }

    private void OnShortcuts(in ShortcutsChanged e)
    {
        if (!Open)
        {
            return;
        }

        _secBars++;
        _dirty = true;
    }

    // Every enchantment change publishes QualitiesChanged(Enchantments) before its EnchantmentChanged, and a login's description sets the enchantments with no EnchantmentChanged at all, so the buffs count reads this one event.
    private void OnQualities(in QualitiesChanged e)
    {
        if (!Open)
        {
            return;
        }

        var buffs = e.Change is QualityChange.Enchantments or QualityChange.Description;

        // The skills sheet writes each skill's buffed value (the enchantments move it) and the skill credits (an int); the attributes sheet rides this counter for ranks. A vital's
        // current value moves with every hit, so it is left out: the live picture's vitals carry it.
        var skills = e.Change is QualityChange.Skill or QualityChange.Attribute or QualityChange.Vital or QualityChange.Description or QualityChange.Enchantments
            || (e.Change == QualityChange.Int && e.Key == PlayerQualities.AvailableSkillCreditsProperty);
        if (buffs)
        {
            _secBuffs++;
        }

        if (skills)
        {
            _secSkills++;
        }

        if (buffs || skills)
        {
            _dirty = true;
        }
    }

    private void EnsureOverlay(IGameSessionView session)
    {
        var guid = session.State.Self.Guid;
        if (_overlay is not null || guid == 0)
        {
            return;
        }

        _overlay = SteerOverlay.Empty(guid);
        if (_overlayText is { } text)
        {
            if (SteerOverlay.Parse(text, guid, out var problem) is { } read)
            {
                _overlay = read;
            }
            else
            {
                _log.Warn(LogCategory, $"autopilot steer: the overlay is set aside ({problem}); the standing rules start empty");
                _events.Add("notice", $"overlay set aside: {problem}");
                _spool.Post(new SteerWrite(SteerWriteKind.SetAside, SteerOverlay.FileName));
            }

            _overlayText = null;
        }
    }

    private void NoteSeated(AutopilotHostLogic logic)
    {
        if (!ReferenceEquals(logic.Scenario, _seatedScenario))
        {
            _seatedScenario = logic.Scenario;
            _seatedOverlay = _overlay?.Version ?? 0;
            _dirty = true;
        }
    }

    private void TickRunning(IGameSessionView session, AutopilotHostLogic logic, DateTimeOffset utc)
    {
        for (var i = _running.Count - 1; i >= 0; i--)
        {
            var order = _running[i];
            if (Outcome(order, logic, utc) is not { } end)
            {
                continue;
            }

            _running.RemoveAt(i);
            if (order.Kind == SteerKinds.Start && end.State == SteerState.Failed)
            {
                _withdrawPress?.Invoke(); // the order's life is over, so a press still waiting for the parts must not start a run later
            }

            var report = Make(order, end.State, end.Name, end.Detail, session, logic, utc);
            _spool.Post(new SteerWrite(SteerWriteKind.Replace, $"outbox/{order.Id}.json", report.ToJson()));
            _events.Add("order", $"{order.Id} {order.Kind}: {report.State}:{report.Name}");
            _dirty = true;
        }
    }

    /// <summary>How a Control order (or an <c>exit</c>, which leaves as <c>leave</c> does) that has acted stands now; null while it has not ended.</summary>
    private static (string State, string Name, string Detail)? Outcome(SteerOrder order, AutopilotHostLogic logic, DateTimeOffset utc)
    {
        var mode = logic.Mode;
        var modeName = mode.ToString().ToLowerInvariant();
        switch (order.Kind)
        {
            case SteerKinds.Start or SteerKinds.Resume:
                if (mode is AutopilotMode.Running or AutopilotMode.Stopping)
                {
                    return (SteerState.Done, "running", logic.Status.LastDecision); // a stop still standing comes back with the hand-back: the dial is running, and stopping
                }

                return utc >= order.ExpiresUtc ? (SteerState.Failed, "not-started", logic.Status.LastDecision) : null;
            case SteerKinds.StopHome:
                if (mode == AutopilotMode.Done)
                {
                    var want = "request:" + Scenarios.Journey.JourneyVerdict.Token("steer-" + order.Id);
                    var stop = logic.Scenario?.StopName ?? "none";
                    return stop == want ? (SteerState.Done, want, "the run stopped at its next safe point") : (SteerState.Failed, stop, "the run ended another way first");
                }

                return mode is AutopilotMode.Running or AutopilotMode.Stopping ? null : (SteerState.Failed, modeName, "the dial left the stop before it ended");
            case SteerKinds.StopHere:
                return mode == AutopilotMode.Interrupted ? (SteerState.Done, "interrupted", "stopped where it stands") : (SteerState.Failed, modeName, "the dial did not stop");
            case SteerKinds.Leave or SteerKinds.Exit:
                if (logic.UnattendedEnd is { } end)
                {
                    return (SteerState.Done, "leaving", end.Decision);
                }

                return mode is AutopilotMode.Running or AutopilotMode.Stopping ? null : (SteerState.Failed, modeName, "the dial left the way out before it ended");
            default:
                return null;
        }
    }

    private SteerReport Control(SteerOrder order, IGameSessionView session, AutopilotHostLogic logic, DateTimeOffset utc)
    {
        if (order.Kind == SteerKinds.Cancel)
        {
            return Cancel(order, session, logic, utc);
        }

        if (ControlRefusal(order, session, logic) is { } refusal)
        {
            return Make(order, SteerState.Refused, refusal.Name, refusal.Detail, session, logic, utc);
        }

        if (order.DryRun)
        {
            return Make(order, SteerState.Checked, "dry-run", "every check passed; nothing was done", session, logic, utc);
        }

        var via = "steer-" + order.Id;
        switch (order.Kind)
        {
            case SteerKinds.Start:
                _press(StartedBy);
                break;
            case SteerKinds.Resume:
                logic.HandBack(session);
                break;
            case SteerKinds.StopHome:
                if (_orders is { } runner)
                {
                    // M7 slice S3: one stop for the models (a queue edit's stop and command stop too): their items end stopped-by-<by>, a person's stay, and the run stops as
                    // request:<via>, unless a person's order runs: then the run is not asked to stop, so this answers at once by name rather than waiting for an end that is not coming.
                    var stop = runner.StopAll(order.By, via);
                    if (stop.PersonRuns)
                    {
                        return Make(order, SteerState.Done, CommandRunner.PersonOrderRuns, stop.Line, session, logic, utc);
                    }
                }
                else
                {
                    logic.Stop(via);
                }

                break;
            case SteerKinds.StopHere: // the queue stays: its queued items hold not-running until a resume (an order already waiting for its safe point is the runner's watch's: it fails stopped)
                logic.StopHereByOrder(session, via);
                break;
            default:
                logic.Leave(via);
                break;
        }

        if (Outcome(order, logic, utc) is { } end)
        {
            return Make(order, end.State, end.Name, end.Detail, session, logic, utc);
        }

        _running.Add(order);
        return Make(order, SteerState.Running, "asked", logic.Status.LastDecision, session, logic, utc);
    }

    /// <summary>Rule 3 of the contract: a person wins. Then each kind's own legal modes (an <c>exit</c> reads leave's, the last arm).</summary>
    private static (string Name, string Detail)? ControlRefusal(SteerOrder order, IGameSessionView session, AutopilotHostLogic logic)
    {
        var mode = logic.Mode;
        if (logic.UnattendedEnd is not null)
        {
            return ("leaving", "the game is already on its way out");
        }

        if (session.Actions.KillSwitch || mode == AutopilotMode.Halted)
        {
            return ("kill-switch", "the kill switch is on");
        }

        if (logic.PersonHold || (mode == AutopilotMode.Interrupted && !logic.InterruptedByOrder))
        {
            return ("person-stopped", "a person stopped the autopilot; only their own /auto gives it back");
        }

        var legal = order.Kind switch
        {
            SteerKinds.Start => mode is AutopilotMode.Off or AutopilotMode.Done,
            SteerKinds.Resume => mode == AutopilotMode.Interrupted,
            SteerKinds.StopHome => mode == AutopilotMode.Running,
            SteerKinds.StopHere => mode is AutopilotMode.Running or AutopilotMode.Stopping,
            _ => mode is AutopilotMode.Running or AutopilotMode.Off or AutopilotMode.Done, // leave, and exit, which leaves as leave does
        };
        return legal ? null : ("wrong-mode", $"{order.Kind} is not legal while {mode.ToString().ToLowerInvariant()}");
    }

    private SteerReport Cancel(SteerOrder order, IGameSessionView session, AutopilotHostLogic logic, DateTimeOffset utc)
    {
        if (order.ArgText("target") is not { } target)
        {
            return Make(order, SteerState.Refused, "bad-args", "cancel needs a target", session, logic, utc);
        }

        if (_orders is not null && _commands.FindIndex(c => c.Order.Id == target) is >= 0 and var at)
        {
            var entry = _commands[at].Entry;
            return _orders.Cancel(entry, "cancelled by the desk's " + order.Id) is { } refusal
                ? Make(order, SteerState.Refused, refusal, $"{target} was already taken", session, logic, utc)
                : Make(order, SteerState.Done, "cancelled", $"{target} is taken off", session, logic, utc);
        }

        return _answered.Contains(target) || _running.Exists(r => r.Id == target)
            ? Make(order, SteerState.Refused, "too-late", $"{target} has already been answered", session, logic, utc)
            : Make(order, SteerState.Refused, "unknown-order", $"no order {target} is on the desk", session, logic, utc);
    }

    private void Answer(in SteerInbound inbound, IGameSessionView session, AutopilotHostLogic logic, DateTimeOffset utc)
    {
        Answered++;

        // M7 slice S4 (the review, desk-spool#4): an id the desk already answered or took over (an adopted lone or envelope id from the order book, seeded before any file is read) is a duplicate whatever the spool read of it: an
        // old inbox file of an adopted id whose report was lost is answered restarted by the spool, and that answer must never replace the adopted order's report, which the desk posts.
        var known = inbound.Id is { } answered && !_answered.Add(answered);
        if (inbound.Duplicate)
        {
            _events.Add("order", $"{inbound.Id}: duplicate: the earlier report stands");
        }
        else if (inbound.Id is { } item && _itemIds.TryGetValue(item, out var group))
        {
            // An order (of any kind, read in the same poll as the instruction or before the item's report reached the disk) whose id is an instruction item's: its report would replace the item's at outbox/<id>.json, and
            // every later move of the item would replace its own. It is refused by name in the log and the event stream, and nothing is written there: the item's report stands.
            var kind = inbound.Order?.Kind ?? inbound.Kind ?? string.Empty;
            var detail = $"the id is an item of the instruction {group}, whose report is outbox/{item}.json; an order takes an id of its own";
            _log.Warn(LogCategory, $"autopilot steer: refused:bad-id: {item} {kind}: {detail}");
            _events.Add("order", $"{item} {kind}: refused:bad-id: {detail}");
        }
        else if (inbound.Id is not { } id)
        {
            _log.Warn(LogCategory, $"autopilot steer: refused:{inbound.Refusal}: {inbound.FileName} ({inbound.Detail})");
            _events.Add("order", $"{inbound.FileName}: refused:{inbound.Refusal}: {inbound.Detail}");
        }
        else if (known)
        {
            _log.Info(LogCategory, $"autopilot steer: duplicate: {inbound.FileName}: the desk already answered or took over {id}; its report stands and the file is taken ({inbound.Refusal ?? "read"})");
            _events.Add("order", $"{id}: duplicate: the earlier report stands");
        }
        else
        {
            var report = inbound.Order is { } order ? Judge(order, session, logic, utc) : Make(id, inbound.Kind ?? string.Empty, SteerState.Refused, inbound.Refusal!, inbound.Detail, session, logic, utc);
            _spool.Post(new SteerWrite(SteerWriteKind.Replace, $"outbox/{id}.json", report.ToJson()));
            _events.Add("order", $"{id} {report.Kind}: {report.State}:{report.Name}");
        }

        _spool.Post(new SteerWrite(SteerWriteKind.Take, inbound.FileName));
    }

    private SteerReport Judge(SteerOrder order, IGameSessionView session, AutopilotHostLogic logic, DateTimeOffset utc)
    {
        if (SteerKinds.IsCommand(order.Kind) && !_ordersOn)
        {
            var token = _observeOnly ? "observe-only" : "orders-off";
            _log.Warn(LogCategory, $"autopilot steer: refused:{token}: {order.Id} {order.Kind} by {order.By} (the command orders need --autopilot-steer-orders=on)");
            return Make(order, SteerState.Refused, token, "this run takes no command orders: start it with --autopilot-steer-orders=on", session, logic, utc);
        }

        if (_observeOnly && SteerKinds.All[order.Kind] != SteerClass.Probe && !SteerKinds.IsCommand(order.Kind))
        {
            _log.Warn(LogCategory, $"autopilot steer: refused:observe-only: {order.Id} {order.Kind} by {order.By}");
            return Make(order, SteerState.Refused, "observe-only", "this run only watches: nothing may change what the character does", session, logic, utc);
        }

        if (utc >= order.ExpiresUtc)
        {
            return Make(order, SteerState.Expired, "expired", $"its {order.ExpiresSeconds} s ended before the desk reached it", session, logic, utc);
        }

        if (GuardRefusal(order.Guard, session, logic) is { } guard)
        {
            return Make(order, SteerState.Refused, guard.Name, guard.Detail, session, logic, utc);
        }

        if (!SteerKinds.IsBuilt(order.Kind))
        {
            return Make(order, SteerState.Refused, "not-built", $"this build has no {order.Kind} yet", session, logic, utc);
        }

        return Route(order, session, logic, utc);
    }

    /// <summary>The branch that answers each kind once its checks passed (M7 slice S3: every kind is named, so a kind the table builds and no branch takes is refused by name, never answered <c>pong</c>).</summary>
    internal enum DeskBranch
    {
        /// <summary>No branch: a fault in the kinds table.</summary>
        None,

        /// <summary>The controls (start, resume, the stops, leave, cancel).</summary>
        Control,

        /// <summary>An instruction's group (<see cref="SteerKinds.Instruct"/>).</summary>
        Instruct,

        /// <summary>A queue edit (<see cref="SteerKinds.QueueEdit"/>).</summary>
        QueueEdit,

        /// <summary>A standing rule of the instructions (<see cref="SteerKinds.Policy"/>).</summary>
        Policy,

        /// <summary>One line of her settings file (<see cref="SteerKinds.Settings"/>).</summary>
        Settings,

        /// <summary>The owner's way out (<see cref="SteerKinds.Exit"/>): its own branch, never <see cref="Control"/>.</summary>
        Exit,

        /// <summary>A command line to the runner (command, trip, run_quest).</summary>
        Command,

        /// <summary>A screenshot.</summary>
        Capture,

        /// <summary>The doll picture.</summary>
        DollRender,

        /// <summary>A sheet or a ping.</summary>
        Probe,
    }

    /// <summary>The branch that answers <paramref name="kind"/>; <see cref="DeskBranch.None"/> for a kind no branch takes.</summary>
    /// <param name="kind">The kind.</param>
    internal static DeskBranch BranchOf(string kind) => kind switch
    {
        SteerKinds.Instruct => DeskBranch.Instruct,
        SteerKinds.QueueEdit => DeskBranch.QueueEdit,
        SteerKinds.Policy => DeskBranch.Policy,
        SteerKinds.Settings => DeskBranch.Settings,
        SteerKinds.Exit => DeskBranch.Exit,
        SteerKinds.Trip or SteerKinds.RunQuest or SteerKinds.Command => DeskBranch.Command,
        SteerKinds.Capture => DeskBranch.Capture,
        SteerKinds.DollRender => DeskBranch.DollRender,
        SteerKinds.Sheet or SteerKinds.Ping => DeskBranch.Probe,
        _ when SteerKinds.All.TryGetValue(kind, out var c) && c == SteerClass.Control => DeskBranch.Control,
        _ => DeskBranch.None,
    };

    /// <summary>Answers an order whose checks passed by its kind's own branch; a kind no branch takes is refused <c>no-route</c> and logged as a fault. Internal for the tests.</summary>
    internal SteerReport Route(SteerOrder order, IGameSessionView session, AutopilotHostLogic logic, DateTimeOffset utc)
    {
        switch (BranchOf(order.Kind))
        {
            case DeskBranch.Control:
                return Control(order, session, logic, utc);
            case DeskBranch.Instruct:
                return Instruct(order, session, logic, utc);
            case DeskBranch.QueueEdit:
                return QueueEdit(order, session, logic, utc);
            case DeskBranch.Policy:
                return PolicyOrder(order, session, logic, utc);
            case DeskBranch.Settings:
                return SettingsOrder(order, session, logic, utc);
            case DeskBranch.Exit:
                return Exit(order, session, logic, utc);
            case DeskBranch.Command:
                return Command(order, session, logic, utc);
            case DeskBranch.Capture:
                return Capture(order, session, logic, utc);
            case DeskBranch.DollRender:
                return DollRender(order, session, logic, utc);
            case DeskBranch.Probe:
                return Probe(order, session, logic, utc);
            default:
                _log.Error(LogCategory, $"autopilot steer: refused:no-route: {order.Id} {order.Kind} by {order.By}: the desk has no branch for the kind (a fault in the kinds table)");
                return Make(order, SteerState.Refused, "no-route", $"the desk has no branch for {order.Kind} (a fault in the kinds table); nothing was done", session, logic, utc);
        }
    }

    /// <summary>The probes: a sheet section, or a ping's pong.</summary>
    private SteerReport Probe(SteerOrder order, IGameSessionView session, AutopilotHostLogic logic, DateTimeOffset utc)
    {
        string? section = null;
        long? since = null;
        long? limit = null;
        if (order.Kind == SteerKinds.Sheet)
        {
            section = order.ArgText("section");
            if (section is null || !SteerPicture.AllSections.Contains(section, StringComparer.Ordinal))
            {
                return Make(order, SteerState.Refused, "unknown-section", $"'{section}' is not one of {string.Join(", ", SteerPicture.AllSections)}", session, logic, utc);
            }

            if (!order.ArgLong("since", out since) || since < 0 || !order.ArgLong("limit", out limit) || limit < 1)
            {
                return Make(order, SteerState.Refused, "bad-args", "since must be a whole number from 0 and limit one from 1, or absent", session, logic, utc);
            }

            if (!session.State.Self.Qualities.IsKnown)
            {
                return Make(order, SteerState.Refused, "not-in-world", "the character's description has not arrived", session, logic, utc);
            }

            if (section == "nearby" && session.Clock.Now - _lastNearby is var gap && gap < SteerLimits.NearbyMinSeconds)
            {
                return Make(order, SteerState.Refused, "too-soon", string.Create(CultureInfo.InvariantCulture, $"the last nearby sheet was {gap:0.##} s ago; at most one every {SteerLimits.NearbyMinSeconds:0.##} s (TODO(m7-nearby-s))"), session, logic, utc);
            }

            if (ExamineRefusal(order, section, session) is { } refused)
            {
                return Make(order, SteerState.Refused, refused.Name, refused.Detail, session, logic, utc);
            }
        }

        if (order.DryRun)
        {
            return Make(order, SteerState.Checked, "dry-run", "every check passed; nothing was done", session, logic, utc);
        }

        if (section is null)
        {
            var age = (long)Math.Max(0, (utc - order.IssuedUtc).TotalMilliseconds);
            return Make(order, SteerState.Done, "pong", "the desk is open", session, logic, utc, string.Create(CultureInfo.InvariantCulture, $"{{\"desk_open\":true,\"age_ms\":{age}}}"));
        }

        var path = SheetPath(section);
        if (section == "nearby")
        {
            _lastNearby = session.Clock.Now;
        }

        if (section == SteerPicture.ExamineSection && order.ArgBool("appraise", out var appraise) && appraise == true)
        {
            return Appraise(order, session, logic, utc);
        }

        _probedAt[section] = session.Clock.Now;
        var sheet = BuildSheet(section, session, logic, utc, since, limit is { } l ? (int)Math.Min(l, int.MaxValue) : null, ExamineGuid(order), section == SteerPicture.AwaySection ? SteerPicture.AwayPieces(order) : null);
        _spool.Post(new SteerWrite(SteerWriteKind.Replace, path, sheet));
        return Make(order, SteerState.Done, "sheet:" + section, path, session, logic, utc, string.Create(CultureInfo.InvariantCulture, $"{{\"chars\":{sheet.Length}}}"));
    }

    private static string SheetPath(string section) => $"sheets/{section}.json";

    /// <summary>In the world with her description read: only then does a saved sheet or picture say what she is (at character select the state holds nothing of her).</summary>
    private static bool InWorld(IGameSessionView session) => session.State.IsInWorld && session.State.Self.Qualities.IsKnown;

    /// <summary>Offers the live picture, and while she is in the world its in-world copy (<see cref="SteerSpool.InWorldStatusFile"/>).</summary>
    private void PostStatus(IGameSessionView session, AutopilotHostLogic logic, DateTimeOffset utc) => _spool.PostStatus(BuildStatus(session, logic, utc), InWorld(session));

    /// <summary>One section's sheet, built fresh: a probe's with its <c>since</c>, <c>limit</c>, <c>guid</c> and <c>pieces</c>, a save's with none (the newest rows of <c>chat</c> and <c>actions</c>).</summary>
    private string BuildSheet(string section, IGameSessionView session, AutopilotHostLogic logic, DateTimeOffset utc, long? since = null, int? limit = null, uint? guid = null, IReadOnlyList<Lifestone.Client.Session.Mage.WornPiece>? away = null) =>
        section == SteerPicture.RecentSection ? logic.History.Json(utc) : section == SteerPicture.SettingsSection ? SteerPicture.SettingsSheet(logic.Options.SettingsLive, session.State.Self.Qualities.Gender) : SteerPicture.Sheet(section, session, _timers(), new SteerSheetArgs(_orders, since, limit, SteerRun.Of(logic), _log, _dollUi, guid, away));

    private void SaveSheet(string section, IGameSessionView session, AutopilotHostLogic logic, DateTimeOffset utc) =>
        _spool.Post(new SteerWrite(SteerWriteKind.Replace, SheetPath(section), BuildSheet(section, session, logic, utc)));

    /// <summary>
    /// The timed save, once a frame: every <see cref="SheetSaveSeconds"/> a pass over <see cref="SavedSections"/> starts, and it builds at most <see cref="SheetsSavedPerFrame"/> sheets a frame. The first pass starts one
    /// interval after the desk's first frame. A section a probe wrote within the interval is left: the probe's copy holds its own <c>since</c> and <c>limit</c>, and the MCP reads it after the report.
    /// </summary>
    private void TickSave(IGameSessionView session, AutopilotHostLogic logic, DateTimeOffset utc)
    {
        var now = session.Clock.Now;
        if (double.IsNaN(_nextSave))
        {
            _nextSave = now + SheetSaveSeconds;
            return;
        }

        if (_savePos < 0)
        {
            if (now < _nextSave)
            {
                return;
            }

            _savePos = 0;
            _nextSave = now + SheetSaveSeconds;
        }

        for (var built = 0; _savePos < SavedSections.Count && built < SheetsSavedPerFrame;)
        {
            if (!InWorld(session))
            {
                _savePos = -1; // out of the world (a log off, a reconnect): the saved copies stand until the next pass
                return;
            }

            var section = SavedSections[_savePos++];
            if (_probedAt.TryGetValue(section, out var probed) && now - probed < SheetSaveSeconds)
            {
                continue;
            }

            SaveSheet(section, session, logic, utc);
            built++;
        }

        if (_savePos >= SavedSections.Count)
        {
            _savePos = -1;
        }
    }

    /// <summary>
    /// Every section at once, at a log off and at the desk's normal close (she is leaving, so one long frame costs nothing seen). Out of the world the older copies stand: a sheet built then would say less than they do.
    /// </summary>
    private void SaveEverySheet(IGameSessionView session, AutopilotHostLogic logic, DateTimeOffset utc)
    {
        if (!InWorld(session))
        {
            return;
        }

        foreach (var section in SteerPicture.Sections)
        {
            SaveSheet(section, session, logic, utc);
        }
    }

    /// <summary>
    /// A command order (the command registry, 2026-11-17): its line goes to the same runner the chat's does; the report follows the command until it ends. The entry is the envelope's writer's (<c>by</c>, as a queue edit's pause
    /// and resume are; M7 slice S3): a model's <c>command stop</c> names the items it ends <c>stopped-by-&lt;by&gt;</c>, and the writer's own queue edits reach the entry.
    /// </summary>
    private SteerReport Command(SteerOrder order, IGameSessionView session, AutopilotHostLogic logic, DateTimeOffset utc)
    {
        var line = order.Kind switch
        {
            SteerKinds.Trip => "trip",
            SteerKinds.RunQuest => order.ArgText("key") is { } key ? "quest " + key : null,
            _ => order.ArgText("line"),
        };
        if (string.IsNullOrWhiteSpace(line))
        {
            return Make(order, SteerState.Refused, "bad-args", order.Kind == SteerKinds.RunQuest ? "run_quest needs a key" : "command needs a line, as the chat types it (trip, quest <key>, rebuff, ...)", session, logic, utc);
        }

        if (_orders is null)
        {
            return Make(order, SteerState.Refused, "no-runner", "this host has no command runner", session, logic, utc);
        }

        var entry = _orders.Submit(line, "desk", order.Id, person: false, dryRun: order.DryRun, by: order.By, kind: order.Kind); // M7 slice S4: the entry carries the envelope's kind, so a desk built from the book names it again
        if (!entry.Final)
        {
            _commands.Add((order, entry, entry.Version));
        }

        return Report(order, entry, session, logic, utc);
    }

    /// <summary>
    /// Each frame: a command order's report is written again whenever its command moved, and an order still waiting past its expiry is taken off (<c>expired</c>). M7 slice S4, the life split: every entry that joins the queue
    /// has its own life (<see cref="CommandEntry.LifeUtc"/>, which the runner ends by name), the old kinds' (command, trip, run_quest) too, so the take-by bounds only the inbox (<see cref="Judge"/>) and an entry with a life is
    /// never expired here. What is left to this arm is a queue edit's pause, which never joins the queue and keeps its take-by.
    /// </summary>
    private void TickCommands(IGameSessionView session, AutopilotHostLogic logic, DateTimeOffset utc)
    {
        for (var i = _commands.Count - 1; i >= 0; i--)
        {
            var (order, entry, version) = _commands[i];
            if (!entry.Final && entry.LifeUtc is null && entry.State is CommandEntryState.Queued or CommandEntryState.Waiting && utc >= order.ExpiresUtc && _orders!.Cancel(entry, "expired") is null)
            {
                _commands.RemoveAt(i);
                Post(order, Make(order, SteerState.Expired, "expired", $"its {order.ExpiresSeconds} s ended before its safe point", session, logic, utc));
                continue;
            }

            if (entry.Version == version)
            {
                continue;
            }

            if (entry.Final)
            {
                _commands.RemoveAt(i);
            }
            else
            {
                _commands[i] = (order, entry, entry.Version);
            }

            Post(order, Report(order, entry, session, logic, utc));
        }
    }

    private void Post(SteerOrder order, SteerReport report)
    {
        _spool.Post(new SteerWrite(SteerWriteKind.Replace, $"outbox/{order.Id}.json", report.ToJson()));
        _events.Add("order", $"{order.Id} {order.Kind}: {report.State}:{report.Name}");
        _dirty = true;
    }

    private static SteerReport Report(SteerOrder order, CommandEntry entry, IGameSessionView session, AutopilotHostLogic logic, DateTimeOffset utc) =>
        Make(order, StateOf(entry), entry.Name, entry.Detail, session, logic, utc, EntryEvidence(entry, session));

    /// <summary>
    /// An entry's state as a report writes it: every state not final (queued, held, waiting, taken) is <c>running</c> with the entry's own name; an instruction item that the runner ended past its life (cancelled, named
    /// <c>expired</c>) is <c>expired</c>.
    /// </summary>
    private static string StateOf(CommandEntry entry) => entry.State switch
    {
        CommandEntryState.Done or CommandEntryState.Answered => SteerState.Done,
        CommandEntryState.Failed => SteerState.Failed,
        CommandEntryState.Refused => SteerState.Refused,
        CommandEntryState.Cancelled when entry.Name == ExpiredName => SteerState.Expired,
        CommandEntryState.Cancelled => SteerState.Cancelled,
        CommandEntryState.Checked => SteerState.Checked,
        _ => SteerState.Running,
    };

    private static string EntryEvidence(CommandEntry entry, IGameSessionView session) => SteerJson.Text(w =>
    {
        w.WriteStartObject();
        w.WriteString("line", entry.Text);
        w.WriteNumber("number", entry.Number);
        w.WriteString("command_state", entry.State.ToString().ToLowerInvariant());
        w.WriteString("taken_at", entry.Order?.TakenAt);
        if (entry.Group is { } group)
        {
            w.WriteString("group", group);
            w.WriteNumber("item", entry.Item);
            w.WriteString("by", entry.By);
            if (entry.LifeUtc is { } life)
            {
                w.WriteString("life_utc", SteerJson.Utc(life));
            }
        }

        if (entry.Lines.Count > 0)
        {
            w.WriteStartArray("lines");
            foreach (var l in entry.Lines)
            {
                w.WriteStringValue(AutopilotVoice.Of(l, session.State.Self.Qualities.Gender));
            }

            w.WriteEndArray();
        }

        w.WriteEndObject();
    });

    // ---------------------------------------------------------------------------------------------- instructions (M7 slice S3)

    /// <summary>One instruction on the desk: its envelope and its items, each followed to its end.</summary>
    private sealed class InstructGroup(SteerOrder order, IReadOnlyList<InstructRow> rows)
    {
        public SteerOrder Order { get; } = order;

        public IReadOnlyList<InstructRow> Rows { get; } = rows;

        public bool Ended { get; set; }
    }

    /// <summary>One item of an instruction: its id (<c>&lt;id&gt;.&lt;n&gt;</c>), its kind (the item's <c>do</c>), its entry, and what was last written of it.</summary>
    private sealed class InstructRow(string id, string kind, CommandEntry entry)
    {
        public string Id { get; } = id;

        public string Kind { get; } = kind;

        public CommandEntry Entry { get; } = entry;

        public int Version { get; set; } = -1;

        public string? Said { get; set; }
    }

    private static string ItemId(string group, int n) => group + "." + n.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// An <c>instruct</c> order (docs/instructions.md section 3): the body is read all or none (its refusal answers the envelope by name, with the failing item), the items are queued as one group by the runner (a refused group
    /// answers by the group's name and item, and nothing is queued), and each item has its own report from then on, <c>outbox/&lt;id&gt;.&lt;n&gt;.json</c>. The envelope's report stays <c>running:accepted</c> until every item is
    /// final, then ends <c>done</c>, or <c>failed</c> naming the first item that did not end done. A dry run answers <c>checked</c> for the envelope and each item. An item's id and an order's never share a report, either way:
    /// an instruction whose item id an answered order holds is refused <c>bad-id</c> here, and an order that arrives with an item's id is refused <c>bad-id</c> in <see cref="Answer"/>.
    /// </summary>
    private SteerReport Instruct(SteerOrder order, IGameSessionView session, AutopilotHostLogic logic, DateTimeOffset utc)
    {
        var read = InstructBody.Read(order.Args, order.By);
        if (read.Refusal is { } refusal)
        {
            _log.Warn(LogCategory, $"autopilot steer: refused:{refusal}: {order.Id} instruct by {order.By}: {read.Detail}");
            return Make(order, SteerState.Refused, refusal, read.Detail, session, logic, utc, FailedItemEvidence(read.FailedItem));
        }

        var last = ItemId(order.Id, read.Items.Count);
        if (!SteerOrder.IsId(last))
        {
            return Make(order, SteerState.Refused, "bad-id", string.Create(CultureInfo.InvariantCulture, $"the item ids <id>.<n> must pass as order ids (at most 64 characters): {last.Length} characters for {read.Items.Count} item(s); a shorter id leaves room"), session, logic, utc);
        }

        for (var n = 1; n <= read.Items.Count; n++)
        {
            if (_answered.Contains(ItemId(order.Id, n)))
            {
                return Make(order, SteerState.Refused, "bad-id", $"an order {ItemId(order.Id, n)} was answered already: item {n}'s report would replace its report", session, logic, utc);
            }
        }

        if (_orders is null)
        {
            return Make(order, SteerState.Refused, "no-runner", "this host has no command runner", session, logic, utc);
        }

        var items = new CommandItem[read.Items.Count];
        for (var i = 0; i < items.Length; i++)
        {
            items[i] = new CommandItem(read.Items[i].Line, ItemId(order.Id, read.Items[i].N), read.Items[i].Do); // M7 slice S4: each entry carries its item's do (the order book saves it)
        }

        // M7 slice S4: after is the runner's to judge (live, ended done, failed, unknown): a group it refuses (dependency-unknown:<id>, dependency-failed:<id>) answers the envelope by that name, as any group refusal does.
        var group = _orders.SubmitGroup(items, order.Id, order.By, "desk", order.DryRun, read.OnFail, read.Front, utc + read.Life, read.After);
        if (group.Refusal is { } refused)
        {
            var detail = group.FailedItem is { } n ? string.Create(CultureInfo.InvariantCulture, $"item {n} ({read.Items[n - 1].Do}, {ItemId(order.Id, n)}): {group.Detail}; nothing was queued") : group.Detail + "; nothing was queued";
            _log.Warn(LogCategory, $"autopilot steer: refused:{refused}: {order.Id} instruct by {order.By}: {detail}");
            return Make(order, SteerState.Refused, refused, detail, session, logic, utc, FailedItemEvidence(group.FailedItem));
        }

        var rows = new InstructRow[group.Entries.Count];
        for (var i = 0; i < rows.Length; i++)
        {
            rows[i] = new InstructRow(ItemId(order.Id, read.Items[i].N), read.Items[i].Do, group.Entries[i]);
        }

        var record = new InstructGroup(order, rows);
        foreach (var row in rows)
        {
            _itemIds[row.Id] = order.Id; // the guard's other way: an order arriving with this id is refused bad-id (Answer)
            row.Version = row.Entry.Version;
            PostItem(row, ItemReport(row, session, logic, utc));
        }

        if (order.DryRun)
        {
            return Make(order, SteerState.Checked, "dry-run", group.Detail, session, logic, utc, GroupEvidence(record));
        }

        var envelope = EnvelopeReport(record, session, logic, utc);
        if (envelope.State == SteerState.Running)
        {
            _instructs.Add(record); // followed each frame until every item is final (an item already final at once, such as a kill switch's refusal, ends the envelope here)
        }

        return envelope;
    }

    /// <summary>
    /// Each frame: an instruction item's report is written again whenever its entry moved (with an <c>item</c> event when its state or name changed), the envelope's report with the items' states, and once every item is final the
    /// envelope's last report (with its <c>order</c> event).
    /// </summary>
    private void TickInstructs(IGameSessionView session, AutopilotHostLogic logic, DateTimeOffset utc)
    {
        if (_instructs.Count == 0)
        {
            return;
        }

        foreach (var record in _instructs)
        {
            var moved = false;
            foreach (var row in record.Rows)
            {
                if (row.Entry.Version == row.Version)
                {
                    continue;
                }

                row.Version = row.Entry.Version;
                PostItem(row, ItemReport(row, session, logic, utc));
                moved = true;
            }

            if (!moved)
            {
                continue;
            }

            var envelope = EnvelopeReport(record, session, logic, utc);
            if (envelope.State == SteerState.Running)
            {
                _spool.Post(new SteerWrite(SteerWriteKind.Replace, $"outbox/{record.Order.Id}.json", envelope.ToJson())); // the items' states moved; the envelope stays accepted (no event)
                continue;
            }

            record.Ended = true;
            Post(record.Order, envelope);
        }

        _instructs.RemoveAll(static r => r.Ended);
    }

    private SteerReport ItemReport(InstructRow row, IGameSessionView session, AutopilotHostLogic logic, DateTimeOffset utc) =>
        Make(row.Id, row.Kind, StateOf(row.Entry), row.Entry.Name, row.Entry.Detail, session, logic, utc, EntryEvidence(row.Entry, session));

    private void PostItem(InstructRow row, SteerReport report)
    {
        _spool.Post(new SteerWrite(SteerWriteKind.Replace, $"outbox/{row.Id}.json", report.ToJson()));
        var said = report.State + ":" + report.Name;
        if (!string.Equals(said, row.Said, StringComparison.Ordinal))
        {
            row.Said = said;
            _events.Add(ItemEvent, $"{row.Id} {row.Kind}: {said}");
        }

        _dirty = true;
    }

    /// <summary>The envelope's report: <c>running:accepted</c> while an item is not final; then <c>done</c>, or <c>failed</c> named <c>&lt;item id&gt;:&lt;its state&gt;:&lt;its name&gt;</c> for the first item that did not end done.</summary>
    private SteerReport EnvelopeReport(InstructGroup record, IGameSessionView session, AutopilotHostLogic logic, DateTimeOffset utc)
    {
        var evidence = GroupEvidence(record);
        InstructRow? first = null;
        foreach (var row in record.Rows)
        {
            if (!row.Entry.Final)
            {
                var lines = string.Join(" | ", record.Rows.Select(r => r.Entry.Text));
                return Make(record.Order, SteerState.Running, "accepted", string.Create(CultureInfo.InvariantCulture, $"{record.Rows.Count} item(s) in the queue as one group ({lines}); each reports outbox/<id>.<n>.json"), session, logic, utc, evidence);
            }

            if (first is null && row.Entry.State != CommandEntryState.Done)
            {
                first = row;
            }
        }

        if (first is null)
        {
            return Make(record.Order, SteerState.Done, "done", string.Create(CultureInfo.InvariantCulture, $"every item ended done: {string.Join("; ", record.Rows.Select(r => r.Id + " " + r.Entry.Name))}"), session, logic, utc, evidence);
        }

        var state = StateOf(first.Entry);
        return Make(record.Order, SteerState.Failed, $"{first.Id}:{state}:{first.Entry.Name}", $"item {first.Entry.Item} ({first.Kind}, {first.Id}) ended {state}:{first.Entry.Name}: {first.Entry.Detail}", session, logic, utc, evidence);
    }

    private string GroupEvidence(InstructGroup record) => SteerJson.Text(w =>
    {
        w.WriteStartObject();
        w.WriteStartArray("items");
        foreach (var row in record.Rows)
        {
            w.WriteStartObject();
            w.WriteString("id", row.Id);
            w.WriteString("do", row.Kind);
            w.WriteString("state", StateOf(row.Entry));
            w.WriteString("name", row.Entry.Name);
            w.WriteEndObject();
        }

        w.WriteEndArray();
        w.WriteNumber("queue_version", _orders?.QueueVersion ?? 0);
        w.WriteNumber("edit_version", _orders?.MembershipVersion ?? 0);
        w.WriteEndObject();
    });

    private static string? FailedItemEvidence(int? item) => item is { } n ? string.Create(CultureInfo.InvariantCulture, $"{{\"failed_item\":{n}}}") : null;

    /// <summary>
    /// A <c>queue_edit</c> order (docs/instructions.md section 4): compared against the queue's membership version (<c>expect_version</c>, else <c>stale-queue:&lt;v&gt;</c> naming the version now); a director edits only its own items,
    /// the owner's role any model's, and a person's never. Answered at once, except pause and resume, which go to the runner as their commands do and are followed as a command order is. A cancel answers by
    /// <see cref="CancelEdit"/>.
    /// </summary>
    private SteerReport QueueEdit(SteerOrder order, IGameSessionView session, AutopilotHostLogic logic, DateTimeOffset utc)
    {
        var read = QueueEditBody.Read(order.Args);
        if (read.Refusal is { } refusal)
        {
            return Make(order, SteerState.Refused, refusal, read.Detail, session, logic, utc);
        }

        if (_orders is not { } runner)
        {
            return Make(order, SteerState.Refused, "no-runner", "this host has no command runner", session, logic, utc);
        }

        var version = runner.MembershipVersion;
        if (read.ExpectVersion != version)
        {
            var stale = "stale-queue:" + version.ToString(CultureInfo.InvariantCulture);
            return Make(order, SteerState.Refused, stale, string.Create(CultureInfo.InvariantCulture, $"the queue moved since version {read.ExpectVersion}: it is at {version} (status queue.edit_version); read it again and decide"), session, logic, utc, EditEvidence(runner, null));
        }

        if (read.Op is "pause" or "resume")
        {
            var entry = runner.Submit(read.Op, "desk", order.Id, person: false, dryRun: order.DryRun, by: order.By, kind: order.Kind);
            if (!entry.Final)
            {
                _commands.Add((order, entry, entry.Version));
            }

            return Report(order, entry, session, logic, utc);
        }

        if (order.DryRun)
        {
            return Make(order, SteerState.Checked, "dry-run", read.Detail + ": every check passed; nothing was done", session, logic, utc, EditEvidence(runner, null));
        }

        var owner = order.By == OwnerBy;
        switch (read.Op)
        {
            case "cancel":
                return CancelEdit(order, read.Ids, runner, owner, session, logic, utc);

            case "clear":
            {
                var n = runner.ClearBy(order.By, owner);
                return Make(order, SteerState.Done, "cleared", string.Create(CultureInfo.InvariantCulture, $"{n} queued item(s) taken off ({(owner ? "every model's" : order.By + "'s own")}; a person's stay, and the active order)"), session, logic, utc, EditEvidence(runner, null, n));
            }

            case "move":
            {
                var id = read.Ids[0];
                var why = runner.Move(id, read.To!.Value, order.By, owner);
                var detail = string.Create(CultureInfo.InvariantCulture, $"{id} to place {read.To} ({read.To + 1} of the queue, kept between the other items of its group)");
                return why is null
                    ? Make(order, SteerState.Done, "moved", detail, session, logic, utc, EditEvidence(runner, [(id, "moved")]))
                    : Make(order, SteerState.Refused, why, detail, session, logic, utc, EditEvidence(runner, [(id, why)]));
            }

            default: // stop: one stop for the models (command stop and stop_home too)
            {
                var stop = runner.StopAll(order.By, "steer-" + order.Id);
                var name = stop.PersonRuns ? CommandRunner.PersonOrderRuns : stop.WasRunning ? "stopping" : "stopped";
                return Make(order, SteerState.Done, name, stop.Line, session, logic, utc, EditEvidence(runner, null, stop.Cancelled));
            }
        }
    }

    /// <summary>
    /// A queue edit's cancel of <paramref name="ids"/>, in their order. An id that this same edit ended before its own turn came (the rest of a <c>stop-group</c> group, cancelled with the item before it) counts as cancelled, so
    /// the answer does not hang on the ids' order. A running hunt's cancel is taken too: it ends at the next lull (<see cref="CommandRunner.AtLull"/>, its result). The answer: <c>done:cancelled</c> when every id was taken and one
    /// ended now; <c>done:at-lull</c> when every id was taken and each ends at the next lull; <c>done:partly-cancelled</c> when some were taken (the evidence names each id's result, with each refusal); refused by the first
    /// refusal's name only when none was, since a refusal says nothing was done.
    /// </summary>
    private static SteerReport CancelEdit(SteerOrder order, IReadOnlyList<string> ids, CommandRunner runner, bool owner, IGameSessionView session, AutopilotHostLogic logic, DateTimeOffset utc)
    {
        var live = LiveOf(runner, ids); // before the edit: the entries the ids name that are not final yet
        var results = new List<(string Id, string Result)>(ids.Count);
        var words = new List<string>(ids.Count);
        string? first = null;
        foreach (var id in ids)
        {
            var why = runner.CancelItem(id, order.By, owner);
            if (why is null)
            {
                results.Add((id, "cancelled"));
                words.Add(id + " cancelled");
            }
            else if (why == CommandRunner.AtLull)
            {
                results.Add((id, why)); // taken: a hunt has no station in flight, so it ends at the next lull and its report follows
                words.Add($"{id} ends at the next lull ({why})");
            }
            else if (live.TryGetValue(id, out var was) && was is { Final: true, State: CommandEntryState.Cancelled })
            {
                results.Add((id, "cancelled")); // live when the edit began, cancelled by it before its turn: as asked
                words.Add($"{id} cancelled ({was.Name})");
            }
            else
            {
                results.Add((id, why));
                words.Add(id + " " + why);
                first ??= why;
            }
        }

        var cancelled = results.Count(r => r.Result == "cancelled");
        var atLull = results.Count(r => r.Result == CommandRunner.AtLull);
        var detail = string.Create(CultureInfo.InvariantCulture, $"{cancelled + atLull} of {results.Count} cancelled: {string.Join(", ", words)}");
        var evidence = EditEvidence(runner, results);
        if (first is null)
        {
            return Make(order, SteerState.Done, cancelled == 0 ? CommandRunner.AtLull : "cancelled", detail, session, logic, utc, evidence);
        }

        return cancelled + atLull > 0
            ? Make(order, SteerState.Done, "partly-cancelled", detail, session, logic, utc, evidence)
            : Make(order, SteerState.Refused, first, detail, session, logic, utc, evidence);
    }

    /// <summary>The live entries (queued, held, active or paused) whose ids are among <paramref name="ids"/>, by id.</summary>
    private static Dictionary<string, CommandEntry> LiveOf(CommandRunner runner, IReadOnlyList<string> ids)
    {
        var live = new Dictionary<string, CommandEntry>(StringComparer.Ordinal);
        void Note(CommandEntry? entry)
        {
            if (entry is not null && ids.Contains(entry.Id, StringComparer.Ordinal))
            {
                live[entry.Id] = entry;
            }
        }

        foreach (var entry in runner.Queued)
        {
            Note(entry);
        }

        Note(runner.Active);
        Note(runner.Paused);
        return live;
    }

    private static string EditEvidence(CommandRunner runner, IReadOnlyList<(string Id, string Result)>? results, int? count = null) => SteerJson.Text(w =>
    {
        w.WriteStartObject();
        if (results is not null)
        {
            w.WriteStartArray("results");
            foreach (var (id, result) in results)
            {
                w.WriteStartObject();
                w.WriteString("id", id);
                w.WriteString("result", result);
                w.WriteEndObject();
            }

            w.WriteEndArray();
        }

        if (count is { } n)
        {
            w.WriteNumber("count", n);
        }

        w.WriteNumber("queue_version", runner.QueueVersion);
        w.WriteNumber("edit_version", runner.MembershipVersion);
        w.WriteEndObject();
    });

    /// <summary>
    /// A <c>settings</c> order: one line of her settings file (<c>args.section</c>, <c>args.key</c>, <c>args.value</c>; an empty value takes the line out), the owner's alone (<c>owner-only</c>). It is written at once through
    /// the file's own writer (<see cref="AutopilotSettingsLive.Set"/>): <c>done:written</c>, or <c>done:already</c> when the file says so already; a value the file would keep out is refused by name
    /// (<c>settings:&lt;kind&gt;</c>) and nothing is written. Her next safe point reads the file again (the <c>settings</c> sheet's <c>read_revision</c> reaches the answer's <c>revision</c>). A run whose host read no file
    /// refuses it <c>no-settings-file</c>.
    /// </summary>
    private SteerReport SettingsOrder(SteerOrder order, IGameSessionView session, AutopilotHostLogic logic, DateTimeOffset utc)
    {
        var section = order.ArgText("section");
        var key = order.ArgText("key");
        var value = order.ArgText("value");
        var reload = order.ArgText("action") == "reload";
        if (order.Args.ValueKind != JsonValueKind.Object || (reload
            ? order.Args.EnumerateObject().Any(p => p.Name is not ("action" or "character" or "boot"))
            : order.Args.TryGetProperty("action", out _) || section is null || key is null || (value is null && order.Args.TryGetProperty("value", out var given) && given.ValueKind != JsonValueKind.Null)))
        {
            return Make(order, SteerState.Refused, "bad-args", "section and key are text, and value is text or absent (empty or absent takes the line out)", session, logic, utc);
        }

        if (order.By != OwnerBy)
        {
            _log.Warn(LogCategory, $"autopilot steer: refused:owner-only: {order.Id} settings [{section}] {key} by {order.By}: her settings file is the {OwnerBy} role's alone");
            return Make(order, SteerState.Refused, "owner-only", $"her settings file is the {OwnerBy} role's alone; {order.By} may not change it; nothing was written", session, logic, utc);
        }

        if (logic.Options.SettingsLive is not { } live)
        {
            return Make(order, SteerState.Refused, "no-settings-file", "this run read no settings file (a host with no store for it), so none is written; nothing was done", session, logic, utc);
        }

        if (reload)
        {
            // RunSwitch may have selected a different desk since the browser last drew the page.
            if (session.State.Self.Guid == 0 || !string.Equals(order.ArgText("character"), SteerJson.Guid(session.State.Self.Guid), StringComparison.OrdinalIgnoreCase))
            {
                return Make(order, SteerState.Refused, "guard-character", "The character changed. Refresh the page.", session, logic, utc);
            }

            if (_boot == 0 || order.ArgText("boot") != _boot.ToString(CultureInfo.InvariantCulture))
            {
                return Make(order, SteerState.Refused, "guard-boot", "The game restarted. Refresh the page.", session, logic, utc);
            }

            var before = live.Revision;
            var lines = live.ReloadProfile(order.DryRun, logic.Scenario?.Ground.Key, out var accepted);
            var report = SteerJson.Text(w =>
            {
                w.WriteStartObject();
                w.WriteNumber("revision", live.Revision);
                w.WriteNumber("read_revision", live.ReadRevision);
                w.WriteStartArray("lines");
                foreach (var line in lines)
                {
                    w.WriteStringValue(line);
                }

                w.WriteEndArray();
                w.WriteEndObject();
            });
            var result = !accepted ? SteerState.Refused : order.DryRun ? SteerState.Checked : SteerState.Done;
            var name = !accepted ? "reload-refused" : order.DryRun ? "dry-run" : before == live.Revision ? "already" : "queued";
            return Make(order, result, name, lines[0], session, logic, utc, report);
        }

        var set = live.Set(section!, key!, value, order.DryRun);
        var evidence = SteerJson.Text(w =>
        {
            w.WriteStartObject();
            w.WriteString("file", live.File);
            w.WriteString("section", section);
            w.WriteString("key", key);
            w.WriteString("value", value ?? string.Empty);
            w.WriteNumber("revision", set.Revision);
            w.WriteNumber("read_revision", live.ReadRevision);
            w.WriteEndObject();
        });
        if (set.Edit.Name is { } refused)
        {
            _log.Warn(LogCategory, $"autopilot steer: refused:{refused}: {order.Id} settings [{section}] {key} by {order.By}: {set.Edit.Detail}");
            return Make(order, SteerState.Refused, refused, set.Edit.Detail + "; nothing was written", session, logic, utc, evidence);
        }

        if (order.DryRun)
        {
            return Make(order, SteerState.Checked, "dry-run", set.Edit.Detail + "; nothing was written", session, logic, utc, evidence);
        }

        _log.Info(LogCategory, $"autopilot steer: settings {order.Id} by {order.By}: {set.Edit.Detail} in {live.File}, revision {set.Revision}");
        return set.Written
            ? Make(order, SteerState.Done, "written", $"{set.Edit.Detail} in {live.File}: read again at her next safe point (the settings sheet's read_revision reaches {set.Revision.ToString(CultureInfo.InvariantCulture)})", session, logic, utc, evidence)
            : Make(order, SteerState.Done, "already", $"{set.Edit.Detail} ({live.File})", session, logic, utc, evidence);
    }

    /// <summary>
    /// A <c>policy</c> order: read by its body; the built default (<c>default ladder</c>) answers <c>done</c>, named <c>in-force</c>. A pin, unpin, keep or unkeep (docs/instructions.md section 4, "Pins and keeps") is the
    /// owner's alone (<c>owner-only</c>), needs the runner (<c>no-orders</c>), and is stored by it at once (<see cref="CommandRunner.Policy"/>): <c>done:stored</c> or <c>done:already</c>, in force at her next safe point
    /// (<c>status.queue.policy.read_revision</c>). Every rule not built yet is refused by name with its TODO.
    /// </summary>
    private SteerReport PolicyOrder(SteerOrder order, IGameSessionView session, AutopilotHostLogic logic, DateTimeOffset utc)
    {
        var read = PolicyBody.Read(order.Args);
        if (read.Refusal is { } refusal)
        {
            return Make(order, SteerState.Refused, refusal, read.Detail, session, logic, utc);
        }

        if (read.Set == "default")
        {
            var evidence = SteerJson.Text(w =>
            {
                w.WriteStartObject();
                w.WriteString("set", read.Set);
                w.WriteString("value", read.Value);
                w.WriteEndObject();
            });
            return order.DryRun
                ? Make(order, SteerState.Checked, "dry-run", read.Detail + "; nothing was done", session, logic, utc, evidence)
                : Make(order, SteerState.Done, "in-force", read.Detail, session, logic, utc, evidence);
        }

        if (order.By != OwnerBy)
        {
            _log.Warn(LogCategory, $"autopilot steer: refused:owner-only: {order.Id} policy {read.Set} {read.Value} by {order.By}: pins and keeps are the {OwnerBy} role's alone");
            return Make(order, SteerState.Refused, "owner-only", $"policy {read.Set} is the {OwnerBy} role's alone (a person's /{read.Set} too); {order.By} may not set it; nothing was stored", session, logic, utc);
        }

        if (_orders is not { } runner)
        {
            return Make(order, SteerState.Refused, "no-orders", "the run has no command runner (no orders are taken), so no pin or keep can be stored; nothing was stored", session, logic, utc);
        }

        var answer = runner.Policy(read.Set, read.Value, read.Have, order.Id, person: false, order.DryRun, read.Until);
        var stored = SteerJson.Text(w =>
        {
            w.WriteStartObject();
            w.WriteString("set", read.Set);
            w.WriteString("value", read.Value);
            w.WriteNumber("have", read.Have);
            if (read.Until.Level is { } level)
            {
                w.WriteNumber("until_level", level);
            }

            if (read.Until.Hours is { } hours)
            {
                w.WriteNumber("until_hours", hours);
            }

            w.WriteNumber("revision", answer.Revision);
            w.WriteEndObject();
        });
        return answer.Name switch
        {
            "dry-run" => Make(order, SteerState.Checked, answer.Name, answer.Detail, session, logic, utc, stored),
            "stored" or CommandRunner.AlreadyName => Make(order, SteerState.Done, answer.Name, answer.Detail, session, logic, utc, stored),
            _ => Make(order, SteerState.Refused, answer.Name, answer.Detail, session, logic, utc),
        };
    }

    /// <summary>
    /// An <c>exit</c> order (M7 slice S3, the owner's ruling of 2026-11-22): a model ends the run the way the stop file does, without writing the stop file. A job by class, answered by its own branch, never the control branch, so
    /// a watched run with the orders switch takes it. Only the owner's role may send it (<c>owner-only</c>). A person wins as for <c>leave</c> (<see cref="ControlRefusal"/>: the game already leaving, the kill switch, a person's stop
    /// or interruption, each by name), and it is legal in leave's modes. It ends the models' entries <c>exited-by-&lt;by&gt;</c> (<see cref="CommandRunner.ExitBy"/>; a person's stay as they are: the session closes either way), then
    /// leaves as <c>leave</c> does (<see cref="AutopilotHostLogic.Leave"/>: running, the stop file's road home, then the log-off and the quit; off or done, the log-off where she stands), and its report follows the way out to its end
    /// as leave's does (<see cref="Outcome"/>).
    /// </summary>
    private SteerReport Exit(SteerOrder order, IGameSessionView session, AutopilotHostLogic logic, DateTimeOffset utc)
    {
        if (order.By != OwnerBy)
        {
            _log.Warn(LogCategory, $"autopilot steer: refused:owner-only: {order.Id} exit by {order.By}: only the {OwnerBy} role may end the run");
            return Make(order, SteerState.Refused, "owner-only", $"exit is the {OwnerBy} role's alone; {order.By} may not end the run; nothing was done", session, logic, utc);
        }

        if (ControlRefusal(order, session, logic) is { } refusal)
        {
            return Make(order, SteerState.Refused, refusal.Name, refusal.Detail, session, logic, utc);
        }

        if (order.DryRun)
        {
            return Make(order, SteerState.Checked, "dry-run", "every check passed; nothing was done", session, logic, utc);
        }

        var via = "steer-" + order.Id;
        var ended = _orders?.ExitBy(order.By, via) ?? 0; // before the leave: the models' entries end by the exit's own name, not by the stop's
        var evidence = string.Create(CultureInfo.InvariantCulture, $"{{\"exited\":{ended}}}");
        if (logic.Leave(via) is { } stuck)
        {
            // ControlRefusal read leave's modes, so the dial leaves from every mode that reaches here; were it not to, the exit says so by the mode's name.
            _log.Error(LogCategory, $"autopilot steer: failed:{stuck}: {order.Id} exit by {order.By}: the dial cannot leave while {stuck}");
            return Make(order, SteerState.Failed, stuck, $"the dial cannot leave while {stuck}", session, logic, utc, evidence);
        }

        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"autopilot steer: exit {order.Id} by {order.By}: {ended} model order(s) ended exited-by-{order.By}; the game leaves ({logic.Status.LastDecision})"));
        if (Outcome(order, logic, utc) is { } end)
        {
            return Make(order, end.State, end.Name, end.Detail, session, logic, utc, evidence);
        }

        _running.Add(order);
        return Make(order, SteerState.Running, "asked", logic.Status.LastDecision, session, logic, utc, evidence);
    }

    private static string ShotPath(string name) => $"shots/{name}.png";

    private SteerReport Capture(SteerOrder order, IGameSessionView session, AutopilotHostLogic logic, DateTimeOffset utc)
    {
        if (order.ArgText("name") is not { } name || !SteerOrder.IsId(name))
        {
            return Make(order, SteerState.Refused, "bad-args", "capture needs a name that can be a file name", session, logic, utc);
        }

        if (_camera is null)
        {
            return Make(order, SteerState.Refused, "no-camera", "this host has no frame to read", session, logic, utc);
        }

        if (_shot is not null)
        {
            return Make(order, SteerState.Refused, "busy", "the last screenshot is still being saved", session, logic, utc);
        }

        var since = session.Clock.Now - _lastCapture;
        if (since < MinCaptureSeconds)
        {
            return Make(order, SteerState.Refused, "too-soon", string.Create(CultureInfo.InvariantCulture, $"the last screenshot was {since:0.#} s ago; at most one every {MinCaptureSeconds:0} s"), session, logic, utc);
        }

        if (order.DryRun)
        {
            return Make(order, SteerState.Checked, "dry-run", "every check passed; nothing was done", session, logic, utc);
        }

        if (_camera.Take(name) is not { } shot)
        {
            return Make(order, SteerState.Failed, "no-frame", "no frame could be read back", session, logic, utc);
        }

        _lastCapture = session.Clock.Now;
        _shot = (order, shot);
        return Make(order, SteerState.Running, "saving", ShotPath(name), session, logic, utc);
    }

    /// <summary>A capture's report waits for its file and for the frame that paid for it.</summary>
    private void TickCapture(IGameSessionView session, AutopilotHostLogic logic, DateTimeOffset utc)
    {
        if (_shot is not { } taking || taking.Shot.FrameMilliseconds is not { } frame || (!taking.Shot.Saved && taking.Shot.Failure is null))
        {
            return;
        }

        _shot = null;
        var (order, shot) = taking;
        var name = order.ArgText("name")!;
        var evidence = string.Create(CultureInfo.InvariantCulture, $"{{\"readback_ms\":{shot.ReadbackMilliseconds:0.###},\"frame_ms\":{frame:0.###},\"prior_frame_ms\":{shot.PriorFrameMilliseconds:0.###},\"width\":{shot.Width},\"height\":{shot.Height}}}");
        var report = shot.Failure is { } why
            ? Make(order, SteerState.Failed, "not-saved", why, session, logic, utc, evidence)
            : Make(order, SteerState.Done, "shot:" + name, ShotPath(name), session, logic, utc, evidence);
        _spool.Post(new SteerWrite(SteerWriteKind.Replace, $"outbox/{order.Id}.json", report.ToJson()));
        _events.Add("order", $"{order.Id} {order.Kind}: {report.State}:{report.Name}");
    }

    /// <summary>The doll picture's run-folder path for <paramref name="stance"/> (combat or rest).</summary>
    public static string DollPath(string stance) => $"shots/doll-{stance}.png";

    private SteerReport DollRender(SteerOrder order, IGameSessionView session, AutopilotHostLogic logic, DateTimeOffset utc)
    {
        var stance = DollStance.Combat;
        if (order.Args.ValueKind == JsonValueKind.Object && order.Args.TryGetProperty("stance", out var asked))
        {
            if (asked.ValueKind != JsonValueKind.String || asked.GetString() is not { } text || !DollStance.IsKnown(text))
            {
                return Make(order, SteerState.Refused, "bad-args", "doll_render's stance is combat or rest", session, logic, utc);
            }

            stance = text;
        }

        if (_doll is null)
        {
            return Make(order, SteerState.Refused, "no-doll", "this host cannot draw her figure", session, logic, utc);
        }

        if (_dollRender is not null)
        {
            return Make(order, SteerState.Refused, "busy", "the last doll picture is still being drawn or saved", session, logic, utc);
        }

        var since = session.Clock.Now - _lastDoll;
        if (since < MinDollSeconds)
        {
            return Make(order, SteerState.Refused, "too-soon", string.Create(CultureInfo.InvariantCulture, $"the last doll picture was {since:0.#} s ago; at most one every {MinDollSeconds:0} s"), session, logic, utc);
        }

        if (order.DryRun)
        {
            return Make(order, SteerState.Checked, "dry-run", "every check passed; nothing was drawn", session, logic, utc);
        }

        var file = DollPath(stance);
        if (_doll.Render(stance, file, out var refusal) is not { } render)
        {
            var (name, detail) = refusal ?? ("no-figure", "the figure could not be drawn");
            return Make(order, SteerState.Refused, name, detail, session, logic, utc);
        }

        _lastDoll = session.Clock.Now;
        _dollRender = (order, render, SteerGearHash.Of(session.State), session.Clock.Now); // the gear as drawn, not as it is when the report is written
        return Make(order, SteerState.Running, "drawing", file, session, logic, utc);
    }

    /// <summary>A doll render's report waits for its read-back's cost and its file, or for its failure.</summary>
    private void TickDoll(IGameSessionView session, AutopilotHostLogic logic, DateTimeOffset utc)
    {
        if (_dollRender is not { } drawing)
        {
            return;
        }

        var (order, render, gear, started) = drawing;
        string? lost = null;
        if (render.Failure is null && (!render.Saved || render.MainThreadMilliseconds is null))
        {
            var waited = session.Clock.Now - started;
            if (waited < MaxDollSeconds)
            {
                return;
            }

            lost = render.MainThreadMilliseconds is null
                ? string.Create(CultureInfo.InvariantCulture, $"the picture was not read back within {MaxDollSeconds:0} s")
                : string.Create(CultureInfo.InvariantCulture, $"the picture was read back but not saved within {MaxDollSeconds:0} s (the spool's thread is not saving)");
            _log.Warn(LogCategory, $"autopilot steer: doll_render {order.Id}: {lost}");
        }

        _dollRender = null;
        var file = DollPath(render.Stance);
        var evidence = DollEvidence(file, render, gear, utc);
        var report = lost is not null
            ? Make(order, SteerState.Failed, "not-saved", lost, session, logic, utc, evidence)
            : render.Failure is { } why
            ? Make(order, SteerState.Failed, "not-drawn", why, session, logic, utc, evidence)
            : Make(order, SteerState.Done, "doll:" + render.Stance, file, session, logic, utc, evidence);
        _spool.Post(new SteerWrite(SteerWriteKind.Replace, $"outbox/{order.Id}.json", report.ToJson()));
        _events.Add("order", $"{order.Id} {order.Kind}: {report.State}:{report.Name}");
    }

    /// <summary>The <c>doll_render</c> report's evidence (docs/autopilot-steer-contract.md, "The doll picture"). Internal for the tests.</summary>
    internal static string DollEvidence(string file, SteerDollRender render, string gear, DateTimeOffset utc)
    {
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteString("file", file);
            json.WriteString("stance", render.Stance);
            json.WriteNumber("width", render.Width);
            json.WriteNumber("height", render.Height);
            json.WriteString("utc", utc.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture));
            json.WriteString("gear", gear);
            Milliseconds(json, "main_thread_ms", render.MainThreadMilliseconds);
            Milliseconds(json, "setup_ms", render.SetupMilliseconds);
            Milliseconds(json, "pose_ms", render.PoseMilliseconds);
            Milliseconds(json, "readback_ms", render.ReadbackMilliseconds);
            Milliseconds(json, "frame_ms", render.FrameMilliseconds);
            if (render.Style == 0)
            {
                json.WriteNull("style");
            }
            else
            {
                json.WriteString("style", CombatStances.Name(render.Style));
            }

            json.WriteBoolean("style_assumed", render.StyleAssumed);
            if (render.Transparent is { } clear)
            {
                json.WriteBoolean("transparent", clear);
            }
            else
            {
                json.WriteNull("transparent");
            }

            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());

        static void Milliseconds(Utf8JsonWriter json, string name, double? value)
        {
            if (value is { } ms)
            {
                json.WriteNumber(name, Math.Round(ms, 3));
            }
            else
            {
                json.WriteNull(name);
            }
        }
    }

    /// <summary>
    /// The envelope's guard, in order: the boot (M7 slice S4, E13: an order written onto another process's picture is refused first, whatever else it names; a desk whose boot is 0, as in the rigs, never refuses it), the
    /// character, the level, the ground.
    /// </summary>
    private (string Name, string Detail)? GuardRefusal(SteerGuard guard, IGameSessionView session, AutopilotHostLogic logic)
    {
        if (guard.Boot is { } boot && _boot != 0 && boot != _boot)
        {
            return ("guard-boot", string.Create(CultureInfo.InvariantCulture, $"written for boot {boot}; this game started at {_boot}: it restarted since; read status again"));
        }

        var self = session.State.Self.Guid;
        if (guard.CharacterGuid is { } guid && guid != self)
        {
            return ("guard-character", $"written for {SteerJson.Guid(guid)}; this is {SteerJson.Guid(self)}");
        }

        var level = AutopilotHostLogic.LevelOf(session);
        if (level < (guard.LevelMin ?? int.MinValue) || level > (guard.LevelMax ?? int.MaxValue))
        {
            return ("guard-level", string.Create(CultureInfo.InvariantCulture, $"level {level} is outside {guard.LevelMin}-{guard.LevelMax}"));
        }

        var ground = logic.Scenario?.Ground.Key;
        if (guard.Ground is { } wanted && !string.Equals(wanted, ground, StringComparison.Ordinal))
        {
            return ("guard-ground", $"written for {wanted}; the ground is {ground ?? "not known"}");
        }

        return null;
    }

    private static SteerReport Make(SteerOrder order, string state, string name, string detail, IGameSessionView session, AutopilotHostLogic logic, DateTimeOffset utc, string? evidence = null) =>
        Make(order.Id, order.Kind, state, name, detail, session, logic, utc, evidence);

    private static SteerReport Make(string id, string kind, string state, string name, string detail, IGameSessionView session, AutopilotHostLogic logic, DateTimeOffset utc, string? evidence = null) =>
        new(id, kind, state, name, AutopilotVoice.Of(detail, session.State.Self.Qualities.Gender), utc, AutopilotHostLogic.LevelOf(session), logic.Scenario?.Ground.Key, logic.Scenario?.Cycle ?? 0, evidence);

    private void WriteStatusIfDue(IGameSessionView session, AutopilotHostLogic logic, DateTimeOffset utc)
    {
        var now = session.Clock.Now;
        var since = now - _lastStatus;
        if (since < StatusMinSeconds || (since < StatusSeconds && !_dirty))
        {
            return;
        }

        _lastStatus = now;
        _dirty = false;
        if (_orders is { } runner && runner.QueueVersion != _queueWritten)
        {
            _queueWritten = runner.QueueVersion; // the queue's mirror: the queue sheet's body by its own writer, posted before the picture that counts it
            _spool.Post(new SteerWrite(SteerWriteKind.Replace, QueueFile, SteerPicture.Sheet(SteerPicture.QueueSection, session, null, new SteerSheetArgs(runner))));
        }

        PostStatus(session, logic, utc);
    }

    private string BuildStatus(IGameSessionView session, AutopilotHostLogic logic, DateTimeOffset utc)
    {
        var timers = _timers();
        if (!_timersRead || !ReferenceEquals(timers, _timersSeen) || (timers is not null && timers.Version != _timersVersion))
        {
            if (_timersRead)
            {
                _secQuests++; // no bus event carries a quest: the timers' own version, or a different copy of them, is the change
            }

            (_timersSeen, _timersVersion, _timersRead) = (timers, timers?.Version ?? 0, true);
        }

        _waiting.Clear();
        foreach (var (order, entry, _) in _commands)
        {
            if (!entry.Final)
            {
                _waiting.Add(new SteerWaiting(order.Id, order.Kind, entry.Text, entry.Name));
            }
        }

        foreach (var record in _instructs)
        {
            foreach (var row in record.Rows)
            {
                if (!row.Entry.Final)
                {
                    _waiting.Add(new SteerWaiting(row.Id, row.Kind, row.Entry.Text, row.Entry.Name)); // an instruction is listed by its items: the item's id, its do, its line
                }
            }
        }

        var desk = new SteerDeskPicture(_boot, _orders, new SteerSec(_secInv, _secEq, _secSpells, _secBars, _secBuffs, _secSkills, _secQuests), _waiting, _events.Sequence, _built, _runTally, _stats);
        return SteerPicture.Status(new SteerStatusInput(session, logic, utc, ++_sequence, _run, _build, Open, _rebuffMarginSeconds, _overlay?.Version ?? 0, _seatedOverlay, _running.Count > 0 ? _running[0].Id : null, _observeOnly, desk, _ordersOn, _timers()));
    }
}

/// <summary>
/// The event stream (the steer contract, section 8): one JSON object a line, stamped with the time, level, ground and cycle. Read from seams the dial already has: the stage, the tallies and the lines are compared once a frame, and a stop or a chat notice is
/// held until the next frame stamps it. A new scenario re-reads its tallies without an event (a hand-back carries them; a rung move starts them again).
/// </summary>
/// <param name="write">Writes one line.</param>
/// <param name="boot">This process's boot id (M7 slice S2), stamped on every line: <c>seq</c> starts at 1 again in each process, so <c>(boot, seq)</c> names one event across restarts.</param>
/// <param name="sequenceFrom">
/// M7 slice S4: the last <c>seq</c> already given in this process (a reopened desk's, from its closed predecessor's <see cref="DeskHandover.EventsSeq"/>), so the first event here is the next one and <c>(boot, seq)</c> stays unique;
/// 0 for a process's first desk.
/// </param>
/// <param name="linesFrom">
/// M7 slice S4 (the review, desk-spool#5): how many of the run's lines (<see cref="AutopilotHostLogic.Lines"/>) were already told in this process (a reopened desk's, from <see cref="DeskHandover.LinesSeen"/>), so only lines added
/// since are told; 0 for a process's first desk.
/// </param>
public sealed class SteerEventStream(Action<string> write, long boot = 0, long sequenceFrom = 0, int linesFrom = 0)
{
    private readonly Action<string> _write = write ?? throw new ArgumentNullException(nameof(write));
    private readonly long _boot = boot;
    private readonly List<(string Kind, string Text)> _held = [];
    private bool _placeSeen;
    private string? _place;
    private AutopilotScenario? _scenario;
    private int? _runDeaths;
    private (int Retreats, int Trips, int Reconnects, long Spent, int Learned) _tally;
    private AutopilotMode? _mode;
    private string _stage = string.Empty;
    private int _level = -1;
    private int _linesSeen = linesFrom >= 0 ? linesFrom : throw new ArgumentOutOfRangeException(nameof(linesFrom), linesFrom, "a count of lines is never negative");
    private long _sequence = sequenceFrom >= 0 ? sequenceFrom : throw new ArgumentOutOfRangeException(nameof(sequenceFrom), sequenceFrom, "an event seq is never negative");

    /// <summary>M7 slice S4 (the review): how many of the run's lines this stream has told (with those told before it in this process): a reopened desk's stream goes on from it.</summary>
    public int LinesSeen => _linesSeen;

    /// <summary>Holds an event until the next tick stamps it.</summary>
    /// <param name="kind">The event's kind.</param>
    /// <param name="text">What happened.</param>
    public void Add(string kind, string text) => _held.Add((kind, text));

    /// <summary>The last event's <c>seq</c> (0 before any): the live picture's <c>cursors.events_seq</c>.</summary>
    public long Sequence => _sequence;

    /// <summary>One frame: what changed becomes events.</summary>
    /// <param name="session">The session.</param>
    /// <param name="logic">The dial.</param>
    /// <param name="utc">The time.</param>
    public void Tick(IGameSessionView session, AutopilotHostLogic logic, DateTimeOffset utc)
    {
        var scenario = logic.Scenario;
        var level = AutopilotHostLogic.LevelOf(session);
        var ground = scenario?.Ground.Key;
        var cycle = scenario?.Cycle ?? 0;
        foreach (var (kind, text) in _held)
        {
            Emit(kind, AutopilotVoice.Of(text, session.State.Self.Qualities.Gender), utc, level, ground, cycle);
        }

        _held.Clear();
        var stage = scenario?.Stage ?? string.Empty;
        if (logic.Mode != _mode || !string.Equals(stage, _stage, StringComparison.Ordinal))
        {
            _mode = logic.Mode;
            _stage = stage;
            Emit("state", $"{logic.Mode.ToString().ToLowerInvariant()} {stage}".TrimEnd(), utc, level, ground, cycle);
        }

        if (level != _level)
        {
            if (_level > 0 && level > 0)
            {
                Emit("level", string.Create(CultureInfo.InvariantCulture, $"{_level} to {level}"), utc, level, ground, cycle);
            }

            _level = level;
        }

        TickLines(logic, utc, level, ground, cycle);
        if (logic.RunTally is { } run)
        {
            if (_runDeaths is { } before && run.Deaths > before)
            {
                Emit("death", string.Create(CultureInfo.InvariantCulture, $"{before} to {run.Deaths}"), utc, level, ground, cycle);
            }

            _runDeaths = run.Deaths;
        }

        TickTallies(scenario, utc, level, ground, cycle);
        TickPlace(session, utc, level, ground, cycle);
    }

    // M7 slice S2: a "place" event when she enters or leaves one of the travel file's places (read from the table built once; the first frame only notes where she is).
    private void TickPlace(IGameSessionView session, DateTimeOffset utc, int level, string? ground, int cycle)
    {
        if (session.State.Self.Position is not { } at)
        {
            return; // out of the world (a reconnect, a log-off): where she was still stands; only a known position in another place is a move
        }

        var place = TravelRoutes.Default.PlaceAt((ushort)(at.CellId >> 16))?.Key;
        if (!_placeSeen)
        {
            (_placeSeen, _place) = (true, place);
            return;
        }

        if (string.Equals(place, _place, StringComparison.Ordinal))
        {
            return;
        }

        Emit("place", place is null ? "left " + _place : _place is null ? "arrived " + place : $"{_place} to {place}", utc, level, ground, cycle);
        _place = place;
    }

    private void TickLines(AutopilotHostLogic logic, DateTimeOffset utc, int level, string? ground, int cycle)
    {
        var lines = logic.Lines;
        for (var i = Math.Min(_linesSeen, lines.Count); i < lines.Count; i++)
        {
            Emit(lines[i].StartsWith(LadderPrefix, StringComparison.Ordinal) ? "ladder" : "cycle", lines[i], utc, level, ground, cycle);
        }

        _linesSeen = lines.Count;
    }

    private const string LadderPrefix = "[ladder]";

    private void TickTallies(AutopilotScenario? scenario, DateTimeOffset utc, int level, string? ground, int cycle)
    {
        if (scenario is null)
        {
            _scenario = null;
            return;
        }

        var (t, c) = (scenario.Totals, scenario.CycleTally);
        var now = (t.Retreats + c.Retreats, t.Trips + c.Trips, t.Reconnects + c.Reconnects, t.SpentXp + c.SpentXp, t.Learned + c.Learned);
        if (!ReferenceEquals(scenario, _scenario))
        {
            _scenario = scenario;
            _tally = now;
            return;
        }

        void Rise(string kind, long was, long is_)
        {
            if (is_ > was)
            {
                Emit(kind, string.Create(CultureInfo.InvariantCulture, $"{was} to {is_}"), utc, level, ground, cycle);
            }
        }

        Rise("retreat", _tally.Retreats, now.Item1);
        Rise("trip", _tally.Trips, now.Item2);
        Rise("reconnect", _tally.Reconnects, now.Item3);
        Rise("spend", _tally.Spent, now.Item4);
        Rise("learn", _tally.Learned, now.Item5);
        _tally = now;
    }

    private void Emit(string kind, string text, DateTimeOffset utc, int level, string? ground, int cycle) => _write(SteerJson.Text(w =>
    {
        w.WriteStartObject();
        w.WriteNumber("seq", ++_sequence);
        w.WriteNumber("boot", _boot);
        w.WriteString("at_utc", SteerJson.Utc(utc));
        w.WriteString("kind", kind);
        w.WriteString("text", text);
        w.WriteNumber("level", level);
        w.WriteString("ground", ground);
        w.WriteNumber("cycle", cycle);
        w.WriteEndObject();
    }));
}
