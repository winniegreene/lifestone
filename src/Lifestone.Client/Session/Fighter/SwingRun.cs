using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Data.Motion;

namespace Lifestone.Client.Session.Fighter;

/// <summary>What a run swings at.</summary>
/// <param name="Target">The creature.</param>
/// <param name="Height">Where the blows go.</param>
/// <param name="Power">The power bar, 0 to 1: more is a harder blow and a longer refill.</param>
internal readonly record struct SwingRequest(uint Target, AttackHeight Height, float Power);

/// <summary>Where a run stands.</summary>
internal enum SwingState
{
    /// <summary>Nothing was started.</summary>
    Idle,

    /// <summary>The attack is asked for, or waits until it may be.</summary>
    Asked,

    /// <summary>The server turns him to the target or runs him at it.</summary>
    Approaching,

    /// <summary>He swings, or the power bar refills between two swings.</summary>
    Swinging,

    /// <summary>The server was asked to stop, or it has stopped and his body still comes to a stand.</summary>
    Ending,

    /// <summary>The run is over and <see cref="SwingRun.Report"/> says how. The server holds no target for it any more.</summary>
    Ended,
}

/// <summary>How a run ended.</summary>
internal enum SwingEnd
{
    /// <summary>It has not.</summary>
    None,

    /// <summary>He killed the target.</summary>
    Killed,

    /// <summary>The target died or went, and not by his blow.</summary>
    TargetGone,

    /// <summary>It ended with the target alive, and he may not swing again now: he is busy with a kit or a drink, in the air, out of melee stance, walking, dead, or out of the world.</summary>
    Interrupted,

    /// <summary><see cref="SwingRun.Stop"/> ended it.</summary>
    Stopped,

    /// <summary>The target can not be swung at from where he stands. The way to it is the caller's: <see cref="SwingReach.StandFor"/>.</summary>
    OutOfReach,

    /// <summary>The server would not begin a swing.</summary>
    Refused,

    /// <summary>The server did not answer.</summary>
    Stalled,

    /// <summary>Nothing was sent.</summary>
    NotCarriedOut,
}

/// <summary>What a run did.</summary>
/// <param name="End">How it ended.</param>
/// <param name="Sends">The attacks sent.</param>
/// <param name="Swings">The swings the server began.</param>
/// <param name="Hits">The blows that landed. One that kills is not among them: the server sends no message for it (<c>Player.DamageTarget</c>, Player_Combat.cs:157 @95ef426d).</param>
/// <param name="Evades">The blows the target evaded.</param>
/// <param name="Damage">What <paramref name="Hits"/> did, in points of health.</param>
/// <param name="ChargeCuts">The charges the server cut short.</param>
/// <param name="BusyRetries">The attacks it refused because he was busy.</param>
/// <param name="Code">The last error it named (0x028A), or 0.</param>
/// <param name="Why">The end in words.</param>
internal readonly record struct SwingReport(SwingEnd End, int Sends, int Swings, int Hits, int Evades, long Damage, int ChargeCuts, int BusyRetries, uint Code, string Why);

/// <summary>
/// One run of swings at one creature, for every fight (docs/hazzard.md, "A run of swings"). ACE repeats the swings by itself until the target is dead or out of reach, or he is busy. The run asks for the first one, follows the server's
/// messages, and asks again only when the server holds no target (<see cref="SwingHold"/>). It reads no clock: every time is the caller's.
/// </summary>
internal sealed class SwingRun : IDisposable
{
    /// <summary>The attacks in a row that may end without a swing before the run is <see cref="SwingEnd.Refused"/>. Lifestone's own.</summary>
    public const int MaxEmptyAsks = 2;

    /// <summary>How long a run waits for his body to stand after the server let go, in seconds. Lifestone's own.</summary>
    public const double StandSeconds = 1.0;

    private const string LogCategory = "swing";

    private enum Stage
    {
        None,
        Waiting,
        Server,
        Standing,
    }

    /// <summary>What keeps an attack from being sent now.</summary>
    /// <param name="End">What that makes of a run that wanted to go on.</param>
    /// <param name="What">The reason without its figures.</param>
    /// <param name="Why">The reason in words.</param>
    private readonly record struct Hindrance(SwingEnd End, string What, string Why);

    private readonly IGameSessionView _session;
    private readonly ILogSink _log;
    private readonly SwingHold _hold;
    private readonly List<IDisposable> _subscriptions = [];
    private readonly Dictionary<uint, string> _said = [];
    private SwingAsk? _ask;
    private SwingRequest _request;
    private string _name = string.Empty;
    private Stage _stage;
    private SwingReport _report;
    private SwingEnd _verdict;
    private string _verdictWhy = string.Empty;
    private double _askAt;
    private bool _saidLate;
    private float _askedMetres;
    private int _emptyAsks;
    private int _signs;
    private double _signAt;
    private double _deadAt;
    private bool _killNotice;
    private int _stuckEnds;
    private ActionHandle? _tap;
    private double _standBy;
    private bool _disposed;

    /// <summary>Creates an idle run.</summary>
    /// <param name="session">The session it fights in.</param>
    /// <param name="log">Gets one line for every end and every wait.</param>
    public SwingRun(IGameSessionView session, ILogSink log)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(log);
        _session = session;
        _log = log;
        _hold = SwingHold.Of(session);
        _subscriptions.Add(session.Events.Subscribe<CombatEvent>(OnCombat));
        _subscriptions.Add(session.Events.Subscribe<PlayerKilledSomething>(OnKill));
    }

    /// <summary>
    /// True while the server holds a melee target for this session, from a send until its end message, also for a run that was dropped in the middle. Until it is false nothing else may attack, begin a walk or change what is in hand.
    /// </summary>
    public bool ServerHolds => _hold.Held;

    /// <summary>The creature of the last <see cref="Start"/>, or 0.</summary>
    public uint Target => _request.Target;

    /// <summary>Where the run stands.</summary>
    public SwingState State => _stage switch
    {
        Stage.None => _report.End == SwingEnd.None ? SwingState.Idle : SwingState.Ended,
        Stage.Waiting => SwingState.Asked,
        Stage.Server when _verdict == SwingEnd.None => _ask?.Phase switch
        {
            SwingPhase.Asked => SwingState.Asked,
            SwingPhase.Turning or SwingPhase.Charging => SwingState.Approaching,
            SwingPhase.Swinging or SwingPhase.Refill => SwingState.Swinging,
            _ => SwingState.Ending,
        },
        _ => SwingState.Ending,
    };

    /// <summary>What the run did so far.</summary>
    public SwingReport Report => _stage == Stage.Server && _ask is { } ask ? _report with { Swings = _report.Swings + ask.Swings } : _report;

    /// <summary>
    /// Begins a run. The height and the power stay for all of it: a second request to the target the server holds would change them too, but one that crosses the end message on the wire begins a run nobody knows of, so a change waits for
    /// the next start.
    /// </summary>
    /// <param name="request">What to swing at.</param>
    /// <param name="now">The session's time, in seconds.</param>
    /// <returns>True when the run is under way. False leaves a run that was under way as it is, and otherwise ends this one as <see cref="SwingEnd.NotCarriedOut"/>: nothing was sent.</returns>
    public bool Start(in SwingRequest request, double now)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _hold.Settle(now);
        if (_stage != Stage.None)
        {
            if (!SaidBefore(request.Target, "under way"))
            {
                Say(string.Create(CultureInfo.InvariantCulture, $"goes on; a start at 0x{request.Target:X8} has to wait for its end"));
            }

            return false;
        }

        _request = request;
        _name = _session.State.Objects.TryGet(request.Target, out var it) ? it.Name : "?";
        _report = default;
        _verdict = SwingEnd.None;
        _verdictWhy = string.Empty;
        _emptyAsks = 0;
        _saidLate = false;
        _askAt = now;
        _stage = Stage.Waiting;
        Ask(now);
        return _stage != Stage.None;
    }

    /// <summary>Brings the run up to <paramref name="now"/>. Call it every tick while the run is under way, and before the first start while <see cref="ServerHolds"/> is true.</summary>
    /// <param name="now">The session's time, in seconds.</param>
    /// <returns><see cref="State"/>.</returns>
    public SwingState Step(double now)
    {
        _hold.Settle(now);
        switch (_stage)
        {
            case Stage.Waiting:
                Ask(now);
                break;
            case Stage.Server:
                Watch(now);
                break;
            case Stage.Standing:
                Stand(now);
                break;
        }

        return State;
    }

    /// <summary>
    /// Ends the run. When the server holds the target it is asked once to let go, and the run ends with its answer: at once, or after the swing under way. With no answer for <see cref="Actions.ActionPolicy.CancelAttackSeconds"/> it is
    /// <see cref="SwingEnd.Stalled"/>. A run whose target dies by that swing is still <see cref="SwingEnd.Killed"/>.
    /// </summary>
    /// <param name="why">Why, for the log and the report.</param>
    /// <param name="now">The session's time, in seconds.</param>
    public void Stop(string why, double now)
    {
        if (_stage == Stage.None || _verdict != SwingEnd.None)
        {
            return;
        }

        if (_stage == Stage.Waiting)
        {
            End(SwingEnd.Stopped, why);
            return;
        }

        Cancel(SwingEnd.Stopped, why);
        _ = Step(now);
    }

    /// <summary>Drops the run. A target the server holds is let go with one cancel; <see cref="ServerHolds"/> of the session's next run says when it was.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (var subscription in _subscriptions)
        {
            subscription.Dispose();
        }

        if (_stage != Stage.None)
        {
            if (_stage != Stage.Waiting && !OthersHold)
            {
                if (_ask is { } ask)
                {
                    _hold.Cancel(ask);
                }

                if (_session.Actions.Move.ServerMoving == true)
                {
                    _ = _session.Actions.Move.EndServerMove(HuntScenario.CancelSource(_session));
                }
            }

            _report = Report;
            End(SwingEnd.Stopped, "the fight dropped it");
        }
    }

    private bool Alive => _session.State.Objects.TryGet(_request.Target, out var o) && o.Health is not <= 0f && o.Motion is not { Forward: WorldObjectTable.DeadMotionLowWord };

    /// <summary>True when the server holds the target of another run of this session: the cancel, the body it moves and the blows are that run's.</summary>
    private bool OthersHold => _hold.Held && _ask is not { Held: true };

    /// <summary>What ends every fight of his, or null. ACE leaves a dead player in melee stance until he stands at his lifestone (<c>Player.Die</c>, Player_Death.cs:150-242).</summary>
    private string? Down
    {
        get
        {
            var self = _session.State.Self;
            if (self.Guid == 0)
            {
                return "he is not in the world";
            }

            var dead = (self.Qualities.TryGetVitalLevels(MageTemplate.MaxHealth, out var health, out var max) && max > 0 && health == 0)
                || (_session.State.Objects.TryGet(self.Guid, out var body) && body.Motion is { Forward: WorldObjectTable.DeadMotionLowWord });
            return dead ? "he is dead" : null;
        }
    }

    /// <summary>Sends the attack when it may go: not before its time, never while the server holds a target, and only from where the server swings without a charge.</summary>
    private void Ask(double now)
    {
        if (now < _askAt)
        {
            return;
        }

        if (Hinders() is { } hindrance)
        {
            if (_report.Sends > 0)
            {
                End(hindrance.End, hindrance.Why);
                return;
            }

            End(SwingEnd.NotCarriedOut, hindrance.Why, quiet: SaidBefore(_request.Target, hindrance.What));
            return;
        }

        if (_hold.LateEndIn(now) is > 0 and var late)
        {
            if (!_saidLate)
            {
                _saidLate = true;
                _said.Clear();
                Say(string.Create(CultureInfo.InvariantCulture, $"waits up to {late:0.00} s: the server may end the attack before this one a second time"));
            }

            return;
        }

        _said.Clear();
        _killNotice = false;
        _signs = 0;
        _signAt = now;
        _deadAt = double.NaN;
        _askedMetres = SwingReach.Metres(_session, _request.Target);
        _stuckEnds = _session.Actions.Move.ServerMoveToStuckEnds;
        _stage = Stage.Server;
        _ask = _hold.Ask(_session.Actions.Attack(_request.Target, _request.Height, _request.Power, ActionSource.Automation), _request.Target, _request.Power);
        _report = _report with { Sends = _report.Sends + 1 };
        Say(string.Create(CultureInfo.InvariantCulture, $"asks for swings, {_request.Height}, power {_request.Power:0.00}"));
    }

    private Hindrance? Hinders()
    {
        var actions = _session.Actions;
        if (_hold.Held)
        {
            return new Hindrance(SwingEnd.Interrupted, "held", string.Create(CultureInfo.InvariantCulture, $"the server still holds 0x{_hold.Target:X8} for another run"));
        }

        if (Down is { } down)
        {
            return new Hindrance(SwingEnd.Interrupted, "down", down);
        }

        if (!Alive)
        {
            return new Hindrance(SwingEnd.TargetGone, "gone", "it is dead or gone");
        }

        if (_session.State.Self.Qualities.CombatMode != (int)CombatMode.Melee)
        {
            return new Hindrance(SwingEnd.Interrupted, "stance", "he is not in melee stance");
        }

        if (actions.BusyReason is { } busy)
        {
            return new Hindrance(SwingEnd.Interrupted, "busy", "he is busy: " + busy);
        }

        if (actions.Move.InTheAir)
        {
            return new Hindrance(SwingEnd.Interrupted, "air", "he is in the air");
        }

        if (actions.Move.AutomationHeld > 0 || actions.Move.ServerMoving == true)
        {
            return new Hindrance(SwingEnd.Interrupted, "walk", "a walk is under way");
        }

        if (_session.Attack.Active)
        {
            return new Hindrance(SwingEnd.Interrupted, "attack", "an attack that is not this run's is under way");
        }

        var reach = SwingReach.Read(_session, _request.Target);
        return reach.InReach ? null : new Hindrance(SwingEnd.OutOfReach, reach.Gap.ToString(), reach.Why);
    }

    /// <summary>The server holds the target. The run waits for its end message and stops what can not end well by itself.</summary>
    private void Watch(double now)
    {
        if (_ask is not { Held: true } ask)
        {
            _stage = Stage.Standing;
            _tap = null;
            _report = _report with { Swings = _report.Swings + (_ask?.Swings ?? 0), Code = _ask?.Error ?? 0 };
            Stand(now);
            return;
        }

        if (ask.Signs != _signs)
        {
            (_signs, _signAt) = (ask.Signs, now);
        }

        if (_verdict != SwingEnd.None)
        {
            return;
        }

        if (Down is { } down)
        {
            Cancel(SwingEnd.Interrupted, down);
            return;
        }

        if (!Alive)
        {
            _deadAt = double.IsNaN(_deadAt) ? now : _deadAt;
            var swinging = ask.Phase is SwingPhase.Swinging or SwingPhase.Refill;
            if (!swinging || now - _deadAt >= HuntScenario.KillDoneSeconds)
            {
                Cancel(SwingEnd.TargetGone, swinging ? "it is dead or gone, and the server does not end the swings" : "it died or went before he reached it");
            }

            return;
        }

        if (ask.Phase == SwingPhase.Charging && _session.Actions.Move.ServerMoveToStuckEnds > _stuckEnds)
        {
            Cancel(SwingEnd.OutOfReach, "his way to it is blocked: " + (_session.Actions.Move.LastServerMoveToEnd ?? "his body gave up the charge"));
        }
        else if (now - _signAt >= HuntScenario.SequenceBeginSeconds)
        {
            Cancel(SwingEnd.Stalled, string.Create(CultureInfo.InvariantCulture, $"no word from the server for {now - _signAt:0} s"));
        }
    }

    private void Cancel(SwingEnd verdict, string why)
    {
        (_verdict, _verdictWhy) = (verdict, why);
        if (_ask is { Held: true } ask)
        {
            Say("asks the server to stop and waits for its answer: " + why);
            _hold.Cancel(ask);
        }
    }

    /// <summary>
    /// The server let go. On a cancel ACE stops its own charge and sends the client nothing that stops his body (<c>HandleActionCancelAttack</c>, Player_Melee.cs:249), so a body that still runs or turns is stopped here. The next walk and
    /// the next attack would wait for it.
    /// </summary>
    private void Stand(double now)
    {
        var move = _session.Actions.Move;
        if (_tap is null && move.ServerMoving == true && !OthersHold)
        {
            _standBy = now + StandSeconds;
            Say("the server let go; stops his body and waits until it stands");
            _tap = move.EndServerMove(HuntScenario.CancelSource(_session)).Release;
        }

        if (_tap is null || now >= _standBy || (_tap.IsCompleted && move.ServerMoving != true))
        {
            Decide(now);
        }
    }

    /// <summary>What the end of an attack makes of the run: its end, or another attack.</summary>
    private void Decide(double now)
    {
        if (_ask is not { } ask)
        {
            return;
        }

        if (ask.Unsent is not null)
        {
            _report = _report with { Sends = _report.Sends - 1 };
        }

        if (_killNotice && !Alive)
        {
            End(SwingEnd.Killed, "dead by his blow");
        }
        else if (ask is { Answered: false, Unsent: null, LeftWorld: false })
        {
            End(SwingEnd.Stalled, "the server did not answer the stop: " + _verdictWhy);
        }
        else if (_verdict != SwingEnd.None)
        {
            End(_verdict, _verdictWhy);
        }
        else if (ask.Unsent is { } unsent)
        {
            End(_report.Sends == 0 ? SwingEnd.NotCarriedOut : SwingEnd.Interrupted, "the attack was not sent: " + unsent);
        }
        else if (ask.LeftWorld)
        {
            End(SwingEnd.Interrupted, "he left the world");
        }
        else if (Down is { } down)
        {
            End(SwingEnd.Interrupted, down);
        }
        else if (!Alive)
        {
            End(SwingEnd.TargetGone, "it is dead or gone, and no kill of his");
        }
        else if (ask.Swings > 0)
        {
            _emptyAsks = 0;
            Again(now);
        }
        else if (ask.Error == WeenieErrorText.YoureTooBusy)
        {
            var retries = _report.BusyRetries + 1;
            if (retries > HuntScenario.MaxAttackBusyRetries)
            {
                End(SwingEnd.Refused, string.Create(CultureInfo.InvariantCulture, $"the server says he is too busy, {retries} times"));
                return;
            }

            _report = _report with { BusyRetries = retries };
            Say(string.Create(CultureInfo.InvariantCulture, $"the server says he is too busy; waits {HuntScenario.AttackBusyRetrySeconds:0} s and asks again ({retries} of {HuntScenario.MaxAttackBusyRetries})"));
            Again(now, HuntScenario.AttackBusyRetrySeconds);
        }
        else if (ask.Error == (uint)WeenieError.YouChargedTooFar)
        {
            var gained = _askedMetres - SwingReach.Metres(_session, _request.Target);
            var cuts = _report.ChargeCuts + 1;
            _report = _report with { ChargeCuts = cuts };
            var words = string.Create(CultureInfo.InvariantCulture, $"the server cut his charge short, {gained:0.0} m nearer ({cuts} of {HuntScenario.MaxChargeRetries})");
            if (cuts > HuntScenario.MaxChargeRetries || !(gained >= HuntScenario.ChargeGainMetres))
            {
                End(SwingEnd.OutOfReach, words);
                return;
            }

            Say(words + "; asks again");
            Again(now);
        }
        else if (++_emptyAsks >= MaxEmptyAsks)
        {
            End(SwingEnd.Refused, string.Create(CultureInfo.InvariantCulture, $"the server ended {_emptyAsks} attacks in a row without a swing"));
        }
        else
        {
            Say("the server ended the attack without a swing; asks again");
            Again(now);
        }
    }

    private void Again(double now, double waits = 0)
    {
        _askAt = now + waits;
        _stage = Stage.Waiting;
        Ask(now);
    }

    private void End(SwingEnd end, string why, bool quiet = false)
    {
        _stage = Stage.None;
        _report = _report with { End = end, Why = why };
        if (end == SwingEnd.OutOfReach)
        {
            SwingReach.NoteStuck(_session, _request.Target);
        }

        if (quiet)
        {
            return;
        }

        var r = _report;
        var line = string.Create(CultureInfo.InvariantCulture, $"over, {end}: {why}; {r.Swings} swing(s), {r.Hits} hit(s) for {r.Damage}, {r.Evades} evaded");
        var loud = end is SwingEnd.Stalled or SwingEnd.Refused || why.StartsWith("TODO(", StringComparison.Ordinal);
        Say(r.Code == 0 ? line : line + string.Create(CultureInfo.InvariantCulture, $", the server's last error 0x{r.Code:X2}"), loud);
    }

    /// <summary>A fight asks every tick, and at each of those round him in turn. So the same reason at the same target is said once, until an attack goes out.</summary>
    private bool SaidBefore(uint target, string what)
    {
        var before = _said.TryGetValue(target, out var said) && said == what;
        _said[target] = what;
        return before;
    }

    private void Say(string what, bool loud = false)
    {
        var metres = SwingReach.Metres(_session, _request.Target);
        var line = string.Create(CultureInfo.InvariantCulture, $"'{_name}' 0x{_request.Target:X8}, {(float.IsNaN(metres) ? "distance not known" : metres.ToString("0.0", CultureInfo.InvariantCulture) + " m away")}, {_report.Sends} send(s): {what}");
        if (loud)
        {
            _log.Warn(LogCategory, line);
        }
        else
        {
            _log.Info(LogCategory, line);
        }
    }

    private void OnCombat(in CombatEvent e)
    {
        if (_ask is not { Held: true } || !string.Equals(e.Who, _name, StringComparison.Ordinal))
        {
            return;
        }

        if (e.Kind == CombatEventKind.AttackLanded)
        {
            _report = _report with { Hits = _report.Hits + 1, Damage = _report.Damage + e.Damage };
        }
        else if (e.Kind == CombatEventKind.AttackEvaded)
        {
            _report = _report with { Evades = _report.Evades + 1 };
        }
    }

    private void OnKill(in PlayerKilledSomething e) => _killNotice |= _ask is { Held: true } && FightScenario.NoticeNames(e.Text, _name);
}
