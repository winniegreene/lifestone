using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Panels;

// The paper doll's layout for the steer desk's doll sheet (docs/autopilot-steer-contract.md, "The doll and examine sheets"): every box is the built element's, from the dat layout, in the paper doll's own pixels.
public sealed partial class GamePaperDoll
{
    /// <summary>
    /// The paper doll's size, layout images, figure viewport and slot boxes as laid out; the figure's box is empty when the layout has no viewport. The paper doll has no image of its own: its art is the inventory page's, the
    /// nearest ancestor with one, listed first with its box around the paper doll. A slot's images are its item list's cell art, there once the page has shown (the cells are made then).
    /// </summary>
    public SteerDollLayout Layout()
    {
        var slots = new SteerDollSlot[_lists.Length];
        for (var i = 0; i < _lists.Length; i++)
        {
            var list = _lists[i];
            var images = new List<SteerImage>();
            Layers(_page, list, e => ReferenceEquals(e, list) || e.Visible, static _ => false, images);
            slots[i] = new SteerDollSlot(SlotTable[i].Name, SlotTable[i].Mask, BoxIn(_page, list), images);
        }

        var backgrounds = new List<SteerImage>();
        for (var up = _page.Parent; up is not null; up = up.Parent)
        {
            if (up.Image.HasImage)
            {
                var at = BoxIn(up, _page);
                backgrounds.Add(new SteerImage(up.Image.Did, new SteerBox(-at.X, -at.Y, up.Box.X1 - up.Box.X0, up.Box.Y1 - up.Box.Y0)));
                break;
            }
        }

        var lists = new HashSet<UiElement>(_lists);
        Layers(_page, _page, e => ReferenceEquals(e, _page) || e.Visible, lists.Contains, backgrounds);
        var box = _page.Box;
        return new SteerDollLayout(box.X1 - box.X0, box.Y1 - box.Y0, backgrounds, _viewport is null ? default : BoxIn(_page, _viewport), slots);
    }

    /// <summary><paramref name="element"/>'s box relative to <paramref name="root"/>, one of its ancestors (each element's box is relative to its parent).</summary>
    internal static SteerBox BoxIn(UiElement root, UiElement element)
    {
        var (x, y) = (0, 0);
        for (var e = element; e is not null && !ReferenceEquals(e, root); e = e.Parent)
        {
            x += e.Box.X0;
            y += e.Box.Y0;
        }

        var b = element.Box;
        return new SteerBox(x, y, b.X1 - b.X0, b.Y1 - b.Y0);
    }

    /// <summary>
    /// The layout images <paramref name="element"/> and its descendants draw, back to front, each with its box relative to <paramref name="root"/>: an element counts when <paramref name="shown"/> says so and
    /// <paramref name="skip"/> does not, and its children only then; within a parent the higher z level is drawn first (lower is in front).
    /// </summary>
    internal static void Layers(UiElement root, UiElement element, Func<UiElement, bool> shown, Func<UiElement, bool> skip, List<SteerImage> into)
    {
        if (skip(element) || !shown(element))
        {
            return;
        }

        if (element.Image.HasImage)
        {
            into.Add(new SteerImage(element.Image.Did, BoxIn(root, element)));
        }

        foreach (var child in element.Children.OrderByDescending(static c => c.ZLevel))
        {
            Layers(root, child, shown, skip, into);
        }
    }
}
