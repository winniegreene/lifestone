
namespace Lifestone.Client.Session.Contracts;

/// <summary>
/// What the <c>doll</c> and <c>examine</c> sheets read from the game's own windows (docs/autopilot-steer-contract.md, "The doll and examine sheets"): the paper doll's and the examination window's layout as the dats built them,
/// and the examination window's own lines for an item. The retail UI gives it (<see cref="RetailUi.Panels.SteerDollWindows"/>); a host without that UI gives none, and the sheets write null for what it would give.
/// </summary>
public interface ISteerDollUi
{
    /// <summary>The paper doll's layout, or null while the in-game windows are not built.</summary>
    SteerDollLayout? Doll();

    /// <summary>The examination window's size and background, or null while it is not built.</summary>
    SteerExamineWindow? ExamineWindow();

    /// <summary>The lines the examination window writes for <paramref name="guid"/> from <paramref name="appraisal"/>, each with its colour; null while the window is not built.</summary>
    /// <param name="guid">The item.</param>
    /// <param name="appraisal">The appraisal the client holds for it.</param>
    IReadOnlyList<SteerExamineLine>? ItemLines(uint guid, Appraisal appraisal);
}

/// <summary>A rectangle in a panel's pixels, origin top-left.</summary>
public readonly record struct SteerBox(int X, int Y, int W, int H);

/// <summary>One slot of the paper doll as laid out.</summary>
/// <param name="Slot">The slot's name (<see cref="RetailUi.Panels.GamePaperDoll.SlotTable"/>).</param>
/// <param name="Mask">The equip locations the slot shows.</param>
/// <param name="Box">Where it is, in the paper doll's pixels.</param>
/// <param name="Backgrounds">The layout images the slot shows when empty, back to front, each in the paper doll's pixels (the item list's cell art).</param>
public sealed record SteerDollSlot(string Slot, uint Mask, SteerBox Box, IReadOnlyList<SteerImage> Backgrounds);

/// <summary>One layout image an element shows.</summary>
/// <param name="Image">The image (0x06...).</param>
/// <param name="Box">Where it is drawn, in the pixels of the panel or window that lists it.</param>
public readonly record struct SteerImage(uint Image, SteerBox Box);

/// <summary>The paper doll as laid out.</summary>
/// <param name="W">The paper doll's width.</param>
/// <param name="H">The paper doll's height.</param>
/// <param name="Backgrounds">The layout images behind and around the slots, back to front: the inventory page's art the paper doll sits on, then the paper doll's own shown images outside the slots.</param>
/// <param name="Figure">The figure's viewport (0x100001D5).</param>
/// <param name="Slots">The slots, in <see cref="RetailUi.Panels.GamePaperDoll.SlotTable"/>'s order.</param>
public sealed record SteerDollLayout(int W, int H, IReadOnlyList<SteerImage> Backgrounds, SteerBox Figure, IReadOnlyList<SteerDollSlot> Slots);

/// <summary>The examination window as laid out.</summary>
/// <param name="W">Its width.</param>
/// <param name="H">Its height.</param>
/// <param name="Backgrounds">The layout images the window shows for an item, back to front: its frame, title bar, close button and the item page's art.</param>
public sealed record SteerExamineWindow(int W, int H, IReadOnlyList<SteerImage> Backgrounds);

/// <summary>One line of the examination window.</summary>
/// <param name="Text">The line.</param>
/// <param name="Rgb">The colour the window draws it in (0xRRGGBB), or null when its text element has no colour for the line's index.</param>
public sealed record SteerExamineLine(string Text, uint? Rgb);
