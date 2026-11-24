using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;

namespace Lifestone.Client.RetailUi.Panels;

// Retail-gap slice S20 (barber): The barber window (gmBarberUI 0x1000004A) (cache/ui/retail-gap-review-2026-11-22.md). This file is the slice's seam: fill the two hooks and edit nothing else of GamePanels.
// The window is an element of the world view (gmSmartBoxUI), not a host page, so it registers as an element class and its controller only hands it the session (the GamePanels.D1.cs pattern).
public sealed partial class GamePanels
{
    /// <summary>The barber window, once the shell has attached it (the play mode gives it its world: <see cref="GameBarberWindow.LocalEffects"/>); null before, or when the layout has none.</summary>
    public GameBarberWindow? Barber { get; private set; }

    // The UI element classes the slice needs (UiClassRegistry.Register), called from GamePlayScreen.RegisterClasses.
    private static partial void RegisterS20Classes(UiClassRegistry registry)
    {
        registry.Register(GameBarberWindow.RetailClassId, static (in UiElementInit init) => new GameBarberWindow(init)); // gmBarberUI::Register 11.6096 0x004DF290
    }

    // One Queue call per controller; each is built in a staged unit of its own (under 8 ms), after the shell's other controllers.
    private partial void QueueS20()
    {
        Queue(static p =>
        {
            if (p.Screen.Root?.GetChildRecursive(GameBarberWindow.WindowId) is GameBarberWindow window)
            {
                window.Attach(p.Context);
                p.Barber = window;
            }
            else
            {
                p.Context.Manager.Services.Log.Error(UiElementManager.Category, "gmBarberUI: the gameplay layout has no barber window 0x10000598; the server's StartBarber opens nothing (TODO(barber-layout))");
            }

            return null;
        });
    }
}
