using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Widgets;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// The figure as a drag source (retail-gap slice S16, docs/retail-ui.md section 23.5): <c>gmPaperDollUI::ListenToElementMessage</c> (11.6096 0x004A5FA0), message 33 from the click mask 0x100001D6, drags the worn item under
/// the mouse (<c>GetPaperDollItemUnderMouse</c> 0x004A4C90; <c>PrepareDragIcon</c> 0x004A48F0 puts its drag icon on the doll's drag element, then <c>UIElementManager::StartDragandDrop</c> 0x0045E120 and
/// <c>CM_Item::SendNotice_BeginDrag</c> 0x006A9640). Lifestone carries the slot cell that shows the item (its icon, its list), so the drag's targets treat it as a drag from that slot: released on a pack it is taken off.
/// </summary>
/// <remarks>
/// An uncovered part names the player (<c>GetUpperInvObj</c> 0x004A4AC0 returns the player when no worn item covers it), and retail drags the player's own icon from it (<c>PrepareDragIcon</c> takes any object
/// in the weenie table): Lifestone carries <see cref="SelfCell"/>, a hidden cell of the slots' template that shows the player, so every target answers it with its own rule (docs/retail-ui.md
/// section 23.5, "The player's own drag").
/// </remarks>
public sealed partial class GamePaperDoll : IUiDragPressSource
{
    private UiItem? _selfCell;
    private bool _selfCellLogged;

    /// <inheritdoc/>
    public UiItem? CellToCarry(int x, int y) => MaskAtMouse() is { } mask ? CellToCarryMask(mask) : null;

    /// <summary>The hidden cell that carries the player when an uncovered part is dragged (null until the first such press, or when the layout has no slot template).</summary>
    internal UiItem? SelfCell => _selfCell;

    /// <summary>
    /// The cell a press over the body part <paramref name="mask"/> carries: the first slot (in <see cref="SlotTable"/>'s order, hidden armour slots included) that shows the part's upper worn item, or for
    /// an uncovered part the player's own (<see cref="SelfCell"/>); null for no part.
    /// </summary>
    internal UiItem? CellToCarryMask(uint mask)
    {
        var session = _context.Session;
        var guid = UpperItemAt(session.State.Self.Inventory.Equipped, mask, session.State.Self.Guid);
        if (guid == 0)
        {
            return null;
        }

        if (guid == session.State.Self.Guid)
        {
            return ShowSelf(guid);
        }

        for (var i = 0; i < _lists.Length; i++)
        {
            if (_lists[i].CellAt(0) is { IsEmpty: false } cell && cell.ItemId == guid)
            {
                return cell;
            }
        }

        return null;
    }

    /// <summary>
    /// <c>PrepareDragIcon</c> (0x004A48F0) for the player: the drag icon is the player's own (<c>ACCWeenieObject::GetDragIcon</c>), carried by a hidden cell made from the first slot list's template under the
    /// click mask, so the drag's icon and payload come from it as from any cell; null, logged once, when the player is not in the object table or the layout gives no template.
    /// </summary>
    private UiItem? ShowSelf(uint player)
    {
        if (!_context.Session.State.Objects.TryGet(player, out var obj))
        {
            return null; // PrepareDragIcon: GetWeenieObject fails, so no drag starts
        }

        if (_selfCell is null && _clickMask is { } mask && _lists.Length > 0 && _lists[0].TryGetEnumProperty(UiItemList.TemplateProperty, out var template)
            && _context.Manager.Services.Descs.TryResolveLayoutEnum(UiItemList.ItemLayoutEnum, out var layout))
        {
            _selfCell = _context.Manager.CreateChildElement(mask, layout, template) as UiItem;
            _selfCell?.SetVisible(false);
        }

        if (_selfCell is null)
        {
            if (!_selfCellLogged)
            {
                _selfCellLogged = true;
                _context.Manager.LogOnce("paperdoll:self-cell", LogSeverity.Error, "gmPaperDollUI: the slots' cell template does not make a cell, so the player cannot be dragged from the figure (TODO(m3-paperdoll))");
            }

            return null;
        }

        _selfCell.ShowItem(player, GameInventoryPage.IconOf(obj));
        return _selfCell;
    }

    /// <summary>The slots' wear lines (and the figure's) go to <paramref name="notice"/> (the shell's chat), naming items as retail does (NAME_APPROPRIATE).</summary>
    public void WireSlotNotices(Action<string> notice)
    {
        ArgumentNullException.ThrowIfNull(notice);
        foreach (var drop in _drops)
        {
            drop.Notice = notice;
            drop.NameOf = NameOfItem;
        }

        FigureDrop.Notice = notice;
        FigureDrop.NameOf = NameOfItem;
    }

    /// <summary>NAME_APPROPRIATE of <paramref name="guid"/> (<see cref="SlotName"/>), or null for an object not in the table.</summary>
    private string? NameOfItem(uint guid) => _context.Session.State.Objects.TryGet(guid, out var obj) ? SlotName(obj) : null;
}
