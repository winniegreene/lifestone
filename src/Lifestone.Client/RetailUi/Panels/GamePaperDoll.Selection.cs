using Lifestone.Client.RetailUi.Widgets;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// The paperdoll and the one selected object (retail-gap slice S16, docs/retail-ui.md section 23.5): the slots show the selected object's cell selected, a click on a slot selects its item, and a new selection flashes the
/// figure's parts it covers (<see cref="PaperDollPartLighting"/>, closes <c>TODO(m3-paperdoll-part-lighting)</c>).
/// </summary>
/// <remarks>
/// <para>
/// <b>Retail.</b> <c>ACCWeenieObject::SetSelectedObject</c> (11.6096 0x0058D110) raises the selection notice only when the id changes: its reselect flag re-marks the object but sends no notice, and every caller passes 0, so a re-select never flashes. <c>gmPaperDollUI::RecvNotice_SetSelectedItem</c> (0x004A51E0)
/// begins the flash for a new id that is not 0; every item list hears the same notice (<c>UIElement_ItemList::RecvNotice_SetSelectedItem</c> 0x004E41F0, <c>ItemList_SetSelectedItem</c>), clearing the old id's cell and
/// selecting the new id's, so the slot that shows the selected object shows it selected, and a cell refilled with it keeps it. A click on a list cell selects its object (<c>SetSelectedObject</c>).
/// </para>
/// <para>
/// <b>Lifestone.</b> The shell's selection is read once per frame from <see cref="SelectedProvider"/> (the shell's <c>GameSelection</c>, wired by slice S16's seam). The page opening with something already selected flashes
/// nothing (retail flashes on the notice only); a hidden page runs no flash (retail's runs unseen; ending it at the hide is invisible). A re-select of the same object
/// flashes nothing, in retail and here.
/// </para>
/// </remarks>
public sealed partial class GamePaperDoll
{
    private readonly PaperDollPartLighting _lighting = new();
    private uint _selected;
    private bool _selectionKnown;

    /// <summary>The shell's selected object (<c>ACCWeenieObject::GetSelectedObject</c>), read once per frame while the page shows; null leaves the slots and the figure without a selection.</summary>
    public Func<uint>? SelectedProvider { get; set; }

    /// <summary>The selected object the page last heard of (0 for none).</summary>
    public uint SelectedObject => _selected;

    /// <summary>The figure's part selection flash (its state; tests and checks read it).</summary>
    public PaperDollPartLighting PartLighting => _lighting;

    /// <summary>The page showed: the remembered selection is the shell's now, without a flash, and the slots show it.</summary>
    private void ShowSelection()
    {
        _selected = SelectedProvider?.Invoke() ?? 0;
        _selectionKnown = true;
        SelectInSlots(_selected);
    }

    /// <summary>Once per frame while shown: a new selection selects its slot cells and begins the flash; the flash steps.</summary>
    private void StepSelection(double now)
    {
        if (SelectedProvider is { } provider)
        {
            var selected = provider();
            if (!_selectionKnown || selected != _selected)
            {
                _selectionKnown = true;
                _selected = selected;
                SelectInSlots(selected);
                if (selected != 0)
                {
                    BeginFlash(selected, now);
                }
            }
        }

        if (_lighting.Update(now))
        {
            ApplyFlash();
        }
    }

    /// <summary><c>BeginPartSelectionLighting</c> (0x004A4FC0) for <paramref name="selected"/>: the figure's lighting is restored and the flash starts, unless its mask is 0 (then a running flash runs on).</summary>
    private void BeginFlash(uint selected, double now)
    {
        var session = _context.Session;
        var mask = PaperDollPartLighting.SelectionMask(session.State.Self.Inventory.Equipped, selected, session.State.Self.Guid);
        if (_lighting.Begin(mask, now))
        {
            _figure?.RestoreLighting();
        }
    }

    /// <summary>The flash's light now on the figure: the high or low light on its mask's parts, or every part's own.</summary>
    private void ApplyFlash()
    {
        if (_figure is not { } figure)
        {
            return;
        }

        if (_lighting.TryGetCurrent(out var luminosity, out var diffuse))
        {
            figure.SetPartLighting(_lighting.Mask, luminosity, diffuse);
        }
        else
        {
            figure.RestoreLighting();
        }
    }

    /// <summary>The page hid: a running flash ends and the figure's own light is back.</summary>
    private void EndFlash()
    {
        if (_lighting.Running)
        {
            _lighting.End();
            _figure?.RestoreLighting();
        }

        _selectionKnown = false;
    }

    /// <summary><c>UIElement_ItemList::ItemList_SetSelectedItem</c> on each slot: the cell that shows <paramref name="selected"/> is selected, every other cleared.</summary>
    private void SelectInSlots(uint selected)
    {
        for (var i = 0; i < _lists.Length; i++)
        {
            _lists[i].SelectItem(selected);
        }
    }

    /// <summary>A click on a slot's cell selects its item (<c>ACCWeenieObject::SetSelectedObject</c>) through <see cref="SelectRequester"/>.</summary>
    private void OnSlotSelected(UiItemList list, UiItem cell)
    {
        if (cell.ItemId != 0)
        {
            SelectRequester?.Invoke(cell.ItemId);
        }
    }
}
