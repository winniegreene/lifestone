using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// The 3D world as a drag source (<c>UIElement_SmartBoxWrapper::ListenToElementMessage</c>, 11.6096 0x004E6250: a drag that starts over the world searches with reason 6, then <c>RecvNotice_SmartBoxObjectFound</c> 0x004E6760
/// starts a drag of the object found, <c>PrepareDragIcon</c> 0x004E6580 and <c>UIElementManager::StartDragandDrop</c> 0x0045E120 with the icon held at 16, 16). The object is carried by a cell of the item layout that is
/// never shown, so the drag and every drop target treat it as any carried item (docs/retail-ui.md section 23.10).
/// </summary>
/// <remarks>
/// Retail decides when the drag starts; the press source decides at the press, four pixels before, over the same object. The tests of <see cref="Draggable"/> are retail's.
/// </remarks>
public sealed class GameWorldDragSource : IUiDragPressSource, IDisposable
{
    private readonly UiLoginContext _context;
    private readonly UiItem? _cell;

    /// <summary>A world drag source carrying its objects in a hidden cell made from <paramref name="cellTemplate"/>, the template element of an item list's cells (property 0x1000000E).</summary>
    public GameWorldDragSource(UiLoginContext context, uint cellTemplate)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
        var manager = context.Manager;
        if (cellTemplate != 0 && manager.Services.Descs.TryResolveLayoutEnum(UiItemList.ItemLayoutEnum, out var layout) && manager.CreateRootElementByDataId(layout, cellTemplate) is UiItem cell)
        {
            cell.SetVisible(false);
            _cell = cell;
        }
        else
        {
            manager.LogOnce("world-drag:cell", LogSeverity.Error, $"UIElement_SmartBoxWrapper: no item cell could be made from template 0x{cellTemplate:X8} of the item layout; a drag that starts on a world object carries nothing");
        }
    }

    /// <summary>The object under a screen point (the world pick, <c>UIElement_SmartBoxWrapper::FindObject</c> 0x004E60C0), 0 for none; the play mode sets it. Null: nothing is ever under the pointer.</summary>
    public Func<int, int, uint>? ObjectAt { get; set; }

    /// <summary>The hidden cell that carries the object, or null when the layout could not make one.</summary>
    public UiItem? Cell => _cell;

    /// <summary>
    /// <c>RecvNotice_SmartBoxObjectFound</c>'s reason-6 test, after its first test that the object is known and not UiHidden (description bit 0x80, which makes it no object): the player at peace (combat mode NonCombat, 1; a mode the server has not reported yet is the client's starting peace), the object in the table, not stuck (description bit
    /// 0x4) and with no creature bit in its item type (0x10), or the player herself, and with no clothing priority (the weenie's <c>_priority</c>, which <c>CPlayerSystem::AutoWearIsLegal</c> 0x0055FCB0 reads as the coverage
    /// layer). Retail also reads a weenie member at offset 116, between its sell state and its trade state, that no code of the client is seen to write; Lifestone keeps no such state, so it reads as clear.
    /// </summary>
    public static bool Draggable(GameState state, uint guid)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (guid == 0 || state.Self.Qualities.CombatMode is not (0 or CombatModes.NonCombat) || !state.Objects.TryGet(guid, out var obj) || (obj.DescriptionFlags & ItemUseRules.DescUiHidden) != 0)
        {
            return false;
        }

        var self = guid == GamePlaceRules.PlayerOf(state);
        var movable = (obj.DescriptionFlags & GamePlaceRules.StuckFlag) == 0 && (obj.ItemType & GamePlaceRules.CreatureType) == 0;
        return (movable || self) && obj.ExamineFields().Priority == 0;
    }

    /// <inheritdoc/>
    public UiItem? CellToCarry(int x, int y)
    {
        if (_cell is not { } cell || ObjectAt?.Invoke(x, y) is not { } guid || guid == 0)
        {
            return null;
        }

        var state = _context.Session.State;
        if (!Draggable(state, guid) || !state.Objects.TryGet(guid, out var obj))
        {
            return null;
        }

        cell.ShowItem(guid, GameInventoryPage.IconOf(obj)); // PrepareDragIcon: the object's drag graphic
        _context.Manager.Services.Log.Info("retailui", $"drag: a press on world object 0x{guid:X8} may start its drag (SmartBoxObjectFound reason 6)");
        return cell;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        var drag = _context.Manager.Input.Drag;
        if (ReferenceEquals(drag.WorldPressSource, this))
        {
            drag.WorldPressSource = null;
        }

        if (_cell is { IsDeleted: false } cell)
        {
            _context.Manager.DeleteElement(cell); // a root element of the layer's one manager: it outlives the screen unless deleted here
        }
    }
}
