using System.Linq;
using Lifestone.Client.RetailUi.Core;

namespace Lifestone.Client.RetailUi.Panels;

// Retail-gap slice S10 (inventory-stacks): Stack splitting, wield from a container, exact drop placement and the drag icon (cache/ui/retail-gap review). This file is the slice's seam: fill the two hooks and edit nothing else of GamePanels.
public sealed partial class GamePanels
{
    // The UI element classes the slice needs (UiClassRegistry.Register), called from GamePlayScreen.RegisterClasses. S10 adds none: the stack box is a Text element, the slider a Scroll bar and the cells are the item lists'.
    private static partial void RegisterS10Classes(UiClassRegistry registry)
    {
    }

    // One Queue call per controller; each is built in a staged unit of its own (under 8 ms), after the shell's other controllers. The wiring is a second controller of the inventory page (7), so the panels dispose it; it runs after
    // the page's own controller and the container window are built (both are queued by earlier slices).
    private partial void QueueS10()
    {
        Queue(static p =>
        {
            var page = p.ControllersOf(GameInventoryPage.Panel).OfType<GameInventoryPage>().FirstOrDefault();
            var window = p.Screen.Root?.GetChildRecursive(GameContainerPanel.WindowId) as GameContainerPanel;
            var doll = p.ControllersOf(GameInventoryPage.Panel).OfType<GamePaperDoll>().FirstOrDefault();
            var wiring = new GameStackWiring(p.Context, p.Screen.Toolbar, p.Screen.SelectionUi, page, window, p.Screen.Chat is { } chat ? chat.Local : null, p.WorldDrop, doll);
            var split = wiring.Split;
            wiring.Drops.Options = p.Screen.Options; // PlaceInBackpack reads MainPackPreferred as the options page holds it

            // The split key (action 0x1000002D, CM_UI::SendNotice_SplitStack) reaches gmToolbarUI::RecvNotice_SplitStack (11.6096 0x004BDF30); the place, give and drop keys go through the wiring's PlaceInBackpack, GiveTo and
            // PlaceIn3D. The world keys are built by the S04 seam, queued before this one.
            if (p.WorldKeys is { } keys)
            {
                keys.BeginStackSplit = split.BeginTyping;
                wiring.AttachKeys(keys);
            }

            // gmToolbarUI::ListenToGlobalMessage (0x004BF170) ignores the shortcut actions while the stack entry box has the focus; gmToolbarUI::RecvNotice_FullMergingItem (0x004BF640) hears every merge the drops send.
            if (p.Screen.ToolbarUi?.Hotbar is { } hotbar)
            {
                hotbar.StackBoxHasFocus = () => split.EntryBox?.HasFocus == true;
                wiring.AttachHotbar(hotbar);
            }

            // ItemHolder::UseObject (11.6096 0x005898B0) asks IsPlayerReadyToMakeInventoryRequest (0x0058DE80) over the one outstanding request the drops record; the item use is queued by the S01 seam, before this one.
            // CPlayerSystem::UsingItem's result 2 is PlaceInBackpack (0x0055E5E0): ItemHolder::AttemptToPlaceInContainer (0x00588F70) sends through UIAttemptMerge, UIAttemptSplitToContainer or UIAttemptPutInContainer,
            // each recorded as that request, with the toolbar's split amount.
            if (p.Context.Manager.ItemUse is GameItemUse use)
            {
                use.Drops = wiring.Drops;
                use.PlaceInBackpack = item => wiring.PlaceInBackpack(item);
            }

            return wiring;
        });
    }
}
