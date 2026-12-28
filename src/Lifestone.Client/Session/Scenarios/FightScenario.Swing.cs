using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.World;
using Lifestone.Data.Physics;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>
/// The fight of a role that swings (<see cref="RoleAttack.Swing"/>): the walk to a creature, the run of swings at it (<see cref="SwingRun"/>) and what each end of a run leads to. Who is fought, the loot, the rests and the walks
/// between fights are every role's. docs/hazzard.md, "How he fights".
/// </summary>
public sealed partial class FightScenario
{
    /// <summary>The plans in a row that may bring him no nearer to a target that moves away.</summary>
    private const int MaxVainPlans = 8;

    /// <summary>The ways in a row that may end where he can not swing at the target.</summary>
    private const int MaxVainArrivals = 3;

    /// <summary>The seconds a creature is set aside when nothing changes before.</summary>
    private const double SwingAsideSeconds = 120;

    /// <summary>The times in a row a creature may be set aside without a swing at it before its own moves no longer bring it back.</summary>
    private const int MaxAsidesByPlace = 3;

    /// <summary>The name a fight fails by when the server answers neither his swings nor a new start of them.</summary>
    internal const string SwingStalled = "swing-stalled";

    private enum SwingStage : byte
    {
        /// <summary>The next swing waits for what it needs.</summary>
        Ready,

        /// <summary>He walks to where the server swings.</summary>
        Walking,

        /// <summary>A run of swings is under way.</summary>
        Swinging,

        /// <summary>The target fell to his blow, and the server's notice of the kill is awaited.</summary>
        Dead,

        /// <summary>The server did not answer: peace and the stance again, which end an attack on its side.</summary>
        Freeing,

        /// <summary>A weapon of the packs goes into the hand, for nothing there hurts the target.</summary>
        Arming,
    }

    /// <summary>A creature he does not go to for now.</summary>
    /// <param name="Why">Why, in words.</param>
    /// <param name="At">Where it stood.</param>
    /// <param name="Him">Where he stood, when it was in his reach then.</param>
    /// <param name="Until">When he looks at it again though nothing changed.</param>
    /// <param name="Times">How often in a row it was set aside without a swing at it.</param>
    /// <param name="Weapon">The weapon in his hand that does nothing to it, or 0. No move changes that, another weapon does.</param>
    private sealed record SwingAside(string Why, CellFrame? At, CellFrame? Him, double Until, int Times, uint Weapon = 0);

    private readonly HashSet<string> _passedOver = new(StringComparer.Ordinal);
    private readonly Dictionary<uint, SwingAside> _swingAside = [];
    private SwingHand? _hand;
    private SwingRun? _swing;
    private SwingSide? _swingSide;
    private SwingStage _swingStage;
    private AttackHeight _swingHeight;
    private bool _swingCounted = true;
    private double _swingReadyAt = double.NaN;
    private ActionHandle? _swingFree;
    private WeaponExchange? _exchange;
    private bool _handsJudged;
    private int _approaches;
    private readonly HashSet<uint> _farRound = []; // what the pick leaves to the tour now
    private readonly HashSet<uint> _farRoundSeen = []; // each named once
    private CellFrame _approachTarget;
    private double _approachPlanAt = double.NegativeInfinity;
    private double _approachBest;
    private int _approachVainPlans;
    private int _approachVainArrivals;

    /// <summary>What <see cref="SwingChoice"/> answered at the last choice for the creature he swings at, or null while he swings at none: then nothing says how many swings are left, and what a swing takes is the least.</summary>
    internal SwingAnswer? SwingNow { get; private set; }

    private WeaponExchange Exchange => _exchange ??= new WeaponExchange(text => _log.Info(LogCategory, text), text => _log.Warn(LogCategory, text));

    private static bool Swings(IGameSessionView session) => session.State.Policy.Role.Attack == RoleAttack.Swing;

    /// <summary>True when the role casts nothing in the field, so <paramref name="what"/> is no part of its fight; the log names each once a fight.</summary>
    private bool OnlyACasterDoes(IGameSessionView session, string what)
    {
        if (session.State.Policy.Role.CastsInTheField)
        {
            return false;
        }

        if (_passedOver.Add(what))
        {
            _log.Info(LogCategory, $"role: {what}: passed over, as {session.State.Policy.Role.Title} casts nothing in the field");
        }

        return true;
    }

    /// <summary>
    /// Before the first stance the weapon his hands choose for this ground's creatures goes into the hand, unless he is attacked already: one that hurts what attacks him does until the next quiet, and one that does not is exchanged at the
    /// first swing (<see cref="SwingStage.Arming"/>). True while the exchange runs.
    /// </summary>
    private bool HandsForTheGround(IGameSessionView session, double clock)
    {
        if (!Swings(session))
        {
            return false;
        }

        if (!_handsJudged)
        {
            _handsJudged = true;
            WeaponWorth.For(session.State).On(_ground, session.Dats, session.SkillTable);
            if (RoleHands.BetterInPack(session.State) is { } better && AttackerNow(session, clock) is null)
            {
                _ = Exchange.Begin(session.State, better, "hands", $"before the first fight at {_ground.Name}", AutopilotPlain.WeaponForGround(better.Name, _ground.Name));
            }
        }

        return Exchange.Step(session, clock);
    }

    private ScenarioStatus BeginSwinging(IGameSessionView session, double clock)
    {
        _level = -1; // no bolt is in hand
        _range = (float)session.State.Policy.Swings.SearchMetres;
        (_refreshArmed, _leaveHorizon) = (false, double.NaN); // asked for before the first step, when the role was not read yet
        (_swingSide, _hand) = (new SwingSide(session.Dats, _log), new SwingHand(_log, LogCategory));
        _swing = new SwingRun(session, _log);
        return Begun(session, clock, string.Create(CultureInfo.InvariantCulture, $"the fight begins: {session.State.Policy.Role.Title} swings at what stands within {SwingReach.StickyMetres:0.#} m of him with a clear line, and walks to what he sees within {_range:0.#} m"));
    }

    private bool SwingUnderWay => _swing is { State: not (SwingState.Idle or SwingState.Ended) };

    /// <summary>The run's own step, once a frame in every phase: while the server holds a target it needs one.</summary>
    private void SwingTick(double clock)
    {
        if (_swing is { } run && (SwingUnderWay || run.ServerHolds))
        {
            run.Step(clock);
            if (!SwingUnderWay)
            {
                CountSwings();
            }
        }
    }

    /// <summary>True while an attack of an earlier run still stands on the server, which would swallow a new one (<c>Player_Melee.cs</c> 99 @95ef426d) and pull him along on any walk. <see cref="SwingHold"/> bounds it.</summary>
    private bool EarlierSwingHolds(IGameSessionView session, double clock)
    {
        if (_phase == Phase.Swing || _swing is not { ServerHolds: true })
        {
            return false;
        }

        if (session.State.Self.Position is { } here)
        {
            _ = EmergencyStep(session, clock, in here);
        }

        return true;
    }

    /// <summary>True while the fight can not end for <paramref name="why"/> yet: the run is told to stop, and its end is awaited, as the server drags him along until then. A run whose target is dead ends by itself.</summary>
    private bool SwingHoldsTheEnd(double clock, string why)
    {
        if (_swing is not { } run || !(SwingUnderWay || run.ServerHolds))
        {
            return false;
        }

        if (!_killed.Contains(run.Target))
        {
            run.Stop(why, clock);
        }

        return true;
    }

    private void EndSwings()
    {
        CountSwings();
        _swing?.Dispose();
        _swing = null;
        SwingNow = null;
    }

    // ------------------------------------------------------------------ one target

    /// <summary>The target was picked: he walks to it where he must, and swings.</summary>
    private ScenarioStatus BeginSwings(IGameSessionView session, double clock, in CellFrame here)
    {
        _ = OnlyACasterDoes(session, "the bolt and its pick, the vulnerability before it, the mana and the stamina dance, the finishing drain, a second bolt in flight");
        (_damageMark, _killMark, _targetKillMark) = (_tally.DamageLinesDealt, _tally.Kills, _tally.TargetKills);
        (_phase, _swingStage, _swingReadyAt) = (Phase.Swing, SwingStage.Ready, clock);
        SayTakenOn(_target);
        NewApproach();
        return SwingReady(session, clock, in here);
    }

    /// <summary>
    /// One frame of the phase. The emergency is read first, as in the wait for a bolt's hit: a kit or a drink goes beside a run, whose end its motion brings (<c>Healer.cs</c> 46-171 @95ef426d), and before a walk or a swing.
    /// </summary>
    private ScenarioStatus SwingStep(IGameSessionView session, double clock, FightWalkStatus walk)
    {
        if (session.State.Self.Position is not { } here)
        {
            return ScenarioStatus.Running;
        }

        if (_swingStage == SwingStage.Arming)
        {
            return ArmingStep(session, clock);
        }

        var saving = EmergencyStep(session, clock, in here);
        if (_swingStage == SwingStage.Swinging)
        {
            if (SwingUnderWay && SwingHand.CarriedInto(session, _swing!.Target, NoGoCells) is not 0 and var cell)
            {
                _swing.Stop($"the next swing would carry him into the cell 0x{cell:X8}, where the walk may not go", clock);
            }

            return SwingUnderWay || _swing is { ServerHolds: true } ? ScenarioStatus.Running : SwingEnded(session, clock);
        }

        if (saving)
        {
            DropApproach("the emergency comes first");
            (_swingStage, _swingReadyAt) = (SwingStage.Ready, clock);
            return ScenarioStatus.Running;
        }

        switch (_swingStage)
        {
            case SwingStage.Walking:
                return ApproachStep(session, clock, in here, walk);
            case SwingStage.Dead:
                return DeadStep(session, clock);
            case SwingStage.Freeing:
                return FreeStep(session, clock);
            default:
                return SwingReady(session, clock, in here);
        }
    }

    private ScenarioStatus SwingReady(IGameSessionView session, double clock, in CellFrame here)
    {
        if (TargetGone(session.State.Objects, _target) || !session.State.Objects.TryGet(_target, out var it))
        {
            return LeaveTarget();
        }

        if (session.Actions.BusyReason is not null)
        {
            _swingReadyAt = clock; // bounded by the Action API's own waits
            return ScenarioStatus.Running;
        }

        if (!SwingHand.StandsFree(session.Actions.Move) && clock - _swingReadyAt < SwingHand.StandSeconds)
        {
            return ScenarioStatus.Running;
        }

        if (!InFightStance(session))
        {
            AskFightStance(session, clock, "a swing needs it");
            return LeaveTarget();
        }

        var wcid = it.Weenie.WeenieClassId;
        if (Reach(session, _target) is { InReach: false } reach)
        {
            if (reach.Gap == SwingGap.Unknown && clock - _swingReadyAt < SwingHand.StandSeconds)
            {
                return ScenarioStatus.Running; // the ground is still loading
            }

            _ = _hand!.ReadsWeapon(session, clock);
            return Approach(session, clock, in here, in reach);
        }

        if (_hand!.ReadsWeapon(session, clock))
        {
            return ScenarioStatus.Running;
        }

        var answer = _swingSide!.Now(session, wcid, clock);
        if (answer is { IsCeiling: false, Choice.DamagePerSecond: <= 0 })
        {
            if (RoleHands.InPackAgainst(session, wcid) is { } better
                && Exchange.Begin(session.State, better, "hands", $"for {it.Weenie.Name}, which nothing in them hurts", AutopilotPlain.WeaponForCreature(better.Name, it.Weenie.Name), wcid))
            {
                _swingStage = SwingStage.Arming;
                return ArmingStep(session, clock);
            }

            return LeaveAlone(session, clock, _target, "no swing of his hurts it", weapon: CombatModeGuard.Read(session.State).Other?.Guid ?? 0);
        }

        SwingNow = answer;
        var request = _hand.Request(session, _target, answer);
        (_swingStage, _swingHeight, _swingCounted) = (SwingStage.Swinging, request.Height, false);
        return _swing!.Start(in request, clock) || SwingUnderWay ? ScenarioStatus.Running : SwingEnded(session, clock);
    }

    /// <summary>The one answer to each end of a run.</summary>
    private ScenarioStatus SwingEnded(IGameSessionView session, double clock)
    {
        var run = _swing!.Report;
        CountSwings();
        if (run.Swings > 0)
        {
            _swingAside.Remove(_target);
            NoteHitByHer(_target);
        }

        switch (_hand!.After(_target, in run))
        {
            case SwingNext.Killed:
                (_swingStage, _deadSince) = (SwingStage.Dead, clock);
                return DeadStep(session, clock);

            case SwingNext.SetAside:
                return LeaveAlone(session, clock, _target, run.Why);

            case SwingNext.Fail:
                return Fail(session, SwingStalled + ": the server did not answer his swings, nor after peace and the stance again: " + run.Why);

            case SwingNext.Free:
                _log.Warn(LogCategory, $"swing: the server did not answer ({run.Why}); recovery: peace, then the stance again, which end an attack on its side (Player_Combat.cs 737, 778)");
                (_swingStage, _swingFree) = (SwingStage.Freeing, session.Actions.SetCombatMode(CombatMode.NonCombat, ActionSource.Automation));
                return ScenarioStatus.Running;

            default:
                return LeaveTarget();
        }
    }

    private ScenarioStatus DeadStep(IGameSessionView session, double clock)
    {
        if (_tally.Kills <= _killMark && clock - _deadSince <= KillNoticeSeconds)
        {
            return ScenarioStatus.Running;
        }

        if (_tally.Kills <= _killMark)
        {
            _log.Warn(LogCategory, $"swing: 0x{_target:X8} died but no notice of the kill came within {KillNoticeSeconds:0.#} s; it is not counted");
        }

        return LeaveTarget();
    }

    private ScenarioStatus FreeStep(IGameSessionView session, double clock)
    {
        if (_swingFree is { IsCompleted: false })
        {
            return ScenarioStatus.Running;
        }

        _swingFree = null;
        AskFightStance(session, clock, "after peace, which ended the attack the server did not answer");
        return LeaveTarget();
    }

    /// <summary>Nothing cuts the exchange, an emergency neither: in the middle of it a hand is empty. It bounds itself (<see cref="HandsRun.MaxSeconds"/>).</summary>
    private ScenarioStatus ArmingStep(IGameSessionView session, double clock)
    {
        if (Exchange.Step(session, clock))
        {
            return ScenarioStatus.Running;
        }

        AskFightStance(session, clock, "after the exchange of his weapon, which is made in peace");
        return LeaveTarget();
    }

    /// <summary>Back to the choice of a target, which may take the same one again.</summary>
    private ScenarioStatus LeaveTarget()
    {
        DropApproach("the choice of a target comes next");
        SwingNow = null;
        _phase = Phase.Choose;
        return ScenarioStatus.Running;
    }

    // ------------------------------------------------------------------ his reach

    /// <summary>The cells the walk may not enter, or null for none.</summary>
    private Func<uint, bool>? NoGoCells => _options.ArenaHere || _ground.NoGo.Count == 0 ? null : _noGoCells ??= cell => _ground.IsNoGo(cell);

    private Func<uint, bool>? _noGoCells;

    private SwingReading Reach(IGameSessionView session, uint guid) => SwingHand.Reach(session, guid, NoGoCells);

    // ------------------------------------------------------------------ the walk to it

    private void NewApproach() => (_approachBest, _approachVainPlans, _approachVainArrivals, _approachPlanAt) = (double.PositiveInfinity, 0, 0, double.NegativeInfinity);

    /// <summary>Walks to where the server swings at the target. The last metres are the server's: it turns and charges him.</summary>
    private ScenarioStatus Approach(IGameSessionView session, double clock, in CellFrame here, in SwingReading reach)
    {
        if (!session.State.Objects.TryGet(_target, out var it) || session.Live.OnServer(it) is not { } at)
        {
            return LeaveAlone(session, clock, _target, "the server has not said where it stands");
        }

        if (_walk is null)
        {
            return LeaveAlone(session, clock, _target, $"it is out of his reach ({reach.Why}) and this fight has no walk");
        }

        if (SwingReach.Read(session, _target).InReach)
        {
            return LeaveAlone(session, clock, _target, reach.Why); // no other place is looked for
        }

        if (SwingReach.StandFor(session, _target) is not { } spot)
        {
            return LeaveAlone(session, clock, _target, $"no floor beside it has a clear line to it ({reach.Why})");
        }

        if (!_options.ArenaHere && _ground.IsNoGo(spot.CellId))
        {
            return LeaveAlone(session, clock, _target, $"the floor beside it is in the cell 0x{spot.CellId:X8}, where the walk may not go");
        }

        if (!_walk.BeginLegBeside(session, clock, in spot, _target, out var leg))
        {
            return LeaveAlone(session, clock, _target, $"no way to it: {_walk.Failure ?? leg}");
        }

        _walks++;
        _approaches++;
        WalkCheckAfter(session, clock);
        (_swingStage, _approachTarget, _approachPlanAt) = (SwingStage.Walking, at, clock);
        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"walking: purpose=swing (to {NameOfTarget(session, _target)} 0x{_target:X8}, {at.ToGlobal().DistanceTo(here.ToGlobal()):0.#} m off: {reach.Why}); {leg}"));
        return ScenarioStatus.Running;
    }

    private ScenarioStatus ApproachStep(IGameSessionView session, double clock, in CellFrame here, FightWalkStatus walk)
    {
        if (TargetGone(session.State.Objects, _target) || !session.State.Objects.TryGet(_target, out var it) || session.Live.OnServer(it) is not { } at)
        {
            return LeaveTarget();
        }

        var reach = Reach(session, _target);
        var moved = at.ToGlobal().DistanceTo(_approachTarget.ToGlobal());
        if (reach.InReach && (walk != FightWalkStatus.Walking || SwingHand.MayStop(in reach, moved)))
        {
            DropApproach("it is in reach");
            (_swingStage, _swingReadyAt) = (SwingStage.Ready, clock);
            return ScenarioStatus.Running;
        }

        if (NearerAttacker(session) is var other and not 0)
        {
            _log.Info(LogCategory, $"swing: the walk to 0x{_target:X8} is dropped: {NameOfTarget(session, other)} 0x{other:X8} attacks him and stands in reach");
            return LeaveTarget();
        }

        if (!_attackers.Exists(a => a.Guid == _target) && LeavesAlone(session, _target))
        {
            _log.Info(LogCategory, $"swing: the walk to 0x{_target:X8} is dropped: with what stands there now it is more than he takes on");
            var left = LeaveTarget();
            _target = 0; // the next choice asks the rule of every creature but the target he has
            return left;
        }

        var metres = at.ToGlobal().DistanceTo(here.ToGlobal());
        if (SwingPatience.ComesNearer(ref _approachBest, metres))
        {
            (_approachVainPlans, _approachVainArrivals) = (0, 0);
        }

        if (walk != FightWalkStatus.Walking)
        {
            return ++_approachVainArrivals >= MaxVainArrivals
                ? LeaveAlone(session, clock, _target, $"he stood beside it {MaxVainArrivals} times and could not swing at it ({reach.Why})")
                : Approach(session, clock, in here, in reach);
        }

        if (!SwingHand.PlansAgain(in reach, moved, metres, clock - _approachPlanAt))
        {
            return ScenarioStatus.Running;
        }

        return ++_approachVainPlans > MaxVainPlans
            ? LeaveAlone(session, clock, _target, "it keeps away from him", moved: true)
            : Approach(session, clock, in here, in reach);
    }

    private void DropApproach(string why)
    {
        if (_phase != Phase.Swing || _swingStage != SwingStage.Walking)
        {
            return;
        }

        _walk?.Abandon();
        _log.Info(LogCategory, $"swing: the walk to 0x{_target:X8} ends: {why}");
    }

    /// <summary>An attacker other than the target that he can swing at from where he stands, or 0.</summary>
    private uint NearerAttacker(IGameSessionView session)
    {
        foreach (var a in _attackers)
        {
            if (a.Guid != _target && !_killed.Contains(a.Guid) && !TargetGone(session.State.Objects, a.Guid) && Reach(session, a.Guid).InReach)
            {
                return a.Guid;
            }
        }

        return 0;
    }

    // ------------------------------------------------------------------ what he leaves alone

    /// <summary>
    /// Sets a creature aside, with the reason in the log, for <see cref="SwingAsideSeconds"/> at most. One out of his reach is looked at again when it stands in his reach or has moved; one in his reach that he could not swing at, when
    /// it or he has moved.
    /// </summary>
    private ScenarioStatus LeaveAlone(IGameSessionView session, double clock, uint guid, string why, bool moved = false, uint weapon = 0)
    {
        var times = moved ? MaxAsidesByPlace : (_swingAside.TryGetValue(guid, out var before) ? before.Times : 0) + 1;
        CellFrame? at = session.State.Objects.TryGet(guid, out var it) ? session.Live.OnServer(it) : null;
        var inReach = SwingReach.Read(session, guid).InReach;
        _swingAside[guid] = new SwingAside(why, at, inReach ? session.State.Self.Position : null, clock + SwingAsideSeconds, times, weapon);
        SwingAsides++;
        var until = weapon != 0 ? "until his hand holds another weapon" : times >= MaxAsidesByPlace && !inReach ? "until it stands in his reach" : inReach ? "until it or he moves" : "until it moves or stands in his reach";
        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"swing: {NameOfTarget(session, guid)} 0x{guid:X8} is set aside: {why}; {until}, or for {SwingAsideSeconds:0} s"));
        return LeaveTarget();
    }

    private bool SwingAsideHolds(IGameSessionView session, uint guid, double clock)
    {
        if (!_swingAside.TryGetValue(guid, out var aside) || clock >= aside.Until)
        {
            return false;
        }

        if (aside.Weapon != 0)
        {
            return RoleHands.InHand(session.State, aside.Weapon);
        }

        var itMoved = session.State.Objects.TryGet(guid, out var it) && session.Live.OnServer(it) is { } at && (aside.At is not { } then || at.ToGlobal().DistanceTo(then.ToGlobal()) > SwingHand.MovedMetres);
        return aside.Him is { } him
            ? !itMoved && session.State.Self.Position is { } here && here.ToGlobal().DistanceTo(him.ToGlobal()) <= SwingHand.MovedMetres
            : !(itMoved && aside.Times < MaxAsidesByPlace) && !Reach(session, guid).InReach;
    }

    /// <summary>Leaves out of the pick what he set aside and, out of his reach, what stands where the walk may not go or far round on foot. The tour goes to those by the way on foot (<see cref="IFightWalk.FarRound"/>).</summary>
    private void ExcludeUnswingable(IGameSessionView session, double clock)
    {
        _farRound.Clear();
        if (!Swings(session) || session.State.Self.Position is not { } here)
        {
            return;
        }

        List<uint>? gone = null;
        foreach (var guid in _swingAside.Keys)
        {
            if (TargetGone(session.State.Objects, guid))
            {
                (gone ??= []).Add(guid);
            }
            else if (SwingAsideHolds(session, guid, clock))
            {
                _pickExcluded.Add(guid);
            }
        }

        gone?.ForEach(guid => _swingAside.Remove(guid));
        if (_options.ArenaHere)
        {
            return;
        }

        var origin = here.ToGlobal();
        foreach (var o in session.State.Objects.All)
        {
            if (!_targetWcids.Contains(o.Weenie.WeenieClassId) || session.Live.OnServer(o) is not { } at || at.ToGlobal().DistanceTo(origin) > _range || _pickExcluded.Contains(o.Guid))
            {
                continue;
            }

            var forbidden = _ground.IsNoGo(at.CellId);
            if (!(forbidden || _walk?.FarRound(here.CellId, at.CellId) == true) || Reach(session, o.Guid).InReach)
            {
                continue;
            }

            _pickExcluded.Add(o.Guid);
            if (!forbidden && _farRound.Add(o.Guid) && _farRoundSeen.Add(o.Guid))
            {
                _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"swing: {o.Name} 0x{o.Guid:X8} in 0x{at.CellId:X8} is {at.ToGlobal().DistanceTo(origin):0.#} m off but far round on foot from 0x{here.CellId:X8}: left to the tour"));
            }
        }
    }

    /// <summary>
    /// Whether he can fight an attacker that stands at <paramref name="at"/>: from where he stands, or by a walk to it. One in a cell the walk may not enter is only swung at from where he stands and where the swing does not carry him in
    /// (<see cref="Reach"/>), since the server charges him at anything farther off (<c>Player_Melee.cs</c> 166-213 @95ef426d).
    /// </summary>
    private bool SwingsAt(IGameSessionView session, double clock, uint guid, in CellFrame at, double distance, out bool inReach)
    {
        inReach = Reach(session, guid).InReach;
        return inReach || (distance <= _range && (_options.ArenaHere || !_ground.IsNoGo(at.CellId)) && !SwingAsideHolds(session, guid, clock));
    }

    /// <summary>Of the attackers he can fight, those he can swing at from where he stands, when there is one (<paramref name="any"/>).</summary>
    private void KeepThoseInReach(IGameSessionView session, bool any)
    {
        if (any && Swings(session))
        {
            _castableAttackers.RemoveAll(a => !Reach(session, a.Guid).InReach);
        }
    }

    /// <summary>True when an attacker stands in his reach and <paramref name="current"/>, which he fought, does not.</summary>
    private bool SwingOutreached(IGameSessionView session, uint current) =>
        Swings(session) && !Reach(session, current).InReach && _castableAttackers.Exists(a => Reach(session, a.Guid).InReach);

    // ------------------------------------------------------------------ what it says of itself

    /// <summary>The creatures set aside, each time counted.</summary>
    public int SwingAsides { get; private set; }

    /// <summary>The runs of swings that ended.</summary>
    public int SwingRuns { get; private set; }

    /// <summary>The swings of the fight, those of the run under way among them.</summary>
    public int SwingsMade => _swingsMade + (_swingCounted ? 0 : _swing?.Report.Swings ?? 0);

    private int _swingsMade;

    /// <summary>How he swings at the target now, or null while he swings at none.</summary>
    internal AttackHeight? SwingsWith => SwingUnderWay ? _swingHeight : null;

    /// <summary>True while he walks up to the target to swing at it.</summary>
    internal bool ClosesIn => _phase == Phase.Swing && _swingStage == SwingStage.Walking;

    /// <summary>Counts the run that is over, once.</summary>
    private void CountSwings()
    {
        if (!_swingCounted)
        {
            SwingRuns++;
            _swingsMade += _swing?.Report.Swings ?? 0;
            _swingCounted = true;
        }
    }

    /// <summary>
    /// What the verdict line says of a fight with swings, and nothing for any other: the hits and their points are the server's notices, which it does not send for a blow that kills (<see cref="FightTally.SwingKills"/>). The stamina is
    /// in <c>stamina_min=</c>.
    /// </summary>
    private string SwingFields() => _swingSide is null ? string.Empty : string.Create(
        CultureInfo.InvariantCulture,
        $" swings={SwingsMade} swing_hits={_tally.SwingHits} swing_evades={_tally.SwingEvades} swing_damage={_tally.SwingDamageDealt} swing_kills={_tally.SwingKills} swing_runs={SwingRuns} swing_asides={SwingAsides} swing_walks={_approaches}");
}
