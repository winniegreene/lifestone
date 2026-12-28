using System.Globalization;
using DatReaderWriter.Enums;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Threat;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.World;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// M5 7 F23 (soak round 2's death: 50 s in the upkeep with health 110, 95, 72, 35, 24, 1 of 195 and the mana at 313-334, and nothing cast). The vitals guard runs in every autopilot state but the fight (which has its own emergency, F16/F19/F21)
/// while the mage is in the world and alive: under the emergency line (<see cref="FightEmergency"/>, the fight's own line and options, <c>--fight-emergency-floor/-safe/-margin</c>, the line raised by the incoming rate the
/// <see cref="HostileWatch"/> measures) it runs the fight's heal pick (<see cref="HealPick"/> over <see cref="FightHealPick"/>'s candidates: Heal Self against each drain level on the fullest target whose REAL health the server gave, never an
/// unknown read as full, D92) at once, and again after each cast, until the safe line. It preempts the state's own casts: while it holds, the autopilot does not step the state's station, so the station starts no cast; the busy rules hold, as
/// the guard's own cast waits for the Action API's lanes to be free (an action of the station in flight ends first). Every decision is one line, <c>guard: &lt;state&gt;: ...</c>.
/// <para>M6 14 the losing race (live 2026-11-15 04:13:09 to 04:13:27 UTC, <c>cache/m6/14/live/ladder25</c>: on the Tusker Holding's approach the guard held the travel state under its line and cast Drain Health Other I eight times in a row,
/// each landing 8 to 12 health, while six attackers took her from 121 to 0; the travel leg's own retreat never ran because the guard held the state): at each pick the guard reads the race (<see cref="LosingRace"/>): the heal she can
/// sustain, measured where it can be (<see cref="MeasuredHeals"/>: the heals ACE gave, the drains' ratio to the formula, the share of casts that landed), against the incoming rate the <see cref="HostileWatch"/> measures. Losing, it heals
/// only while one more heal still leaves her the way out (<see cref="RecallWayOut"/>: Lifestone Recall's cast and ACE's recall delay, at the incoming rate, after the attack's largest hit); past that it says so with its numbers, lets
/// go of the state and asks the leave (<see cref="LeaveRoad"/>: the survival layer's, or the retreat rule's, by Lifestone Recall while the recall is paid), and starts no heal while the recall is cast (<see cref="HoldOff"/>). With no
/// leave from where she is, it heals on and says so. The lead, 2026-11-15 (live ladder27 06:04:07 UTC: recalled at 166 of 206 and rising, one wasp of two left, on 15.7 heal against 16.2 incoming): the race reads both sides (<see cref="LosingRaceInput"/>):
/// her health's measured trend (<see cref="HealthTrend"/>: rising or level is not losing), the incoming of the attackers still alive (<see cref="HostileWatch.LivingShare"/>), and the kill side: the attackers on her with their known
/// remaining health against her measured damage a second (<see cref="KillRate"/>). Losing the heal race but killing first, it lets the fight-back's bolts go on (<see cref="FightOnSeconds"/>); lost only when both sides fail. M6 the race
/// against the kills (the owner, 2026-11-21; docs/session.md section 140): the race is held too when the kills take no longer than her health lasts above the way out's need at the net loss (the incoming less the heal she can
/// sustain); held, she fights back and keeps healing, and the leave does not fire. Her bolts not measured yet, the kill side is the fight's derivation (<see cref="DerivedAgainst"/>).</para>
/// <para>M6 14 the losing race, the target's health: each drain target is read from the one picture of its health (<see cref="KnownTargetHealth"/>: its facts' maximum health, the server's last report as the base it arrived at, less
/// her damage lines and the takes of her drains at it, the takes worked back from ACE's gain lines), its distance from the body the screen draws (<see cref="IGameSessionView.Live"/>); the candidates are the ground's targets, the
/// fight-back's target and every creature heard attacking her, the fullest by what a drain can take from it. M6 16 Q5: the health number itself is the session's one picture's (<see cref="PictureHealth"/>,
/// <c>AutopilotVitalsGuard.HealthPicture.cs</c>); the trackings say who is offered and carry the facts.</para>
/// </summary>
internal sealed partial class AutopilotVitalsGuard
{
    private const uint CreatureItemType = ItemTypeIds.Creature;

    /// <summary>M6 14 the losing race: the seconds the guard starts no heal after it handed the race to the leave: the way out's (<see cref="RecallWayOut.Seconds"/>) and a retry's.</summary>
    public const double HoldOffSeconds = RecallWayOut.Seconds + RetrySeconds;

    private readonly Dictionary<uint, KnownTargetHealth> _known = [];
    private readonly List<uint> _gone = [];
    private readonly List<uint> _potionScratch = [];
    private readonly HashSet<uint> _unknownNoted = [];
    private long _chatScanned = -1;
    private uint _drainTarget;
    private string _drainSpell = string.Empty;
    private string _drainName = string.Empty;
    private TransferRow _drainRow;
    private double _drainFormula;
    private double _holdOffUntil = double.NegativeInfinity;
    private bool _holdOffLogged;
    private string _raceLogged = string.Empty;
    private readonly HealthTrend _trend = new();
    private readonly KillRate _kills;
    private readonly Func<string, bool> _drainOwns;
    private double _fightOnUntil = double.NegativeInfinity;
    private string _raceVerdictLogged = string.Empty;
    private double _raceLoggedAt = double.NegativeInfinity;

    /// <summary>M6 14 the losing race: the seconds the guard lets a fight she wins by killing go on before it reads the race again (Lifestone's own: one bolt's cast, about 3 s live, is longer; a second keeps the read close).</summary>
    public const double FightOnSeconds = 1.0;

    /// <summary>M6 14 the losing race: the least seconds between two race lines of the same verdict (Lifestone's own: a fight the guard lets go on reads the race each second).</summary>
    public const double RaceLogSeconds = 3.0;

    private readonly IReadOnlyDictionary<uint, SpellInfo> _spells;
    private readonly HuntingGround _ground;
    private IReadOnlyList<GroundTarget>? _targets; // M6 0 a5: the fight's targets (FightTargets.Of): an outdoor ground's outdoor.creatures within its band; built once
    private readonly ILogSink _log;
    private readonly HostileWatch _watch;
    private readonly FightEmergency _emergency;
    private readonly FightDrain _drain;
    private readonly FightRefill _payable;
    private readonly MeasuredHeals _heals = new();
    private readonly double _castChance;
    private readonly string? _accountName;
    private readonly double _damageWeight;
    private readonly EmergencyHealing _healing = new();
    private readonly EmergencyDrinks _drinks;

    // The race's candidates: each heal at its own size, cut to her maximum health, not to the health missing now (the pick's cut). At full health the pick's are 0, and the race read "the heal she can sustain, 0/s" with Heal Self VI
    // held (Dora's cache/dora/options-report-stay/game-console.txt, 22:10:24.500 UTC, at 207 of 207). Built beside the pick's in Assess.
    private readonly HealCandidate[] _raceCandidates = new HealCandidate[FightDrain.MaxLevels];
    private HealCandidate _raceSelf;
    private string _state = string.Empty;
    private bool _waitLogged;
    private bool _nothingLogged;
    private bool _noCasterLogged;
    private bool _settleLogged;
    private double _castAt;
    private double _retryAt = double.NegativeInfinity;
    private double _modeAskedAt = double.NegativeInfinity;
    private string _refusalLogged = string.Empty;
    private double _asideUntil = double.NegativeInfinity;
    private uint _aMana;
    private uint _aTarget;
    private uint _aTargetHealth;
    private float _aDistance;
    private string _aName = string.Empty;
    private int _aCount;
    private bool _aCanSelf;
    private HealCandidate _aSelf;
    private double _aSelfRate;
    private int _aBest;
    private double _aBestRate;
    private double _aChosenScore;

    /// <summary>The least seconds between two attempts after a refused cast or an unanswered mode change (M5 7 F24: the corpse trip's guard retried dozens of times in one frame).</summary>
    public const double RetrySeconds = 1.0;

    /// <summary>The guard of an autopilot run.</summary>
    /// <param name="spells">The SpellTable's spells.</param>
    /// <param name="ground">The ground (its targets' max health and magic defence for the drains).</param>
    /// <param name="options">The autopilot's options (the fight's emergency line and the heal pick's damage weight, as the fight reads them).</param>
    /// <param name="castChance">The least cast chance of the Heal Self level (the buff options').</param>
    /// <param name="watch">The hostiles and the incoming rate.</param>
    /// <param name="log">Where it logs (the autopilot's category).</param>
    public AutopilotVitalsGuard(IReadOnlyDictionary<uint, SpellInfo> spells, HuntingGround ground, AutopilotOptions options, double castChance, HostileWatch watch, ILogSink log)
    {
        (_spells, _ground, _watch, _log, _castChance) = (spells, ground, watch, log, castChance);
        _emergency = new FightEmergency(options.EmergencyFloorPercent, options.EmergencySafePercent, options.EmergencyMarginPercent);
        _damageWeight = options.HealDamageWeight;
        _drain = new FightDrain(spells, log, 1, 100);
        _drinks = new EmergencyDrinks(_drain, HasDrainSource, log, AutopilotScenario.LogCategory);
        _payable = new FightRefill(spells, log, 0, options.Buff?.AccountName);
        _kills = new KillRate(spells);
        _isWar = id => spells.TryGetValue(id, out var info) && info.School == MagicSchool.WarMagic;
        _spellOf = id => _spells.TryGetValue(id, out var info) ? info : null; // M6 the race against the kills: the derived kill side's spell lookup, made once
        _drainOwns = DrainOwns;
        _accountName = options.Buff?.AccountName; // M6 1 h1: the autopilot sets it from its journey context
    }

    /// <summary>True while the guard holds the state (under the line, waiting for the lanes or casting).</summary>
    public bool Holding { get; private set; }

    /// <summary>M6 8 K: true while the guard's own heal or drain is being cast: the survival layer does not leave under it.</summary>
    public bool CastRunning => _drinks.Pending || _drain.Cast is { IsRunning: true };

    /// <summary>The guard's heals and drains that landed.</summary>
    public int Landed { get; private set; }

    /// <summary>The guard's casts that ended in ACE's YoureTooBusy (0x001D) and wait a second for the next try (M5 7 F30).</summary>
    public int Busy { get; private set; }

    /// <summary>The guard's casts started.</summary>
    public int Casts { get; private set; }

    /// <summary>
    /// M6 6 F2 (closes <c>f23-guard-nothing-paid</c>): true while the guard's last pick under its line found no Heal Self and no drain payable. The autopilot answers it with the retreat rule (<c>AutopilotScenario.GuardRetreat</c>):
    /// on the ground the retreat takes the mage home; elsewhere the state goes on.
    /// </summary>
    public bool NothingPaid { get; private set; }

    /// <summary>
    /// M6 14 walk drains (the owner, 2026-11-15: the runs drain as the grounds do; live ladder23 02:51:43 UTC: "no drain offered ... no target of known health in reach" with Reedshark Ravagers on her): a travel leg's fight-back target
    /// with its health as data (<see cref="Scenarios.Journey.JourneyFacts.FightBackTarget"/>), or null. When no target of the ground is in reach, the heal pick offers Drain Health Other on it, its take from its known health and its kind's
    /// drain resistance (<see cref="DrainResist.Of"/>: a kind that lets no drain through, an Armored Tusker, is never offered).
    /// </summary>
    public Func<KnownTargetHealth?>? WalkTarget { get; set; }

    /// <summary>True when none of the creatures that struck at him in the fight under way is alive; null with no such fight, and then the server's motions tell whether one is after him (<see cref="Race"/>).</summary>
    public Func<IGameSessionView, double, bool?>? NobodyOnHim { get; set; }

    internal Func<IncomingRead, double, double, bool>? FinishAvailable { get; init; }

    /// <summary>
    /// M6 14 the losing race: true from the pick where the guard found the race lost and a leave open (<see cref="LeaveRoad"/>) until the autopilot takes the leave (<see cref="RaceTaken"/>), the hold off ends or the health is back at the
    /// safe line. The survival layer reads it (<c>SurvivalInput.GuardRaceLost</c>), and the retreat rule from a state on the ground.
    /// </summary>
    public bool RaceLost { get; private set; }

    /// <summary>M6 14 the losing race: the race in words with its numbers, as the guard last read it lost (empty before).</summary>
    public string RaceWhy { get; private set; } = string.Empty;

    /// <summary>
    /// M6 14 the losing race: the leave the state she is in can take now, asked when the race is lost: open with the road in words (the survival layer's leave, or the retreat rule's, by Lifestone Recall while the recall is paid), or
    /// closed with why not (the guard then heals on). Null: no leave is wired (a run off the ladder's job), the guard heals on.
    /// </summary>
    public Func<(bool Open, string Why)>? LeaveRoad { get; set; }

    /// <summary>M6 14 the losing race: the autopilot took the leave the race asked for: the flag is down, and no heal starts before the hold off ends (the recall's cast and ACE's delay).</summary>
    /// <param name="clock">The session clock.</param>
    public void RaceTaken(double clock)
    {
        RaceLost = false;
        _holdOffUntil = Math.Max(_holdOffUntil, HoldOffEnd(clock));
    }

    /// <summary>The leave the race asked for is not taken: the flag and the hold off are down, so he heals again at once.</summary>
    public void LeaveRefused() => (RaceLost, _holdOffUntil, _holdOffLogged) = (false, double.NegativeInfinity, false);

    /// <summary>The hold off's end from <paramref name="clock"/>: <see cref="HoldOffSeconds"/> after her hands are free of the cast in flight the last race read (<see cref="HandsBusy"/>), as the recall cannot be cast before.</summary>
    private double HoldOffEnd(double clock) => Math.Max(clock, _handsFreeAt) + HoldOffNow;

    /// <summary>The hold off's seconds for the way home of his role (<see cref="RecallWayOut.SecondsOf"/>).</summary>
    public double HoldOffNow => _wayOutSeconds + RetrySeconds;

    private double _wayOutSeconds = RecallWayOut.Seconds;

    private double _handsFreeAt = double.NegativeInfinity;
    private uint _handsSpell; // the spell of the cast in flight the last HandsBusy read, 0 with none
    private uint _handsTarget;

    /// <summary>
    /// The seconds her hands stay on a cast in flight (<see cref="ActionApi.CastHandsNow"/>), which ACE gives a non-PK player no way to cancel (<c>Player.DoCastSpell_Inner</c>, Player_Magic.cs @95ef426d): the way out cannot start
    /// before. 0 with none, or on a view without the Action API.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="clock">The session clock.</param>
    /// <param name="why">The cast and where its seconds came from, or null with none.</param>
    public double HandsBusy(IGameSessionView session, double clock, out string? why)
    {
        ArgumentNullException.ThrowIfNull(session);
        why = null;
        _handsFreeAt = clock;
        _handsSpell = 0;
        _handsTarget = 0;
        if (session.Actions is not ActionApi api || api.CastHandsNow(_accountName) is not { Seconds: > 0 } hands)
        {
            return 0;
        }

        _handsSpell = hands.SpellId;
        _handsTarget = hands.Target;
        var name = _spells.TryGetValue(hands.SpellId, out var info) ? info.Name : "spell " + hands.SpellId.ToString(CultureInfo.InvariantCulture);
        why = string.Create(CultureInfo.InvariantCulture, $"{name} sent {hands.SinceSend:0.00} s ago, timed by {hands.Source}");
        _handsFreeAt = clock + hands.Seconds;
        return hands.Seconds;
    }

    /// <summary>
    /// M6 14 the losing race: no heal starts for <see cref="HoldOffSeconds"/>: a leave by Lifestone Recall is under way (the fight's retreat for the race: under the guard's line the next state's first frames would otherwise heal before the
    /// recall is cast). Logged once a hold off.
    /// </summary>
    /// <param name="clock">The session clock.</param>
    /// <param name="why">Why, for the line.</param>
    public void HoldOff(double clock, string why)
    {
        _holdOffUntil = Math.Max(_holdOffUntil, HoldOffEnd(clock));
        _holdOffLogged = true;
        _log.Info(AutopilotScenario.LogCategory, string.Create(CultureInfo.InvariantCulture, $"guard: holds off for {_holdOffUntil - clock:0.##} s: {why}: no heal starts while her hands finish the cast in flight, Lifestone Recall is cast and ACE's recall delay runs (M6 14 the losing race)"));
    }

    /// <summary>The loss a second her health's trend measures, or 0 when it does not fall or is not measured (<see cref="LosingRace.MeasuredLoss(double?)"/>).</summary>
    /// <param name="clock">The session clock.</param>
    public double MeasuredLoss(double clock) => LosingRace.MeasuredLoss(_trend.TryRead(clock, out var slope, out _) ? slope : null);

    /// <summary>True while a hold off stands (<see cref="HoldOff"/>, <see cref="RaceTaken"/>).</summary>
    /// <param name="clock">The session clock.</param>
    public bool HoldingOff(double clock) => clock < _holdOffUntil;

    /// <summary>M6 6 F2: true while the guard's emergency is set aside (<see cref="FightEmergency.MaxFailsInARow"/> casts in a row that did not land, for <see cref="FightEmergency.AsideSeconds"/>): the retreat rule's <c>aside=</c>.</summary>
    /// <param name="clock">The session clock.</param>
    public bool EmergencyAside(double clock) => clock < _asideUntil;

    /// <summary>
    /// M6 6 F2: the retreat rule's heal read, with no cast: the heal pick the guard would make now (<see cref="HealPick.Choose"/> over Heal Self and the drains, the same candidates as its own pick). False when the mana, the health or
    /// Life Magic is unread (an unread is never "nothing payable").
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="healPerSecond">The chosen heal's health a second (0 when nothing is payable).</param>
    /// <param name="payable">False when nothing is payable.</param>
    public bool AssessHeal(IGameSessionView session, out double healPerSecond, out bool payable)
    {
        ArgumentNullException.ThrowIfNull(session);
        (healPerSecond, payable) = (0, true);
        if (!OwnHealthSpent.TryLeft(session, out var health, out var max) || max == 0)
        {
            return false;
        }

        ReadChat(session.State.Chat);
        Sample(session, session.Clock.Now);
        if (!session.State.Policy.Role.CastsInTheField)
        {
            (healPerSecond, _, payable) = FieldHealNow(session, session.Clock.Now, health, max, rested: false);
            return true;
        }

        var choice = Assess(session, session.Clock.Now, health, max);
        if (choice == NotRead)
        {
            return false;
        }

        payable = choice != HealPick.Nothing;
        healPerSecond = _aChosenScore; // the chosen heal's score as the retreat rule has always read it (M6 14 tactics changed the pick, not this read)
        return true;
    }

    /// <summary>
    /// M6 14 the losing race: the race now, with no cast (the retreat rule's read in the fight and on the ground): the heal pick the guard would make (<see cref="Assess"/>), the most health a second its candidates sustain, the incoming
    /// rate and the attack's largest hit, against the way out. False when the health, the mana or Life Magic is unread.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="clock">The session clock.</param>
    /// <param name="input">What the race read.</param>
    /// <param name="answer">The race's answer.</param>
    public bool Race(IGameSessionView session, double clock, out LosingRaceInput input, out LosingRaceAnswer answer)
    {
        ArgumentNullException.ThrowIfNull(session);
        (input, answer) = (default, default);
        if (!OwnHealthSpent.TryLeft(session, out var health, out var max) || max == 0 || health == 0)
        {
            return false;
        }

        ReadChat(session.State.Chat);
        Sample(session, clock);
        if (!session.State.Policy.Role.CastsInTheField)
        {
            var (healPerSecond, healSeconds, held) = FieldHealNow(session, clock, health, max, rested: true);
            input = RaceInput(session, clock, health, healPerSecond, healSeconds, held);
            if (input.Attackers > 0 && !_watch.AttackedSinceKill(clock) && (NobodyOnHim?.Invoke(session, clock) ?? !AnyAfterHim(session.State)))
            {
                // For some seconds after a win every creature of the dead one's name in reach is read as an attacker, one that sleeps too, and what the dead one took as its work
                input = PullOnPurpose.NobodyOnHer(in input) with { IncomingAllPerSecond = input.IncomingPerSecond };
                _counted.Clear();
            }

            answer = Decide(in input, clock);
            return true;
        }

        var choice = Assess(session, clock, health, max);
        if (choice == NotRead)
        {
            return false;
        }

        input = RaceInput(session, clock, health, choice);
        answer = LosingRace.Decide(in input);
        return true;
    }

    /// <summary>
    /// The race's inputs after an <see cref="Assess"/>, both sides. Her side: the trend of her health (<see cref="HealthTrend"/>); the heal she can sustain, the best of Heal Self and the drain candidates by what they give her a second
    /// (<see cref="HealPick.Sustained(in HealCandidate, double)"/>: the chance it lands, the resist roll against the target's Magic Defense in a drain's and the measured share of its casts that landed on that kind taking over, <see cref="MeasuredHeals.LandShare(string, string, double)"/>;
    /// its heal at its own size cut to her maximum health, not to the health missing now; its cast seconds, Heal Self's measured; and its mana's seconds at the dance's rate); the chosen heal's seconds (the way out starts after it); the incoming of the living attackers (<see cref="IncomingNow"/>) and the larger
    /// of the ten seconds' largest hit and the attack's (<see cref="HostileWatch.LargestOfAttack"/>). The kill side: the attackers on her and the seconds her bolts need to kill them (<see cref="AttackersOnHer"/>).
    /// </summary>
    private LosingRaceInput RaceInput(IGameSessionView session, double clock, uint health, int choice)
    {
        var selfSeconds = _heals.Seconds(_aSelf.Name, _aSelf.CastSeconds); // Heal Self's measured seconds where it has landed, else ACE's for its level (MeasuredHeals.SelfSecondsSeed), as the pick reads them
        _aBestSustained = 0.0;
        if (_aCanSelf)
        {
            _aBestSustained = HealPick.Sustained(_raceSelf with { Chance = _heals.LandShare(_raceSelf.Name, null, _raceSelf.Chance), CastSeconds = selfSeconds }, FightRates.SeedSecondsPerMana);
        }

        for (var i = 0; i < _aCount; i++)
        {
            var rate = HealPick.Sustained(_raceCandidates[i] with { Chance = _heals.LandShare(_raceCandidates[i].Name, _aName, _raceCandidates[i].Chance) }, FightRates.SeedSecondsPerMana);
            if (rate > _aBestSustained)
            {
                _aBestSustained = rate;
            }
        }

        var heal = choice == HealPick.HealSelf ? HealPick.Sustained(_raceSelf with { Chance = _heals.LandShare(_raceSelf.Name, null, _raceSelf.Chance), CastSeconds = selfSeconds }, FightRates.SeedSecondsPerMana)
            : choice >= 0 ? HealPick.Sustained(_raceCandidates[choice] with { Chance = _heals.LandShare(_raceCandidates[choice].Name, _aName, _raceCandidates[choice].Chance) }, FightRates.SeedSecondsPerMana) : 0;
        var next = choice == HealPick.HealSelf ? selfSeconds : choice >= 0 ? _healing.Candidates[choice].CastSeconds : 0;
        var selfReady = _aCanSelf && _aSelf.Chance >= 0.95 &&
            _spells.TryGetValue(Fighter.RecallHome.LifestoneRecallSpell, out var recall) &&
            session.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxMana, out var mana, out var maxMana) &&
            mana >= _aSelf.Mana + ManaWayOut.RecallNeed(recall, maxMana);
        return RaceInput(session, clock, health, Math.Max(heal, _aBestSustained), next, HealPaidNow(choice)) with
        {
            RecoverableHealth = choice == HealPick.HealSelf && selfReady ? _aSelf.Heal * _aSelf.Chance : 0,
            SelfHealAvailable = selfReady && _aSelf.Heal > 0,
        };
    }

    /// <summary>The race's inputs with the heal already read: its health a second, its seconds, and whether it can be had now.</summary>
    private LosingRaceInput RaceInput(IGameSessionView session, double clock, uint health, double healPerSecond, double healSeconds, bool healPaid)
    {
        SayUnreadLoad(session);
        var read = _watch.Read(clock);
        var biggest = Math.Max(read.BiggestHit, _watch.LargestOfAttack(clock));
        var incoming = IncomingNow(session, clock, out var why);
        var attackers = AttackersOnHer(session, clock, out var remaining, out var killSeconds, out var unknown, out var detail);
        ShadowAttackers(session, clock, attackers); // M6 16 E2b: the threat board is asked the same beside it (report-only)
        double? trend = _trend.TryRead(clock, out var slope, out _) ? slope : null;
        var killUnknown = attackers == 0 ? "no attacker read on her" : unknown;
        var busy = HandsBusy(session, clock, out var busyWhy);
        return new LosingRaceInput(health, incoming, biggest, healPerSecond, healSeconds, RecallWayOut.SecondsOf(session.State.Policy.Role) + busy)
        {
            WayOutBinds = session.State.Policy.Role.HomeByCommand,
            BusySeconds = busy,
            BusyWhy = busyWhy,
            HealInFlight = busy > 0 ? HealOfCast(session, _handsSpell, health) : 0,
            CommittedBoltTarget = busy > 0 && _handsTarget != 0 && _isWar(_handsSpell)
                && WarSpellData.TryGet(_handsSpell, out var sent) && sent.Kind is WarKind.Bolt or WarKind.Streak
                ? _handsTarget : 0,
            TrendPerSecond = trend,
            IncomingAllPerSecond = _watch.AverageOfAll(clock),
            HitsPerSecond = read.PerSecond,
            IncomingWhy = why,
            Attackers = attackers,
            AttackersHealth = killUnknown is null ? remaining : null,
            KillPerSecond = killUnknown is null && killSeconds > 0 && !double.IsPositiveInfinity(killSeconds) ? remaining / killSeconds : null,
            KillUnknown = killUnknown ?? (double.IsPositiveInfinity(killSeconds) ? SideWords(session) + " land on none of them" : null),
            KillDetail = detail,
            Stamina = StaminaNow(session, health, in _onHim),
            HealPaid = healPaid, // a heal her mana cannot pay sustains nothing
            NoHealWhy = session.State.Policy.Role.CastsInTheField ? null : "the pack holds nothing to heal with now",
            BoltSeconds = BoltSecondsNow(session, out _),
            Each = _eachCount > 0 ? _each.AsSpan(0, _eachCount).ToArray() : default, // the kills about to land (the owner's ruling of 2026-11-24)
        };
    }

    /// <summary>The race against the kills (docs/session.md section 140): true when the pick chose a heal her mana covers (<see cref="HealPick.Nothing"/> is none).</summary>
    private static bool HealPaidNow(int choice) => choice >= 0 || choice == HealPick.HealSelf;

    /// <summary>
    /// The health the cast in flight gives her when it lands (<see cref="LosingRaceInput.HealInFlight"/>): a Heal Self level its measured mean where it has landed, else ACE's for its level, as the pick reads it
    /// (<see cref="FightHealPick.SelfCandidate"/>); a health drain level the pick's candidate at the target it reads now; cut to the health she misses. 0 for any other cast, whoever sent it (the fight or the guard).
    /// </summary>
    private double HealOfCast(IGameSessionView session, uint spell, uint health)
    {
        if (spell == 0 || !session.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxHealth, out _, out var max) || max <= health)
        {
            return 0;
        }

        var missing = max - health;
        for (var i = 0; i < VitalsMeans.HealSelf.Count; i++)
        {
            if (VitalsMeans.HealSelf[i] == spell)
            {
                var name = _spells.TryGetValue(spell, out var info) ? info.Name : _drain.HealName;
                return Math.Min(missing, _heals.Expected(name, null, MeasuredHeals.SelfSeed(i + 1)));
            }
        }

        for (var i = 0; i < _aCount; i++)
        {
            if (_drain.Levels[_healing.LevelIndex[i]].Info.Id == spell)
            {
                return Math.Min(missing, Math.Max(0, _healing.Candidates[i].Heal));
            }
        }

        return 0;
    }

    /// <summary>M6 the race against the kills: one bolt's seconds, the cast cycle meter's for her War Magic (<see cref="CastCycleMeter.BoltSecondsOf"/>: measured once measured, else its seed).</summary>
    private double BoltSecondsNow(IGameSessionView session, out bool measured) => Swing(session, 0) is { } swing ? SwingSecondsNow(session, swing, out measured) : CastCycleMeter.BoltSecondsOf(session.State, _isWar, out measured);

    private readonly Func<uint, bool> _isWar;

    /// <summary>
    /// M6 the race against the kills (docs/session.md section 140; live run 12 18:43:40.488 UTC: "the kill side not read (her bolts are not measured yet: 2 War Magic cast(s), 0 damage line(s)"): her expected damage a second on a creature
    /// of weenie <paramref name="wcid"/> while her bolts are not measured, as the fight derives it (<c>FightScenario.SideOf</c>): the line of her book that hits the kind hardest (<c>CastElement.BestOn</c>: ACE's mean hit on her
    /// War Magic, the kind's resistance from the bestiary, the caster in her hands; at the fight's chance, <see cref="Scenarios.Journey.WarBoltPick.FightChance"/>, under no cap), times the share of her bolts that land on
    /// the kind (<see cref="KillRate.LandShare"/>: ACE's resist roll, her measured landings and resists taking over), over one bolt's seconds (<see cref="BoltSecondsNow"/>). False when no line is castable or every one is resisted whole.
    /// </summary>
    private bool DerivedAgainst(IGameSessionView session, uint wcid, string kind, double chance, double clock, out double perSecond, out string words)
    {
        (perSecond, words) = (0, string.Empty);
        if (Swing(session, wcid) is { } swing)
        {
            perSecond = swing.IsCeiling ? 0 : Pace(session, wcid)?.PerSecond ?? 0;
            words = "derived: his swing: " + SwingChoice.Line(swing);
            return perSecond > 0;
        }

        if (CombatTargets.BestBolt(session.State, wcid, _spellOf) is not { Expected: > 0 } pick)
        {
            return false;
        }

        var seconds = BoltSecondsNow(session, out var measured);
        var share = _kills.LandShare(kind, chance);
        perSecond = pick.Expected * share / seconds;
        words = string.Create(CultureInfo.InvariantCulture, $"derived: {pick} landing {share:0.##} over {seconds:0.0} s a bolt ({(measured ? "her War Magic's measured cast cycle" : "the cast cycle's seed, none measured yet")})");
        return perSecond > 0;
    }

    private readonly Func<uint, SpellInfo?> _spellOf;

    private double _aBestSustained;
    private readonly Dictionary<string, (double Rate, int OnHer)> _kindRates = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _kindCaps = new(StringComparer.Ordinal);

    // The attack message gives a name. Dungeon walls can separate dozens of creatures
    // with that name. Keep every close attacker and the lower bound from the attack cadence.
    internal Func<IGameSessionView, uint, bool>? ClearAttackLine { get; init; }

    // Quest legs can run their own skirmish without a nested FightScenario.
    // Use the same wall sweep as hunting without suppressing measured hits.
    internal static bool ClearSkirmishLine(IGameSessionView view, uint guid) =>
        view.Actions.Shots is not { } shots || view.State.Self.Position is not { IsOutdoor: false } here ||
        !view.State.Objects.TryGet(guid, out var target) || view.Live.At(target) is not { } at ||
        shots.ClearAttackLine(in here, in at);

    private readonly HashSet<uint> _behindWall = [];
    private RaceAttacker[] _each = new RaceAttacker[8];
    private int _eachCount;
    private readonly List<uint> _counted = []; // all that the race counts as on her, those of unknown health too
    private StaminaCost _onHim; // what the attackers of the last AttackersOnHer cost his stamina
    private readonly LiveFightLine _line = new();
    private readonly System.Text.StringBuilder _detail = new();

    /// <summary>
    /// M6 14 attack timing (the owner, 2026-11-15: every fight number computed, never guessed): the creatures' attack timings each attacker's derived rate reads (<see cref="CreatureAttackTimes.For"/> of the session's dats: ACE's attack loop over each one's motion and
    /// combat tables); <see cref="CreatureAttackTimes.None"/> (the default, no dats) gives each the named 2.75 s fallback.
    /// </summary>
    public CreatureAttackTimes Times { get => _line.Times; init => _line.Times = value; }

    /// <summary>
    /// M6 14 the losing race (the lead, 2026-11-15, live 06:17:03 to 06:17:07 UTC: an Infected Assailer's first hits came while the incoming read only a Reaper's, the ten seconds' mean diluting it): the incoming of the attackers still
    /// alive. Each kind heard within <see cref="HostileWatch.AttackQuietSeconds"/> is read by its own hits, the dead's share out (<see cref="HostileWatch.KindRead"/>), over the seconds since its first attack in this attack (never diluted
    /// over a window it was not in); a kind whose attacks began under <see cref="NewKindSeconds"/> ago, or with fewer than <see cref="NewKindHits"/> attacks heard, is at least its derived rate (the ones of it on her, <see cref="OnHer"/>, at least one; its mean hit with criticals on
    /// her armour and live resistance against its damage type, at its own hits a second and with its priced spells (M6 14 attack timing: <see cref="Times"/>, ACE's attack loop over the dats): <see cref="CreatureFacts"/>, the world
    /// database's attacks).
    /// <para>M6 14 attack timing (the owner, 2026-11-15: every fight number computed, never guessed; live 06:17:07.285 UTC: the Infected Assailers' 4.2 s and five hits had ended their "new" read, so the guard took their measured 9.3 a second, the first hits of
    /// Assailers arriving one by one, and drained on at 122 while 3 to 4 of them and two Reapers took her to 0): a kind whose hits are measured over less than the hits' window (<see cref="RecentHits.AverageSeconds"/>) is still at least the
    /// derived rate of the ones of it on her (<see cref="OnHer"/>: alive, within <see cref="HostileReach.DefaultMetres"/> where the screen draws them, the kill side's picture); the measure lifts it when it reads more.</para>
    /// <para>M6 14 the losing race (live ladder45 2026-11-16 23:07:43 and 23:15:02 UTC, the Crater Pathway's Zefirs and Dark Wisps: recalled at 129 and 116 of 218 on 16.7 and 18.8 a second read against about 2.6 and 9 measured): once a
    /// kind's attacks span the whole window, its measured hits take over from the derived rate, which is not added to them: every hit of its creatures on her in that window is in the measure, its misses, evades and resisted spells
    /// heard as attacks that took nothing (<see cref="HostileWatch.AttacksOf"/>). The derived rate only fills the part of the window a kind was not yet heard in. So with every kind heard over the whole window the incoming is at
    /// most the window's plain mean of the hits, the dead's share out (<see cref="HostileWatch.AverageOfLiving"/>): the living's incoming never reads over the measured total. That mean, not the recent hits' burst read (the fight
    /// emergency's next-seconds read: 50 in 2 s from three kinds read 16.7 a second), is the floor for hits no kind is named for: the race compares rates sustained over seconds, and a burst's largest hit is in the way out's need.</para>
    /// <para>M6 14 the losing race (live ladder52 2026-11-17 04:54:27.874 UTC, the Crater Caves: a Nubilous Golem's first hit, 42, read as 42 a second, its 42 over a span of 0 s, against its derived 9.9 and the window's mean of 4.2, and she
    /// recalled out of the mote hunt at 137 of 199 with her health level): a kind heard under the window is never its damage over its short span. Its hits count over the window and its derived rate prices the part of the window it was
    /// not yet heard in (the walk's line, <see cref="FightLines.DeriveAttackers"/>, the same rule), never under the derived rate of the ones of it on her (the 06:17:07 protection above): the one 42 adds 4.2 a second to the golems'
    /// 9.9. A kind with no derived rate read is its hits over its span, the span never under <see cref="NewKindSeconds"/>.</para>
    /// <para>M6 14 the losing race (live ladder55 2026-11-17 07:51:27.657 UTC, the Crater Caves mote hunt: a new golem attack priced at the derived rate of the 5 Nubilous Golems alive, 8.6 a second, while 2 were on her, as the kill side
    /// counted; 12.5 against her heal's 8.6, and she recalled at 167 of 219): the derived rate, new or measuring, counts only the ones of the kind on her (<see cref="OnHer"/>: alive, not killed, within
    /// <see cref="HostileReach.DefaultMetres"/> where the screen draws them, the kill side's picture), at least one, never every one the object table holds alive.</para>
    /// <para>Within reach is not attacking (sprint run-fresh-m6r5, 2026-12-06 21:04:58 UTC, the Tusker Armory: eight Armored Tuskers within 40 m, two attacking, read 18 a second against a measured 5.8 and she recalled at 146 of 229):
    /// for a kind that strikes only in melee (<see cref="KindOnHer.Afar"/>) the count is the ones of it within melee reach (<see cref="RunPast.MeleeReachMetres"/>: they can strike at once) or, when more, the fewest of it that make its attacks heard at its derived cadence
    /// (<see cref="KindIncoming.AttackersHeard"/>), never more than are within reach; the kill side counts the nearest of it, as many. Both live reads agreed there: 2 tuskers drawn within 2.7 m and 2 shown by the attacks.</para>
    /// </summary>
    private double IncomingNow(IGameSessionView session, double clock, out string why)
    {
        var state = session.State;
        var sum = 0.0;
        _detail.Clear();
        _kindRates.Clear();
        _kindCaps.Clear();
        _behindWall.Clear();
        foreach (var name in AttackingNow(session, clock))
        {
            if (!_watch.KindRead(name, clock, out var damage, out var hits, out var since, out var living, out var everHeld))
            {
                continue;
            }

            if (everHeld && living == 0)
            {
                continue; // every one of the kind is dead: its hits are over
            }

            var attacks = _watch.AttacksOf(name, clock, out var span, out var heard) ? heard : hits;
            since = Math.Max(since, span);
            var window = RecentHits.AverageSeconds;
            var heardShare = Math.Clamp(since / window, 0, 1);
            var whole = KindIncoming.Whole(since, attacks, out var isNew); // its attacks span the hits' window: its measure is the whole of it
            var derived = 0.0;
            var derivedRead = false;
            KindOnHer one = default;
            var inReach = Math.Max(1, OnHer(session, name, HostileReach.DefaultMetres));
            var count = inReach;
            var immediate = inReach;
            // Once we have a full window of hits, the measured damage stands. The time
            // to kill the attackers still needs a count that respects the room walls.
            var checkWalls = inReach > 1 && ClearAttackLine is not null && state.Self.Position is { IsOutdoor: false };
            // One who swings fights among those that sleep: 17 Crimsonbacks lay within reach while two attacked, and the race gave the
            // ground up at 92% health for the time it takes to kill 17. So his count of a melee kind is cut however long it has attacked.
            var amongThem = inReach > 1 && Swings(session);
            if ((!whole || checkWalls || amongThem) && WcidOf(state, name) is { } wcid && CreatureFacts.All.Find(wcid) is { } fact)
            {
                one = _line.DerivedOn(state, wcid, name, fact, clock);
                if (one.Afar && checkWalls)
                {
                    immediate = OnHer(session, name, HostileReach.DefaultMetres, checkLine: true);
                }
                else if (!one.Afar && (!whole || amongThem))
                {
                    immediate = OnHer(session, name, RunPast.MeleeReachMetres);
                }
                count = KindIncoming.OnHer(inReach, immediate, attacks, since, one.AttackSeconds);
                derived = count * one.PerSecond;
                derivedRead = !whole;
            }

            // M6 14 tactics: the kind's rate is KindIncoming's, the one read the fight's target switch also makes: its hits over the window, the derived rate for the part of it the kind was not yet heard in, at least the derived; no
            // derived rate read: its hits over its span, the span never under the new read's seconds
            var rate = KindIncoming.Rate(damage, since, attacks, derived, derivedRead, out var blend);

            sum += rate;
            _kindRates[name] = (rate, count); // the kill side's ones of it and each one's share of its kind's rate
            if (count < inReach)
            {
                _kindCaps[name] = count; // the kill side counts the nearest of it, as many
            }

            var fewer = derivedRead && count < inReach
                ? string.Create(CultureInfo.InvariantCulture, $"; {count} of the {inReach} within reach: {immediate} {(one.Afar ? "in melee reach or with a clear line" : "within melee reach")}, and the fewest that make its {attacks} attack(s) over {since:0.#} s at one every {one.AttackSeconds:0.##} s")
                : string.Empty;
            var how = whole ? string.Create(CultureInfo.InvariantCulture, $", measured over the whole {window:0} s: its {attacks} attack(s) since {since:0.#} s")
                : derived > 0 ? string.Create(CultureInfo.InvariantCulture, $", {attacks} attack(s) over {since:0.#} s, derived {derived:0.#}/s {(isNew ? "while new" : "on her while measured under " + window.ToString("0", CultureInfo.InvariantCulture) + " s")} ({count} x {(one.Armed is { } armed ? armed.Words() : one.Timing!.Short())}{fewer}); its {damage:0} over the {window:0} s and the derived rate for the {(1 - heardShare) * window:0.#} s it was not heard give {blend:0.#}/s, at least the derived")
                : string.Create(CultureInfo.InvariantCulture, $", {attacks} attack(s) over {since:0.#} s, no derived rate read: its hits over {Math.Max(NewKindSeconds, since):0.#} s");
            _detail.Append(_detail.Length == 0 ? string.Empty : ", ").Append(string.Create(CultureInfo.InvariantCulture, $"'{name}' {rate:0.#}/s ({hits} hit(s) for {damage:0} over {Math.Min(RecentHits.AverageSeconds, since):0.#} s{how}{(everHeld ? $", {living} alive" : string.Empty)})"));
        }

        var mean = _watch.AverageOfLiving(clock);
        why = _detail.Length == 0 ? "no kind heard" : _detail.ToString();
        return Math.Max(sum, mean);
    }

    /// <summary>The living creatures named <paramref name="name"/> within <see cref="HostileReach.DefaultMetres"/> of her that stand nearer her than <paramref name="one"/> at <paramref name="metres"/> (the lower guid first at a tie). Allocation-free.</summary>
    private int NearerOfKind(IGameSessionView session, WorldObject one, string name, GlobalPosition self, double metres)
    {
        var nearer = 0;
        var blocked = _behindWall.Contains(one.Guid);
        var watch = _watch;
        foreach (var o in session.State.Objects.All)
        {
            if (o.Guid == one.Guid || (o.ItemType & CreatureItemType) == 0 || !string.Equals(o.Name, name, StringComparison.Ordinal) || o.Health is <= 0f || o.Motion is { Forward: WorldObjectTable.DeadMotionLowWord } || watch.IsKilled(o.Guid)
                || session.Live.At(o) is not { } p)
            {
                continue;
            }

            var d = p.ToGlobal().DistanceTo(self);
            var otherBlocked = _behindWall.Contains(o.Guid);
            if (d <= HostileReach.DefaultMetres && (blocked != otherBlocked ? blocked : d < metres || (d == metres && o.Guid < one.Guid)))
            {
                nearer++;
            }
        }

        return nearer;
    }

    /// <summary>
    /// M6 14 attack timing: the living creatures named <paramref name="name"/> within <paramref name="metres"/> of her where the screen draws them (<see cref="HostileReach.DefaultMetres"/>: the kill side's picture,
    /// <see cref="AttackersOnHer"/>); 0 when her position is not read. Allocation-free.
    /// </summary>
    private int OnHer(IGameSessionView session, string name, double metres, bool checkLine = false)
    {
        var state = session.State;
        if (state.Self.Position is not { } at)
        {
            return 0;
        }

        var self = at.ToGlobal();
        var count = 0;
        var watch = _watch;
        foreach (var o in state.Objects.All)
        {
            if ((o.ItemType & CreatureItemType) != 0 && string.Equals(o.Name, name, StringComparison.Ordinal) && o.Health is not <= 0f && o.Motion is not { Forward: WorldObjectTable.DeadMotionLowWord } && !watch.IsKilled(o.Guid)
                && session.Live.At(o) is { } p && p.ToGlobal().DistanceTo(self) <= metres)
            {
                if (checkLine && p.ToGlobal().DistanceTo(self) > RunPast.MeleeReachMetres && ClearAttackLine?.Invoke(session, o.Guid) == false)
                {
                    _behindWall.Add(o.Guid);
                    continue;
                }
                count++;
            }
        }

        return count;
    }

    /// <summary>M6 14 the losing race: a kind heard under this many seconds ago reads at least its derived rate (<see cref="KindIncoming.NewKindSeconds"/>).</summary>
    public const double NewKindSeconds = KindIncoming.NewKindSeconds;

    /// <summary>M6 14 the losing race: a kind with fewer hits measured than this reads at least its derived rate (<see cref="KindIncoming.NewKindHits"/>).</summary>
    public const int NewKindHits = KindIncoming.NewKindHits;

    /// <summary>The weenie class of a living creature named <paramref name="name"/> in the object table, or null.</summary>
    private static uint? WcidOf(GameState state, string name)
    {
        foreach (var o in state.Objects.All)
        {
            if ((o.ItemType & CreatureItemType) != 0 && string.Equals(o.Name, name, StringComparison.Ordinal) && o.Health is not <= 0f)
            {
                return o.Weenie.WeenieClassId;
            }
        }

        return null;
    }

    /// <summary>
    /// M6 14 the losing race, her side: one read for the race, each frame the autopilot runs (and at each read of the guard): her health for its trend (<see cref="HealthTrend"/>), the Action API's casts, her damage lines and the resists
    /// of her bolts (<see cref="KillRate"/>; a resist of the guard's own drain in flight is the drain's). Allocation-free.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="clock">The session clock.</param>
    public void Sample(IGameSessionView session, double clock)
    {
        ArgumentNullException.ThrowIfNull(session);
        _trend.Sample(session.State, clock);
        PictureOf(session); // M6 16 E2d, Q5: the session's one health picture hears from the guard's first sample
        _kills.Read(session.ActionLog, session.State.Chat, _drainOwns, BlowLog.Of(session.State));
        _kills.CycleSeconds = Swings(session) ? double.NaN : BoltSecondsNow(session, out _); // her damage a second on a kind is over the meter's bolt seconds
        ReadFlight(session);
        ReadKills(session, clock);
        _lastWalk = WalkTarget?.Invoke();
    }

    private long _killsSeen = -1;
    private KnownTargetHealth? _lastWalk;

    private readonly ProjectilesInFlight _flight = new();
    private long _flightActionsSeen = -1;
    private long _flightChatSeen = -1;
    private const string ResistTail = " resists your spell";

    /// <summary>
    /// The kills about to land (the owner's ruling of 2026-11-24, docs/session.md section 140): her projectiles in flight, in the one model the fight's pick reads (<see cref="ProjectilesInFlight"/>). Each confirmed War Magic cast of
    /// the Action API's log since the last read is entered from where she stands, its flight over the target's distance where the screen draws it; each of her damage lines and each resist of her spell takes its expected hit off, by
    /// the name of the cast's target (a resist of the guard's own drain in flight is the drain's). Allocates only for a cast or a line it takes.
    /// </summary>
    private void ReadFlight(IGameSessionView session)
    {
        var actions = session.ActionLog;
        var chat = session.State.Chat;
        if (_flightActionsSeen < 0 || _flightChatSeen < 0)
        {
            (_flightActionsSeen, _flightChatSeen) = (actions.Total, chat.Total);
            return;
        }

        var state = session.State;
        var fresh = (int)Math.Min(actions.Count, actions.Total - _flightActionsSeen);
        for (var i = actions.Count - fresh; i < actions.Count; i++)
        {
            var e = actions[i];
            if (e.Kind != ActionKind.CastSpell || e.Outcome.Kind != ActionOutcomeKind.Confirmed || KillRate.SpellOf(e.Summary) is not { } id || !_spells.TryGetValue(id, out var info) || info.School != MagicSchool.WarMagic
                || !WarSpellData.TryGet(id, out var row) || KillRate.TargetOfCast(e.Summary) is not (> 0 and var target) || state.Self.Position is not { } here)
            {
                continue;
            }

            var q = state.Self.Qualities;
            var initPlusRanks = q.TryGetSkill(MageTemplate.WarMagic, out var skill) ? skill.Init + skill.Ranks : 0u;
            GearCasts.TryCurrentSkill(q, MageTemplate.WarMagic, out var war, out _);
            var option = FightScenario.WarOptionOf(info, info.Name, row, initPlusRanks);
            var from = here.ToGlobal();
            var name = state.Objects.TryGet(target, out var o) ? o.Name : null;
            var reach = option.Row.Kind == WarKind.Ring ? option.ReachMetres : o is not null && session.Live.At(o) is { } p ? p.ToGlobal().DistanceTo(from) : option.ReachMetres;
            _flight.Enter(target, name, option, ProjectilesInFlight.DefaultModel.MeanHit(option, war, CasterWar.DamageRatingOf(state)), from, reach, e.CompletedAt, e.QueuedAt);
        }

        _flightActionsSeen = actions.Total;
        var lines = (int)Math.Min(chat.Count, chat.Total - _flightChatSeen);
        for (var i = chat.Count - lines; i < chat.Count; i++)
        {
            var line = chat[i];
            if (line.Kind != ChatKind.System || line.ChatType != FightTally.MagicChatType)
            {
                continue;
            }

            if (line.Text.EndsWith(ResistTail, StringComparison.Ordinal) && line.Text.Length > ResistTail.Length)
            {
                var victim = line.Text[..^ResistTail.Length];
                if (!DrainOwns(victim) && _flight.OldestUnanswered(g => Named(state, g, victim), ProjectilesInFlight.DefaultModel) is { } answered)
                {
                    answered.NoteHit(answered.Target);
                }

                continue;
            }

            if (FightTally.Classify(line.Text, out _, out _) == MagicLineKind.DamageDealt && KillRate.TargetOf(line.Text) is { } hit)
            {
                _flight.NoteHit(FlightTargetNamed(state, hit), hit, line.Text, line.Time, ProjectilesInFlight.DefaultModel);
            }
        }

        _flightChatSeen = chat.Total;
    }

    private static bool Named(GameState state, uint guid, string name) => state.Objects.TryGet(guid, out var o) && string.Equals(o.Name, name, StringComparison.Ordinal);

    /// <summary>The target of a cast in flight named <paramref name="name"/> (the oldest), or 0: a line names no guid.</summary>
    private uint FlightTargetNamed(GameState state, string name)
    {
        var (guid, until) = (0u, double.PositiveInfinity);
        foreach (var cast in _flight.Casts)
        {
            if (cast.Active && cast.Until < until && Named(state, cast.Target, name))
            {
                (guid, until) = (cast.Target, cast.Until);
            }
        }

        return guid;
    }

    /// <summary>
    /// M6 14 the losing race, the killing blow (live ladder45 2026-11-16 23:07:24 to 23:07:43 UTC: four Shock Wave VI casts each killed a Zefir outright, so no damage line came, her bolts read "not measured" and the kill side was dropped):
    /// each killer notice since the last read (GameEvent 0x01AD, <see cref="HostileWatch.KillNotice"/>: ACE's death message to the killer, which names the victim) is tied to her latest cast before it when that was War Magic
    /// (<see cref="KillRate.TryKillingBolt"/>) and the notice names that cast's target, still in the object table. Its health before the blow is the one picture of it (<see cref="KnownTargetHealth"/>): the fight-back's target (this frame's
    /// or the last frame's: the journey may have moved on to the next), or the guard's own tracking of it when this bolt was her only cast at it in the window (nothing of hers was taken off it before), or when the picture holds its
    /// health and was hearing from her first cast at it in the window (<see cref="KillRate.FirstCastAt"/>: the picture took her earlier lines off it). Otherwise the blow is not counted (a lower bound only), and the line says so.
    /// Counted, it is a landed bolt of that health (<see cref="KillRate.NoteKill"/>). Counted or not, the creature is dead for the incoming from its death line (<see cref="HostileWatch.NoteKilled"/>). Allocates only for a notice.
    /// </summary>
    private void ReadKills(IGameSessionView session, double clock)
    {
        if (_killsSeen < 0)
        {
            _killsSeen = _watch.KillNotices;
            return;
        }

        var state = session.State;
        for (; _killsSeen < _watch.KillNotices; _killsSeen++)
        {
            if (!_watch.KillNotice(_killsSeen, out var at, out var text))
            {
                continue;
            }

            if (Swings(session))
            {
                _log.Info(AutopilotScenario.LogCategory, $"guard: {StateWord}: killing blow \"{text}\": the server tells no damage of it, so it measures nothing");
                continue;
            }

            if (!_kills.TryKillingBolt(at, out var spell, out var target) || target == 0)
            {
                _log.Info(AutopilotScenario.LogCategory, string.Create(CultureInfo.InvariantCulture, $"guard: {StateWord}: killing blow \"{text}\": not counted as a bolt: her latest cast before it was not a War Magic cast at a target (M6 14 the losing race, the kill side)"));
                continue;
            }

            var spellName = _spells.TryGetValue(spell, out var info) ? info.Name : spell.ToString(CultureInfo.InvariantCulture);
            if (!state.Objects.TryGet(target, out var o) || o.Name is not { Length: > 0 } name || !text.Contains(name, StringComparison.Ordinal))
            {
                _log.Info(AutopilotScenario.LogCategory, string.Create(CultureInfo.InvariantCulture, $"guard: {StateWord}: killing blow \"{text}\": not counted as a bolt: her {spellName}'s target 0x{target:X8} is not the creature it names (M6 14 the losing race, the kill side)"));
                continue;
            }

            var walk = WalkTarget?.Invoke() is { } w && w.Guid == target ? w : _lastWalk is { } l && l.Guid == target ? l : null;
            var casts = _kills.CastsAt(at, target);
            var known = walk ?? Track(o, Listed(o.Weenie.WeenieClassId), state);
            HealthRead read = default;
            var before = known is null ? 0u : HealthOf(session, known, clock, out read); // M6 16 Q5: the one picture (its health just before its death)
            if (walk is null && known is not null && casts > 1 && !(read.Known && PictureOf(session).HearingSince <= _kills.FirstCastAt(at, target)))
            {
                known = null; // the model's read counts none of her earlier lines on a creature the guard tracks itself
            }

            if (known is null)
            {
                _watch.NoteKilled(target);
                _log.Info(AutopilotScenario.LogCategory, string.Create(CultureInfo.InvariantCulture, $"guard: {StateWord}: killing blow \"{text}\" by her {spellName} at '{name}' 0x{target:X8}: not counted as a bolt: its health before the blow is not known ({casts} cast(s) of hers at it in the last {KillRate.WindowSeconds:0} s, it is not the fight-back's target and the one picture {(read.Known ? "began hearing after her first cast at it" : "holds no health for it")}); it is dead for the incoming from this line (M6 14 the losing race, the kill side)"));
                continue;
            }

            _kills.NoteKill(at, before, name, known.MaxHealth);
            _watch.NoteKilled(target);
            _log.Info(AutopilotScenario.LogCategory, string.Create(CultureInfo.InvariantCulture, $"guard: {StateWord}: killing blow \"{text}\" by her {spellName} at '{name}' 0x{target:X8}: counted as a landed bolt of at least {before} ({PictureHealth.Words(known, before, in read, state)}); it is dead for the incoming from this line (M6 14 the losing race, the kill side)"));
        }
    }

    private string StateWord => _state.Length == 0 ? "sample" : _state;

    private bool DrainOwns(string kind) => _drain.Cast is { IsRunning: true } && !_drain.IsHeal && string.Equals(kind, _drainName, StringComparison.Ordinal);

    /// <summary>
    /// M6 14 the losing race, the kill side: the attackers on her (living creatures heard attacking her within <see cref="HostileWatch.AttackQuietSeconds"/>, the fight-back's target among them, standing within
    /// <see cref="HostileReach.DefaultMetres"/> of her where the screen draws them), their known remaining health together (<see cref="KnownTargetHealth"/>, the same picture the drain pick reads) and the seconds her bolts need to kill them
    /// one after another: each one's health over her damage a second on its kind (<see cref="KillRate.TryAgainst"/>: her mean landed bolt, the chance it lands, ACE's resist roll of her buffed War Magic against its Magic Defense from the
    /// world database with her measured resists on the kind taking over, over her mean cast). <paramref name="unknown"/> names why the kill side cannot be counted on (a health known nowhere, her bolts not measured).
    /// </summary>
    private int AttackersOnHer(IGameSessionView session, double clock, out double remaining, out double killSeconds, out string? unknown, out string detail)
    {
        (remaining, killSeconds, unknown, detail) = (0, 0, null, string.Empty);
        (_eachCount, _onHim) = (0, default);
        _counted.Clear();
        var state = session.State;
        if (state.Self.Position is not { } at)
        {
            return 0;
        }

        var war = GearCasts.TryCurrentSkill(state.Self.Qualities, MageTemplate.WarMagic, out var current, out _) ? current : 0u;
        var self = at.ToGlobal();
        var live = session.Live;
        var heard = AttackingNow(session, clock);
        var walk = WalkTarget?.Invoke();
        var count = 0;
        _detail.Clear();
        foreach (var o in state.Objects.All)
        {
            if ((o.ItemType & CreatureItemType) == 0 || o.Health is <= 0f || o.Motion is { Forward: WorldObjectTable.DeadMotionLowWord } || _watch.IsKilled(o.Guid)
                || ((o.Name is not { } n || !heard.Contains(n)) && (walk is null || walk.Guid != o.Guid)) || live.At(o) is not { } p || p.ToGlobal().DistanceTo(self) > HostileReach.DefaultMetres)
            {
                continue;
            }

            if ((walk is null || walk.Guid != o.Guid) && o.Name is { } capped && _kindCaps.TryGetValue(capped, out var cap) && NearerOfKind(session, o, capped, self, p.ToGlobal().DistanceTo(self)) >= cap)
            {
                continue; // past the nearest of its kind that its attacks show on her (IncomingNow): one standing in reach that is not attacking
            }

            count++;
            _counted.Add(o.Guid);
            if (Swings(session) && CreatureFacts.All.Find(o.Weenie.WeenieClassId) is { } fact)
            {
                _onHim = _onHim.Plus(CostOf(_line.DerivedOn(state, o.Weenie.WeenieClassId, o.Name ?? "creature", fact, clock)));
            }

            var listed = Listed(o.Weenie.WeenieClassId);
            var known = walk is not null && walk.Guid == o.Guid ? walk : Track(o, listed, state);
            if (known is null)
            {
                unknown ??= $"'{o.Name}' 0x{o.Guid:X8}'s maximum health is known nowhere";
                continue;
            }

            var health = HealthOf(session, known, clock, out _); // M6 16 Q5: the one picture
            remaining += health;
            var defence = (uint)Math.Max(0, known.MagicDefence);
            var chance = LandsOn(session, o.Weenie.WeenieClassId, war, defence);
            if (!AgainstKind(session, clock, o.Weenie.WeenieClassId, known.Name, chance, out var dps, out var derived))
            {
                // M6 the race against the kills (docs/session.md section 140): her bolts not measured yet and none castable is no kill she can count on
                unknown ??= _kills.Unmeasured(clock) + (Swings(session) ? "; no swing of his is derived on it" : "; no bolt line of her book is derived on it");
                continue;
            }

            var seconds = dps > 0 ? health / dps : double.PositiveInfinity;
            killSeconds += seconds;
            _onHim = _onHim.Plus(KillCost(session, o.Weenie.WeenieClassId, seconds));
            AddEach(new RaceAttacker(o.Guid, known.Name, health, _flight.DamageOn(o.Guid, p.ToGlobal(), clock, ProjectilesInFlight.DefaultModel), dps * BoltSecondsNow(session, out _),
                o.Name is { } kind && _kindRates.TryGetValue(kind, out var share) ? share.Rate / share.OnHer : 0));
            var (landed, resisted) = _kills.Of(known.Name);
            _detail.Append(_detail.Length == 0 ? string.Empty : ", ").Append(string.Create(CultureInfo.InvariantCulture, $"'{known.Name}' 0x{o.Guid:X8} {health} left, {SideWords(session)} land {_kills.LandShare(known.Name, chance):0.##} ({RollWords(session, chance, war, defence)}, {landed} landed and {resisted} resisted measured{derived}): {(dps > 0 ? (health / dps).ToString("0.0", CultureInfo.InvariantCulture) + " s" : "never")}"));
        }

        detail = _detail.ToString();
        return count;
    }

    private void AddEach(in RaceAttacker one)
    {
        if (_eachCount == _each.Length)
        {
            Array.Resize(ref _each, _each.Length * 2);
        }

        _each[_eachCount++] = one;
    }

    private const int NotRead = -3;

    private bool HasDrainSource(IGameSessionView session) =>
        KnownFullest(session, session.Clock.Now, out _, out _, out _, out _, out _) != 0;

    private void FillSpells(IGameSessionView session) =>
        _drain.Fill(session.State.Self.Qualities, session.State.Self.Spellbook,
            LevelFloor.HeldForAccount(session.State, MagicSchool.LifeMagic, _accountName), _castChance, _payable, _accountName);

    /// <summary>The heal pick now (no cast): <see cref="HealPick.HealSelf"/>, a drain's index, <see cref="HealPick.Nothing"/>, or <see cref="NotRead"/>; its candidates and rates are kept for the caller.</summary>
    private int Assess(IGameSessionView session, double clock, uint health, uint max, bool prepared = false)
    {
        var self = session.State.Self;
        var q = self.Qualities;
        if (!q.TryGetVitalLevels(MageTemplate.MaxMana, out var mana, out _) || !q.TryGetSkill(MageTemplate.LifeMagic, out var lifeSkill))
        {
            return NotRead;
        }

        if (!prepared)
        {
            FillSpells(session);
        }

        var initPlusRanks = lifeSkill.Init + lifeSkill.Ranks;
        var life = GearCasts.TryCurrentSkill(q, MageTemplate.LifeMagic, out var current, out _) ? current : initPlusRanks;
        var target = KnownFullest(session, clock, out var targetHealth, out var defence, out var distance, out var name, out var resist);
        var situation = new DrainSituation(health, max, mana, life, initPlusRanks, targetHealth, defence, distance, resist);
        var read = _watch.Read(clock);
        var manaComes = VitalsMeans.FindManaPotions(session.State, _potionScratch, out _, out _);
        var (choice, count, healSelf, canSelf, selfRate, best, bestRate, _) = _healing.Choose(_drain, _heals,
            in situation, target, name, in read, manaComes, _log, AutopilotScenario.LogCategory);

        // Retreat estimates sustained healing against a full bar of missing health, using the same eligible levels.
        for (var i = 0; i < count; i++)
        {
            _raceCandidates[i] = FightHealPick.DrainCandidate(in _drain.Levels[_healing.LevelIndex[i]],
                situation with { Health = 0 }, target, _heals, out _);
        }

        FightHealPick.SelfCandidate(_drain, _heals, double.NaN, max, mana, life, out _raceSelf);
        (_aMana, _aTarget, _aTargetHealth, _aDistance, _aName, _aCount, _aCanSelf) = (mana, target, targetHealth, distance, name, count, canSelf);
        (_aSelf, _aSelfRate, _aBest, _aBestRate) = (healSelf, selfRate, best, bestRate);

        // The retreat rule's heal read (AssessHeal) keeps its own measure of the chosen heal, the fight's score (HealPick.PerSecond: the mana's time and the damage credit in it), as before this pick changed.
        _aChosenScore = choice == HealPick.HealSelf ? HealPick.PerSecond(in healSelf, FightRates.SeedSecondsPerMana, _damageWeight) : choice >= 0 ? HealPick.PerSecond(in _healing.Candidates[choice], FightRates.SeedSecondsPerMana, _damageWeight) : 0;
        return choice;
    }

    /// <summary>One frame of the guard in <paramref name="state"/>. True while it holds the state (the caller does not step the state's station).</summary>
    /// <param name="session">The session.</param>
    /// <param name="clock">The session clock.</param>
    /// <param name="state">The state's token, for the log.</param>
    public bool Step(IGameSessionView session, double clock, string state)
    {
        _state = state;
        _wayOutSeconds = RecallWayOut.SecondsOf(session.State.Policy.Role);
        ReadChat(session.State.Chat); // M6 14 the losing race: the heals ACE gave and the takes of her drains, measured
        Sample(session, clock);
        if (_drain.Cast is { IsRunning: true } running)
        {
            var end = running.Step(clock);
            if (end == CastEnd.Running)
            {
                return true;
            }

            CastEnded(session, end, clock);
        }

        if (!_emergency.Enabled || !OwnHealthSpent.TryLevels(session, out var health, out var max) || health == 0 || max == 0)
        {
            return Release(null);
        }

        if (session.State.Self.Travel != SelfTravel.Present || session.State.Self.Position is null)
        {
            // M5 7 F30 (soak round 7: three Heal Self casts at the login were refused 0x001D, ACE's YoureTooBusy while the player is still in portal space): the guard casts nothing until the portal space is over and the player is placed.
            if (!_settleLogged)
            {
                _settleLogged = true;
                _log.Info(AutopilotScenario.LogCategory, $"guard: {state}: the login is still settling (travel {session.State.Self.Travel}, placed {(session.State.Self.Position is null ? "no" : "yes")}): no cast until the portal space is over and the player is placed");
            }

            return Release(null);
        }

        _settleLogged = false;

        if (clock < _fightOnUntil)
        {
            Holding = false; // M6 14 the losing race: she kills first: the fight goes on, and the race is read again in a second
            return false;
        }

        if (clock < _holdOffUntil)
        {
            // M6 14 the losing race: the leave by Lifestone Recall is under way: no heal starts before the recall is cast and ACE's delay has run (a heal here would take the lanes the recall needs)
            if (!_holdOffLogged)
            {
                _holdOffLogged = true;
                _log.Info(AutopilotScenario.LogCategory, string.Create(CultureInfo.InvariantCulture, $"guard: {state}: holds off {_holdOffUntil - clock:0.#} s more at health {health}/{max}: the losing race's leave is under way and no heal starts while Lifestone Recall is cast (M6 14 the losing race)"));
            }

            Holding = false;
            return false;
        }

        if (_holdOffLogged)
        {
            _holdOffLogged = false;
            if (RaceLost)
            {
                RaceLost = false; // nobody took the leave it asked for: the guard is back
                _log.Warn(AutopilotScenario.LogCategory, string.Create(CultureInfo.InvariantCulture, $"guard: {state}: the losing race's leave was not taken within {HoldOffNow:0.##} s (health {health}/{max}): the guard heals again"));
            }
        }

        var read = _watch.Read(clock);
        if (!session.State.Policy.Role.CastsInTheField)
        {
            return FieldHealStep(session, clock, health, max, in read);
        }

        if (_drinks.Pending && _drinks.Step(session, clock, health, max, in read))
        {
            return true;
        }

        var wanted = _emergency.Wanted(health, max, read.PerSecond, clock);
        if (!wanted && !_emergency.AsideNow(clock))
        {
            return Release(string.Create(CultureInfo.InvariantCulture, $"health {health}/{max} at the safe line"));
        }

        if (WaitsForAction(session, health, max))
        {
            return true;
        }

        Holding = true;
        FillSpells(session);
        if (_drinks.Step(session, clock, health, max, in read))
        {
            NothingPaid = false;
            return true;
        }

        if (!wanted)
        {
            return Release("emergency casts are set aside");
        }

        if (clock < _retryAt)
        {
            // M5 7 F24: a refused cast backs off, at most one attempt a second; the state's station stays held meanwhile, as for any heal. M6 14 the losing race (live 06:17:10.9 UTC: a resisted drain at 76, the next read at 50): the race is
            // read at once, not after the wait: the resist that made it lost is the reason to leave now
            return !RaceDuringWait(session, clock, health, max);
        }

        return Pick(session, clock, health, max);
    }

    /// <summary>True while an action of the state is still in flight: it ends first, and the heal waits for it (the busy rules).</summary>
    private bool WaitsForAction(IGameSessionView session, uint health, uint max)
    {
        if (session.Actions is ActionApi api && (api.QueuedCount > 0 || api.InFlightCount > 0))
        {
            if (!_waitLogged)
            {
                _waitLogged = true;
                _log.Info(AutopilotScenario.LogCategory, string.Create(CultureInfo.InvariantCulture, $"guard: {_state}: health {health}/{max} under the line {_emergency.LineHealth:0}: the state's action in flight ends first (the busy rules), then the heal pick"));
            }

            Holding = true;
            return true;
        }

        _waitLogged = false;
        return false;
    }

    private bool Pick(IGameSessionView session, double clock, uint health, uint max)
    {
        // M6 0 F8 (the first climb probe: Winnie's Training Wand sat in the pack, the hands held nothing, and the guard asked for the magic mode every second for 90 s until the known-state watchdog fired; the audit's wield-caster step never ran
        // because the guard held the state): check, no caster in the hands (and no unreadable weapon). Act, none: a cast cannot start, and the mode change is refused by name (NoCasterHeld). The state goes on, and its caster step
        // (the audit's wield-caster fix, the recovery table's) wields one; the next frame checks again. With no caster in the packs either there is nothing to wield: the guard asks as before and the refusal (NoCasterHeld) goes to the recovery table.
        if (CombatModeGuard.Read(session.State) is { Caster: null, Unknown: 0 } && PackHoldsCaster(session.State))
        {
            if (!_noCasterLogged)
            {
                _noCasterLogged = true;
                _log.Warn(AutopilotScenario.LogCategory, $"guard: {_state}: health {health}/{max} under the line {_emergency.LineHealth:0}, but the hands hold no caster (the packs hold one), so no Heal Self can be cast (the magic mode is refused): the state goes on and its caster step wields one first (M6 0 F8)");
            }

            Holding = false;
            return false;
        }

        _noCasterLogged = false;
        var choice = Assess(session, clock, health, max, prepared: true);
        if (choice == NotRead)
        {
            return Release("no mana or Life Magic read");
        }

        var (rate, seconds) = _healing.Selected;
        if (FinishAvailable?.Invoke(_watch.Read(clock), rate, seconds) == true)
        {
            NothingPaid = false;
            return Release("a finishing bolt stops the only attacker");
        }

        var q = session.State.Self.Qualities;
        var (mana, target, targetHealth, distance, name, count) = (_aMana, _aTarget, _aTargetHealth, _aDistance, _aName, _aCount);
        var (healSelf, selfRate, best, bestRate) = (_aSelf, _aSelfRate, _aBest, _aBestRate);
        if (choice == HealPick.Nothing)
        {
            if (!_nothingLogged)
            {
                _nothingLogged = true;
                _log.Warn(AutopilotScenario.LogCategory, string.Create(CultureInfo.InvariantCulture, $"guard: {_state}: health {health}/{max} under the line {_emergency.LineHealth:0}, but no Heal Self and no drain is paid for (mana {mana}): the retreat rule is asked (M6 6 F2, f23-guard-nothing-paid's answer: on the ground the retreat takes it home; elsewhere the state goes on)"));
            }

            NothingPaid = true;
            Holding = false;
            return false;
        }

        _nothingLogged = false;
        NothingPaid = false;
        if (RaceHandedOver(clock, health, max, RaceInput(session, clock, health, choice)))
        {
            return false; // M6 14 the losing race: the leave is asked, or she kills first and the fight goes on: the hold is released
        }

        // M6 14 tactics: the pick itself reads the measured landing share of each heal on the kind (the reason for the losing race's switch to "the heal that holds" here, live 06:17:07 UTC) and the health a
        // cast gives her a second now (HealPick.ChooseNow); the switch compared the race's sustained rates, which charge each cast its ceiling mana at the seed rate, and would put the drain back over Heal Self on the mana's time alone.
        if (q.CombatMode != CombatModes.Magic)
        {
            // M5 7 F24 (the corpse trip: the caster refused "not in the magic combat mode" dozens of times in one frame): the mode first, as the fight and the keeper do; the next frame casts once the change has landed.
            if (clock - _modeAskedAt >= RetrySeconds)
            {
                _modeAskedAt = clock;
                _log.Info(AutopilotScenario.LogCategory, $"guard: {_state}: entering the magic mode for {(choice == HealPick.HealSelf ? _drain.HealName : _drain.Levels[_healing.LevelIndex[choice]].Info.Name)} (the caster cannot cast outside it)");
                session.Actions.SetCombatMode(CombatMode.Magic, ActionSource.Automation);
            }

            return true;
        }

        var line = HealPick.Line(choice, in healSelf, selfRate, _healing.Candidates.AsSpan(0, count), best, bestRate);
        _castAt = clock;
        Casts++;
        if (choice == HealPick.HealSelf)
        {
            var source = target == 0 ? ", no target of known health in reach" :
                best < 0 && _healing.DrainBelowMinimum ? ", " + _healing.DrainReason() : string.Empty;
            _log.Info(AutopilotScenario.LogCategory, string.Create(CultureInfo.InvariantCulture, $"guard: {_state}: {line}; {_drain.HealName} at health {health}/{max} (line {_emergency.LineHealth:0}), mana {mana}{source}"));
            _drainTarget = 0;
            _drain.StartHeal(session, clock);
            return true;
        }

        var level = _drain.Levels[_healing.LevelIndex[choice]];
        _log.Info(AutopilotScenario.LogCategory, string.Create(CultureInfo.InvariantCulture, $"guard: {_state}: {line}; {level.Info.Name} on {name} 0x{target:X8} at health {health}/{max} (line {_emergency.LineHealth:0}, target health {targetHealth}, {distance:0.#} m)"));
        (_drainTarget, _drainSpell, _drainName, _drainRow, _drainFormula) = (target, level.Info.Name, name, level.Row, _healing.Formulas[choice]); // M6 14 the losing race: its gain line is measured against this cast
        _drain.Start(session, _healing.LevelIndex[choice], target, clock, attack: true);
        return true;
    }

    /// <summary>
    /// M6 14 the losing race: the race at this pick (<see cref="LosingRace"/>, both sides), said with its numbers whenever an attack is measured (each new verdict, and a repeat at most every <see cref="RaceLogSeconds"/>). Winning (her
    /// health rises or holds) or holding (the heal holds the incoming of the living attackers): the heal goes. Losing but she kills what is on her first (<see cref="LosingRaceAnswer.FightsOn"/>): the hold is released for
    /// <see cref="FightOnSeconds"/>, so the fight-back's bolts go on, and true. M6 the race against the kills (docs/session.md section 140): losing, but she outlasts the kills at the net loss (<see cref="LosingRaceAnswer.Held"/>): no
    /// leave; the bolts go on as above while the next bolt fits (<see cref="LosingRaceAnswer.BoltFits"/>), else the heal goes first. Lost, with a leave open (<see cref="LeaveRoad"/>): the hold is released,
    /// <see cref="RaceLost"/> is up for the autopilot, no heal starts for <see cref="HoldOffSeconds"/>, and true. Lost with no leave open: said once for each reason, and the heal goes (it slows the loss).
    /// </summary>
    private bool RaceHandedOver(double clock, uint health, uint max, LosingRaceInput input)
    {
        var answer = Decide(in input, clock);
        if (!(input.IncomingAllPerSecond > 0))
        {
            _raceLogged = string.Empty;
            return false; // no attack measured: nothing to race
        }

        var words = LosingRace.Words(in input, in answer);
        var verdict = LosingRace.Verdict(in answer);
        if (!answer.Lost && (!string.Equals(verdict, _raceVerdictLogged, StringComparison.Ordinal) || clock - _raceLoggedAt >= RaceLogSeconds))
        {
            (_raceVerdictLogged, _raceLoggedAt) = (verdict, clock);
            var then = answer.FightsOn
                ? answer.KillsFirst ? $"she kills first: the hold is released for {FightOnSeconds:0.#} s and the fight-back's bolts go on" : answer.NotYet ? $"not judged yet at this health and the next bolt fits: she stays and fights, the hold released for {FightOnSeconds:0.#} s" : $"the race is held, she outlasts the kills and the next bolt fits: the hold is released for {FightOnSeconds:0.#} s and the fight-back's bolts go on (M5 D88); no leave"
                : answer.AwaitingBolt ? "her hands are still busy, reassess before recall"
                : answer.NotYet && answer.Held ? "not judged yet at this health: she stays and fights, the heal first"
                : answer.Held ? "the race is held, she outlasts the kills: the heal goes first, and the bolts after it (M5 D88); no leave"
                : answer.NoWayOut ? "the way out takes more health than is left: no leave, the fight goes on"
                : !input.HealPaid ? "the state goes on"
                : answer.Losing ? "one more heal still leaves the way out paid, so it goes" : "the heal goes";
            _log.Info(AutopilotScenario.LogCategory, string.Create(CultureInfo.InvariantCulture, $"guard: {_state}: race at health {health}/{max}: {words}: {then} (M6 14 the losing race)"));
        }

        if (answer.FightsOn)
        {
            (_fightOnUntil, Holding) = (clock + FightOnSeconds, false);
            return true;
        }

        if (!answer.Lost)
        {
            _raceLogged = string.Empty;
            return false;
        }

        var (open, road) = LeaveRoad?.Invoke() ?? (false, "no leave is wired for this run");
        if (!open)
        {
            if (!string.Equals(_raceLogged, road, StringComparison.Ordinal))
            {
                _raceLogged = road;
                _log.Warn(AutopilotScenario.LogCategory, string.Create(CultureInfo.InvariantCulture, $"guard: {_state}: the race is lost at health {health}/{max}: {words}; but no leave from here ({road}): {(input.HealPaid ? "she heals on, which only slows the loss" : "the state goes on")} (M6 14 the losing race)"));
            }

            return false;
        }

        _raceLogged = string.Empty;
        (RaceLost, RaceWhy, Holding) = (true, words, false);
        _holdOffUntil = HoldOffEnd(clock);
        _holdOffLogged = true;
        _log.Warn(AutopilotScenario.LogCategory, string.Create(CultureInfo.InvariantCulture, $"guard: {_state}: the race is lost at health {health}/{max}: {words}: the hold is released and the leave is asked: {road}; no heal starts for {_holdOffUntil - clock:0.##} s (M6 14 the losing race)"));
        return true;
    }

    /// <summary>
    /// M6 14 the losing race: the chat lines since the last read: ACE's Heal Self lines ("You cast Heal Self VI and restore 98 points of your Health.") measure Heal Self; the gain line of the guard's own drain in flight ("You gain 60
    /// points of health due to casting Drain Health Other I on Assailer") measures the drain's ratio to the formula it was cast on and its take from the target, the gain over 1 minus the spell's LossPercent cut to its TransferCap
    /// (ACE <c>HandleCastSpell_Transfer</c>, <c>WorldObject_Magic.cs:721-747</c> @95ef426d), which the target's health is told (<see cref="KnownTargetHealth.NoteTake"/>). The lines before the guard's first read are not its. Allocates only
    /// for a line it measures.
    /// </summary>
    private void ReadChat(ChatLog chat)
    {
        if (_chatScanned < 0)
        {
            _chatScanned = chat.Total;
            return;
        }

        var fresh = (int)Math.Min(chat.Count, chat.Total - _chatScanned);
        _chatScanned = chat.Total;
        for (var i = chat.Count - fresh; i < chat.Count; i++)
        {
            var line = chat[i];
            if (line.Kind != ChatKind.System || line.ChatType != FightTally.MagicChatType || !line.Text.StartsWith("You ", StringComparison.Ordinal))
            {
                continue;
            }

            if (MeasuredHeals.TryParseSelfHeal(line.Text, out var restored, out var healName))
            {
                _heals.Note(healName, null, restored);
                continue;
            }

            if (_drainTarget == 0 || !MeasuredHeals.TryParseDrain(line.Text, out var gain, out var spell, out var on) || !string.Equals(spell, _drainSpell, StringComparison.Ordinal) || !string.Equals(on, _drainName, StringComparison.Ordinal))
            {
                continue;
            }

            var take = DrainTake(gain, in _drainRow);
            _heals.Note(spell, on, gain);
            if (_drainFormula > 0)
            {
                _heals.NoteRatio(spell, gain, _drainFormula);
            }

            var known = _known.TryGetValue(_drainTarget, out var k) ? k : null;
            known?.NoteTake(take);
            HealthPictureTook(_drainTarget, take); // M6 16 E2d, Q5: the one picture is told the drain's take
            _log.Info(AutopilotScenario.LogCategory, string.Create(CultureInfo.InvariantCulture, $"guard: {_state}: measured: {spell} on {on} 0x{_drainTarget:X8} gave {gain} (the formula said {_drainFormula:0.#}): it took {take:0.#} from it (the gain over 1 - its loss {_drainRow.LossPercent:0.##}, cut to its cap {_drainRow.TransferCap}){(known is null ? string.Empty : string.Create(CultureInfo.InvariantCulture, $"; it is told {known.Dealt:0} dealt"))} (M6 14 the losing race)"));
            _drainTarget = 0; // one gain line a cast
        }
    }

    /// <summary>What a drain took from its target for a gain of <paramref name="gain"/>: ACE's destination change is the source change times 1 minus the loss, both cut to the cap, so the source change is the gain over 1 minus the loss.</summary>
    /// <param name="gain">Her gain.</param>
    /// <param name="row">The drain's transfer row.</param>
    internal static double DrainTake(double gain, in TransferRow row)
    {
        var take = gain / Math.Max(0.25, 1.0 - row.LossPercent);
        return row.TransferCap > 0 ? Math.Min(take, row.TransferCap) : take;
    }

    /// <summary>The race during a retry's wait (no cast): true when it released the hold (the leave asked, or the fight goes on). Read once a wait.</summary>
    private bool RaceDuringWait(IGameSessionView session, double clock, uint health, uint max)
    {
        if (_raceReadInWait == _retryAt)
        {
            return false;
        }

        _raceReadInWait = _retryAt;
        var choice = Assess(session, clock, health, max);
        return choice != NotRead && choice != HealPick.Nothing && RaceHandedOver(clock, health, max, RaceInput(session, clock, health, choice));
    }

    private double _raceReadInWait = double.NaN;

    /// <summary>True when a pack holds a caster (a wand, a staff, an orb) the caster step can wield.</summary>
    private static bool PackHoldsCaster(GameState state)
    {
        foreach (var item in PackLayout.Items(state))
        {
            if ((item.ItemType & SelfEquipJudge.CasterType) != 0)
            {
                return true;
            }
        }

        return false;
    }

    private void CastEnded(IGameSessionView session, CastEnd end, double clock)
    {
        session.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxHealth, out var health, out var max);
        var cast = _drain.Cast!;
        var seconds = clock - _castAt;
        if (end.Succeeded())
        {
            Landed++;
        }
        else if (!_drain.IsHeal)
        {
            _drainTarget = 0;
        }

        if (EmergencyHealing.Ended(_emergency, _heals, _drain, _drainName, end, seconds, clock))
        {
            _asideUntil = clock + FightEmergency.AsideSeconds; // M6 6 F2: the retreat rule's aside=
        }
        if (end.Succeeded())
        {
            _refusalLogged = string.Empty;
            _log.Info(AutopilotScenario.LogCategory, string.Create(CultureInfo.InvariantCulture, $"guard: {_state}: {_drain.LastName} landed in {seconds:0.0} s; health {health}/{max}"));
            return;
        }

        if (end == CastEnd.Busy)
        {
            // M5 7 F30: ACE's YoureTooBusy (0x001D) past the cast rules' own busy waits is a wait, not a failure: the guard tries again after a second.
            _retryAt = clock + RetrySeconds;
            Busy++;
            _log.Info(AutopilotScenario.LogCategory, string.Create(CultureInfo.InvariantCulture, $"guard: {_state}: {_drain.LastName} met WeenieError 0x001D (YoureTooBusy) in {seconds:0.0} s: a wait, not a failure; the next try in {RetrySeconds:0.#} s; health {health}/{max}"));
            return;
        }

        _retryAt = clock + RetrySeconds; // M5 7 F24: a refused or failed cast is tried again after a second at the soonest, and logged once per reason
        var reason = end.Name() + ": " + (cast.Report.Why ?? "?");
        if (!string.Equals(reason, _refusalLogged, StringComparison.Ordinal))
        {
            _refusalLogged = reason;
            _log.Info(AutopilotScenario.LogCategory, string.Create(CultureInfo.InvariantCulture, $"guard: {_state}: {_drain.LastName} did not land ({reason}) in {seconds:0.0} s; health {health}/{max}; the next try in {RetrySeconds:0.#} s at the soonest"));
        }
    }

    private bool Release(string? why)
    {
        if (Holding && why is not null)
        {
            _log.Info(AutopilotScenario.LogCategory, $"guard: {_state}: {why}: the state goes on");
        }

        (Holding, _waitLogged, NothingPaid, RaceLost) = (false, false, false, false);
        return false;
    }

    /// <summary>
    /// Offer the ground's creatures, the current travel target and all recently heard attackers
    /// to the same emergency ranking used in a hunt. Resistance affects the resulting heal estimate.
    /// </summary>
    private uint KnownFullest(IGameSessionView session, double clock, out uint targetHealth, out uint defence, out float distance, out string name, out double resist)
    {
        (targetHealth, defence, distance, name, resist) = (0, 0, 0, string.Empty, 1.0);
        if (session.State.Self.Position is not { } at)
        {
            return 0;
        }

        var state = session.State;
        var walk = WalkTarget?.Invoke();
        Adopt(walk);
        Prune(state.Objects);
        var self = at.ToGlobal();
        var live = session.Live;
        var assume = state.Policy.ManaBySum;
        var heard = _watch.HeardWithin(clock, HostileWatch.AttackQuietSeconds);
        var best = 0u;
        var pick = FightEmergency.SourcePick();
        var range = EmergencyHealing.Reach(_drain, session);
        if (range <= 0)
        {
            return 0;
        }

        foreach (var o in state.Objects.All)
        {
            if ((o.ItemType & CreatureItemType) == 0 || o.Health is <= 0f || o.Motion is { Forward: WorldObjectTable.DeadMotionLowWord })
            {
                continue;
            }

            var wcid = o.Weenie.WeenieClassId;
            var listed = Listed(wcid);
            var isWalk = walk is not null && walk.Guid == o.Guid;
            if (listed is null && !isWalk && (o.Name is not { } n || !heard.Contains(n)))
            {
                continue;
            }

            if (live.At(o) is not { } p || (float)p.ToGlobal().DistanceTo(self) is var d && d > range)
            {
                continue;
            }

            var kindResist = DrainResist.Of(wcid);
            if (kindResist <= 0 || (!isWalk && !assume && o.Health is null))
            {
                continue;
            }

            if ((isWalk ? walk : Track(o, listed, state)) is not { } known)
            {
                continue;
            }

            var health = HealthOf(session, known, clock, out _); // M6 16 Q5: the one picture
            var fraction = (float)health / known.MaxHealth;
            if (!pick.Beats(o.Guid, fraction, d)
                || session.Actions.Shots?.ReachWorld(session)?.Clear(in at, in p, wcid) == false)
            {
                continue;
            }

            pick.Take(-1, o.Guid, fraction, d);
            (best, targetHealth, distance, name, defence, resist) = (o.Guid, health, d, o.Name ?? "creature", (uint)Math.Max(0, known.MagicDefence), kindResist);
        }

        return best;
    }

    /// <summary>The ground's target of weenie class <paramref name="wcid"/> (<see cref="FightTargets.Of"/>), or null.</summary>
    private GroundTarget? Listed(uint wcid)
    {
        foreach (var t in _targets ??= FightTargets.Of(_ground))
        {
            if (t.Wcid == wcid)
            {
                return t;
            }
        }

        return null;
    }

    /// <summary>
    /// The fight-back's published target joins the guard's picture of the creatures (<see cref="_known"/>): a tracking the guard held for the same creature carries into it (<see cref="KnownTargetHealth.CarryFrom"/>), and every other tracking
    /// stops counting the lines that name its kind (they are the new target's).
    /// </summary>
    private void Adopt(KnownTargetHealth? walk)
    {
        if (walk is not null && (!_known.TryGetValue(walk.Guid, out var had) || !ReferenceEquals(had, walk)))
        {
            if (had is not null)
            {
                walk.CarryFrom(had);
            }

            _known[walk.Guid] = walk;
        }

        foreach (var k in _known.Values)
        {
            if (k.CountsLines && !ReferenceEquals(k, walk))
            {
                k.CountsLines = false;
            }
        }
    }

    /// <summary>The guard's tracking of <paramref name="o"/> (made on first sight from its facts: the ground's target's, else the profiles' and the world database's table), or null when its maximum health is known nowhere (named once).</summary>
    private KnownTargetHealth? Track(WorldObject o, GroundTarget? listed, GameState state)
    {
        if (_known.TryGetValue(o.Guid, out var known))
        {
            return known;
        }

        var wcid = o.Weenie.WeenieClassId;
        int max;
        string source;
        if (listed is { MaxHealth: > 0 })
        {
            (max, source) = (listed.MaxHealth, "the ground's target max_health");
        }
        else if (CreatureFacts.All.MaxHealthOf(wcid, out source) is { } facts)
        {
            max = facts;
        }
        else
        {
            if (_unknownNoted.Add(wcid))
            {
                _log.Warn(AutopilotScenario.LogCategory, $"guard: {_state}: '{o.Name}' 0x{o.Guid:X8} (weenie {wcid}) is offered no drain: its maximum health is known nowhere ({source})");
            }

            return null;
        }

        var defence = listed is { MagicDefence: > 0 } ? listed.MagicDefence : Bestiary.Find(wcid)?.Defence.MagicDefence ?? 0; // M6 16 E1b: a row that gives no magic_defence (the den's avoided kinds) is read on in the bestiary, as the fight's read does (FightScenario.TargetStatsOf)
        known = new KnownTargetHealth(o.Guid, wcid, o.Name ?? "creature", max, defence, string.Create(CultureInfo.InvariantCulture, $"weenie {wcid}, {source}, Magic Defense {defence}; the guard's tracking"), state.Chat.Total, BlowLog.Of(state)?.Total ?? 0) { CountsLines = false };
        _known[o.Guid] = known;
        return known;
    }

    /// <summary>Forgets the trackings of the creatures the object table no longer holds (allocation-free after the first prune).</summary>
    private void Prune(WorldObjectTable objects)
    {
        if (_known.Count == 0)
        {
            return;
        }

        _gone.Clear();
        foreach (var guid in _known.Keys)
        {
            if (!objects.TryGet(guid, out _))
            {
                _gone.Add(guid);
            }
        }

        foreach (var guid in _gone)
        {
            _known.Remove(guid);
        }
    }
}
