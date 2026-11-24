using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.RetailUi.Screens;

namespace Lifestone.Client.RetailUi.Panels;

// Retail-gap slice S18 (radar-windows): The radar's blip tooltip, coordinates and lock, window lock buttons, the combat boxes' tooltips (cache/ui/retail-gap-review-2026-11-22.md). This file is the slice's seam: fill the two hooks and edit nothing else of GamePanels.
public sealed partial class GamePanels
{
    /// <summary>The UI lock (docs/retail-ui.md section 21.4, "The lock"), or null before the staged wiring ran or without a root and options.</summary>
    public GameWindowLocks? WindowLocks { get; private set; }

    // Nothing: gmRadarUI (UiRadarElement) and UIOption_Checkbox are registered by GamePlayScreen.RegisterClasses.
    private static partial void RegisterS18Classes(UiClassRegistry registry)
    {
    }

    // Two wiring units and no page (the D2 pattern): the radar's selection and coordinates option, then the UI lock.
    private partial void QueueS18()
    {
        Queue(static p =>
        {
            p.WireS18Radar();
            return null;
        });
        Queue(static p =>
        {
            p.WireS18Locks();
            return null;
        });
    }

    private void WireS18Radar()
    {
        if (Screen.RadarUi is not { } radar)
        {
            Context.Manager.LogOnce("s18:radar", LogSeverity.Error, "the radar is missing: no blip names, coordinates or lock button (TODO(g4-radar-class))");
            return;
        }

        radar.SelectRequester = guid => Screen.SelectionUi?.SelectRequester?.Invoke(guid); // read at the click: the play mode sets the requester later (as the paperdoll's, B2)
        radar.CoordinatesOnRadar = () => Screen.Options?.Get(PlayerOptionTable.CoordinatesOnRadar) == true;
    }

    private void WireS18Locks()
    {
        if (Screen.Root is not { } root || Screen.Options is not { } options)
        {
            Context.Manager.LogOnce("s18:locks", LogSeverity.Error, "TODO(s18-window-lock-layout): the shell has no root or no options; the UI lock is not applied");
            return;
        }

        WindowLocks = new GameWindowLocks(Context.Manager, Context.Session, options, root, Screen.RadarUi);
        WindowLocks.Refresh();
        if (Screen.Chat is { } chat)
        {
            chat.Commands.UiLock = WindowLocks; // @lockui (ClientCommunicationSystem::DoLockUI 0x00571180) toggles the lock the radar's button toggles
        }
    }
}
