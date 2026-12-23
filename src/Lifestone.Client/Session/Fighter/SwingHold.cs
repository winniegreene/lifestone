using System.Runtime.CompilerServices;
using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Net.Types;

namespace Lifestone.Client.Session.Fighter;

/// <summary>Where the server's melee attack stands, as its messages tell it.</summary>
internal enum SwingPhase
{
    /// <summary>It holds no target.</summary>
    None,

    /// <summary>Asked, with no sign yet: the server may refuse, or wait for the last swing's refill (Player_Melee.cs:143 @95ef426d).</summary>
    Asked,

    /// <summary>It turns him to the target.</summary>
    Turning,

    /// <summary>It runs him at the target.</summary>
    Charging,

    /// <summary>A swing is under way, which nothing cuts short (Player_Melee.cs:281).</summary>
    Swinging,

    /// <summary>The power bar refills before the next swing.</summary>
    Refill,
}

/// <summary>
/// The melee target the server holds, one for a session. ACE swallows an attack sent meanwhile without an answer (<c>HandleActionTargetedMeleeAttack</c>, Player_Melee.cs:99 @95ef426d), so <see cref="SwingRun"/> asks here before it
/// sends. The hold outlives a run that is dropped in the middle, since the server goes on by itself (docs/hazzard.md, "A run of swings").
/// </summary>
internal sealed class SwingHold
{
    /// <summary>The refill after a swing at full power, in seconds: ACE's wait is the power itself (Player_Melee.cs:367-371).</summary>
    public const double FullRefillSeconds = 1.0;

    /// <summary>The longest turn ACE waits for before a swing, in seconds: half a circle at the human turn speed (<c>Creature.GetRotateDelay</c>, Creature_Navigation.cs:186; the speed is the motion table's, 1.5 radians a second, read in SwingReachDatTests).</summary>
    public const double HalfTurnSeconds = 2.1;

    /// <summary>What a second end message may be late by beyond the server's own wait, in seconds: its tick and the link. Lifestone's own.</summary>
    public const double LateSlackSeconds = 0.25;

    private static readonly ConditionalWeakTable<IGameSessionView, SwingHold> BySession = [];

    private readonly IGameSessionView _session;
    private ActionHandle? _attack;
    private ActionHandle? _cancel;
    private ActionSource _cancelSource;
    private double _cancelledAt = double.NaN;
    private double _refillSeconds;
    private bool _late;
    private double _lateSeconds;
    private double _lateUntil = double.NaN;

    private SwingHold(IGameSessionView session)
    {
        _session = session;
        _ = session.Events.Subscribe<AttackChanged>(OnAttack);
        _ = session.Events.Subscribe<ObjectMotionChanged>(OnMotion);
        _ = session.Events.Subscribe<ChatReceived>(OnChat);
    }

    /// <summary>True from a send until the message that ends it: 0x01A7 with a code other than 0.</summary>
    public bool Held { get; private set; }

    /// <summary>The target of the last send.</summary>
    public uint Target { get; private set; }

    /// <summary>Where the attack stands.</summary>
    public SwingPhase Phase { get; private set; }

    /// <summary>The swings the server began for the last send.</summary>
    public int Swings { get; private set; }

    /// <summary>The messages that told of the last send; a number that stands still is a silent server.</summary>
    public int Signs { get; private set; }

    /// <summary>True when the server ended the last send by its message.</summary>
    public bool Answered { get; private set; }

    /// <summary>The error the server named before it ended the last send (0x028A goes out before <c>OnAttackDone</c>), or 0.</summary>
    public uint Error { get; private set; }

    /// <summary>Why the last send never went on the wire, or null.</summary>
    public string? Unsent { get; private set; }

    /// <summary>The hold of <paramref name="session"/>.</summary>
    public static SwingHold Of(IGameSessionView session) => BySession.GetValue(session, static s => new SwingHold(s));

    /// <summary>An attack was asked for: the server holds its target from now on.</summary>
    /// <param name="attack">The attack's handle.</param>
    /// <param name="target">Its target.</param>
    /// <param name="power">Its power, 0 to 1.</param>
    public void Ask(ActionHandle attack, uint target, float power)
    {
        _attack = attack;
        _cancel = null;
        _cancelledAt = double.NaN;
        _refillSeconds = power * FullRefillSeconds;
        Target = target;
        Phase = SwingPhase.Asked;
        Swings = 0;
        Signs = 0;
        Answered = false;
        Error = 0;
        Unsent = null;
        Held = true;
    }

    /// <summary>
    /// Asks the server to let go, once: ACE does so at once, or at the end of a swing (<c>HandleActionCancelAttack</c>, Player_Melee.cs:243-253). An attack that still waits its turn is withdrawn instead. A cancel that never went out
    /// (the kill switch came between) goes again as the host's.
    /// </summary>
    public void Cancel()
    {
        var source = HuntScenario.CancelSource(_session);
        if (!Held || (_cancel is { } cancel && !(NeverSent(cancel) && source != _cancelSource)))
        {
            return;
        }

        if (_attack is { SentAt: null } waiting && _session.Actions.Withdraw(waiting, "the swing is not wanted any more"))
        {
            LetGo("withdrawn before it was sent");
            return;
        }

        _cancelSource = source;
        _cancel = _session.Actions.CancelAttack(source);
    }

    /// <summary>
    /// Brings the hold up to <paramref name="now"/>. It lets go of an attack that never went out, and of a target when a cancel had no answer for <see cref="ActionPolicy.CancelAttackSeconds"/>: ACE always answers one for a target it
    /// holds, so by then it holds none.
    /// </summary>
    /// <param name="now">The session's time, in seconds.</param>
    public void Settle(double now)
    {
        if (Held && _attack is { } attack && NeverSent(attack))
        {
            LetGo(attack.Outcome is { Detail: { } detail } outcome ? $"{outcome.Kind}: {detail}" : $"{attack.Outcome?.Kind}");
        }

        if (Held && _cancel is { } cancel)
        {
            if (NeverSent(cancel))
            {
                Cancel();
            }

            // A cancel waits behind an attack without an answer, up to that one's own time limit: the wait counts from the wire.
            if (double.IsNaN(_cancelledAt) && (cancel.SentAt is not null || cancel.IsCompleted))
            {
                _cancelledAt = now;
            }

            if (now - _cancelledAt >= ActionPolicy.CancelAttackSeconds)
            {
                Held = false;
                Phase = SwingPhase.None;
            }
        }

        if (_late && double.IsNaN(_lateUntil))
        {
            _lateUntil = now + _lateSeconds;
        }
    }

    /// <summary>
    /// How long the next attack must still wait for a second end message, in seconds, or 0. A cancel ends the attack at once while the server's next step still waits (a refill, a turn). That step then finds no target and calls
    /// <c>OnAttackDone</c> once more (Player_Melee.cs:262-266).
    /// </summary>
    /// <param name="now">The session's time, in seconds.</param>
    public double LateEndIn(double now) => _late && now < _lateUntil ? _lateUntil - now : 0;

    private static bool NeverSent(ActionHandle handle) => handle is { IsCompleted: true, SentAt: null };

    private void LetGo(string unsent)
    {
        Held = false;
        Phase = SwingPhase.None;
        Unsent = unsent;
    }

    private void OnAttack(in AttackChanged e)
    {
        if (e.State == AttackSequenceState.Done)
        {
            OnEnd();
        }
        else if (Held)
        {
            Swings = e.Swings; // a send goes out only when no sequence is active, so the sequence is this send's own
            Take(e.State == AttackSequenceState.SwingOver ? SwingPhase.Refill : SwingPhase.Swinging);
        }
    }

    private void OnMotion(in ObjectMotionChanged e)
    {
        if (!Held || !e.IsSelf)
        {
            return;
        }

        if (e.Motion.MovementType == MovementType.MoveToObject && e.Motion.MoveTo?.TargetGuid == Target)
        {
            Take(SwingPhase.Charging);
        }
        else if (e.Motion.MovementType == MovementType.TurnToObject && e.Motion.TurnTo?.TargetGuid == Target)
        {
            Take(SwingPhase.Turning);
        }
    }

    private void OnChat(in ChatReceived e)
    {
        if (Held && e.Line.Kind == ChatKind.WeenieError)
        {
            Error = e.Line.ChatType;
        }
    }

    /// <summary>The server took the attack, so no second end message of the one before can come any more: its next step stops at the server's new sequence number (Player_Melee.cs:259).</summary>
    private void Take(SwingPhase phase)
    {
        Phase = phase;
        Signs++;
        _late = false;
    }

    private void OnEnd()
    {
        if (_late && (!Held || (Phase == SwingPhase.Asked && Error == 0)))
        {
            _late = false; // the second end of the attack before: it says nothing of the one asked since
            return;
        }

        if (!Held)
        {
            return;
        }

        _late = _cancel?.SentAt is not null && Phase is SwingPhase.Refill or SwingPhase.Turning or SwingPhase.Asked;
        _lateSeconds = LateSlackSeconds + (Phase == SwingPhase.Refill ? _refillSeconds : HalfTurnSeconds);
        _lateUntil = double.NaN;
        Answered = true;
        Held = false;
        Phase = SwingPhase.None;
    }
}
