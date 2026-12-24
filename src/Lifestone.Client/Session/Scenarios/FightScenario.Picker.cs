using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.World;
using Lifestone.Data.Magic;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>
/// At each decision the picker scores the available attacks and openers on the current
/// target. The fastest affordable choice wins. A destination never prescribes a spell.
/// </summary>
public sealed partial class FightScenario
{
    /// <summary>The Extras line of the stamina drain (the build learns it with the other extras).</summary>
    public const string StaminaDrainLine = "Drain Stamina Other";

    private static readonly CastRules StaminaDrainRules = CastRules.Utility(3);

    private FightPicker? _picker;
    private FightSnapshot _snap;
    private int _warChoice;
    private double _danceStartAt = double.NaN;
    private uint _danceStartMana;
    private double _refillStartAt = double.NaN;
    private double _refillSeconds;
    private double _healStartAt = double.NaN;
    private uint _healStartHealth;
    private uint _healStartMana;
    private CastAttempt? _staminaDrainCast;
    private CastChatProof? _staminaDrainProof;
    private uint[] _staminaDrainIds = [];
    private double _staminaDrainAsideUntil = double.NegativeInfinity;
    private string _staminaDrainNoted = string.Empty;
    private int _staminaDrains;
    private uint _staminaDrainGuid; // M5 7 F15 (7-F4): the target, the stamina before and the gain expected of the drain in flight (the measure's three inputs)
    private uint _staminaDrainBefore;
    private double _staminaDrainExpected;
    private double _staminaDrainLoss; // M6 sprint (docs/session.md section 190): the level's LossPercent, for what the drain took from its source (SourceLoss)
    private TargetStaminaSource _snapStaminaSource; // M6 sprint: where the snapshot's target stamina came from (StaminaOf)
    private bool _boostModNoted;
    private readonly Dictionary<uint, double> _staminaDrainYield = []; // the share of the expected gain the last drain on a target measured; under StaminaDrainMinYieldShare the target is set aside for this drain

    /// <summary>M5 7 F15 (7-F4): the share of its expected gain under which a measured Drain Stamina Other sets that target aside for the drain (Lifestone's own; ACE writes "You gain 0 points" for a target with no stamina left).</summary>
    public const double StaminaDrainMinYieldShare = 0.25;
    /// <summary>M6 1 f: the key of the measured seconds of a debuff cast at another (<see cref="MeasuredHeals.NoteSeconds"/>, fed by the opener's landed or resisted casts).</summary>
    internal const string DebuffCastKey = "debuff cast at another";

    private readonly Dictionary<uint, int> _wireMaxHealth = []; // M6 1 f: a creature class's maximum health from an appraisal answer (ACE's creature profile, CreatureProfile.cs:47-53 @95ef426d)
    private readonly Dictionary<uint, (uint Guid, IdentifyHandle Handle)> _maxHealthAsks = []; // M6 1 f: the appraisal asked for each class whose maximum health no ground row gives (one a class)
    private readonly HashSet<uint> _maxHealthUnknown = []; // M6 1 f: the classes whose appraisal answered without a health (named once each)
    private bool _debuffSeedNoted;
    private bool _debuffFootingNoted;
    private Spellbook? _knowsBook;
    private Func<uint, bool>? _knows;

    /// <summary>The picker (a test reads it).</summary>
    internal FightPicker Picker => _picker ??= NewPicker();

    /// <summary>M5 7 F16: one decide: line every decision. M6 1 f: the debuff rows I to VII from the SpellTable, the levels it lacks named once.</summary>
    private FightPicker NewPicker()
    {
        var rows = DebuffRows.FromSpellTable(_spells, out var missing);
        if (missing.Count > 0)
        {
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"pick: {missing.Count} debuff level(s) below VI are not in the SpellTable and are not scored (first: {missing[0]})"));
        }

        return new FightPicker(_log, LogCategory) { LogEveryDecision = true, Rows = rows };
    }

    /// <summary>The Drain Stamina Other casts of the stamina floor that landed.</summary>
    public int StaminaDrains => _staminaDrains;

    /// <summary>The verdict field <c>picks=&lt;spell:count,...&gt;</c> (report-only; <c>picks=none</c> before the first cast).</summary>
    public string PickField() => _picker?.Field() ?? "picks=none";

    /// <summary>
    /// The decision point of <c>Choose</c> (target picked, the bolt's mana order passed): the drain-health floor (D88, F7), then the picker. True when a move other than the bolt began (the phase is that move's); false leaves the bolt or F9's
    /// war option (<see cref="_warChoice"/>) to go.
    /// </summary>
    private bool PickerDecide(IGameSessionView session, double clock, in CellFrame here, uint guid)
    {
        _warChoice = 0;
        var picker = Picker;
        picker.Rates.NoteIncoming(clock, _tally.DamageTaken);
        picker.EmergencyLine = _emergency.Enabled ? _emergency.LineHealth : 0;
        if (_finishGuid != 0)
        {
            return false; // M6 7 Y: the emergency chose the bolt in hand: no drain floor, no debuff, no other war option comes before it
        }

        if (DrainPossible(session) && HealthWait(session, clock, guid))
        {
            return true; // M5 7 F20: a drain could be chosen and the target's health is not fresh: asked of the server first (at most 1 s)
        }

        if (PriorityDrain(session, clock, in here, guid))
        {
            return true;
        }

        if (_options.SpellId != 0 || !FillSnapshot(session, clock, in here, guid, attack: true))
        {
            return false; // Without a score there is no evidence the opener pays for itself.
        }

        // M6 1 f (f10-debuff-levels closed): the debuffs are scored at every level I to VII the SpellTable holds (DebuffRows), so a cap under VI no longer falls back to the opener unscored.
        var pick = ScoreAttack(clock);
        if (pick.Kind == FightMoveKind.Debuff)
        {
            if (TryBeginOpener(session, clock, guid, LineOf(pick.Debuff), ScoredVulnerability(pick)))
            {
                picker.Count(_openerSpell); // the level F8's rule casts (the plan cap's, the pack's)
                return true;
            }

            // M5 7 F15 (7-F6): the picker chose a debuff but the target's opener is settled (cast, resisted, skipped or under half health), so no debuff will be cast: decide again without the debuffs, and the war picks (the streak,
            // the arc, the ring) are weighed instead of the bolt falling out of the switch below.
            _snap.AllowedDebuffs = 0;
            pick = ScoreAttack(clock);
        }

        switch (pick.Kind)
        {
            case FightMoveKind.DrainHealth when StartDrainAttack(session, clock, guid, pick.Level, pick.WholeGive):
                picker.Count(pick.Spell);
                return true;

            case FightMoveKind.War:
                _warChoice = WarIndexOf(pick.Spell);
                _finisher = null;
                ReanchorRing(session, clock, in here); // M5 7 F28: the ring is aimed at the fullest tusker it will hit
                return false;

            default:
                return false;
        }
    }

    /// <summary>The chosen war spell or bolt, including a cheaper finishing level when it was selected.</summary>
    private (uint[] Levels, int Index) WarCastFor()
    {
        _warActive = false;
        if (_warChoice > 0 && _warPicks is { } picks && _warChoice < picks.Options.Count)
        {
            _warActive = true;
            if (picks.Options[_warChoice].Row.Kind == WarKind.Ring && _ringCasts is { } rings)
            {
                rings.Begin(_ringPredicted, _lastClock, _ringAnchorHealth); // M5 7 F22: the hits are counted from ACE's chat lines against this prediction
                _ringOpen = true;
            }

            if (picks.Options[_warChoice].Row.Kind == WarKind.Volley && _volleyCasts is { } volleys)
            {
                volleys.Begin(_volleyPredicted, _lastClock); // M5 7 F24
                _volleyOpen = true;
            }

            if (picks.Options[_warChoice].Row.Kind == WarKind.Streak)
            {
                _streakFinishers++;
                _log.Info(LogCategory, $"streak: a finisher cast (the target live health is under the finisher line, F24); {_streakFinishers} so far");
            }

            Picker.Count(picks.Options[_warChoice].Name);
            return (picks.Options[_warChoice].Levels, 0);
        }

        if (_finisher is { } shot)
        {
            _warActive = true;
            Picker.Count(shot.Name);
            return (shot.Levels, 0);
        }

        Picker.Count(_level >= 0 && _spells.TryGetValue(_levelIds[_level], out var bolt) ? bolt.Name : "bolt");
        return (_levelIds, _level);
    }

    private int WarIndexOf(string name)
    {
        if (_warPicks is { } picks)
        {
            for (var i = 1; i < picks.Options.Count; i++)
            {
                if (string.Equals(picks.Options[i].Name, name, StringComparison.Ordinal))
                {
                    return i;
                }
            }
        }

        return 0;
    }

    /// <summary>M6 3 a2: the ground profile's row for the target class, or null. Allocates nothing.</summary>
    private GroundTarget? GroundTargetOf(uint wcid)
    {
        if (_route is null)
        {
            return null;
        }

        var targets = _route.Ground.Targets;
        for (var i = 0; i < targets.Count; i++)
        {
            if (targets[i].Wcid == wcid)
            {
                return targets[i];
            }
        }

        return null;
    }

    /// <summary>Fills <see cref="_snap"/> from the live state. False when the mage's skills or the target are unknown. Allocation-free once F9's options are built.</summary>
    private bool FillSnapshot(IGameSessionView session, double clock, in CellFrame here, uint guid, bool attack = false, WalkTarget? walk = null)
    {
        var q = session.State.Self.Qualities;
        var objects = session.State.Objects;
        if (!objects.TryGet(guid, out var target) || StandsAt(session, target) is not { } at || !GearCasts.TryCurrentSkill(q, MageTemplate.WarMagic, out var war, out _) || (!GearCasts.TryCurrentSkill(q, MageTemplate.LifeMagic, out var life, out _) && walk is null))
        {
            return false;
        }

        ref var s = ref _snap;
        var creatureTrained = CombatAttack.ReadCaster(ref s, q, war, life, _manaConversion);
        var distance = walk?.Distance ?? at.ToGlobal().DistanceTo(here.ToGlobal());
        var (maxHealth, defence) = TargetStatsOf(target.Weenie.WeenieClassId);
        if (walk is { } observed)
        {
            maxHealth = observed.Health.Max;
            defence = observed.Defence;
        }
        else if (GroundTargetOf(target.Weenie.WeenieClassId) is not { MaxHealth: > 0 } && WireMaxHealth(session, guid, target.Weenie.WeenieClassId, target.Name ?? "creature") is var wire and > 0)
        {
            maxHealth = wire; // M6 1 f: an outdoor ground's creatures carry no health row; M6 16 E1b: the appraisal is still asked once a class (the server's own word), and the bestiary's health stands until it answers (TargetStatsOf)
        }
        var fraction = 1.0;
        if (walk is { Health: var read })
        {
            fraction = read.Health / read.Max;
            s.TargetHealthSource = read.Basis.ToString();
            s.TargetHealthAge = read.BaseAge;
            s.TargetHealthUnknown = read.Basis == Threat.HealthBasis.Full && !session.State.Policy.ManaBySum;
        }
        else
        {
            var known = ReadHealth(objects, guid, clock, out var f, out var healthSource, out var healthAge, Threat.HealthReader.FightPicker);
            if (known)
            {
                fraction = f;
            }

            (s.TargetHealthSource, s.TargetHealthAge, s.TargetHealthUnknown) = (known ? TargetHealthModel.Name(healthSource) : null, healthAge, !known);
        }

        var planAttack = attack && !_options.ArenaHere;
        s.Roll = null;
        s.BoltCleaving = 1;
        s.VulnerabilityLevels = null;
        s.BoltFlightSeconds = 0;
        (s.TargetGuid, s.TargetName, s.TargetHealthFraction, s.TargetMaxHealth, s.TargetMagicDefense, s.Distance, s.LineClear) = (guid, target.Name ?? "creature", fraction, maxHealth, defence, distance, true);
        s.DrainOffWhy = _live.DrainOff(guid, out var offWhy) ? offWhy : null;
        s.TargetHealthDrainResistance = DrainResistOf(target.Weenie.WeenieClassId, target.Name); // M6 14 drain resistance: the drains' and Harm Other's share (FightDebuffs), and no drain offered at 0
        s.TargetStamina = StaminaOf(session, guid, target.Weenie.WeenieClassId, target.Name, out _snapStaminaSource) ?? 0; // M6 sprint (f10-target-stamina closed, docs/session.md section 190): the one stamina read (its appraisal, else its kind's full stamina less her drains); only Drain Stamina Other reads it
        var cap = LevelCapFor(q);
        s.DebuffLevel = Math.Clamp(cap, 1, 7); // M6 1 f: the bolt's cap at this moment (slice a sets it from the ladder; the fight only reads it)
        s.AllowedDebuffs = _options.ArenaHere ? 0 : CastableDebuffs;
        var book = _options.ArenaHere ? null : session.State.Self.Spellbook;
        if (!ReferenceEquals(book, _knowsBook))
        {
            (_knowsBook, _knows) = (book, book is null ? null : book.Knows); // one delegate a book: the snapshot stays allocation-free
        }

        FillAttackTarget(ref s, target.Weenie.WeenieClassId, GroundTargetOf(target.Weenie.WeenieClassId),
            Picker.Rows, _knows, creatureTrained);
        CombatAttack.OfferDrains(ref s, Picker, q, clock, _drain, _drainFloors, _heals, _options.Mana, _manaReserve, _buffOptions.CastChance, _droppedSpells);
        if (planAttack && maxHealth > 0)
        {
            var pending = walk?.Incoming ?? InFlightDamageOn(guid, at.ToGlobal(), clock);
            s.TargetHealthFraction = Math.Max(0, s.TargetHealthFraction - pending / maxHealth);
        }

        // The bolt and F9's best war option.
        (s.BoltName, s.BoltMeanDamage, s.BoltCastSeconds, s.BoltBaseMana, s.BoltPower, s.BoltLevel) = (string.Empty, 0, 0, 0, 0, _level + 1);
        s.BoltElement = BoltElement.Unknown;
        (s.WarName, s.WarSeconds, s.WarBoltSeconds, s.WarMana, s.WarLevel) = (null, 0, 0, 0, 0);
        WarBuildOptions(q, book, war, session.State, clock);
        _ringPredicted = 0;
        _volleyPredicted = 0;
        _ringCasts?.Tick(clock);
        _volleyCasts?.Tick(clock);
        if (_warPicks is not { Options.Count: > 0 } picks)
        {
            // M6 1 f (f10-picker-data): no war option was built; the bolt's numbers come from the bolt the fight will cast (the SpellTable's mana and power, the projectile row's damage, the cast seconds the code holds).
            if (_level >= 0 && _level < _levelIds.Length && _spells.TryGetValue(_levelIds[_level], out var hand))
            {
                FightPicker.FillBolt(ref s, FallbackWarPicker, hand.Id, hand.Name, hand.BaseMana, hand.Power, war, distance, CasterWar.DamageRatingOf(session.State));
            }

            s.DebuffCastSeconds = DebuffCastSeconds(session, FallbackWarPicker.Settings, 0); // FillBolt holds the estimate
            CombatAttack.SeedHealRate(Picker, in s);
            return true;
        }

        s.RingFactor = _ringLineText is null ? 0 : picks.Picker.RingFactor.Factor;

        var settings = picks.Picker.Settings;
        var bolt = attack && _finisher is { } shot ? shot : picks.Options[0];
        var castSeconds = CastSeconds(session, bolt.Row.Id, bolt.EffectSeconds + settings.CastOverheadSeconds);
        if (planAttack && (_openerSettled.Contains(guid) || walk is { Opened: true }))
        {
            s.AllowedDebuffs = 0;
        }

        s.DebuffCastSeconds = DebuffCastSeconds(session, settings, bolt.Row.Id);
        var supply = new CombatAttack.Supply(session.State, _spells, _buffOptions.AccountName, _buffOptions.CastChance, _droppedSpells, FloorFor);
        var group = walk?.Group ?? _group;
        var count = picks.Options.Count > 1 ? walk?.Group.Count ?? WarGather(session, in here) : 0;
        var (rating, levels) = CombatAttack.ReadLivePricing(ref s, Picker, in supply, target.Weenie.WeenieClassId, bolt, planAttack);
        CombatAttack.PriceBolt(ref s, bolt, picks.Picker, castSeconds, rating, levels);
        var index = CombatAttack.PriceOptions(ref s, Picker, bolt, picks.Picker, picks.Options, group.Targets[..count], clock, rating);
        if (index > 0)
        {
            var o = picks.Options[index];
            _ringPredicted = o.Row.Kind == WarKind.Ring ? picks.Picker.PredictedHits(o, group.Targets[..count]) : 0;
            _volleyPredicted = o.Row.Kind == WarKind.Volley ? picks.Picker.PredictedHits(o, group.Targets[..count]) : 0;
        }

        return true;
    }

    private static readonly WarSpellPicker ForecastModel = new(new WarPickSettings());

    internal static FightPicker PriceForecast(ref FightSnapshot s, in ForecastAttack forecast, uint wcid, WarOption bolt,
        string element, CasterWar? caster, double damageRating, IReadOnlyList<WarOption> options, bool creatureTrained,
        FightPicker? picker = null, bool opens = true)
    {
        picker ??= new FightPicker(NullLogSink.Instance, "forecast") { Rows = forecast.Rows };
        PrepareForecast(ref s, in forecast, wcid, creatureTrained, opens);
        var rating = PriceForecastBolt(ref s, in forecast, wcid, bolt, element, caster, damageRating, picker);
        Span<WarTarget> targets = stackalloc WarTarget[1];
        CombatAttack.PriceOptions(ref s, picker, bolt, ForecastModel, options, targets, 0, rating);
        return picker;
    }

    private static void PrepareForecast(ref FightSnapshot s, in ForecastAttack forecast, uint wcid, bool creatureTrained, bool opens)
    {
        s.DebuffLevel = Math.Clamp(forecast.Cap, 1, Levels);
        s.AllowedDebuffs = opens ? CastableDebuffs : 0;
        FillAttackTarget(ref s, wcid, null, forecast.Rows, forecast.Knows, creatureTrained);
    }

    private static double PriceForecastBolt(ref FightSnapshot s, in ForecastAttack forecast, uint wcid, WarOption bolt,
        string element, CasterWar? caster, double damageRating, FightPicker picker)
    {
        s.BoltElement = element;
        s.BoltCleaving = caster?.Cleaving(element) ?? 1;
        var rating = ForecastAttack.Rating(caster, wcid, element, damageRating);
        var levels = s.AllowedDebuffs != 0 ? CombatAttack.VulnerabilityLevels(in s, picker, in forecast, forecast.LifeInitPlusRanks, forecast.Chance) : 0;
        var measured = double.IsFinite(forecast.BoltCycle) && forecast.BoltCycle > 0;
        var cast = measured ? forecast.BoltCycle : bolt.EffectSeconds + ForecastModel.Settings.CastOverheadSeconds;
        s.DebuffCastSeconds = DebuffCastOnBoltFooting(forecast.OpenerCycle, measured, ForecastModel.Settings);
        CombatAttack.PriceBolt(ref s, bolt, ForecastModel, cast, rating, levels);
        return rating;
    }

    private static void FillAttackTarget(ref FightSnapshot s, uint wcid, GroundTarget? ground, DebuffRows rows,
        Func<uint, bool>? knows, bool creatureTrained)
    {
        FightPicker.FillTargetStats(ref s, wcid, ground);
        FillDebuffBook(ref s, rows, knows, creatureTrained);
    }

    /// <summary>M6 1 f: the bolt's numbers when no war option was built (F9's estimates: the gesture, the overhead, the crit and the rating).</summary>
    internal readonly record struct WalkTarget(Threat.HealthRead Health, int Defence, double Distance,
        double Incoming, CombatGroup Group, bool Opened, uint LastOpener);

    // The route supplies its visible group and health observation. All skill, component, drain,
    // vulnerability, mana and timing calculations use the very same snapshot as a ground fight.
    internal FightPick? ScoreWalk(IGameSessionView session, uint guid, in WalkTarget target, out FightSnapshot snapshot, out WarOption? alternative)
    {
        snapshot = default;
        alternative = null;
        _openerSpellId = target.LastOpener;
        if (session.State.Self.Position is not { } here || !FillSnapshot(session, session.Clock.Now, in here, guid, attack: true, target))
        {
            return null;
        }

        var pick = ScoreAttack(session.Clock.Now);
        snapshot = _snap;
        if (pick.Kind == FightMoveKind.War && WarIndexOf(pick.Spell) is var index and > 0)
        {
            alternative = _warPicks!.Options[index];
        }

        return pick;
    }

    internal bool PriorityDrain(IGameSessionView session, double clock, in CellFrame here, uint guid)
    {
        if (!DrainDecide(session, clock, in here, guid))
        {
            return false;
        }

        NoteDrainStart(session, clock);
        Picker.Count(_drain.LastName);
        return true;
    }

    private FightPick ScoreAttack(double clock) =>
        CombatAttack.Choose(Picker, ref _snap, clock, _drain, _heals, double.NaN, _options.HealDamageWeight, _log, LogCategory);

    internal FightDrain AttackDrain => _drain;
    internal MeasuredHeals AttackHeals => _heals;

    private static readonly WarSpellPicker FallbackWarPicker = new(new WarPickSettings());

    private readonly HashSet<string> _pickNoted = new(StringComparer.Ordinal); // M6 1 f: the once-only warnings (a ground's opener line the profile does not hold)

    /// <summary>
    /// M6 1 f (<c>f10-picker-data</c>): the maximum health of a creature class no ground row gives, from the wire. Check: a class answered before, or an appraisal answer held for the guid asked. Act: one appraisal (GameAction 0x00C8,
    /// the Query lane, no hold) of the first creature of the class the picker meets; ACE answers every creature appraisal with the creature profile's health and maximum health, success or not (<c>CreatureProfile.cs:47-53</c>,
    /// <c>AppraiseInfo.cs:568</c> @95ef426d; a class's weenie fixes its maximum health). Check: the answer on a later decision; an ask that completed without a health names the class once, <c>TODO(f10-picker-data)</c>, and is never repeated.
    /// 0 while unknown. M6 16 E1b: the fight's read (<see cref="TargetStatsOf"/>) then gives the bestiary's health, so only a class the bestiary does not hold stays unscored (the picker then keeps the bolt); an answer that differs from
    /// the bestiary's is named once, <c>TODO(engine-bestiary-health-differs)</c>.
    /// </summary>
    private int WireMaxHealth(IGameSessionView session, uint guid, uint wcid, string name)
    {
        if (_wireMaxHealth.TryGetValue(wcid, out var known))
        {
            return known;
        }

        if (_maxHealthUnknown.Contains(wcid))
        {
            return 0;
        }

        var asked = _maxHealthAsks.TryGetValue(wcid, out var ask);
        var answeredGuid = asked ? ask.Guid : guid;
        if (session.State.Appraisals.TryGet(answeredGuid, out var answer) && answer.CreatureHealthMax is { } max && max > 0)
        {
            _wireMaxHealth[wcid] = (int)max;
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"pick: {name} (class {wcid}) has a maximum health of {max} by its appraisal (0x{answeredGuid:X8}); the picker scores this class from now on"));
            if (Bestiary.Find(wcid)?.Vitals.MaxHealth is > 0 and var recorded && recorded != (int)max)
            {
                // M6 16 E1b: the server's word and the tracked tables disagree (an enchantment on this one, or a table to regenerate): a finding, said once a class; the appraisal stands
                _log.Warn(LogCategory, string.Create(CultureInfo.InvariantCulture, $"TODO(engine-bestiary-health-differs): {name} (class {wcid}): its appraisal gives a maximum health of {max}, the bestiary {recorded}; the appraisal stands for this fight"));
            }

            return (int)max;
        }

        if (!asked)
        {
            if (session.State.Objects.TryGet(guid, out _) && session.Actions.Identify(guid, ActionSource.Automation) is { } handle)
            {
                _maxHealthAsks[wcid] = (guid, handle);
                _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"pick: {name} 0x{guid:X8} (class {wcid}): no ground row gives its maximum health; appraising it once for the class (ACE's creature profile carries it)"));
            }

            return 0;
        }

        if (ask.Handle.IsCompleted)
        {
            _maxHealthUnknown.Add(wcid);
            var stays = Bestiary.Find(wcid)?.Vitals.MaxHealth is > 0 and var recorded
                ? string.Create(CultureInfo.InvariantCulture, $"the bestiary's {recorded} stands, named once") // M6 16 E1b: the class is scored on the tracked tables' health
                : "this class stays unscored (the bolt), named once";
            _log.Warn(LogCategory, string.Create(CultureInfo.InvariantCulture, $"TODO(f10-picker-data): {name} (class {wcid}): the appraisal of 0x{ask.Guid:X8} ended ({ask.Handle.Outcome?.Kind.ToString() ?? "no outcome"}) with no maximum health; {stays}"));
        }

        return 0;
    }

    /// <summary>
    /// M6 1 f: a bit per debuff kind whose spell at the cap level or under the spellbook holds, with its school trained (Life Magic is, or the snapshot was not filled), and the highest such level; none read in the arena (no book,
    /// <paramref name="knows"/> null).
    /// </summary>
    /// <param name="s">The snapshot, its <see cref="FightSnapshot.DebuffLevel"/> set.</param>
    /// <param name="rows">The picker's rows.</param>
    /// <param name="knows">True for a spell the book holds, or null when no book is read.</param>
    /// <param name="creatureTrained">True when her Creature Enchantment is trained.</param>
    internal static void FillDebuffBook(ref FightSnapshot s, DebuffRows rows, Func<uint, bool>? knows, bool creatureTrained)
    {
        ArgumentNullException.ThrowIfNull(rows);
        (s.KnownDebuffs, s.KnownDebuffLevels) = (0, 0);
        s.BookRead = knows is not null;
        if (knows is null)
        {
            return;
        }

        var level = Math.Min(s.DebuffLevel, 7);
        foreach (var kind in DebuffKinds)
        {
            for (var at = level; at >= 1; at--)
            {
                if (rows.Find(kind, at) is { } spell && knows(spell.Id) && (spell.School == DebuffSchool.LifeMagic || creatureTrained))
                {
                    FightPicker.MarkKnown(ref s, kind, at);
                    break;
                }
            }
        }
    }

    private static readonly DebuffKind[] DebuffKinds = Enum.GetValues<DebuffKind>();

    /// <summary>
    /// A spell's cast seconds for the picker: its measured cast cycle once <see cref="CastCycleMeter.MinCasts"/> are measured (the time from its send to her next send, docs/session.md section 56, "The cast cycle"), else
    /// <paramref name="estimate"/>, the spell data's gesture and the overhead.
    /// </summary>
    private double CastSeconds(IGameSessionView session, uint spell, double estimate)
    {
        if (!CastCycleMeter.For(session.State).TryMean(spell, out var cycle, out var count))
        {
            return estimate;
        }

        if (_cycleNoted.Add(spell))
        {
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"pick: {(_spells.TryGetValue(spell, out var info) ? info.Name : spell.ToString(CultureInfo.InvariantCulture))}'s cast seconds are its measured cast cycle {cycle:0.00} s over {count} cast(s), not the estimate {estimate:0.00} s"));
        }

        return cycle;
    }

    private readonly HashSet<uint> _cycleNoted = []; // the spells whose measured cycle this fight has named

    /// <summary>
    /// A debuff's cast seconds for the picker, on the bolt's footing (<see cref="DebuffCastOnBoltFooting"/>): the opener's measured cast cycle, else the measured mean of the opener's casts at another
    /// (<see cref="DebuffCastKey"/>), once the bolt's own cycle is measured; otherwise the seed, named once for each reason.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="settings">The war pick's estimates.</param>
    /// <param name="boltSpell">The bolt whose cast seconds the snapshot holds, or 0 when they are the estimate whatever is measured.</param>
    private double DebuffCastSeconds(IGameSessionView session, WarPickSettings settings, uint boltSpell)
    {
        var meter = CastCycleMeter.For(session.State);
        var boltMeasured = boltSpell != 0 && meter.TryMean(boltSpell, out _, out _);
        var measured = !boltMeasured ? double.NaN
            : _openerSpellId != 0 && meter.TryMean(_openerSpellId, out _, out _) ? CastSeconds(session, _openerSpellId, double.NaN) // the debuff's own measured cast cycle, as the bolt's
            : _heals.Seconds(DebuffCastKey, double.NaN);
        var seconds = DebuffCastOnBoltFooting(measured, boltMeasured, settings);
        if (!boltMeasured && !_debuffFootingNoted)
        {
            _debuffFootingNoted = true;
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"pick: a debuff's cast seconds are the bolt's gesture and overhead ({seconds:0.00} s) while the bolt's own are that estimate: a measured opener holds FinishCast's wait, which the estimate leaves out"));
        }
        else if (boltMeasured && double.IsNaN(measured) && !_debuffSeedNoted)
        {
            _debuffSeedNoted = true;
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"pick: a debuff's cast seconds are the bolt's gesture and overhead ({seconds:0.00} s) until an opener's cast is measured"));
        }

        return seconds;
    }

    /// <summary>A debuff's cast seconds before an opener's cast is measured: the cast cycle meter's bolt seed with the picker's overhead (<see cref="CastCycleMeter.BoltSeedWith"/>).</summary>
    internal static double DebuffCastSeed(WarPickSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return CastCycleMeter.BoltSeedWith(settings.CastOverheadSeconds);
    }

    /// <summary>
    /// A debuff's cast seconds priced on the bolt's footing. The picker weighs one debuff cast against the bolts it saves, so both must be counted the same way. A measured opener cast holds ACE's whole cast and FinishCast's fixed
    /// 1.0 s wait (Player_Magic.cs FinishCast), and so does a measured bolt cycle. The bolt's estimate (<see cref="DebuffCastSeed"/>) is its gesture and overhead and leaves that wait out. So a measured opener counts only beside a
    /// measured bolt; beside the estimate it is the seed (docs/fight-sim.md, "The opener", "One footing").
    /// </summary>
    /// <param name="measured">The opener's measured seconds a cast, or NaN when none is measured.</param>
    /// <param name="boltMeasured">True when the snapshot's bolt cast seconds are its measured cast cycle.</param>
    /// <param name="settings">The war pick's estimates.</param>
    internal static double DebuffCastOnBoltFooting(double measured, bool boltMeasured, WarPickSettings settings) =>
        boltMeasured && !double.IsNaN(measured) ? measured : DebuffCastSeed(settings);

    /// <summary>
    /// Each debuff kind's line, the line the opener's cast casts: the <see cref="ArenaProfile.Extras"/> line that holds one of its rows (Fire Vulnerability Other), else, for an element vulnerability, its level VI row's line
    /// (<see cref="VulnerabilityLineOf"/>); a kind with none has no cast here. Read by the kind, since a level VII has a name of its own (Inferno's Gift).
    /// </summary>
    private static readonly Dictionary<DebuffKind, string> DebuffLines = FightDebuffs.Spells
        .Where(s => s.Kind is not (DebuffKind.DrainHealthOther or DebuffKind.DrainStaminaOther))
        .Select(s => (s.Kind, Line: ArenaProfile.Extras.FirstOrDefault(l => l.Spells.Any(x => x.Id == s.Id))?.Name
            ?? (FightDebuffs.ElementOf(s.Kind) is not null && s.Level == 6 && s.Name.EndsWith(" VI", StringComparison.Ordinal) ? s.Name[..^3] : null)))
        .Where(x => x.Line is not null)
        .GroupBy(x => x.Kind)
        .ToDictionary(g => g.Key, g => g.First().Line!);

    /// <summary>The debuff kinds the opener's cast can cast (<see cref="DebuffLines"/>).</summary>
    internal static uint CastableDebuffs { get; } = MaskOf(DebuffLines.Keys);

    /// <summary>The picker's bits of <paramref name="kinds"/>.</summary>
    private static uint MaskOf(IEnumerable<DebuffKind> kinds) => kinds.Aggregate(0u, (bits, kind) => bits | FightPicker.Bit(kind));

    /// <summary>The line of <paramref name="kind"/> the opener's cast casts, or null when it has none.</summary>
    internal static string? LineOf(DebuffKind kind) => DebuffLines.TryGetValue(kind, out var line) ? line : null;

    /// <summary>True when a drain could be chosen now: a level is known, the mage is hurt (at full health a drain heals nothing), the target is not set off, and the fight is not a one-spell run.</summary>
    private bool DrainPossible(IGameSessionView session) =>
        _drain.Count > 0 && _options.SpellId == 0 && !_options.ArenaHere && session.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxHealth, out var health, out var healthMax) && health < healthMax;

    /// <summary>Starts Drain Health Other as an attack at <paramref name="level"/> on <paramref name="guid"/>; <paramref name="wholeGive"/> is the picker's whole give at the target, which fits her missing health (M6 drain fits).</summary>
    private bool StartDrainAttack(IGameSessionView session, double clock, uint guid, int level, uint wholeGive)
    {
        var id = DrainPicker.Ids[level - 1];
        var levels = _drain.Levels;
        for (var i = 0; i < levels.Length; i++)
        {
            if (levels[i].Info.Id == id)
            {
                _killMark = _tally.Kills;
                _targetKillMark = _tally.TargetKills;
                // M6 drain fits (docs/session.md section 126): the check before, with the numbers the picker read (its whole give at the target fits her missing health; the check after is the landed line and the measured yield).
                var missing = _snap.HealthMax > _snap.Health ? _snap.HealthMax - _snap.Health : 0u;
                _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"health: drain as an attack: {levels[i].Info.Name} on 0x{guid:X8}: its whole give {wholeGive} fits the {missing} health missing (health {_snap.Health}/{_snap.HealthMax}, the target at {_snap.TargetHealthFraction:P0} of {_snap.TargetMaxHealth:0})"));
                BeginYield(session, i, guid, clock);
                _drain.Start(session, i, guid, clock, attack: true);
                NoteDrainStart(session, clock);
                _phase = Phase.Drain;
                return true;
            }
        }

        return false;
    }

    /// <summary>A drain or heal begins: its start is kept for the heal's measured rate.</summary>
    private void NoteDrainStart(IGameSessionView session, double clock)
    {
        var q = session.State.Self.Qualities;
        q.TryGetVitalLevels(MageTemplate.MaxHealth, out _healStartHealth, out _);
        q.TryGetVitalLevels(MageTemplate.MaxMana, out _healStartMana, out _);
        _healStartAt = clock;
    }

    /// <summary>A drain or heal ended: a landing is a sample of the heal's seconds a health point (its seconds and its mana at the dance's rate, over the health gained).</summary>
    private void NoteDrainEnded(IGameSessionView session, double clock, bool landed)
    {
        if (double.IsNaN(_healStartAt) || !landed)
        {
            _healStartAt = double.NaN;
            return;
        }

        var q = session.State.Self.Qualities;
        q.TryGetVitalLevels(MageTemplate.MaxHealth, out var health, out _);
        q.TryGetVitalLevels(MageTemplate.MaxMana, out var mana, out _);
        var rates = Picker.Rates;
        var spent = _healStartMana > mana ? _healStartMana - mana : 0;
        rates.NoteHeal((clock - _healStartAt) + (spent * rates.SecondsPerMana), health > _healStartHealth ? health - _healStartHealth : 0);
        _healStartAt = double.NaN;
    }

    /// <summary>A dance begins: its start is kept for the dance's measured rate.</summary>
    private void NoteDanceStart(uint mana, double clock) => (_danceStartAt, _danceStartMana) = (double.IsNaN(_danceStartAt) ? clock : _danceStartAt, double.IsNaN(_danceStartAt) ? mana : _danceStartMana);

    /// <summary>A dance landed: a sample of the dance's seconds a mana point (its presses and the refills since the last sample, over the net mana).</summary>
    private void NoteDanceLanded(uint mana, double clock)
    {
        if (!double.IsNaN(_danceStartAt) && mana > _danceStartMana)
        {
            Picker.Rates.NoteDance((clock - _danceStartAt) + _refillSeconds, mana - _danceStartMana);
        }

        (_danceStartAt, _refillSeconds) = (double.NaN, 0);
    }

    /// <summary>A Revitalize Self cast begins or ends: its seconds count toward the next dance's sample.</summary>
    private void NoteRefill(double clock, bool ended)
    {
        if (!ended)
        {
            _refillStartAt = clock;
        }
        else if (!double.IsNaN(_refillStartAt))
        {
            _refillSeconds += clock - _refillStartAt;
            _refillStartAt = double.NaN;
        }
    }

    /// <summary>
    /// D88's stamina floor with the owner's addition: when the order says Revitalize Self, a living target is in reach (range and line) and Drain Stamina Other gives more stamina an all-in second
    /// (<see cref="FightPicker.StaminaDrainWins"/>), the drain is cast at the target instead. True when it began (<see cref="ManaPhase.StaminaDrain"/>).
    /// </summary>
    private bool TryStaminaDrain(IGameSessionView session, double clock, int refillIndex, uint stamina, uint staminaMax)
    {
        if (clock < _staminaDrainAsideUntil || _options.ArenaHere || _target == 0 || refillIndex < 0 || refillIndex >= _refill.Levels.Length || session.State.Self.Position is not { } here)
        {
            return false;
        }

        var objects = session.State.Objects;
        if (_killed.Contains(_target) || TargetGone(objects, _target) || !objects.TryGet(_target, out var target) || StandsAt(session, target) is not { } at)
        {
            return false;
        }

        var yieldShare = 1.0;
        if (_staminaDrainYield.TryGetValue(_target, out var shown))
        {
            if (shown < StaminaDrainMinYieldShare)
            {
                NoteStaminaDrain(string.Create(CultureInfo.InvariantCulture, $"pick: Drain Stamina Other is set aside for 0x{_target:X8} (the last one gave {shown:P0} of its expected gain); Revitalize Self"));
                return false;
            }

            yieldShare = shown; // the measured share scales the drain's score
        }

        if (ArenaProfile.ExtraNamed(StaminaDrainLine) is not { } line)
        {
            NoteStaminaDrain("pick: the profile holds no Drain Stamina Other line (a ground names the line it supplies); Revitalize Self");
            return false;
        }

        var q = session.State.Self.Qualities;
        var book = session.State.Self.Spellbook;
        if (!GearCasts.TryCurrentSkill(q, MageTemplate.LifeMagic, out var life, out _) || !q.TryGetSkill(MageTemplate.LifeMagic, out var lifeSkill))
        {
            return false;
        }

        var held = LevelFloor.HeldForAccount(session.State, line.School, _buffOptions.AccountName); // M6 1 h1
        var index = ChooseOpenerLevel(line, _spells, book, life, _buffOptions.CastChance, LevelCapFor(q), held is null ? null : info => LevelFloor.ShortOf(held, info, out var need, _buffOptions.AccountName) ? need : null, out var why);
        if (index < 0)
        {
            NoteStaminaDrain("pick: Drain Stamina Other is not cast (" + why + "); Revitalize Self");
            return false;
        }

        var info = _spells[line.Spells[index].Id];
        if (Picker.Rows.Find(DebuffKind.DrainStaminaOther, index + 1) is not { } drain) // M6 1 h1 (f10-stamina-drain-row closed): the picker's rows, levels I to VII (DebuffRows.FromSpellTable)
        {
            NoteStaminaDrain("pick: Drain Stamina Other level " + (index + 1).ToString(CultureInfo.InvariantCulture) + " has no transfer row (the SpellTable lacks it: DebuffRows.FromSpellTable named it); Revitalize Self");
            return false;
        }

        var distance = at.ToGlobal().DistanceTo(here.ToGlobal());
        if (distance > CastRange(info, lifeSkill.Init + lifeSkill.Ranks) || !DrainLineOpen(session, in here, _target) || !FillSnapshot(session, clock, in here, _target))
        {
            return false;
        }

        // M6 sprint (f10-target-stamina closed, docs/session.md section 190): the target's stamina is the one read's (FillSnapshot: StaminaOf), never the cap taken as binding; a target nothing tells, or one drained dry by her
        // count, is passed over by name and Revitalize Self stands.
        var targetName = target.Name ?? "creature";
        if (_snap.TargetStamina <= 0)
        {
            NoteStaminaDrain(_snapStaminaSource == TargetStaminaSource.None
                ? string.Create(CultureInfo.InvariantCulture, $"pick: TODO(m6-target-stamina-unread): Drain Stamina Other passes over {targetName} 0x{_target:X8}: nothing tells its stamina (no appraisal, no creature of its kind read, no bestiary maximum); Revitalize Self")
                : string.Create(CultureInfo.InvariantCulture, $"pick: Drain Stamina Other passes over {targetName} 0x{_target:X8}: it holds no stamina by its read ({StaminaSourceText(_snapStaminaSource)}); Revitalize Self"));
            return false;
        }

        var revitalize = _refill.Levels[refillIndex];
        var boost = 0.0;
        foreach (var row in BuffStatMods.Revitalize)
        {
            if (row.Id == revitalize.SpellId)
            {
                boost = Math.Min(row.Boost + (row.Variance / 2.0), staminaMax > stamina ? staminaMax - stamina : 0);
            }
        }

        var revitalizeMana = ManaConversionModel.ExpectedCost(revitalize.BaseMana, revitalize.Power, _manaConversion);
        var mana = ManaConversionModel.ExpectedCost(drain.BaseMana, drain.Power, _manaConversion);
        if (_snap.Mana < mana)
        {
            NoteStaminaDrain(string.Create(CultureInfo.InvariantCulture, $"pick: {info.Name} is not cast on {targetName} 0x{_target:X8}: mana {_snap.Mana} under its {mana:0.#}; Revitalize Self"));
            return false;
        }

        var wins = Picker.StaminaDrainWinsMeasured(in _snap, in drain, boost, GearCasts.Chance(life, revitalize.Power), revitalizeMana, yieldShare, out var drainRate, out var revitalizeRate, out var gainIfLanded);
        var holds = string.Create(CultureInfo.InvariantCulture, $"it holds {_snap.TargetStamina:0} ({StaminaSourceText(_snapStaminaSource)})");
        if (!wins)
        {
            // M6 sprint: the check before the act says why Revitalize Self stands (the floor said nothing when the drain lost: runs 9-11 logged 69 cap-binding scores and 69 Revitalize Selfs after them, none with its numbers)
            NoteStaminaDrain(string.Create(CultureInfo.InvariantCulture, $"pick: {info.Name} on {targetName} 0x{_target:X8} does not win the stamina floor | stamina {drainRate:0.0} a second vs Revitalize Self {revitalizeRate:0.0} | {holds} | Revitalize Self"));
            return false;
        }

        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"pick: {info.Name} on {targetName} 0x{_target:X8} | stamina {drainRate:0.0} a second vs Revitalize Self {revitalizeRate:0.0} | {holds} | hit {FightDebuffs.Chance(life, _snap.TargetMagicDefense) * 100:0}% | mana {mana:0.#} | why the stamina floor: the drain refills faster"));
        StartStaminaDrain(session, clock, _target, line, index, info.Name, stamina, gainIfLanded);
        return true;
    }

    /// <summary>Sends a Drain Stamina Other at <paramref name="guid"/>; <see cref="StaminaDrainStep"/> reads what it gave.</summary>
    private void StartStaminaDrain(IGameSessionView session, double clock, uint guid, ProfileLine line, int index, string name, uint stamina, double gainIfLanded)
    {
        if (_staminaDrainIds.Length != line.Spells.Count)
        {
            _staminaDrainIds = new uint[line.Spells.Count];
        }

        for (var i = 0; i < line.Spells.Count; i++)
        {
            _staminaDrainIds[i] = line.Spells[i].Id;
        }

        Picker.Count(name);
        _staminaDrainCast ??= new CastAttempt(session.Actions, session.State, _log, _spells);
        _staminaDrainProof ??= new CastChatProof(session.State, _spells);
        (_staminaDrainGuid, _staminaDrainBefore, _staminaDrainExpected) = (guid, stamina, gainIfLanded);
        _staminaDrainLoss = Picker.Rows.Find(DebuffKind.DrainStaminaOther, index + 1) is { } row ? row.LossPercent : 0; // M6 sprint: what it takes from the source (SourceLoss); both callers found this row before they sent it
        _staminaAskAt.Remove(guid); // M6 7 AN: its stamina is read again after the cast
        _staminaDrainCast.Start(new CastRequest { Levels = _staminaDrainIds, Index = index, Target = guid, Rules = StaminaDrainRules, Purpose = "fight stamina drain", Proof = _staminaDrainProof }, clock);
        _manaPhase = ManaPhase.StaminaDrain;
    }

    /// <summary>The stamina drain's cast ends: counted; a cast that did not land (not a resist) sets the drain aside <see cref="FightRefill.AsideSeconds"/>; the order decides again.</summary>
    private ScenarioStatus StaminaDrainStep(IGameSessionView session, double clock)
    {
        var cast = _staminaDrainCast!;
        var end = cast.Step(clock);
        if (end == CastEnd.Running)
        {
            return ScenarioStatus.Running;
        }

        var report = cast.Report;
        _castTally.Add(in report);
        if (end is CastEnd.Cancelled or CastEnd.DryRun)
        {
            return Fail(session, "fight: the Drain Stamina Other cast was not carried out: " + (cast.LastOutcome is { } stopped ? Describe(stopped) : end + ": " + report.Why));
        }

        if (StanceRefused(session, clock, end, cast.LastOutcome, "the Drain Stamina Other"))
        {
            _manaPhase = ManaPhase.Decide; // M6 sprint (m6-stance-every-cast): the stamina drain is not set aside for it
            return ScenarioStatus.Running;
        }

        session.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxStamina, out var stamina, out var staminaMax);
        if (end.Succeeded())
        {
            _staminaDrains++;
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"mana: Drain Stamina Other landed; stamina {stamina} of {staminaMax} now"));
            MeasureStaminaDrain(stamina, session.State.Appraisals.Sequence);
        }
        else if (end is not (CastEnd.Resisted or CastEnd.InTheAir)) // M6 14 airborne: held in the air is the moment's: the drain is not set aside
        {
            _staminaDrainAsideUntil = clock + FightRefill.AsideSeconds;
            _log.Warn(LogCategory, string.Create(CultureInfo.InvariantCulture, $"mana: Drain Stamina Other did not land ({end.Name()}: {report.Why}); set aside {FightRefill.AsideSeconds:0} s: Revitalize Self"));
        }

        NoteManaLoopAfter(session, "drain", end.Succeeded()); // M6 8 H: the check after the act: what it really gave
        ReadRefill(session);
        _manaPhase = ManaPhase.Decide;
        return ScenarioStatus.Running;
    }

    /// <summary>
    /// M5 7 F15 (7-F4): the landed drain's gain is the stamina after minus the stamina before. ACE writes its landing line even when the target had nothing to give ("You gain 0 points", WorldObject_Magic.cs 855), so the line proves
    /// the cast, not the yield. The share of the expected gain is kept for that target: scoring uses it, and a share under <see cref="StaminaDrainMinYieldShare"/> sets the target aside for the drain (Revitalize Self takes over).
    /// </summary>
    /// <param name="stamina">Her stamina after the landing.</param>
    /// <param name="appraisalSequence">M6 sprint: the appraisal sequence at the landing; a reading of the target the server gave before it is stale (<see cref="StaminaOf"/>).</param>
    private void MeasureStaminaDrain(uint stamina, long appraisalSequence)
    {
        if (_staminaDrainGuid == 0 || _staminaDrainExpected <= 0)
        {
            return;
        }

        _drainedAtSequence[_staminaDrainGuid] = appraisalSequence;
        NoteStaminaDrainYield(_staminaDrainGuid, _staminaDrainBefore, _staminaDrainExpected, stamina, _staminaDrainLoss);
        _staminaDrainGuid = 0;
    }

    /// <summary>
    /// Keeps the measured share of one landed drain (the stamina after minus before, over the expected gain) for its target and logs it; the seam the tests drive. M6 sprint (docs/session.md section 190): what it took from the
    /// target is counted by ACE's transfer (<see cref="SourceLoss"/>), not as her gain: an unread creature's stamina is its kind's full stamina less that count.
    /// </summary>
    /// <param name="guid">The target.</param>
    /// <param name="before">Her stamina before the cast.</param>
    /// <param name="expected">The gain the cast was read to give.</param>
    /// <param name="after">Her stamina after it.</param>
    /// <param name="lossPercent">The level's LossPercent (0: a gain counted whole).</param>
    internal void NoteStaminaDrainYield(uint guid, uint before, double expected, uint after, double lossPercent = 0)
    {
        var gain = after > before ? after - before : 0u;
        var share = Math.Clamp(gain / expected, 0, 1);
        _staminaDrainYield[guid] = share;
        var taken = SourceLoss(gain, lossPercent);
        _drainedFrom[guid] = _drainedFrom.GetValueOrDefault(guid) + taken;
        if (!_boostModNoted)
        {
            _boostModNoted = true;
            _log.Info(LogCategory, "mana: TODO(m6-stamina-boost-mod): what a drain took from its target is her gain over 1 less its loss with her own boost modifier at ACE's 1 (her ResistStaminaBoost and healing rating are not read; Creature_Properties.cs:209-210); logged once a fight");
        }

        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"mana: Drain Stamina Other on 0x{guid:X8} gave {gain} stamina of the {expected:0.#} expected ({share:P0}); it took {taken} from the target (her gain over 1 less the loss {lossPercent:0.##}), {_drainedFrom[guid]} this fight{(share < StaminaDrainMinYieldShare ? "; set aside for this target: Revitalize Self takes over" : string.Empty)}"));
    }

    /// <summary>True when the last measured drain on <paramref name="guid"/> gave under <see cref="StaminaDrainMinYieldShare"/> of its expected gain: the drain is set aside for that target.</summary>
    internal bool StaminaDrainSetAside(uint guid) => _staminaDrainYield.TryGetValue(guid, out var share) && share < StaminaDrainMinYieldShare;

    /// <summary>Forgets the measured yields of the targets that left the object table (the list stays as long as the creatures in view).</summary>
    private void PruneStaminaYield(WorldObjectTable objects)
    {
        if (_staminaDrainYield.Count == 0)
        {
            return;
        }

        foreach (var guid in _staminaDrainYield.Keys)
        {
            if (!objects.TryGet(guid, out _))
            {
                _staminaDrainYield.Remove(guid);
                _drainedFrom.Remove(guid);
                _drainedAtSequence.Remove(guid);
                return; // one a frame: no allocation, the next frame takes the next
            }
        }
    }

    private void NoteStaminaDrain(string text)
    {
        if (!string.Equals(_staminaDrainNoted, text, StringComparison.Ordinal))
        {
            _staminaDrainNoted = text;
            _log.Info(LogCategory, text);
        }
    }

    /// <summary>The opener landed: the debuff goes in the picker's ledger with its magnitude and its duration from now.</summary>
    private void NoteOpenerLanded(uint guid, string spell, double clock)
    {
        if (Picker.Rows.Named(spell) is { } row) // M6 1 f: every level I to VII the rows hold
        {
            Picker.NoteLanded(guid, row.Kind, row.Magnitude, clock + row.DurationSeconds);
        }
    }
}
