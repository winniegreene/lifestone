using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Data.CharacterCreation;

namespace Lifestone.Client.Session.Mage;

/// <summary>Why an <see cref="XpSpendRule"/> run ended (<see cref="XpSpendRule.End"/>).</summary>
public enum XpSpendEnd
{
    /// <summary>The run has not ended (or has not begun).</summary>
    None,

    /// <summary>The unassigned experience does not cover the next rank of any stat the plan still raises (each such stat is named once and passed over; the pool grows until one is covered). Not a failure: with nothing to cover, <c>spent_xp=0</c>.</summary>
    PoolCoversNothing,

    /// <summary>The owner's skill change has a later release level for this XP.</summary>
    BankedForMeleeDefense,

    /// <summary>Every stat the planner raises is at its planned rank for the experience the character has earned, or (M6 item 14) is held to the next allocation by the account of the owner's caps: nothing is left to raise now.</summary>
    PlanReached,

    /// <summary>The raises of one call reached <see cref="XpSpendRule.MaxRaises"/> (Lifestone's own bound); more may be left, and the caller may call again.</summary>
    RaiseCap,

    /// <summary>The call's time bound (<see cref="XpSpendRule.MaxSeconds"/>, Lifestone's own) passed; no further raise was sent.</summary>
    TimeBound,

    /// <summary>A raise was refused or did not complete (<see cref="XpSpendRule.Failure"/> names it). Nothing is retried.</summary>
    Refused,

    /// <summary>The character's description has not arrived: its stats and experience are unknown (<see cref="XpSpendRule.Failure"/> says so).</summary>
    Unread,

    /// <summary>A raise ran under dry run: it was logged and not sent, so nothing was spent.</summary>
    DryRun,
}

/// <summary>
/// A character's experience spending: whenever the unassigned experience covers the next rank of a stat <see cref="MageSpendingPlanner"/>'s order still raises, raise it (the first
/// stat of the order that the pool covers) through ACE's raise actions (<see cref="IActionApi.RaiseSkill"/>, <see cref="IActionApi.RaiseAttribute"/>, <see cref="IActionApi.RaiseVital"/>), one rank and one action at a time,
/// waiting for the server's answer (the stat's private update, or ACE's told refusal, or the action's timeout) before the next. A small runner a station or a loop calls: <see cref="Begin(IGameSessionView, IActionApi)"/>, <see cref="Tick"/> until <see cref="Done"/>, then
/// <see cref="Fields"/> (<c>spent_xp=&lt;sum&gt; raises=&lt;n&gt;</c>).
/// </summary>
/// <remarks>
/// <para><b>The order.</b> The planner (<see cref="MageSpendingPlanner.Compute"/>) turns an amount of experience into target ranks, listed in the order of the character's split (<see cref="SpendSplit"/>): a mage's is the magic schools with her defenses,
/// Focus and Self, Mana Conversion, Max Mana, then the pool of the rest; the swordsman's is on his role. The rule computes the plan for <i>all</i> the experience the character has earned (<c>TotalExperience</c>: what is spent on stats plus the unassigned pool; ACE spends only the available part), so the
/// plan is the character as the planner would have built it from nothing. Walking the plan in its order, the first stat whose ranks are under its target is the one raised next, by one rank, for exactly that rank's
/// cost (the rank's cumulative XpTable entry less the experience already spent on it). The price list is the stat's own class (a specialised skill's list prices a specialised skill). A stat whose next rank the pool does not
/// cover is passed over, named once (<see cref="Unaffordable"/>, <see cref="FirstUnaffordable"/>), and the walk goes on down the order to the first stat the pool does cover (M5 item 3 fix F3, review 3-R7: the spec's "whenever
/// the unassigned pool covers the next rank" is read per stat, so one dear rank never keeps a cheaper planned rank unbought). When no planned stat's next rank is covered the run ends with
/// <see cref="XpSpendEnd.PoolCoversNothing"/> and <see cref="PoolNote"/> names the pool and the cheapest next rank; the pool grows until one is covered.</para>
/// <para><b>ACE's rules this rests on</b> (all ACEmulator/ACE@95ef426d, <c>Source/ACE.Server/WorldObjects</c>). The raise actions: <c>Player_Attributes.cs</c> <c>HandleActionRaiseAttribute</c> 13-58 (an amount over the available
/// experience is dropped, 21-26; a refused spend sends "Your attempt to raise {attribute} has failed.", 29-33), <c>Player_Vitals.cs</c> <c>HandleActionRaiseVital</c> 20-64 (an amount over the available experience sends the same
/// line, 28-39), <c>Player_Skills.cs</c> <c>HandleActionRaiseSkill</c> 21-62 (a skill that is not trained or specialised, or an amount over the available experience, is dropped with a log line only, 25-35: no refusal
/// reaches the client). Each spend (<c>SpendAttributeXp</c> 75-107, <c>SpendVitalXp</c> 67-99, <c>SpendSkillXp</c> 69-110): a stat at its maximum rank is refused (80, 72, 81), an amount over the experience left to the
/// maximum rank is dropped whole (86-91, 78-83, 87-92), the experience comes off the pool by <c>Player_Xp.cs</c> <c>SpendXP</c> 352-363 (which also sends the AvailableExperience update, the first answer to a raise), then
/// the experience spent is added (102, 94, 103) and the ranks are recomputed from the experience spent in total (105, 97, 106: <c>CalcAttributeRank</c>, <c>CalcVitalRank</c>, <c>CalcSkillRank</c>). So a rank's price is
/// the XpTable's cumulative difference, ACE takes any amount up to the maximum rank (one rank at a time is this rule's choice), and the ranks follow the experience spent, not the number of raises.</para>
/// <para><b>Never off the plan.</b> Only a stat the plan lists with ranks above the character's is raised. A stat the planner does not raise is never touched. A skill the plan lists but the character holds untrained
/// (or does not have), and a stat at its rank cap, are skipped and counted (<see cref="Skipped"/>, <see cref="FirstSkip"/>): ACE tells no refusal for an untrained skill's raise, so it is not sent.</para>
/// <para><b>The account.</b> For a ladder's character the caps are hard rules of the spend, not only of the plan: Max Health and Endurance cost at most the ladder's <c>aim_percent</c> of the experience earned each, any other attribute its <c>max_percent</c>, and the rest goes to
/// the stats of the split's <see cref="SpendSplit.Rest"/> (a stat its <see cref="SpendSplit.MayRaise"/> does not name is never raised, whatever a plan lists). Every raise of a bound stat is checked twice (<see cref="Account"/>): against its running share of all the experience earned, and
/// against the same percent of this allocation (the unassigned experience the first call found; a call that follows a raise-cap end goes on with the same allocation), so no allocation catches a stat up to its cap in one go. <b>Floors against caps:</b> the cap wins.
/// The Strength floor is cut to <c>max_percent</c> and the health floor to <c>aim_percent</c> a stat, a floor the account holds does not make the pool wait, and a floor that wants more than its cap allows is said once by name (<c>xp: cap:</c>, <see cref="CapConflicts"/>). The one
/// exception is a load she cannot run under (<see cref="StrengthFloor.CannotRun"/>): the least Strength that cures it (<see cref="StrengthFloor.CureWant"/>) is bought over both checks and named at every call (<c>xp: cure:</c>). What no rule's next rank takes stays
/// unassigned (banked) and the summary line says so (<see cref="SharesNote"/>, <c>xp: shares:</c>).</para>
/// <para><b>His own buffs' ranks</b> (docs/hazzard.md, "How he spends experience"). For a role whose split names them (<see cref="SpendSplit.OwnBuffs"/>): the ranks that bring the next level of a line he casts himself under the ladder's
/// buff bar are bought after the floors and before every share. A mage's are pushed inside her magic share (<see cref="BuffReach.Push"/>). Each is logged (<c>xp: push:</c>) and each raise names the rule.</para>
/// <para><b>The caster's points.</b> For a ladder's character that fights with a caster, given the casters she holds (<c>casterFacts</c>): when one short of a skill-base
/// wield requirement beats her held caster by the swap margin as if wielded, and its points can be bought from this allocation and the next one or two, the best of them by its gain for the experience has its ranks pushed in the magic skills'
/// share (<see cref="CasterSpend"/>): after the floors and before every share, each raise named (<c>xp: raise ... (the caster's points ...)</c>), the decision and every other caster on their lines (<c>xp: caster:</c>). The caps stand (no skill is bound
/// by them) and the rest of the allocation is spent as before. One out of reach is logged with its numbers and changes nothing.</para>
/// <para><b>Arcane Lore.</b> For the ladder's character, given the pieces she holds whose spells her
/// Arcane Lore alone keeps off (<c>loreFacts</c>): the lore toward the lowest ItemDifficulty whose piece the wear pick would wear with it there, when that gain beats what the same experience brings her magic skills and the ranks are in reach, is
/// bought after the floors and before every share (<see cref="LoreSpend"/>; the planner's <c>beforeShares</c>). A skill off the split's list that the spend may raise only so. The target is the lore ACE reads at the wield, the CURRENT one
/// (<see cref="StandingLore"/>: buffed, the bot's lines and the worn pieces' lasting spells counted, her own buffs not). Each call logs every piece's reading (<c>xp: lore:</c>) and each raise names the piece (<c>xp: raise Arcane Lore ... (the Arcane Lore rule ...)</c>).</para>
/// <para><b>Run and Quickness</b> (docs/autopilot-rules.md, "Run speed is weighed by walking time"). For the ladder's character, given her measured walking share, her rate and the wear pick's terms (<c>runFacts</c>): a rank of Run, or of Quickness through Run, is
/// bought while the share of her hour it saves (her standing run rate before and after, under her live burden) beats what the same experience brings her magic skills, and its price fits this allocation after the floors, the lore, the caster
/// and the roll (<see cref="RunSpend"/>). They are bought after those and before every share, the off-list stats the walk lets through with the lore's and the roll's. Quickness keeps its 10% cap: the account holds it as every attribute. Each call
/// logs one line (<c>xp: run:</c>; a warning while no walking is measured, <c>TODO(m6-run-walk-unmeasured)</c>), and each raise names the rule (<c>xp: raise Run ... (the run-speed rule ...)</c>).</para>
/// <para><b>Every attribute</b> (docs/autopilot-rules.md, "Every attribute gets experience"; <see cref="AttributeFloor"/>). For the ladder's character, with <c>everyAttribute</c>: each of the six attributes is raised, after the rules above and before every
/// share, to the ranks whose cost is within a quarter of the attribute cap of the experience earned. The account holds each as every attribute (its cap, and its percent of this allocation), so the floor fills over allocations. Each call logs one line
/// (<c>xp: attributes:</c>): each attribute's running share, the floor's decision and what a point of it gives her; each raise names the floor.</para>
/// <para><b>Every skill</b> (docs/autopilot-rules.md, "Every trained skill gets experience"; <see cref="SkillFloor"/>). For the ladder's character, with <c>everySkill</c>: each skill she holds trained or specialised whose experience spent is under
/// <see cref="SkillFloor.FloorXp"/> of the experience earned is raised, after the every-attribute floor and before every share, to the first rank whose cost is at or over it. No cap binds a skill, so the floor takes nothing from the caps' stats. Each call logs one
/// line (<c>xp: skills:</c>): each trained skill's experience spent and the floor's decision, and the skills skipped by name (untrained, or at ACE's rank cap); each raise names the floor.</para>
/// <para><b>Bounds</b> (Lifestone's own numbers, not retail's): <see cref="MaxRaisesPerCall"/> raises and <see cref="MaxSecondsPerCall"/> seconds of the session clock a call. The time bound stops new sends; a raise in flight
/// finishes first (the Action API times it out itself).</para>
/// <para><b>Source.</b> The raises are <see cref="ActionSource.Automation"/>: the kill switch cancels them and dry run logs them without sending (<see cref="XpSpendEnd.DryRun"/>).</para>
/// <para><b>Not a failure:</b> a pool that covers no planned next rank ends the run with <c>spent_xp=0 raises=0</c> (or the sum of what it did cover) and no <see cref="Failure"/>. A refusal ends it with <see cref="Failure"/> naming the stat, the outcome and ACE's line.</para>
/// </remarks>
public sealed class XpSpendRule
{
    /// <summary>The log category.</summary>
    public const string LogCategory = "xp";

    /// <summary>The raises one call may send. Lifestone's own bound: a long-neglected pool would otherwise be spent in one unbroken run.</summary>
    public const int MaxRaisesPerCall = 60;

    /// <summary>The seconds, on the session clock, after which one call sends no further raise. Lifestone's own bound.</summary>
    public const double MaxSecondsPerCall = 120;

    /// <summary>The calls one spend makes at most, each call ending <see cref="XpSpendEnd.RaiseCap"/> while experience is left (Lifestone's own bound: <see cref="MaxRaisesPerCall"/> times this many raises), so a long-neglected pool does not hold the mage at home or in the fight for the whole of it. The level-up's spend and the logistics station's both make this many.</summary>
    public const int MaxCallsPerSpend = 3;

    private readonly XpTableData _table;
    private readonly ILogSink? _log;
    private IGameSessionView? _view;
    private IActionApi? _actions;
    private SpendingPlan? _plan;
    private readonly HashSet<(MageStatKind Kind, uint Id)> _skipped = [];
    private readonly HashSet<(MageStatKind Kind, uint Id)> _unaffordable = [];
    private (string Name, int Ranks, ulong Cost)? _cheapest;
    private long _pool;
    private ActionHandle? _pending;
    private StatTarget? _pendingTarget;
    private ulong _pendingCost;
    private double _start;
    private bool _begun;

    // M6 item 14: the allocation's account (see the remarks' "The account").
    private readonly Dictionary<(MageStatKind Kind, uint Id), long> _spentHere = [];
    private readonly HashSet<(MageStatKind Kind, uint Id)> _held = [];
    private readonly List<string> _heldNames = [];
    private readonly List<(string Key, string Line)> _said = [];
    private long _allocation = -1;
    private long _allocationSpent;
    private Grounds.Ladder? _ladder;
    private int _cureRanks;
    private readonly Func<GameState, long>? _sellLootBurden;

    /// <summary>A rule over the XpTable.</summary>
    /// <param name="table">The dats' XpTable (the planner's and the prices').</param>
    /// <param name="log">The log, or null.</param>
    /// <param name="maxRaises">The raises one call may send (default <see cref="MaxRaisesPerCall"/>).</param>
    /// <param name="maxSeconds">The time bound of one call (default <see cref="MaxSecondsPerCall"/>).</param>
    /// <param name="followLevel">Plan by the character's own split (<see cref="SpendSplit.At"/>) and leave out the later skills it has not trained (<see cref="SpendSplit.TrainedLater"/>); false (the default): the D19 split over every skill.</param>
    /// <param name="burdenTripPercent">M6 1 b (<c>m6-climber-strength</c>): the ground's <c>burden_trip_percent</c> (<see cref="Grounds.GroundSupplies.BurdenTripPercent"/>, data): the plan raises Strength first until the capacity carries the measured
    /// burden under <see cref="StrengthFloor.LinePercent"/> of it (<see cref="StrengthFloor"/>), logged on its own line (<c>xp: strength: burden= capacity= want=</c>); null (the default): no floor.</param>
    /// <param name="healthLadder">The ladder whose health floor the plan raises first (<see cref="ClimberHealthRule"/>); null (the default): the ladder of its role for a character that plays one (<see cref="Grounds.LadderLoader.For(GameState)"/>, every spend it makes: the level-up's, the trip's), no floor for any other (a test passes its own).</param>
    /// <param name="standingBot">M6 item 14 (armour instead of the robe): null (the default): the Strength floor reads the base Strength alone, as before. Given: the floor also counts the Strength that stands beside the ranks
    /// (<see cref="StandingStrength"/>: a worn piece's own lasting line, and the buff bot's line while this answers true, the stop at the bot applying to the run), so the armour set's burden is not paid in ranks before every share.</param>
    /// <param name="casterFacts">The casters she holds short of a wield requirement, scored as if wielded, and her measured rate (<see cref="CasterSpendFacts"/>), read at each call's plan for a ladder's character that fights with a caster:
    /// the points of the best one worth it and in reach are bought first (<see cref="CasterSpend"/>, the remarks' "The caster's points"). Null (the default): no caster is read, the plan of before.</param>
    /// <param name="loreFacts">M6 14 (<c>m6-lore-spend</c>): the pieces she holds whose spells her Arcane Lore alone keeps off, with the wear pick's verdict at their ItemDifficulty, her standing lore and the pick's terms (<see cref="LoreSpendFacts"/>), read at each
    /// call's plan for the ladder's character: the Arcane Lore toward the lowest difficulty whose piece pays is bought after the floors and before every share (<see cref="LoreSpend"/>, the remarks' "Arcane Lore"). Null (the default): no lore is read.</param>
    /// <param name="sellLootBurden">
    /// M6 14 hour load (<c>m6-hour-load</c>): the burden of the sell loot she carries (<see cref="CantripRoom.SellLootBurden"/>), which the Strength floor leaves out of the burden it carries: the trip sells it, and on a comfortable ground the hour's
    /// line carries it to 150% of the capacity by design (the trip's spend runs before the sale; live ladder37 03:17:02 UTC read 18,279 there). Null (the default): the measured burden whole, as before.
    /// </param>
    /// <param name="recipeFacts">M6 audit (fix 10): the roll a ladder errand of her band makes (<see cref="RecipeSpendFacts"/>), read at each call: its skill is raised toward <see cref="Quests.RecipeChance.RollFloor"/> before the shares (<see cref="RecipeSpend"/>). Null (the default): none.</param>
    /// <param name="huntedRung">M6 audit: the rung she hunts (the autopilot's decision), or null: the health floor reads its want when it has one (a held rung's below it), else the level's rung's (<see cref="ClimberHealthRule.NeedFor"/>).</param>
    /// <param name="runFacts">Her measured walking share, her rate, the wear pick's terms and the bot's stop (<see cref="RunSpendFacts"/>), read at each call's plan for the ladder's character: Run and Quickness are bought after the floors and
    /// before every share while a rank saves more of her hour than the same experience brings her magic skills (<see cref="RunSpend"/>, the remarks' "Run and Quickness"). Null (the default): none.</param>
    /// <param name="everyAttribute">For the ladder's character: every attribute is raised to the every-attribute floor before the shares (<see cref="AttributeFloor"/>, the remarks' "Every attribute"), each call logging its decision
    /// (<c>xp: attributes:</c>). False (the default): no floor.</param>
    /// <param name="everySkill">For the ladder's character: every skill she holds trained or specialised is raised to the every-skill floor before the shares (<see cref="SkillFloor"/>, the remarks' "Every skill"), each call logging its decision
    /// (<c>xp: skills:</c>). False (the default): no floor.</param>
    /// <param name="wieldFacts">The ladder errands' wield rules (<see cref="WieldSpendFacts"/>), read at each call's plan for a ladder's character: the base skill each asks follows its path to the item's base by the errand's level, ranks
    /// of the skill and its attributes bought after the floors, the lore and the roll and before every share where the shares fall short (<see cref="WieldSpend"/>). Null (the default): none.</param>
    public XpSpendRule(XpTableData table, ILogSink? log = null, int maxRaises = MaxRaisesPerCall, double maxSeconds = MaxSecondsPerCall, bool followLevel = false, int? burdenTripPercent = null, Grounds.Ladder? healthLadder = null, Func<bool>? standingBot = null, Func<CasterSpendFacts?>? casterFacts = null, Func<LoreSpendFacts?>? loreFacts = null, Func<GameState, long>? sellLootBurden = null, Func<RecipeSpendFacts?>? recipeFacts = null, Func<Grounds.LadderRung?>? huntedRung = null, Func<RunSpendFacts?>? runFacts = null, bool everyAttribute = false, bool everySkill = false, Func<WieldSpendFacts?>? wieldFacts = null)
    {
        _wieldFacts = wieldFacts;
        _everyAttribute = everyAttribute;
        _everySkill = everySkill;
        _runFacts = runFacts;
        _recipeFacts = recipeFacts;
        _huntedRung = huntedRung;
        _sellLootBurden = sellLootBurden;
        _loreFacts = loreFacts;
        _casterFacts = casterFacts;
        _standingBot = standingBot;
        _healthLadder = healthLadder;
        _followLevel = followLevel;
        _burdenTripPercent = burdenTripPercent;
        ArgumentNullException.ThrowIfNull(table);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxRaises, 1);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxSeconds);
        _table = table;
        _log = log;
        MaxRaises = maxRaises;
        MaxSeconds = maxSeconds;
    }

    private readonly Func<RecipeSpendFacts?>? _recipeFacts;
    private readonly Func<WieldSpendFacts?>? _wieldFacts;
    private readonly Func<Grounds.LadderRung?>? _huntedRung;
    private readonly Func<RunSpendFacts?>? _runFacts;
    private readonly bool _everyAttribute;
    private readonly bool _everySkill;

    /// <summary>The every-skill floor's line of this call (<c>skills: floor= ... | &lt;skill&gt; ... | ...</c>), or null when no floor was asked or before the plan.</summary>
    public string? SkillsNote { get; private set; }

    /// <summary>The every-attribute floor's line of this call (<c>attributes: floor= ... | &lt;attribute&gt; ... | ...</c>), or null when no floor was asked or before the plan.</summary>
    public string? AttributesNote { get; private set; }
    private RunSpendDecision? _allocationRun; // the run-speed decision of this allocation's first call, kept over its raise-cap calls

    /// <summary>The run-speed rule's decision of this call (<see cref="RunSpend.Decide"/>), or null when none was read (no facts, or not the ladder's character).</summary>
    public RunSpendDecision? RunDecision { get; private set; }

    /// <summary>The raises one call may send.</summary>
    public int MaxRaises { get; }

    /// <summary>The time bound of one call, in session-clock seconds.</summary>
    public double MaxSeconds { get; }

    /// <summary>True once the run has ended (<see cref="End"/> says why); false before <c>Begin</c> and while it runs.</summary>
    public bool Done { get; private set; }

    /// <summary>Why the run ended, or <see cref="XpSpendEnd.None"/> while it runs.</summary>
    public XpSpendEnd End { get; private set; }

    /// <summary>The experience spent by the raises this call confirmed.</summary>
    public long SpentXp { get; private set; }

    /// <summary>The raises this call confirmed.</summary>
    public int Raises { get; private set; }

    /// <summary>The stats the plan lists above the character's ranks that were skipped (untrained, missing, at the rank cap, or priced inconsistently).</summary>
    public int Skipped => _skipped.Count;

    /// <summary>The first skip, named, or null.</summary>
    public string? FirstSkip { get; private set; }

    /// <summary>The stats the plan raises whose next rank the pool did not cover, each named once this call and passed over for the next stat of the order (not skips: a later call may cover them).</summary>
    public int Unaffordable => _unaffordable.Count;

    /// <summary>The first stat the pool did not cover, as its log line names it ("... does not cover the next rank of X (a -> b, n)"), or null.</summary>
    public string? FirstUnaffordable { get; private set; }

    /// <summary>
    /// When the run ended <see cref="XpSpendEnd.PoolCoversNothing"/>: the unassigned experience and the price of the cheapest next rank of the stats the plan still raises
    /// (<c>xp_pool=&lt;n&gt; next_rank_xp=&lt;n&gt; (&lt;stat&gt; a -&gt; b)</c>), so a station can say why <c>spent_xp</c> is 0 (review 3-R7); null otherwise.
    /// </summary>
    public string? PoolNote => End == XpSpendEnd.PoolCoversNothing && _cheapest is { } c
        ? string.Create(CultureInfo.InvariantCulture, $"xp_pool={_pool} next_rank_xp={c.Cost} ({c.Name} {c.Ranks} -> {c.Ranks + 1})")
        : null;

    /// <summary>The named reason the run could not go on (a refused raise, an unread character), or null; a pool that covers nothing is not a failure.</summary>
    public string? Failure { get; private set; }

    /// <summary>The plan this call spends toward (for the earned experience at <c>Begin</c>), or null before it.</summary>
    public SpendingPlan? Plan => _plan;

    /// <summary>The verdict fields: <c>spent_xp=&lt;sum&gt; raises=&lt;n&gt;</c>.</summary>
    public string Fields => string.Create(CultureInfo.InvariantCulture, $"spent_xp={SpentXp} raises={Raises}");

    /// <summary>Begins a call over the session, sending through its own Action API.</summary>
    /// <param name="view">The session view (the read model and the clock).</param>
    public void Begin(IGameSessionView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        Begin(view, view.Actions);
    }

    /// <summary>Begins a call: the fields are zeroed, the plan is made for the experience earned so far, and the next <see cref="Tick"/> sends the first raise the pool covers.</summary>
    /// <param name="view">The session view (the read model and the clock).</param>
    /// <param name="actions">The Action API the raises go through.</param>
    public void Begin(IGameSessionView view, IActionApi actions)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(actions);
        _view = view;
        _actions = actions;
        _pending = null;
        _pendingTarget = null;
        _start = view.Clock.Now;
        if (!(_begun && End == XpSpendEnd.RaiseCap))
        {
            // M6 item 14: a new allocation. A call that follows one the raise cap ended goes on with the same allocation and its account, so the callers' second and third calls cannot each take a stat's share again.
            _spentHere.Clear();
            _held.Clear();
            _heldNames.Clear();
            _allocation = -1;
            _allocationSpent = 0;
            _allocationRun = null;
        }

        _begun = true;
        Done = false;
        End = XpSpendEnd.None;
        SpentXp = 0;
        Raises = 0;
        _skipped.Clear();
        _unaffordable.Clear();
        _cheapest = null;
        _pool = 0;
        FirstUnaffordable = null;
        FirstSkip = null;
        Failure = null;
        var q = view.State.Self.Qualities;
        StrengthNote = null;
        HealthNote = null;
        AttributesNote = null;
        SkillsNote = null;
        SharesNote = null;
        CasterDecision = null;
        LoreDecision = null;
        RunDecision = null;
        RollPush = null;
        _rollTarget = null;
        _wields.Clear();
        _plan = q.IsKnown ? PlanFor(q) : null;
    }

    /// <summary>
    /// M6 item 14: the allocation's one summary line (<c>shares: allocation= spent= banked= earned= | &lt;stat&gt; &lt;xp&gt; &lt;percent of the allocation&gt; run &lt;percent of the experience earned&gt;[/&lt;its cap&gt;] | ...</c>), written when the call ends; null before
    /// that and for an unread character. A watcher checks a spend against the owner's caps from this line alone.
    /// </summary>
    public string? SharesNote { get; private set; }

    /// <summary>M6 item 14: the unassigned experience the call left (banked: no rule's next rank took it), or 0 before the call ends.</summary>
    public long Banked { get; private set; }

    /// <summary>M6 item 14: the stats the account held to the next allocation this allocation (a share of the allocation, or of the experience earned, would pass the stat's cap), in the order they were held.</summary>
    public IReadOnlyList<string> Held => _heldNames;

    /// <summary>M6 item 14: the lines that say a floor wanted more than a cap allows, each said once by this rule (<c>cap: Strength: ...</c>, <c>cap: health: ...</c>), in the order said.</summary>
    public IReadOnlyList<string> CapConflicts => [.. _said.Select(s => s.Line)];

    /// <summary>The Strength floor's line of this call (<c>strength: burden=&lt;b&gt; capacity=&lt;c&gt; want=&lt;s&gt; ...</c>), or null with no floor asked or before the plan.</summary>
    public string? StrengthNote { get; private set; }

    /// <summary>M6 7 R: the health floor's line of this call (<c>health: now= want= ...</c>), or null with no floor on the rung or before the plan.</summary>
    public string? HealthNote { get; private set; }

    /// <summary>The XpTable a spend prices with: the session's (the game session loads it from the dats), else the journey's dats', else null (<c>TODO(m5-logistics-xptable)</c>: the caller fails by name, nothing is priced).</summary>
    /// <param name="view">The session view.</param>
    /// <param name="dats">The journey's dats, or null.</param>
    public static XpTableData? TableOf(IGameSessionView view, Lifestone.Data.Dat.DatSet? dats)
    {
        ArgumentNullException.ThrowIfNull(view);
        return view.XpTable ?? (dats is { } d ? XpTableData.Load(d) : null);
    }

    /// <summary>
    /// M6 1 b: the Strength floor's ranks for the character now (<see cref="StrengthFloor"/>): the measured burden (the server's EncumbranceValue, <see cref="PlayerInventory.Burden"/>), the carrying augmentations and the base
    /// Strength's capacity, against the ground's line. 0 with no floor asked; 0 and a loud line when the burden or the Strength is not read (<c>TODO(m6-strength-burden-unread)</c>).
    /// </summary>
    private int FloorRanks(PlayerQualities q)
    {
        _cureRanks = 0;
        _floorBurden = null;
        if (_burdenTripPercent is not { } trip)
        {
            return 0;
        }

        var line = StrengthFloor.LinePercent(trip);
        var burden = _view?.State.Self.Inventory.Burden;
        if (burden is not { } b || !q.TryGetAttribute(MageTemplate.Strength, out var strength))
        {
            StrengthNote = $"strength: TODO(m6-strength-burden-unread): the {(burden is null ? "burden (EncumbranceValue)" : "Strength")} is not read, so no floor is raised this call";
            _log?.Warn(LogCategory, "xp: " + StrengthNote);
            return 0;
        }

        _ = q.TryGetInt(Fighter.LootContext.AugmentationCarryingProperty, out var augmentations);
        var current = (int)(strength.Start + strength.Ranks);
        // M6 item 14: the Strength that stands beside the ranks (a worn piece's own lasting line; the buff bot's while its stop applies) carries burden too: the floor wants the base Strength whose capacity WITH it carries the burden.
        var standingWhy = string.Empty;
        var standing = _standingBot is { } bot ? StandingStrength.Points(q.Enchantments, (uint)current, bot(), out standingWhy) : 0;
        var capacity = Quartermaster.PackView.Capacity(current + standing, augmentations);
        var percent = capacity > 0 ? (100.0 * b / capacity).ToString("0", CultureInfo.InvariantCulture) : "?";
        var sell = _sellLootBurden is { } read && _view is { } view ? Math.Clamp(read(view.State), 0, b) : 0; // M6 14 hour load: the loot the trip sells is no load the floor carries
        var counted = (int)(b - sell);
        var want = Math.Max(1, StrengthFloor.Want(counted, augmentations, line) - standing);
        var ranks = StrengthFloor.Ranks(want, strength.Start);
        _floorBurden = (b, capacity, current, want);
        if (StrengthFloor.CannotRun(b, capacity))
        {
            // M6 item 14, the one case a floor passes the cap: a load she cannot run under. The least Strength that puts it under the run line is bought whatever the caps say, and it is named at every call that buys it.
            var cure = Math.Max(1, StrengthFloor.CureWant(b, augmentations) - standing);
            _cureRanks = StrengthFloor.Ranks(cure, strength.Start);
            _log?.Warn(LogCategory, string.Create(CultureInfo.InvariantCulture, $"xp: cure: Strength: burden {b} is {percent}% of capacity {capacity}, at or over the run line {StrengthFloor.RunLinePercent}%: she cannot run; base Strength {current} -> {cure} ({_cureRanks} ranks over the start) is bought whatever the caps say, the least that brings her under the line; the rest of the floor (to {want}) stays under the cap"));
        }

        var verdict = want > current ? string.Create(CultureInfo.InvariantCulture, $": the floor raises Strength {current} -> {want} ({ranks} ranks over the start) before the shares") : ": carried, no floor rank to buy";
        StrengthNote = string.Create(CultureInfo.InvariantCulture, $"strength: burden={b}{(_sellLootBurden is null ? string.Empty : $" sell_loot={sell} counted={counted}")} capacity={capacity} want={want} (base Strength {current}{(_standingBot is null ? string.Empty : ", " + standingWhy)}, {percent}% now; the line {line}% is the ground's burden_trip_percent {trip}, at most 100){verdict}");
        _log?.Info(LogCategory, "xp: " + StrengthNote);
        return ranks;
    }

    /// <summary>ACE's seven DamageType bits a creature's hit may carry (ACE.Entity/Enum/DamageType.cs:12-18 @95ef426d): slash, pierce, bludgeon, cold, fire, acid, electric.</summary>
    private static readonly uint[] HitTypes = [0x1, 0x2, 0x4, 0x8, 0x10, 0x20, 0x40];

    /// <summary>
    /// The owner's ruling of 2026-11-22 (be more graceful with the health requirement; lower the floor, not the cap): <paramref name="need"/> through her worn armour (<see cref="ClimberHealthRule.ThroughArmour"/>), at the damage
    /// type it stops least, so the floor never under-counts the hitter's type (the ladder's hitters name none). Unchanged while her inventory or a worn piece's appraisal is not read: the unarmoured want, named once
    /// (<c>TODO(m6-health-armour-unread)</c>), never a guessed level.
    /// </summary>
    private HealthNeed ThroughWornArmour(HealthNeed need)
    {
        if (_view?.State is not { } state || !state.Self.Inventory.IsKnown)
        {
            return need;
        }

        var worn = SelfEquipJudge.Worn(state);
        var (worst, pieces) = (0.0, 0);
        foreach (var type in HitTypes)
        {
            var read = ArmorReport.Read(worn, type, out var unread);
            if (unread > 0)
            {
                SayOnce("health-armour", string.Create(CultureInfo.InvariantCulture, $"health: armour: TODO(m6-health-armour-unread): {unread} worn piece(s) have no appraisal held, so the floor takes the rung's unarmoured hit ({need.Hit}) this call"));
                return need;
            }

            (worst, pieces) = (Math.Max(worst, ArmorReport.ArmourFactor(read, 0, 0, 0)), read.Count);
        }

        return pieces == 0 ? need : ClimberHealthRule.ThroughArmour(need, worst, pieces);
    }

    /// <summary>
    /// M6 7 R: the health floor for the character now (<see cref="ClimberHealthRule"/>): the ladder's need at its level against the base health read from its own ranks, the purchases priced from those ranks. Null with no floor on the rung, or for a character the
    /// ladder does not bind; null and a loud line when Endurance or Max Health is not read (<c>TODO(m6-health-floor-unread)</c>).
    /// </summary>
    private HealthBuy? HealthFloorBuy(PlayerQualities q)
    {
        if (_followLevel && _healthLadder is null && _view?.State.Self.Name is null)
        {
            _log?.Warn(LogCategory, "xp: health: TODO(m6-health-floor-name): the character's name is not read, so this call cannot tell the ladder's character: no floor");
        }

        var ladder = _ladder;
        var hunted = _huntedRung?.Invoke();
        var need = ladder is null ? null : hunted?.Health is not null ? ClimberHealthRule.NeedFor(ladder, hunted) : ClimberHealthRule.NeedAt(ladder, q.Level); // M6 audit: the rung she hunts when it has a want (a held rung's below it), else the level's
        if (ladder is null || need is null)
        {
            return null;
        }

        need = ThroughWornArmour(need); // the owner, 2026-11-22: the hit as it lands through her worn armour, no spell counted

        if (!q.TryGetAttribute(MageTemplate.Endurance, out var endurance) || !q.TryGetVital(MageTemplate.MaxHealth, out var health))
        {
            HealthNote = "health: TODO(m6-health-floor-unread): Endurance or Max Health is not in the description, so no floor is raised this call";
            _log?.Warn(LogCategory, "xp: " + HealthNote);
            return null;
        }

        var ranks = (int)health.Ranks;
        var now = ClimberHealthRule.BaseHealth(endurance.Start + endurance.Ranks, (int)health.Start + ranks);
        var buy = ClimberHealthRule.Buy(_table, need.Want - (int)health.Start, endurance.Start, (int)endurance.Ranks, ranks, ladder.StatCap?.Aim((ulong)Math.Max(0, q.TotalExperience)) ?? ClimberHealthRule.Budget((ulong)Math.Max(0, q.TotalExperience), need.PayPercent));
        HealthNote = ClimberHealthRule.Line(need, now, buy with { Health = buy.Health + (int)health.Start });
        _log?.Info(LogCategory, "xp: " + HealthNote);
        var reach = Math.Max(now, buy.Health + (int)health.Start);
        if (buy.Limited && reach < need.Want && ladder.StatCap is { } cap)
        {
            SayOnce("health", string.Create(CultureInfo.InvariantCulture, $"cap: health: the floor wants base health {need.Want} on the rung {need.Rung} and the cap allows {reach} ({need.Want - reach} short): Max Health and Endurance are each held to {cap.AimPercent}% of the experience earned ({cap.Aim((ulong)Math.Max(0, q.TotalExperience)):N0} of {q.TotalExperience:N0}); the cap wins (the owner's rule, D112): what the floor cannot buy goes to {_split.RestWords}"));
        }

        return buy;
    }

    /// <summary>
    /// The plan for the character's experience: its split (<see cref="SpendSplit.At"/>), each skill priced by the class it holds (<see cref="SpendSplit.PricedFor"/>), over a plan that leaves out the later skills (<see cref="SpendSplit.TrainedLater"/>) the character has not trained, so the share of a skill the
    /// build's credits could not pay for goes to the stats that can be raised instead of being skipped.
    /// </summary>
    private SpendingPlan PlanFor(PlayerQualities q)
    {
        _ladder = _healthLadder ?? (_followLevel && _view?.State is { Policy.PlaysLadder: true } state ? Grounds.LadderLoader.For(state) : null);
        var role = _view?.State.Policy.Role ?? CharacterRole.WarMage;
        bool Specialized(uint skill) => q.TryGetSkill(skill, out var held) && held.AdvancementClass >= SkillRules.SpecializedClass;
        _split = SpendSplit.At(role, q.Level, _ladder?.StatCap is not null, Specialized(MageTemplate.MeleeDefense) ? MageBuild.Gate126 : MageBuild.Traditional).PricedFor(Specialized);
        if (_split.Open is { } open && _view is { } spending && SpendNotes.For(spending.State).First(open))
        {
            _log?.Warn(LogCategory, "xp: " + open);
        }

        if (_allocation < 0)
        {
            _allocation = Math.Max(0, q.AvailableExperience); // M6 item 14: the allocation is the unassigned experience its first call found
        }

        var floor = FloorRanks(q);
        if (!_followLevel)
        {
            return MageSpendingPlanner.Compute(_table, (ulong)Math.Max(0, q.TotalExperience), strengthFloorRanks: floor);
        }

        var cap = _ladder?.StatCap;
        var health = HealthFloorBuy(q);
        var pushes = PushOf(q);
        _buffTargets = _split.OwnBuffs is null ? [] : [.. pushes.Select(p => OwnBuffRanks.TargetOf(q, p))];
        if (_buffTargets.Count > 0)
        {
            pushes = []; // bought before the shares, not inside one
        }

        IReadOnlyList<StatTarget>? first = _buffTargets.Count > 0 ? _buffTargets : null;
        var spentByStat = SpentByStat(q);
        var untrained = _split.OutWhileUntrained.Where(id => !q.TryGetSkill(id, out var skill) || skill.AdvancementClass < HeadlessCharacter.TrainedSkill).ToArray();
        var skillFloor = _everySkill && cap is not null ? TrainedSkills(q) : null;
        var earned = (ulong)Math.Max(0, q.TotalExperience);
        var held = _split.CountsFreeRanks ? spentByStat.Values.Aggregate((ulong)Math.Max(0, q.AvailableExperience), static (sum, xp) => sum + xp) : earned;
        SpendingPlan Compute(IReadOnlyList<SkillPush> push) => MageSpendingPlanner.Compute(
            _table,
            held,
            untrained,
            strengthFloorRanks: floor,
            healthFloor: health,
            push: push,
            cap: cap,
            strengthCureRanks: _cureRanks,
            beforeShares: first,
            spentByStat: cap is not null ? spentByStat : null, // a ladder's character: what it spent on the stats no share splits is off the shares' total
            everyAttribute: _everyAttribute && cap is not null,
            skillFloor: skillFloor,
            loyaltyShare: _view?.State.OwnerFigures.LoyaltyFromLevel is { } from && q.Level >= from,
            split: _split,
            earned: earned);

        var plan = Compute(pushes);
        if (_ladder is not null && _loreFacts?.Invoke() is { } lore)
        {
            // M6 14 (m6-lore-spend): the Arcane Lore toward a held piece's ItemDifficulty, after the floors (their owed experience comes off this allocation first) and before every share; the caster's points after it.
            var decision = LoreSpend.Decide(_table, q, lore, q.AvailableExperience, FloorsOwed(q, plan), _split.Weighed);
            LoreDecision = decision;
            SayDecision("lore", q, decision.Line, decision.Loud);
            foreach (var other in decision.Others)
            {
                _log?.Info(LogCategory, "xp: lore: " + other);
            }

            if (decision.Target is { } target)
            {
                first = [.. first ?? [], target];
                plan = Compute(pushes);
            }
        }

        var casts = _ladder is not null && role.Attack == RoleAttack.WarBolt;
        if (casts && _casterFacts?.Invoke() is { } facts)
        {
            // M6 14 (m6-caster-spend): the caster's points before every share, after the floors (the floors' owed experience comes off this allocation first, and the Arcane Lore rule's); the buff pushes after them in the same share.
            var decision = CasterSpend.Decide(_table, q, facts, q.AvailableExperience, FloorsOwed(q, plan) + (LoreDecision?.Cost ?? 0), _split.MayRaise);
            CasterDecision = decision;
            _log?.Info(LogCategory, "xp: caster: " + decision.Line);
            foreach (var other in decision.Others)
            {
                _log?.Info(LogCategory, "xp: caster: " + other);
            }

            if (decision.Pushes.Count > 0)
            {
                plan = Compute([.. decision.Pushes, .. pushes]);
            }
        }

        if (_ladder is not null && _recipeFacts?.Invoke() is { } recipe)
        {
            // M6 audit (fix 10, the owner's decision of 2026-11-19): a ladder errand's roll toward its 0.80 floor, after the floors, the lore and the caster, before every share, in the caster rule's reach
            var push = RecipeSpend.Push(_table, q, recipe, q.AvailableExperience, FloorsOwed(q, plan) + (LoreDecision?.Cost ?? 0) + (CasterDecision?.Cost ?? 0), out var rollLine);
            _log?.Info(LogCategory, "xp: roll: " + rollLine);
            if (push is not null && q.TryGetSkill(push.Skill, out var rolled))
            {
                // M6 roll push (live run 12, 2026-11-21, Qwinnie at 65 and 66: "buy first: ranks 0 -> 81" three times and no Alchemy raise): a push lands only on a stat inside a share (MageSpendingPlanner.Compute), and the roll's
                // skill is in none, so the push was dropped without a word. It is bought as the Arcane Lore rule's target is: after the floors and the lore, before every share (the planner's beforeShares), and the walk's
                // named list lets it through (IsRollTarget). The walk buys it before the caster's points of the magic share; its reach was priced with the caster's cost taken first (RecipeSpend.Push's owed).
                RollPush = push;
                _rollTarget = new StatTarget(MageStatKind.Skill, push.Skill, MageTemplate.SkillName(push.Skill), rolled.AdvancementClass >= SkillRules.SpecializedClass, push.Ranks);
                first = [.. first ?? [], _rollTarget];
                plan = Compute([.. CasterDecision?.Pushes ?? [], .. pushes]);
            }
        }

        for (var wield = _ladder is null ? null : _wieldFacts?.Invoke(); wield is not null; wield = wield.Next)
        {
            // the skill an errand's item asks follows the wield path to its base by the errand's level; after the floors, the lore and the roll, before every share, on the attributes the plan gives
            var before = first;
            var decision = WieldSpend.Decide(
                wield,
                q.Level,
                _table,
                cap,
                (ulong)Math.Max(0, q.TotalExperience),
                extra =>
                {
                    first = [.. before ?? [], .. extra];
                    return Compute([.. CasterDecision?.Pushes ?? [], .. pushes]);
                },
                p => WieldSpend.LiveSheet(q, p, wield.Skill, wield.Formula, role));
            _wields.Add((wield, decision));
            _log?.Info(LogCategory, "xp: wield: " + decision.Line);
            first = decision.Targets is { } targets ? [.. before ?? [], .. targets] : before;
            plan = decision.Plan;
        }

        if (_ladder is not null && _allocationRun is { } kept)
        {
            // a call that follows a raise-cap end goes on with its allocation's decision, as with its account: the walk buys the ranks in the plan's order, not the decision's, so a decision made again midway could stop elsewhere
            RunDecision = kept;
            _log?.Info(LogCategory, "xp: run: this allocation's decision goes on: " + kept.Line);
            if (kept.Targets.Count > 0)
            {
                first = [.. first ?? [], .. kept.Targets];
                plan = Compute([.. CasterDecision?.Pushes ?? [], .. pushes]);
            }
        }
        else if (_ladder is not null && _runFacts?.Invoke() is { } run)
        {
            // Run and Quickness by the walking minutes an hour a rank saves, against the same experience on her magic skills; after the floors, the lore, the caster and the roll, before every share.
            var owed = FloorsOwed(q, plan) + (LoreDecision?.Cost ?? 0) + (CasterDecision?.Cost ?? 0) + (_rollTarget is { } roll ? Owed(q, roll) : 0) + WieldOwed(q, plan);
            var capacity = _view is { } seen ? Fighter.LootContext.CapacityOf(seen.State, buffed: true) : 0; // her live load, as the client's run reads it
            var decision = RunSpend.Decide(_table, q, run, _view?.State.Self.Inventory.Burden, capacity, q.AvailableExperience, owed, cap, _allocation, _spentHere.GetValueOrDefault((MageStatKind.Attribute, MageTemplate.Quickness)), _split.Weighed);
            RunDecision = decision;
            _allocationRun = decision.Loud ? null : decision; // a decision that measured nothing is made again at the next call
            SayDecision("run", q, decision.Line, decision.Loud);
            if (decision.Targets.Count > 0)
            {
                first = [.. first ?? [], .. decision.Targets];
                plan = Compute([.. CasterDecision?.Pushes ?? [], .. pushes]);
            }
        }

        if (_everyAttribute && cap is not null)
        {
            AttributesNote = AttributesLine(q, plan, cap);
            _log?.Info(LogCategory, "xp: " + AttributesNote);
        }

        if (skillFloor is not null)
        {
            SkillsNote = SkillsLine(q, plan);
            _log?.Info(LogCategory, "xp: " + SkillsNote);
        }

        if (cap is not null && _floorBurden is { } f && floor > 0 && q.TryGetAttribute(MageTemplate.Strength, out var strength))
        {
            var planned = plan.Targets.FirstOrDefault(t => t.Floor && t.Kind == MageStatKind.Attribute && t.Id == MageTemplate.Strength)?.Ranks ?? 0;
            if (planned < floor && floor > (int)strength.Ranks)
            {
                // M6 item 14: the floor wants more than the cap allows. The cap wins (the owner's rule, D112), and it is said once by name so the lead sees the load she is left with.
                var total = (ulong)Math.Max(0, q.TotalExperience);
                var list = _table.AttributeXpList;
                var price = floor < list.Count ? list[floor].ToString("N0", CultureInfo.InvariantCulture) : "past the rank cap";
                SayOnce("strength", string.Create(CultureInfo.InvariantCulture, $"cap: Strength: the floor wants base Strength {f.Want} ({floor} ranks over the start, {price} in all) and the cap allows {Math.Max(planned, (int)strength.Ranks)} ranks: no attribute over {cap.MaxPercent}% of the experience earned ({cap.Max(total):N0} of {total:N0}); the cap wins (the owner's rule, D112): she carries {f.Burden} on capacity {f.Capacity} ({(f.Capacity > 0 ? 100L * f.Burden / f.Capacity : 0)}%), slower above 100%, until a trip lightens her{(_cureRanks > 0 ? "; the run-line cure is bought over the cap (the line before)" : string.Empty)}"));
            }
        }

        return plan;
    }

    /// <summary>
    /// The experience the floors' targets of <paramref name="plan"/> (the Strength floor, the health floor's two) and the own buffs' ranks still want over what is spent on them: what the walk takes from the pool before any other rule's
    /// target, so each is priced against the rest.
    /// </summary>
    private long FloorsOwed(PlayerQualities q, SpendingPlan plan)
    {
        long owed = 0;
        foreach (var t in plan.Targets)
        {
            if (t.Floor && Read(q, t, out var ranks, out var spent, out var list, out _) && ranks < t.Ranks && t.Ranks < list!.Count)
            {
                owed += Math.Max(0, (long)list[t.Ranks] - spent);
            }
        }

        return owed + _buffTargets.Sum(t => Owed(q, t));
    }

    /// <summary>What the wield goals' targets still want over what a floor of <paramref name="plan"/> already takes for the same stat.</summary>
    private long WieldOwed(PlayerQualities q, SpendingPlan plan) =>
        WieldTargets.Sum(t => Math.Max(0, Owed(q, t) - plan.Targets.Where(f => f.Floor && f.Kind == t.Kind && f.Id == t.Id).Sum(f => Owed(q, f))));

    /// <summary>The experience she has spent on each attribute, vital and skill, as the server's records hold it.</summary>
    private static Dictionary<(MageStatKind Kind, uint Id), ulong> SpentByStat(PlayerQualities q)
    {
        var spent = new Dictionary<(MageStatKind Kind, uint Id), ulong>();
        foreach (var (id, a) in q.Attributes)
        {
            spent[(MageStatKind.Attribute, id)] = a.Experience;
        }

        foreach (var (id, v) in q.Vitals)
        {
            spent[(MageStatKind.Vital, id)] = v.Experience;
        }

        foreach (var (id, s) in q.Skills)
        {
            spent[(MageStatKind.Skill, id)] = s.Experience;
        }

        return spent;
    }

    /// <summary>The experience <paramref name="t"/>'s target still wants over what she has spent on the stat, 0 when it is reached or not read.</summary>
    private long Owed(PlayerQualities q, StatTarget t) =>
        Read(q, t, out var ranks, out var spent, out var list, out _) && ranks < t.Ranks && t.Ranks < list!.Count ? Math.Max(0, (long)list[t.Ranks] - spent) : 0;

    /// <summary>True for a target of the every-attribute floor (<see cref="SpendingPlan.AttributeFloors"/>): Coordination and Quickness are off the named list, and the floor raises them.</summary>
    private bool IsAttributeFloor(StatTarget t) => _plan?.AttributeFloors.Contains(t) == true;

    /// <summary>The raise line's note for a rank of the every-attribute floor, else empty.</summary>
    private string AttributeFloorRaiseNote(StatTarget t) =>
        IsAttributeFloor(t) && _ladder?.StatCap is { } cap ? $" (the every-attribute floor: {AttributeFloor.PercentText(cap)} of the experience earned each, before the shares)" : string.Empty;

    /// <summary>
    /// The every-attribute floor's line: the floor, then each attribute with its base, its running share of the experience earned against its cap, the floor's decision (met, the ranks it raises to and the experience still to go,
    /// or short), and what a point of it gives her (<see cref="AttributeFloor.Worth"/>).
    /// </summary>
    private string AttributesLine(PlayerQualities q, SpendingPlan plan, StatCap cap)
    {
        var c = CultureInfo.InvariantCulture;
        var total = (ulong)Math.Max(0, q.TotalExperience);
        var parts = new List<string>();
        foreach (var (id, name) in AttributeFloor.Attributes)
        {
            if (!q.TryGetAttribute(id, out var a))
            {
                parts.Add(name + " not read");
                continue;
            }

            var run = total > 0 ? (100.0 * a.Experience / total).ToString("0.0", c) + "%" : "n/a";
            var want = Math.Min(plan.AttributeFloorXp, cap.Limit(MageStatKind.Attribute, id, total));
            var decision = plan.AttributeFloors.FirstOrDefault(t => t.Id == id) is { } floor && floor.Ranks > (int)a.Ranks
                ? string.Create(c, $"floor raises ranks {a.Ranks} -> {floor.Ranks} ({Math.Max(0, (long)_table.AttributeXpList[floor.Ranks] - a.Experience):N0} to go)")
                : a.Experience >= want ? "floor met" : string.Create(c, $"under the floor ({a.Experience:N0} of {want:N0}): its next rank passes it or what the total pays");
            parts.Add(string.Create(c, $"{name} {a.Start + a.Ranks} run {run}/{cap.LimitPercent(MageStatKind.Attribute, id)}% {decision}; gives {AttributeFloor.Worth(id, q)}"));
        }

        return string.Create(c, $"attributes: floor={AttributeFloor.PercentText(cap)} of the {total:N0} earned each ({plan.AttributeFloorXp:N0}; a quarter of the {cap.MaxPercent}% attribute cap, the owner's ruling) | {string.Join(" | ", parts)}");
    }

    /// <summary>The skills she holds trained or specialised (ACE raises no other: <c>Player.HandleActionRaiseSkill</c>, Player_Skills.cs:21-29 @95ef426d), each priced by its class's list.</summary>
    private static List<StatTarget> TrainedSkills(PlayerQualities q) =>
        [.. q.Skills.Where(k => k.Value.AdvancementClass >= SkillRules.TrainedClass && SkillFloor.Raises(k.Key)).Select(k => new StatTarget(MageStatKind.Skill, k.Key, RetailUi.Panels.GameExaminePanel.SkillName((int)k.Key), k.Value.AdvancementClass >= SkillRules.SpecializedClass, 0))];

    /// <summary>True for a target of the every-skill floor (<see cref="SpendingPlan.SkillFloors"/>): Jump and Loyalty are off the named list, and the floor raises them.</summary>
    private bool IsSkillFloor(StatTarget t) => _plan?.SkillFloors.Contains(t) == true;

    /// <summary>The raise line's note for a rank of the every-skill floor, else empty.</summary>
    private string SkillFloorRaiseNote(StatTarget t)
    {
        if (!IsSkillFloor(t)) return string.Empty;
        return t.Id == MageTemplate.Loyalty && _plan?.LoyaltyBudget is not null
            ? " (Loyalty budget: up to 2% of lifetime XP)"
            : $" (the every-skill floor: {SkillFloor.PercentText} of the experience earned each, before the shares)";
    }

    /// <summary>
    /// The every-skill floor's line: the floor, then each trained or specialised skill in the floor's order with its experience spent as a share of the experience earned and the floor's decision (met, the ranks it raises to and the
    /// experience still to go, or short), then the skills skipped by name: at ACE's rank cap (<c>CreatureSkill.IsMaxRank</c>), and untrained (ACE raises none: <c>Player.HandleActionRaiseSkill</c>).
    /// </summary>
    private string SkillsLine(PlayerQualities q, SpendingPlan plan)
    {
        var c = CultureInfo.InvariantCulture;
        var total = (ulong)Math.Max(0, q.TotalExperience);
        var parts = new List<string>();
        var capped = new List<string>();
        foreach (var t in SkillFloor.Order(TrainedSkills(q), id => q.TryGetSkill(id, out var k) ? k.Experience : 0))
        {
            _ = q.TryGetSkill(t.Id, out var s);
            var list = t.XpList(_table);
            if (s.Ranks + 1 >= list.Count)
            {
                capped.Add(t.Name);
                continue;
            }

            var run = total > 0 ? (100.0 * s.Experience / total).ToString("0.00", c) + "%" : "n/a";
            if (t.Id == MageTemplate.Loyalty && plan.LoyaltyBudget is { } budget)
            {
                var rank = plan.SkillFloors.FirstOrDefault(f => f.Id == t.Id)?.Ranks ?? s.Ranks;
                parts.Add(string.Create(c, $"Loyalty spent {s.Experience:N0} ({run}) budget 2% of lifetime XP ({budget:N0}), ranks {s.Ranks} -> {rank}"));
                continue;
            }
            var decision = plan.SkillFloors.FirstOrDefault(f => f.Id == t.Id) is { } floor && floor.Ranks > s.Ranks
                ? string.Create(c, $"floor raises ranks {s.Ranks} -> {floor.Ranks} ({Math.Max(0, (long)list[floor.Ranks] - s.Experience):N0} to go)")
                : s.Experience >= plan.SkillFloorXp ? "floor met" : string.Create(c, $"under the floor ({s.Experience:N0} of {plan.SkillFloorXp:N0}): its next rank passes it or what the total pays");
            parts.Add(string.Create(c, $"{t.Name} spent {s.Experience:N0} ({run}) {decision}"));
        }

        if (capped.Count > 0)
        {
            parts.Add("at its rank cap, skipped: " + string.Join(", ", capped));
        }

        var untrained = q.Skills.Where(k => k.Value.AdvancementClass < SkillRules.TrainedClass).OrderBy(k => k.Key).Select(k => RetailUi.Panels.GameExaminePanel.SkillName((int)k.Key)).ToList();
        if (untrained.Count > 0)
        {
            parts.Add("untrained, skipped: " + string.Join(", ", untrained));
        }

        var scope = plan.LoyaltyBudget is null ? "each" : "each except Loyalty";
        return string.Create(c, $"skills: floor={SkillFloor.PercentText} of the {total:N0} earned {scope} ({plan.SkillFloorXp:N0}; the owner's ruling of 2026-11-24) | {string.Join(" | ", parts)}");
    }

    /// <summary>The run-speed rule's targets of this call: Run and Quickness, the stats off the named list it may raise.</summary>
    private bool IsRunTarget(StatTarget t) => RunDecision?.Targets.Any(r => r.Kind == t.Kind && r.Id == t.Id) == true;

    /// <summary>The raise line's note for the run-speed rule's ranks, else empty.</summary>
    private string RunRaiseNote(StatTarget t, int ranks) =>
        RunDecision is { } d && d.Targets.FirstOrDefault(r => r.Kind == t.Kind && r.Id == t.Id) is { } target && ranks < target.Ranks ? d.Note : string.Empty;

    /// <summary>M6 14 (<c>m6-caster-spend</c>): the caster decision of this call (<see cref="CasterSpend.Decide"/>), or null when no caster was read (no facts, or not the ladder's character).</summary>
    public CasterSpendDecision? CasterDecision { get; private set; }

    /// <summary>M6 14 (<c>m6-lore-spend</c>): the Arcane Lore decision of this call (<see cref="LoreSpend.Decide"/>), or null when no lore was read (no facts, or not the ladder's character).</summary>
    public LoreSpendDecision? LoreDecision { get; private set; }

    private readonly Func<CasterSpendFacts?>? _casterFacts;
    private readonly Func<LoreSpendFacts?>? _loreFacts;

    /// <summary>M6 14 (<c>m6-lore-spend</c>): true for the Arcane Lore rule's target of this call: the one stat off the named list the ladder's character's spend may raise.</summary>
    private bool IsLoreTarget(StatTarget t) => LoreDecision?.Target is { } lore && t.Kind == lore.Kind && t.Id == lore.Id;

    /// <summary>M6 roll push: the ranks this call buys for a ladder errand's roll (<see cref="RecipeSpend.Push"/>), or null when none is bought (no roll in her band, untrained, at the floor, or out of reach).</summary>
    public SkillPush? RollPush { get; private set; }

    private StatTarget? _rollTarget;

    /// <summary>M6 roll push: true for the roll's skill of this call, the other stat off the named list the ladder's character's spend may raise.</summary>
    private bool IsRollTarget(StatTarget t) => _rollTarget is { } roll && t.Kind == roll.Kind && t.Id == roll.Id;

    /// <summary>M6 roll push: the raise line's note for the roll's ranks, else empty.</summary>
    private string RollRaiseNote(StatTarget t, int ranks) =>
        RollPush is { } push && IsRollTarget(t) && ranks < push.Ranks ? $" ({push.Why}, before the shares)" : string.Empty;

    /// <summary>The first wield goal's decision of this call (<see cref="WieldSpend.Decide"/>), or null when none was read (no facts, or not the ladder's character).</summary>
    public WieldSpendDecision? WieldDecision => _wields.Count > 0 ? _wields[0].Decision : null;

    private readonly List<(WieldSpendFacts Goal, WieldSpendDecision Decision)> _wields = [];

    /// <summary>What the wield goals of this call buy before the shares, a stat two of them ask once, at the more ranks.</summary>
    private IEnumerable<StatTarget> WieldTargets => _wields.SelectMany(w => w.Decision.Targets ?? []).GroupBy(t => (t.Kind, t.Id)).Select(g => g.MaxBy(t => t.Ranks)!);

    /// <summary>True for a stat a wield goal of this call buys, which the ladder's character's spend may raise whatever its list says.</summary>
    private bool IsWieldTarget(StatTarget t) => WieldTargets.Any(w => w.Kind == t.Kind && w.Id == t.Id);

    /// <summary>The raise line's note for a rank under one of the wield goals' targets (the skill or an attribute of its formula), else empty.</summary>
    private string WieldRaiseNote(StatTarget t, int ranks) =>
        _wields.FirstOrDefault(w => w.Decision.Targets?.Any(b => b.Kind == t.Kind && b.Id == t.Id && ranks < b.Ranks) == true) is { Goal: { } goal } ? $" ({WieldSpend.Note(goal)}, before the shares)" : string.Empty;

    /// <summary>M6 14 (<c>m6-lore-spend</c>): the raise line's note for the Arcane Lore rule's ranks, else empty.</summary>
    private string LoreRaiseNote(StatTarget t, int ranks) =>
        LoreDecision is { Chosen: { } piece, Target: { } lore } && IsLoreTarget(t) && ranks < lore.Ranks
            ? string.Create(CultureInfo.InvariantCulture, $" (the Arcane Lore rule: toward '{piece.Name}' 0x{piece.Guid:X8}'s ItemDifficulty {piece.Difficulty}, before the shares)")
            : string.Empty;

    /// <summary>M6 14 (<c>m6-caster-spend</c>): the raise line's note when <paramref name="t"/> is a skill the caster decision pushes and <paramref name="ranks"/> is under its push, else empty.</summary>
    private string CasterRaiseNote(StatTarget t, int ranks) =>
        CasterDecision is { Chosen: { } chosen } d && t.Kind == MageStatKind.Skill && d.Pushes.Any(p => p.Skill == t.Id && ranks < p.Ranks)
            ? string.Create(CultureInfo.InvariantCulture, $" (the caster's points: toward '{chosen.Name}' 0x{chosen.Guid:X8}'s wield requirement, before the shares)")
            : string.Empty;

    /// <summary>
    /// Logs what a rule that buys before the shares decided, a loud line as a warning. The gap that every spend of the role has (<see cref="LoreSpend.Unweighed"/>) is a warning once a session for each rule.
    /// </summary>
    private void SayDecision(string rule, PlayerQualities q, string line, bool loud)
    {
        if (loud && LoreSpend.Unweighed(q, _split.Weighed) is { } gap && line.Contains(gap, StringComparison.Ordinal))
        {
            loud = _view is not { } view || SpendNotes.For(view.State).First(rule + ": " + gap);
        }

        if (loud)
        {
            _log?.Warn(LogCategory, $"xp: {rule}: {line}");
        }
        else
        {
            _log?.Info(LogCategory, $"xp: {rule}: {line}");
        }
    }

    /// <summary>Says a cap-against-floor line once for this rule (one spend), by its floor's name.</summary>
    private void SayOnce(string key, string line)
    {
        if (_said.Any(s => s.Key == key))
        {
            return;
        }

        _said.Add((key, line));
        _log?.Warn(LogCategory, "xp: " + line);
    }

    private (int Burden, int Capacity, int Current, int Want)? _floorBurden;

    /// <summary>
    /// The push for stronger buffs: the ranks that bring the next buff level under the ladder's buff bar, for a ladder's character only, each logged on its line (<c>xp: push:</c>). A mage's
    /// (<see cref="BuffReach.Push"/>) are paid out of her magic skills' share; a role's with <see cref="SpendSplit.OwnBuffs"/> are bought before the shares. The health floor comes first and stands as it was.
    /// </summary>
    private IReadOnlyList<SkillPush> PushOf(PlayerQualities q)
    {
        var ladder = _ladder;
        if (ladder is null || _view is null)
        {
            return [];
        }

        var book = _view.State.Self.Spellbook;
        var catalog = Grounds.ScrivenerCatalog.Default;
        bool Knows(string line, int level) => catalog.LineSpells(line).FirstOrDefault(s => s.Level == level) is { } spell && book.Knows(spell.SpellId);
        var cover = BuffBotCover.For(_view.State);
        var pushes = _split.OwnBuffs is { } own
            ? OwnPushes(own, _view, q, ladder.PlanBuffChance, cover)
            : BuffReach.Push(q, ladder.PlanBuffChance, Knows, cover.On); // the bot's lines in the bootstrap's place
        foreach (var push in pushes)
        {
            _log?.Info(LogCategory, "xp: push: " + push.Why + string.Create(CultureInfo.InvariantCulture, $" (ranks {push.Ranks})"));
        }

        return pushes;
    }

    private IReadOnlyList<SkillPush> OwnPushes(OwnBuffRanks own, IGameSessionView view, PlayerQualities q, double bar, BuffBotCover cover)
    {
        void Say(string line) => _log?.Info(LogCategory, "xp: push: " + line);
        if (!view.SpellTableReady)
        {
            _log?.Warn(LogCategory, "xp: push: the SpellTable is not loaded, so no cast of the own buffs can be priced: this spend buys no ranks for them");
            return [];
        }

        var state = view.State;
        var counted = cover.CountedOn(view.Clock.Now);
        if (counted is not null && !cover.On)
        {
            Say($"the buff bot's cover is off ({cover.Why}): its round '{counted.Key}' is counted on until a buff cycle has passed without it");
        }

        // By the profile's own ids: the book can hold a line or a level that no scrivener of the catalog sells.
        bool Knows(string line, int level) => state.Policy.Role.Buffs.LineNamed(line)?.Spells.ElementAtOrDefault(level - 1) is { } spell && state.Self.Spellbook.Knows(spell.Id);
        return own.Asked(_table, q, state.Policy.Role.Buffs, bar, Knows, counted, new CastPrices(view.Spell, ArmourBuffLedger.For(state).FullSetCharged(state)), Say);
    }

    private SpendSplit _split = SpendSplit.Climber; // the split this call plans and walks by
    private IReadOnlyList<StatTarget> _buffTargets = []; // the own buffs' ranks this call buys before the shares

    /// <summary>The raise line's note for a rank the own buffs ask, else empty.</summary>
    private string BuffRaiseNote(StatTarget t, int ranks) =>
        _buffTargets.Any(b => b.Kind == t.Kind && b.Id == t.Id && ranks < b.Ranks) ? " (the own buffs' ranks, before the shares)" : string.Empty;

    private readonly bool _followLevel;
    private readonly int? _burdenTripPercent;
    private readonly Func<bool>? _standingBot;
    private readonly Grounds.Ladder? _healthLadder;

    /// <summary>Advances the run by one step; true once it is <see cref="Done"/>. Call it every frame while it runs.</summary>
    public bool Tick()
    {
        if (!_begun || Done)
        {
            return Done;
        }

        var q = _view!.State.Self.Qualities;
        if (!q.IsKnown)
        {
            return Finish(XpSpendEnd.Unread, "the character's description has not arrived: its stats and experience are unknown");
        }

        if (_pending is { } handle)
        {
            if (!handle.IsCompleted)
            {
                return false;
            }

            var outcome = handle.Outcome!.Value;
            var target = _pendingTarget!;
            _pending = null;
            if (outcome.Kind == ActionOutcomeKind.DryRun)
            {
                return Finish(XpSpendEnd.DryRun, null);
            }

            if (!outcome.Succeeded)
            {
                return Finish(XpSpendEnd.Refused, string.Create(CultureInfo.InvariantCulture, $"the raise of {target.Name} for {_pendingCost:N0} experience ended {outcome.Kind}{(outcome.Code != 0 ? $" (0x{outcome.Code:X4})" : string.Empty)}: {outcome.Detail}"));
            }

            SpentXp += (long)_pendingCost;
            Raises++;
            _spentHere[(target.Kind, target.Id)] = _spentHere.GetValueOrDefault((target.Kind, target.Id)) + (long)_pendingCost; // M6 item 14: the allocation's account
            _allocationSpent += (long)_pendingCost;
        }

        if (_everySkill && _view.State.OwnerFigures.BankForMeleeDefense(q.Level))
        {
            Banked = Math.Max(0, q.AvailableExperience);
            _log?.Info(LogCategory, $"xp: banking {Banked} XP until Melee Defense at level {_view.State.OwnerFigures.MeleeDefenseFromLevel}");
            return Finish(XpSpendEnd.BankedForMeleeDefense, null);
        }

        _plan ??= PlanFor(q);
        if (Raises >= MaxRaises)
        {
            return Finish(XpSpendEnd.RaiseCap, null);
        }

        var now = _view.Clock.Now;
        if (now - _start > MaxSeconds)
        {
            return Finish(XpSpendEnd.TimeBound, null);
        }

        switch (Next(q, out var next, out var ranks, out var cost))
        {
            case Pick.PlanReached:
                return Finish(XpSpendEnd.PlanReached, null);
            case Pick.PoolCoversNothing:
                _pool = q.AvailableExperience;
                return Finish(XpSpendEnd.PoolCoversNothing, null);
        }

        _log?.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"xp: raise {next.Name} {ranks} -> {ranks + 1} for {cost:N0} of {q.AvailableExperience:N0} unassigned{(next.Floor ? (next.Id == MageTemplate.Strength && next.Kind == MageStatKind.Attribute ? (_cureOverCap ? " (the Strength floor's run-line cure, over the cap: she cannot run under this load)" : " (the Strength floor, before the shares)") : " (the health floor, before the shares)") : BuffRaiseNote(next, ranks) + CasterRaiseNote(next, ranks) + LoreRaiseNote(next, ranks) + RollRaiseNote(next, ranks) + WieldRaiseNote(next, ranks) + RunRaiseNote(next, ranks) + AttributeFloorRaiseNote(next) + SkillFloorRaiseNote(next))}"));
        _pendingTarget = next;
        _pendingCost = cost;
        _pending = next.Kind switch
        {
            MageStatKind.Attribute => _actions!.RaiseAttribute(next.Id, (uint)cost, ActionSource.Automation),
            MageStatKind.Vital => _actions!.RaiseVital(next.Id, (uint)cost, ActionSource.Automation),
            _ => _actions!.RaiseSkill(next.Id, (uint)cost, ActionSource.Automation),
        };
        return false;
    }

    /// <summary>What <see cref="Next"/> found.</summary>
    private enum Pick
    {
        /// <summary>A stat the plan still raises, whose next rank the pool covers.</summary>
        Found,

        /// <summary>Stats remain under their target but the pool covers none of their next ranks.</summary>
        PoolCoversNothing,

        /// <summary>No stat that can be raised is under its target.</summary>
        PlanReached,
    }

    // Recheck after each confirmed rank. A small allocation should bring up the least funded skill
    // first, even when it cannot buy the whole plan. Floors and explicit spell requests keep priority.
    private static IEnumerable<StatTarget> SpendOrder(SpendingPlan plan, PlayerQualities q)
    {
        var (start, count) = plan.BalancedSkills;
        if (count == 0) return plan.Targets;
        var skills = plan.Targets.Skip(start).Take(count)
            .OrderBy(t => q.TryGetSkill(t.Id, out var skill) ? skill.Experience : uint.MaxValue);
        return plan.Targets.Take(start).Concat(skills).Concat(plan.Targets.Skip(start + count));
    }

    /// <summary>
    /// The first stat of the plan, in its order, whose ranks are under its target, that can be raised and whose next rank the pool covers: that rank's price. Skips (and counts) a stat that cannot be raised, and names (once)
    /// a stat the pool does not cover, going on down the order. The cheapest next rank of the stats not covered is kept for <see cref="PoolNote"/>.
    /// </summary>
    private Pick Next(PlayerQualities q, out StatTarget target, out int ranks, out ulong cost)
    {
        var pool = q.AvailableExperience;
        var under = 0;
        _cheapest = null;
        foreach (var t in SpendOrder(_plan!, q))
        {
            if (!Read(q, t, out ranks, out var spent, out var list, out var why))
            {
                if (ranks < t.Ranks)
                {
                    Skip(t, why);
                }

                continue;
            }

            if (ranks >= t.Ranks)
            {
                continue;
            }

            if (_ladder is not null && !_split.MayRaise(t.Kind, t.Id) && !IsLoreTarget(t) && !IsRollTarget(t) && !IsWieldTarget(t) && !IsRunTarget(t) && !IsAttributeFloor(t) && !IsSkillFloor(t))
            {
                OffList(t); // M6 item 14: the named list is a rule of the spend, whatever a plan lists; the exceptions are the Arcane Lore rule's target, the roll's skill, the wield goals' targets, the run-speed rule's Run and Quickness and the two floors' targets
                continue;
            }

            if (ranks + 1 >= list!.Count)
            {
                Skip(t, "it is at its rank cap");
                continue;
            }

            var goal = list[ranks + 1];
            if (spent >= goal)
            {
                Skip(t, string.Create(CultureInfo.InvariantCulture, $"it shows {ranks} ranks but {spent:N0} spent, at or over the {goal:N0} of rank {ranks + 1} (the read model and the XpTable disagree)"));
                continue;
            }

            var price = goal - spent;
            var cure = false;
            if (_ladder?.StatCap is { } cap && StatCap.Binds(t.Kind, t.Id) && Account(cap, q, t, ranks, goal, price) is { } heldWhy)
            {
                // M6 item 14: the cap wins over a share and over a floor alike; the walk goes on to the stats after it (a floor the account holds does not make the pool wait). The one exception is the run-line cure.
                cure = t.Floor && t.Kind == MageStatKind.Attribute && t.Id == MageTemplate.Strength && ranks < _cureRanks;
                if (!cure)
                {
                    Hold(t, ranks, heldWhy);
                    continue;
                }
            }

            if (pool < (long)price)
            {
                under++;
                NameUnaffordable(t, ranks, price, pool);
                if (t.Floor)
                {
                    _cheapest = (t.Name, ranks, price); // M6 1 b: a floor comes before every share: the pool waits for it, no later stat is raised first
                    break;
                }

                if (_cheapest is not { } c || price < c.Cost)
                {
                    _cheapest = (t.Name, ranks, price);
                }

                continue;
            }

            target = t;
            cost = price;
            _cureOverCap = cure;
            return Pick.Found;
        }

        target = null!;
        ranks = 0;
        cost = 0;
        return under > 0 ? Pick.PoolCoversNothing : Pick.PlanReached;
    }

    private bool _cureOverCap;

    /// <summary>
    /// M6 item 14, the account of a stat the cap binds: null when its next rank may be bought, else why it is held. Two checks, both the owner's caps read as hard rules: the running one (the stat's cost in all, with this rank, stays within its share of all the
    /// experience earned: <see cref="StatCap.Limit"/>) and the allocation's (what the stat has taken of this allocation, with this rank, stays within the same percent of the allocation; its first rank of an allocation is always allowed, or a rank dearer than the share
    /// would never be bought). The second is what stops one allocation catching a stat up to its cap: the allocation of 2026-11-11 gave Endurance 12% of itself with the running share still under 10%.
    /// </summary>
    private string? Account(StatCap cap, PlayerQualities q, StatTarget t, int ranks, uint goal, ulong price)
    {
        var c = CultureInfo.InvariantCulture;
        var total = (ulong)Math.Max(0, q.TotalExperience);
        var percent = cap.LimitPercent(t.Kind, t.Id);
        var limit = cap.Limit(t.Kind, t.Id, total);
        if (goal > limit)
        {
            return string.Create(c, $"rank {ranks + 1} would bring its cost to {goal:N0}, over its {percent}% of the {total:N0} earned ({limit:N0})");
        }

        var here = _spentHere.GetValueOrDefault((t.Kind, t.Id));
        var share = (_allocation / 100 * percent) + (_allocation % 100 * percent / 100);
        return here > 0 && here + (long)price > share
            ? string.Create(c, $"it has taken {here:N0} of this allocation's {_allocation:N0}, and rank {ranks + 1} ({price:N0}) would pass its {percent}% of the allocation ({share:N0})")
            : null;
    }

    /// <summary>Names (once an allocation) a stat the account holds to the next allocation.</summary>
    private void Hold(StatTarget t, int ranks, string why)
    {
        if (!_held.Add((t.Kind, t.Id)))
        {
            return;
        }

        _heldNames.Add(t.Name);
        _log?.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"xp: held: {t.Name} {ranks} -> {ranks + 1}{(t.Floor ? " (a floor's rank)" : string.Empty)}: {why}: the cap wins; it waits for the next allocation and the stats after it are tried"));
    }

    private readonly HashSet<(MageStatKind Kind, uint Id)> _offList = [];

    /// <summary>The stats a plan listed that the ladder's character's split does not raise (<see cref="SpendSplit.MayRaise"/>): never raised, each named once.</summary>
    public int OffListed => _offList.Count;

    private void OffList(StatTarget t)
    {
        if (_offList.Add((t.Kind, t.Id)))
        {
            _log?.Warn(LogCategory, $"xp: not on the list: {t.Name}: the plan lists it, and the ladder's character's experience goes only to the stats its split names (SpendSplit.MayRaise): never raised");
        }
    }

    /// <summary>Names (once a call) a stat whose next rank the pool does not cover; the walk goes on to the next stat of the order.</summary>
    private void NameUnaffordable(StatTarget t, int ranks, ulong price, long pool)
    {
        if (!_unaffordable.Add((t.Kind, t.Id)))
        {
            return;
        }

        var text = string.Create(CultureInfo.InvariantCulture, $"xp: {pool:N0} unassigned does not cover the next rank of {t.Name} ({ranks} -> {ranks + 1}, {price:N0}); the next stat of the order is tried");
        FirstUnaffordable ??= text;
        _log?.Info(LogCategory, text);
    }

    /// <summary>Reads the stat's ranks, experience spent and price list. False (with <paramref name="why"/>) for a stat the character lacks or holds untrained.</summary>
    private bool Read(PlayerQualities q, StatTarget t, out int ranks, out uint spent, out IReadOnlyList<uint>? list, out string why)
    {
        (ranks, spent, list, why) = (0, 0, null, string.Empty);
        switch (t.Kind)
        {
            case MageStatKind.Attribute:
                if (!q.TryGetAttribute(t.Id, out var attribute))
                {
                    why = "the attribute is not in the character's description";
                    return false;
                }

                (ranks, spent, list) = ((int)attribute.Ranks, attribute.Experience, _table.AttributeXpList);
                return true;
            case MageStatKind.Vital:
                if (!q.TryGetVital(t.Id, out var vital))
                {
                    why = "the vital is not in the character's description";
                    return false;
                }

                (ranks, spent, list) = ((int)vital.Ranks, vital.Experience, _table.VitalXpList);
                return true;
            default:
                if (!q.TryGetSkill(t.Id, out var skill))
                {
                    why = "the skill is not in the character's description";
                    return false;
                }

                if (skill.AdvancementClass < SkillRules.TrainedClass)
                {
                    why = "the skill is untrained (ACE tells no refusal for it, so no raise is sent)";
                    return false;
                }

                (ranks, spent, list) = (skill.Ranks, skill.Experience, skill.AdvancementClass >= SkillRules.SpecializedClass ? _table.SpecializedSkillXpList : _table.TrainedSkillXpList);
                return true;
        }
    }

    private void Skip(StatTarget t, string why)
    {
        if (_skipped.Add((t.Kind, t.Id)) && FirstSkip is null)
        {
            FirstSkip = t.Name + ": " + why;
            _log?.Warn(LogCategory, "xp: skipped " + FirstSkip);
        }
    }

    private bool Finish(XpSpendEnd end, string? failure)
    {
        End = end;
        Done = true;
        Failure = failure;
        var text = string.Create(CultureInfo.InvariantCulture, $"xp: ended {end} ({Fields}{(Skipped > 0 ? $", {Skipped} skipped" : string.Empty)}{(PoolNote is { } note ? ", " + note : string.Empty)}){(failure is null ? string.Empty : ": " + failure)}");
        if (failure is null)
        {
            _log?.Info(LogCategory, text);
        }
        else
        {
            _log?.Warn(LogCategory, text);
        }

        if (end != XpSpendEnd.Unread && _view?.State.Self.Qualities is { IsKnown: true } q && _allocation >= 0)
        {
            Banked = Math.Max(0, q.AvailableExperience);
            SharesNote = Shares(q, end);
            _log?.Info(LogCategory, "xp: " + SharesNote);
        }

        return true;
    }

    /// <summary>
    /// M6 item 14: the allocation's summary line. Each stat: the experience this allocation spent on it, that as a percent of the allocation, and <c>run</c>, the stat's cost in all as a percent of the experience earned (the server's own figures), with the cap after a
    /// slash for a stat a cap binds and <c>over</c> when the running share is past it (a character built before the cap, or the run-line cure). Then the groups and what is banked, with its reason.
    /// </summary>
    private string Shares(PlayerQualities q, XpSpendEnd end)
    {
        var c = CultureInfo.InvariantCulture;
        var total = Math.Max(0, q.TotalExperience);
        var cap = _ladder?.StatCap;
        var parts = new List<string>();
        string Percent(long part, long whole) => whole > 0 ? (100.0 * part / whole).ToString("0.0", c) + "%" : "n/a";
        string Pair(long here, long run) => string.Create(c, $"{here} {Percent(here, _allocation)} run {Percent(run, total)}");
        long Here(MageStatKind kind, uint id) => _spentHere.GetValueOrDefault((kind, id));
        void Bound(MageStatKind kind, uint id, string name, long run)
        {
            var limit = cap is not null && StatCap.Binds(kind, id) ? string.Create(c, $"/{cap.LimitPercent(kind, id)}%{(cap.Limit(kind, id, (ulong)total) < (ulong)run ? " over" : string.Empty)}") : string.Empty;
            parts.Add(string.Create(c, $"{name} {Pair(Here(kind, id), run)}{limit}"));
        }

        long attributesHere = 0, attributesRun = 0;
        foreach (var (id, name) in new[] { (MageTemplate.Strength, "Strength"), (MageTemplate.Endurance, "Endurance"), (MageTemplate.Coordination, "Coordination"), (MageTemplate.Quickness, "Quickness"), (MageTemplate.Focus, "Focus"), (MageTemplate.Self, "Self") })
        {
            if (q.TryGetAttribute(id, out var a))
            {
                Bound(MageStatKind.Attribute, id, name, a.Experience);
                attributesHere += Here(MageStatKind.Attribute, id);
                attributesRun += a.Experience;
            }
        }

        foreach (var (id, name) in new[] { (MageTemplate.MaxHealth, "Max Health"), (MageTemplate.MaxStamina, "Max Stamina"), (MageTemplate.MaxMana, "Max Mana") })
        {
            if (q.TryGetVital(id, out var v))
            {
                Bound(MageStatKind.Vital, id, name, v.Experience);
            }
        }

        var listed = _ladder is not null ? _split.Skills : [.. _plan?.Targets.Where(t => t.Kind == MageStatKind.Skill).Select(t => t.Id).Distinct() ?? []];
        long listedHere = 0, listedRun = 0, otherHere = 0, otherRun = 0;
        foreach (var id in listed)
        {
            if (!q.TryGetSkill(id, out var skill) || skill.AdvancementClass < SkillRules.TrainedClass)
            {
                parts.Add(SkillLabel(id) + " untrained");
                continue;
            }

            parts.Add(SkillLabel(id) + " " + Pair(Here(MageStatKind.Skill, id), skill.Experience));
            listedHere += Here(MageStatKind.Skill, id);
            listedRun += skill.Experience;
        }

        var others = new List<string>();
        foreach (var (id, skill) in q.Skills.OrderBy(k => k.Key))
        {
            if (listed.Contains(id) || (skill.Experience == 0 && Here(MageStatKind.Skill, id) == 0))
            {
                continue;
            }

            others.Add(SkillLabel(id));
            otherHere += Here(MageStatKind.Skill, id);
            otherRun += skill.Experience;
        }

        var why = end switch
        {
            XpSpendEnd.PoolCoversNothing => _cheapest is { } cheapest ? string.Create(c, $"no rule's next rank fits: the cheapest is {cheapest.Name} {cheapest.Ranks} -> {cheapest.Ranks + 1} for {cheapest.Cost:N0}") : "no rule's next rank fits",
            XpSpendEnd.PlanReached => _heldNames.Count > 0 ? "every rank the caps allow is bought: held to the next allocation: " + string.Join(", ", _heldNames) : "every planned rank is bought at this total",
            XpSpendEnd.RaiseCap => "the raise cap ended this call: the allocation goes on in the next",
            _ => "the call ended " + end,
        };
        return string.Create(
            c,
            $"shares: allocation={_allocation} spent={_allocationSpent} banked={Banked} earned={total} caps={(cap is null ? "none" : string.Create(c, $"health<={cap.AimPercent}%,attribute<={cap.MaxPercent}%"))} | {string.Join(" | ", parts)} | other skills{(others.Count > 0 ? " (" + string.Join(", ", others) + ")" : string.Empty)} {Pair(otherHere, otherRun)} | groups: attributes {Pair(attributesHere, attributesRun)}; listed skills {Pair(listedHere, listedRun)} | banked {Banked}: {why}");
    }

    private string SkillLabel(uint id) =>
        id is MageTemplate.MeleeDefense or MageTemplate.ArcaneLore or MageTemplate.MagicDefense or MageTemplate.ManaConversion or MageTemplate.Jump or MageTemplate.Run or MageTemplate.CreatureEnchantment or MageTemplate.ItemEnchantment
            or MageTemplate.LifeMagic or MageTemplate.WarMagic or MageTemplate.Loyalty or MageTemplate.Salvaging or MageTemplate.Alchemy || _split.Skills.Contains(id)
            ? MageTemplate.SkillName(id)
            : string.Create(CultureInfo.InvariantCulture, $"skill {id}");
}
