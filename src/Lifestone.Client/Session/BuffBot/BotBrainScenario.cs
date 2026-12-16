using System.Globalization;
using System.Numerics;
using DatReaderWriter.Enums;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Navigation;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Credentials;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.World;
using Lifestone.Data.Animation;
using Lifestone.Data.Magic;
using Lifestone.Data.Motion;
using Lifestone.Data.World;
using Lifestone.Net.Session;
using Lifestone.ServerTools;

namespace Lifestone.Client.Session.BuffBot;

/// <summary>
/// The real bot's two files, as text (Lifestone.Client does no file I/O: the host reads and writes them). Null from a load: no file yet.
/// </summary>
public interface IBotFiles
{
    /// <summary>The ledger's text (<see cref="BuffBotLedger.ToJson"/>), or null.</summary>
    string? LoadLedger();

    /// <summary>Writes the ledger's text.</summary>
    /// <param name="json">The text.</param>
    void SaveLedger(string json);

    /// <summary>His settings' text (<see cref="KojiSettings"/>), or null when there is no file: no portals.</summary>
    string? LoadSettings() => null;

    /// <summary>The bank's notebook's text (<see cref="BotBank.ToJson"/>), or null.</summary>
    string? LoadBank();

    /// <summary>Writes the notebook's text.</summary>
    /// <param name="json">The text.</param>
    void SaveBank(string json);
}

/// <summary>
/// M6 item 17 R3c and R4b (m6-plan.md section 3.3, D141-D144): the real buff bot's brain, a long scenario after the login that found Koji with his kit. It runs the day the stand-in runs (<see cref="BuffBotDesk"/>, shared), as a
/// player: its ears read the tells and gives (<see cref="BotEars"/>), ACE casts its spells, and every step is checked after.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><b>Its post.</b> The stand-in's own (<see cref="Post"/>), which the stand-in leaves while the real bot is online (R6, the mod's keeper); while a stand-in stands there all the same (a mod from before R6), the bot stands
/// <see cref="Beside"/> it instead, so the two never stand in one place (<see cref="PostFor"/>, read each step). Off its landblock, or farther than <see cref="PlaceMetres"/>, it is placed there by the mod's <c>place loc</c> (a granted kit, D143: as the stand-in
/// is placed); nearer than that but past <see cref="PostMetres"/>, it walks back (the journey's runner: ACE's walk to a receiver moves it too, and the runner follows it).</item>
/// <item><b>Tells.</b> Each tell is read as the stand-in's hook (<see cref="BotTells"/>). A profile's word needs the teller's level (the fee, D138): the bot appraises the teller (ACE answers any guid, at any distance) and reads
/// its level from the appraisal, never a guess; an appraisal without a level is told <see cref="NoLevel"/>, and nothing is cast.</item>
/// <item><b>Gives.</b> An item that arrives in its pack is matched to ACE's give line by its name (<see cref="BotEars.SameItem"/>), and the giver found by name beside the bot. A Platinum Scarab is a credit, filed with its own materials;
/// anything else is a deposit (<see cref="BotBankClerk.Deposit"/>), banked in the main pack or handed straight back. An item with no give line in <see cref="GiveLineSeconds"/> is logged loudly and left.</item>
/// <item><b>A round</b> casts each line on the teller with the client's targeted cast, in the magic mode with its caster in hand. Before each cast the dance's step is the stand-in's rule (<see cref="BuffBotSelf.Next"/>) over its
/// live vitals, the spell table's costs (base mana: Mana Conversion only saves) and its skills; a line landed only when ACE's "You cast" line names it on the teller; a fizzle is cast again up to
/// <see cref="MaxFizzlesPerLine"/>; ACE's refusals end the round by the desk's endings (components, reach, the teller gone). Before the first line, its own lines due are renewed (the payer hears
/// <see cref="BuffBotWire.Renew"/>); between rounds it renews them ahead of their lapse, one at a time.</item>
/// <item><b>The bank's gives</b> (<see cref="BotBankClerk"/>) go one at a time, never during a cast: told, given, checked (the item left the pack), then the walk back.</item>
/// <item><b>The taper trip</b> is <c>TODO(m6-real-bot-trip-counter)</c>: its trade goes through the quartermaster's vendor counter, the one owner of a vendor send (its count rule is built: <see cref="TapersToBuy"/>). Until then the
/// desk's leave is answered as a failed trip by name, it is not tried again for <see cref="BuffBotWire.RetryTripSeconds"/>, and the rounds go on while the tapers last.</item>
/// <item><b>Portals.</b> A portal tell opens one of the two portals his settings name, by the desk's order rules (<see cref="BotPortals"/>, BotBrainScenario.Portal.cs; docs/session.md section 172).</item>
/// <item><b>Its own materials</b> found in the main pack (a fee, a supply of tapers, its purse) are filed into its side packs by the kit's pack rule, one checked step at a time while it is free (<see cref="FileStep"/>).</item>
/// </list>
/// </remarks>
public sealed partial class BotBrainScenario : IScenario
{
    /// <summary>The scenario's token.</summary>
    public const string ScenarioName = "bot-brain";

    /// <summary>The log category.</summary>
    public const string LogCategory = "bot-brain";

    /// <summary>M6 item 17 R6: the real bot's post, the stand-in's own (<see cref="BuffBotWire.Cell"/>, <see cref="BuffBotWire.X"/>, <see cref="BuffBotWire.Y"/>, <see cref="BuffBotWire.Z"/>): the stand-in yields it while the real bot is online.</summary>
    public static readonly CellFrame Post = new(BuffBotWire.Cell, new AcFrame(new Vector3(BuffBotWire.X, BuffBotWire.Y, BuffBotWire.Z), Quaternion.Identity));

    /// <summary>M6 item 17: 2.5 m east of the stand-in's post, in the same outdoor cell: where the real bot stands while a stand-in stands at the post (a mod from before R6), so the two never stand in one place.</summary>
    public static readonly CellFrame Beside = new(BuffBotWire.Cell, new AcFrame(new Vector3(BuffBotWire.X + 2.5f, BuffBotWire.Y, BuffBotWire.Z), Quaternion.Identity));

    /// <summary>The post now: <see cref="Beside"/> while the stand-in is in view, else <see cref="Post"/>.</summary>
    /// <param name="standInInView">The stand-in (<see cref="BuffBotWire.Guid"/>) is in the bot's view.</param>
    public static CellFrame PostFor(bool standInInView) => standInInView ? Beside : Post;

    /// <summary>How far off its post the bot may stand before it walks back, in metres.</summary>
    public const double PostMetres = 2.0;

    /// <summary>How far off its post (or off its landblock) the bot is placed there instead of walking, in metres.</summary>
    public const double PlaceMetres = 60.0;

    /// <summary>The seconds an arrived item waits for its give line.</summary>
    public const double GiveLineSeconds = 5.0;

    /// <summary>The seconds after a cast's end that ACE's "You cast" line is waited for.</summary>
    public const double CastProofSeconds = 3.0;

    /// <summary>
    /// The source of the bot's casts. A cast from it waits for the bot's hands to come back to Ready, as the automation's does (<c>CastTracker.WaitReason</c>, docs/session.md section 214).
    /// </summary>
    internal const ActionSource CastSource = ActionSource.Host;

    /// <summary>The fizzles one line is tried through (the stand-in's <c>BuffBotCasting.MaxFizzlesPerLine</c>, 3).</summary>
    public const int MaxFizzlesPerLine = 3;

    /// <summary>The seconds a rest waits before the dance is read again while the regeneration has not been measured yet.</summary>
    public const double ProbeRestSeconds = 10.0;

    /// <summary>The seconds between two checks of its own lines between rounds.</summary>
    public const double UpkeepSeconds = BuffBotSelf.SpreadSeconds;

    /// <summary>The seconds after a place in which the bot is not placed again while the read model catches up.</summary>
    public const double PlaceSettleSeconds = 15.0;

    /// <summary>The places one run may take (the start's, then one after each failed walk back); more is a fault.</summary>
    public const int MaxPlaces = 5;

    /// <summary>What the bot tells a teller whose level it could not read.</summary>
    public const string NoLevel = "I could not see your level: tell me your word again.";

    private const uint CreatureEnchantmentSkill = 31;
    private const uint ItemEnchantmentSkill = 32;
    private const uint LifeMagicSkill = 33;
    private const uint ManaConversionSkill = 16;
    private const uint FizzleCode = 0x0402;
    private const uint NoManaCode = 0x0401;
    private const uint NoComponentsCode = 0x0400;
    private const uint OutOfRangeCode = 0x0550;
    private const uint TargetGoneCode = 0x042C;
    private const uint BusyCode = WeenieErrorText.YoureTooBusy;

    private readonly HeadlessJourneyRunnerHost _host;
    private readonly IBotFiles _files;
    private readonly ILogSink _log;
    private readonly Func<DateTime> _utc;
    private readonly double _quitAfter;

    private BuffBotDesk _desk = null!;
    private BotBank _bank = null!;
    private long _mark;
    private HashSet<uint> _held = [];
    private readonly Dictionary<uint, string> _names = [];
    private readonly List<(uint Guid, double Since)> _arrivals = [];
    private readonly List<BotHeard> _giveLines = [];
    private readonly List<BotHeard> _castLines = [];
    private readonly List<(BuffBotCaller Caller, BuffBotHook Hook, IdentifyHandle Handle)> _appraising = [];
    private readonly List<(BuffBotAct Act, uint Wcid, string Name, int FreeBefore, int Capacity, IdentifyHandle Read)> _depositReads = [];
    private readonly Queue<BotBankAct> _gives = new();
    private (BotBankAct Act, ActionHandle Handle)? _giving;
    private ActionHandle? _placing;
    private ITravelLeg? _walk;
    private double _nextSecond;
    private double _upkeepAt;
    private double _restUntil = double.NegativeInfinity;
    private double _started = double.NaN;
    private double _placedAt = double.NegativeInfinity;
    private int _places;
    private CellFrame _post = Post;

    // The cast in hand: a round's line, one of its own lines or a dance step.
    private Job? _job;
    private BuffBotRound? _round;
    private int _line;
    private bool _renewDone;
    private bool _renewTold;
    private bool _danceTold;
    private bool _restTold;
    private int _danceCasts;
    private int _landed;
    private int _fizzled;

    // M7: the order desk (docs/bot-orders.md): its files, the mailbox, the order acting now and when the picture was last written.
    private readonly IBotDeskFiles? _deskFiles;
    private BotOrderDesk? _orders;
    private (BotOrder Order, BotOrderStep Step, IReadOnlyList<KeyValuePair<string, object>> Evidence, ActionHandle Handle)? _ordering;
    private double _pictureAt = double.NegativeInfinity;
    private DateTimeOffset _bootUtc;
    private BotSnapshot? _lastSnapshot;

    // The mana's measured regeneration: the last rise seen while no cast was in hand.
    private (double At, uint Mana)? _manaSeen;
    private double _manaPerSecond;
    private double _manaBeat;

    /// <summary>A brain.</summary>
    /// <param name="host">The journey's runner host: the body, its walks, and the following of ACE's moves.</param>
    /// <param name="files">The ledger's and notebook's files.</param>
    /// <param name="log">Where it logs.</param>
    /// <param name="utc">The wall clock (the host's: the session reads none), for the notebook's dates and the ledger's.</param>
    /// <param name="quitAfterSeconds">How long it runs before it ends with success (the host's limit), or infinity.</param>
    /// <param name="desk">M7: his order desk's files (the MCP's bot tools read his picture there and write his orders; docs/bot-orders.md), or null for none.</param>
    public BotBrainScenario(HeadlessJourneyRunnerHost host, IBotFiles files, ILogSink log, Func<DateTime> utc, double quitAfterSeconds = double.PositiveInfinity, IBotDeskFiles? desk = null)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _files = files ?? throw new ArgumentNullException(nameof(files));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _utc = utc ?? throw new ArgumentNullException(nameof(utc));
        _quitAfter = quitAfterSeconds;
        _deskFiles = desk;
    }

    /// <inheritdoc/>
    public string Name => ScenarioName;

    /// <inheritdoc/>
    public string Stage { get; private set; } = "start";

    /// <inheritdoc/>
    public string? Failure { get; private set; }

    /// <inheritdoc/>
    public double? WhereMaxMetres => null;

    /// <inheritdoc/>
    public long Unmatched => 0;

    /// <summary>The rounds completed.</summary>
    public int Rounds { get; private set; }

    /// <inheritdoc/>
    public ScenarioStatus Step(IGameSessionView session, double now)
    {
        ArgumentNullException.ThrowIfNull(session);
        try
        {
            return Run(session, now);
        }
        catch (InvalidDataException e)
        {
            return Fail(e.Message);
        }
    }

    private ScenarioStatus Run(IGameSessionView session, double now)
    {
        _host.Tick(session, now);
        var self = session.State.Self;
        if (session.State.Phase != SessionPhase.InWorld || !self.Qualities.IsKnown || !self.Inventory.IsKnown || self.Travel != SelfTravel.Present || self.Position is not { } at)
        {
            return ScenarioStatus.Running; // a login or portal space (a place goes through it)
        }

        _post = PostFor(session.State.Objects.TryGet(BuffBotWire.Guid, out var standIn) && standIn?.Position is not null);
        if (Stage == "start")
        {
            return Begin(session, now);
        }

        if (now - _started > _quitAfter)
        {
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"the run's {_quitAfter:0} s are up: {Rounds} rounds; {_desk.Ledger.Summary()}; {_bank.Summary()}"));
            Stage = "done";
            CloseOrders(session, "the run's time is up");
            return ScenarioStatus.Succeeded;
        }

        // The post first: a place in flight, then a walk back.
        if (_placing is { } place)
        {
            if (place.Outcome is not { } placed)
            {
                return ScenarioStatus.Running;
            }

            _placing = null;
            if (!placed.Succeeded)
            {
                return Fail($"the place to its post failed: {placed.Kind} {placed.Detail}");
            }

            _placedAt = now;
            _log.Info(LogCategory, "placed at its post: " + placed.Detail);
            return ScenarioStatus.Running;
        }

        Hear(session, now);
        Arrivals(session, now);
        foreach (var (caller, hook, handle) in _appraising.Where(a => a.Handle.Outcome is not null).ToArray())
        {
            _appraising.RemoveAll(a => ReferenceEquals(a.Handle, handle));
            Appraised(session, caller, hook, now);
        }

        DepositsRead(session);
        TiesRead();

        if (now >= _nextSecond)
        {
            _nextSecond = now + 1.0;
            Sync(session);
            Do(session, _desk.Tick(now), now);
            MeasureMana(session, now);
            Orders(session, now);
        }

        if (_walk is { } walk)
        {
            var status = walk.Step(session, now);
            if (status == TravelStatus.Running)
            {
                return ScenarioStatus.Running;
            }

            _walk = null;
            walk.Dispose();
            if (status == TravelStatus.Failed)
            {
                _log.Warn(LogCategory, $"TODO(m6-real-bot-walk-back): the walk back to its post failed ({walk.Failure}): it is placed there");
                return PlaceAtPost(session, "the walk back failed");
            }

            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"back at its post ({Metres(at, _post):0.0} m off)"));
            return ScenarioStatus.Running;
        }

        if (_job is not null || _round is not null)
        {
            CastStep(session, now);
            return ScenarioStatus.Running;
        }

        if (_portal is not null)
        {
            PortalStep(session, now);
            return ScenarioStatus.Running;
        }

        if (_giving is not null || _gives.Count > 0)
        {
            GiveStep(session, now);
            return ScenarioStatus.Running;
        }

        // M7: an order that acts on his pack, one at a time, once no cast, round or bank give is in hand.
        if (OrderStep(session, now))
        {
            return ScenarioStatus.Running;
        }

        // M7: his items' full stats for the inventory picture: one item examined at a time while he is free (it never holds up the walk back or his own lines).
        Examine(session, now);

        // Idle: off its post, back; else its own lines.
        if (!OnLandblock(at) || Metres(at, _post) > PlaceMetres)
        {
            if (now - _placedAt < PlaceSettleSeconds)
            {
                return ScenarioStatus.Running; // the place is arriving
            }

            if (_places >= MaxPlaces)
            {
                return Fail(string.Create(CultureInfo.InvariantCulture, $"placed {_places} times and still off its post (cell 0x{at.CellId:X8}, {Metres(at, _post):0.0} m off)"));
            }

            return PlaceAtPost(session, string.Create(CultureInfo.InvariantCulture, $"it is in cell 0x{at.CellId:X8}, off its landblock or {Metres(at, _post):0.0} m from its post"));
        }

        if (Metres(at, _post) > PostMetres && _host.Body.Placed)
        {
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"{Metres(at, _post):0.0} m off its post ({(_post == Beside ? "beside the stand-in" : "the stand-in's own")}): it walks back"));
            _walk = _host.Run(session, new TravelRequest(PostDestination(_post), TravelPurpose.Spot, Range: PostMetres / 2), now);
            return ScenarioStatus.Running;
        }

        if (FileStep(session, now))
        {
            return ScenarioStatus.Running;
        }

        if (_desk.Phase == BuffBotPhase.Idle && now >= _upkeepAt && now >= _restUntil)
        {
            _upkeepAt = now + UpkeepSeconds;
            if (SelfDue(session, now, BuffBotSelf.RenewAheadSeconds) is { } due)
            {
                _job = new Job(due.Line.SpellId, 0, due.Line.Spell, JobKind.Own);
                Stage = "upkeep";
            }
        }

        if (_job is not null)
        {
            CastStep(session, now);
        }

        return ScenarioStatus.Running;
    }

    // ------------------------------------------------------------------------------------------------ the start

    private ScenarioStatus Begin(IGameSessionView session, double now)
    {
        var self = session.State.Self;
        var ledgerText = _files.LoadLedger();
        var ledger = ledgerText is null ? BuffBotLedger.Outfit() : BuffBotLedger.FromJson(ledgerText);
        _desk = new BuffBotDesk(ledger, trips: false); // the owner (2026-11-22): it asks its payers for tapers under the restock line, and walks to no shop
        var bankText = _files.LoadBank();
        _bank = bankText is null ? new BotBank() : BotBank.FromJson(bankText);
        _mark = session.State.Chat.Total;
        _held = [.. AllItems(session.State)];
        _started = now;
        _nextSecond = now;
        _upkeepAt = now;

        var caster = self.Inventory.Equipped.Any(e => session.State.Objects.TryGet(e.Guid, out var o) && (o!.ItemType & (CombatModeGuard.ItemTypeCaster | CombatModeGuard.ItemTypeMagicWieldable)) != 0);
        if (!caster)
        {
            return Fail($"no caster in its hand (a cast needs the magic mode, which ACE refuses without one): run --scenario=bot-create, whose kit wears the Training Wand ({BotKit.CasterWcid})");
        }

        var (free, capacity) = MainPack(session.State);
        var check = _bank.Check(MainPackItems(session.State));
        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"the brain starts: {self.Qualities.Level} level, its post 0x{_post.CellId:X8} ({_post.Origin.X:0.0}, {_post.Origin.Y:0.0}; {(_post == Beside ? "beside the stand-in, which is in view" : "the stand-in's own")}), {Metres(self.Position!.Value, _post):0.0} m off; {_desk.Ledger.Summary()}; {_bank.Summary()}; main pack {free} of {capacity} free"));
        if (check.Unclaimed.Count > 0 || check.Missing.Count > 0)
        {
            _log.Warn(LogCategory, string.Create(CultureInfo.InvariantCulture, $"the notebook and the main pack disagree: {check.Unclaimed.Count} item(s) in the main pack it holds for no one ({string.Join(", ", check.Unclaimed.Select(g => $"0x{g:X8}"))}), {check.Missing.Count} it holds that are not in the main pack ({string.Join(", ", check.Missing.Select(e => $"#{e.Number} {e.Name}"))})"));
        }

        Stage = "post";
        PortalsBegin(session);
        if (_deskFiles is not null)
        {
            _bootUtc = Utc();
            _orders = new BotOrderDesk(_deskFiles, _bootUtc, text => _log.Warn(LogCategory, "orders: " + text));
            var turned = _orders.Recover(_bootUtc);
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"orders: the desk opens (kinds {string.Join(", ", BotOrderKinds.All)}); {turned} report(s) left running by the last run answered restarted"));
            Picture(session, now);
        }

        return ScenarioStatus.Running;
    }

    // ------------------------------------------------------------------------------------------------ M7: the order desk (docs/bot-orders.md)

    private DateTimeOffset Utc() => new(DateTime.SpecifyKind(_utc(), DateTimeKind.Utc));

    /// <summary>Once a second: the inbox read (a ping or a credit answered at once; a drop or a give waits for <see cref="OrderStep"/>), and the picture every <see cref="BotOrderDesk.PictureSeconds"/>.</summary>
    private void Orders(IGameSessionView session, double now)
    {
        if (_orders is null || _orders.Closed)
        {
            return;
        }

        var utc = Utc();
        foreach (var order in _orders.Poll(utc, session.State.Self.Guid))
        {
            _log.Info(LogCategory, $"orders: {order.Id} {order.Kind}{(order.DryRun ? " (dry run)" : string.Empty)} from the {order.By}: '{order.Why}'");
            if (order.Kind == BotOrderKinds.Ping)
            {
                _orders.End(order, BotOrderStates.Done, "pong", "his desk is open and reads its inbox", utc);
                continue;
            }

            var answer = BotOrderClerk.Credit(order, View(session));
            if (answer.Refusal is { } refused)
            {
                _log.Warn(LogCategory, $"orders: {order.Id} credit refused {refused}: {answer.Detail}");
                _orders.End(order, BotOrderStates.Refused, refused, answer.Detail, utc, answer.Evidence);
                continue;
            }

            _log.Info(LogCategory, $"orders: {order.Id} {answer.Detail}; {_desk.Ledger.Summary()}");
            if (!order.DryRun)
            {
                _files.SaveLedger(_desk.Ledger.ToJson(_utc()));
                if (answer.Tell is { } line && answer.TellTo is { } to)
                {
                    _names[to.Guid] = to.Name;
                    Tell(session, to.Guid, line);
                }
            }

            _orders.End(order, BotOrderStates.Done, order.DryRun ? "checked" : "credited", answer.Detail, utc, answer.Evidence);
        }

        if (now - _pictureAt >= BotOrderDesk.PictureSeconds)
        {
            Picture(session, now);
        }
    }

    /// <summary>The order that acts on his pack: its outcome read and checked when one is in hand, else the next one planned against the live pack and started. True while one is in hand.</summary>
    private bool OrderStep(IGameSessionView session, double now)
    {
        if (_orders is null)
        {
            return false;
        }

        var utc = Utc();
        if (_ordering is { } acting)
        {
            if (acting.Handle.Outcome is not { } outcome)
            {
                return true;
            }

            _ordering = null;
            Stage = "idle";
            var said = string.Create(CultureInfo.InvariantCulture, $"ACE: {outcome.Kind} 0x{outcome.Code:X4} {outcome.Detail}").Trim();
            var (done, detail, stackAfter) = BotOrderClerk.Check(acting.Step, Carried(session.State), said);
            var evidence = acting.Evidence.Append(new("stack_after", stackAfter)).Append(new("outcome", said)).ToList();
            if (acting.Step.Banked is not null && acting.Step.Target is { } to)
            {
                // A banked piece back to its giver: the notebook strikes it only once it left his pack (the bank's own rule).
                _names[to.Guid] = to.Name;
                DoBank(session, BotBankClerk.Given(_bank, to.Guid, acting.Step.Item, done, done ? null : said));
            }
            else if (acting.Step.Banked is { } dropped && done && _bank.Remove(acting.Step.Item, out _))
            {
                // A banked piece dropped by a forced order: struck once it left his pack, and the notebook saved.
                _log.Warn(LogCategory, $"orders: {acting.Order.Id} dropped banked #{dropped.Number} '{dropped.Name}' 0x{dropped.Item:X8}, held for {dropped.GiverName} (0x{dropped.Giver:X8}), by a forced order: struck from the notebook; {_bank.Summary()}");
                _files.SaveBank(_bank.ToJson(_utc()));
                evidence.Add(new("struck_from_bank", true));
            }

            _log.Info(LogCategory, $"orders: {acting.Order.Id} {acting.Order.Kind} {(done ? "done" : "failed")}: {detail}");
            _orders.End(acting.Order, done ? BotOrderStates.Done : BotOrderStates.Failed, done ? (acting.Order.Kind == BotOrderKinds.Drop ? "dropped" : "given") : "not-seen", detail, utc, evidence);
            Picture(session, now);
            return false;
        }

        while (_orders.Next(utc) is { } order)
        {
            var answer = BotOrderClerk.Plan(order, View(session));
            if (answer.Refusal is { } refused)
            {
                _log.Warn(LogCategory, $"orders: {order.Id} {order.Kind} refused {refused}: {answer.Detail}");
                _orders.End(order, BotOrderStates.Refused, refused, answer.Detail, utc, answer.Evidence);
                continue;
            }

            var step = answer.Step!;
            if (order.DryRun)
            {
                _log.Info(LogCategory, $"orders: {order.Id} {answer.Detail}");
                _orders.End(order, BotOrderStates.Done, "checked", answer.Detail, utc, answer.Evidence);
                continue;
            }

            var handle = step.Kind == BotOrderKinds.Drop
                ? step.Split ? session.Actions.SplitTo3D(step.Item, step.Count, ActionSource.Host) : session.Actions.Drop(step.Item, ActionSource.Host)
                : session.Actions.Give(step.Target!.Value.Guid, step.Item, step.Count, ActionSource.Host);
            _ordering = (order, step, answer.Evidence, handle);
            Stage = "order";
            _log.Info(LogCategory, $"orders: {order.Id} {answer.Detail}");
            _orders.Progress(order, "acting", answer.Detail, utc, answer.Evidence);
            return true;
        }

        return false;
    }

    /// <summary>The seconds between two examines while he is free.</summary>
    public const double ExamineGapSeconds = 0.5;

    /// <summary>How old an item's stats may grow before he examines it again (an item's mana and enchantments move while he wears it).</summary>
    public const double StatsRefreshSeconds = 1800;

    /// <summary>
    /// His items' stats: an item he has not examined yet first, else the one examined longest ago once it is past <see cref="StatsRefreshSeconds"/>, one at a time (ACE answers the appraisal of anything in his own pack in full),
    /// the next no sooner than <see cref="ExamineGapSeconds"/> after. An item whose appraisal did not come is not asked again before its refresh, so nothing loops.
    /// </summary>
    private void Examine(IGameSessionView session, double now)
    {
        if (_orders is null)
        {
            return;
        }

        var state = session.State;
        if (_examining is { } e)
        {
            if (e.Handle.Outcome is not { } outcome)
            {
                return;
            }

            _examining = null;
            _examinedAt[e.Guid] = now;
            if (!session.TryGetAppraisal(e.Guid, out _))
            {
                _log.Warn(LogCategory, $"orders: the examine of 0x{e.Guid:X8} brought no appraisal ({outcome.Kind} 0x{outcome.Code:X4} {outcome.Detail}): its stats stay unread until its refresh in {StatsRefreshSeconds:0} s");
            }

            return;
        }

        if (now < _examineAt)
        {
            return;
        }

        uint next = 0;
        var oldest = double.PositiveInfinity;
        foreach (var item in Carried(state))
        {
            if (!_examinedAt.TryGetValue(item.Guid, out var at))
            {
                if (state.Appraisals.TryGet(item.Guid, out _))
                {
                    _examinedAt[item.Guid] = now; // appraised already (by an earlier look): fresh from now
                    continue;
                }

                next = item.Guid;
                break;
            }

            if (now - at > StatsRefreshSeconds && at < oldest)
            {
                (next, oldest) = (item.Guid, at);
            }
        }

        if (next == 0)
        {
            return;
        }

        _examineAt = now + ExamineGapSeconds;
        _examining = (next, session.Actions.Identify(next, ActionSource.Host));
    }

    private (uint Guid, IdentifyHandle Handle)? _examining;
    private double _examineAt;
    private readonly Dictionary<uint, double> _examinedAt = [];

    /// <summary>What the clerk reads: his pack, his notebook and ledger, the people heard in this run and the players in his view.</summary>
    private BotOrderView View(IGameSessionView session)
    {
        var state = session.State;
        var at = state.Self.Position;
        uint? InView(string name) => at is { } here && state.Objects.NearestNamed(name, here, state.Self.Guid, out var guid) && IsPlayer(guid) ? guid : null;
        return new BotOrderView(state.Self.Guid, TestAccounts.BuffBotCharacter, Carried(state), _bank, _desk.Ledger, _names, InView);
    }

    /// <summary>ACE's player object ids (ObjectGuid.IsPlayer, ACE.Entity/ObjectGuid.cs 21-36 @95ef426d): an order's receiver is a player, never an object that shares a name.</summary>
    private static bool IsPlayer(uint guid) => guid is >= 0x50000001 and <= 0x5FFFFFFF;

    private void Picture(IGameSessionView session, double now)
    {
        _pictureAt = now;
        _lastSnapshot = Snapshot(session);
        _orders?.Picture(_lastSnapshot);
    }

    private void CloseOrders(IGameSessionView? session, string why)
    {
        if (_orders is null || _orders.Closed)
        {
            return;
        }

        var utc = Utc();
        _orders.Close(why, utc);
        var last = session is not null ? Snapshot(session) : _lastSnapshot;
        if (last is not null)
        {
            _orders.Picture(last with { AtUtc = utc, OrdersWaiting = 0, OrderInHand = null }, why);
        }

        _log.Info(LogCategory, "orders: the desk closes: " + why);
    }

    private BotSnapshot Snapshot(IGameSessionView session)
    {
        var state = session.State;
        var self = state.Self;
        var q = self.Qualities;
        BotVital? Vital(uint id) => q.TryGetVitalLevels(id, out var current, out var max) ? new BotVital(current, max) : null;
        var (free, capacity) = MainPack(state);
        var at = self.Position;
        var round = _round is { } r ? new BotRoundView(r.Caller.Name, r.Profile.Key, _line, r.Profile.Lines.Count) : null;
        var carried = Carried(state);
        var appraisals = new Dictionary<uint, Appraisal>();
        foreach (var item in carried)
        {
            if (state.Appraisals.TryGet(item.Guid, out var appraisal))
            {
                appraisals[item.Guid] = appraisal;
            }
        }

        return new BotSnapshot(
            self.Guid,
            TestAccounts.BuffBotCharacter,
            q.Level,
            Utc(),
            _bootUtc,
            Stage,
            _desk.Phase.ToString(),
            Rounds,
            at?.CellId ?? 0,
            at is { } here ? Metres(here, _post) : double.NaN,
            _post == Beside,
            Vital(MageTemplate.MaxHealth),
            Vital(MageTemplate.MaxStamina),
            Vital(MageTemplate.MaxMana),
            round,
            _desk.Ledger,
            _bank,
            free,
            capacity,
            carried,
            _orders?.Waiting ?? 0,
            _orders?.InHand?.Id,
            _placing is not null ? "being placed at his post" : _walk is not null ? "walking back to his post" : null,
            Packs(state, free, capacity),
            appraisals,
            id => session.Spell(id)?.Name);
    }

    /// <summary>His packs' item slots: the main pack (its own capacity, live), then each side pack (its object's ItemsCapacity, as the server described it).</summary>
    private static IReadOnlyList<BotPackView> Packs(GameState state, int free, int capacity)
    {
        var inv = state.Self.Inventory;
        var packs = new List<BotPackView> { new(0, "main pack", capacity - free, capacity) };
        foreach (var e in inv.SidePacks.Where(p => p.ContainerType == ContainerTypeContainer))
        {
            var known = state.Objects.TryGet(e.Guid, out var o) && o is not null;
            packs.Add(new BotPackView(e.Guid, known ? o!.Name : "side pack", inv.ItemsIn(e.Guid).Count, known && o!.Weenie.ItemsCapacity is { } slots ? slots : null));
        }

        return packs;
    }

    /// <summary>Everything he carries as the read model holds it: the main pack (its side packs and foci too), each side pack's items, and what he wears.</summary>
    private static IReadOnlyList<BotCarried> Carried(GameState state)
    {
        var inv = state.Self.Inventory;
        var list = new List<BotCarried>();
        BotCarried Of(uint guid, BotCarriedWhere where, uint container, bool isPack)
        {
            if (!state.Objects.TryGet(guid, out var o) || o is null)
            {
                return new BotCarried(guid, 0, null, 1, where, container, isPack, null, null);
            }

            var w = o.Weenie;
            var look = o.ItemFields();
            var face = new BotItemFace(o.ItemType, look.ValidLocations, w.Priority ?? 0, look.IconId, look.UnderlayId, look.OverlayId, look.UiEffects);
            return new BotCarried(guid, w.WeenieClassId, o.Name, w.StackSize is { } s and > 0 ? s : 1, where, container, isPack, w.Burden, w.Value, face);
        }

        foreach (var e in inv.Pack)
        {
            list.Add(Of(e.Guid, BotCarriedWhere.Main, 0, isPack: false));
        }

        foreach (var pack in inv.SidePacks)
        {
            list.Add(Of(pack.Guid, BotCarriedWhere.Main, 0, isPack: pack.ContainerType == ContainerTypeContainer));
            foreach (var e in inv.ItemsIn(pack.Guid))
            {
                list.Add(Of(e.Guid, BotCarriedWhere.Side, pack.Guid, isPack: false));
            }
        }

        foreach (var worn in inv.Equipped)
        {
            list.Add(Of(worn.Guid, BotCarriedWhere.Worn, 0, isPack: false));
        }

        return list;
    }

    // ACE's ContainerType 1: a container (a side pack); 2 is a focus, which holds nothing (InventoryEntry, the server's ContentProfile).
    private const uint ContainerTypeContainer = 1;

    private ScenarioStatus PlaceAtPost(IGameSessionView session, string why)
    {
        _places++;
        _log.Info(LogCategory, $"placed at its post by the mod's place (a granted kit, D143): {why}");
        _placing = session.Tools.Place(PostDestination(_post, LifestoneHeading(session.State, _post) ?? 0), ActionSource.Host);
        Stage = "post";
        return ScenarioStatus.Running;
    }

    /// <summary>Its post as a place's destination, facing <paramref name="heading"/> (the lifestone's, read live; 0 when it is not in view).</summary>
    /// <param name="post">The post.</param>
    /// <param name="heading">The compass heading.</param>
    internal static TeleportDestination PostDestination(CellFrame post, float heading = 0) =>
        new("Koji's post", [], new WorldLocation("Koji's post", new CellPosition(post.CellId, post.Origin), HasHeight: true, HeadingDegrees: heading), "BotBrainScenario.PostFor: the stand-in's post, or 2.5 m east of it while the stand-in stands there (BuffBotWire)");

    /// <summary>The compass heading from <paramref name="post"/> to the nearest lifestone in view within <see cref="PlaceMetres"/>, read live, or null when none is in view.</summary>
    /// <param name="state">The read model.</param>
    /// <param name="post">The post.</param>
    internal static float? LifestoneHeading(GameState state, CellFrame post)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.Objects.NearestWithFlags(WorldObjectTable.LifestoneFlag, in post, (float)PlaceMetres, out var guid) && state.Objects.TryGet(guid, out var stone) && stone.Position is { } at
            ? PositionFrames.HeadingTo(post, at)
            : null;
    }

    // ------------------------------------------------------------------------------------------------ its ears

    private void Hear(IGameSessionView session, double now)
    {
        foreach (var heard in BotEars.Read(session.State.Chat, ref _mark, session.State.Self.Guid))
        {
            switch (heard.Kind)
            {
                case BotHeardKind.Told:
                    _names[heard.Guid] = heard.Name;
                    _log.Info(LogCategory, $"heard {heard.Name} (0x{heard.Guid:X8}): '{heard.Text}'");
                    if (!BotTells.TryHook(heard.Text, _bank, heard.Guid, out var hook, out var answer))
                    {
                        Tell(session, heard.Guid, answer!);
                        break;
                    }

                    if (hook.Kind == BuffBotHookKind.Word)
                    {
                        // The fee reads the teller's level: appraise it first (ACE answers any guid at any distance).
                        _appraising.Add((new BuffBotCaller(heard.Guid, heard.Name, 0), hook, session.Actions.Identify(heard.Guid, ActionSource.Host)));
                        break;
                    }

                    Do(session, _desk.Hear(new BuffBotCaller(heard.Guid, heard.Name, 0), hook, now), now);
                    break;
                case BotHeardKind.Gave:
                    _giveLines.Add(heard);
                    break;
                case BotHeardKind.Cast:
                    _castLines.Add(heard);
                    break;
            }
        }

        _giveLines.RemoveAll(g => now - g.Time > 4 * GiveLineSeconds);
        _castLines.RemoveAll(g => now - g.Time > 4 * CastProofSeconds);
    }

    private void Appraised(IGameSessionView session, BuffBotCaller caller, BuffBotHook hook, double now)
    {
        if (!session.TryGetAppraisal(caller.Guid, out var appraisal) || !appraisal.Ints.TryGetValue(AppraisalIds.Level, out var level))
        {
            _log.Warn(LogCategory, $"the appraisal of {caller.Name} (0x{caller.Guid:X8}) holds no level: '{hook.Profile?.Key}' is not cast (no guess at the fee)");
            Tell(session, caller.Guid, NoLevel);
            return;
        }

        Do(session, _desk.Hear(caller with { Level = level }, hook, now), now);
    }

    // ------------------------------------------------------------------------------------------------ gives received

    private void Arrivals(IGameSessionView session, double now)
    {
        var state = session.State;
        var items = AllItems(state).ToHashSet();
        foreach (var guid in items.Where(g => !_held.Contains(g) && !_arrivals.Any(a => a.Guid == g)))
        {
            _arrivals.Add((guid, now));
        }

        _held.IntersectWith(items);
        foreach (var (guid, since) in _arrivals.ToArray())
        {
            if (!state.Objects.TryGet(guid, out var item) || item is null)
            {
                continue;
            }

            var stack = item.Weenie.StackSize is { } s and > 0 ? s : 1;
            var line = _giveLines.FirstOrDefault(g => g.Count == stack && BotEars.SameItem(g.Text, item.Name, item.Weenie.PluralName));
            if (line.Name is null)
            {
                if (now - since > GiveLineSeconds)
                {
                    _log.Error(LogCategory, $"TODO(m6-bank-unknown-arrival): '{item.Name}' 0x{guid:X8} (x{stack}) arrived with no give line in {GiveLineSeconds:0} s: left where it is, banked for no one");
                    Settle(guid);
                }

                continue;
            }

            _giveLines.Remove(line);
            Settle(guid);
            if (!state.Objects.NearestNamed(line.Name, state.Self.Position!.Value, state.Self.Guid, out var giver))
            {
                _log.Error(LogCategory, $"TODO(m6-bank-unknown-giver): '{item.Name}' 0x{guid:X8} from {line.Name}, who is not beside the bot: left where it is, banked for no one");
                continue;
            }

            _names[giver] = line.Name;
            var caller = new BuffBotCaller(giver, line.Name, 0);
            if (item.Weenie.WeenieClassId == BuffBotWire.TaperWcid)
            {
                // The owner (2026-11-22): tapers a payer hands it are its supply, not a deposit; FileStep files them with its other materials.
                Sync(session);
                _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"supply: {line.Name} gave {stack} {BuffBotWire.TaperName} (0x{guid:X8}); it holds {_desk.Ledger.Tapers}"));
                Tell(session, giver, BuffBotWire.TapersThanks(stack, _desk.Ledger.Tapers));
                continue;
            }

            if (item.Weenie.WeenieClassId == BuffBotWire.FeeWcid)
            {
                for (var i = 0; i < stack; i++)
                {
                    Do(session, _desk.Hear(caller, new BuffBotHook(BuffBotHookKind.Give), now), now);
                }

                continue;
            }

            Do(session, _desk.Hear(caller, new BuffBotHook(BuffBotHookKind.Deposit, Item: guid), now), now);
        }
    }

    private void Settle(uint guid)
    {
        _arrivals.RemoveAll(a => a.Guid == guid);
        _held.Add(guid);
    }

    // ------------------------------------------------------------------------------------------------ the day's acts

    private void Do(IGameSessionView session, List<BuffBotAct> acts, double now)
    {
        foreach (var act in acts)
        {
            switch (act.Kind)
            {
                case BuffBotActKind.Turn:
                    break; // ACE turns a caster to its target; the bank's gives walk to it
                case BuffBotActKind.Tell:
                    Tell(session, act.Player, act.Text ?? string.Empty);
                    break;
                case BuffBotActKind.Say:
                    session.Actions.Talk(act.Text ?? string.Empty, ActionSource.Host);
                    _log.Info(LogCategory, "says: " + act.Text);
                    break;
                case BuffBotActKind.Round:
                    _round = _desk.Round;
                    (_line, _renewDone, _renewTold, _danceTold, _restTold, _danceCasts, _landed, _fizzled) = (0, false, false, false, false, 0, 0, 0);
                    Stage = "round";
                    break;
                case BuffBotActKind.Leave:
                    // TODO(m6-real-bot-trip-counter): the trip's trade (open Cindrue's shop, sell the surplus scarabs, buy tapers: TapersToBuy) goes through the quartermaster's vendor counter, the one owner of a vendor send
                    // (EngineRatchetTests VendorSends; the counter has a buy and no open or sale yet). Until then the trip fails by name, is not tried for RetryTripSeconds, and the rounds go on while tapers last.
                    _log.Error(LogCategory, $"TODO(m6-real-bot-trip-counter): {_desk.Ledger.Tapers} tapers, under {BuffBotWire.RestockUnder}, and the real bot's trade waits on the quartermaster's vendor counter: the trip fails by name and is not tried for {BuffBotWire.RetryTripSeconds:0} s");
                    Do(session, _desk.TripEnded(false, "TODO(m6-real-bot-trip-counter): the real bot's trade waits on the vendor counter", now), now);
                    break;
                case BuffBotActKind.Log:
                    _log.Info(LogCategory, act.Text ?? string.Empty);
                    break;
                case BuffBotActKind.Save:
                    _files.SaveLedger(_desk.Ledger.ToJson(_utc()));
                    break;
                case BuffBotActKind.Bank:
                    var (free, capacity) = MainPack(session.State);
                    DoBank(session, BotBankClerk.Answer(_bank, act.Bank!.Value, act.Player, free, capacity));
                    break;
                case BuffBotActKind.Deposit:
                    Deposit(session, act);
                    break;
                case BuffBotActKind.Portal:
                    StartPortal(session, act, now);
                    break;
            }
        }
    }

    private void Deposit(IGameSessionView session, BuffBotAct act)
    {
        var state = session.State;
        if (!state.Objects.TryGet(act.Item, out var item) || item is null)
        {
            _log.Error(LogCategory, $"a deposit of 0x{act.Item:X8} that the read model no longer holds: nothing banked");
            return;
        }

        var (free, capacity) = MainPack(state);
        var inMain = state.Self.Inventory.Pack.Any(e => e.Guid == act.Item);
        var container = state.Self.Inventory.SidePacks.Any(e => e.Guid == act.Item);

        // An item ACE put in a side pack came because the main pack was full: it is handed back as full.
        var freeBefore = inMain ? free + 1 : 0;
        if (BotBank.Intake(item.Weenie.WeenieClassId, container, freeBefore) != BotBankIntakeKind.Bank)
        {
            DoBank(session, BotBankClerk.Deposit(_bank, act.Player, Who(act.Player), act.Item, item.Weenie.WeenieClassId, item.Name, container, freeBefore, capacity, _utc()));
            return;
        }

        // A piece is numbered once his own appraisal has read the inscription its giver wrote (docs/session.md section 216).
        _depositReads.Add((act, item.Weenie.WeenieClassId, item.Name, freeBefore, capacity, session.Actions.Identify(act.Item, ActionSource.Host)));
    }

    /// <summary>Each deposit whose appraisal has answered: banked with the inscription it read. One that brought no appraisal is banked uninscribed, loudly.</summary>
    private void DepositsRead(IGameSessionView session)
    {
        foreach (var d in _depositReads.Where(d => d.Read.Outcome is not null).ToArray())
        {
            _depositReads.Remove(d);
            string? inscription = null;
            if (session.TryGetAppraisal(d.Act.Item, out var appraisal) && appraisal is not null && !appraisal.IsNotFound)
            {
                inscription = appraisal.String(BankInscription.InscriptionString);
            }
            else
            {
                var outcome = d.Read.Outcome!.Value;
                _log.Warn(LogCategory, $"TODO(m6-bank-inscription-unread): the appraisal of '{d.Name}' 0x{d.Act.Item:X8} brought nothing ({outcome.Kind} 0x{outcome.Code:X4} {outcome.Detail}): banked with no inscription");
            }

            DoBank(session, BotBankClerk.Deposit(_bank, d.Act.Player, Who(d.Act.Player), d.Act.Item, d.Wcid, d.Name, false, d.FreeBefore, d.Capacity, _utc(), inscription));
        }
    }

    private void DoBank(IGameSessionView session, IReadOnlyList<BotBankAct> acts)
    {
        foreach (var act in acts)
        {
            switch (act.Kind)
            {
                case BotBankActKind.Tell:
                    Tell(session, act.Player, act.Text ?? string.Empty);
                    break;
                case BotBankActKind.Give:
                    _gives.Enqueue(act);
                    break;
                case BotBankActKind.Save:
                    _files.SaveBank(_bank.ToJson(_utc()));
                    break;
                case BotBankActKind.Log:
                    _log.Info(LogCategory, act.Text ?? string.Empty);
                    break;
            }
        }
    }

    private void Tell(IGameSessionView session, uint player, string text)
    {
        if (!_names.TryGetValue(player, out var name))
        {
            _log.Warn(LogCategory, $"0x{player:X8} has no name heard: not told '{text}'");
            return;
        }

        session.Actions.Tell(name, text, ActionSource.Host);
        _log.Info(LogCategory, $"tells {name}: {text}");
    }

    private string Who(uint player) => _names.TryGetValue(player, out var n) ? n : string.Create(CultureInfo.InvariantCulture, $"0x{player:X8}");

    // ------------------------------------------------------------------------------------------------ the bank's gives

    private void GiveStep(IGameSessionView session, double now)
    {
        if (_giving is { } giving)
        {
            if (giving.Handle.Outcome is not { } outcome)
            {
                return;
            }

            _giving = null;
            var left = !AllItems(session.State).Contains(giving.Act.Item);
            var why = left ? null : outcome.Succeeded ? BuffBotBankWire.NoRoomWhy : string.Create(CultureInfo.InvariantCulture, $"{outcome.Kind} 0x{outcome.Code:X4} {outcome.Detail}").Trim();
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"give of 0x{giving.Act.Item:X8} to {Who(giving.Act.Player)}: {outcome.Kind} 0x{outcome.Code:X4}; the item {(left ? "left the pack" : "is still in the pack")}"));
            if (left)
            {
                _held.Remove(giving.Act.Item);
            }

            DoBank(session, BotBankClerk.Given(_bank, giving.Act.Player, giving.Act.Item, left, why));
            return;
        }

        var next = _gives.Dequeue();
        var state = session.State;
        if (!state.Objects.TryGet(next.Item, out var item) || item is null || !AllItems(state).Contains(next.Item))
        {
            DoBank(session, BotBankClerk.Given(_bank, next.Player, next.Item, false, "the bot no longer holds it"));
            return;
        }

        var stack = item.Weenie.StackSize is { } s and > 0 ? s : 1;
        _giving = (next, session.Actions.Give(next.Player, next.Item, stack, ActionSource.Host));
        Stage = "give";
    }

    // ------------------------------------------------------------------------------------------------ the taper trip

    /// <summary>
    /// How many tapers it buys and what they cost: up to <see cref="BuffBotWire.RestockTo"/> held, no more than the stock holds, and no more than the purse pays at her price (<see cref="VendorStock.PriceToBuy(VendorStockEntry, uint)"/>, ACE's rule).
    /// </summary>
    /// <param name="stock">Her open shop.</param>
    /// <param name="taper">The taper's entry in it.</param>
    /// <param name="held">The tapers held.</param>
    /// <param name="purse">The pyreals held.</param>
    public static (int Count, uint Price) TapersToBuy(VendorStock stock, VendorStockEntry taper, int held, long purse)
    {
        ArgumentNullException.ThrowIfNull(stock);
        ArgumentNullException.ThrowIfNull(taper);
        var want = Math.Max(0, BuffBotWire.RestockTo - held);
        if (!taper.IsUnlimited)
        {
            want = Math.Min(want, Math.Max(0, taper.Stack));
        }

        // Her price rounds each created stack, not each taper, and grows with the count: the most the purse pays is found by halving (a unit-price estimate undercounts).
        var (lo, hi) = (0, want);
        while (lo < hi)
        {
            var mid = lo + ((hi - lo + 1) / 2);
            if (stock.PriceToBuy(taper, (uint)mid) <= purse)
            {
                lo = mid;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return lo > 0 ? (lo, stock.PriceToBuy(taper, (uint)lo)) : (0, 0);
    }

    /// <summary>The seconds before a refused filing is read again and sent once more, and between two reads while no side pack has room.</summary>
    public const double FileRetrySeconds = 5.0;

    /// <summary>The sends one item's filing may take: the step, then its one retry.</summary>
    public const int MaxFileSends = 2;

    private (BotKitStep Step, IReadOnlyList<BotHeld> Before, ActionHandle Handle)? _filing;
    private readonly Dictionary<uint, int> _fileSends = [];
    private readonly HashSet<uint> _fileLeft = [];
    private double _fileReadAt = double.NegativeInfinity;
    private string? _fileFault;
    private Func<uint, bool>? _fileWaits;

    /// <summary>
    /// Its own materials (tapers, scarabs, its purse) that sit in the main pack, the bank's, filed into its side packs one step at a time by the kit's pack rule (<see cref="Filing"/>): the step sent, its outcome read, then the
    /// read model checked (<see cref="Filed"/>). A step that fails is read again and sent once more after <see cref="FileRetrySeconds"/>; a second failure leaves that item in the main pack for the run, logged by name. True while
    /// a step is in hand.
    /// </summary>
    private bool FileStep(IGameSessionView session, double now)
    {
        var state = session.State;
        var c = CultureInfo.InvariantCulture;
        if (_filing is { } filing)
        {
            if (filing.Handle.Outcome is not { } outcome)
            {
                return true;
            }

            _filing = null;
            var item = filing.Step.Item;
            var said = string.Create(c, $"{outcome.Kind} 0x{outcome.Code:X4} {outcome.Detail}").Trim();
            if (outcome.Succeeded && Filed(filing.Step, filing.Before, BotKitScenario.Held(state)))
            {
                _fileSends.Remove(item);
                _log.Info(LogCategory, $"filed: {filing.Step.Label} ({said})");
                return false;
            }

            var why = outcome.Succeeded ? "the read model does not show it filed" : said;
            if (_fileSends.GetValueOrDefault(item) < MaxFileSends)
            {
                _fileReadAt = now + FileRetrySeconds;
                _log.Warn(LogCategory, string.Create(c, $"the filing '{filing.Step.Label}' failed: {why}; it is read again and filed once more in {FileRetrySeconds:0} s"));
            }
            else
            {
                _fileLeft.Add(item);
                _log.Error(LogCategory, string.Create(c, $"the filing '{filing.Step.Label}' failed again: {why}; 0x{item:X8} is left in the main pack, the bank's, for this run"));
            }

            return false;
        }

        if (now < _fileReadAt || Filing(state, _bank.Items, _fileWaits ??= FileWaits) is not { } step)
        {
            return false;
        }

        if (step.Kind == BotKitStepKind.Fault)
        {
            _fileReadAt = now + FileRetrySeconds;
            if (!string.Equals(_fileFault, step.Label, StringComparison.Ordinal))
            {
                _fileFault = step.Label;
                _log.Warn(LogCategory, $"{step.Label}: it stays in the main pack, and nothing is sent, until a side pack has room");
            }

            return false;
        }

        _fileFault = null;
        _fileSends[step.Item] = _fileSends.GetValueOrDefault(step.Item) + 1;
        var handle = step.Kind == BotKitStepKind.Merge
            ? session.Actions.MergeStack(step.Item, step.Container, checked((int)step.Amount), ActionSource.Host)
            : session.Actions.MoveToPack(step.Item, step.Container, 0, ActionSource.Host);
        _filing = (step, BotKitScenario.Held(state), handle);
        _log.Info(LogCategory, "files: " + step.Label);
        return true;
    }

    /// <summary>An item the filing leaves alone for now: one waiting for its give line or its appraisal, or one whose filing failed twice.</summary>
    private bool FileWaits(uint guid)
    {
        if (_fileLeft.Contains(guid))
        {
            return true;
        }

        foreach (var a in _arrivals)
        {
            if (a.Guid == guid)
            {
                return true;
            }
        }

        foreach (var d in _depositReads)
        {
            if (d.Act.Item == guid)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The next filing step: the first of its own materials (tapers, scarabs, pyreals) in the main pack that is not banked and not waiting, placed by the kit's pack rule (<see cref="BotKitSteps.PackStep"/>, docs/session.md
    /// section 172). An item with no room is passed over for the next; when none has room, the first one's fault; null when none waits.
    /// </summary>
    /// <param name="state">The session's read model.</param>
    /// <param name="banked">The items the bank's notebook holds.</param>
    /// <param name="waits">True for an item to leave alone for now.</param>
    internal static BotKitStep? Filing(GameState state, IReadOnlyCollection<uint> banked, Func<uint, bool> waits)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(banked);
        ArgumentNullException.ThrowIfNull(waits);
        var any = false;
        foreach (var e in state.Self.Inventory.Pack)
        {
            if (state.Objects.TryGet(e.Guid, out var o) && o is not null && ToFile(e.Guid, o.Weenie.WeenieClassId, banked, waits))
            {
                any = true;
                break;
            }
        }

        if (!any)
        {
            return null;
        }

        var held = BotKitScenario.Held(state);
        var bot = new BotKitSnapshot(state.Self.Guid, 0, new Dictionary<(BotRaiseKind, uint), BotStat>(), new HashSet<uint>(), held, 0, banked as IReadOnlySet<uint> ?? banked.ToHashSet());
        BotKitStep? fault = null;
        foreach (var h in held)
        {
            if (h.Container != state.Self.Guid || h.SidePack || h.Wielded || !ToFile(h.Guid, h.Wcid, banked, waits))
            {
                continue;
            }

            var step = BotKitSteps.PackStep(bot, h, "its own material");
            if (step.Kind != BotKitStepKind.Fault)
            {
                return step;
            }

            fault ??= step;
        }

        return fault;
    }

    /// <summary>
    /// The check after a filing step, on what it held before and after: a move left the item in the side pack it was sent to; a merge left the stack it went onto larger by the amount, and its source gone (a whole stack) or
    /// smaller by it.
    /// </summary>
    /// <param name="step">The step sent.</param>
    /// <param name="before">What the bot held when it was sent.</param>
    /// <param name="after">What it holds now.</param>
    internal static bool Filed(BotKitStep step, IReadOnlyList<BotHeld> before, IReadOnlyList<BotHeld> after)
    {
        ArgumentNullException.ThrowIfNull(step);
        static BotHeld Of(IReadOnlyList<BotHeld> list, uint guid) => list.FirstOrDefault(h => h.Guid == guid);
        switch (step.Kind)
        {
            case BotKitStepKind.Pack:
                return Of(after, step.Item).Container == step.Container;
            case BotKitStepKind.Merge:
                var (source, onto) = (Of(before, step.Item), Of(before, step.Container));
                var (sourceNow, ontoNow) = (Of(after, step.Item), Of(after, step.Container));
                var sourceDone = step.Amount >= source.Stack ? sourceNow.Guid == 0 : sourceNow.Stack == source.Stack - step.Amount;
                return ontoNow.Guid != 0 && ontoNow.Stack == onto.Stack + step.Amount && sourceDone;
            default:
                return false;
        }
    }

    /// <summary>One of its own materials, which live in its side packs and never in the bank (tapers, scarabs, its purse), not banked and not waiting.</summary>
    private static bool ToFile(uint guid, uint wcid, IReadOnlyCollection<uint> banked, Func<uint, bool> waits) =>
        wcid is BuffBotWire.TaperWcid or BuffBotWire.FeeWcid or BotKit.PyrealWcid && !banked.Contains(guid) && !waits(guid);

    // ------------------------------------------------------------------------------------------------ casting: a round, its own lines, the dance

    private enum JobKind
    {
        Line,
        Own,
        Dance,
    }

    private sealed class Job(uint spellId, uint target, string spell, JobKind kind)
    {
        public uint SpellId { get; } = spellId;

        public uint Target { get; } = target;

        public string Spell { get; } = spell;

        public JobKind Kind { get; } = kind;

        public ActionHandle? Handle { get; set; }

        public long Mark { get; set; }

        public double EndedAt { get; set; } = double.NaN;

        public int Fizzles { get; set; }
    }

    private void CastStep(IGameSessionView session, double now)
    {
        var state = session.State;
        if (now < _restUntil)
        {
            return;
        }

        if (_job is { Handle: { } handle } job)
        {
            if (handle.Outcome is not { } outcome)
            {
                return;
            }

            Ended(session, job, outcome, now);
            return;
        }

        if (_job is null && _round is { } round)
        {
            if (!_renewDone)
            {
                if (SelfDue(session, now, BuffBotSelf.RenewAheadSeconds) is { } due)
                {
                    if (!_renewTold)
                    {
                        _renewTold = true;
                        Tell(session, round.Caller.Guid, BuffBotWire.Renew);
                    }

                    _job = new Job(due.Line.SpellId, 0, due.Line.Spell, JobKind.Own);
                }
                else
                {
                    _renewDone = true;
                }
            }

            if (_job is null)
            {
                if (_line >= round.Profile.Lines.Count)
                {
                    EndRound(session, BuffBotRoundEnd.Completed, null, now);
                    return;
                }

                if (!state.Objects.TryGet(round.Caller.Guid, out _))
                {
                    EndRound(session, BuffBotRoundEnd.Gone, $"{round.Caller.Name} is not in the bot's view", now);
                    return;
                }

                var line = round.Profile.Lines[_line];
                _job = new Job(line.SpellId, round.Caller.Guid, line.Spell, JobKind.Line);
            }
        }

        if (_job is not { } next)
        {
            return;
        }

        if (state.Self.Qualities.CombatMode != CombatModes.Magic)
        {
            next.Handle = session.Actions.SetCombatMode(CombatMode.Magic, ActionSource.Host);
            next.Mark = -1; // the mode change, not the cast
            return;
        }

        var info = session.Spell(next.SpellId) ?? throw new InvalidDataException($"TODO(m6-real-bot-spell): the spell table has no spell {next.SpellId} ({next.Spell})");
        if (next.Kind != JobKind.Dance && Dance(session, info, now))
        {
            return;
        }

        next.Mark = state.Chat.Total;
        next.Handle = next.Target == 0 ? session.Actions.Cast(next.SpellId, CastSource) : session.Actions.Cast(next.SpellId, next.Target, CastSource);
        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"cast {next.Spell} ({next.SpellId}) on {(next.Target == 0 ? "itself" : Who(next.Target))}{(next.Fizzles > 0 ? $", try {next.Fizzles + 1}" : string.Empty)}; {Vitals(state)}"));
    }

    /// <summary>The dance before a cast of <paramref name="info"/>: true when a step of it is under way (a dance cast queued, or a rest).</summary>
    private bool Dance(IGameSessionView session, SpellInfo info, double now)
    {
        var q = session.State.Self.Qualities;
        if (!q.TryGetVitalLevels(MageTemplate.MaxMana, out var mana, out var maxMana) || !q.TryGetVitalLevels(MageTemplate.MaxStamina, out var stamina, out var maxStamina))
        {
            throw new InvalidDataException("TODO(m6-real-bot-vitals): the bot's mana or stamina is not in its qualities");
        }

        var trance = DanceSpell(session, BuffBotWire.StaminaToManaSpell);
        var revive = DanceSpell(session, BuffBotWire.RevitalizeSpell);
        var state = new BuffBotDanceState(mana, maxMana, stamina, maxStamina, info.BaseMana, trance?.Cost ?? 0, trance, revive, _manaPerSecond, _manaBeat);
        var step = BuffBotSelf.Next(state);
        var payer = _round?.Caller.Guid;
        switch (step.Kind)
        {
            case BuffBotDanceKind.Paid:
                _danceCasts = 0;
                return false;
            case BuffBotDanceKind.StaminaToMana or BuffBotDanceKind.Revitalize when _danceCasts < BuffBotSelf.MaxDanceCasts:
                _danceCasts++;
                _log.Info(LogCategory, "dance: " + step.Why);
                if (payer is { } p && !_danceTold)
                {
                    _danceTold = true;
                    Tell(session, p, BuffBotWire.Dance);
                }

                var id = step.Kind == BuffBotDanceKind.StaminaToMana ? BuffBotWire.StaminaToManaSpell : BuffBotWire.RevitalizeSpell;
                var dance = new Job(id, 0, step.Kind == BuffBotDanceKind.StaminaToMana ? BuffBotWire.StaminaToManaName : BuffBotWire.RevitalizeName, JobKind.Dance) { Mark = session.State.Chat.Total };
                dance.Handle = session.Actions.Cast(id, CastSource);
                _pending = _job;
                _job = dance;
                return true;
            default:
                var seconds = _manaPerSecond > 0 ? Math.Min(step.RestSeconds, 600) : ProbeRestSeconds;
                _log.Warn(LogCategory, string.Create(CultureInfo.InvariantCulture, $"rest {seconds:0} s: {step.Why}{(_danceCasts >= BuffBotSelf.MaxDanceCasts ? $" (TODO(m6-buffbot-dance): {_danceCasts} dance casts did not pay it)" : string.Empty)}"));
                if (payer is { } who && !_restTold)
                {
                    _restTold = true;
                    Tell(session, who, BuffBotWire.Rest((int)Math.Ceiling(seconds), step.Told));
                }

                _danceCasts = 0;
                _restUntil = now + seconds;
                return true;
        }
    }

    private Job? _pending;

    private BuffBotDanceSpell? DanceSpell(IGameSessionView session, uint id)
    {
        if (session.Spell(id) is not { } info)
        {
            return null;
        }

        var known = session.State.Self.Spellbook.Spells.ContainsKey(id);
        var chance = BuffBotSelf.Chance(Skill(session.State.Self.Qualities, info.School), info.Power);
        return id == BuffBotWire.StaminaToManaSpell
            ? new BuffBotDanceSpell(known, null, chance, info.BaseMana, BuffBotWire.StaminaToManaProportion, BuffBotWire.StaminaToManaLoss)
            : new BuffBotDanceSpell(known, null, chance, info.BaseMana, MinBoost: BuffBotWire.RevitalizeMinBoost);
    }

    private void Ended(IGameSessionView session, Job job, ActionOutcome outcome, double now)
    {
        var c = CultureInfo.InvariantCulture;
        if (job.Mark < 0)
        {
            // The mode change.
            job.Handle = null;
            if (!outcome.Succeeded)
            {
                Abort(session, string.Create(c, $"the magic mode was refused: {outcome.Kind} {outcome.Detail}"), now);
            }

            return;
        }

        if (outcome.Succeeded && job.Kind == JobKind.Line && !Proven(session, job))
        {
            if (double.IsNaN(job.EndedAt))
            {
                job.EndedAt = now;
            }

            if (now - job.EndedAt < CastProofSeconds)
            {
                return; // ACE's line may trail its end
            }

            _log.Warn(LogCategory, $"{job.Spell} on {Who(job.Target)} ended with no 'You cast' line in {CastProofSeconds:0} s: counted as a fizzle");
            outcome = outcome with { Kind = ActionOutcomeKind.ServerError, Code = FizzleCode };
        }

        job.Handle = null;
        job.EndedAt = double.NaN;
        if (outcome.Succeeded)
        {
            _log.Info(LogCategory, $"landed {job.Spell} on {(job.Target == 0 ? "itself" : Who(job.Target))}; {Vitals(session.State)}");
            Next(session, job, landed: true, now);
            return;
        }

        switch (outcome.Code)
        {
            case FizzleCode:
                job.Fizzles++;
                _fizzled++;
                _log.Info(LogCategory, $"{job.Spell} fizzled ({job.Fizzles} of {MaxFizzlesPerLine})");
                if (job.Fizzles >= MaxFizzlesPerLine)
                {
                    _log.Warn(LogCategory, $"{job.Spell} fizzled {job.Fizzles} times: passed over");
                    Next(session, job, landed: false, now);
                }

                return;
            case NoManaCode:
                _log.Warn(LogCategory, $"{job.Spell}: ACE says the mana is short ({Vitals(session.State)}): the dance is read again");
                _restUntil = now + 1.0;
                return;
            case BusyCode:
                _restUntil = now + 1.0;
                return;
            case NoComponentsCode when job.Kind == JobKind.Line:
                EndRound(session, BuffBotRoundEnd.OutOfComponents, ShortOf(session.State), now);
                return;
            case OutOfRangeCode when job.Kind == JobKind.Line:
                EndRound(session, BuffBotRoundEnd.OutOfReach, $"{Who(job.Target)} stood past {job.Spell}'s reach", now);
                return;
            case TargetGoneCode when job.Kind == JobKind.Line:
                EndRound(session, BuffBotRoundEnd.Gone, $"{Who(job.Target)} left (ACE: target not acquired)", now);
                return;
            default:
                _log.Error(LogCategory, string.Create(c, $"{job.Spell}: {outcome.Kind} 0x{outcome.Code:X4} {outcome.Detail}: passed over"));
                Next(session, job, landed: false, now);
                return;
        }
    }

    private void Next(IGameSessionView session, Job job, bool landed, double now)
    {
        switch (job.Kind)
        {
            case JobKind.Dance:
                _job = _pending;
                _pending = null;
                break;
            case JobKind.Own:
                _job = null;
                if (!landed && _round is not null)
                {
                    _renewDone = true; // its own line that will not land is not tried again before this round's lines
                }

                break;
            default:
                _job = null;
                _line++;
                if (landed)
                {
                    _landed++;
                }

                break;
        }
    }

    private void EndRound(IGameSessionView session, BuffBotRoundEnd end, string? detail, double now)
    {
        var round = _round;
        _job = null;
        _pending = null;
        _round = null;
        if (end == BuffBotRoundEnd.Completed)
        {
            Rounds++;
        }

        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"round '{round?.Profile.Key}' for {round?.Caller.Name}: {end}{(detail is null ? string.Empty : " (" + detail + ")")}: {_landed} landed, {_fizzled} fizzles; {Vitals(session.State)}"));
        Stage = "idle";
        Do(session, _desk.RoundEnded(end, detail, now), now);
    }

    private void Abort(IGameSessionView session, string why, double now)
    {
        _log.Error(LogCategory, why);
        if (_round is not null)
        {
            EndRound(session, BuffBotRoundEnd.Gone, why, now);
        }

        _job = null;
        _pending = null;
        _restUntil = now + ProbeRestSeconds;
    }

    private bool Proven(IGameSessionView session, Job job)
    {
        var target = Who(job.Target);
        var table = session.Spell(job.SpellId)?.Name;
        bool Named(string spell) => string.Equals(spell, job.Spell, StringComparison.OrdinalIgnoreCase) || (table is not null && string.Equals(spell, table, StringComparison.OrdinalIgnoreCase));
        var at = _castLines.FindIndex(l => Named(l.Text) && string.Equals(l.Name, target, StringComparison.OrdinalIgnoreCase));
        if (at < 0)
        {
            return false;
        }

        _castLines.RemoveAt(at);
        return true;
    }

    private BuffBotSelfStatus? SelfDue(IGameSessionView session, double now, double ahead)
    {
        var q = session.State.Self.Qualities;
        var status = new List<BuffBotSelfStatus>();
        foreach (var line in BuffBotSelf.Wanted([BuffBotSchool.Creature, BuffBotSchool.Life]))
        {
            var info = session.Spell(line.SpellId);
            var known = info is not null && session.State.Self.Spellbook.Spells.ContainsKey(line.SpellId);
            var chance = info is null ? 0 : BuffBotSelf.Chance(Skill(q, info.School), info.Power);
            status.Add(new BuffBotSelfStatus(line, known, chance, SecondsLeft(q, line.SpellId, now)));
        }

        return BuffBotSelf.Due(status, ahead);
    }

    /// <summary>ACE's time left on the bot's own enchantment of <paramref name="spellId"/>: <c>Duration + StartTime</c> when it arrived (EnchantmentManager.cs 188), less the time since; 0 when none.</summary>
    private static double SecondsLeft(PlayerQualities q, uint spellId, double now)
    {
        var left = 0.0;
        foreach (var active in q.ActiveEnchantments)
        {
            var e = active.Enchantment;
            if (e.SpellId == spellId && e.Duration > 0)
            {
                left = Math.Max(left, e.Duration + e.StartTime - (now - active.ReceivedSeconds));
            }
        }

        return Math.Max(0, left);
    }

    /// <summary>
    /// The bot's skill in a school as ACE builds it before buffs: its InitLevel and ranks, and the attributes' share <c>round((Focus + Self) / 4)</c> of their creation values and ranks (AttributeFormula.cs 55-69;
    /// <see cref="BuffBotSelf.Skill"/>). Its own Focus, Willpower and mastery lines only raise it, so the chance read from it is the least the cast has.
    /// </summary>
    private static uint Skill(PlayerQualities q, MagicSchool school)
    {
        var id = school switch
        {
            MagicSchool.CreatureEnchantment => CreatureEnchantmentSkill,
            MagicSchool.LifeMagic => LifeMagicSkill,
            MagicSchool.ItemEnchantment => ItemEnchantmentSkill,
            _ => ManaConversionSkill,
        };
        if (!q.TryGetSkill(id, out var skill) || !q.TryGetAttribute(MageTemplate.Focus, out var focus) || !q.TryGetAttribute(MageTemplate.Self, out var self))
        {
            return 0;
        }

        return BuffBotSelf.Skill(skill.Init + skill.Ranks, focus.Start + focus.Ranks, self.Start + self.Ranks, id == ManaConversionSkill ? 6u : 4u, 0);
    }

    /// <summary>ACE's regeneration as the bot sees it: a rise of its mana while no cast is in hand, over the seconds since the last one (both its rate and its beat).</summary>
    private void MeasureMana(IGameSessionView session, double now)
    {
        if (!session.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxMana, out var mana, out _))
        {
            return;
        }

        if (_job is not null || _manaSeen is not { } seen || mana < seen.Mana)
        {
            _manaSeen = (now, mana);
            return;
        }

        if (mana > seen.Mana)
        {
            var seconds = now - seen.At;
            if (seconds > 0)
            {
                _manaPerSecond = (mana - seen.Mana) / seconds;
                _manaBeat = seconds;
            }

            _manaSeen = (now, mana);
        }
    }

    // ------------------------------------------------------------------------------------------------ its pack

    /// <summary>The live pack into the ledger (the real bot's pack is the truth; the credits are the ledger's own).</summary>
    private void Sync(IGameSessionView session)
    {
        var state = session.State;
        int Count(uint wcid) => AllItems(state).Sum(g => state.Objects.TryGet(g, out var o) && o!.Weenie.WeenieClassId == wcid ? (o.Weenie.StackSize is { } s and > 0 ? s : 1) : 0);
        var ledger = _desk.Ledger;
        ledger.Tapers = Count(BuffBotWire.TaperWcid);
        ledger.Scarabs = Count(BuffBotWire.FeeWcid);
        ledger.Pyreals = Count(BotKit.PyrealWcid);
    }

    private static string ShortOf(GameState state)
    {
        int Count(uint wcid) => AllItems(state).Sum(g => state.Objects.TryGet(g, out var o) && o!.Weenie.WeenieClassId == wcid ? (o.Weenie.StackSize is { } s and > 0 ? s : 1) : 0);
        return Count(BuffBotWire.FeeWcid) == 0 ? BuffBotWire.ScarabName : BuffBotWire.TaperName;
    }

    private static IEnumerable<uint> AllItems(GameState state)
    {
        var inv = state.Self.Inventory;
        foreach (var e in inv.Pack)
        {
            yield return e.Guid;
        }

        foreach (var pack in inv.SidePacks)
        {
            yield return pack.Guid;
            foreach (var e in inv.ItemsIn(pack.Guid))
            {
                yield return e.Guid;
            }
        }
    }

    private static IReadOnlyList<uint> MainPackItems(GameState state) => [.. state.Self.Inventory.Pack.Select(e => e.Guid)];

    /// <summary>The main pack's free item slots and its capacity (the bot's own ItemsCapacity, live).</summary>
    private static (int Free, int Capacity) MainPack(GameState state)
    {
        var capacity = state.Objects.TryGet(state.Self.Guid, out var me) && me!.Weenie.ItemsCapacity is { } items and > 0
            ? items
            : state.Self.Qualities.TryGetInt(6, out var held) && held > 0 ? held : throw new InvalidDataException("TODO(m6-real-bot-capacity): the bot's ItemsCapacity (PropertyInt 6) is in neither its object nor its qualities");
        return (Math.Max(0, capacity - state.Self.Inventory.Pack.Count), capacity);
    }

    private static string Vitals(GameState state)
    {
        var q = state.Self.Qualities;
        return q.TryGetVitalLevels(MageTemplate.MaxMana, out var m, out var mm) && q.TryGetVitalLevels(MageTemplate.MaxStamina, out var s, out var sm)
            ? string.Create(CultureInfo.InvariantCulture, $"mana {m} of {mm}, stamina {s} of {sm}")
            : "vitals unread";
    }

    private static bool OnLandblock(CellFrame at) => at.CellId >> 16 == Post.CellId >> 16;

    private static double Metres(CellFrame a, CellFrame b) => a.ToGlobal().DistanceTo(b.ToGlobal());

    private ScenarioStatus Fail(string why)
    {
        Failure = why;
        _log.Error(LogCategory, "the brain stops: " + why);
        CloseOrders(null, "the brain stopped: " + why);
        return ScenarioStatus.Failed;
    }
}
