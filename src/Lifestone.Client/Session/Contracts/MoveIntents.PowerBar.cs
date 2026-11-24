using Lifestone.Client.Movement;

namespace Lifestone.Client.Session.Contracts;

/// <summary>The bound controller's jump bar, published on the session's bus as <see cref="JumpBarChanged"/> (docs/retail-ui.md section 23.8.1).</summary>
public sealed partial class MoveIntents
{
    private IPowerBarSource? _powerBar;

    /// <summary>The bound controller's jump bar level (<see cref="IPowerBarSource.JumpBarLevel"/>), 0 while nothing is bound or it has no bar.</summary>
    public float JumpBarLevel => _powerBar?.JumpBarLevel ?? 0f;

    /// <summary>True while the bound controller's jump is pending (its bar charges).</summary>
    public bool JumpBarCharging => _powerBar?.JumpCharging == true;

    /// <summary>The bound controller's interpreted motion style (<see cref="IPowerBarSource.InterpretedStyle"/>), 0 while nothing is bound.</summary>
    public uint InterpretedStyle => _powerBar?.InterpretedStyle ?? 0;

    /// <summary>Retail's shared build cleared by an attack (<see cref="IPowerBarSource.StopJumpBuild"/>); the <c>--retail-power-bar</c> glitch only.</summary>
    internal void StopJumpBuild() => _powerBar?.StopJumpBuild();

    /// <summary>Retail's shared build restarted by a swing (<see cref="IPowerBarSource.RestartJumpBuild"/>); the <c>--retail-power-bar</c> glitch only.</summary>
    internal void RestartJumpBuild() => _powerBar?.RestartJumpBuild();

    // The old controller's bar ends for the UI (it is no longer the player's), and a new controller already charging begins one.
    private void RebindPowerBar(IPlayerMovementIntents? now)
    {
        if (_powerBar is { } old)
        {
            old.JumpBarChanged -= OnJumpBarChanged;
            _powerBar = null;
            if (old.JumpCharging)
            {
                _api.PublishJumpBar(charging: false, rebound: true);
            }
        }

        if (now is IPowerBarSource source)
        {
            _powerBar = source;
            source.JumpBarChanged += OnJumpBarChanged;
            if (source.JumpCharging)
            {
                _api.PublishJumpBar(charging: true, rebound: true);
            }
        }
    }

    private void OnJumpBarChanged(bool charging) => _api.PublishJumpBar(charging, rebound: false);
}
