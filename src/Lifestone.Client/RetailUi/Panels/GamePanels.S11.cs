using Lifestone.Client.RetailUi.Core;

namespace Lifestone.Client.RetailUi.Panels;

// Retail-gap slice S11 (vendor): The vendor window's missing parts: partial-stack sales, the quantity overlay, the type filter, alternate currencies, the unlimited-stock mark (cache/ui/retail-gap-review-2026-11-22.md). This file is the slice's seam: fill the two hooks and edit nothing else of GamePanels.
public sealed partial class GamePanels
{
    // The UI element classes the slice needs (UiClassRegistry.Register), called from GamePlayScreen.RegisterClasses.
    private static partial void RegisterS11Classes(UiClassRegistry registry)
    {
    }

    // One Queue call per controller; each is built in a staged unit of its own (under 8 ms), after the shell's other controllers.
    // S11 adds no controller: the vendor window (gmVendorUI) is GamePanels.D1's. Queued after S10's stack wiring, it joins the window and the toolbar's stack split both ways:
    //   the split reads the open vendor (gmToolbarUI::HandleSelectionChanged, 11.6096 0x004C0010: a vendor's shop stack of an ItemType in 0x0DC41CB0 starts at one) and a shop row's shown stack (VendorSubUI::SetObjectStackSize
    //   0x004C1110); a shop click selects its row (ACCWeenieObject::SetSelectedObject 0x0058D110);
    //   the window reads the split (ItemHolder::GetObjectSplitSize 0x00587D30) and hears it move (CM_UI::SendNotice_StackSliderChanged 0x0047A550, gmVendorUI::RecvNotice_StackSliderChanged 0x004C50F0);
    //   the world drop and the give key sell a whole stack through it (ClientUISystem::AttemptSellToVendor 0x00564DB0).
    private partial void QueueS11()
    {
        Queue(static p =>
        {
            if (p.Screen.Root?.GetChildRecursive(GameVendorPanel.WindowId) is not GameVendorPanel window)
            {
                return null; // the layout has no vendor window: nothing to join
            }

            if (p.Screen.SelectionUi is { } selection && selection.Split is { } split)
            {
                split.OpenVendor = () => window.ShownVendor;
                split.OutsideStackOf = window.ShopStackOf;
                split.OutsideShownOf = window.ShopShownOf;
                window.SplitSizeSource = guid => guid != 0 && split.Item == guid ? (uint)split.SplitSize : null;
                split.Changed += (amount, max) => window.StackSliderChanged((uint)amount, (uint)max);
                window.SelectObject = guid => selection.SelectRequester?.Invoke(guid);
            }

            if (p.WorldDrop is { } world)
            {
                world.SellToVendor = window.SellFromWorld;
            }

            return null;
        });
        Queue(static p =>
        {
            // /fillcomps posts CM_UI::SendNotice_FillComponentBuyList (11.6096 0x00479F90) to the vendor window.
            if (p.Screen.Root?.GetChildRecursive(GameVendorPanel.WindowId) is GameVendorPanel window && p.Screen.Chat is { } chat)
            {
                chat.Commands.Components = window;
            }

            return null;
        });
    }
}
