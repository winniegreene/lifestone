using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Chat;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Options;

/// <summary>
/// The options page's Chat tab (<c>gmChatOptionsUI</c>, class 0x10000042, page 0x1000050C, list 0x1000050D; 11.6096 <c>PostInit</c> 0x0049F380, <c>InitOptions</c> 0x0049FF20; docs/retail-ui.md
/// section 21.8): an option page (<see cref="UiOptionPage"/>) of the two opacity sliders and, for the main chat and each floating chat, the text filters the window shows. Each change applies to the
/// windows at once; Apply keeps it, Reset and leaving the page undo it (the page's rules).
/// </summary>
public sealed class UiChatOptionsPage : UiOptionPage
{
    /// <summary>The element class.</summary>
    public const uint RetailClassId = 0x10000042;

    /// <summary>The page's element id.</summary>
    public const uint PageId = 0x1000050C;

    /// <summary>The page's tab button on the options page.</summary>
    public const uint TabButtonId = 0x1000050B;

    /// <summary>The option list.</summary>
    public const uint OptionListId = 0x1000050D;

    /// <summary>The default (idle) opacity option.</summary>
    public const uint DefaultOpacityProperty = 0x10000080;

    /// <summary>The active opacity option.</summary>
    public const uint ActiveOpacityProperty = 0x10000081;

    /// <summary>The template of a bitfield option row.</summary>
    public const int BitfieldTemplate = 8;

    private static readonly string[] SectionTokens =
    [
        "ID_ChatOption_MainChatWindow_Section", "ID_ChatOption_FloatyChatWindow1_Section", "ID_ChatOption_FloatyChatWindow2_Section", "ID_ChatOption_FloatyChatWindow3_Section",
        "ID_ChatOption_FloatyChatWindow4_Section",
    ];

    private readonly List<UiOptionCheckboxBitfield64> _filters = [];
    private readonly List<UiElement> _headers = [];

    /// <summary>A page of <paramref name="init"/>.</summary>
    public UiChatOptionsPage(in UiElementInit init)
        : base(init)
    {
    }

    /// <summary>Registers the class (<c>gmChatOptionsUI::Register</c>, 0x0049FF00).</summary>
    public static void Register(UiClassRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        registry.Register(RetailClassId, static (in UiElementInit init) => new UiChatOptionsPage(init));
    }

    /// <inheritdoc/>
    protected override uint ListId => OptionListId;

    /// <summary>The bitfield options, main chat first.</summary>
    public IReadOnlyList<UiOptionCheckboxBitfield64> Filters => _filters;

    /// <summary>The bitfield options' window ids, in order (<see cref="Filters"/>).</summary>
    public IReadOnlyList<uint> FilterWindows { get; private set; } = [];

    /// <summary>The section headers, in order.</summary>
    public IReadOnlyList<UiElement> Headers => _headers;

    /// <summary>The default (idle) opacity slider, or null.</summary>
    public UiOptionSlider? IdleSlider { get; private set; }

    /// <summary>The active opacity slider, or null.</summary>
    public UiOptionSlider? ActiveSlider { get; private set; }

    /// <summary>The opacity sliders' sources (after <see cref="InitOptions"/>).</summary>
    public ChatOpacitySources? Opacities { get; private set; }

    /// <summary>The bitfield option of window <paramref name="windowId"/> (8 the main chat, 2 to 5 the floating chats), or null.</summary>
    public UiOptionCheckboxBitfield64? FilterOf(uint windowId)
    {
        for (var i = 0; i < _filters.Count; i++)
        {
            if (FilterWindows[i] == windowId)
            {
                return _filters[i];
            }
        }

        return null;
    }

    /// <summary>
    /// <c>gmChatOptionsUI::InitOptions</c>: the header <c>ID_ChatOption_GeneralOptions_Section</c>, the idle opacity slider (template 3), the active one with its end labels (template 6), then for the
    /// main chat (window 8) and floating chats 1 to 4 (windows 2 to 5) a separator, a header and the window's bitfield option (template 8, <c>AddCheckboxBitfield64Option</c> 0x0049F020), and a last
    /// separator. Returns the number of options registered.
    /// </summary>
    public int InitOptions(GameChat chat)
    {
        ArgumentNullException.ThrowIfNull(chat);
        if (List is not { } list)
        {
            Manager.LogOnce("chat-options:list", LogSeverity.Error, $"gmChatOptionsUI::PostInit: the Chat tab lacks its list 0x{OptionListId:X8}; the tab is empty (TODO(config-page-missing))");
            return 0;
        }

        list.Flush();
        Add(AddHeader("ID_ChatOption_GeneralOptions_Section"));
        var (idleDefault, idleName, idleTip) = OptionInfo(DefaultOpacityProperty);
        var (activeDefault, activeName, activeTip) = OptionInfo(ActiveOpacityProperty);
        var opacities = Opacities = new ChatOpacitySources(chat, idleDefault, activeDefault);
        IdleSlider = AddOpacitySlider(opacities.Idle, idleDefault, idleName, idleTip, withLabels: false);
        ActiveSlider = AddOpacitySlider(opacities.Active, activeDefault, activeName, activeTip, withLabels: true);
        if (ActiveSlider is not null)
        {
            SetSliderLabel(ActiveSlider, "ID_UI_Value_Transparent", "ID_UI_Value_Opaque");
        }

        var windows = new List<uint>(ChatFilterTable.Windows.Count);
        for (var i = 0; i < ChatFilterTable.Windows.Count; i++)
        {
            AddSeparator();
            Add(AddHeader(SectionTokens[i]));
            var windowId = ChatFilterTable.Windows[i];
            if (AddBitfield(chat, windowId) is { } bitfield)
            {
                _filters.Add(bitfield);
                windows.Add(windowId);
            }
        }

        AddSeparator();
        FilterWindows = windows;
        IsBuilt = true;
        OnOptionChanged(null);
        return Options.Count;
    }

    /// <inheritdoc/>
    /// <remarks><c>gmChatOptionsUI::OnOptionChanged</c> (0x0049F890): a moved slider pulls its linked one, so the active opacity is never below the default one (<see cref="ChatOptionLink"/>); then the
    /// page's buttons.</remarks>
    public override void OnOptionChanged(IUiOption? option)
    {
        if (option is UiOptionSlider moved && IdleSlider is { } idle && ActiveSlider is { } active && (ReferenceEquals(moved, idle) || ReferenceEquals(moved, active)))
        {
            var (newIdle, newActive) = ReferenceEquals(moved, idle) ? ChatOptionLink.DefaultMoved(idle.Current, active.Current) : ChatOptionLink.ActiveMoved(idle.Current, active.Current);
            if (newActive != active.Current)
            {
                active.SetCurrentValue(newActive);
            }

            if (newIdle != idle.Current)
            {
                idle.SetCurrentValue(newIdle);
            }
        }

        base.OnOptionChanged(option);
    }

    private void Add(UiElement? header)
    {
        if (header is not null)
        {
            _headers.Add(header);
        }
    }

    // UIOption_Slider::SetGameplayOptionProperty (0x004853F0): the name and tooltip from the option collections, then the default, taken only when the name was found; else the constructor's 0.0
    // (retail's behaviour, said once).
    private (float Default, UiStringRef? Name, UiStringRef? Tooltip) OptionInfo(uint propertyId)
    {
        var info = Manager.Services.GameplayOptions;
        if (info is not null && info.TryGetNameAndTooltip(propertyId, out var name, out var tooltip))
        {
            var value = info.TryGetDefault(propertyId, out var stored) && stored is UiFloatProperty f ? f.Value : 0f;
            return (value, name, tooltip.TableId != 0 ? tooltip : null);
        }

        Manager.LogOnce(
            $"chat-options:info:{propertyId:X8}",
            LogSeverity.Warning,
            $"TODO(chat-options-option-info): gameplay option 0x{propertyId:X8} has no name in the option collections (enum group 2, value 21){(info is null ? " (none were read)" : string.Empty)}; its slider is unlabelled and defaults to 0.0, as retail's would");
        return (0f, null, null);
    }

    // A slider row bound to an opacity: UIOption_Slider's range 0.0 to 1.0 (its constructor, 0x00485310).
    private UiOptionSlider? AddOpacitySlider(IUiOptionSource<float> source, float defaultValue, UiStringRef? name, UiStringRef? tooltip, bool withLabels)
    {
        var slider = AddSliderOption(source, 0f, 1f, defaultValue, string.Empty, string.Empty, withLabels);
        if (slider is null)
        {
            return null;
        }

        if (name is { } label)
        {
            slider.SetLabel(label);
        }

        if (tooltip is { } tip)
        {
            slider.SetTooltip(tip);
        }

        return slider;
    }

    // gmChatOptionsUI::AddCheckboxBitfield64Option: the window's text types (option 0x1000007F, the window id as user data), its default, the filters (Gameplay first for a floating chat), the rows.
    private UiOptionCheckboxBitfield64? AddBitfield(GameChat chat, uint windowId)
    {
        if (List?.AddItemFromTemplateList(BitfieldTemplate) is not UiOptionCheckboxBitfield64 bitfield)
        {
            Manager.LogOnce("chat-options:bitfield", LogSeverity.Error, $"gmChatOptionsUI: the bitfield option (template {BitfieldTemplate}) is not of class 0x{UiOptionCheckboxBitfield64.RetailClassId:X8}; the chat filters are not listed (TODO(config-page-missing))");
            return null;
        }

        bitfield.Bind(new ChatWindowMaskSource(chat, windowId), ChatTextTypes.DefaultMask(windowId));
        foreach (var child in ChatFilterTable.ForWindow(windowId))
        {
            bitfield.AddChild(child.Mask, child.LabelToken, child.TooltipToken);
        }

        bitfield.CreateChildren();
        RegisterOption(bitfield);
        return bitfield;
    }
}
