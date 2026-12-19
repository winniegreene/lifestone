using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Threat;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Scenarios;

public sealed partial class FightScenario
{
    private int _recoveryDrinks;
    private int _barrenRounds;
    private double _recoveryAsideUntil;
    private uint _roundMana;
    private uint _roundStamina;
    private bool _afterRevitalize;

    // Include the hits that triggered combat, even before a fight has a local damage tally.
    private static IncomingRead RecoveryIncoming(IGameSessionView session, double clock) =>
        ThreatBoard.For(session).Incoming(clock);

    private bool RecoveryUnsafe(IGameSessionView session, double clock) =>
        clock < _recoveryAsideUntil || (session.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxHealth, out var health, out _)
            && ManaWayOut.IsLosing(health, RecoveryIncoming(session, clock).PerSecond));

    // In a short fight preserve enough mana for the transfer itself. Use only levels the book,
    // component, chance and plan checks already admitted to the normal mana order.
    private bool TryFireDance(IGameSessionView session, double clock, uint mana, uint manaMax, uint stamina, uint staminaMax)
    {
        if (_danceCount == 0 || clock < _danceAsideUntil || _payForNeed > 0)
        {
            return false;
        }

        var cost = _triesSpent ? ShotCeiling : ShotFloor;
        var presses = _danceLevels.AsSpan(0, _danceCount);
        var line = StaminaDance.PressLine(cost, presses, _manaConversion, stamina, manaMax);
        if (mana >= line)
        {
            return false;
        }

        var round = StaminaDance.Round(session.State, _spells, out var why);
        session.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxHealth, out var health, out _);
        var input = new FireDanceInput(cost, mana, manaMax, stamina, staminaMax, health, RecoveryIncoming(session, clock).PerSecond,
            _afterRevitalize, _barrenRounds) { Line = line, Conversion = _manaConversion };
        var move = FireDance.Decide(in input, round, why, presses);
        if (move.Move == FireDanceMove.Revitalize && _refill.PercentAt(clock) > 0)
        {
            var id = VitalsMeans.RevitalizeSelf[move.Index];
            for (var i = 0; i < _refill.Levels.Length; i++)
            {
                if (_refill.Levels[i].SpellId == id)
                {
                    _phase = Phase.Mana;
                    StartRevitalize(session, i, mana, manaMax, stamina, staminaMax, clock, move.Why);
                    return true;
                }
            }
        }

        if (move.Move != FireDanceMove.Press)
        {
            return false;
        }

        _preempting = true;
        _phase = Phase.Mana;
        StartDance(session, move.Index, mana, manaMax, stamina, staminaMax, clock);
        return true;
    }

    private void BeginRecoveryRound(uint mana, uint stamina)
    {
        if (!_afterRevitalize)
        {
            _roundMana = mana;
        }

        _roundStamina = stamina;
    }

    private void EndRecoveryRound(IGameSessionView session, double clock, bool revitalize, CastEnd end)
    {
        var q = session.State.Self.Qualities;
        if (end is CastEnd.Busy or CastEnd.InTheAir || !q.TryGetVitalLevels(MageTemplate.MaxMana, out var mana, out _)
            || !q.TryGetVitalLevels(MageTemplate.MaxStamina, out var stamina, out _))
        {
            return;
        }

        _afterRevitalize = revitalize && stamina > _roundStamina;
        if (_afterRevitalize)
        {
            return;
        }

        _barrenRounds = mana > _roundMana || !AttackerOn(session, clock) ? 0 : _barrenRounds + 1;
        if (_barrenRounds >= FireDance.BarrenRounds)
        {
            _recoveryAsideUntil = clock + DanceAsideSeconds;
            _barrenRounds = 0;
        }
    }

    // Skirmishes reuse the combat policy, including attack scoring and recovery, without
    // starting another scenario, taking over movement or subscribing a second tally.
    private readonly List<ThreatStander>? _roadAttackers;

    internal static FightScenario RecoveryFor(JourneyContext context, string? account, double chance, List<ThreatStander> attackers, FightPicker picker)
    {
        var buff = context.Facts.Buff with { AccountName = account ?? context.Facts.FormulaAccount, CastChance = chance };
        var fight = context.Facts.CombatOptions with { Loot = false, ArenaHere = false, SpellId = 0 };
        return new FightScenario(GearKit.Of([]), context.Spells, buff, fight, null, context.Log, LoginScenario.DefaultArrivalSeconds, endSession: false, stages: FightStages.None, attackers)
        {
            _picker = picker,
        };
    }

    internal void ExcludeSpells(IEnumerable<uint> refused) => _droppedSpells.UnionWith(refused);

    internal void ReadRecovery(IGameSessionView session, uint guid, SpellInfo? spell, in FightSnapshot snapshot, IReadOnlySet<uint> refused)
    {
        _view = session;
        _lastClock = session.Clock.Now;
        _target = guid;
        _snap = snapshot;
        _phase = Phase.Choose;
        _manaPhase = ManaPhase.Decide;
        _underFireFrom = _underFireTo = 0;
        _componentRefused.UnionWith(refused);
        _droppedSpells.UnionWith(refused);
        var q = session.State.Self.Qualities;
        if (q.TryGetSkill(MageTemplate.WarMagic, out var skill))
        {
            _initPlusRanks = skill.Init + skill.Ranks;
        }

        _level = -1;
        if (spell is not null && BoltElement.ElementOfSpell(spell.Id) is { } element)
        {
            LoadLine(element);
            _level = Array.IndexOf(_levelIds, spell.Id);
        }

        _manaNeeded = spell is null ? 0 : GearCasts.ManaCeiling(spell, 0);
        ReadMana(q, session.State.Self.Spellbook);
        _manaFloor = spell is null ? 0 : FloorFor(spell);
        LastOrder = new(new ManaOrderInput { Need = new(ShotCeiling, ShotFloor), TriesSpent = _triesSpent }, default, _options.Mana);
        ReadDrain(session);
    }

    internal bool Recovering => _phase is Phase.Mana or Phase.Drain;
    internal bool RecoveryCasting => _phase == Phase.Mana && _manaPhase is ManaPhase.Dancing or ManaPhase.Revitalizing or ManaPhase.StaminaDrain;
    internal bool RecoveryDeciding => _phase == Phase.Mana && _manaPhase == ManaPhase.Decide;
    internal bool RecoveryWaiting => _phase == Phase.Mana && _manaPhase == ManaPhase.Waiting;
    internal bool RecoveringHealth => _phase == Phase.Drain;
    internal bool WholeCost => _triesSpent;
    internal bool RecoveryEnabled => _options.Mana.On;
    internal uint AffordableBolt => _underFireTo;
    internal bool CanPay(uint mana) => mana >= (_triesSpent ? ShotCeiling : ShotFloor);

    // One projectile request for every fight, including the checks repeated after a busy answer,
    // an airborne hold, a mana refusal or a fizzle. The normal action tracker still owns the hands.
    internal CastRequest ProjectileRequest(IGameSessionView session, uint target, uint[] levels, int index, uint floor) =>
        new()
        {
            Levels = levels, Index = index, Target = target, Rules = _boltRules, Purpose = "fight bolt",
            ProjectileView = session, TargetGone = _targetGoneFn ??= TargetDeadOrGone, Usable = _usable,
            FizzlesSpent = _fizzlesSpent, LevelsDownSpent = _fizzleDropped ? 1 : 0,
            ManaTryFloor = _options.Mana.On ? floor : 0,
        };

    internal CastRequest AttackRequest(IGameSessionView session, uint guid, SpellInfo spell, FightMoveKind move, bool projectile)
    {
        if (projectile)
        {
            _usableBook = session.State.Self.Spellbook;
            var index = Array.IndexOf(_levelIds, spell.Id);
            return ProjectileRequest(session, guid, index < 0 ? [spell.Id] : _levelIds, Math.Max(index, 0), FloorFor(spell));
        }

        var opener = move == FightMoveKind.Debuff;
        return new CastRequest
        {
            Levels = [spell.Id], Target = guid, Purpose = opener ? "fight opener" : "fight life spell",
            Rules = opener ? OpenerRulesFor(session.State.OwnerFigures.TriesBeforeMovingOn - (_openerGuid == guid ? _openerTries : 0)) : FightDrain.Rules,
            ManaTryFloor = _options.Mana.On ? FloorFor(spell) : 0,
            Proof = _openerProof ??= new CastChatProof(session.State, _spells),
        };
    }

    internal bool NoteProjectileResult(in CastReport report)
    {
        var retryManaShort = report.End == CastEnd.ManaShort && report.Code == CastAttempt.FizzleCode;
        _fizzleDropped |= report.LevelsDownSpent > 0 || report.End == CastEnd.Fizzled || retryManaShort;
        _fizzlesSpent = retryManaShort ? report.FizzleRetriesSpent : 0;
        if (report.End == CastEnd.Landed)
        {
            _refusalRun = default;
        }

        return retryManaShort;
    }

    internal void RecoveryCastResult(in CastReport report)
    {
        _triesSpent = report.End == CastEnd.ManaShort && report.ManaRefusals > 0;
        NoteManaLoopBolt();
    }
}
