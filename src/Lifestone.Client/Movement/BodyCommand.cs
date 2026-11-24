using Lifestone.Data.Motion;

namespace Lifestone.Client.Movement;

/// <summary>Which call of the player's body a <see cref="BodyCommand"/> is (11.6096 addresses).</summary>
public enum BodyCommandKind
{
    /// <summary><c>CPhysicsObj::DoMotion</c> (0x00510AF0).</summary>
    DoMotion,

    /// <summary><c>CPhysicsObj::StopMotion</c> (0x00510BA0).</summary>
    StopMotion,

    /// <summary><c>CPhysicsObj::StopCompletely</c> (0x00510C50).</summary>
    StopCompletely,

    /// <summary><c>CPhysicsObj::cancel_moveto</c> (0x00510CC0).</summary>
    CancelMoveTo,

    /// <summary><c>CPhysicsObj::StopInterpolating</c> (0x0050F610).</summary>
    StopInterpolating,

    /// <summary><c>CMotionInterp::set_hold_run</c> (0x00529780), cancelling a MoveTo.</summary>
    SetHoldRun,

    /// <summary><c>CMotionInterp::charge_jump</c> (0x00528DD0).</summary>
    ChargeJump,

    /// <summary><c>CMotionInterp::jump</c> (0x00529390).</summary>
    Jump,
}

/// <summary>
/// One call <see cref="PlayerMovementController"/> made into the player's body, as it made it, with the body's answer: the motion and its
/// parameters, the run key's state, or the jump's extent. The retail oracle hands each to the client's own body (docs/retail-oracle.md,
/// "Lockstep").
/// </summary>
/// <param name="Kind">The call.</param>
/// <param name="Motion">The motion of a <see cref="BodyCommandKind.DoMotion"/> or <see cref="BodyCommandKind.StopMotion"/>.</param>
/// <param name="Parameters">Their parameters.</param>
/// <param name="Run">The run key of a <see cref="BodyCommandKind.SetHoldRun"/>.</param>
/// <param name="Extent">The extent of a <see cref="BodyCommandKind.Jump"/>.</param>
/// <param name="Result">What the body answered (None for the calls that answer nothing).</param>
public readonly record struct BodyCommand(
    BodyCommandKind Kind, uint Motion = 0, MovementParameters Parameters = default, bool Run = false, float Extent = 0f, WeenieError Result = WeenieError.None);
