using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Options;

/// <summary>
/// A check box for one mask of an integer option (<c>UIOption_CheckboxBitfield</c>, class 0x10000043, a <c>UIOption_Checkbox</c>; 11.6096 0x00486830 to 0x00486AC0; docs/retail-ui.md section 21.8.1):
/// current = (the source's value &amp; <see cref="Mask"/>) != 0; <c>Apply</c> (0x00486850) reads the value, sets or clears the mask, and writes it. No end-of-retail layout uses the class; it is registered
/// for completeness.
/// </summary>
public sealed class UiOptionCheckboxBitfield : UiButton, IUiOption
{
    /// <summary>The element class.</summary>
    public const uint RetailClassId = 0x10000043;

    private IUiOptionSource<uint>? _source;

    /// <summary>A box of <paramref name="init"/>.</summary>
    public UiOptionCheckboxBitfield(in UiElementInit init)
        : base(init)
    {
    }

    /// <summary>Registers the class.</summary>
    public static void Register(UiClassRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        registry.Register(RetailClassId, static (in UiElementInit init) => new UiOptionCheckboxBitfield(init));
    }

    /// <summary>The mask this box sets.</summary>
    public uint Mask { get; private set; }

    /// <summary>The saved value.</summary>
    public bool Saved { get; private set; }

    /// <summary>The current value (the highlight).</summary>
    public bool Current => Highlighted;

    /// <summary>The default.</summary>
    public bool Default { get; set; }

    /// <inheritdoc/>
    public UiElement Element => this;

    /// <inheritdoc/>
    public bool Changed => Saved != Current;

    /// <inheritdoc/>
    public IUiOptionPage? ChangeHandler { get; set; }

    /// <summary>Binds the box to <paramref name="mask"/> of <paramref name="source"/>.</summary>
    public void Bind(IUiOptionSource<uint> source, uint mask, bool defaultValue)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        Mask = mask;
        Default = defaultValue;
    }

    /// <inheritdoc/>
    public void SaveCurrentValue()
    {
        Saved = Live;
        SetCurrent(Saved);
    }

    /// <inheritdoc/>
    public void RestoreSavedValue()
    {
        SetCurrent(Saved);
        Apply(false);
        Refresh();
    }

    /// <inheritdoc/>
    public void RestoreDefaultValue()
    {
        SetCurrent(Default);
        Apply(false);
        Refresh();
    }

    /// <inheritdoc/>
    public bool Apply(bool userRequested)
    {
        if (_source is null)
        {
            return false;
        }

        var value = Current ? _source.Value | Mask : _source.Value & ~Mask;
        var exists = _source.TrySet(value, userRequested);
        if (userRequested)
        {
            ChangeHandler?.OnOptionChanged(this);
        }

        return exists;
    }

    /// <inheritdoc/>
    public void Refresh() => SetBoolProperty(UiPropertyIds.ButtonHighlighted, Current);

    /// <inheritdoc/>
    public void ReloadOption()
    {
        SetCurrent(Live);
        Refresh();
    }

    /// <inheritdoc/>
    public void Follow(string name)
    {
        if (_source is not null && string.Equals(name, _source.Name, StringComparison.OrdinalIgnoreCase) && !Changed && Current != Live)
        {
            SaveCurrentValue();
        }
    }

    /// <inheritdoc/>
    protected internal override UiListenResult ListenToElementMessage(in UiElementMessage message)
    {
        if (ReferenceEquals(message.Element, this) && message.MessageId == UiMessageIds.ButtonClick)
        {
            if (!InqProperty(UiPropertyIds.ButtonBooleanButton, out _))
            {
                SetCurrent(!Current);
            }

            Apply(true);
        }

        return base.ListenToElementMessage(message);
    }

    private bool Live => _source is not null && (_source.Value & Mask) != 0;

    private void SetCurrent(bool value)
    {
        if (Highlighted != value)
        {
            SetBoolProperty(UiPropertyIds.ButtonHighlighted, value);
        }
    }
}
