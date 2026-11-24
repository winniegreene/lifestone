using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;

namespace Lifestone.Client.RetailUi.Panels;

// Retail-gap slice S22 (power-bar): The advanced combat bottom power bar and the jump bar (cache/ui/retail-gap-review-2026-11-22.md). This file is the slice's seam: fill the two hooks and edit nothing else of GamePanels.
// The floaty power bar 0x10000613 is retail's only receiver of the power bar notices (docs/retail-ui.md section 23.8.1); the combat window's driver sends them to it (GameCombatPanel.PowerBarNotices).
public sealed partial class GamePanels
{
    // The UI element classes the slice needs (UiClassRegistry.Register), called from GamePlayScreen.RegisterClasses. gmFloatyPowerBarUI is registered here only.
    private static partial void RegisterS22Classes(UiClassRegistry registry)
    {
        registry.Register(UiFloatyPowerBar.RetailClassId, static (in UiElementInit init) => new UiFloatyPowerBar(init)); // gmFloatyPowerBarUI::Register (11.6096 0x004D1D10)
    }

    // One Queue call per controller; each is built in a staged unit of its own (under 8 ms), after the shell's other controllers.
    private partial void QueueS22()
    {
        Queue(static p =>
        {
            if (p.Screen.Root?.GetChildRecursive(UiFloatyPowerBar.FloatyWindowId) is UiFloatyPowerBar floaty)
            {
                floaty.Attach(p.Context);
            }
            else
            {
                p.Context.Manager.Services.Log.Error(UiElementManager.Category, "gmFloatyPowerBarUI: the gameplay layout has no floaty power bar 0x10000613; the advanced attack and the jump show no bar (TODO(s22-floaty-powerbar-missing))");
            }

            return null;
        });
    }
}
