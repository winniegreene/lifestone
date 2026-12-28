using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.Actions.Trackers;
using Lifestone.Data.Animation;

namespace Lifestone.Client.Session.Contracts;

/// <summary>
/// The automation path into the player's movement controller (<see cref="IActionApi.Move"/>): a bot moves the player
/// through the same controller the keyboard drives (A0's R2), so its movement obeys the same physics and the same
/// retail send cadence. The methods mirror physics' <see cref="IPlayerMovementIntents"/>; each is audit-logged and
/// rate-limited like any action (20 a second, bursts of 20).
/// </summary>
/// <remarks>
/// <para>The host binds the controller it builds (<see cref="Bind"/>: the play mode, or the headless host once physics
/// lands). With no controller bound, every intent completes at once with <see cref="ActionOutcomeKind.NotImplemented"/>
/// and an ERROR line: never a silent success.</para>
/// <para>An intent waits in its lane like any action and reaches the controller in the session's next tick; it completes
/// <see cref="ActionOutcomeKind.Local"/> when the controller took it. The movement messages that follow go through
/// <see cref="IMovementSink"/> as the controller decides. The kill switch refuses and dry run logs automation intents like
/// any other automation action, and engaging the kill switch releases every command, hold and autorun that automation
/// left on, so the player stops.</para>
/// <para>Intents need no server: an offline session's controller takes them too. Game thread only.</para>
/// <para><b>The run key.</b> The binding carries the player's run-by-default option (<see cref="RunByDefault"/>, bound with
/// the controller). Retail's run key is inverted by it (<c>CommandInterpreter::SetHoldRun</c>, 11.6096 0x006B42B0: the motion's
/// run key is the key XOR the option), so a caller that means "run" or "walk" asks <see cref="SetRun"/> and the key goes
/// down only when it must. <see cref="HoldRun"/> is the raw key.</para>
/// <para><b>The human's key wins (R6).</b> The play host reports every movement key a person presses through
/// <see cref="ReportHumanKey"/>; a runner subscribes to <see cref="HumanKey"/> and gives the player back.</para>
/// </remarks>
public sealed partial class MoveIntents : IRunByDefaultSource
{
    private readonly ActionApi _api;
    private readonly HashSet<uint> _heldByAutomation = [];
    private readonly Dictionary<IPlayerMovementIntents, bool> _runByDefaultSince = new(ReferenceEqualityComparer.Instance);
    private IPlayerMovementIntents? _controller;
    private bool _runHeldByAutomation;
    private bool _sidestepHeldByAutomation;
    private bool _autoRunToggledByAutomation;

    /// <summary>Only the session creates one.</summary>
    internal MoveIntents(ActionApi api)
    {
        _api = api;
        KeyLock = new HumanKeyLock(api.Log);
    }

    /// <summary>
    /// M5 7 D145: the person's movement keys' lock while the autopilot runs. The play host's input path asks it about every movement-map action (<c>MovementBindings.Lock</c>); the autopilot's dial locks and unlocks it.
    /// </summary>
    public HumanKeyLock KeyLock { get; }

    /// <summary>
    /// M5 7 D145: what automation holds on the controller now (the movement keys it pressed and has not released, the run and sidestep holds, the autorun it turned on). 0 after <see cref="ReleaseAutomation"/>: the check after a /stop reads it.
    /// </summary>
    public int AutomationHeld => _heldByAutomation.Count + (_runHeldByAutomation ? 1 : 0) + (_sidestepHeldByAutomation ? 1 : 0) + (_autoRunToggledByAutomation ? 1 : 0);

    /// <summary>M5 7 D145: the automation actions still waiting in their lanes (all kinds, not only movement): the check after a /stop reads it.</summary>
    public int QueuedAutomation => _api.QueuedAutomation;

    /// <summary>
    /// M5 7 D145 (/stop, and any stop the autopilot makes): cancels every automation action still waiting in its lane (<paramref name="reason"/>), then releases everything automation holds on the controller (<see cref="ReleaseAutomation"/>),
    /// in that order so no queued intent presses a key again after the release. Returns (cancelled, released).
    /// </summary>
    internal (int Cancelled, int Released) StandDownAutomation(string reason)
    {
        _api.CheckThread("MoveIntents.StandDownAutomation");
        var cancelled = _api.CancelQueuedAutomation(reason);
        var released = ReleaseAutomation();
        return (cancelled, released);
    }

    /// <summary>True while a movement controller is bound.</summary>
    public bool IsBound => _controller is not null;

    /// <summary>True when <paramref name="controller"/> is the bound one (false while a scenario's lease holds another).</summary>
    public bool IsBoundTo(IPlayerMovementIntents controller) => ReferenceEquals(_controller, controller);

    /// <summary>
    /// M5 7 P7p (D141): the server MoveTos the bound controller's stuck rule has ended (<see cref="IPlayerMovementIntents.ServerMoveToStuckEnds"/>), 0 while nothing is bound. A scenario reads it before and after an
    /// open: a rise means ACE's walk-to-use ended stuck in between (<c>TODO(m5-moveto-stuck)</c>).
    /// </summary>
    public int ServerMoveToStuckEnds => _controller?.ServerMoveToStuckEnds ?? 0;

    /// <summary>M5 7 P7p: how the bound controller's last server MoveTo ended (<see cref="IPlayerMovementIntents.LastServerMoveToEnd"/>), or null.</summary>
    public string? LastServerMoveToEnd => _controller?.LastServerMoveToEnd;

    /// <summary>M6 14: whether the server's MoveTo or TurnTo of the bound player is under way now (<see cref="IPlayerMovementIntents.ServerMoving"/>); null when nothing is bound or the body cannot tell.</summary>
    public bool? ServerMoving => _controller?.ServerMoving;

    /// <summary>M6 14: what the bound controller believes the player is doing, in one line for a log (<see cref="IPlayerMovementIntents.MotionText"/>), or null.</summary>
    public string? MotionText => _controller?.MotionText;

    /// <summary>
    /// M6 14 airborne: true while the bound controller's body is in the air (<see cref="IPlayerMovementIntents.InTheAir"/>: placed and off walkable ground, the body the screen draws); false when it stands, and while nothing is bound.
    /// The cast's check before (<see cref="Casting.CastAttempt"/>): ACE refuses a cast in the air with 0x04EB (<c>Player_Magic.cs</c>:105-109 @95ef426d).
    /// </summary>
    public bool InTheAir => _controller?.InTheAir == true;

    /// <summary>
    /// The bound body's ground contact (<see cref="IPlayerMovementIntents.InContact"/>), which the retail UI's log off reads (<c>EndSessionRules</c>); true while nothing is bound, so a headless
    /// session logs off.
    /// </summary>
    public bool InContact => _controller?.InContact != false;

    /// <summary>Whether the bound body is placed in a cell (<see cref="IPlayerMovementIntents.Placed"/>); true while nothing is bound.</summary>
    public bool Placed => _controller?.Placed != false;

    /// <summary>
    /// The bound controller's own body frame (<see cref="IPlayerMovementIntents.Position"/>: the client's simulation of her body, ahead of the server's echo of it, which ACE sends a round trip later, Player_Tick.cs 505-516
    /// @95ef426d), or null while nothing is bound.
    /// </summary>
    public Lifestone.Data.World.CellFrame? BodyPosition => _controller?.Position;

    // A live session must wait for its physical body, even during a controller rebind.
    // Stand-in sessions can simulate a shop without loading a world.
    internal bool RequireVendorSight { get; set; }

    /// <summary>Use the player's actual position and streamed collision, including changes since a shopping walk ended.</summary>
    internal bool? SeesVendor(WorldObjectTable objects, uint guid, bool requireFacing = false) => _controller is PlayerMovementController body
        ? body.Placed && objects.TryGet(guid, out var vendor) && vendor.Position is { } at &&
            (!requireFacing || Math.Abs(VendorSight.BearingError(body.Position, at)) <= VendorSight.MaxBearingErrorDegrees) &&
            VendorSight.Clear(body.Player.World, body.Position, at, objects)
        : RequireVendorSight ? false : null;

    /// <summary>The motion command <see cref="EndServerMove"/> taps: TurnRight (a turn moves the player nowhere).</summary>
    public const uint EndServerMoveCommand = Lifestone.Data.Animation.MotionCommands.TurnRight;

    /// <summary>
    /// M6 14: ends the server's walk of the player (an out-of-range Use's MoveTo) the way a person at the keys ends it: a movement key. The press takes control back from the server (retail
    /// <c>CommandInterpreter::TakeControlFromServer</c>, 11.6096 0x006B4210: the player stops completely, which cancels its MoveTo with 0x36 ActionCancelled) and sends a MoveToState; ACE ends its walk-to chain on any
    /// MoveToState (<c>GameActionMoveToState.cs:22-26</c> @95ef426d: <c>StopExistingMoveToChains</c>), and the chain's next poll answers the Use that began the walk with a UseDone and no effect (<c>Player_Move.cs:99-107</c>,
    /// <c>Player_Use.cs:223-241</c>). The key is <see cref="EndServerMoveCommand"/>, pressed and released as two intents queued together: both reach the controller in the same tick when the lane's rate allows, with no physics
    /// step between them, so the heading does not change. Each is an action like any other (audit-logged, the kill switch and dry run apply); the caller reads their outcomes and <see cref="ServerMoving"/> after.
    /// </summary>
    /// <param name="source">Who asked (normally <see cref="ActionSource.Automation"/>).</param>
    /// <returns>The press's and the release's handles.</returns>
    public (ActionHandle Press, ActionHandle Release) EndServerMove(ActionSource source) =>
        (Command(EndServerMoveCommand, start: true, source), Command(EndServerMoveCommand, start: false, source));

    /// <summary>
    /// The bound player's run-by-default option (<see cref="MovementOptions.RunByDefault"/>): true when an unheld run key
    /// runs and a held one walks. False while nothing is bound (read <see cref="IsBound"/> first).
    /// </summary>
    public bool RunByDefault { get; private set; }

    /// <summary>
    /// Raised on the game thread when a person pressed a movement key (the argument names it, e.g. "MoveForward", "Jump",
    /// "RunKey"): the player's keys are the human's first (R6), so a runner ends as Interrupted. Raised by the play host through
    /// <see cref="ReportHumanKey"/>; never by an automation intent, and not by a key release.
    /// </summary>
    public event Action<string>? HumanKey;

    /// <summary>
    /// The host reports a movement key a person pressed (the play host's input path, <c>MovementBindings.HumanKey</c>);
    /// raises <see cref="HumanKey"/>. Not an action: nothing is queued, logged to the audit or rate-limited.
    /// </summary>
    /// <param name="key">The key's name.</param>
    public void ReportHumanKey(string key)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        _api.CheckThread("MoveIntents.ReportHumanKey");
        HumanKey?.Invoke(key);
    }

    /// <summary>
    /// Binds the player's movement controller (physics' <c>PlayerMovementController</c>), or unbinds it with null. Intents
    /// already queued reach whichever controller is bound when their turn comes. Binding the controller that is bound only
    /// updates <paramref name="runByDefault"/>.
    /// </summary>
    /// <param name="controller">The controller, or null.</param>
    /// <param name="runByDefault">The player's run-by-default option (<c>controller.Options.RunByDefault</c>): the run key is inverted by it.</param>
    public void Bind(IPlayerMovementIntents? controller, bool runByDefault)
    {
        _api.CheckThread("MoveIntents.Bind");
        if (controller is not null)
        {
            _runByDefaultSince.Remove(controller); // the option given here is the controller's latest
        }

        if (ReferenceEquals(controller, _controller))
        {
            RunByDefault = controller is not null && runByDefault;
            return;
        }

        _controller = controller;
        RebindPowerBar(controller);
        RunByDefault = controller is not null && runByDefault;
        _heldByAutomation.Clear();
        _runHeldByAutomation = false;
        _sidestepHeldByAutomation = false;
        _autoRunToggledByAutomation = false;
        _api.Log.Info(
            SessionLog.Category,
            controller is null ? "movement intents: controller unbound" : "movement intents: controller bound",
            new LogField("run_by_default", RunByDefault));
    }

    /// <summary>Unbinds the controller (<c>Bind(null, false)</c>): every intent then completes <see cref="ActionOutcomeKind.NotImplemented"/>.</summary>
    public void Unbind() => Bind(null, false);

    /// <summary>
    /// Unbinds only when <paramref name="expected"/> is the bound controller (a scenario that bound its own walker releases it
    /// without unbinding a host's controller bound after it). Returns whether it unbound.
    /// </summary>
    public bool Unbind(IPlayerMovementIntents expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        if (!ReferenceEquals(_controller, expected))
        {
            return false;
        }

        Bind(null, false);
        return true;
    }

    /// <summary>
    /// M6 14 motes (live 2026-11-17 00:07:58: the Atlan wand's fight in the Crater Caves, a ground other than the journey's, walked its own offline walker, bound it over the play host's controller and unbound it at the end, so the next
    /// journey leg found no controller and failed <c>NotImplemented</c>): binds <paramref name="controller"/> over whatever is bound now, and returns the lease that gives the movement back (<see cref="Release"/>).
    /// </summary>
    /// <param name="controller">The scenario's own controller.</param>
    /// <param name="runByDefault">As <see cref="Bind"/>.</param>
    /// <returns>The lease: the controller bound and the one (with its run-by-default) it was bound over.</returns>
    public MoveLease BindOver(IPlayerMovementIntents controller, bool runByDefault)
    {
        ArgumentNullException.ThrowIfNull(controller);
        var lease = new MoveLease(controller, ReferenceEquals(_controller, controller) ? null : _controller, RunByDefault);
        Bind(controller, runByDefault);
        return lease;
    }

    /// <summary>
    /// Ends <paramref name="lease"/>: when its controller is still the bound one, the controller it was bound over is bound again (none: unbound, as <see cref="Unbind(IPlayerMovementIntents)"/>). A controller bound since (a host's new
    /// rig after a login) is left alone. Returns whether the lease's controller was bound.
    /// </summary>
    /// <param name="lease">The lease <see cref="BindOver"/> returned.</param>
    public bool Release(MoveLease lease)
    {
        ArgumentNullException.ThrowIfNull(lease);
        if (!ReferenceEquals(_controller, lease.Controller))
        {
            if (lease.Before is not null)
            {
                _runByDefaultSince.Remove(lease.Before); // that controller is not bound again by this lease
            }

            return false;
        }

        var runByDefault = lease.BeforeRunByDefault;
        if (lease.Before is not null && _runByDefaultSince.Remove(lease.Before, out var since))
        {
            runByDefault = since;
        }

        Bind(lease.Before, lease.Before is not null && runByDefault);
        if (lease.Before is not null)
        {
            _api.Log.Info(SessionLog.Category, "movement intents: the controller bound before the scenario's own is bound again");
        }

        return true;
    }

    /// <summary>
    /// The player's run-by-default option changed on <paramref name="controller"/> (the ToggleRun option, <c>ACCmdInterp::RecvNotice_PlayerOptionChanged</c> 0x0058C100). The bound controller's
    /// binding takes it now; a controller a scenario's lease is bound over takes it when the lease gives the movement back (<see cref="Release"/>), so the give-back carries the option of that
    /// moment, not the one the lease was taken with. The scenario's own controller keeps its own option.
    /// </summary>
    /// <returns>True when <paramref name="controller"/> is the bound one.</returns>
    /// <remarks>With nothing bound no lease is live, so nothing is kept: the next <see cref="Bind"/> gives the controller's option of that moment.</remarks>
    public bool UpdateRunByDefault(IPlayerMovementIntents controller, bool runByDefault)
    {
        ArgumentNullException.ThrowIfNull(controller);
        _api.CheckThread("MoveIntents.UpdateRunByDefault");
        if (ReferenceEquals(controller, _controller))
        {
            RunByDefault = runByDefault;
            _runByDefaultSince.Remove(controller);
            return true;
        }

        if (_controller is not null)
        {
            _runByDefaultSince[controller] = runByDefault;
        }

        return false;
    }

    /// <summary>How many controllers' run options wait for a lease to give the movement back.</summary>
    internal int RunOptionsWaiting => _runByDefaultSince.Count;

    /// <summary>Starts or stops a motion command (forward, backward, turn, sidestep; full 32-bit retail motion ids).</summary>
    /// <param name="motionCommand">The motion command, e.g. WalkForward 0x45000005.</param>
    /// <param name="start">True to start it, false to stop it.</param>
    /// <param name="source">Who asked (normally <see cref="ActionSource.Automation"/>).</param>
    /// <param name="speed">The speed multiplier (finite and above 0).</param>
    /// <returns>The intent's handle.</returns>
    public ActionHandle Command(uint motionCommand, bool start, ActionSource source, float speed = 1f)
    {
        string? problem = motionCommand == 0 ? "no motion command"
            : !float.IsFinite(speed) || speed <= 0 ? "the speed must be finite and above 0"
            : null;
        return Accept(MoveIntent.Command, motionCommand, start, speed, source, problem);
    }

    /// <summary>Holds or releases the run key itself (retail's key, which <see cref="RunByDefault"/> inverts: see <see cref="SetRun"/>).</summary>
    public ActionHandle HoldRun(bool on, ActionSource source) => Accept(MoveIntent.HoldRun, 0, on, 1f, source, null);

    /// <summary>
    /// Asks for running (<paramref name="run"/> true) or walking (false) whatever the player's run-by-default option is: the run
    /// key is held when <paramref name="run"/> differs from <see cref="RunByDefault"/> (<c>HoldRun(run != RunByDefault)</c>).
    /// </summary>
    /// <param name="run">True to run, false to walk.</param>
    /// <param name="source">Who asked (normally <see cref="ActionSource.Automation"/>).</param>
    public ActionHandle SetRun(bool run, ActionSource source) => HoldRun(run != RunByDefault, source);

    /// <summary>Holds or releases the sidestep modifier.</summary>
    public ActionHandle HoldSidestep(bool on, ActionSource source) => Accept(MoveIntent.HoldSidestep, 0, on, 1f, source, null);

    /// <summary>Toggles auto-run.</summary>
    public ActionHandle ToggleAutoRun(ActionSource source) => Accept(MoveIntent.ToggleAutoRun, 0, true, 1f, source, null);

    /// <summary>Starts charging a jump (the jump key pressed).</summary>
    public ActionHandle ChargeJump(ActionSource source) => Accept(MoveIntent.ChargeJump, 0, true, 1f, source, null);

    /// <summary>Jumps with the charge so far (the jump key released).</summary>
    public ActionHandle Jump(ActionSource source) => Accept(MoveIntent.Jump, 0, true, 1f, source, null);

    /// <summary><c>CommandInterpreter::IsStandingStill</c> of the bound controller (true when nothing is bound): Escape's chain reads it.</summary>
    public bool IsStandingStill => _controller?.IsStandingStill ?? true;

    // A casting gesture replaces Ready in the interpreted motion even with no movement
    // keys down. A slide must not interrupt navigation or release a human-held key.
    internal bool FreeToSlide => _controller is PlayerMovementController { AutoRun: false } body &&
        AutomationHeld == 0 && !body.JumpCharging &&
        body.IsHeld(MotionCommands.WalkForward) == false && body.IsHeld(MotionCommands.WalkBackwards) == false &&
        body.IsHeld(MotionCommands.SideStepRight) == false && body.IsHeld(MotionCommands.SideStepLeft) == false &&
        body.IsHeld(MotionCommands.TurnLeft) == false && body.IsHeld(MotionCommands.TurnRight) == false;

    /// <summary>The bound controller's jump bar is charging (false when nothing is bound).</summary>
    public bool JumpCharging => _controller?.JumpCharging == true;

    /// <summary>The player stops completely (<c>CommandInterpreter::StopCompletely</c> 11.6096 0x006B4A90): a world Escape while moving.</summary>
    public ActionHandle StopCompletely(ActionSource source) => Accept(MoveIntent.StopCompletely, 0, true, 1f, source, null);

    /// <summary>The pending jump finishes without a jump (<c>ACCmdInterp::FinishJump</c> 0x0058C000): a world Escape while the bar charges.</summary>
    public ActionHandle AbortJumpCharge(ActionSource source) => Accept(MoveIntent.AbortJumpCharge, 0, true, 1f, source, null);

    /// <summary>
    /// Hands <paramref name="tracker"/>'s intent to the bound controller (the Action API calls it when the intent's turn
    /// comes): <see cref="ActionOutcomeKind.Local"/>, or <see cref="ActionOutcomeKind.NotImplemented"/> with no controller.
    /// </summary>
    internal ActionOutcome Apply(MoveIntentTracker tracker, double frameTime)
    {
        var controller = _controller;
        if (controller is null)
        {
            return NotBound();
        }

        var automation = tracker.Handle.Source == ActionSource.Automation;
        switch (tracker.Intent)
        {
            case MoveIntent.Command:
                controller.HandleCommand(tracker.MotionCommand, tracker.On, tracker.Speed);
                if (tracker.On && automation)
                {
                    if (StaysHeld(tracker.MotionCommand))
                    {
                        _heldByAutomation.Add(tracker.MotionCommand);
                    }
                }
                else
                {
                    // Stopped, or taken over by a person: no longer automation's to release.
                    _heldByAutomation.Remove(tracker.MotionCommand);
                }

                break;
            case MoveIntent.HoldRun:
                controller.SetHoldRun(tracker.On);
                _runHeldByAutomation = automation && tracker.On;
                break;
            case MoveIntent.HoldSidestep:
                controller.SetHoldSidestep(tracker.On);
                _sidestepHeldByAutomation = automation && tracker.On;
                break;
            case MoveIntent.ToggleAutoRun:
                controller.ToggleAutoRun();
                // Automation's toggles flip it; a person's toggle takes autorun over.
                _autoRunToggledByAutomation = automation && !_autoRunToggledByAutomation;
                break;
            case MoveIntent.ChargeJump:
                controller.CommenceJump(frameTime);
                break;
            case MoveIntent.StopCompletely:
                controller.StopCompletely();
                break;
            case MoveIntent.AbortJumpCharge:
                controller.AbortJumpCharge();
                break;
            default:
                controller.DoJump(frameTime);
                break;
        }

        return new ActionOutcome(ActionOutcomeKind.Local);
    }

    /// <summary>
    /// True for a key that moves the body until it is released: the walks, turns and sidesteps retail books in a list
    /// (<c>CommandInterpreter::WhichList</c>, 11.6096 0x006B4890). A stance, a posture and the stop key are over at the press.
    /// </summary>
    private static bool StaysHeld(uint command) => (command & MotionCommands.ToggleMask) != 0;

    /// <summary>
    /// The kill switch engaged: releases every command automation started and has not stopped, the run and sidestep holds
    /// it set, and the autorun it turned on, so the player stops. Returns how many were released.
    /// </summary>
    internal int ReleaseAutomation()
    {
        var controller = _controller;
        var released = 0;
        if (controller is not null)
        {
            foreach (var command in _heldByAutomation)
            {
                controller.HandleCommand(command, false);
                released++;
            }

            if (_runHeldByAutomation)
            {
                controller.SetHoldRun(false);
                released++;
            }

            if (_sidestepHeldByAutomation)
            {
                controller.SetHoldSidestep(false);
                released++;
            }

            if (_autoRunToggledByAutomation)
            {
                controller.ToggleAutoRun();
                released++;
            }
        }

        _heldByAutomation.Clear();
        _runHeldByAutomation = false;
        _sidestepHeldByAutomation = false;
        _autoRunToggledByAutomation = false;
        return released;
    }

    private static ActionOutcome NotBound() => new(
        ActionOutcomeKind.NotImplemented,
        0,
        "TODO(state): no movement controller is bound (the host binds physics' PlayerMovementController with MoveIntents.Bind)");

    private ActionHandle Accept(MoveIntent intent, uint command, bool on, float speed, ActionSource source, string? problem)
    {
        _api.CheckThread("MoveIntents." + intent);
        var handle = _api.NewHandle(ActionKind.MoveIntent, source, MoveIntentTracker.Describe(intent, command, on, speed));
        var tracker = new MoveIntentTracker(handle, this, intent, command, on, speed);
        var early = problem is not null ? new ActionOutcome(ActionOutcomeKind.Refused, 0, problem)
            : _controller is null ? NotBound()
            : (ActionOutcome?)null;
        return _api.Accept(tracker, early);
    }
}

/// <summary>M6 14 motes: a scenario's own controller bound over another (<see cref="MoveIntents.BindOver"/>); <see cref="MoveIntents.Release"/> binds <see cref="Before"/> again.</summary>
/// <param name="Controller">The scenario's controller.</param>
/// <param name="Before">The controller bound before it (the play host's), or null when none was.</param>
/// <param name="BeforeRunByDefault">The run-by-default it was bound with.</param>
public sealed record MoveLease(IPlayerMovementIntents Controller, IPlayerMovementIntents? Before, bool BeforeRunByDefault);
