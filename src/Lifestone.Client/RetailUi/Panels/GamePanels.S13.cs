using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Panels;

// Retail-gap slice S13 (salvage): The salvage window (gmSalvageUI 0x10000011) (cache/ui/retail-gap-review-2026-11-22.md). This file is the slice's seam: fill the two hooks and edit nothing else of GamePanels.
public sealed partial class GamePanels
{
    // The UI element classes the slice needs (UiClassRegistry.Register), called from GamePlayScreen.RegisterClasses.
    private static partial void RegisterS13Classes(UiClassRegistry registry)
    {
        registry.Register(GameSalvagePanel.RetailClassId, static (in UiElementInit init) => new GameSalvagePanel(init)); // gmSalvageUI::Register, 11.6096 0x004CBF50
    }

    // One Queue call per controller; each is built in a staged unit of its own (under 8 ms), after the shell's other controllers.
    private partial void QueueS13()
    {
        Queue(static p =>
        {
            if (p.Screen.Root?.GetChildRecursive(GameSalvagePanel.WindowId) is GameSalvagePanel window)
            {
                window.Attach(p.Context);
            }
            else
            {
                p.Context.Manager.Services.Log.Error(UiElementManager.Category, "gmSalvageUI: the gameplay layout has no salvage window 0x1000005E (TODO(salvage-window-missing))");
            }

            // CPlayerSystem::UsingItem's result 6 (an owned Ust) is CM_Inventory::SendNotice_OpenSalvagePanel: the item use (queued before this unit) opens the window through the Action API.
            if (p.Context.Manager.ItemUse is GameItemUse use)
            {
                var actions = p.Context.Session.Actions;
                use.OpenSalvagePanel = tool =>
                {
                    actions.OpenSalvagePanel(tool, ActionSource.Ui);
                    return true;
                };
            }

            return null;
        });
    }
}
