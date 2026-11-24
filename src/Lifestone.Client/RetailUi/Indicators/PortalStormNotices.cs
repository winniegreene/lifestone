using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Indicators;

/// <summary>
/// The shell's portal storm indicator driver (docs/retail-ui.md section 23.23): it hears the session's <see cref="PortalStormChanged"/> (retail's
/// <c>CM_Misc::SendNotice_PortalStormLevel</c>, 11.6096 0x006B04C0) and passes the level to the shell's <see cref="UiPortalStormIndicator"/>
/// (<c>RecvNotice_PortalStormLevel</c> 0x004E6FD0). The storm's chat lines and the player's script are the session's (<c>GameStateReducer.Support.cs</c>).
/// </summary>
/// <remarks>
/// The end-of-retail gameplay root holds no indicator (its only instance is element 0x100000F1 of layout 0x21000015, which nothing reaches), so in the game this driver
/// finds none, says so once, and passes nothing on; it works for any layout that holds one.
/// </remarks>
public sealed class PortalStormNotices : IDisposable
{
    private readonly ILogSink _log;
    private readonly IDisposable _subscription;
    private bool _disposed;

    /// <summary>Hears <paramref name="session"/>'s storm levels for the indicator under <paramref name="shellRoot"/>, if there is one.</summary>
    public PortalStormNotices(IGameSessionView session, UiElement? shellRoot, ILogSink log)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(log);
        _log = log;
        Indicator = shellRoot?.GetChildRecursive(UiPortalStormIndicator.RetailInstanceId) as UiPortalStormIndicator;
        if (Indicator is null)
        {
            log.Info(UiElementManager.Category, "the end-of-retail layout has no portal storm indicator (layout 0x21000015 only); the storm shows as its chat lines and the player's script");
        }

        _subscription = session.Events.Subscribe<PortalStormChanged>(OnStorm);
    }

    /// <summary>The shell's indicator, or null (the end-of-retail layout has none).</summary>
    public UiPortalStormIndicator? Indicator { get; }

    /// <summary>The storm levels heard so far.</summary>
    public int Heard { get; private set; }

    /// <summary>Makes the driver for <paramref name="screen"/>'s shell.</summary>
    public static PortalStormNotices For(UiLoginContext context, GamePlayScreen screen)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(screen);
        return new PortalStormNotices(context.Session, screen.Root, context.Manager.Services.Log);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _subscription.Dispose();
    }

    private void OnStorm(in PortalStormChanged change)
    {
        Heard++;
        Indicator?.Update(change.Extent);
        if (change.Notice == PortalStormNotice.Stormed)
        {
            // CM_Misc::SendNotice_PlayerPortalStormed (11.6096 0x006B0470): no listener of it was found in the 11.4186 decompile.
            _log.Debug(UiElementManager.Category, "the player was portal stormed; retail's notice of it has no listener");
        }
    }
}
