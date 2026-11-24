using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Dat;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Selection;

/// <summary>
/// The stack split (retail-gap S10, docs/retail-ui.md section 21.7): the toolbar selection field's entry box 0x100001A3 and slider 0x100001A4, and the split amount every drag, merge, give and wield reads
/// (<c>GenItemHolder::splitSize</c> and <c>maxSplitSize</c>; <c>ItemHolder::GetObjectSplitSize</c>, 11.6096 0x00587D30). Re-expresses the stack half of <c>gmToolbarUI</c>: <c>PostInit</c> (0x004BF710: both hidden),
/// <c>HandleSelectionChanged</c> (0x004C0010: a stack above one shows "N plural", the box at N and the slider at the right end, the field in state 0x1000000C, and asks no health), <c>ListenToElementMessage</c> (0x004BFB20: the
/// box's focus loss parses and clamps; the slider's position sets 1 + trunc(position x max)), <c>ListenToGlobalMessage</c> (0x004BF170: Escape in the box restores it), <c>RecvNotice_SplitStack</c> (0x004BDF30: the split key
/// focuses the box) and <c>RecvNotice_ItemAttributesChanged</c> (0x004C0580: a new stack size resets the amount to the whole stack).
/// </summary>
/// <remarks>
/// <para>The amount belongs to <see cref="Item"/>, the selected object while it is a stack; any other object moves whole (<see cref="AmountFor"/>). Every UI move selects the dragged item first (<see cref="UiDrag.SelectOnBegin"/>),
/// which resets the amount, so keying it on the split's own item gives retail's result on every reachable path.</para>
/// <para>The box parses as retail's <c>wcstoul(text, 0, 0)</c> without its octal reading (a leading zero reads octal in retail: "010" is 8; <c>--retail-stack-entry-octal</c> restores it) and with its saturation (an overflow is the
/// largest number, so the maximum).</para>
/// </remarks>
public sealed class GameStackSplit : IUiElementListener, IDisposable
{
    /// <summary>The entry box (a Text element; <c>NumberInputFilter</c> 0x00466520: digits only).</summary>
    public const uint EntryBoxId = 0x100001A3;

    /// <summary>The slider (a Scroll bar; position property 0x86, message 10 the position x 1000).</summary>
    public const uint SliderId = 0x100001A4;

    /// <summary>The selection field's state for a stack above one (<c>HandleSelectionChanged</c>).</summary>
    public const uint StackStateId = 0x1000000C;

    /// <summary>The weenie-class enum group (WCLASSID, 12) <c>WClassIDHelper::IsCoinstack</c> resolves the coin stack's class in (<c>DBObj::GetDIDByEnum(did, 0x10000002, 12)</c>, 11.4186 decompile).</summary>
    public const uint CoinEnumGroup = 12;

    /// <summary>The coin stack's enum value in <see cref="CoinEnumGroup"/>.</summary>
    public const uint CoinEnumValue = 0x10000002;

    /// <summary>The item types a vendor's stack is bought one of by default (<c>HandleSelectionChanged</c>: mask 0xDC41CB0 with the item in the open vendor).</summary>
    public const uint VendorDefaultOneTypes = 0xDC41CB0;

    private readonly UiLoginContext _context;
    private readonly UiTextElement? _box;
    private readonly UiScrollbar? _slider;
    private uint _outside;
    private int _outsideShown;
    private bool _coinResolved;
    private uint _coinClass;
    private int _coinShown = -1;
    private bool _disposed;

    /// <summary>Finds the entry box and the slider under the toolbar's selection field and hides them (<c>gmToolbarUI::PostInit</c>).</summary>
    public GameStackSplit(UiLoginContext context, UiElement? toolbar)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
        var field = toolbar?.GetChildRecursive(GameSelection.FieldId);
        _box = field?.GetChildRecursive(EntryBoxId) as UiTextElement;
        _slider = field?.GetChildRecursive(SliderId) as UiScrollbar;
        if (_box is null || _slider is null)
        {
            context.Manager.LogOnce(
                "stack-split:elements",
                LogSeverity.Error,
                $"gmToolbarUI: the stack entry box 0x{EntryBoxId:X8} (a Text element) or the slider 0x{SliderId:X8} (a Scroll bar) is missing under the selection field 0x{GameSelection.FieldId:X8}; every stack moves whole");
        }

        if (_box is not null)
        {
            _box.Filter = TextFilters.Number;
            _box.SetVisible(false);
            _box.RegisterForElementMessages(this);
            _box.EscapeTaken += OnEscape;
        }

        if (_slider is not null)
        {
            _slider.SetVisible(false);
            _slider.RegisterForElementMessages(this);
        }
    }

    /// <summary>The object the amount belongs to: the selection while it is a stack above one, else 0.</summary>
    public uint Item { get; private set; }

    /// <summary>How many of <see cref="Item"/> the next move carries (<c>splitSize</c>; 1 with no stack).</summary>
    public int SplitSize { get; private set; } = 1;

    /// <summary>The whole stack of <see cref="Item"/> (<c>maxSplitSize</c>; 1 with no stack).</summary>
    public int MaxSplitSize { get; private set; } = 1;

    /// <summary>True when a part of the stack moves (<c>splitSize &lt; maxSplitSize</c>).</summary>
    public bool IsSplitting => SplitSize < MaxSplitSize;

    /// <summary>True while the box and the slider show.</summary>
    public bool Shown => _box?.Visible == true;

    /// <summary>The entry box, or null.</summary>
    public UiTextElement? EntryBox => _box;

    /// <summary>The slider, or null.</summary>
    public UiScrollbar? Slider => _slider;

    /// <summary>The split changed: (amount, maximum) (<c>CM_UI::SendNotice_StackSliderChanged</c>, 11.6096 0x0047A550; the vendor window hears it).</summary>
    public event Action<int, int>? Changed;

    /// <summary>The open vendor's guid, 0 for none (the vendor window sets it): a shop stack of <see cref="VendorDefaultOneTypes"/> starts at one.</summary>
    public Func<uint>? OpenVendor { get; set; }

    /// <summary>True for an item in the trade window (the trade window sets it); null: nothing is traded.</summary>
    public Func<uint, bool>? IsTraded { get; set; }

    /// <summary>
    /// The stack a window shows for an object the session's object table does not hold: a vendor's shop row, whose client object retail sizes to the stack the shop shows (<c>VendorSubUI::SetObjectStackSize</c>, 11.6096
    /// 0x004C1110), so the slider's maximum is that stack. Null for any other object; the vendor window sets it (<c>GameVendorPanel.ShopStackOf</c>, GamePanels.S11.cs).
    /// </summary>
    public Func<uint, OutsideStack?>? OutsideStackOf { get; set; }

    /// <summary>
    /// The cheap per-frame form of <see cref="OutsideStackOf"/> for the row the split took: the stack the window shows; 0 when the window's stock no longer has the row; null while the window does not show, which changes
    /// nothing (<c>gmVendorUI::CloseVendor</c>, 11.6096 0x004C3C10, leaves the selection). The vendor window sets it (<c>GameVendorPanel.ShopShownOf</c>, GamePanels.S11.cs).
    /// </summary>
    public Func<uint, int?>? OutsideShownOf { get; set; }

    /// <summary>How many split changes were announced (a test counts them).</summary>
    public int Announced { get; private set; }

    /// <summary><c>ItemHolder::GetObjectSplitSize</c> (11.6096 0x00587D30): the split amount for the split's own stack, else the whole stack (1 for none). Allocation-free: it runs on every pointer move.</summary>
    public int AmountFor(uint item)
    {
        if (item != 0 && item == Item)
        {
            return SplitSize;
        }

        return item != 0 && _context.Session.State.Objects.TryGet(item, out var obj) ? Math.Max(1, obj.StackFields().Stack) : 1;
    }

    /// <summary>
    /// The stack branch of <c>gmToolbarUI::HandleSelectionChanged</c>: resets the split to 1 and hides the box and the slider; for a stack above one sets the amount (the whole stack, or one for a vendor's shop item), shows them and
    /// answers true (the caller puts the field in <see cref="StackStateId"/> and asks no health).
    /// </summary>
    internal bool Select(uint selected, WorldObject? obj)
    {
        Item = 0;
        SplitSize = 1;
        MaxSplitSize = 1;
        _box?.SetVisible(false);
        _slider?.SetVisible(false);
        _coinShown = -1;
        _outside = 0;
        if (selected == 0 || obj is null)
        {
            return false;
        }

        var (stack, _, _) = obj.StackFields();
        _coinShown = IsCoinStack(obj) ? _context.Session.State.Self.Qualities.CoinValue : -1;
        if (stack <= 1)
        {
            return false;
        }

        Item = selected;
        MaxSplitSize = stack;
        var vendor = OpenVendor?.Invoke() ?? 0;
        SplitSize = vendor != 0 && obj.ContainerId == vendor && (obj.ItemType & VendorDefaultOneTypes) != 0 ? 1 : stack;
        _box?.SetText(SplitSize.ToString(CultureInfo.InvariantCulture));
        _slider?.SetFloatProperty(UiPropertyIds.ScrollbarPosition, (float)SplitSize / MaxSplitSize);
        _box?.SetVisible(true);
        _slider?.SetVisible(true);
        Log("selected");
        return true;
    }

    /// <summary>
    /// The stack branch of <c>HandleSelectionChanged</c> for a selected object <see cref="OutsideStackOf"/> answers (the selection display calls it for an object its table does not hold): false when it answers nothing;
    /// otherwise <paramref name="name"/> is the name to show and <paramref name="stack"/> says whether the box and the slider show (a stack above one, at the window's start split).
    /// </summary>
    internal bool SelectOutside(uint selected, out string name, out bool stack)
    {
        name = string.Empty;
        stack = false;
        if (selected == 0 || OutsideStackOf?.Invoke(selected) is not { } outside)
        {
            return false;
        }

        _outside = selected;
        _outsideShown = outside.Shown;
        name = outside.Name;
        if (outside.Shown <= 1)
        {
            return true;
        }

        Item = selected;
        MaxSplitSize = outside.Shown;
        SplitSize = Math.Clamp(outside.Start, 1, outside.Shown);
        _box?.SetText(SplitSize.ToString(CultureInfo.InvariantCulture));
        _slider?.SetFloatProperty(UiPropertyIds.ScrollbarPosition, (float)SplitSize / MaxSplitSize);
        _box?.SetVisible(true);
        _slider?.SetVisible(true);
        stack = true;
        Log("selected (a window's row)");
        return true;
    }

    /// <summary>
    /// True when the window's row the split took (<see cref="SelectOutside"/>) is no longer what the window shows. Its stack changed (retail's <c>SetObjectStackSize</c> raises <c>RecvNotice_ItemAttributesChanged</c>): the
    /// selection display runs the selection again. Or the window's stock no longer has it (<paramref name="gone"/>): the selection is cleared, as <c>VendorItemsUI::RemoveFromShop</c> (0x004C48D0) clears it. One delegate call
    /// a frame, no allocation.
    /// </summary>
    internal bool OutsideStale(uint selected, out bool gone)
    {
        gone = false;
        if (_outside == 0 || _outside != selected || OutsideShownOf?.Invoke(selected) is not { } shown)
        {
            return false;
        }

        if (shown <= 0)
        {
            gone = true;
            _outside = 0;
            return true;
        }

        return shown != _outsideShown;
    }

    /// <summary>
    /// <c>gmToolbarUI::RecvNotice_ItemAttributesChanged</c> (11.6096 0x004C0580): true when the selected object's stack size (1 for none) is no longer the shown maximum: the selection's second half runs again. One lookup a frame.
    /// </summary>
    internal bool NeedsRefresh(uint selected)
    {
        if (selected == 0 || !_context.Session.State.Objects.TryGet(selected, out var obj))
        {
            return false;
        }

        var stack = Math.Max(1, obj.StackFields().Stack);
        return (Item == selected || stack > 1) && stack != MaxSplitSize;
    }

    /// <summary>
    /// True when the shown "(of N)" of a selected coin stack is no longer the player's CoinValue (PropertyInt 20). Retail leaves it stale (only a change of the selected stack's own size runs the selection again); Lifestone rewrites the
    /// name and keeps the split (<see cref="NoteCoinShown"/>), and <c>--retail-stale-coin-total</c> keeps retail's stale total.
    /// </summary>
    internal bool CoinTotalStale() => _coinShown >= 0 && _coinShown != _context.Session.State.Self.Qualities.CoinValue;

    /// <summary>The coin total the name now shows is the player's current one.</summary>
    internal void NoteCoinShown()
    {
        if (_coinShown >= 0)
        {
            _coinShown = _context.Session.State.Self.Qualities.CoinValue;
        }
    }

    /// <summary>
    /// The name the field shows (<c>HandleSelectionChanged</c>): a carried coin stack "%d %s (of %d)" (the stack, the appropriate name and the player's CoinValue, PropertyInt 20), another stack above one "%d %s", else the appropriate name (each through <see cref="RetailObjectName"/>).
    /// </summary>
    internal string NameFor(WorldObject obj)
    {
        ArgumentNullException.ThrowIfNull(obj);
        var (stack, _, _) = obj.StackFields();
        var materials = _context.Manager.Services.MaterialName;
        if (IsCoinStack(obj) && _context.Session.State.Self.Inventory.Find(obj.Guid).Held)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{stack} {RetailObjectName.Appropriate(obj, materials)} (of {_context.Session.State.Self.Qualities.CoinValue})");
        }

        var name = RetailObjectName.Appropriate(obj, materials);
        return stack > 1 ? string.Create(CultureInfo.InvariantCulture, $"{stack} {name}") : name;
    }

    /// <summary><c>gmToolbarUI::RecvNotice_SplitStack</c> (11.6096 0x004BDF30; the split key, action 0x1000002D): for the selected stack the box takes the focus and its text is selected, so the player types the amount.</summary>
    public bool BeginTyping()
    {
        if (Item == 0 || MaxSplitSize <= 1 || _box is null)
        {
            return false;
        }

        _box.TakeFocus();
        _box.SelectAll();
        return true;
    }

    /// <summary>Sets the amount as the box's focus loss does (clamped to 1 to the stack; the slider and <see cref="Changed"/> when it changed). True when it changed.</summary>
    public bool SetAmount(int amount)
    {
        if (Item == 0)
        {
            return false;
        }

        var clamped = Math.Clamp(amount, 1, MaxSplitSize);
        _box?.SetText(clamped.ToString(CultureInfo.InvariantCulture));
        return Apply(clamped, moveSlider: true, compare: true);
    }

    /// <summary>
    /// The box's text as an amount (retail's <c>wcstoul(text, 0, 0)</c>): the leading digits, decimal, an overflow saturating at <see cref="uint.MaxValue"/>, no digit 0; with <paramref name="octal"/> a leading zero reads the rest as octal
    /// up to its first non-octal digit, as base 0 does.
    /// </summary>
    public static uint ParseAmount(string? text, bool octal)
    {
        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }

        var i = 0;
        while (i < text.Length && char.IsWhiteSpace(text[i]))
        {
            i++;
        }

        var radix = octal && i < text.Length && text[i] == '0' ? 8u : 10u;
        ulong value = 0;
        for (; i < text.Length; i++)
        {
            var c = text[i];
            if (!char.IsAsciiDigit(c) || (uint)(c - '0') >= radix)
            {
                break;
            }

            value = value * radix + (uint)(c - '0');
            if (value > uint.MaxValue)
            {
                return uint.MaxValue;
            }
        }

        return (uint)value;
    }

    /// <inheritdoc/>
    public UiListenResult ListenToElementMessage(in UiElementMessage message)
    {
        if (_disposed || Item == 0)
        {
            return UiListenResult.Default;
        }

        if (message.ElementId == EntryBoxId && message.MessageId == UiMessageIds.Focus && _box is not null)
        {
            if (message.Param1 != 0)
            {
                _box.SelectAll();
                return UiListenResult.Default;
            }

            var octal = (_context.Manager.Services.RetailGlitches & UiRetailGlitches.StackEntryOctal) != 0;
            var parsed = ParseAmount(_box.Text, octal);
            var clamped = parsed > (uint)MaxSplitSize ? MaxSplitSize : parsed < 1 ? 1 : (int)parsed;
            if (clamped != parsed)
            {
                _box.SetText(clamped.ToString(CultureInfo.InvariantCulture));
            }

            Apply(clamped, moveSlider: true, compare: true);
            return UiListenResult.Default;
        }

        if (message.ElementId == SliderId && message.MessageId == UiMessageIds.ScrollbarPosition)
        {
            var amount = Math.Clamp(1 + (int)((long)message.Param1 * MaxSplitSize / 1000), 1, MaxSplitSize);
            _box?.SetText(amount.ToString(CultureInfo.InvariantCulture));
            Apply(amount, moveSlider: false, compare: false); // retail announces each slider message without comparing
        }

        return UiListenResult.Default;
    }

    // gmToolbarUI::ListenToGlobalMessage (0x004BF170): Escape while the box has the focus puts the amount back and drops the focus; the focus loss then parses the same number. The text element takes Escape itself (its focus map),
    // so it tells this through UiTextElement.EscapeTaken, before it gives the focus up (property 0xCB).
    private void OnEscape(UiTextElement box)
    {
        if (_disposed || Item == 0)
        {
            return;
        }

        box.SetText(SplitSize.ToString(CultureInfo.InvariantCulture));
        if (!box.LoseFocusOnEscape)
        {
            box.RelinquishFocus();
        }
    }

    private bool Apply(int amount, bool moveSlider, bool compare)
    {
        if (compare && amount == SplitSize)
        {
            return false;
        }

        SplitSize = amount;
        if (moveSlider)
        {
            _slider?.SetFloatProperty(UiPropertyIds.ScrollbarPosition, (float)SplitSize / MaxSplitSize); // a property, not SetScrollbarPosition, which would announce message 10 and come back here
        }

        Announced++;
        Changed?.Invoke(SplitSize, MaxSplitSize);
        Log("changed");
        return true;
    }

    private void Log(string why) =>
        _context.Manager.Services.Log.Info("retailui", string.Create(CultureInfo.InvariantCulture, $"stack split: 0x{Item:X8} {SplitSize} of {MaxSplitSize} ({why})"));

    private bool IsCoinStack(WorldObject obj)
    {
        if (!_coinResolved)
        {
            _coinResolved = true;
            if (_context.Manager.Services.EnumMaps is not { } maps || !maps.TryResolve(new EnumGroup(CoinEnumGroup), CoinEnumValue, out _coinClass))
            {
                _context.Manager.LogOnce("stack-split:coin", LogSeverity.Warning, $"TODO(s10-coin-enum): the coin stack's weenie class (enum 0x{CoinEnumValue:X8} of group {CoinEnumGroup}, WClassIDHelper::IsCoinstack) does not resolve; a pyreal stack shows no '(of N)' total");
                _coinClass = 0;
            }
        }

        return _coinClass != 0 && obj.StackFields().WeenieClass == _coinClass;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _box?.UnregisterForElementMessages(this);
        _slider?.UnregisterForElementMessages(this);
        if (_box is not null)
        {
            _box.EscapeTaken -= OnEscape;
        }
    }
}

/// <summary>A window's stack for an object the object table does not hold (<see cref="GameStackSplit.OutsideStackOf"/>).</summary>
/// <param name="Shown">The stack the window shows (the slider's maximum).</param>
/// <param name="Start">The split the selection starts at.</param>
/// <param name="Name">The name the selection field shows.</param>
public readonly record struct OutsideStack(int Shown, int Start, string Name);
