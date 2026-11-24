using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Rendering;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>What a paperdoll slot asks for when an item is dropped on it.</summary>
public enum PaperDollDropRule
{
    /// <summary>The item is wielded at its own valid locations, which must include the slot's (a single-location item is the slot's mask; a coat that covers several slots goes whole, as the double click's wield does).</summary>
    SlotLocations,

    /// <summary>A ring or bracelet: the slot's own side when it is free, else the free side (<see cref="WieldSlotChoice"/>), else the slot dropped on (the server swaps it).</summary>
    FreeSide,
}

/// <summary>One entry of the paperdoll's click map (M4 2.2 s3, closes <c>TODO(m3-paperdoll-clickmap)</c> for the slots): the slot's element, the locations it holds, its side and the drop it accepts.</summary>
/// <param name="ElementId">The slot's item list (<c>gmPaperDollUI::GetLocationInfoFromElementID</c>, 11.6096 0x004A3B60).</param>
/// <param name="Name">The slot's name (tests and logs).</param>
/// <param name="Mask">The equip locations the slot holds.</param>
/// <param name="Side">Retail's <c>UI_SLOT_SIDE</c>: 0 none, 1 left, 2 right.</param>
/// <param name="Armour">True for the nine armour slots (hidden until the slots checkbox is checked).</param>
/// <param name="Rule">What a drop on the slot asks for.</param>
public readonly record struct PaperDollClickEntry(uint ElementId, string Name, EquipMask Mask, int Side, bool Armour, PaperDollDropRule Rule);

public sealed partial class GamePaperDoll
{
    /// <summary>
    /// The click map: for each slot element its <see cref="EquipMask"/> and the drop it accepts (retail: <c>gmPaperDollUI</c> 0x10000024 and its <c>UIElement_ItemList</c> slots; <c>CreateClickMap</c> 0x004A4BC0 is the figure's, whose body-part select and
    /// examine is <see cref="ExamineFigureAtMouse"/>, M4 3.2 s4c). Re-expressed from <see cref="SlotTable"/> and the layout, and since M5 7 (D122) checked against retail's drop code: <c>gmPaperDollUI::HandleDropRelease</c> (11.6096 0x004A50F0) hands a slot's drop to
    /// <c>AcceptDragObject</c> (0x004A3E80: the item's locations against the slot's, a melee weapon also on the shield slot; worn by <c>CPlayerSystem::AutoWear</c> for the head, shirt, hand, pants, foot and cloak slots (mask within 0x80001FF), else wielded by <c>AutoWield</c> on the
    /// slot's side) and the figure's to <c>AcceptPaperDollDragObject</c> (0x004A4DE0, <see cref="GamePaperDollFigureDrop"/>). The generic drag (<c>UIElementManager::StartDragandDrop</c> 0x0045E120, <c>UIElement_ItemList::AcceptDragObject</c>
    /// 0x004E4EE0) is <see cref="UiDrag"/>'s.
    /// </summary>
    public static IReadOnlyList<PaperDollClickEntry> ClickMap => _clickMap ??= BuildClickMap(); // built on first use: static initializers of two partial files run in no fixed order

    private static PaperDollClickEntry[]? _clickMap;

    /// <summary>The click-map entry of slot <paramref name="elementId"/>; false for an element that is no slot.</summary>
    public static bool TryGetClickEntry(uint elementId, out PaperDollClickEntry entry)
    {
        foreach (var candidate in ClickMap)
        {
            if (candidate.ElementId == elementId)
            {
                entry = candidate;
                return true;
            }
        }

        entry = default;
        return false;
    }

    /// <summary>The drop target of slot <paramref name="elementId"/>, or null.</summary>
    public GamePaperDollDrop? DropOf(uint elementId)
    {
        for (var i = 0; i < _drops.Length; i++)
        {
            if (SlotTable[i].ElementId == elementId)
            {
                return _drops[i];
            }
        }

        return null;
    }

    /// <summary>
    /// The figure's hit-test colours (nine <c>RGBAColor_HitTest_*</c> globals, read as bytes) with the equip locations <c>gmPaperDollUI::GetPaperDollItemUnderMouse</c> (11.6096 0x004A4C90; 11.4186 0x004A4920) turns each into:
    /// head 1, chest 0x202, abdomen 0x404, upper arm 0x808, lower arm 0x1010, upper leg 0x2040, lower leg 0x4080, hand 0x20, foot 0x100.
    /// </summary>
    public static readonly (byte R, byte G, byte B, string Part, uint Mask)[] HitTestColors =
    [
        (0, 0, 255, "head", 0x1),
        (0, 255, 0, "chest", 0x202),
        (255, 0, 0, "abdomen", 0x404),
        (0, 255, 255, "upper arm", 0x808),
        (255, 0, 255, "lower arm", 0x1010),
        (255, 255, 0, "upper leg", 0x2040),
        (0, 0, 128, "lower leg", 0x4080),
        (0, 128, 0, "hand", 0x20),
        (128, 0, 0, "foot", 0x100),
    ];

    /// <summary>The enum value <c>CreateClickMap</c> (11.6096 0x004A4BC0) passes to <c>DBObj::GetDIDByEnum</c> (group 7, the UI assets) for the click map's image.</summary>
    public const uint ClickMapEnum = 0x1000000C;

    /// <summary>The equip locations of the body part the colour (<paramref name="r"/>, <paramref name="g"/>, <paramref name="b"/>) stands for, or 0 for a colour that is none of the nine (the mouse is over no body part).</summary>
    public static uint MaskOfColor(byte r, byte g, byte b)
    {
        foreach (var entry in HitTestColors)
        {
            if (entry.R == r && entry.G == g && entry.B == b)
            {
                return entry.Mask;
            }
        }

        return 0;
    }

    /// <summary>
    /// Which worn item a body part stands for (<c>gmPaperDollUI::GetUpperInvObj</c>, 11.6096 0x004A4AC0; 11.4186 0x004A4750, with the priority comparison of <c>InventoryPlacement::DetermineHigherPriority</c>): of the worn items whose location
    /// covers <paramref name="locations"/>, the one with the higher clothing priority; on a tie the later one in the list. When none covers it, the player itself (<paramref name="playerGuid"/>) is the answer, and is examined.
    /// </summary>
    public static uint UpperItemAt(IReadOnlyList<EquippedItem> equipped, uint locations, uint playerGuid)
    {
        if (locations == 0)
        {
            return 0;
        }

        EquippedItem top = default;
        var found = false;
        for (var i = 0; i < equipped.Count; i++)
        {
            var candidate = equipped[i];
            if ((candidate.Location & locations) == 0)
            {
                continue;
            }

            if (found && ClothingRank(top, locations) > ClothingRank(candidate, locations))
            {
                continue; // the item already on top outranks this one
            }

            top = candidate;
            found = true;
        }

        return found ? top.Guid : playerGuid;
    }

    /// <summary>The rank an item has among the worn items over <paramref name="locations"/>: its own clothing priority, or 127 when it has none (priority 0) and the part it covers is one of the armour locations 0x200 to 0x4000; a priority-less item elsewhere ranks 0.</summary>
    private static uint ClothingRank(EquippedItem item, uint locations)
    {
        if (item.Priority != 0)
        {
            return item.Priority;
        }

        var covered = locations & item.Location;
        return covered is >= 0x200 and <= 0x4000 ? 127u : 0u;
    }

    /// <summary>
    /// The right button over the figure's click-mask button (<c>ListenToElementMessage</c> 0x004A5FA0, message 28 with parameter 8): the body part under the mouse (the click-map image, <see cref="MaskOfColor"/>) names the worn item (or the
    /// player), which is selected and examined (<c>ClientUISystem::ExamineObject</c>): <see cref="GameExaminePanel.Open"/>. False when the click map is not ready, the mouse is over no part or there is no examine panel.
    /// </summary>
    private bool ExamineFigureAtMouse() => GameExaminePanel.Of(_context) is { } examine && MaskAtMouse() is { } mask && ExamineMask(mask, examine);

    /// <summary>
    /// The left button over the figure (<c>ListenToElementMessage</c> 0x004A5FA0, message 28 with parameter 7; closes <c>TODO(m4-paperdoll-figure-select)</c>, M5 7 D122): the worn item under the mouse
    /// (<c>GetPaperDollItemUnderMouse</c>), or the player where no item covers the part, becomes the selected object (<c>ACCWeenieObject::SetSelectedObject</c>) through <see cref="SelectRequester"/>. With a target mode on,
    /// retail runs the mode on the player instead (<c>ClientUISystem::ExecuteTargetModeForItem(GetPlayerID(), mode)</c>, 11.6096 0x005658D0; closes <c>TODO(m5-paperdoll-target-mode)</c>): the
    /// player, not the item under the mouse, and nothing is selected. False when the click map is not ready, the mouse is over no part or nothing can select.
    /// </summary>
    private bool SelectFigureAtMouse() => MaskAtMouse() is { } mask && SelectMask(mask);

    /// <summary>Selects what covers <paramref name="mask"/>, or runs a pending target mode on the player (a test calls this with a location mask instead of a pixel).</summary>
    internal bool SelectMask(uint mask)
    {
        var session = _context.Session;
        var guid = UpperItemAt(session.State.Self.Inventory.Equipped, mask, session.State.Self.Guid);
        if (guid == 0)
        {
            return false;
        }

        // gmPaperDollUI::ListenToElementMessage (11.6096 0x004A5FA0): with a target mode on, the press runs the mode on the player, whatever part was clicked, not on the item.
        if (_context.Manager.TargetMode is { Active: true } targetMode)
        {
            return targetMode.Execute(session.State.Self.Guid);
        }

        if (SelectRequester is not { } select)
        {
            return false;
        }

        select(guid);
        return true;
    }

    /// <summary>The body-part mask under the mouse on the figure's click map (<c>CreateClickMap</c> 0x004A4BC0), or null when the map is not ready or the mouse is off it.</summary>
    private uint? MaskAtMouse()
    {
        if (_clickMask is null)
        {
            return null;
        }

        if (ClickMapImage() is not { } image)
        {
            return null;
        }

        var (mx, my) = _context.Manager.Input.MousePosition;
        var screen = _clickMask.ScreenBox;
        var x = mx - screen.X0;
        var y = my - screen.Y0;
        if (x < 0 || y < 0 || x >= image.Width || y >= image.Height)
        {
            return null;
        }

        var at = (y * image.Width + x) * 4;
        return MaskOfColor(image.Pixels[at], image.Pixels[at + 1], image.Pixels[at + 2]);
    }

    /// <summary>
    /// Selects then examines what covers <paramref name="mask"/> (message 28, parameter 8: <c>SetSelectedObject(item)</c> then <c>ClientUISystem::ExamineObject(item)</c>, 11.6096 0x005657B0; the select is retail-gap slice
    /// S16's); a test calls this with a location mask instead of a pixel.
    /// </summary>
    internal bool ExamineMask(uint mask, GameExaminePanel examine)
    {
        var session = _context.Session;
        var guid = UpperItemAt(session.State.Self.Inventory.Equipped, mask, session.State.Self.Guid);
        if (guid == 0)
        {
            return false;
        }

        SelectRequester?.Invoke(guid);
        return examine.Open(guid);
    }

    /// <summary>
    /// A screen point over the figure's click map whose colour is the body part <paramref name="partMask"/> (one of <see cref="HitTestColors"/>' masks), for checks that drive the real mouse (retail-gap slice S16).
    /// False when the click map is not ready or no pixel has that colour.
    /// </summary>
    public bool TryGetPartScreenPoint(uint partMask, out int x, out int y)
    {
        x = y = 0;
        if (_clickMask is null || ClickMapImage() is not { } image)
        {
            return false;
        }

        var screen = _clickMask.ScreenBox;
        var w = Math.Min(image.Width, screen.X1 - screen.X0);
        var h = Math.Min(image.Height, screen.Y1 - screen.Y0);
        for (var py = 0; py < h; py++)
        {
            for (var px = 0; px < w; px++)
            {
                var at = (py * image.Width + px) * 4;
                if (MaskOfColor(image.Pixels[at], image.Pixels[at + 1], image.Pixels[at + 2]) == partMask)
                {
                    // Prefer a point with the same colour on every side, so a rounding of the mouse lands on the part.
                    if (px > 0 && py > 0 && px + 1 < w && py + 1 < h
                        && MaskAtPixel(image, px - 1, py) == partMask && MaskAtPixel(image, px + 1, py) == partMask && MaskAtPixel(image, px, py - 1) == partMask && MaskAtPixel(image, px, py + 1) == partMask)
                    {
                        x = screen.X0 + px;
                        y = screen.Y0 + py;
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private static uint MaskAtPixel(UiImage image, int px, int py)
    {
        var at = (py * image.Width + px) * 4;
        return MaskOfColor(image.Pixels[at], image.Pixels[at + 1], image.Pixels[at + 2]);
    }

    /// <summary>
    /// Starts the click map's decode when the page shows. Retail makes the map once, in <c>gmPaperDollUI::PostInit</c> (11.6096 0x004A56D0) through <c>CreateClickMap</c> (0x004A4BC0), before any click; a host that
    /// decodes on a worker answers the first ask pending, so the ask is made here rather than at the first click.
    /// </summary>
    private void PrefetchClickMap() => _ = ClickMapImage();

    /// <summary>The click map's image (<c>CreateClickMap</c> 0x004A4BC0), or null: quietly while it decodes, loud once when it has no DID or does not exist.</summary>
    private UiImage? ClickMapImage()
    {
        var did = _context.CharGen?.View3D?.UiAssetDid(ClickMapEnum) ?? 0;
        UiImage? image = null;
        var lookup = did == 0 || _context.Manager.Services.Images is not { } images ? UiImageLookup.Missing : images.TryGetImage(did, out image);
        if (lookup == UiImageLookup.Ready && image is not null)
        {
            return image;
        }

        if (lookup != UiImageLookup.Pending)
        {
            _context.Manager.LogOnce("paperdoll:clickmap", LogSeverity.Warning, "TODO(m4-paperdoll-figure-click): the figure's click map (CreateClickMap 0x004A4BC0, UI asset enum 0x1000000C) is not available; the body-part click selects and examines nothing");
        }

        return null;
    }

    private static PaperDollClickEntry[] BuildClickMap()
    {
        const uint pairs = (uint)(EquipMask.WristWearLeft | EquipMask.WristWearRight | EquipMask.FingerWearLeft | EquipMask.FingerWearRight);
        var map = new PaperDollClickEntry[SlotTable.Count];
        for (var i = 0; i < map.Length; i++)
        {
            var slot = SlotTable[i];
            map[i] = new PaperDollClickEntry(slot.ElementId, slot.Name, (EquipMask)slot.Mask, slot.Side, slot.Armour, (slot.Mask & pairs) != 0 ? PaperDollDropRule.FreeSide : PaperDollDropRule.SlotLocations);
        }

        return map;
    }
}

/// <summary>
/// A paperdoll slot as a drop target: an item whose valid locations include the slot's is wielded (<see cref="IActionApi.Wield"/>, <see cref="ActionSource.Ui"/>) at the mask <see cref="GameDrops.WieldMask"/> gives; a part of a stack is
/// split to the slot (<see cref="IActionApi.SplitToWield"/>, GameAction 0x019B: <c>ACCWeenieObject::UIAttemptWield</c> 11.6096 0x0058E3C0). Retail-gap S10 (closes <c>TODO(m4-drag-wield-from-container)</c>): an item in the open
/// container or on the ground is wielded straight from there, as retail's <c>gmPaperDollUI::AcceptDragObject</c> (0x004A3E80) tests no ownership (ACE walks to it and picks it up first, and refuses in a combat mode with "Cannot pick
/// that up and wield it while not at peace!"); refused are an item another character wields, one worn at the slot already and, outside peace, one that cannot be held in combat (<see cref="GameInventoryPage.HoldRefused"/>).
/// </summary>
public sealed class GamePaperDollDrop(UiLoginContext context, PaperDollSlot slot) : IUiDropTarget
{
    /// <summary>The slot this target stands for.</summary>
    public PaperDollSlot Slot => slot;

    /// <inheritdoc/>
    public bool HighlightsCell => true;

    /// <summary>The last wield a drop sent, or null.</summary>
    public ActionHandle? LastAction { get; private set; }

    /// <summary>How many drops this slot sent.</summary>
    public int Drops { get; private set; }

    /// <summary>
    /// The verdict for <paramref name="item"/> and the mask it would be wielded at (0 unless <see cref="DropVerdict.Ok"/>): the item's locations against the slot's, and the hold. This is the drag-over's answer
    /// (<c>gmPaperDollUI::OnItemListDragOver</c>, 11.6096 0x004A45E0: the locations and a quiet <c>AutoWieldIsLegal</c> 0x0055FAD0, which has no clothing-priority test), so a covered item shows accept over its slot;
    /// the wear legality comes only at the release (<see cref="WearCheck"/>).
    /// </summary>
    public DropVerdict Check(uint item, out uint mask)
    {
        mask = 0;
        var session = context.Session;
        var inventory = session.State.Self.Inventory;
        if (!GameDrops.HeldOrVisible(session.State, item))
        {
            return DropVerdict.NotHeld; // retail-gap S10: held or in sight (retail tests no ownership)
        }

        if (!session.State.Objects.TryGet(item, out var obj))
        {
            return DropVerdict.DoesNotFit;
        }

        if (obj.WielderId is { } wielder && wielder != 0 && wielder != GameDrops.PlayerGuid(session))
        {
            return DropVerdict.WieldedByOther; // CPlayerSystem::AutoWield (0x005617D0)
        }

        var valid = obj.ItemFields().ValidLocations;

        // gmPaperDollUI::AcceptDragObject (0x004A3E80): a melee weapon dropped on the shield slot is wielded there, in the off hand (the left side), and only there.
        var offHand = slot.Mask == (uint)EquipMask.Shield && (valid & (uint)EquipMask.MeleeWeapon) != 0;
        var choice = offHand ? (uint)EquipMask.Shield : GameDrops.WieldMask(inventory, slot.Mask, valid);
        if (choice == 0 || (inventory.TryGetEquipped(item, out var worn) && (worn.Location & slot.Mask) != 0))
        {
            return DropVerdict.DoesNotFit;
        }

        if (GameInventoryPage.HoldRefused(session.State.Self.Qualities.CombatMode, valid, obj.ItemType))
        {
            return DropVerdict.InCombat;
        }

        mask = choice;
        return DropVerdict.Ok;
    }

    /// <summary>
    /// The release's wear legality on a head, shirt, hand, pants, foot or cloak slot (slot mask within 0x80001FF): <c>AcceptDragObject</c> (0x004A3E80) wears the item through <c>CPlayerSystem::AutoWear</c> (0x00560F30) when its
    /// locations meet the slot's, and AutoWear asks <c>AutoWearIsLegal</c> (0x0055FCB0) aloud. Sets <see cref="LastWear"/> and <see cref="LastBlocker"/>; <see cref="WearVerdict.Legal"/> for any other slot, for an item whose locations
    /// miss the slot (retail says nothing there), and for an item that is not held.
    /// </summary>
    public WearVerdict WearCheck(uint item)
    {
        LastWear = WearVerdict.Legal;
        LastBlocker = 0;
        var state = context.Session.State;
        if ((slot.Mask & PaperDollWearRules.AutoWearSlots) == 0 || item == 0 || !state.Self.Inventory.Find(item).Held || !state.Objects.TryGet(item, out var obj) || (obj.ItemFields().ValidLocations & slot.Mask) == 0)
        {
            return LastWear;
        }

        LastWear = PaperDollWearRules.AutoWearIsLegal(state, item, out var blocker);
        LastBlocker = blocker;
        return LastWear;
    }

    /// <summary>The wear legality the last release on this slot found (<see cref="WearCheck"/>).</summary>
    public WearVerdict LastWear { get; private set; }

    /// <summary>The worn item <see cref="LastWear"/> names, or 0.</summary>
    public uint LastBlocker { get; private set; }

    /// <summary>Where retail's wear and refusal lines are shown (the shell's chat); null logs them only.</summary>
    public Action<string>? Notice { get; set; }

    /// <summary>Names an item in a wear line (NAME_APPROPRIATE; the doll's <c>SlotName</c>), or null for the bare name.</summary>
    public Func<uint, string?>? NameOf { get; set; }

    /// <inheritdoc/>
    public bool Accepts(in UiDragPayload drag, UiItem? cell) => Check(drag.ItemId, out _) == DropVerdict.Ok;

    /// <inheritdoc/>
    public string? Refusal(in UiDragPayload drag, UiItem? cell)
    {
        var verdict = Check(drag.ItemId, out _);
        if (verdict == DropVerdict.DoesNotFit && WearLine(drag.ItemId) is { } line)
        {
            return line; // an item worn at this slot already: AutoWear's "The %s is already being worn"
        }

        if (verdict == DropVerdict.WieldedByOther && Notice is { } notice && context.Session.State.Objects.TryGet(drag.ItemId, out var obj))
        {
            notice("The " + RetailObjectName.Appropriate(obj, context.Manager.Services.MaterialName) + " is being wielded by someone else");
        }

        return GameDrops.Describe(verdict);
    }

    /// <summary>What the drops share (the one-at-a-time request); the S10 wiring gives every target one instance. Null: no ready check.</summary>
    public GameDropState? Shared { get; set; }

    /// <inheritdoc/>
    public void Drop(in UiDragPayload drag, UiItem? cell)
    {
        if (Check(drag.ItemId, out var mask) != DropVerdict.Ok || !GameDrops.ReadyToWield(context, Shared))
        {
            return;
        }

        if (WearLine(drag.ItemId) is not null || LastWear is not (WearVerdict.Legal or WearVerdict.NotWearable))
        {
            context.Manager.Services.Log.Info("retailui", string.Create(CultureInfo.InvariantCulture, $"drag: item 0x{drag.ItemId:X8} on the {slot.Name} slot refused by AutoWearIsLegal ({LastWear}); nothing was sent"));
            return;
        }

        Drops++;
        LastAction = GameDrops.SendWield(context.Session, drag.ItemId, (EquipMask)mask, drag.Amount);
        Shared?.SentWield(LastAction, GamePlaceRules.IsSplitting(context.Session.State, drag.ItemId, drag.Amount));
        context.Manager.Input.Drag.KeepGhostUntil(LastAction);
        context.Manager.Services.Log.Info("retailui", string.Create(CultureInfo.InvariantCulture, $"drag: item 0x{drag.ItemId:X8} dropped on the {slot.Name} slot: {LastAction.Summary}"));
    }

    /// <summary>Runs <see cref="WearCheck"/> for <paramref name="item"/> and says retail's line for its verdict, if it has one (returned, and told to <see cref="Notice"/>).</summary>
    private string? WearLine(uint item)
    {
        if (PaperDollWearRules.Notice(WearCheck(item), GamePaperDollFigureDrop.NameFor(context, NameOf, LastBlocker)) is not { } line)
        {
            return null;
        }

        Notice?.Invoke(line);
        return line;
    }
}

/// <summary>
/// The figure as a drop target (M5 7 D122; <c>gmPaperDollUI::HandleDropRelease</c> 0x004A50F0 over the click mask 0x100001D6, then
/// <c>AcceptPaperDollDragObject</c> 0x004A4DE0): a carried item that is clothing, armour or a cloak (valid locations within 0x8007FFF) is
/// worn (<c>CPlayerSystem::AutoWear</c>: its locations whole, as a double click wears it, <see cref="WieldSlotChoice"/>); anything else is
/// refused with retail's "You can't put that item there" (notice 0x1A, a chat line through <see cref="Notice"/>). Retail-gap slice S16 adds retail's wear legality
/// (<see cref="PaperDollWearRules"/>: "You must remove your %s to wear that", "The %s is already being worn"; a worn item without an overlapping priority is legal and is worn again, as retail asks the server) and the
/// drag-over overlay (<see cref="IUiDropHover"/>: <c>HandlePaperDollDragOver</c> 0x004A3DE0 sets the overlay 0x1000046D under the mask to 0x10000040 for a legal item, 0x10000041 for one that is not and not blocked by itself,
/// leaves it for one blocked by itself or a spell; it goes back to 0x1000003F when the drag leaves or ends).
/// </summary>
public sealed class GamePaperDollFigureDrop(UiLoginContext context, UiElement? overlay = null) : IUiDropTarget, IUiDropHover
{
    /// <summary>The wearable locations the figure takes: clothing, armour and the cloak.</summary>
    public const uint WearLocations = PaperDollWearRules.WearLocations;

    /// <summary>Retail's refusal (<c>AcceptPaperDollDragObject</c>).</summary>
    public const string CannotPutThere = "You can't put that item there";

    /// <summary>The drag-over overlay (a 32x32 field inside the click mask).</summary>
    public const uint OverlayId = 0x1000046D;

    /// <summary>The overlay's state with no drag over the figure (hidden by its base property).</summary>
    public const uint OverlayNormal = 0x1000003F;

    /// <summary>The overlay's accept state (its accept mark).</summary>
    public const uint OverlayAccept = 0x10000040;

    /// <summary>The overlay's refuse state (its refuse mark).</summary>
    public const uint OverlayRefuse = 0x10000041;

    /// <summary>Where the refusal is shown (the shell's chat); null logs it only.</summary>
    public Action<string>? Notice { get; set; }

    /// <summary>What the drops share (the one-at-a-time request); the S10 wiring sets it. Null: no ready check.</summary>
    public GameDropState? Shared { get; set; }

    /// <summary>Names an item in a wear line (NAME_APPROPRIATE), or null for the bare name.</summary>
    public Func<uint, string?>? NameOf { get; set; }

    /// <summary>The last wear a drop sent, or null.</summary>
    public ActionHandle? LastAction { get; private set; }

    /// <summary>The wear legality the last <see cref="Check"/> found.</summary>
    public WearVerdict LastWear { get; private set; }

    /// <summary>The overlay element, or null when the layout lacks it.</summary>
    public UiElement? Overlay => overlay;

    /// <summary>The state the overlay was last set to (0 before any drag crossed the figure).</summary>
    public uint OverlayState { get; private set; }

    /// <inheritdoc/>
    public bool HighlightsCell => false;

    /// <summary>The verdict for <paramref name="item"/> and the mask it would be worn at (0 unless <see cref="DropVerdict.Ok"/>).</summary>
    public DropVerdict Check(uint item, out uint mask)
    {
        mask = 0;
        var session = context.Session;
        var inventory = session.State.Self.Inventory;
        if (!GameDrops.HeldOrVisible(session.State, item))
        {
            return DropVerdict.NotHeld; // retail-gap S10: held or in sight (AcceptPaperDollDragObject 0x004A4DE0 tests no ownership)
        }

        if (session.State.Objects.TryGet(item, out var worn) && worn.WielderId is { } wielder && wielder != 0 && wielder != GameDrops.PlayerGuid(session))
        {
            return DropVerdict.WieldedByOther;
        }

        LastWear = PaperDollWearRules.AutoWearIsLegal(session.State, item, out var blocker);
        LastBlocker = blocker;
        switch (LastWear)
        {
            case WearVerdict.NotWearable:
                return DropVerdict.DoesNotFit;
            case WearVerdict.BlockedBySelf:
                return DropVerdict.AlreadyThere;
            case WearVerdict.Covered or WearVerdict.RefusedSilently:
                return DropVerdict.DoesNotFit;
        }

        session.State.Objects.TryGet(item, out var obj);
        mask = WieldSlotChoice.Choose(inventory, obj!.ItemFields().ValidLocations);
        return DropVerdict.Ok;
    }

    /// <summary>The worn item the last refusal names (the item itself when blocked by self), or 0.</summary>
    public uint LastBlocker { get; private set; }

    /// <inheritdoc/>
    public bool Accepts(in UiDragPayload drag, UiItem? cell) => Check(drag.ItemId, out _) == DropVerdict.Ok;

    /// <inheritdoc/>
    public string? Refusal(in UiDragPayload drag, UiItem? cell)
    {
        var verdict = Check(drag.ItemId, out _);
        var line = LastWear switch
        {
            _ when verdict == DropVerdict.NotHeld => null,
            WearVerdict.NotWearable => CannotPutThere,
            _ => PaperDollWearRules.Notice(LastWear, NameFor(context, NameOf, LastBlocker)),
        };
        if (line is not null)
        {
            Notice?.Invoke(line);
        }

        return line ?? GameDrops.Describe(verdict);
    }

    /// <inheritdoc/>
    public void Drop(in UiDragPayload drag, UiItem? cell)
    {
        if (Check(drag.ItemId, out var mask) != DropVerdict.Ok || !GameDrops.ReadyToWield(context, Shared))
        {
            return;
        }

        LastAction = GameDrops.SendWield(context.Session, drag.ItemId, (EquipMask)mask, drag.Amount);
        Shared?.SentWield(LastAction, GamePlaceRules.IsSplitting(context.Session.State, drag.ItemId, drag.Amount));
        context.Manager.Input.Drag.KeepGhostUntil(LastAction);
        context.Manager.Services.Log.Info("retailui", string.Create(CultureInfo.InvariantCulture, $"drag: item 0x{drag.ItemId:X8} dropped on the figure: {LastAction.Summary}"));
    }

    /// <summary>
    /// <c>HandlePaperDollDragOver</c> (0x004A3DE0) on each pointer move over the figure: a legal item shows accept; an item that is not legal and not blocked by itself shows refuse;
    /// one blocked by itself leaves it. Quiet (<c>AutoWearIsLegal</c> with its quiet flag): nothing is said. A drag whose release goes elsewhere (a shortcut, whose owner keeps the release; the drop info's flags &amp; 0xE)
    /// never reaches here (<see cref="UiDrag"/> tells only a target the source's owner hands the release to); a spell has no item and leaves the overlay.
    /// An item neither held nor in sight shows refuse, as its release is refused (<see cref="Check"/>); one in the open container or on the ground is worn from there.
    /// </summary>
    public void DragOver(in UiDragPayload drag)
    {
        if (drag.ItemId == 0)
        {
            return;
        }

        if (!GameDrops.HeldOrVisible(context.Session.State, drag.ItemId))
        {
            SetOverlay(OverlayRefuse);
            return;
        }

        // AutoWearIsLegal (0x0055FCB0) asks IsPlayerReadyToMakeInventoryRequest first and is false, not blocked by self, while a request waits: the refuse mark. Retail asks it without the quiet flag even here, so its
        // line prints on every move over the figure; Lifestone stays quiet unless --retail-paperdoll-ready-line (UiRetailGlitches.PaperDollReadyLine).
        if (Shared is not null && !GamePlaceRules.ReadyForUiMove(context.Session, Shared.LastMove, out var busy))
        {
            if ((context.Manager.Services.RetailGlitches & UiRetailGlitches.PaperDollReadyLine) != 0)
            {
                Shared.Say(busy);
            }

            SetOverlay(OverlayRefuse);
            return;
        }

        var wear = PaperDollWearRules.AutoWearIsLegal(context.Session.State, drag.ItemId, out _);
        if (wear == WearVerdict.Legal)
        {
            SetOverlay(OverlayAccept);
        }
        else if (wear != WearVerdict.BlockedBySelf)
        {
            SetOverlay(OverlayRefuse);
        }
    }

    /// <summary>The drag left the figure or ended (message 62 with no drag element, message 21 over the mask): the overlay goes back to its normal state.</summary>
    public void DragLeft()
    {
        if (OverlayState != 0)
        {
            SetOverlay(OverlayNormal);
        }
    }

    private void SetOverlay(uint state)
    {
        if (OverlayState == state)
        {
            return;
        }

        OverlayState = state;
        overlay?.SetState(state);
    }

    /// <summary>The name a wear line gives <paramref name="guid"/>: <paramref name="nameOf"/>'s (NAME_APPROPRIATE), else the object's own name, else empty.</summary>
    internal static string NameFor(UiLoginContext context, Func<uint, string?>? nameOf, uint guid) =>
        guid == 0 ? string.Empty : nameOf?.Invoke(guid) ?? (context.Session.State.Objects.TryGet(guid, out var obj) ? obj.Name : string.Empty);
}