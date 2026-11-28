using System.Globalization;
using System.Text;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>One slot of the paperdoll: its item list, the equip locations it holds and which hand it is on (<c>gmPaperDollUI::GetLocationInfoFromElementID</c>).</summary>
/// <param name="ElementId">The slot's item list (32x32, one cell).</param>
/// <param name="Mask">The equip locations the slot shows (an item that occupies any of these bits is shown in it).</param>
/// <param name="Side">Retail's <c>UI_SLOT_SIDE</c>: 0 none, 1 left, 2 right.</param>
/// <param name="Name">The slot's name (tests and logs).</param>
/// <param name="Armour">True for the nine armour slots, which retail hides until the "slots" checkbox is checked.</param>
public readonly record struct PaperDollSlot(uint ElementId, uint Mask, int Side, string Name, bool Armour);

/// <summary>
/// The paperdoll of the inventory page (panel 7, <c>gmPaperDollUI</c> 0x10000024, element 0x100001CD; M3 2.2 slice b2, docs/milestones/m3-plan.md section 4.6): each worn or wielded item (<see cref="PlayerInventory.Equipped"/>) in the
/// slot of its equip location, on b1's <see cref="UiItem"/>; a double click on one takes it off through <see cref="IActionApi.MoveToPack"/>. Read-only otherwise, except the drag and drop of M4 2.2 s3 (D4: a worn item is a drag source and each slot takes a dropped item; see <see cref="ClickMap"/>).
/// </summary>
/// <remarks>
/// <para>
/// <b>Retail.</b> <c>gmPaperDollUI::GetLocationInfoFromElementID</c> (11.6096 0x004A3B60) maps each slot list's element id to its location mask and side (<see cref="SlotTable"/>);
/// <c>RemakeCharacterInventory</c> (0x004A6930) empties every slot (<c>SetUIItemIntoLocation(0, 0x7FFFFFFF)</c>) and places each of the player's inventory placements, then redresses the figure;
/// <c>SetUIItemIntoLocation</c> (0x004A6300) tests the placement's mask against each slot's locations, so an item that covers several locations (a coat: chest, abdomen, upper arm and lower arm armour) is
/// shown in every one of those slots; the weapon slot takes any of 0x3500000 (melee, missile, held, two-handed). <c>PostInit</c> (0x004A56D0) hides the nine armour slots (head, chest, abdomen, upper arm, lower arm,
/// hand, upper leg, lower leg, foot) and the "slots" checkbox 0x100005BE (<c>ListenToElementMessage</c>, 0x004A5FA0) swaps the views: checked shows those nine and hides the 3D figure and its click mask,
/// unchecked the reverse. The ammunition slot's mask is a string address in the decompile (an inlined constant); it is taken as the ammunition location 0x800000, the only free location of the weapon group, and
/// matches the slot's place beside the weapon slot.
/// </para>
/// <para>
/// <b>The double click.</b> Retail's double click on a worn item is <c>ItemHolder::UseObject</c> (0x005898B0): <c>DetermineUseResult</c> (0x00589290) answers 2 for an item the player wields, and
/// <c>CPlayerSystem::UsingItem</c> (0x00563D10) answers 2 with <c>CPlayerSystem::PlaceInBackpack</c> (0x0055E5E0), which sends GameAction 0x0019 (put in container: the player's main pack). That is
/// <see cref="IActionApi.MoveToPack"/> with container 0, the client's unwield; the pack list shows the item once the server's answer (GameEvent 0x0022) arrives and <see cref="InventoryChanged"/> redraws it.
/// </para>
/// <para>
/// <b>Lifestone.</b> The page marks itself dirty on <see cref="InventoryChanged"/>, <see cref="ObjectCreated"/> of a worn item; the redraw is once, when shown, and once on the next frame after a change, touching only the slots whose item changed. A worn item whose world object has not arrived is left out until it does.
/// <b>The figure</b> (M3 2.2 b4, <see cref="PaperDollFigure"/>): retail draws the player's body in the viewport 0x100001D5 (<c>RedressCreature</c> 0x004A3F30, <c>UpdateForRace</c> 0x004A4240). The page makes the view model when
/// it first shows and hands it to the host (<see cref="ICg3DViewHost.AttachFigure"/>, the same drawing as character creation's); it is made again only when the player's appearance changed (the player's ObjDescEvent, an item
/// worn or taken off), when the page next shows. A page whose host cannot serve it (no view data, no view host) opens on the slots view as before (<c>TODO(m3-paperdoll-figure)</c>, logged once). A figure the page serves
/// opens as retail does: the nine armour slots hidden, the viewport and the click mask shown.
/// </para>
/// <para>
/// <b>The sigil slots</b> (closes <c>TODO(m3-aetheria)</c>): <c>gmPaperDollUI::UpdateAetheria</c> (11.6096 0x004A41C0), from
/// <c>RecvNotice_PlayerDescReceived</c> (0x004A4750) and <c>OnQualityChanged</c> (0x004A4800), shows the blue, yellow and red
/// sigil slots by bits 1, 2 and 4 of the player's int property 322 (the Aetheria slots the character has unlocked); with
/// none, all three are hidden. They showed always before, three empty round glyphs at the top of the slots.
/// </para>
/// <para>
/// <b>The figure's click</b> (<c>CreateClickMap</c> 0x004A4BC0, see <see cref="ClickMap"/>): the left click selects the worn item under the cursor and the right button selects and examines it; with a target mode on, the
/// left click runs the mode on the player (<c>gmPaperDollUI::ListenToElementMessage</c> 0x004A5FA0, <c>ClientUISystem::ExecuteTargetModeForItem</c>).
/// </para>
/// <para>
/// The part selection flash is <see cref="PaperDollPartLighting"/> (GamePaperDoll.Selection.cs); the sharp view is <see cref="PaperDollFigure.SharpMode"/>; the checkbox's targets: the handler toggles the members at +1640 and +1652,
/// two of the viewport, the click mask and the overlay, and the layout settles which (the mask 0x100001D6 is a mouse-visible button at 51,0 100x214 over the armour slots, so a mask left shown on the slots view would take their
/// clicks; the overlay 0x1000046D is the mask's child): the viewport and the click mask, as built (docs/retail-ui.md section 23.5).
/// </para>
/// </remarks>
public sealed partial class GamePaperDoll : IGamePanel, IUiElementListener, IDisposable
{
    /// <summary>The panel id of the page (the inventory page).</summary>
    public const uint Panel = 7;

    /// <summary>The paperdoll element (<c>gmPaperDollUI</c>).</summary>
    public const uint PaperDollId = 0x100001CD;

    /// <summary>The figure's viewport.</summary>
    public const uint ViewportId = 0x100001D5;

    /// <summary>The button over the figure (retail's click mask).</summary>
    public const uint ClickMaskId = 0x100001D6;

    /// <summary>The "slots" checkbox.</summary>
    public const uint SlotsCheckboxId = 0x100005BE;

    /// <summary>True: the figure is built (<see cref="PaperDollFigure"/>, served to the viewport by the host's <see cref="ICg3DViewHost.AttachFigure"/>); a page whose host cannot serve it opens on the slots view (<see cref="FigureServed"/> false).</summary>
    public const bool FigureBuilt = true;

    /// <summary>The player's int property of unlocked Aetheria slots (322, <c>AetheriaBitfield</c>): bits 1, 2 and 4 are the blue, yellow and red sigil slots.</summary>
    public const uint AetheriaBitfieldProperty = 0x142;

    /// <summary>The weapon slot's locations: melee, missile, held and two-handed.</summary>
    public const uint WeaponLocations = 0x3500000;

    /// <summary>The slots, in the order of retail's <c>SetUIItemIntoLocation</c>.</summary>
    public static IReadOnlyList<PaperDollSlot> SlotTable { get; } =
    [
        new(0x100001DA, 0x8000, 0, "neck", false),
        new(0x100001DB, 0x10000, 1, "left wrist", false),
        new(0x100001DD, 0x20000, 2, "right wrist", false),
        new(0x100001DC, 0x40000, 1, "left ring", false),
        new(0x100001DE, 0x80000, 2, "right ring", false),
        new(0x100001DF, WeaponLocations, 0, "weapon", false),
        new(0x100001E1, 0x200000, 0, "shield", false),
        new(0x100001E0, 0x800000, 0, "ammunition", false),
        new(0x100001E3, 0x40, 0, "pants", false),
        new(0x100001E2, 0x2, 0, "shirt", false),
        new(0x1000058E, 0x4000000, 0, "trinket", false),
        new(0x100005E9, 0x8000000, 0, "cloak", false),
        new(0x10000595, 0x10000000, 0, "sigil one", false),
        new(0x10000596, 0x20000000, 0, "sigil two", false),
        new(0x10000597, 0x40000000, 0, "sigil three", false),
        new(0x100005AB, 0x1, 0, "head", true),
        new(0x100005AC, 0x200, 0, "chest", true),
        new(0x100005AD, 0x400, 0, "abdomen", true),
        new(0x100005AE, 0x800, 0, "upper arm", true),
        new(0x100005AF, 0x1000, 0, "lower arm", true),
        new(0x100005B0, 0x20, 0, "hand", true),
        new(0x100005B1, 0x2000, 0, "upper leg", true),
        new(0x100005B2, 0x4000, 0, "lower leg", true),
        new(0x100005B3, 0x100, 0, "foot", true),
    ];

    private readonly UiLoginContext _context;
    private readonly UiElement _page;
    private readonly UiElement? _viewport;
    private readonly UiElement? _clickMask;
    private readonly UiButton? _checkbox;
    private readonly UiItemList[] _lists;
    private readonly uint[] _shown;
    private readonly IDisposable[] _subscriptions;
    private readonly GamePaperDollDrop[] _drops;
    private readonly bool[] _tipped;
    private bool _dirty = true;
    private bool _slotsView;
    private bool _todosLogged;
    private bool _figureTodoLogged;
    private readonly bool _hasHost;
    private PaperDollFigure? _figure;
    private IDisposable? _attachment;
    private bool _figureStale = true;

    private GamePaperDoll(UiLoginContext context, UiElement page, UiElement? viewport, UiElement? clickMask, UiButton? checkbox, UiItemList[] lists)
    {
        _context = context;
        _page = page;
        _viewport = viewport;
        _clickMask = clickMask;
        _checkbox = checkbox;
        _lists = lists;
        _shown = new uint[lists.Length];
        _tipped = new bool[lists.Length];
        _drops = new GamePaperDollDrop[lists.Length];
        var drag = context.Manager.Input.Drag;
        for (var i = 0; i < lists.Length; i++)
        {
            lists[i].ItemActivated += OnSlotActivated;
            lists[i].ItemExamined += OnSlotExamined; // M4 3.2 s4c: a right click on a worn item examines it
            lists[i].ItemSelected += OnSlotSelected; // S16: a click on a worn item selects it (SetSelectedObject)

            // M4 2.2 s3 (D4, closes TODO(m3-paperdoll-clickmap) for the slots): a worn item is a drag source (to a pack, a side pack, another slot or the world view) and each slot takes a dropped item it can hold (ClickMap).
            lists[i].DragSource = true;
            _drops[i] = new GamePaperDollDrop(context, SlotTable[i]);
            drag.RegisterTarget(lists[i], _drops[i]);
        }

        // M5 7 D122: the figure takes a dropped wearable (HandleDropRelease over the click mask; AcceptPaperDollDragObject).
        FigureDrop = new GamePaperDollFigureDrop(context, clickMask?.GetChildRecursive(GamePaperDollFigureDrop.OverlayId));
        if (clickMask is not null)
        {
            drag.RegisterTarget(clickMask, FigureDrop);
            drag.RegisterPressSource(clickMask, this); // retail-gap slice S16: the figure drags the worn item under the mouse (message 33)
        }

        // PostInit (0x004A56D0) hides the armour slots and shows the figure; a host that cannot serve the figure (no view data or view host) leaves the page on the slots view.
        _hasHost = viewport is not null && context.CharGen is { View3D: not null, ViewHost: not null };
        if (_hasHost)
        {
            // The viewport owns a surface whose picture draws over the page's own (docs/retail-ui.md section 17), and the slots lie inside its box: each slot gets a surface of its own, after the viewport's
            // in the tree, so the slots draw over the figure as retail's do (the figure's view is black behind it, as retail's creature mode).
            for (var i = 0; i < lists.Length; i++)
            {
                lists[i].SetShouldOwnObject(true);
            }

            checkbox?.SetShouldOwnObject(true); // the "Slots" checkbox lies inside the viewport's box too
        }

        ApplyView(slotsView: !FigureBuilt || !_hasHost);
        UpdateAetheria();
        page.RegisterForElementMessages(this);
        var events = context.Session.Events;
        _subscriptions =
        [
            events.Subscribe<InventoryChanged>(OnInventoryChanged), events.Subscribe<ObjectCreated>(OnObjectCreated), events.Subscribe<ObjectDescChanged>(OnObjectDescChanged),
            events.Subscribe<QualitiesChanged>(OnQualitiesChanged),
        ];
    }

    /// <summary>The panel id (7).</summary>
    public uint PanelId => Panel;

    /// <summary>How many times the paperdoll redrew (a test counts redraws).</summary>
    public int Refreshes { get; private set; }

    /// <summary>True while the nine armour slots show (and the figure and its click mask are hidden).</summary>
    public bool SlotsViewShown => _slotsView;

    /// <summary>True while the figure is served to the viewport (the model is built and the host draws it).</summary>
    public bool FigureServed => _attachment is not null;

    /// <summary>The figure's view model, or null before the page first showed (or when the host cannot serve it).</summary>
    public PaperDollFigure? Figure => _figure;

    /// <summary>The figure's drop target (a wearable dropped on the body is worn).</summary>
    public GamePaperDollFigureDrop FigureDrop { get; }

    /// <summary>Makes an object the selected one (<c>ACCWeenieObject::SetSelectedObject</c>): the shell's <see cref="Selection.GameSelection.SelectRequester"/>; null selects nothing.</summary>
    public Action<uint>? SelectRequester { get; set; }

    /// <summary>The "slots" checkbox, or null when the layout lacks it.</summary>
    public UiButton? Checkbox => _checkbox;

    /// <summary>The figure's viewport, or null when the layout lacks it.</summary>
    public UiElement? Viewport => _viewport;

    /// <summary>The button over the figure, or null when the layout lacks it.</summary>
    public UiElement? ClickMask => _clickMask;

    /// <summary>
    /// <c>gmPaperDollUI::GetLocationInfoFromElementID</c> (11.6096 0x004A3B60): the locations and side of slot list <paramref name="elementId"/>. False (and zeros) for an element that is no slot.
    /// </summary>
    public static bool GetLocationInfoFromElementId(uint elementId, out uint location, out int side)
    {
        foreach (var slot in SlotTable)
        {
            if (slot.ElementId == elementId)
            {
                location = slot.Mask;
                side = slot.Side;
                return true;
            }
        }

        location = 0;
        side = 0;
        return false;
    }

    /// <summary>The item list of slot <paramref name="elementId"/>, or null.</summary>
    public UiItemList? SlotList(uint elementId)
    {
        for (var i = 0; i < _lists.Length; i++)
        {
            if (SlotTable[i].ElementId == elementId)
            {
                return _lists[i];
            }
        }

        return null;
    }

    /// <summary>The guid of the item slot <paramref name="elementId"/> shows now (0 for an empty slot or an element that is no slot).</summary>
    public uint ItemIn(uint elementId)
    {
        for (var i = 0; i < _lists.Length; i++)
        {
            if (SlotTable[i].ElementId == elementId)
            {
                return _lists[i].CellAt(0)?.ItemId ?? 0;
            }
        }

        return 0;
    }

    /// <summary>
    /// The controller for the paperdoll, or null (logged) when the page, the paperdoll or one of its slots is missing from the layout or the item list class is not registered.
    /// </summary>
    public static GamePaperDoll? Create(UiLoginContext context, GamePanelHost host)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(host);
        var log = context.Manager.Services.Log;
        if (host.ElementFor(Panel) is not { } page || page.GetChildRecursive(PaperDollId) is not { } doll)
        {
            log.Warn("retailui", "the paperdoll (gmPaperDollUI 0x100001CD of panel 7) is not in the layout; no controller (TODO(m3-paperdoll))");
            return null;
        }

        var lists = new UiItemList[SlotTable.Count];
        for (var i = 0; i < lists.Length; i++)
        {
            if (doll.GetChildRecursive(SlotTable[i].ElementId) is not UiItemList list)
            {
                log.Warn("retailui", $"the paperdoll lacks its {SlotTable[i].Name} slot 0x{SlotTable[i].ElementId:X8} or the UIElement_ItemList class is not registered; no controller (TODO(m3-paperdoll))");
                return null;
            }

            lists[i] = list;
        }

        return new GamePaperDoll(context, doll, doll.GetChildRecursive(ViewportId), doll.GetChildRecursive(ClickMaskId), doll.GetChildRecursive(SlotsCheckboxId) as UiButton, lists);
    }

    /// <summary>The page just showed: the slots are made and drawn now.</summary>
    public void OnShown()
    {
        // A parent's visibility change is not announced to its descendants (b1): the page starts the one-cell lists itself.
        for (var i = 0; i < _lists.Length; i++)
        {
            _lists[i].BeginFill();
        }

        LogTodos();
        PrefetchClickMap();
        Refresh();
        ServeFigure();
        ShowSelection();
        LogShown();
    }

    /// <summary>
    /// One line each time the page shows (M5 7 D122: the owner saw no worn item on the live doll while the offline one shows the kit): the worn list's entries with their
    /// locations, what each filled slot shows, and any worn item whose world object has not arrived (a slot leaves those out), with the view.
    /// </summary>
    private void LogShown()
    {
        var session = _context.Session;
        var equipped = session.State.Self.Inventory.Equipped;
        var worn = new StringBuilder();
        var missing = new StringBuilder();
        for (var j = 0; j < equipped.Count; j++)
        {
            var item = equipped[j];
            var known = session.State.Objects.TryGet(item.Guid, out var obj);
            worn.Append(CultureInfo.InvariantCulture, $"{(worn.Length == 0 ? "" : ", ")}{(known ? obj!.Name : "?")} 0x{item.Guid:X8}@0x{item.Location:X}");
            if (!known)
            {
                missing.Append(CultureInfo.InvariantCulture, $"{(missing.Length == 0 ? "" : ", ")}0x{item.Guid:X8}");
            }
        }

        var shown = new StringBuilder();
        for (var i = 0; i < _lists.Length; i++)
        {
            if (_shown[i] != 0)
            {
                shown.Append(CultureInfo.InvariantCulture, $"{(shown.Length == 0 ? "" : ", ")}{SlotTable[i].Name}=0x{_shown[i]:X8}{(_lists[i].Visible ? "" : " (hidden)")}");
            }
        }

        _context.Manager.Services.Log.Info("retailui", $"paperdoll shown view={(_slotsView ? "slots" : "figure")} equipped={equipped.Count} [{worn}] slots=[{shown}] no_object=[{missing}]");
    }

    /// <summary>The page hid: it draws nothing until it shows again, and a running selection flash ends.</summary>
    public void OnHidden() => EndFlash();

    /// <summary>Once per shell frame while shown: a change since the last draw is drawn once.</summary>
    public void Step(double now)
    {
        if (_dirty)
        {
            Refresh();
        }

        if (_figureStale && _figure is not null)
        {
            _figureStale = false;
            _figure.Update(now);
        }

        StepSelection(now);
    }

    /// <summary>
    /// Redraws every slot from the player's equipped items (<c>RemakeCharacterInventory</c> 0x004A6930 over <c>SetUIItemIntoLocation</c> 0x004A6300): a slot shows the last equipped item whose locations include
    /// one of the slot's; a slot with none (or whose item has no world object yet) is empty and keeps the layout's art.
    /// </summary>
    public void Refresh()
    {
        _dirty = false;
        Refreshes++;
        var session = _context.Session;
        var equipped = session.State.Self.Inventory.Equipped;
        var objects = session.State.Objects;
        for (var i = 0; i < _lists.Length; i++)
        {
            var want = ShownIn(SlotTable[i].Mask, equipped, objects);
            var list = _lists[i];
            list.EnsureCells(1);
            if (list.CellAt(0) is not { } cell)
            {
                continue;
            }

            var tipStale = !_tipped[i] || _shown[i] != want;
            if (want != 0 && objects.TryGet(want, out var obj))
            {
                cell.ShowItem(want, GameInventoryPage.IconOf(obj));
                _shown[i] = want;
                if (tipStale)
                {
                    UpdateItemSlotTooltip(cell, i, SlotName(obj)); // retail sets the tip only when the slot is set (SetUIItemIntoLocation), so a stack fired down keeps its old name until then
                }
            }
            else
            {
                if (!cell.IsEmpty)
                {
                    cell.Clear();
                }

                _shown[i] = 0;
                if (tipStale)
                {
                    UpdateItemSlotTooltip(cell, i, null);
                }
            }

            _tipped[i] = true;
        }

        if (_selectionKnown)
        {
            SelectInSlots(_selected); // a refilled slot keeps the one selected object's highlight (UIElement_ItemList::RecvNotice_SetSelectedItem 0x004E41F0)
        }
    }

    /// <summary>
    /// The worn piece a slot of <paramref name="mask"/> shows (<c>SetUIItemIntoLocation</c> 0x004A6300 over <c>RemakeCharacterInventory</c>'s order): the last of <paramref name="equipped"/> whose locations include one of the
    /// slot's and whose world object has arrived; 0 for none.
    /// </summary>
    public static uint ShownIn(uint mask, IReadOnlyList<EquippedItem> equipped, WorldObjectTable objects)
    {
        ArgumentNullException.ThrowIfNull(equipped);
        ArgumentNullException.ThrowIfNull(objects);
        uint want = 0;
        for (var j = 0; j < equipped.Count; j++)
        {
            if ((equipped[j].Location & mask) != 0 && objects.Contains(equipped[j].Guid))
            {
                want = equipped[j].Guid;
            }
        }

        return want;
    }

    /// <summary>The checkbox's click (<c>gmPaperDollUI::ListenToElementMessage</c>, 0x004A5FA0): checked shows the armour slots, unchecked the figure.</summary>
    public UiListenResult ListenToElementMessage(in UiElementMessage message)
    {
        if (message.MessageId == UiMessageIds.ButtonClick && _checkbox is not null && ReferenceEquals(message.Element, _checkbox))
        {
            ApplyView(_checkbox.Highlighted);
            return UiListenResult.Handled;
        }

        // M4 3.2 s4c (closes TODO(m4-paperdoll-figure-click)): the right button over the figure examines the worn item under the mouse (message 28, parameter 8 of gmPaperDollUI::ListenToElementMessage 0x004A5FA0).
        if (message.MessageId == UiMessageIds.MouseDown && message.ElementId == ClickMaskId && message.Param1 == UiMouseActions.Right)
        {
            return ExamineFigureAtMouse() ? UiListenResult.Handled : UiListenResult.Default;
        }

        if (message.MessageId == UiMessageIds.MouseDown && message.ElementId == ClickMaskId && message.Param1 == UiMouseActions.Left)
        {
            return SelectFigureAtMouse() ? UiListenResult.Handled : UiListenResult.Default;
        }

        return UiListenResult.Default;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        foreach (var subscription in _subscriptions)
        {
            subscription.Dispose();
        }

        _page.UnregisterForElementMessages(this);
        var drag = _context.Manager.Input.Drag;
        for (var i = 0; i < _lists.Length; i++)
        {
            _lists[i].ItemActivated -= OnSlotActivated;
            _lists[i].ItemExamined -= OnSlotExamined;
            _lists[i].ItemSelected -= OnSlotSelected;
            drag.UnregisterTarget(_lists[i]);
            _lists[i].DragSource = false;
        }

        if (_clickMask is not null)
        {
            drag.UnregisterTarget(_clickMask);
            drag.UnregisterPressSource(_clickMask);
        }

        _attachment?.Dispose();
        _attachment = null;
    }

    /// <summary>
    /// The page's first show (retail: <c>PostInit</c> 0x004A56D0 calls <c>RedressCreature</c> 0x004A3F30): the figure is made from the player's object and handed to the host to draw in the viewport. Once; later
    /// changes re-dress it in <see cref="Step"/>.
    /// </summary>
    private void ServeFigure()
    {
        if (!_hasHost || _figure is not null || _context.CharGen is not { View3D: { } data, ViewHost: { } host })
        {
            return;
        }

        var figure = new PaperDollFigure(data, _context.Session, _context.Manager.Services.Log);
        _figureStale = false;
        figure.Update(_context.Manager.Now);
        _figure = figure;
        _attachment = host.AttachFigure(ViewportId, figure);
        if (_attachment is null)
        {
            _context.Manager.Services.Log.Warn("retailui", "TODO(m3-paperdoll-figure): the host cannot draw the paperdoll's figure; the viewport 0x100001D5 shows what is behind the UI");
        }
    }

    /// <summary>
    /// What the live review frames (M5 7 D129, <c>--doll-review-frames</c>) still wait for, or null when a frame may be taken: the player placed in the world
    /// (<paramref name="playerPlaced"/>), no portal tunnel (<paramref name="tunnelVisible"/>), the shell built and painted, the inventory page open and drawn
    /// (its window and every ancestor shown), and this doll drawn in it (its page and the always-shown weapon slot shown, the figure served when the host can).
    /// The 15:19 UTC live run of 2026-10-29 took both frames in the login's portal space, with the page open by the saved layout and nothing of it drawn yet.
    /// The player must also have materialised (<paramref name="playerMaterialised"/>): the 15:34 UTC run took both frames 0.4 s into the arrival (portal state 6,
    /// before LoginComplete), when the player is still hidden and shows, as in retail, only as the Hidden script's pink bubbles with no body inside.
    /// </summary>
    public static string? ReviewFrameWait(GamePlayScreen? shell, bool playerPlaced, bool tunnelVisible, bool playerMaterialised = true)
    {
        if (WorldReviewWait(shell, playerPlaced, tunnelVisible, playerMaterialised) is { } world)
        {
            return world;
        }

        var host = shell!.PanelHost!;
        if (!host.IsOpen || host.CurrentPanel != Panel || host.Window is not { IsShown: true })
        {
            return "the inventory page to show";
        }

        var doll = shell.PanelControllers?.ControllersOf(Panel).OfType<GamePaperDoll>().FirstOrDefault();
        if (doll is null || !doll._page.IsShown || doll.SlotList(0x100001DF) is not { IsShown: true } || (doll._hasHost && !doll.FigureServed))
        {
            return "the paper doll to be drawn";
        }

        return null;
    }

    /// <summary>
    /// The part of a live review frame's wait that is the world's, shared by the doll's and the examination's frames (M5 7 D129, S6): the player placed, no portal tunnel, the player materialised, the shell built
    /// and painted with its panel host, and the spew box empty (its last portal notice lives 5 s into the world: <see cref="Chat.GameSpewBox"/>). Null when all hold.
    /// </summary>
    public static string? WorldReviewWait(GamePlayScreen? shell, bool playerPlaced, bool tunnelVisible, bool playerMaterialised = true)
    {
        if (!playerPlaced)
        {
            return "the player to be placed in the world";
        }

        if (tunnelVisible)
        {
            return "the portal tunnel to end";
        }

        if (!playerMaterialised)
        {
            return "the player to materialise (hidden in the arrival's bubbles until LoginComplete, then the 0.75 s fade)";
        }

        if (shell is not { IsBuilt: true, ShellPainted: true, PanelHost: not null })
        {
            return "the shell to be built and painted";
        }

        if (shell.Chat?.Spew is { RowCount: > 0 } spew)
        {
            // M5 7: the last "In Portal Space - Please Wait..." row stays 5 s into the world (its media; retail clears nothing at the arrival), peeking out by the vitals; a review frame waits it out.
            return "the spew box's last notice to expire (" + spew.Lines[0] + ")";
        }

        return null;
    }

    /// <summary>
    /// The "slots" checkbox clicked from code (M5 7 D129, the live review frames): the box toggles as a click toggles it and the doll's own handler
    /// (<see cref="ListenToElementMessage"/>'s button-click branch, <c>gmPaperDollUI::ListenToElementMessage</c> 0x004A5FA0) swaps the views by its new state. False when the layout has no checkbox.
    /// </summary>
    public bool ClickSlotsCheckbox()
    {
        if (_checkbox is null)
        {
            return false;
        }

        _checkbox.SetBoolProperty(UiPropertyIds.ButtonHighlighted, !_checkbox.Highlighted);
        ListenToElementMessage(new UiElementMessage(_checkbox, UiMessageIds.ButtonClick, 0, 0));
        return true;
    }

    /// <summary>The "slots" checkbox's effect without a click (a review frame of each view): <paramref name="slots"/> shows the armour slots, else the figure.</summary>
    public void ShowSlotsView(bool slots) => ApplyView(slots);

    /// <summary>Shows the armour slots (and hides the figure and its click mask) or the reverse, and the checkbox to match.</summary>
    private void ApplyView(bool slotsView)
    {
        _slotsView = slotsView;
        for (var i = 0; i < _lists.Length; i++)
        {
            if (SlotTable[i].Armour)
            {
                _lists[i].SetVisible(slotsView);
            }
        }

        _viewport?.SetVisible(!slotsView);
        _clickMask?.SetVisible(!slotsView);
        if (_checkbox is not null && _checkbox.Highlighted != slotsView)
        {
            _checkbox.SetBoolProperty(UiPropertyIds.ButtonHighlighted, slotsView);
        }

        if (!slotsView && !_hasHost && !_figureTodoLogged)
        {
            _figureTodoLogged = true;
            _context.Manager.Services.Log.Warn("retailui", "TODO(m3-paperdoll-figure): the host gave the paperdoll no figure view (CharGenSetup.View3D / ViewHost); the viewport 0x100001D5 shows what is behind the UI (placeholder)");
        }
    }

    /// <summary>
    /// <c>gmPaperDollUI::UpdateAetheria</c> (11.6096 0x004A41C0): each sigil slot shows only when its bit of the player's
    /// <see cref="AetheriaBitfieldProperty"/> is set (1 blue, 2 yellow, 4 red).
    /// </summary>
    private void UpdateAetheria()
    {
        _context.Session.State.Self.Qualities.TryGetInt(AetheriaBitfieldProperty, out var bits);
        for (var i = 0; i < _lists.Length; i++)
        {
            if (SigilBit(SlotTable[i].Mask) != 0)
            {
                _lists[i].SetVisible(SigilShown(SlotTable[i].Mask, bits));
            }
        }
    }

    /// <summary>The <see cref="AetheriaBitfieldProperty"/> bit a sigil slot of <paramref name="mask"/> needs (1 blue, 2 yellow, 4 red), or 0 for a slot that is no sigil slot.</summary>
    private static int SigilBit(uint mask) => mask switch
    {
        0x10000000 => 1,
        0x20000000 => 2,
        0x40000000 => 4,
        _ => 0,
    };

    /// <summary>True when a slot of <paramref name="mask"/> is no sigil slot or its sigil is unlocked in <paramref name="aetheriaBits"/> (<c>UpdateAetheria</c>).</summary>
    private static bool SigilShown(uint mask, int aetheriaBits) => SigilBit(mask) is var bit && (bit == 0 || (aetheriaBits & bit) != 0);

    /// <summary>
    /// True when retail's figure view shows <paramref name="slot"/>: <c>PostInit</c> (0x004A56D0) and the checkbox (<see cref="ApplyView"/>) hide the nine armour slots while the figure shows, and
    /// <c>UpdateAetheria</c> shows a sigil slot only when its bit of <paramref name="aetheriaBits"/> (<see cref="AetheriaBitfieldProperty"/>) is set.
    /// </summary>
    public static bool FigureViewShows(PaperDollSlot slot, int aetheriaBits) => !slot.Armour && SigilShown(slot.Mask, aetheriaBits);

    private void OnQualitiesChanged(in QualitiesChanged change)
    {
        if (change.Change == QualityChange.Description || (change.Change == QualityChange.Int && change.Key == AetheriaBitfieldProperty))
        {
            UpdateAetheria();
        }

        if (change.Change == QualityChange.Description)
        {
            _figureStale = true; // RecvNotice_PlayerDescReceived (11.6096 0x004A4750) runs UpdateForRace: the next step re-reads the heritage's camera and animation
        }
    }

    /// <summary>A right click on a worn item examines it (<c>ClientUISystem::ExamineObject</c>): the examine panel opens and asks the server (M4 3.2 s4c).</summary>
    private void OnSlotExamined(UiItemList list, UiItem cell) => GameExaminePanel.Of(_context)?.Open(cell.ItemId);

    /// <summary>A double click on a worn item takes it off: <c>ItemHolder::UseObject</c> ends in <c>CPlayerSystem::PlaceInBackpack</c> (see the class remarks), which is <see cref="IActionApi.MoveToPack"/> with container 0.</summary>
    private void OnSlotActivated(UiItemList list, UiItem cell)
    {
        var item = cell.ItemId;
        if (item == 0)
        {
            return;
        }

        var session = _context.Session;
        if (!session.State.Self.Inventory.TryGetEquipped(item, out _))
        {
            return; // not worn any more (the redraw is pending)
        }

        session.Actions.MoveToPack(item, 0, 0, ActionSource.Ui);
    }

    private void LogTodos()
    {
        if (_todosLogged)
        {
            return;
        }

        _todosLogged = true;

        // Retail-gap slice S16 closed m3-paperdoll-part-lighting (GamePaperDoll.Selection.cs), m3-paperdoll-sharp (PaperDollFigure.SharpMode) and m3-paperdoll-checkbox-targets (the class remarks:
        // the layout and the member offsets agree on the viewport and the click mask). Nothing is left to log here; the page's other stubs log where they happen.
    }

    private void OnInventoryChanged(in InventoryChanged change)
    {
        _dirty = true;
        if (change.Kind is InventoryChangeKind.Wielded or InventoryChangeKind.Unwielded or InventoryChangeKind.Reset)
        {
            _figureStale = true; // RecvNotice_PlayerObjDescChanged (0x004A46C0) redresses; the server's ObjDescEvent follows a wield, and the same appearance redraws as itself
        }
    }

    private void OnObjectDescChanged(in ObjectDescChanged change)
    {
        if (change.Guid == _context.Session.State.Self.Guid)
        {
            _figureStale = true;
        }
    }

    private void OnObjectCreated(in ObjectCreated created)
    {
        if (_context.Session.State.Self.Inventory.TryGetEquipped(created.Guid, out _))
        {
            _dirty = true;
        }
    }
}
