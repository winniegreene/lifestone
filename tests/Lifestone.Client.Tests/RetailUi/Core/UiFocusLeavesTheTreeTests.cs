using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Tests.RetailUi.TestSupport;

namespace Lifestone.Client.Tests.RetailUi.Core;

/// <summary>
/// An element that leaves the tree gives up the focus it or a descendant holds, as <c>UIElement::SetParent</c> does
/// (11.6096 0x00462B30): out of the tree it has no window, so its own <see cref="UiElement.RelinquishFocus"/> could never
/// clear it, and a world Escape would stop at the focus step for good.
/// </summary>
public sealed class UiFocusLeavesTheTreeTests
{
    private const uint ListId = 2;
    private const uint OtherTextId = 3;
    private const uint RowId = 4;
    private const uint RowTextId = 5;

    private static UiScene Scene() => new(
    [
        UiDescs.Element(ListId, UiClassIds.ListBox, 0, 0, 200, 100),
        UiDescs.Element(OtherTextId, UiClassIds.Text, 0, 120, 200, 20),
        UiDescs.Element(RowId, UiClassIds.Field, 0, 140, 200, 20, children: [UiDescs.Element(RowTextId, UiClassIds.Text, 0, 0, 100, 20)]),
    ]);

    [Theory]
    [InlineData(RowId, "the row itself")]
    [InlineData(RowTextId, "a text inside the row")]
    public void A_row_removed_from_its_list_while_it_or_its_child_has_the_focus_gives_the_focus_up(uint focusedId, string focused)
    {
        var scene = Scene();
        var list = scene.Get<UiListBox>(ListId);
        var row = scene.Get<UiElement>(RowId);
        Assert.True(list.AddItem(row));
        scene.Root.Activate();
        var holder = scene.Get<UiElement>(focusedId);
        Assert.True(holder.TakeFocus(), focused);
        Assert.Same(holder, scene.Manager.FocusElement);

        Assert.Same(row, list.RemoveItem(0));

        Assert.Null(row.GetWindowRoot());
        Assert.Null(scene.Manager.FocusElement);
        Assert.Null(scene.Root.PendingFocusElement);
        Assert.False(scene.Input.KeyboardCaptured);
    }

    [Fact]
    public void A_row_removed_while_another_element_has_the_focus_leaves_that_focus_alone()
    {
        var scene = Scene();
        var list = scene.Get<UiListBox>(ListId);
        var row = scene.Get<UiElement>(RowId);
        Assert.True(list.AddItem(row));
        scene.Root.Activate();
        var other = scene.Get<UiTextElement>(OtherTextId);
        Assert.True(other.TakeFocus());

        list.RemoveItem(0);

        Assert.Same(other, scene.Manager.FocusElement);
        Assert.Same(other, scene.Root.PendingFocusElement);
    }
}
