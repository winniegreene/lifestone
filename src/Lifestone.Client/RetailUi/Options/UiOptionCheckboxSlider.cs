using Lifestone.Client.RetailUi.Core;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Options;

/// <summary>
/// A toggle with a slider (<c>UIOption_CheckboxSlider</c>, class 0x10000036, <c>Register</c> 11.6096 0x00484DF0; 0x004849D0 to 0x00484DF0; docs/retail-ui.md section 21.8.1): one option made of its toggle
/// <c>0x10000219</c> and its slider <c>0x1000021C</c> (<c>PostInit</c> 0x00484D20). Every call goes to both (<see cref="Changed"/> is either). A click on the toggle (<c>ListenToElementMessage</c> 0x00484BD0) sets
/// the slider to Normal (1) when the toggle is on, else Ghosted (13). Retail's <c>Refresh</c> (0x004849D0) does not, so after opening the page, Reset or Defaults a disabled sound shows a live slider
/// (glitch G4); Lifestone's refresh sets the state too, unless <see cref="RetailSliderState"/> (<c>--retail-option-slider-state</c>).
/// </summary>
public sealed class UiOptionCheckboxSlider : UiElement, IUiOption
{
    /// <summary>The element class.</summary>
    public const uint RetailClassId = 0x10000036;

    /// <summary>The toggle child.</summary>
    public const uint ToggleId = 0x10000219;

    /// <summary>The slider child.</summary>
    public const uint SliderId = 0x1000021C;

    private IUiOptionPage? _handler;

    /// <summary>A checkbox-slider of <paramref name="init"/>.</summary>
    public UiOptionCheckboxSlider(in UiElementInit init)
        : base(init)
    {
    }

    /// <summary>Registers the class.</summary>
    public static void Register(UiClassRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        registry.Register(RetailClassId, static (in UiElementInit init) => new UiOptionCheckboxSlider(init));
    }

    /// <summary>The toggle (null before <see cref="Bind"/>).</summary>
    public UiPreferenceToggle? Toggle { get; private set; }

    /// <summary>The slider (null when the row has none).</summary>
    public UiOptionSlider? Slider => GetChildRecursive(SliderId) as UiOptionSlider;

    /// <summary>Retail's glitch G4: the refresh leaves the slider's state alone.</summary>
    public bool RetailSliderState { get; set; }

    /// <inheritdoc/>
    public UiElement Element => this;

    /// <inheritdoc/>
    public bool Changed => (Toggle?.Changed ?? false) || (Slider?.Changed ?? false);

    /// <inheritdoc/>
    public IUiOptionPage? ChangeHandler
    {
        get => _handler;
        set
        {
            _handler = value;
            if (Toggle is not null)
            {
                Toggle.ChangeHandler = value;
            }

            if (Slider is { } slider)
            {
                slider.ChangeHandler = value;
            }
        }
    }

    /// <summary>Binds the toggle and the slider; false (nothing bound) when the row lacks either child.</summary>
    public bool Bind(IUiOptionSource<bool> toggle, bool toggleDefault, IUiOptionSource<float> slider, float lower, float upper, float sliderDefault)
    {
        if (GetChildRecursive(ToggleId) is not UiOptionCheckbox box || Slider is not { } bar)
        {
            return false;
        }

        Toggle = new UiPreferenceToggle(box, toggle, toggleDefault);
        Toggle.Clicked += _ => UpdateSliderState();
        bar.Bind(slider, lower, upper, sliderDefault);
        ChangeHandler = _handler;
        return true;
    }

    /// <inheritdoc/>
    public void SaveCurrentValue()
    {
        Toggle?.SaveCurrentValue();
        Slider?.SaveCurrentValue();
    }

    /// <inheritdoc/>
    public void RestoreSavedValue()
    {
        Toggle?.RestoreSavedValue();
        Slider?.RestoreSavedValue();
        Refresh();
    }

    /// <inheritdoc/>
    public void RestoreDefaultValue()
    {
        Toggle?.RestoreDefaultValue();
        Slider?.RestoreDefaultValue();
        Refresh();
    }

    /// <inheritdoc/>
    public bool Apply(bool userRequested)
    {
        var toggle = Toggle?.Apply(userRequested) ?? false;
        var slider = Slider?.Apply(userRequested) ?? false;
        return toggle && slider;
    }

    /// <inheritdoc/>
    public void Refresh()
    {
        Toggle?.Refresh();
        Slider?.Refresh();
        if (!RetailSliderState)
        {
            UpdateSliderState();
        }
    }

    /// <inheritdoc/>
    public void ReloadOption()
    {
        Toggle?.ReloadOption();
        Slider?.ReloadOption();
        Refresh();
    }

    /// <inheritdoc/>
    public void Follow(string name)
    {
        Toggle?.Follow(name);
        Slider?.Follow(name);
        if (!RetailSliderState)
        {
            UpdateSliderState();
        }
    }

    /// <summary>The slider follows the toggle: Normal when it is on, Ghosted when off.</summary>
    public void UpdateSliderState()
    {
        if (Toggle is { } toggle && Slider is { } slider)
        {
            slider.SetState(toggle.Current ? UiStateIds.Normal : UiStateIds.Ghosted);
        }
    }
}
