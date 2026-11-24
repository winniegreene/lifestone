using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Options;

/// <summary>
/// A list of check boxes over the masks of one 64-bit option (<c>UIOption_CheckboxBitfield64</c>, class 0x10000044, a list box; 11.6096 0x00485A60 to 0x00486660; docs/retail-ui.md section 21.8.1): the
/// Chat tab's (S06's) "what this window shows". <see cref="AddChild"/> (0x00486660) names a mask with its label and tooltip (table 0x10000006); <see cref="CreateChildren"/> (0x004861B0) adds one row of the
/// list's template 0 per child, whose button <c>0x10000219</c> gets integer attribute 0x10000084 = the child's index, the label and the tooltip, sizes the list to its rows, then refreshes. A child's box
/// is highlighted when any of its bits is set (<c>Refresh</c> 0x00485D80), and its check (the button's first child) then shows in state 6 the list's image 0x10000082 when all of the bits are set,
/// 0x10000083 when only some are (<see cref="UiElement.SetMediaImageForState"/>); a click (0x00485EA0) sets or clears its mask in the current value and applies it at once.
/// A glitch fix: the click redraws the check's image; retail's click never refreshes, so a partly set filter cleared and checked again keeps the partial image, which
/// <c>--retail-option-bitfield-check</c> restores (<see cref="UiRetailGlitches.OptionBitfieldStaleCheck"/>).
/// </summary>
public sealed class UiOptionCheckboxBitfield64 : UiListBox, IUiOption, IUiElementListener
{
    /// <summary>The element class.</summary>
    public const uint RetailClassId = 0x10000044;

    /// <summary>The row's button.</summary>
    public const uint ChildButtonId = 0x10000219;

    /// <summary>The child-index attribute of a row's button.</summary>
    public const uint ChildIndexProperty = 0x10000084;

    /// <summary>The string table of the children's labels.</summary>
    public const uint ChildTableEnum = 0x10000006;

    /// <summary>The list's image for a child whose bits are all set.</summary>
    public const uint AllSetImageProperty = 0x10000082;

    /// <summary>The list's image for a child whose bits are only partly set.</summary>
    public const uint SomeSetImageProperty = 0x10000083;

    private readonly List<(ulong Mask, string Label, string Tooltip)> _children = [];
    private readonly List<UiButton> _buttons = [];
    private IUiOptionSource<ulong>? _source;

    /// <summary>A list of <paramref name="init"/>.</summary>
    public UiOptionCheckboxBitfield64(in UiElementInit init)
        : base(init)
    {
    }

    /// <summary>Registers the class.</summary>
    public static void Register(UiClassRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        registry.Register(RetailClassId, static (in UiElementInit init) => new UiOptionCheckboxBitfield64(init));
    }

    /// <summary>The saved value.</summary>
    public ulong Saved { get; private set; }

    /// <summary>The current value.</summary>
    public ulong Current { get; private set; }

    /// <summary>The default.</summary>
    public ulong Default { get; set; }

    /// <summary>The children's buttons, in child order (after <see cref="CreateChildren"/>).</summary>
    public IReadOnlyList<UiButton> ChildButtons => _buttons;

    /// <summary>The masks, in child order.</summary>
    public IReadOnlyList<ulong> Masks => [.. _children.Select(static c => c.Mask)];

    /// <inheritdoc/>
    public UiElement Element => this;

    /// <inheritdoc/>
    public bool Changed => Saved != Current;

    /// <inheritdoc/>
    public IUiOptionPage? ChangeHandler { get; set; }

    /// <summary>Binds the list to <paramref name="source"/>.</summary>
    public void Bind(IUiOptionSource<ulong> source, ulong defaultValue)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        Default = defaultValue;
    }

    /// <summary><c>UIOption_CheckboxBitfield64::AddChild</c>: a child box for <paramref name="mask"/>.</summary>
    public void AddChild(ulong mask, string labelToken, string tooltipToken) => _children.Add((mask, labelToken, tooltipToken));

    /// <summary><c>UIOption_CheckboxBitfield64::CreateChildren</c>: see the class.</summary>
    public void CreateChildren()
    {
        var strings = Manager.Services.Strings;
        for (var i = 0; i < _children.Count; i++)
        {
            var row = AddItemFromTemplateList(0);
            if (row?.GetChildRecursive(ChildButtonId) is not UiButton button)
            {
                Manager.LogOnce($"bitfield64:{ElementId:X8}:row", LogSeverity.Error, $"UIOption_CheckboxBitfield64::CreateChildren: the list 0x{ElementId:X8}'s template 0 has no button 0x{ChildButtonId:X8}; child {i} is not listed");
                continue;
            }

            button.SetIntegerProperty(ChildIndexProperty, i);
            if (strings is not null && strings.TryReference(ChildTableEnum, _children[i].Label, out var label))
            {
                button.SetStringInfo(label);
            }

            if (strings is not null && strings.TryReference(ChildTableEnum, _children[i].Tooltip, out var tip))
            {
                button.SetTooltip(tip);
            }

            button.RegisterForElementMessages(this);
            _buttons.Add(button);
        }

        var paper = 0;
        foreach (var item in Items)
        {
            paper += item.Box.Height;
        }

        if (paper > 0)
        {
            ResizeTo(Box.Width, paper); // UIElement_ListBox::CalculatePaperSize: the option is as tall as its rows
        }

        Refresh();
    }

    /// <inheritdoc/>
    public void SaveCurrentValue()
    {
        Saved = _source?.Value ?? Current;
        Current = Saved;
    }

    /// <inheritdoc/>
    public void RestoreSavedValue()
    {
        Current = Saved;
        Apply(false);
        Refresh();
    }

    /// <inheritdoc/>
    public void RestoreDefaultValue()
    {
        Current = Default;
        Apply(false);
        Refresh();
    }

    /// <inheritdoc/>
    public bool Apply(bool userRequested)
    {
        var exists = _source?.TrySet(Current, userRequested) ?? false;
        if (userRequested)
        {
            ChangeHandler?.OnOptionChanged(this);
        }

        return exists;
    }

    /// <inheritdoc/>
    public void Refresh() => Refresh(images: true);

    private void Refresh(bool images)
    {
        for (var i = 0; i < _buttons.Count && i < _children.Count; i++)
        {
            var mask = _children[i].Mask;
            var on = (Current & mask) != 0;
            _buttons[i].SetBoolProperty(UiPropertyIds.ButtonHighlighted, on);
            if (images && on && _buttons[i].Children.Count > 0 && TryGetDataIdProperty((Current & mask) == mask ? AllSetImageProperty : SomeSetImageProperty, out var image))
            {
                _buttons[i].Children[0].SetMediaImageForState(image, UiDrawMode.Normal, UiStateIds.Highlight);
            }
        }
    }

    /// <summary>The state-6 image the child's check shows now (its first child's), for a test and the review frames.</summary>
    public IReadOnlyList<UiMedia> CheckMedia(int child) =>
        child >= 0 && child < _buttons.Count && _buttons[child].Children.Count > 0 ? _buttons[child].Children[0].MediaForState(UiStateIds.Highlight) : [];

    /// <inheritdoc/>
    public void ReloadOption()
    {
        Current = _source?.Value ?? Current;
        Refresh();
    }

    /// <inheritdoc/>
    public void Follow(string name)
    {
        if (_source is not null && string.Equals(name, _source.Name, StringComparison.OrdinalIgnoreCase) && !Changed && Current != _source.Value)
        {
            SaveCurrentValue();
            Refresh();
        }
    }

    /// <inheritdoc/>
    UiListenResult IUiElementListener.ListenToElementMessage(in UiElementMessage message)
    {
        if (message.MessageId != UiMessageIds.ButtonClick || message.Element is not UiButton button || !button.TryGetIntegerProperty(ChildIndexProperty, out var index) || index < 0 || index >= _children.Count)
        {
            return UiListenResult.Default;
        }

        var mask = _children[index].Mask;
        Current = (Current & mask) != 0 ? Current & ~mask : Current | mask;
        Apply(true);
        Refresh(images: (Manager.Services.RetailGlitches & UiRetailGlitches.OptionBitfieldStaleCheck) == 0); // retail: only the button's own flip
        return UiListenResult.Handled;
    }
}
