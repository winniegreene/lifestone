using System.Globalization;
using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.World;
using Lifestone.Data.Motion;
using Lifestone.Data.Physics;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Fighter;

/// <summary>What the end of a run of swings leads to (<see cref="SwingHand.After"/>).</summary>
internal enum SwingNext
{
    /// <summary>The choice of a target comes next, and the same one may be swung at again.</summary>
    LookAgain,

    /// <summary>The target fell to his blow.</summary>
    Killed,

    /// <summary>The target is left alone, for the reason the run gives.</summary>
    SetAside,

    /// <summary>The server did not answer: peace and the stance again, which end an attack on its side (<c>Player_Combat.cs</c> 737, 778 @95ef426d).</summary>
    Free,

    /// <summary>It did not answer after that either: the fight fails as <see cref="FightScenario.SwingStalled"/>.</summary>
    Fail,
}

/// <summary>
/// What a fight does round its runs of swings (<see cref="SwingRun"/>): it has the weapon in his hand read, makes a swing of the choice's answer and says what the end of a run leads to. docs/hazzard.md, "How he fights".
/// </summary>
/// <param name="log">Where it says what is not known.</param>
/// <param name="category">The fight's log category.</param>
internal sealed class SwingHand(ILogSink log, string category)
{
    /// <summary>The wait for the appraisal of a weapon whose figures are not known, in seconds. Then he swings as he can (<see cref="Request"/>).</summary>
    public const double ReadSeconds = 3;

    /// <summary>How far a target may move before the way to it is planned again, in metres, or as a share of what is left between them (<see cref="MovedShare"/>) where that is more.</summary>
    public const float MovedMetres = 1;

    /// <summary>The wait for his body to stand after a walk was dropped, in seconds. The server does not begin a swing for one that walks.</summary>
    public const double StandSeconds = 3;

    /// <summary>True when his body is free for a swing: his feet are on the ground, no key of a walk is held and the server does not move him. A run of swings begins with nothing less (<see cref="SwingRun"/>).</summary>
    public static bool StandsFree(MoveIntents? move) => move is not ({ InTheAir: true } or { AutomationHeld: > 0 } or { ServerMoving: true });

    /// <summary>The runs in a row on one target that may end without a swing.</summary>
    private const int MaxSwinglessRuns = 2;

    /// <summary>See <see cref="MovedMetres"/>. He stands for each plan, and far off the way to its old place is the way to its new one but for the last of it.</summary>
    private const float MovedShare = 0.25f;

    /// <summary>The movement of the target since the last plan under which it counts as standing, in metres.</summary>
    private const float StillMetres = 0.2f;

    /// <summary>The least time between two plans of the way to a target that moves, in seconds.</summary>
    private const double PlanSeconds = 0.5;

    /// <summary>How far apart the cells are read on the way a swing carries him, in metres.</summary>
    private const float GlideStepMetres = 0.5f;

    private readonly HashSet<uint> _asked = [];
    private IdentifyHandle? _ask;
    private double _askAt;
    private bool _needed;
    private bool _withoutSaid;
    private uint _target;
    private int _swingless;
    private int _stalls;

    /// <summary>Has the weapon in his hand appraised where its figures are wanting (<see cref="WeaponReading"/>), each weapon once. True while a swing waits for the answer.</summary>
    /// <param name="session">The session.</param>
    /// <param name="now">The session's time, in seconds.</param>
    public bool ReadsWeapon(IGameSessionView session, double now)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (_ask is null && WeaponIn(session) is var guid and not 0 && !_asked.Contains(guid) && SwingSheetLive.Of(session.State, session.SkillTable).Reading is var reading and not WeaponReading.Enough)
        {
            _asked.Add(guid);
            (_ask, _askAt, _needed) = (session.Actions.Identify(guid, ActionSource.Automation), now, reading == WeaponReading.Needed);
        }

        if (_ask is { } ask && (ask.IsCompleted || now - _askAt >= ReadSeconds))
        {
            _ask = null;
        }

        return _ask is not null && _needed;
    }

    /// <summary>
    /// The swing <paramref name="answer"/> asks for. When none can be worked out: one at the middle with half the bar, or an empty one without stamina, as the server reads it then (<c>Player_Melee.PowerLevel</c>, Player_Melee.cs 32
    /// @95ef426d). A creature on him is not left to hit him unanswered.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="target">The creature.</param>
    /// <param name="answer">What <see cref="SwingChoice"/> says of it.</param>
    public SwingRequest Request(IGameSessionView session, uint target, SwingAnswer answer)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(answer);
        if (answer.Choice is { } swing)
        {
            return new SwingRequest(target, swing.Height, swing.Power);
        }

        if (!_withoutSaid)
        {
            _withoutSaid = true;
            log.Warn(category, $"TODO(swing-no-choice): which swing is best is not known here ({answer.Why} {string.Join("; ", answer.Unknown)}): he swings at the middle with half the bar");
        }

        var spent = session.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxStamina, out var stamina, out _) && stamina == 0;
        return new SwingRequest(target, AttackHeight.Medium, spent ? 0 : HuntScenario.AttackBar);
    }

    /// <summary>The one answer to each end of a run.</summary>
    /// <param name="target">The creature of the run.</param>
    /// <param name="run">The run's report.</param>
    public SwingNext After(uint target, in SwingReport run)
    {
        if (target != _target)
        {
            (_target, _swingless) = (target, 0);
        }

        if (run.Swings > 0)
        {
            (_swingless, _stalls) = (0, 0);
        }

        return run.End switch
        {
            SwingEnd.Killed => SwingNext.Killed,
            SwingEnd.Refused => SwingNext.SetAside,
            SwingEnd.OutOfReach or SwingEnd.NotCarriedOut when run.Swings == 0 && ++_swingless >= MaxSwinglessRuns => SwingNext.SetAside,
            SwingEnd.Stalled => _stalls++ > 0 ? SwingNext.Fail : SwingNext.Free,
            _ => SwingNext.LookAgain,
        };
    }

    /// <summary>
    /// <see cref="SwingReach.Read"/>, and no line where a swing would carry him into a cell the walk may not enter. The motion of a swing names its target to stick to (<c>Player_Melee.DoSwingMotion</c>, Player_Melee.cs 420 @95ef426d), and
    /// the client's own body then glides to it, up to <see cref="StickyManager.StickyGap"/> from touching.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="target">The creature.</param>
    /// <param name="noGo">The cells the walk may not enter, or null for none.</param>
    public static SwingReading Reach(IGameSessionView session, uint target, Func<uint, bool>? noGo)
    {
        ArgumentNullException.ThrowIfNull(session);
        var reach = SwingReach.Read(session, target);
        return reach.InReach && CarriedInto(session, target, noGo) is not 0 and var cell
            ? reach with { Gap = SwingGap.NoLine, Why = string.Create(CultureInfo.InvariantCulture, $"it is {reach.Metres:0.0} m away, and a swing would carry him into the cell 0x{cell:X8}, where the walk may not go") }
            : reach;
    }

    /// <summary>The first cell the walk may not enter on the way a swing at <paramref name="target"/> carries him from where his body stands, or 0 (<see cref="Reach"/>).</summary>
    /// <param name="session">The session.</param>
    /// <param name="target">The creature.</param>
    /// <param name="noGo">The cells the walk may not enter, or null for none.</param>
    public static uint CarriedInto(IGameSessionView session, uint target, Func<uint, bool>? noGo)
    {
        ArgumentNullException.ThrowIfNull(session);
        return noGo is not null && (session.Actions.Move?.BodyPosition ?? session.State.Self.Position) is { } here ? CarriedFrom(session, in here, target, noGo) : 0;
    }

    /// <summary>The same as if he stood at <paramref name="here"/>.</summary>
    /// <param name="session">The session.</param>
    /// <param name="here">The place.</param>
    /// <param name="target">The creature.</param>
    /// <param name="noGo">The cells the walk may not enter, or null for none.</param>
    public static uint CarriedFrom(IGameSessionView session, in CellFrame here, uint target, Func<uint, bool>? noGo)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (noGo is null || session.Actions.Shots is not { } shots || !session.State.Objects.TryGet(target, out var it) || (session.Live.OnServer(it) ?? it.Position) is not { } at
            || !session.State.Objects.TryGet(session.State.Self.Guid, out var self) || shots.Body(self) is not { } mine || shots.Body(it) is not { } its)
        {
            return 0;
        }

        var way = here.GetOffset(at);
        var metres = new Vector2(way.X, way.Y).Length();
        for (var gone = metres - mine.Radius - its.Radius - StickyManager.StickyGap; gone > 0; gone -= GlideStepMetres)
        {
            var place = here with { Frame = here.Frame with { Origin = here.Origin + (way * (gone / metres)) } };
            if (shots.FloorUnder(session, in place) is { } floor && noGo(floor.CellId))
            {
                return floor.CellId;
            }
        }

        return 0;
    }

    /// <summary>True when the walk up to a creature may end: he can swing at it, and it is near or stands. One that moves farther off is out of his reach again by the time he stands.</summary>
    /// <param name="reach">Its reach now (<see cref="Reach"/>).</param>
    /// <param name="moved">How far it moved since the way to it was planned, in metres.</param>
    public static bool MayStop(in SwingReading reach, double moved) => reach.InReach && (reach.Metres <= SwingReach.StandMetres || moved <= StillMetres);

    /// <summary>True when the way to a creature that moved is planned again. One in his reach is not: he goes on to the place he walks to, or swings (<see cref="MayStop"/>).</summary>
    /// <param name="reach">Its reach now (<see cref="Reach"/>).</param>
    /// <param name="moved">How far it moved since the way to it was planned, in metres.</param>
    /// <param name="metres">What is left between the two, in metres.</param>
    /// <param name="since">The time since that plan, in seconds.</param>
    public static bool PlansAgain(in SwingReading reach, double moved, double metres, double since) => !reach.InReach && since >= PlanSeconds && moved > Math.Max(MovedMetres, MovedShare * metres);

    private static uint WeaponIn(IGameSessionView session)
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
}
