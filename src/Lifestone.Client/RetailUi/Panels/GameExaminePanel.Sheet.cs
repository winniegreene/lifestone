using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Panels;

// The examination window for the steer desk's examine sheet (docs/autopilot-steer-contract.md, "The doll and examine sheets"): its layout and the lines it writes, from the same builder as Fill.
public sealed partial class GameExaminePanel
{
    /// <summary>
    /// The window's size and the layout images it shows for an item, back to front: the window has no image of its own, so these are its frame, title bar, close button and the item page with its dividers, the item page
    /// counted as shown and the creature and spell pages left out, whatever shows now.
    /// </summary>
    public SteerExamineWindow WindowLayout()
    {
        var images = new List<SteerImage>();
        GamePaperDoll.Layers(_window, _window, e => ReferenceEquals(e, _window) || ReferenceEquals(e, _itemField) || e.Visible, e => ReferenceEquals(e, _creatureField) || ReferenceEquals(e, _spellField), images);
        var box = _window.Box;
        return new SteerExamineWindow(box.X1 - box.X0, box.Y1 - box.Y0, images);
    }

    /// <summary>
    /// The item window's lines for <paramref name="guid"/> from <paramref name="appraisal"/> (<see cref="ItemPageOf"/>), each in the colour its index has in the item text's font colours (<c>ItemExamineUI::AddItemInfo</c>, as
    /// <see cref="SetItem"/> draws it). Nothing on screen changes.
    /// </summary>
    public IReadOnlyList<SteerExamineLine> SheetLines(uint guid, Appraisal appraisal)
    {
        var page = ItemPageOf(_context.Session, _context.Manager.Services, guid, appraisal);
        var lines = new SteerExamineLine[page.Lines.Count];
        for (var i = 0; i < lines.Length; i++)
        {
            lines[i] = new SteerExamineLine(page.Lines[i], _itemText?.FontColorAt(page.ColorOf(i)) is { } c ? c.ToColor32() & 0xFFFFFF : null);
        }

        return lines;
    }
}
