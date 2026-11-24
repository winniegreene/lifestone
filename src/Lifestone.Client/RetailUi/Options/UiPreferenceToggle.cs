using Lifestone.Client.RetailUi.Core;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Options;

/// <summary>
/// A toggle option (<c>UIOption_Checkbox</c> over a bool source; 11.6096 0x00486C60 to 0x00487320; docs/retail-ui.md section 21.8.1): the check box <see cref="UiOptionCheckbox"/> (class 0x10000035) of a
/// template row, whose highlight is the current value. A click (<c>UIOption_Checkbox::ListenToElementMessage</c> 0x00486D60) reads the highlight into the current value and applies it at once; while the
/// option's confirmation is open the click is undone and changes nothing.
/// </summary>
public sealed class UiPreferenceToggle : IUiOption, IUiElementListener
{
    private readonly IUiOptionSource<bool> _source;
    private bool _default;

    /// <summary>The toggle of <paramref name="box"/> over <paramref name="source"/>, its default <paramref name="defaultValue"/>.</summary>
    public UiPreferenceToggle(UiOptionCheckbox box, IUiOptionSource<bool> source, bool defaultValue)
    {
        Box = box ?? throw new ArgumentNullException(nameof(box));
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _default = defaultValue;
        box.RegisterForElementMessages(this);
    }

    /// <summary>The check box.</summary>
    public UiOptionCheckbox Box { get; }

    /// <summary>The source's name.</summary>
    public string Name => _source.Name;

    /// <inheritdoc/>
    public UiElement Element => Box;

    /// <summary>The saved value (<c>m_saved</c>).</summary>
    public bool Saved { get => Box.Saved; private set => Box.Saved = value; }

    /// <summary>The current value (<c>m_current</c>, the box's highlight).</summary>
    public bool Current => Box.Current;

    /// <summary>The default (<c>SetDefaultValue</c>).</summary>
    public bool Default { get => _default; set => _default = value; }

    /// <summary>True while a confirmation of this option is open (the dialog context): clicks only refresh.</summary>
    public bool DialogOpen { get; set; }

    /// <inheritdoc/>
    public bool Changed => Saved != Current;

    /// <inheritdoc/>
    public IUiOptionPage? ChangeHandler { get; set; }

    /// <summary>Fired after a user's click applied (for the checkbox-slider's ghosting).</summary>
    public event Action<UiPreferenceToggle>? Clicked;

    /// <inheritdoc/>
    public void SaveCurrentValue()
    {
        var live = _source.Value;
        Saved = live;
        Box.Current = live;
    }

    /// <inheritdoc/>
    public void RestoreSavedValue()
    {
        Box.Current = Saved;
        Apply(false);
        Refresh();
    }

    /// <inheritdoc/>
    public void RestoreDefaultValue()
    {
        Box.Current = _default;
        Apply(false);
        Refresh();
    }

    /// <summary><c>UIOption_Checkbox::SetCurrentValue</c>: current = <paramref name="value"/>, then <c>Apply(true)</c> (the mouse turning defaults use it).</summary>
    public void SetCurrentValue(bool value)
    {
        Box.Current = value;
        Apply(true);
        Refresh();
    }

    /// <inheritdoc/>
    public bool Apply(bool userRequested)
    {
        var exists = _source.TrySet(Current, userRequested);
        if (userRequested)
        {
            ChangeHandler?.OnOptionChanged(this);
        }

        return exists;
    }

    /// <inheritdoc/>
    public void Refresh() => Box.SetBoolProperty(UiPropertyIds.ButtonHighlighted, Current);

    /// <inheritdoc/>
    public void ReloadOption()
    {
        Box.Current = _source.Value;
        Refresh();
    }

    /// <inheritdoc/>
    public void Follow(string name)
    {
        if (string.Equals(name, Name, StringComparison.OrdinalIgnoreCase) && !Changed && Current != _source.Value)
        {
            SaveCurrentValue();
            Refresh();
        }
    }

    /// <inheritdoc/>
    public UiListenResult ListenToElementMessage(in UiElementMessage message)
    {
        if (message.MessageId != UiMessageIds.ButtonClick || !ReferenceEquals(message.Element, Box))
        {
            return UiListenResult.Default;
        }

        if (!Box.TogglesItself)
        {
            Box.Current = !Box.Current;
        }

        if (DialogOpen)
        {
            Box.Current = !Box.Current; // refused: the click is undone (0x00486D60's dialog-context branch)
            return UiListenResult.Handled;
        }

        Apply(true);
        Clicked?.Invoke(this);
        return UiListenResult.Handled;
    }
}
