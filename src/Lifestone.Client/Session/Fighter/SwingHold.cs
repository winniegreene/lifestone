using System.Runtime.CompilerServices;
using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Data.Physics;
using Lifestone.Data.World;
using Lifestone.Net.Types;

namespace Lifestone.Client.Session.Fighter;

/// <summary>Where the server's melee attack stands, as its messages tell it.</summary>
internal enum SwingPhase
{
    /// <summary>It holds no target.</summary>
    None,

    /// <summary>Asked, with no sign yet: the server may refuse, or wait for the last swing's refill (Player_Melee.cs:144 @95ef426d).</summary>
    Asked,

    /// <summary>It turns him to the target.</summary>
    Turning,

    /// <summary>It runs him at the target.</summary>
    Charging,

    /// <summary>A swing is under way, which nothing cuts short (Player_Melee.cs:282).</summary>
    Swinging,

    /// <summary>The power bar refills before the next swing.</summary>
    Refill,
}

/// <summary>One attack asked of the server and what its messages told of it. <see cref="SwingHold"/> writes it, and the run that asked for it reads it.</summary>
/// <param name="target">Its target.</param>
internal sealed class SwingAsk(uint target)
{
    /// <summary>Its target.</summary>
    public uint Target { get; } = target;

    /// <summary>True from the send until the message that ends it: 0x01A7 with a code other than 0.</summary>
    public bool Held { get; internal set; } = true;

    /// <summary>Where it stands.</summary>
    public SwingPhase Phase { get; internal set; } = SwingPhase.Asked;

    /// <summary>The swings the server began for it.</summary>
    public int Swings { get; internal set; }

    /// <summary>The messages that told of it; a number that stands still is a silent server.</summary>
    public int Signs { get; internal set; }

    /// <summary>True when the server ended it by its message.</summary>
    public bool Answered { get; internal set; }

    /// <summary>The error the server named before it ended it (0x028A goes out before <c>OnAttackDone</c>), or 0.</summary>
    public uint Error { get; internal set; }

    /// <summary>Why it never went on the wire, or null.</summary>
    public string? Unsent { get; internal set; }

    /// <summary>True when he left the world meanwhile: the server forgot it with him.</summary>
    public bool LeftWorld { get; internal set; }

    /// <summary>The server holds its target no more.</summary>
    internal void LetGo() => (Held, Phase) = (false, SwingPhase.None);
}

/// <summary>
/// The melee target the server holds, one for a session. ACE swallows an attack sent meanwhile without an answer (<c>HandleActionTargetedMeleeAttack</c>, Player_Melee.cs:99 @95ef426d), so <see cref="SwingRun"/> asks here before it
/// sends. The hold outlives a run that is dropped in the middle, since the server goes on by itself (docs/hazzard.md, "A run of swings").
/// </summary>
internal sealed class SwingHold
{
    /// <summary>The refill after a swing at full power, in seconds: ACE's wait is the power itself (Player_Melee.cs:366-371).</summary>
    public const double FullRefillSeconds = 1.0;

    /// <summary>
    /// The longest turn ACE waits for before a swing, in seconds: half a circle at the human turn speed (<c>Creature.GetRotateDelay</c>, Creature_Navigation.cs:186), which a player does in two thirds of the time
    /// (<c>Player.GetRotateDelay</c>, Player_Location.cs:801-804). The speed is the motion table's, 1.5 radians a second, read in SwingReachDatTests.
    /// </summary>
    public const double HalfTurnSeconds = 1.4;

    /// <summary>What a second end message may be late by beyond the server's own wait, in seconds: its tick and the link. Lifestone's own.</summary>
    public const double LateSlackSeconds = 0.25;

    /// <summary>How near to its old place a target still counts as standing there, in metres, for the places a charge at it got stuck. Lifestone's own.</summary>
    public const float StuckTargetMetres = 1.0f;

    private static readonly ConditionalWeakTable<IGameSessionView, SwingHold> BySession = [];

    private readonly IGameSessionView _session;
    private readonly List<CellFrame> _stuck = [];
    private SwingAsk? _ask;
    private ActionHandle? _attack;
    private ActionHandle? _cancel;
    private ActionSource _cancelSource;
    private double _cancelledAt = double.NaN;
    private double _refillSeconds;
    private Window _late;
    private Window _doubt;
    private uint _stuckTarget;
    private CellFrame _stuckTargetAt;

    private SwingHold(IGameSessionView session)
    {
        _session = session;
        _ = session.Events.Subscribe<AttackChanged>(OnAttack);
        _ = session.Events.Subscribe<ObjectMotionChanged>(OnMotion);
        _ = session.Events.Subscribe<ChatReceived>(OnChat);
    }

    /// <summary>True while the server holds a target: the last attack's <see cref="SwingAsk.Held"/>.</summary>
    public bool Held => _ask is { Held: true };

    /// <summary>The target of the last attack, or 0.</summary>
    public uint Target => _ask?.Target ?? 0;

    /// <summary>The hold of <paramref name="session"/>.</summary>
    public static SwingHold Of(IGameSessionView session) => BySession.GetValue(session, static s => new SwingHold(s));

    /// <summary>An attack was asked for: the server holds its target from now on.</summary>
    /// <param name="attack">The attack's handle.</param>
    /// <param name="target">Its target.</param>
    /// <param name="power">Its power, 0 to 1.</param>
    public SwingAsk Ask(ActionHandle attack, uint target, float power)
    {
        _attack = attack;
        _cancel = null;
        _cancelledAt = double.NaN;
        _refillSeconds = power * FullRefillSeconds;
        _doubt.Close();
        return _ask = new SwingAsk(target);
    }

    /// <summary>
    /// Asks the server to let go of <paramref name="ask"/>, once: ACE does so at once, or at the end of a swing (<c>HandleActionCancelAttack</c>, Player_Melee.cs:240-250). An attack that still waits its turn is withdrawn instead. A cancel
    /// that never went out (the kill switch came between) goes again as the host's.
    /// </summary>
    /// <param name="ask">What <see cref="Ask"/> returned. Nothing happens when the server holds it no more: what it holds then is another run's.</param>
    public void Cancel(SwingAsk ask)
    {
        var source = HuntScenario.CancelSource(_session);
        if (!ask.Held || (_cancel is { } cancel && !(NeverSent(cancel) && source != _cancelSource)))
        {
            return;
        }

        if (_attack is { SentAt: null } waiting && _session.Actions.Withdraw(waiting, "the swing is not wanted any more"))
        {
            ask.Unsent = "withdrawn before it was sent";
            ask.LetGo();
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
        _late.Settle(now);
        _doubt.Settle(now);
        if (_ask is not { Held: true } ask)
        {
            return;
        }

        if (_attack is { } attack && NeverSent(attack))
        {
            ask.Unsent = attack.Outcome is { Detail: { } detail } outcome ? $"{outcome.Kind}: {detail}" : $"{attack.Outcome?.Kind}";
            ask.LetGo();
            return;
        }

        if (_doubt.Over(now))
        {
            // The end taken for the late one was this attack's own. A server that is only slow lets go by this cancel, and answers it.
            Cancel(ask);
            ask.Answered = true;
            ask.LetGo();
            _late.Open(LateSlackSeconds);
            _late.Settle(now);
            return;
        }

        if (_cancel is { } cancel)
        {
            if (NeverSent(cancel))
            {
                Cancel(ask);
            }

            // A cancel waits behind an attack without an answer, up to that one's own time limit: the wait counts from the wire.
            if (double.IsNaN(_cancelledAt) && (cancel.SentAt is not null || cancel.IsCompleted))
            {
                _cancelledAt = now;
            }

            if (now - _cancelledAt >= ActionPolicy.CancelAttackSeconds)
            {
                ask.LetGo();
            }
        }
    }

    /// <summary>
    /// How long the next attack must still wait for a second end message, in seconds, or 0. A cancel ends the attack at once while the server's next step still waits (a refill, a turn). That step then finds no target and calls
    /// <c>OnAttackDone</c> once more (Player_Melee.cs:262-266).
    /// </summary>
    /// <param name="now">The session's time, in seconds.</param>
    public double LateEndIn(double now) => _late.Left(now);

    /// <summary>Keeps <paramref name="here"/> as a place where his body got stuck on the way to <paramref name="target"/>.</summary>
    /// <param name="target">The target.</param>
    /// <param name="there">Where it stands.</param>
    /// <param name="here">Where he stands.</param>
    public void NoteStuck(uint target, in CellFrame there, in CellFrame here)
    {
        if (StuckAt(target, in there).Count == 0)
        {
            _stuck.Clear();
            (_stuckTarget, _stuckTargetAt) = (target, there);
        }

        _stuck.Add(here);
    }

    /// <summary>The places <see cref="NoteStuck"/> keeps for <paramref name="target"/>, as long as it stands where it stood then.</summary>
    /// <param name="target">The target.</param>
    /// <param name="there">Where it stands now.</param>
    public IReadOnlyList<CellFrame> StuckAt(uint target, in CellFrame there) => target == _stuckTarget && _stuckTargetAt.GetOffset(there).Length() < StuckTargetMetres ? _stuck : [];

    private static bool NeverSent(ActionHandle handle) => handle is { IsCompleted: true, SentAt: null };

    private void OnAttack(in AttackChanged e)
    {
        if (e.State == AttackSequenceState.Idle)
        {
            LeaveWorld();
        }
        else if (e.State == AttackSequenceState.Done)
        {
            OnEnd();
        }
        else if (_ask is { Held: true } ask)
        {
            ask.Swings = e.Swings; // a send goes out only when no sequence is active, so the sequence is this send's own
            Take(ask, e.State == AttackSequenceState.SwingOver ? SwingPhase.Refill : SwingPhase.Swinging);
        }
    }

    private void OnMotion(in ObjectMotionChanged e)
    {
        if (!e.IsSelf || _ask is not { Held: true } ask)
        {
            return;
        }

        if (e.Motion.MovementType == MovementType.MoveToObject && e.Motion.MoveTo?.TargetGuid == ask.Target)
        {
            Take(ask, SwingPhase.Charging);
        }
        else if (e.Motion.MovementType == MovementType.TurnToObject && e.Motion.TurnTo?.TargetGuid == ask.Target)
        {
            Take(ask, SwingPhase.Turning);
        }
    }

    private void OnChat(in ChatReceived e)
    {
        if (_ask is { Held: true } ask && e.Line.Kind == ChatKind.WeenieError)
        {
            ask.Error = e.Line.ChatType;
        }
    }

    /// <summary>The server took the attack, so no second end message of the one before can come any more: its next step stops at the server's new sequence number (Player_Melee.cs:259).</summary>
    private void Take(SwingAsk ask, SwingPhase phase)
    {
        ask.Phase = phase;
        ask.Signs++;
        _late.Close();
        _doubt.Close();
    }

    private void OnEnd()
    {
        var ask = _ask is { Held: true } held ? held : null;
        if (_late.IsOpen && ask is null or { Phase: SwingPhase.Asked, Error: 0 })
        {
            // Taken for the second end of the attack before. The end of the one asked since looks the same when the second never comes, because the cancel and the server's own end crossed. An attack the server took shows a sign
            // within the last swing's refill (Player_Melee.cs:144-160).
            _late.Close();
            if (ask is not null)
            {
                _doubt.Open(FullRefillSeconds + LateSlackSeconds);
            }

            return;
        }

        if (ask is null)
        {
            return;
        }

        if (_cancel?.SentAt is not null && ask.Phase is SwingPhase.Refill or SwingPhase.Turning or SwingPhase.Asked)
        {
            _late.Open(LateSlackSeconds + (ask.Phase == SwingPhase.Refill ? _refillSeconds : HalfTurnSeconds));
        }
        else
        {
            _late.Close();
        }

        ask.Answered = true;
        ask.LetGo();
    }

    /// <summary>The session's attack sequence is Idle only when he left the world, and the server's player went with it.</summary>
    private void LeaveWorld()
    {
        if (_ask is { Held: true } ask)
        {
            ask.LeftWorld = true;
            ask.LetGo();
        }

        _late.Close();
        _doubt.Close();
        _stuck.Clear();
    }

    /// <summary>A wait that a message begins. A message carries no time, so it counts from the next <see cref="Settle"/>.</summary>
    private struct Window
    {
        private double _seconds;
        private double _until;

        /// <summary>True until <see cref="Close"/>, also when the time is up.</summary>
        public bool IsOpen { get; private set; }

        public void Open(double seconds) => (IsOpen, _seconds, _until) = (true, seconds, double.NaN);

        public void Close() => IsOpen = false;

        public void Settle(double now) => _until = double.IsNaN(_until) ? now + _seconds : _until;

        public readonly bool Over(double now) => IsOpen && now >= _until;

        public readonly double Left(double now) => IsOpen && now < _until ? _until - now : 0;
    }
}
