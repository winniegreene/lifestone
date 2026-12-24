using System.Globalization;
using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.World;
using Lifestone.Data.Motion;
using Lifestone.Data.Physics;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>
/// The fight of a role that swings (<see cref="RoleAttack.Swing"/>): the walk to a creature, the run of swings at it (<see cref="SwingRun"/>) and what each end of a run leads to. Who is fought, the loot, the rests and the walks
/// between fights are every role's. docs/hazzard.md, "How he fights".
/// </summary>
public sealed partial class FightScenario
{
    /// <summary>The wait for the appraisal of a weapon whose figures are not known, in seconds. Then he swings as he can (<see cref="SwingWithout"/>).</summary>
    private const double SwingReadSeconds = 3;

    /// <summary>The wait for his body to stand after a walk was dropped, in seconds. The server does not begin a swing for one that walks.</summary>
    private const double BodyStandsSeconds = 3;

    /// <summary>How far the target may move before the way to it is planned again, in metres, or as a share of what is left between them (<see cref="ApproachMovedShare"/>) where that is more.</summary>
    private const float ApproachMovedMetres = 1;

    /// <summary>See <see cref="ApproachMovedMetres"/>. He stands for each plan, and far off the way to its old place is the way to its new one but for the last of it.</summary>
    private const float ApproachMovedShare = 0.25f;

    /// <summary>The movement of the target since the last plan under which it counts as standing, in metres.</summary>
    private const float ApproachStillMetres = 0.2f;

    /// <summary>The least time between two plans of the way to a target that moves, in seconds.</summary>
    private const double ApproachPlanSeconds = 0.5;

    /// <summary>The plans in a row that may bring him no nearer to a target that moves away.</summary>
    private const int MaxVainPlans = 8;

    /// <summary>The ways in a row that may end where he can not swing at the target.</summary>
    private const int MaxVainArrivals = 3;

    /// <summary>The runs in a row on one target that may end without a swing.</summary>
    private const int MaxSwinglessRuns = 2;

    /// <summary>The seconds a creature is set aside when nothing changes before.</summary>
    private const double SwingAsideSeconds = 120;

    /// <summary>The times in a row a creature may be set aside without a swing at it before its own moves no longer bring it back.</summary>
    private const int MaxAsidesByPlace = 3;

    /// <summary>How far apart the cells are read on the way a swing carries him, in metres.</summary>
    private const float GlideStepMetres = 0.5f;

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
    }

    /// <summary>A creature he does not go to for now.</summary>
    /// <param name="Why">Why, in words.</param>
    /// <param name="At">Where it stood.</param>
    /// <param name="Him">Where he stood, when it was in his reach then.</param>
    /// <param name="Until">When he looks at it again though nothing changed.</param>
    /// <param name="Times">How often in a row it was set aside without a swing at it.</param>
    private sealed record SwingAside(string Why, CellFrame? At, CellFrame? Him, double Until, int Times);

    private readonly HashSet<string> _passedOver = new(StringComparer.Ordinal);
    private readonly Dictionary<uint, SwingAside> _swingAside = [];
    private readonly HashSet<uint> _weaponsAsked = [];
    private SwingRun? _swing;
    private SwingSide? _swingSide;
    private SwingStage _swingStage;
    private uint _swingGuid;
    private AttackHeight _swingHeight;
    private bool _swingCounted = true;
    private int _swinglessRuns;
    private int _swingStalls;
    private bool _swingWithoutSaid;
    private double _swingReadyAt = double.NaN;
    private IdentifyHandle? _weaponAsk;
    private double _weaponAskAt;
    private bool _weaponNeeded;
    private ActionHandle? _swingFree;
    private int _approaches;
    private readonly HashSet<uint> _farRound = []; // what the pick leaves to the tour now
    private readonly HashSet<uint> _farRoundSeen = []; // each named once
    private CellFrame _approachTarget;
    private double _approachPlanAt = double.NegativeInfinity;
    private double _approachBest;
    private int _approachVainPlans;
    private int _approachVainArrivals;

    /// <summary>What <see cref="SwingChoice"/> answered for the creature he swings at, or null while he swings at none: then only the last of his stamina calls for a drink, as nothing says how many swings are left.</summary>
    internal SwingAnswer? SwingNow { get; set; }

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

    private ScenarioStatus BeginSwinging(IGameSessionView session, double clock)
    {
        _level = -1; // no bolt is in hand
        _range = (float)session.State.Policy.Swings.SearchMetres;
        (_refreshArmed, _leaveHorizon) = (false, double.NaN); // asked for before the first step, when the role was not read yet
        _swingSide = new SwingSide(session.Dats, _log);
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
        if (_target != _swingGuid)
        {
            (_swingGuid, _swinglessRuns) = (_target, 0);
        }

        (_damageMark, _killMark, _targetKillMark) = (_tally.DamageLinesDealt, _tally.Kills, _tally.TargetKills);
        (_phase, _swingStage, _swingReadyAt) = (Phase.Swing, SwingStage.Ready, clock);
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

        var saving = EmergencyStep(session, clock, in here);
        if (_swingStage == SwingStage.Swinging)
        {
            if (SwingUnderWay && CarriedInto(session, in here, _swing!.Target) is not 0 and var cell)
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

        if (session.Actions.Move is { } body && (body.AutomationHeld > 0 || body.ServerMoving == true) && clock - _swingReadyAt < BodyStandsSeconds)
        {
            return ScenarioStatus.Running;
        }

        if (!InFightStance(session))
        {
            AskFightStance(session, clock, "a swing needs it");
            return LeaveTarget(keep: true);
        }

        var wcid = it.Weenie.WeenieClassId;
        if (Reach(session, _target) is { InReach: false } reach)
        {
            if (reach.Gap == SwingGap.Unknown && clock - _swingReadyAt < BodyStandsSeconds)
            {
                return ScenarioStatus.Running; // the ground is still loading
            }

            ReadWeapon(session, clock);
            return Approach(session, clock, in here, in reach);
        }

        if (ReadWeapon(session, clock))
        {
            return ScenarioStatus.Running;
        }

        var answer = _swingSide!.Now(session, wcid, clock);
        if (answer is { IsCeiling: false, Choice.DamagePerSecond: <= 0 })
        {
            return LeaveAlone(session, clock, _target, "no swing of his hurts it");
        }

        SwingNow = answer;
        var request = answer.Choice is { } swing ? new SwingRequest(_target, swing.Height, swing.Power) : SwingWithout(session, answer);
        (_swingStage, _swingHeight, _swingCounted) = (SwingStage.Swinging, request.Height, false);
        return _swing!.Start(in request, clock) || SwingUnderWay ? ScenarioStatus.Running : SwingEnded(session, clock);
    }

    /// <summary>
    /// The swing when none can be worked out: one at the middle with half the bar, or an empty one without stamina, as the server reads it then (<c>Player_Melee.PowerLevel</c>, Player_Melee.cs 32 @95ef426d). A creature on him is not
    /// left to hit him unanswered.
    /// </summary>
    private SwingRequest SwingWithout(IGameSessionView session, SwingAnswer answer)
    {
        if (!_swingWithoutSaid)
        {
            _swingWithoutSaid = true;
            _log.Warn(LogCategory, $"TODO(swing-no-choice): which swing is best is not known here ({answer.Why} {string.Join("; ", answer.Unknown)}): he swings at the middle with half the bar");
        }

        var spent = session.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxStamina, out var stamina, out _) && stamina == 0;
        return new SwingRequest(_target, AttackHeight.Medium, spent ? 0 : HuntScenario.AttackBar);
    }

    /// <summary>Has the weapon in his hand appraised where its figures are wanting, each weapon once a fight. True while a swing waits for the answer.</summary>
    private bool ReadWeapon(IGameSessionView session, double clock)
    {
        if (_weaponAsk is null && WeaponInHand(session) is var guid and not 0 && !_weaponsAsked.Contains(guid) && SwingSheetLive.Of(session.State, session.SkillTable).Reading is var reading and not WeaponReading.Enough)
        {
            _weaponsAsked.Add(guid);
            (_weaponAsk, _weaponAskAt, _weaponNeeded) = (session.Actions.Identify(guid, ActionSource.Automation), clock, reading == WeaponReading.Needed);
        }

        if (_weaponAsk is { } ask && (ask.IsCompleted || clock - _weaponAskAt >= SwingReadSeconds))
        {
            _weaponAsk = null;
        }

        return _weaponAsk is not null && _weaponNeeded;
    }

    private static uint WeaponInHand(IGameSessionView session)
    {
        foreach (var held in session.State.Self.Inventory.Equipped)
        {
            if ((held.Location & (uint)(EquipMask.MeleeWeapon | EquipMask.TwoHanded)) != 0)
            {
                return held.Guid;
            }
        }

        return 0;
    }

    /// <summary>The one answer to each end of a run.</summary>
    private ScenarioStatus SwingEnded(IGameSessionView session, double clock)
    {
        var run = _swing!.Report;
        CountSwings();
        if (run.Swings > 0)
        {
            (_swinglessRuns, _swingStalls) = (0, 0);
            _swingAside.Remove(_target);
            NoteHitByHer(_target);
        }

        var vain = run is { Swings: 0, End: SwingEnd.OutOfReach or SwingEnd.NotCarriedOut } && ++_swinglessRuns >= MaxSwinglessRuns;
        if (vain || run.End == SwingEnd.Refused)
        {
            return LeaveAlone(session, clock, _target, run.Why);
        }

        switch (run.End)
        {
            case SwingEnd.Killed:
                (_swingStage, _deadSince) = (SwingStage.Dead, clock);
                return DeadStep(session, clock);

            case SwingEnd.Stalled when _swingStalls++ > 0:
                return Fail(session, SwingStalled + ": the server did not answer his swings, nor after peace and the stance again: " + run.Why);

            case SwingEnd.Stalled:
                _log.Warn(LogCategory, $"swing: the server did not answer ({run.Why}); recovery: peace, then the stance again, which end an attack on its side (Player_Combat.cs 737, 778)");
                (_swingStage, _swingFree) = (SwingStage.Freeing, session.Actions.SetCombatMode(CombatMode.NonCombat, ActionSource.Automation));
                return ScenarioStatus.Running;

            default:
                return LeaveTarget(keep: run.End != SwingEnd.TargetGone);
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
        return LeaveTarget(keep: true);
    }

    /// <summary>Back to the choice of a target. <paramref name="keep"/>: the target still stands, and the choice may take it again.</summary>
    private ScenarioStatus LeaveTarget(bool keep = false)
    {
        DropApproach("the choice of a target comes next");
        if (!keep)
        {
            SwingNow = null;
        }

        _phase = Phase.Choose;
        return ScenarioStatus.Running;
    }

    // ------------------------------------------------------------------ his reach

    /// <summary><see cref="SwingReach.Read"/>, and no line where a swing would carry him into a cell the walk may not enter (<see cref="CarriedInto"/>).</summary>
    private SwingReading Reach(IGameSessionView session, uint guid)
    {
        var reach = SwingReach.Read(session, guid);
        return reach.InReach && (session.Actions.Move?.BodyPosition ?? session.State.Self.Position) is { } here && CarriedInto(session, in here, guid) is not 0 and var cell
            ? reach with { Gap = SwingGap.NoLine, Why = string.Create(CultureInfo.InvariantCulture, $"it is {reach.Metres:0.0} m away, and a swing would carry him into the cell 0x{cell:X8}, where the walk may not go") }
            : reach;
    }

    /// <summary>
    /// The first cell the walk may not enter on the way a swing at <paramref name="guid"/> carries him from <paramref name="here"/>, or 0. The motion of a swing names its target to stick to (<c>Player_Melee.DoSwingMotion</c>,
    /// Player_Melee.cs 420 @95ef426d), and the client's own body then glides to it, up to <see cref="StickyManager.StickyGap"/> from touching.
    /// </summary>
    private uint CarriedInto(IGameSessionView session, in CellFrame here, uint guid)
    {
        if (_options.ArenaHere || _ground.NoGo.Count == 0 || session.Actions.Shots is not { } shots || !session.State.Objects.TryGet(guid, out var it) || StandsAt(session, it) is not { } at
            || !session.State.Objects.TryGet(session.State.Self.Guid, out var self) || shots.Body(self) is not { } mine || shots.Body(it) is not { } its)
        {
            return 0;
        }

        var way = here.GetOffset(at);
        var level = new Vector2(way.X, way.Y);
        var metres = level.Length();
        for (var gone = metres - mine.Radius - its.Radius - StickyManager.StickyGap; gone > 0; gone -= GlideStepMetres)
        {
            var place = here with { Frame = here.Frame with { Origin = here.Origin + (way * (gone / metres)) } };
            if (shots.FloorUnder(session, in place) is { } floor && _ground.IsNoGo(floor.CellId))
            {
                return floor.CellId;
            }
        }

        return 0;
    }

    // ------------------------------------------------------------------ the walk to it

    private void NewApproach() => (_approachBest, _approachVainPlans, _approachVainArrivals, _approachPlanAt) = (double.PositiveInfinity, 0, 0, double.NegativeInfinity);

    /// <summary>Walks to where the server swings at the target. The last metres are the server's: it turns and charges him.</summary>
    private ScenarioStatus Approach(IGameSessionView session, double clock, in CellFrame here, in SwingReading reach)
    {
        if (!session.State.Objects.TryGet(_target, out var it) || StandsAt(session, it) is not { } at)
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
        if (TargetGone(session.State.Objects, _target) || !session.State.Objects.TryGet(_target, out var it) || StandsAt(session, it) is not { } at)
        {
            return LeaveTarget();
        }

        // One that moves is out of reach again by the time he stands, so he goes on to the standing place.
        var reach = Reach(session, _target);
        var moved = at.ToGlobal().DistanceTo(_approachTarget.ToGlobal());
        if (reach.InReach && (walk != FightWalkStatus.Walking || reach.Metres <= SwingReach.StandMetres || moved <= ApproachStillMetres))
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

        var metres = at.ToGlobal().DistanceTo(here.ToGlobal());
        if (metres < _approachBest - ApproachMovedMetres)
        {
            (_approachBest, _approachVainPlans, _approachVainArrivals) = (metres, 0, 0);
        }

        if (walk != FightWalkStatus.Walking)
        {
            return ++_approachVainArrivals >= MaxVainArrivals
                ? LeaveAlone(session, clock, _target, $"he stood beside it {MaxVainArrivals} times and could not swing at it ({reach.Why})")
                : Approach(session, clock, in here, in reach);
        }

        if (reach.InReach || clock - _approachPlanAt < ApproachPlanSeconds || moved <= Math.Max(ApproachMovedMetres, ApproachMovedShare * metres))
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
    private ScenarioStatus LeaveAlone(IGameSessionView session, double clock, uint guid, string why, bool moved = false)
    {
        var times = moved ? MaxAsidesByPlace : (_swingAside.TryGetValue(guid, out var before) ? before.Times : 0) + 1;
        CellFrame? at = session.State.Objects.TryGet(guid, out var it) ? StandsAt(session, it) : null;
        var inReach = SwingReach.Read(session, guid).InReach;
        _swingAside[guid] = new SwingAside(why, at, inReach ? session.State.Self.Position : null, clock + SwingAsideSeconds, times);
        SwingAsides++;
        var until = times >= MaxAsidesByPlace && !inReach ? "until it stands in his reach" : inReach ? "until it or he moves" : "until it moves or stands in his reach";
        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"swing: {NameOfTarget(session, guid)} 0x{guid:X8} is set aside: {why}; {until}, or for {SwingAsideSeconds:0} s"));
        return LeaveTarget();
    }

    private bool SwingAsideHolds(IGameSessionView session, uint guid, double clock)
    {
        if (!_swingAside.TryGetValue(guid, out var aside) || clock >= aside.Until)
        {
            return false;
        }

        var itMoved = session.State.Objects.TryGet(guid, out var it) && StandsAt(session, it) is { } at && (aside.At is not { } then || at.ToGlobal().DistanceTo(then.ToGlobal()) > ApproachMovedMetres);
        return aside.Him is { } him
            ? !itMoved && session.State.Self.Position is { } here && here.ToGlobal().DistanceTo(him.ToGlobal()) <= ApproachMovedMetres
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
            if (!_targetWcids.Contains(o.Weenie.WeenieClassId) || StandsAt(session, o) is not { } at || at.ToGlobal().DistanceTo(origin) > _range || _pickExcluded.Contains(o.Guid))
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
