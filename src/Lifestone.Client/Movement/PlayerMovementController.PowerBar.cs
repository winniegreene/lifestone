namespace Lifestone.Client.Movement;

/// <summary>The controller's jump bar, told to the UI (<see cref="IPowerBarSource"/>; docs/retail-ui.md section 23.8.1).</summary>
public sealed partial class PlayerMovementController : IPowerBarSource
{
    /// <inheritdoc/>
    public event Action<bool>? JumpBarChanged;

    /// <inheritdoc/>
    public float JumpBarLevel => (float)Jump.GetPowerBarLevel(_now, _motion.Interpreted.CurrentStyle);

    /// <inheritdoc/>
    public uint InterpretedStyle => _motion.Interpreted.CurrentStyle;

    /// <inheritdoc/>
    public void StopJumpBuild() => Jump.StopBuilding();

    /// <inheritdoc/>
    public void RestartJumpBuild() => Jump.Restart(_now);

    private void RaiseJumpBar(bool charging) => JumpBarChanged?.Invoke(charging);
}
