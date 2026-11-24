using Lifestone.Client.Movement;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>Where the power bar's notices go (retail's <c>CM_Character::SendNotice_BeginPowerbar</c>, <c>SendNotice_SetPowerbarLevel</c> 11.6096 0x006A36D0 and <c>SendNotice_FinishPowerbar</c>): the combat window's meter and the power bar window.</summary>
public interface IPowerBarNotices
{
    /// <summary>A bar of <paramref name="mode"/> begins (<c>gmPowerbarUI::RecvNotice_BeginPowerbar</c>).</summary>
    void Begin(PowerBarMode mode);

    /// <summary>The bar of <paramref name="mode"/> shows <paramref name="level"/> (0..1).</summary>
    void SetLevel(PowerBarMode mode, float level);

    /// <summary>The bar of <paramref name="mode"/> ends.</summary>
    void Finish(PowerBarMode mode);
}

/// <summary>
/// The attack side of <c>ClientCombatSystem</c> that drives the power bar and sends the combat window's attack (M4 1.3 s1; docs/retail-ui.md section 23.8). Engine-free: the combat window gives it the notices, the clock, the selection and
/// the slider; the Action API gets the attack.
/// </summary>
/// <remarks>
/// <para><b>The retail flow, re-expressed</b> (11.6096 addresses; the 11.4186 decompile was read, nothing is copied). A mouse down on a height button is <c>SetRequestedAttackHeight</c> (0x0056D640) and so
/// <c>StartAttackRequest</c> (0x0056CD90): with no attackable selection the chat line "You must select a valid combat target before attacking" and nothing else (the advanced UI starts the request anyway); otherwise the request is in
/// progress, the power asked for is 1.0 and <c>AttemptStartBuildingAttack</c> (0x0056C850) begins a bar: power bar mode 1 (the combat window's own meter 0x10000050) for the basic combat UI, mode 2 (the floaty power bar 0x10000613) under
/// the AdvancedCombatUI option, the level 0 and the build clock started. <c>UseTime</c> (0x0056CF40) raises the level every frame: <c>GetPowerBarLevel</c> (0x0056BB20) is the seconds since the build began over 1.0 (0.8 while the
/// player's interpreted style is DualWieldCombat 0x80000046, <see cref="JumpCharge.DualWieldFillSeconds"/>), clamped to 0..1. The click is <c>EndAttackRequest</c> (0x0056CE30): the request ends; the power is the slider's value or the bar's level,
/// whichever is greater (the advanced UI: the bar's level); with a reply still pending the attack waits for it. Otherwise it is sent at once when the bar already is at the slider (or the advanced UI is on, or a repeat is running),
/// and else the bar goes on charging and <c>UseTime</c> sends the attack the frame the level reaches the power (<c>ExecuteAttack</c> 0x0056C8C0: <c>CM_Combat::Event_TargetedMeleeAttack</c> or
/// <c>Event_TargetedMissileAttack</c> with the power, by the combat mode; the attack waits for the server's answer).</para>
/// <para><b>What the server does with it</b> (the live order, item 1.2): one send gives a whole auto-repeated run. <c>HandleCommenceAttackEvent</c> (0x0056BA60, 0x01B8 and the swing) shows the bar at the requested power and ends the
/// build; <c>HandleAttackDoneEvent</c> (0x0056D250, 0x01A7): {0} (a swing over) keeps a repeating run's bar and starts an automatic build from 0 up to the requested power (it stops there); any other code (0x0036) ends the run, hides the
/// bar (<c>HidePowerBar</c> 0x0056B5F0: mode 1 sets the meter to 0, mode 2 finishes the window) and forgets the mode. A click made while a reply is pending is kept and made when the 0x01A7 arrives. Retail then also sends a
/// CancelAttack on a non-zero code while its repeat flag is up (<c>AbortAutomaticAttack</c> 0x0056BBD0); Lifestone does not (<c>TODO(m4-attack-done-cancel)</c>: ACE's <c>HandleActionCancelAttack</c> with no attack
/// under way also cancels the player's MoveTo, so the extra cancel would stop a move begun meanwhile). A basic-UI click whose held power was
/// above the slider sends a second attack at the slider's power (<c>EndAttackRequest</c>): ACE queues both, the first swing takes the held power and the repeats the slider's (<c>Player_Melee.cs</c> 93-96 and 368, <c>AttackQueue.Fetch</c>
/// @95ef426d). The Action API's attack lane sends the second once the first is confirmed.</para>
/// <para><b>The jump bar.</b> Retail's combat system has one build for the attack and the jump; <c>AttackPowerDriver.Jump.cs</c> is the jump's half (docs/retail-ui.md section 23.8.1).</para>
/// <para><b>Other sources.</b> Retail has no sender but its own window; Lifestone's hunt loop and tools send through the Action API as Host or Automation. <see cref="AttackRequested"/> begins the bar for them as
/// <c>HandleCommenceAttackEvent</c> does for a reply: the mode by the option, an automatic build from 0 up to the power sent, and a run that repeats until a 0x01A7 with a code.</para>
/// <para><b>The AutoRepeatAttack option</b> (<see cref="AutoRepeat"/>; docs/retail-ui.md section 23.8). A run repeats only with it (<c>ExecuteAttack</c> 0x0056C8C0 sets the repeat flag only then, and ACE's
/// <c>Player_Melee</c> and <c>Player_Missile</c> repeat only with <c>AutoRepeatAttacks</c>); without it the swing's 0x01A7 ends the run. With it: a selection change while a run goes sends CancelAttack and ends the repeat
/// (<see cref="OnSelectionChanged"/>, <c>RecvNotice_SelectionChanged</c> 0x0056CAD0), and so do the failure codes 0x23, 0x36, 0x3E, 0x43 and 0x3F7 in a WeenieError or a UseDone
/// (<c>ClientCommunicationSystem::HandleFailureEvent</c> 0x00572760, <c>ClientUISystem::Handle_Item__UseDone</c> 0x005656A0). Those two cancels act only on this driver's own runs (a person's): a Host or
/// Automation run belongs to its caller, which selects its targets itself, and ACE's CancelAttack also cancels the player's MoveTo (<c>Player_Melee.HandleActionCancelAttack</c>), so a cancel under a hunt
/// would stop its approach (a Lifestone rule; retail has no such caller). <see cref="AbortAutomaticAttack"/> (Escape) and <see cref="OnJumpStarted"/> (a jump) act on any run, as a person's key does.</para>
/// <para>Not read: <c>PlayerInReadyPosition</c> (not mapped to 11.6096; the build never waits for the player's motions, <c>TODO(m4-ready-position)</c>) and <c>ObjectIsAttackable</c> (0x0056B340; <c>TODO(m3-attackable-rule)</c>: any selection counts).</para>
/// </remarks>
public sealed partial class AttackPowerDriver : IDisposable
{
    /// <summary>The seconds a full bar takes outside the dual-wield stance (<c>GetPowerBarLevel</c>; <see cref="JumpCharge.FillSeconds"/>).</summary>
    public const double BuildSeconds = JumpCharge.FillSeconds;

    /// <summary>Retail's line for an attack with nothing selected (<c>StartAttackRequest</c>, <c>ExecuteAttack</c>).</summary>
    public const string NoTargetText = "You must select a valid combat target before attacking";

    private readonly IGameSessionView _session;
    private readonly IPowerBarNotices _notices;
    private readonly Func<double> _clock;
    private readonly Func<uint> _selected;
    private readonly Func<float> _uiPower;
    private readonly Func<bool> _advanced;
    private readonly Action<string>? _say;
    private readonly Action<bool>? _tickWanted;
    private readonly Action<string>? _todo;
    private readonly Func<bool>? _autoRepeat;
    private readonly IDisposable _requested;
    private readonly IDisposable _changed;
    private readonly IDisposable _jump;
    private readonly IDisposable _chat;
    private readonly IDisposable _useDone;
    private double _start;
    private bool _building;
    private bool _automatic;
    private bool _requestInProgress;
    private bool _attackInProgress;
    private bool _pending;
    private bool _repeating;

    // True for a run this driver began (ActionSource.Ui); the slider re-send of HandleAttackDoneEvent (0x0056D250) belongs to the combat system's own run only (1.3-R1).
    private bool _ownRun;
    private bool _queued;
    private bool _sending;
    private float _queuedPower;
    private AttackHeight _queuedHeight;
    private ActionHandle? _handle;

    // EndAttackRequest's second send at the slider's power: its outcome is only logged, so a refused second never ends the first's run.
    private ActionHandle? _secondHandle;

    /// <summary>
    /// A driver over <paramref name="session"/>. <paramref name="clock"/> is the UI manager's time in seconds; <paramref name="selected"/> the selected object (0: none); <paramref name="uiPower"/> the slider (0..1);
    /// <paramref name="autoRepeat"/> the AutoRepeatAttack option (null: on, ACE's default word has the bit).
    /// </summary>
    public AttackPowerDriver(IGameSessionView session, IPowerBarNotices notices, Func<double> clock, Func<uint> selected, Func<float> uiPower, Func<bool> advanced, Action<string>? say, Action<bool>? tickWanted, Action<string>? todo = null, Func<bool>? autoRepeat = null)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _notices = notices ?? throw new ArgumentNullException(nameof(notices));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _selected = selected ?? throw new ArgumentNullException(nameof(selected));
        _uiPower = uiPower ?? throw new ArgumentNullException(nameof(uiPower));
        _advanced = advanced ?? throw new ArgumentNullException(nameof(advanced));
        _say = say;
        _tickWanted = tickWanted;
        _todo = todo;
        _autoRepeat = autoRepeat;
        _requested = session.Events.Subscribe<AttackRequested>(OnAttackRequested);
        _changed = session.Events.Subscribe<AttackChanged>(OnAttackChanged);
        _jump = session.Events.Subscribe<JumpBarChanged>(OnJumpBarChanged);
        _chat = session.Events.Subscribe<ChatReceived>(OnChatReceived);
        _useDone = session.Events.Subscribe<UseDone>(OnUseDone);
    }

    // The codes ClientCommunicationSystem::HandleFailureEvent (0x00572760) aborts a repeating run on (names: ACE WeenieError.cs): MotionFailure, ActionCancelled, YouAreTooTiredToDoThat,
    // NoMtableData, YouAreTooFatiguedToAttack.
    private static readonly uint[] AbortCodes = [0x23, 0x36, 0x3E, 0x43, 0x3F7];

    /// <summary><c>RepeatAttackInProgress</c> (0x0056B5A0) with this driver's own read of the option (<see cref="RepeatInProgress"/>).</summary>
    public bool RepeatAttackInProgress => RepeatInProgress(AutoRepeat);

    /// <summary>How many CancelAttacks this driver sent.</summary>
    public int Cancels { get; private set; }

    /// <summary>
    /// <c>RecvNotice_SelectionChanged</c> (0x0056CAD0), called at once by whoever changes the selection: with the option on, while this driver's own run goes (<see cref="RepeatInProgress"/>'s test: an
    /// attack in progress or the bar of mode 1) and <see cref="AbortAutomaticAttack"/>'s four fields allow it (a reply pending, a press held, an attack in progress or the repeat on), CancelAttack, the
    /// repeat ended and a charging bar of mode 1 hidden. A sent swing the server has not commenced yet is no attack in progress, so on the advanced bar it is not cancelled.
    /// </summary>
    public void OnSelectionChanged()
    {
        if (AutoRepeat && OwnRun && (_attackInProgress || Mode == PowerBarMode.Combat) && (_pending || _requestInProgress || _attackInProgress || _repeating))
        {
            Cancel();
        }
    }

    /// <summary>
    /// <c>AbortAutomaticAttack</c> (0x0056BBD0), a moving Escape's last step: only when a reply is pending, a press is held, an attack is in progress or the repeat is on, the CancelAttack goes out
    /// (GameAction 0x01B7, ACE <c>Player.HandleActionCancelAttack</c>), the repeat ends, and a bar building in mode 1 hides. True when it acted.
    /// </summary>
    public bool AbortAutomaticAttack()
    {
        if (!_pending && !_requestInProgress && _handle is null && !_repeating)
        {
            return false;
        }

        Cancel();
        return true;
    }

    // A person's run: begun by this driver's press or send, never a Host or Automation run's bar.
    private bool OwnRun => _requestInProgress || _ownRun;

    private void Cancel()
    {
        _session.Actions.CancelAttack(ActionSource.Ui);
        Cancels++;
        var building = _building;
        _repeating = false;
        if (building && Mode == PowerBarMode.Combat)
        {
            HidePowerBar();
        }
    }

    private void OnChatReceived(in ChatReceived e)
    {
        if (e.Line.Kind == ChatKind.WeenieError)
        {
            OnFailure(e.Line.ChatType);
        }
    }

    private void OnUseDone(in UseDone e)
    {
        if (e.WeenieError != 0)
        {
            OnFailure(e.WeenieError);
        }
    }

    // HandleFailureEvent (0x00572760): one of the five codes during a repeating run aborts it; only this driver's own runs (the class remarks).
    private void OnFailure(uint code)
    {
        if (Array.IndexOf(AbortCodes, code) >= 0 && RepeatAttackInProgress && OwnRun)
        {
            AbortAutomaticAttack();
        }
    }

    /// <summary>The bar in use (<c>powerBarMode</c>), <see cref="PowerBarMode.Undefined"/> when none.</summary>
    public PowerBarMode Mode { get; private set; }

    /// <summary>The level last shown (<c>latestPowerBarLevel</c>).</summary>
    public float LatestLevel { get; private set; }

    /// <summary>The attack height asked for (<c>requestedAttackHeight</c>; medium at first).</summary>
    public AttackHeight RequestedHeight { get; private set; } = AttackHeight.Medium;

    /// <summary>The power the attack will be (or was) sent with (<c>requestedAttackPower</c>).</summary>
    public float RequestedPower { get; private set; }

    /// <summary>True while a press is held (<c>attackRequestInProgress</c>).</summary>
    public bool RequestInProgress => _requestInProgress;

    /// <summary>True while the bar charges (<c>buildInProgress</c>); the clock then needs <see cref="Tick"/> every frame.</summary>
    public bool Building => _building;

    /// <summary>True from the send to the 0x01A7 that answers it (<c>attackServerResponsePending</c>).</summary>
    public bool ResponsePending => _pending;

    /// <summary>True from the swing's start (<c>HandleCommenceAttackEvent</c>) to its 0x01A7 (<c>HandleAttackDoneEvent</c>): retail's <c>attackInProgress</c>.</summary>
    public bool AttackInProgress => _attackInProgress;

    /// <summary>How many attacks this driver sent itself (the window's clicks).</summary>
    public int Sends { get; private set; }

    /// <summary>
    /// The attack's level now (<c>GetPowerBarLevel</c>): seconds since the build began over 1.0, or 0.8 in the DualWieldCombat style, 0..1; 0 when no build runs. While the jump bar charges it is the attack's own build, held
    /// apart from the jump's; under <c>--retail-power-bar</c> it is the jump's, as retail's one build is.
    /// </summary>
    public float Level()
    {
        if (Mode == PowerBarMode.Jump)
        {
            if (RetailSharedBuild)
            {
                return _building ? JumpLevel : 0f;
            }

            return _attackBuilding ? BuildLevel(_attackStart) : 0f;
        }

        return _building ? BuildLevel(_start) : 0f;
    }

    /// <summary><c>SetRequestedAttackHeight</c> (0x0056D640), a mouse down on a height button: remembers the height and starts the request when it changed or none is in progress.</summary>
    public void PressHeight(AttackHeight height)
    {
        var changed = RequestedHeight != height;
        RequestedHeight = height;
        if (changed || !_requestInProgress)
        {
            StartAttackRequest();
        }
    }

    /// <summary>
    /// <c>EndAttackRequest(height, USE_POWER_BAR_LEVEL)</c> (0x0056CE30), the click on a height button. A click with no press before it (an automated click through the element message) starts the request first, as the press would
    /// have; retail does nothing then (<c>TODO(m4-click-without-press)</c>).
    /// </summary>
    public void ReleaseHeight(AttackHeight height)
    {
        if (!_requestInProgress)
        {
            _todo?.Invoke("TODO(m4-click-without-press): a click on an attack button came with no mouse down before it; the request starts now, as the press would have (retail's EndAttackRequest does nothing without one)");
            RequestedHeight = height;
            StartAttackRequest();
            if (!_requestInProgress)
            {
                return; // nothing selected: the line was said
            }
        }

        RequestedHeight = height;
        EndAttackRequest(-1f);
    }

    /// <summary>
    /// <c>ClientCombatSystem::RepeatAttackInProgress</c> (11.6096 0x0056B5A0), Escape's test: the AutoRepeatAttack option (<paramref name="autoRepeatOption"/>, the caller's read) and either an attack in
    /// progress (<see cref="AttackInProgress"/>: from the swing's start to its 0x01A7, not the send before it) or the combat window's own bar in use (<c>powerBarMode</c> 1,
    /// <see cref="PowerBarMode.Combat"/> only).
    /// </summary>
    public bool RepeatInProgress(bool autoRepeatOption) => autoRepeatOption && (_attackInProgress || Mode == PowerBarMode.Combat);

    /// <summary>One frame of <c>UseTime</c> (0x0056CF40): the level rises; a build that reached its power sends the attack or stops.</summary>
    public void Tick()
    {
        if (Mode == PowerBarMode.Jump)
        {
            if (_building)
            {
                SetLevel(JumpLevel); // UseTime's mode 3: the level only
            }

            if (SplitJump && _attackBuilding)
            {
                AttackUseTime(shown: false); // the attack's own build goes on unseen while the floaty shows the jump
            }
        }
        else if (_building && Mode is PowerBarMode.Combat or PowerBarMode.Advanced)
        {
            AttackUseTime(shown: true);
        }

        if (_requestInProgress && !AttackBuilding && !_pending)
        {
            AttemptStartBuildingAttack();
        }

        if (_handle is { IsCompleted: true, Outcome: { } outcome } && outcome.Kind is ActionOutcomeKind.Refused or ActionOutcomeKind.NotImplemented or ActionOutcomeKind.Cancelled or ActionOutcomeKind.DryRun or ActionOutcomeKind.TimedOut)
        {
            // The send never reached the wire (or was never answered): no 0x01A7 will end this, so the bar ends here; a charging jump bar is the jump's and stays.
            _handle = null;
            _pending = false;
            _repeating = false;
            if (Mode != PowerBarMode.Jump)
            {
                HidePowerBar();
            }
        }

        if (_secondHandle is { IsCompleted: true } second)
        {
            if (second.Outcome is { } done && done.Kind is not (ActionOutcomeKind.Confirmed or ActionOutcomeKind.Local))
            {
                _todo?.Invoke($"power bar: the second attack at the slider's power ended {done.Kind}; the first's run goes on");
            }

            _secondHandle = null;
        }

        WantTick();
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _requested.Dispose();
        _changed.Dispose();
        _jump.Dispose();
        _chat.Dispose();
        _useDone.Dispose();
    }

    private void StartAttackRequest()
    {
        if (!_advanced() && _selected() == 0)
        {
            _say?.Invoke(NoTargetText);
            return;
        }

        _requestInProgress = true;
        RequestedPower = 1f;
        if (SplitJump)
        {
            _attackAutomatic = false;
        }
        else
        {
            _automatic = false;
        }

        AttemptStartBuildingAttack();
    }

    // AttemptStartBuildingAttack (0x0056C850). A new bar reads the option as it is now; while the jump bar shows, the attack's build begins apart from it, unseen.
    private void AttemptStartBuildingAttack()
    {
        if (SplitJump)
        {
            if (!_attackBuilding)
            {
                _attackMode = _advanced() ? PowerBarMode.Advanced : PowerBarMode.Combat;
                _attackBuilding = true;
                _attackStart = _clock();
                _tickWanted?.Invoke(true);
            }

            return;
        }

        if (_building)
        {
            return;
        }

        var mode = _advanced() ? PowerBarMode.Advanced : PowerBarMode.Combat;
        if (Mode is PowerBarMode.Combat or PowerBarMode.Advanced && Mode != mode)
        {
            HidePowerBar(); // the option changed since the run's bar began: that bar ends before the new one shows
        }

        Mode = mode;
        _notices.Begin(Mode);
        _building = true;
        _start = _clock();
        SetLevel(0f);
        RestartSharedJumpBuild();
        _tickWanted?.Invoke(true);
    }

    // EndAttackRequest (0x0056CE30). A replay is HandleAttackDoneEvent's kept click: retail makes it with no reply pending (its slider re-send expects none), so it is never queued again.
    private void EndAttackRequest(float power, bool replay = false)
    {
        if (!_requestInProgress)
        {
            return;
        }

        _requestInProgress = false;
        var level = Level();
        var slider = _uiPower();
        var advanced = BarAdvanced;
        if (power < 0f)
        {
            RequestedPower = advanced ? level : slider >= level ? slider : level;
        }
        else
        {
            RequestedPower = power;
        }

        if (_pending && !replay)
        {
            _queued = true;
            _queuedPower = RequestedPower;
            _queuedHeight = RequestedHeight;
        }
        else if (advanced || slider <= level || _repeating)
        {
            ExecuteAttack(RequestedHeight);
            if (!advanced && RequestedPower > slider)
            {
                RequestedPower = slider; // the second ExecuteAttack, at the slider's power
                ExecuteAttack(RequestedHeight, second: true);
            }
        }

        // Otherwise the build goes on and UseTime sends the attack the frame its level reaches the power. While the jump bar shows, that is the attack's own build; under --retail-power-bar it is the jump's, whose UseTime
        // only redraws, so the click is lost (and FinishJump clears the build).
    }

    // One frame of UseTime's attack part: the level rises; a build that reached its power stops (automatic) or sends the click. Shown is false for the attack's build held apart while the jump bar shows.
    private void AttackUseTime(bool shown)
    {
        var level = Level();
        if (_requestInProgress || BarAdvanced || level < RequestedPower)
        {
            if (shown)
            {
                SetLevel(level);
            }

            return;
        }

        if (shown)
        {
            SetLevel(Math.Min(RequestedPower, level));
        }

        if (SplitJump ? _attackAutomatic : _automatic)
        {
            if (SplitJump)
            {
                _attackBuilding = false;
            }
            else
            {
                _building = false;
            }
        }
        else if (!RetailSharedBuild && _session.Actions.Move.InTheAir)
        {
            // Lifestone's rule: ACE refuses an attack while the body is in the air (HandleActionTargetedMeleeAttack, Player_Melee.cs 75, and Player_Missile.cs 64 @95ef426d: YouCantDoThatWhileInTheAir), so a click
            // waiting for its build, such as one held through a jump, is sent once the body is on the ground. Retail sends it and is refused (--retail-power-bar).
        }
        else
        {
            ExecuteAttack(RequestedHeight);
        }
    }

    private void ExecuteAttack(AttackHeight height, bool second = false)
    {
        if (SplitJump)
        {
            _attackBuilding = false; // the attack's own build; the jump's charge is never touched
        }
        else
        {
            _building = false;
            if (RetailSharedBuild && _session.Actions.Move.JumpBarCharging)
            {
                _session.Actions.Move.StopJumpBuild(); // retail's one build, cleared whatever bar it shows: the jump then goes at MIN_JUMP_EXTENT
            }
        }

        var target = _selected();
        var mode = _session.State.Self.Qualities.CombatMode;
        ActionHandle? handle = null;
        _sending = true;
        try
        {
            if (target != 0 && mode == CombatModes.Melee)
            {
                handle = _session.Actions.Attack(target, height, RequestedPower, ActionSource.Ui);
            }
            else if (target != 0 && mode == CombatModes.Missile)
            {
                handle = _session.Actions.MissileAttack(target, height, RequestedPower, ActionSource.Ui);
            }
        }
        finally
        {
            _sending = false;
        }

        if (target == 0)
        {
            _say?.Invoke(NoTargetText);
        }

        if (handle is not null)
        {
            Sends++;
            _powerKnown = true;
            if (second)
            {
                _secondHandle = handle;
            }
            else
            {
                _handle = handle;
            }

            _repeating = AutoRepeat; // ExecuteAttack sets the repeat flag only with the option
            _ownRun = true;
            _pending = true;
        }

        if (!_pending)
        {
            if (SplitJump)
            {
                _attackMode = PowerBarMode.Undefined; // nothing sent: the attack's bar ends; the jump's stays
            }
            else
            {
                HidePowerBar();
            }
        }

        WantTick();
    }

    // A send from any other source (the hunt loop, a tool): the bar shows the attack as HandleCommenceAttackEvent does for a reply, charging up to the power sent.
    private void OnAttackRequested(in AttackRequested e)
    {
        if (e.Source == ActionSource.Ui && (_handle is not null || _secondHandle is not null || _sending))
        {
            return; // this driver's own send: the bar is begun already
        }

        if (Mode == PowerBarMode.Jump && RetailSharedBuild)
        {
            // Lifestone's rule (retail has no sender but its own window): another source's run during the jump's charge leaves retail's one bar to the jump.
            RequestedPower = e.Power;
            _powerKnown = true;
            _pending = true;
            _repeating = AutoRepeat;
            _ownRun = false;
            return;
        }

        if (_pending && AttackMode != PowerBarMode.Undefined)
        {
            return; // a run is already shown (the new power is queued at the server)
        }

        RequestedPower = e.Power;
        _powerKnown = true;
        _pending = true;
        _repeating = AutoRepeat; // ACE repeats only with the option (Player_Melee, Player_Missile)
        _ownRun = false; // a Host or Automation run: the bar is shown and driven, never re-sent at the slider
        _requestInProgress = false;
        var mode = _advanced() ? PowerBarMode.Advanced : PowerBarMode.Combat;
        if (SplitJump)
        {
            _attackMode = mode; // shown once the jump ends
        }
        else
        {
            Mode = mode;
            _notices.Begin(Mode);
        }

        StartPowerBarBuild(automatic: true);
    }

    private void OnAttackChanged(in AttackChanged e)
    {
        switch (e.State)
        {
            case AttackSequenceState.Started:
                HandleCommenceAttack();
                break;
            case AttackSequenceState.SwingOver:
                HandleAttackDone(0);
                break;
            case AttackSequenceState.Done:
                HandleAttackDone(e.LastWeenieError);
                break;
        }
    }

    // HandleCommenceAttackEvent (0x0056BA60): the swing (or 0x01B8) starts; with no press held the bar shows the requested power and the build ends.
    private void HandleCommenceAttack()
    {
        _pending = true;
        _attackInProgress = true;
        if (_requestInProgress)
        {
            return;
        }

        if (SplitJump)
        {
            // The attack's build ends apart from the jump's, whose bar stays; the attack's bar is shown again once the jump ends.
            _attackBuilding = false;
            if (_attackMode == PowerBarMode.Undefined)
            {
                _attackMode = _advanced() ? PowerBarMode.Advanced : PowerBarMode.Combat;
            }

            WantTick();
            return;
        }

        if (Mode == PowerBarMode.Undefined)
        {
            Mode = _advanced() ? PowerBarMode.Advanced : PowerBarMode.Combat;
            _notices.Begin(Mode);
        }

        if (!_powerKnown)
        {
            RequestedPower = _uiPower(); // no power was ever sent or asked for: the slider's (a power 0 that was sent shows as 0, as retail shows requestedAttackPower)
        }

        SetLevel(RequestedPower);
        _building = false;
        if (RetailSharedBuild && _session.Actions.Move.JumpBarCharging)
        {
            _session.Actions.Move.StopJumpBuild(); // retail: the attack's power shows on the one bar and the one build ends
        }

        WantTick();
    }

    // HandleAttackDoneEvent (0x0056D250).
    private void HandleAttackDone(uint code)
    {
        _pending = false;
        _attackInProgress = false;
        _handle = null;
        if (code != 0 && _repeating)
        {
            _repeating = false; // AbortAutomaticAttack, without the CancelAttack (TODO(m4-attack-done-cancel))
        }

        if (!AutoRepeat)
        {
            _repeating = false; // with the option off the swing's answer ends the run
        }

        if (!_requestInProgress && !BarAdvanced && _repeating && _ownRun && Math.Abs(RequestedPower - _uiPower()) > 0.01f)
        {
            RequestedPower = _uiPower();
            ExecuteAttack(RequestedHeight);
        }

        if (!_repeating)
        {
            if (SplitJump)
            {
                _attackBuilding = false; // the attack's bar ends; the jump's stays
                _attackMode = PowerBarMode.Undefined;
            }
            else if (Mode != PowerBarMode.Jump)
            {
                HidePowerBar(); // retail's rule: the bar in use ends unless it is the jump's
            }
        }
        else if (!_requestInProgress)
        {
            StartPowerBarBuild(automatic: true);
        }

        if (_requestInProgress && !AttackBuilding && !_pending)
        {
            AttemptStartBuildingAttack();
        }

        if (_queued)
        {
            // Retail replays the kept click through StartAttackRequest and EndAttackRequest with the kept power, so the basic UI's second send at the slider follows a held power above it.
            _queued = false;
            var power = _queuedPower;
            RequestedHeight = _queuedHeight;
            StartAttackRequest();
            EndAttackRequest(power, replay: true);
        }

        WantTick();
    }

    // StartPowerBarBuild (0x0056BAF0). While the jump bar shows, the attack's build restarts apart from it; under --retail-power-bar the one build restarts, the jump's charge with it.
    private void StartPowerBarBuild(bool automatic)
    {
        if (SplitJump)
        {
            if (_attackMode != PowerBarMode.Undefined)
            {
                _attackBuilding = true;
                _attackAutomatic = automatic;
                _attackStart = _clock();
                _tickWanted?.Invoke(true);
            }

            return;
        }

        if (Mode == PowerBarMode.Undefined)
        {
            return;
        }

        _building = true;
        _automatic = automatic;
        _start = _clock();
        SetLevel(0f);
        RestartSharedJumpBuild();
        _tickWanted?.Invoke(true);
    }

    // Retail's one build restarted by an attack's build while the jump is pending (StartPowerBarBuild, AttemptStartBuildingAttack): DoJump then reads it.
    private void RestartSharedJumpBuild()
    {
        if (RetailSharedBuild && _session.Actions.Move.JumpBarCharging)
        {
            _session.Actions.Move.RestartJumpBuild();
        }
    }

    private float BuildLevel(double start)
    {
        var seconds = _session.Actions.Move.InterpretedStyle == JumpCharge.DualWieldCombatStyle ? JumpCharge.DualWieldFillSeconds : JumpCharge.FillSeconds;
        return (float)Math.Clamp((_clock() - start) / seconds, 0.0, 1.0);
    }

    private void WantTick() => _tickWanted?.Invoke(_building || _attackBuilding || _handle is not null || _secondHandle is not null);

    // HidePowerBar (0x0056B5F0): mode 1 sets the combat meter to 0, any other finishes its bar; the mode is forgotten.
    private void HidePowerBar()
    {
        _building = false;
        if (Mode == PowerBarMode.Combat)
        {
            _notices.SetLevel(PowerBarMode.Combat, 0f);
        }
        else if (Mode != PowerBarMode.Undefined)
        {
            _notices.Finish(Mode);
        }

        Mode = PowerBarMode.Undefined;
        LatestLevel = 0f;
    }

    private void SetLevel(float level)
    {
        _notices.SetLevel(Mode, level);
        LatestLevel = level;
    }
}
