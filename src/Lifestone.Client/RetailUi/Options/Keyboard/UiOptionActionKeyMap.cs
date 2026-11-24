using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Options.Keyboard;

/// <summary>
/// One row of the keyboard configuration window (class 0x10000034, retail's <c>UIOption_ActionKeyMap</c>; docs/retail-ui.md section 21.8.2): the action's name and up to three key
/// buttons (array property 0x1000002B, <c>UIOption_ActionKeyMap::PostInit</c> 11.6096 0x00487BF0; the end-of-retail layout has no clear button 0x1000002A). It holds the action's saved,
/// current and default keys; a left click on a key button starts a binding and a right click erases that key (<c>ListenToElementMessage</c>), both through its page.
/// </summary>
public sealed class UiOptionActionKeyMap : UiTextElement
{
    /// <summary>The array property listing the key buttons.</summary>
    public const uint KeyButtonsProperty = 0x1000002B;

    /// <summary>The clear button's attribute (absent from the end-of-retail layout).</summary>
    public const uint ClearButtonProperty = 0x1000002A;

    private readonly List<UiButton> _keys = [];

    /// <summary>A row of an element description.</summary>
    public UiOptionActionKeyMap(in UiElementInit init)
        : base(init)
    {
    }

    /// <summary>The input map of the action.</summary>
    public uint ActionMapId { get; private set; }

    /// <summary>The action.</summary>
    public uint ActionId { get; private set; }

    /// <summary>The keys shown (<c>m_listCurrentBindings</c>).</summary>
    public List<RetailQualifiedControl> Current { get; } = [];

    /// <summary>The keys last saved (<c>m_listSavedBindings</c>).</summary>
    public List<RetailQualifiedControl> Saved { get; } = [];

    /// <summary>The default keys (<c>m_listDefaultBindings</c>).</summary>
    public List<RetailQualifiedControl> Defaults { get; } = [];

    /// <summary>The key buttons, in order.</summary>
    public IReadOnlyList<UiButton> KeyButtons => _keys;

    /// <summary>The clear button, or null (the end-of-retail layout has none).</summary>
    public UiButton? ClearButton { get; private set; }

    /// <summary><c>Changed</c>: saved and current differ.</summary>
    public bool Changed => KeyboardConfigRules.Changed(Saved, Current);

    /// <inheritdoc/>
    protected internal override void PostInit()
    {
        base.PostInit();
        _keys.Clear();
        if (InqProperty(KeyButtonsProperty, out var keys) && keys is UiArrayProperty array)
        {
            foreach (var item in array.Items)
            {
                if (item is UiEnumProperty id && GetChildRecursive(id.Value) is UiButton button)
                {
                    _keys.Add(button);
                }
            }
        }

        ClearButton = TryGetEnumProperty(ClearButtonProperty, out var clear) ? GetChildRecursive(clear) as UiButton : null;
    }

    /// <summary>
    /// <c>UIOption_ActionKeyMap::Init</c> (0x00488C10): the row's action, its keys from the live map, its defaults, its name and (when the description is not empty) its tooltip.
    /// </summary>
    internal void Init(RetailAction action, IReadOnlyList<RetailQualifiedControl> live, IReadOnlyList<RetailQualifiedControl> defaults, uint stringTableId)
    {
        ActionMapId = action.InputMapId;
        ActionId = action.ActionId;
        Current.Clear();
        Current.AddRange(live);
        Saved.Clear();
        Saved.AddRange(live);
        Defaults.Clear();
        Defaults.AddRange(defaults);
        SetStringInfo(new UiStringRef(action.NameStringId, stringTableId));
        if (action.DescriptionStringId != 0 && Manager.Services.Strings is { } strings
            && strings.TryGetString(new UiStringRef(action.DescriptionStringId, stringTableId), out var description) && description.Length > 0)
        {
            SetTooltip(new UiStringRef(action.DescriptionStringId, stringTableId));
        }
    }

    /// <summary>The page the row belongs to, or null.</summary>
    public UiKeyboardPage? Page
    {
        get
        {
            for (var up = Parent; up is not null; up = up.Parent)
            {
                if (up is UiKeyboardPage page)
                {
                    return page;
                }
            }

            return null;
        }
    }

    /// <summary>The index of <paramref name="element"/> among the key buttons (or an ancestor of it that is one), or -1.</summary>
    public int KeyIndexOf(UiElement? element)
    {
        for (var up = element; up is not null && !ReferenceEquals(up, this); up = up.Parent)
        {
            if (up is UiButton button && _keys.IndexOf(button) is var index and >= 0)
            {
                return index;
            }
        }

        return -1;
    }

    /// <inheritdoc/>
    protected internal override UiListenResult ListenToElementMessage(in UiElementMessage message)
    {
        if (!ReferenceEquals(message.Element, this) && Page is { } page)
        {
            var index = KeyIndexOf(message.Element);
            if (message.MessageId == UiMessageIds.ButtonClick && index >= 0)
            {
                page.BeginBinding(this, index);
                return UiListenResult.Consumed;
            }

            if (message.MessageId == UiMessageIds.Click && message.Param1 == UiMouseActions.Right && index >= 0)
            {
                page.Erase(this, index);
                return UiListenResult.Consumed;
            }

            if (message.MessageId == UiMessageIds.ButtonClick && ClearButton is not null && ReferenceEquals(message.Element, ClearButton))
            {
                page.ClearAll(this);
                return UiListenResult.Consumed;
            }
        }

        return base.ListenToElementMessage(message);
    }
}
