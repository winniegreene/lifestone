using Lifestone.Client.RetailUi;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Data.Tests;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The layout facts retail-gap S10's rules rely on, read from the user's dats (docs/retail-ui.md section 23.10): which item lists are container lists (property 0x10000011, <c>UIElement_ItemList::InitItemList</c> 11.6096
/// 0x004E4A00), the entry box's focus properties (0xCB, 0xCC), the toolbar's inventory button and its drag overlay, and the drag icon element 0x10000345 of the item layout (<c>UIElement_UIItem::PostInit</c> 0x004E2500).
/// </summary>
public sealed class StackLayoutFactsTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    [RequiresLocalDatsFact]
    public void The_lists_container_flags_are_retails()
    {
        using var g = StackRig.Enter(fixture);
        var facts = $"pack={g.Page.PackList.IsContainerList} side={g.Page.SidePackList.IsContainerList} top={g.Page.TopContainerList.IsContainerList} row={g.Window.ItemRow!.IsContainerList} own={g.Window.ContainerCell!.IsContainerList} topcells={g.Page.TopContainerList.CellCount} owncells={g.Window.ContainerCell.CellCount}";
        Assert.False(g.Page.PackList.IsContainerList, facts);
        Assert.True(g.Page.SidePackList.IsContainerList, facts);
        Assert.True(g.Page.TopContainerList.IsContainerList, facts);
        Assert.False(g.Window.ItemRow.IsContainerList, facts);
        Assert.True(g.Window.ContainerCell.IsContainerList, facts);
        Assert.False(g.Page.PackList.IsVendorList || g.Page.PackList.IsShortcutList || g.Page.PackList.IsSalvageList, facts);
    }

    [RequiresLocalDatsFact]
    public void The_entry_box_the_inventory_button_and_the_drag_icon_element_are_in_the_layout()
    {
        using var g = StackRig.Enter(fixture);
        var box = Assert.IsAssignableFrom<UiTextElement>(g.Split.EntryBox);
        var button = g.Screen.Toolbar!.GetChildRecursive(StackRig.InventoryButton)!;
        var overlay = button.GetChildRecursive(0x1000046C) ?? g.Screen.Toolbar.GetChildRecursive(0x1000046C);
        var facts = $"escape={box.LoseFocusOnEscape} accept={box.LoseFocusOnAcceptInput} overlay={(overlay is null ? "none" : string.Join(",", overlay.Desc.States.Keys.Select(k => $"0x{k:X8}")))}";
        Assert.NotNull(overlay);
        Assert.True(overlay!.Desc.States.ContainsKey(0x10000046), facts);
        Assert.True(g.Rig.Manager.Services.Descs.TryResolveLayoutEnum(UiItemList.ItemLayoutEnum, out var layout));
        var icon = g.Rig.Manager.CreateRootElementByDataId(layout, UiDrag.DragIconElementId);
        Assert.True(icon is not null, facts); // a plain field in the dats (not an item cell): the drag shows a generated picture on it
        Assert.False(box.LoseFocusOnEscape, facts); // so Escape's restore drops the focus itself (gmToolbarUI::ListenToGlobalMessage)
        Assert.True(box.LoseFocusOnAcceptInput, facts); // Enter commits through the focus loss
        Assert.True(overlay.Desc.States.ContainsKey(0x1000003F), facts);
        g.Rig.Manager.DeleteElement(icon!);
    }

    [RequiresLocalDatsFact]
    public void The_cells_drag_accept_frame_has_retails_drag_over_states()
    {
        using var g = StackRig.Enter(fixture);
        // ItemList_DragOver (0x004E4090) and InternalCreateItem set these on 0x1000045A; 0x10000046 (an item over a container cell with room) only a container list sets, and only its cells have it.
        foreach (var list in (UiItemList[])[g.Page.PackList, g.Page.SidePackList, g.Page.TopContainerList, g.Window.ItemRow!])
        {
            var frame = Assert.IsAssignableFrom<UiElement>(Assert.IsType<UiItem>(list.CellAt(0)).DragAcceptFrame);
            var facts = string.Join(",", frame.Desc.States.Keys.Select(static k => $"0x{k:X8}"));
            foreach (var state in (ReadOnlySpan<uint>)[UiItem.DragAcceptRestState, UiItem.DragAcceptState, UiItem.DragRejectState])
            {
                Assert.True(frame.Desc.States.ContainsKey(state), $"list 0x{list.ElementId:X8}: 0x{state:X8} in [{facts}]");
            }

            Assert.Equal(list.IsContainerList, frame.Desc.States.ContainsKey(UiItem.DragIntoContainerState)); // only a container list's cells have the into-a-container state
        }
    }
}
