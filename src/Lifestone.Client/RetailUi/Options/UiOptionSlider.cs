using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Options;

/// <summary>
/// A slider option (<c>UIOption_Slider</c>, class 0x10000037, <c>Register</c> 11.6096 0x004855E0; 0x00484E10 to 0x004859E0; docs/retail-ui.md section 21.8.1): a horizontal scroll bar whose position
/// (property 0x86, 0 to 1) shows a float between <see cref="Lower"/> and <see cref="Upper"/> (default 0..1). Its own position message (10, <c>UIOption_Slider::ListenToElementMessage</c> 0x00484F10) sets
/// current = lower + (upper - lower) x position and applies it at once; <see cref="Refresh"/> sets the position without the message (retail sets the attribute; a broadcast would apply again). A ghosted
/// slider (state 13, the checkbox-slider's disabled sound) takes no drag.
/// </summary>
public sealed class UiOptionSlider : UiScrollbar, IUiOption
{
    /// <summary>The element class.</summary>
    public const uint RetailClassId = 0x10000037;

    /// <summary>The row's label element (template rows 3, 5 and 6).</summary>
    public const uint LabelId = 0x1000021B;

    /// <summary>The row's minimum label (template 6).</summary>
    public const uint MinLabelId = 0x1000021E;

    /// <summary>The row's maximum label (template 6).</summary>
    public const uint MaxLabelId = 0x1000021F;

    private IUiOptionSource<float>? _source;
    private bool _refreshing;

    /// <summary>A slider of <paramref name="init"/>.</summary>
    public UiOptionSlider(in UiElementInit init)
        : base(init)
    {
    }

    /// <summary>Registers the class (<c>UIOption_Slider::Register</c>).</summary>
    public static void Register(UiClassRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        registry.Register(RetailClassId, static (in UiElementInit init) => new UiOptionSlider(init));
    }

    /// <summary>The range's lower end (<c>m_lower</c>).</summary>
    public float Lower { get; set; }

    /// <summary>The range's upper end (<c>m_upper</c>).</summary>
    public float Upper { get; set; } = 1f;

    /// <summary>The saved value.</summary>
    public float Saved { get; private set; }

    /// <summary>The current value.</summary>
    public float Current { get; private set; }

    /// <summary>The default.</summary>
    public float Default { get; set; }

    /// <summary>The source's name (empty before <see cref="Bind"/>).</summary>
    public string Name => _source?.Name ?? string.Empty;

    /// <inheritdoc/>
    public UiElement Element => this;

    /// <inheritdoc/>
    public bool Changed => Saved != Current;

    /// <inheritdoc/>
    public IUiOptionPage? ChangeHandler { get; set; }

    /// <summary>True while the slider is ghosted (its toggle is off).</summary>
    public bool IsGhostedSlider => State == UiStateIds.Ghosted || Ghosted;

    /// <summary>Binds the slider to <paramref name="source"/> in [<paramref name="lower"/>, <paramref name="upper"/>] with <paramref name="defaultValue"/>.</summary>
    public void Bind(IUiOptionSource<float> source, float lower, float upper, float defaultValue)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        Lower = lower;
        Upper = upper;
        Default = defaultValue;
    }

    /// <summary><c>UIOption_Slider::SetLabel</c> (0x004851C0): the row's label element shows <paramref name="text"/>.</summary>
    public void SetLabel(in UiStringRef text)
    {
        if (Parent?.GetChildRecursive(LabelId) is UiTextElement label)
        {
            label.SetStringInfo(text);
        }
    }

    /// <summary><c>PlayerOptionPage::SetSliderLabel</c> (0x004F37E0): the minimum and maximum labels under the slider.</summary>
    public void SetSliderLabels(in UiStringRef min, in UiStringRef max)
    {
        if (Parent?.GetChildRecursive(MinLabelId) is UiTextElement left)
        {
            left.SetStringInfo(min);
        }

        if (Parent?.GetChildRecursive(MaxLabelId) is UiTextElement right)
        {
            right.SetStringInfo(max);
        }
    }

    /// <inheritdoc/>
    public void SaveCurrentValue()
    {
        var live = _source?.Value ?? Current;
        Saved = live;
        Current = live;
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

    /// <summary><c>UIOption_Slider::SetCurrentValue</c> (0x00484F90): current = <paramref name="value"/>, <see cref="Refresh"/>, <c>Apply(false)</c>.</summary>
    public void SetCurrentValue(float value)
    {
        Current = value;
        Refresh();
        Apply(false);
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
    /// <remarks><c>UIOption_Slider::Refresh</c> (0x00484E10): the value clamped to the range, its share of the range as the position.</remarks>
    public void Refresh()
    {
        var span = Upper - Lower;
        var value = Math.Clamp(Current, Math.Min(Lower, Upper), Math.Max(Lower, Upper));
        var position = span == 0f ? 0f : (value - Lower) / span;
        _refreshing = true;
        try
        {
            SetFloatProperty(UiPropertyIds.ScrollbarPosition, Math.Clamp(position, 0f, 1f));
        }
        finally
        {
            _refreshing = false;
        }
    }

    /// <inheritdoc/>
    public void ReloadOption()
    {
        Current = _source?.Value ?? Current;
        Refresh();
    }

    /// <inheritdoc/>
    public void Follow(string name)
    {
        if (_source is not null && string.Equals(name, Name, StringComparison.OrdinalIgnoreCase) && !Changed && Current != _source.Value)
        {
            SaveCurrentValue();
            Refresh();
        }
    }

    /// <summary>The value a position gives (<c>lower + (upper - lower) x position</c>).</summary>
    public float ValueAt(float position) => Lower + ((Upper - Lower) * position);

    /// <inheritdoc/>
    protected internal override UiListenResult ListenToElementMessage(in UiElementMessage message)
    {
        if (IsGhostedSlider && message.MessageId is UiMessageIds.MouseDown or UiMessageIds.MouseMove && (ReferenceEquals(message.Element, this) || ReferenceEquals(message.Element, Widget)))
        {
            return UiListenResult.Consumed; // a ghosted slider takes no drag
        }

        if (ReferenceEquals(message.Element, this) && message.MessageId == UiMessageIds.ScrollbarPosition && !_refreshing)
        {
            if (IsGhostedSlider)
            {
                Refresh();
                return UiListenResult.Consumed;
            }

            Current = ValueAt(Position);
            Apply(true);
        }

        return base.ListenToElementMessage(message);
    }
}
