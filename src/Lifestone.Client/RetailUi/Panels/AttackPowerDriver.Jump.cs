using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// The jump's half of <c>ClientCombatSystem</c>'s one power bar build (docs/retail-ui.md section 23.8.1): the bound movement controller's jump bar (<see cref="JumpBarChanged"/>) shows on the floaty power bar in mode 3, in both
/// combat UIs. Retail's attack and jump share the build; Lifestone keeps them apart, and <see cref="RetailSharedBuild"/> (<c>--retail-power-bar</c>) restores the sharing.
/// </summary>
public sealed partial class AttackPowerDriver
{
    // The attack's own bar while the jump bar shows (the default build only): its mode, its build and the clock it began at. It goes on unseen and is shown again when the jump ends.
    private PowerBarMode _attackMode;
    private bool _attackBuilding;
    private bool _attackAutomatic;
    private double _attackStart;

    // True once a power was sent or asked for (requestedAttackPower set): a 0x01B8 then shows it as it is, even 0.
    private bool _powerKnown;

    /// <summary>
    /// True for retail's one build (<c>--retail-power-bar</c>): an attack released while the jump is pending takes the jump's level and clears the build (the jump then goes at <c>MIN_JUMP_EXTENT</c>), an attack's new build restarts
    /// the jump's charge, a 0x01B8 shows the attack's power on the jump bar and clears it, a swing's 0x01A7 restarts the jump's charge, and a basic click released then below the slider is lost.
    /// </summary>
    public bool RetailSharedBuild { get; set; }

    /// <summary>The AutoRepeatAttack option now (<c>PlayerModule::AutoRepeatAttack</c>, 11.6096 0x005D3A90); on when no reader was given (ACE's default word has the bit).</summary>
    public bool AutoRepeat => _autoRepeat?.Invoke() ?? true;

    /// <summary>True while the attack's own build runs apart from the jump bar shown (the default build): its level is <see cref="Level"/>.</summary>
    public bool AttackBuildingDuringJump => SplitJump && _attackBuilding;

    private float JumpLevel => _session.Actions.Move.JumpBarLevel;

    // The jump bar shows and the attack's bar is held apart from it (the default build).
    private bool SplitJump => Mode == PowerBarMode.Jump && !RetailSharedBuild;

    private bool AttackBuilding => SplitJump ? _attackBuilding : _building;

    private PowerBarMode AttackMode => SplitJump ? _attackMode : Mode;

    // The advanced combat UI as the bar in use began with it: a change of the option reaches a new bar only (docs/retail-ui.md section 23.8.1). With no attack bar in use, the option now.
    private bool BarAdvanced => AttackMode switch
    {
        PowerBarMode.Combat => false,
        PowerBarMode.Advanced => true,
        _ => _advanced(),
    };

    /// <summary>
    /// <c>ClientCombatSystem::CommenceJump</c>'s combat part (11.6096 0x0056BCD0): with the AutoRepeatAttack option on, a CancelAttack (<c>CM_Combat::Event_CancelAttack</c>, 0x006AA940) and the repeat cleared. Retail sends it at
    /// every allowed charge with the option on, whatever is running and in any combat mode.
    /// </summary>
    public void OnJumpStarted()
    {
        if (!AutoRepeat)
        {
            return;
        }

        _session.Actions.CancelAttack(ActionSource.Ui);
        Cancels++;
        _repeating = false;
    }

    private void OnJumpBarChanged(in JumpBarChanged e)
    {
        if (e.Charging)
        {
            BeginJumpBar(e.Rebound);
        }
        else
        {
            EndJumpBar();
        }
    }

    // CommenceJump (0x0056BCD0), allowed: the old mode's level to 0 (its bar is not finished), the jump's mode, BeginPowerbar(3) and StartPowerBarBuild (its own level 0). A rebind to a controller already charging shows its
    // bar but is no CommenceJump, so it sends no CancelAttack.
    private void BeginJumpBar(bool rebound)
    {
        if (!rebound)
        {
            OnJumpStarted();
        }

        if (Mode != PowerBarMode.Undefined)
        {
            _notices.SetLevel(Mode, 0f);
        }

        if (!RetailSharedBuild && Mode != PowerBarMode.Jump)
        {
            // The attack's bar is held apart: a build (a held press, a click waiting for the slider, a run's automatic build) goes on, and a run's bar is shown again after the jump.
            var attack = Mode is PowerBarMode.Combat or PowerBarMode.Advanced;
            _attackMode = attack ? Mode : PowerBarMode.Undefined;
            _attackBuilding = attack && _building;
            _attackAutomatic = _automatic;
            _attackStart = _start;
        }

        Mode = PowerBarMode.Jump;
        _notices.Begin(PowerBarMode.Jump);
        _building = true;
        _automatic = false;
        _start = _clock();
        SetLevel(0f);
        _tickWanted?.Invoke(true);
    }

    // FinishJump (0x0056B6F0): the build cleared, the bar in use ended and its mode forgotten. In the default build the attack's bar held apart is shown again, with its build where it is; then a held press with no build begins one
    // (UseTime's rule).
    private void EndJumpBar()
    {
        if (Mode != PowerBarMode.Jump && !RetailSharedBuild)
        {
            return; // the jump bar was not shown (nothing to end)
        }

        var split = Mode == PowerBarMode.Jump && !RetailSharedBuild;
        HidePowerBar();
        if (split && _attackMode is PowerBarMode.Combat or PowerBarMode.Advanced && (_attackBuilding || _pending || _repeating))
        {
            Mode = _attackMode;
            _notices.Begin(Mode);
            if (_attackBuilding)
            {
                _building = true;
                _automatic = _attackAutomatic;
                _start = _attackStart;
                SetLevel(Level());
            }
            else
            {
                SetLevel(RequestedPower); // a run's swing: the power asked for, as HandleCommenceAttackEvent shows it
            }
        }

        _attackMode = PowerBarMode.Undefined;
        _attackBuilding = false;
        if (_requestInProgress && !_building && !_pending)
        {
            AttemptStartBuildingAttack();
        }

        WantTick();
    }
}
