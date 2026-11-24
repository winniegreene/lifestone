namespace Lifestone.Client.Session.Contracts;

/// <summary>
/// The jump bar began (<paramref name="Charging"/> true: retail's <c>SendNotice_BeginPowerbar(3)</c> from <c>ClientCombatSystem::CommenceJump</c>, 11.6096 0x0056BCD0) or ended (false: <c>FinishJump</c>, 0x0056B6F0). Raised for
/// every bound movement controller's jump, a person's or automation's (<see cref="MoveIntents"/>; docs/retail-ui.md section 23.8.1).
/// </summary>
/// <param name="Charging">True when the charge began, false when the pending jump ended.</param>
/// <param name="Rebound">True when the bar began or ended because another controller was bound, not because the controller charged or jumped: a rebind to a controller already charging is no <c>CommenceJump</c>.</param>
/// <param name="Time">The session's frame time.</param>
public readonly record struct JumpBarChanged(bool Charging, bool Rebound, double Time) : IGameEvent;
