namespace Lifestone.Client.Movement;

/// <summary>
/// The movement controller's half of retail <c>ClientCombatSystem</c>'s one power bar build: the jump bar (<c>CommenceJump</c> 11.6096 0x0056BCD0 begins it, <c>FinishJump</c> 0x0056B6F0 ends it). The combat window's driver draws
/// it on the floaty power bar (docs/retail-ui.md section 23.8.1).
/// </summary>
public interface IPowerBarSource
{
    /// <summary>True when <c>CommenceJump</c>'s charge began the jump bar; false when <c>FinishJump</c> ended a pending jump's bar (the release, a lost focus, the server taking control).</summary>
    event Action<bool>? JumpBarChanged;

    /// <summary>True while a jump is pending (<c>jump_pending</c>).</summary>
    bool JumpCharging { get; }

    /// <summary>The jump bar's level now (<c>GetPowerBarLevel</c> 0x0056BB20 at the controller's clock), 0 when it does not build.</summary>
    float JumpBarLevel { get; }

    /// <summary>The player's interpreted motion style (<c>current_style</c>), which <c>GetPowerBarLevel</c>'s divisor reads for an attack's bar too.</summary>
    uint InterpretedStyle { get; }

    /// <summary>Retail's shared build cleared by an attack (<c>ExecuteAttack</c> 0x0056C8C0, <c>HandleCommenceAttackEvent</c> 0x0056BA60): the pending jump then goes at the minimum extent. Only <c>--retail-power-bar</c> calls it.</summary>
    void StopJumpBuild();

    /// <summary>Retail's shared build restarted by a swing's 0x01A7 (<c>StartPowerBarBuild</c> 0x0056BAF0): the jump's charge starts again from 0. Only <c>--retail-power-bar</c> calls it.</summary>
    void RestartJumpBuild();
}
