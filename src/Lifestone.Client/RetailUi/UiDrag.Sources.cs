using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Widgets;

namespace Lifestone.Client.RetailUi;

/// <summary>
/// An element that is a drag source without being an item cell (retail-gap slice S16): a press on it carries the cell it names. The paperdoll's figure is one (<c>gmPaperDollUI::ListenToElementMessage</c> 11.6096 0x004A5FA0, message 33
/// over the click mask: the worn item under the mouse is dragged, <c>PrepareDragIcon</c> 0x004A48F0 then <c>UIElementManager::StartDragandDrop</c> 0x0045E120).
/// </summary>
public interface IUiDragPressSource
{
    /// <summary>The cell to carry for a press at the screen point (<paramref name="x"/>, <paramref name="y"/>), or null to arm nothing. Its item, icon and list are the drag's.</summary>
    UiItem? CellToCarry(int x, int y);
}

/// <summary>
/// A drop target that shows the carried item's answer on an element of its own: the paperdoll's drag-over overlay (<c>gmPaperDollUI::HandlePaperDollDragOver</c> 11.6096 0x004A3DE0) and the toolbar's inventory button's overlay
/// (<c>gmToolbarUI::HandleInventoryButtonDragOver</c> 0x004BDE10). Told on every pointer move over it while an item is carried, and once when the pointer leaves it or the drag ends; must not allocate.
/// </summary>
public interface IUiDropHover
{
    /// <summary>The carried item is over the target.</summary>
    void DragOver(in UiDragPayload drag);

    /// <summary>The carried item left the target, or the drag ended.</summary>
    void DragLeft();
}

/// <summary>The drag's press sources and hover targets (retail-gap slice S16).</summary>
public sealed partial class UiDrag
{
    private readonly Dictionary<UiElement, IUiDragPressSource> _pressSources = [];
    private UiElement? _pressElement;
    private IUiDropHover? _hoverTarget;

    /// <summary>The element whose press armed the drag when it is not the carried cell (a press source), else null.</summary>
    public UiElement? PressElement => _pressElement;

    /// <summary>Makes a press on <paramref name="element"/> (or on any of its descendants that is no item cell) carry the cell <paramref name="source"/> names.</summary>
    public void RegisterPressSource(UiElement element, IUiDragPressSource source)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(source);
        _pressSources[element] = source;
    }

    /// <summary>Ends <see cref="RegisterPressSource"/> for <paramref name="element"/>.</summary>
    public void UnregisterPressSource(UiElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        _pressSources.Remove(element);
    }

    /// <summary>
    /// The 3D world as a drag source (<c>UIElement_SmartBoxWrapper::ListenToElementMessage</c> 11.6096 0x004E6250, message 33, then <c>RecvNotice_SmartBoxObjectFound</c> 0x004E6760 with search reason 6): a press where
    /// <see cref="WorldPoint"/> says the point is the world carries the cell it names, the object under the pointer. Null: the world is no drag source.
    /// </summary>
    public IUiDragPressSource? WorldPressSource { get; set; }

    /// <summary>
    /// A press over no item cell: the first press source at or above <paramref name="over"/> names the cell to carry, which arms the drag as a press on it would; with none, a press on the world asks
    /// <see cref="WorldPressSource"/>. False when none does.
    /// </summary>
    private bool TryPressSource(UiElement? over, int x, int y)
    {
        for (var e = over; e is not null && _pressSources.Count != 0; e = e.Parent)
        {
            if (_pressSources.TryGetValue(e, out var source))
            {
                return ArmFrom(source.CellToCarry(x, y), e, x, y);
            }
        }

        return WorldPressSource is { } world && IsWorldPoint(x, y) && ArmFrom(world.CellToCarry(x, y), over, x, y);
    }

    private bool ArmFrom(UiItem? cell, UiElement? pressed, int x, int y)
    {
        if (cell is not { IsEmpty: false })
        {
            return false;
        }

        _source = cell;
        _sourceList = ListOf(cell);
        _itemId = cell.ItemId;
        _spellId = 0;
        _stack = cell.Quantity > 1;
        _pressX = x;
        _pressY = y;
        PointerX = x;
        PointerY = y;
        _pressElement = pressed;
        _phase = UiDragPhase.Pressed;
        return true;
    }

    /// <summary>The hover target under the pointer now (<paramref name="target"/>, null for none): a new one hears the drag, the one left hears it left.</summary>
    private void HoverTarget(IUiDropTarget? target)
    {
        var hover = target as IUiDropHover;
        if (!ReferenceEquals(hover, _hoverTarget))
        {
            _hoverTarget?.DragLeft();
            _hoverTarget = hover;
        }

        hover?.DragOver(Payload());
    }

    /// <summary>A target lost an element (unregistered or deleted): when it is the hover target and holds no other element it is dropped without a word, since its elements may be gone too.</summary>
    private void ForgetHoverTarget(IUiDropTarget removed)
    {
        if (ReferenceEquals(removed, _hoverTarget) && !_targets.ContainsValue(removed))
        {
            _hoverTarget = null;
        }
    }

    /// <summary>The drag ended: the hover target under it hears it left.</summary>
    private void EndHoverTarget()
    {
        _hoverTarget?.DragLeft();
        _hoverTarget = null;
    }
}
