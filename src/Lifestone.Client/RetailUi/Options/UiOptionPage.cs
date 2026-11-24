using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Options;

/// <summary>
/// An option page (retail's <c>OptionPage</c>, 11.6096 0x004F38C0 to 0x004F3AF0, and <c>PlayerOptionPage</c>, 0x004F3340 to 0x004F37E0; docs/retail-ui.md section 21.8.1): a list of option rows and the buttons
/// Apply (0x100001FC), Reset (0x100001FD) and Defaults (0x100001FE). The Config tab (<see cref="UiConfigPage"/>) is one; S06's Chat tab derives from it too.
/// </summary>
/// <remarks>
/// <para><b>Changes apply at once</b> (each option's <see cref="IUiOption.Apply"/>): Apply only saves them (<see cref="SaveCurrentValues()"/>: every option's saved value = the live one), Reset puts back the
/// saved values of the changed options (<see cref="RestoreSavedValues"/>), Defaults every option's default (<see cref="RestoreDefaultValues"/>) (<c>gmCharacterSettingsUI::ListenToElementMessage</c>
/// 0x0049E620, the folded body every option page uses). Apply and Reset are live while an option is changed, ghosted otherwise (<c>PlayerOptionPage::OnOptionChanged</c> 0x004F3430).</para>
/// <para><b>Visibility</b> (<c>PlayerOptionPage::OnVisibilityChanged</c> 0x004F3340): shown, the page saves the current values (a reload); hidden (the tab left or the options page closed), it restores the
/// saved values, so a change not applied is undone. <c>PlayerOptionPage::SaveCurrentValues</c> (0x004F3370) also calls <c>CPlayerModule::SaveToServer(false)</c> (0x0059B670), which sends the character
/// options only when a change waits; the page's controller does that at each Apply through <see cref="GameOptions.SaveToServer"/> (docs/retail-ui.md section 21.8).</para>
/// <para><b>A confirmed change</b> (<c>OnOptionChangeConfirmed</c> 0x004F34B0) commits the whole page (the call's vtable slot, offset 312, is <see cref="SaveCurrentValues()"/>, the one Apply calls).</para>
/// <para><b>Lifestone's additions</b>: <see cref="Committed"/> after each Apply (the controller saves the file then). <b>A glitch fix</b>: <see cref="Follow"/>, an outside change of a source shown by an
/// option not being edited redraws it at once; retail keeps the stale row until the next reload, which <c>--retail-option-stale-rows</c> restores.</para>
/// </remarks>
public abstract class UiOptionPage : UiElement, IUiOptionPage
{
    /// <summary>The Apply button.</summary>
    public const uint ApplyId = 0x100001FC;

    /// <summary>The Reset button.</summary>
    public const uint ResetId = 0x100001FD;

    /// <summary>The Defaults button.</summary>
    public const uint DefaultsId = 0x100001FE;

    /// <summary>The template of a header row.</summary>
    public const int HeaderTemplate = 0;

    /// <summary>The template of a separator row.</summary>
    public const int SeparatorTemplate = 1;

    /// <summary>The template of a toggle row.</summary>
    public const int ToggleTemplate = 2;

    /// <summary>The template of a slider row without labels.</summary>
    public const int SliderTemplate = 3;

    /// <summary>The template of a menu row.</summary>
    public const int MenuTemplate = 4;

    /// <summary>The template of a toggle with a slider.</summary>
    public const int ToggleSliderTemplate = 5;

    /// <summary>The template of a slider row with labels.</summary>
    public const int LabelledSliderTemplate = 6;

    private readonly List<IUiOption> _options = [];

    /// <summary>A page of <paramref name="init"/>.</summary>
    protected UiOptionPage(in UiElementInit init)
        : base(init)
    {
    }

    /// <summary>The list box's element id.</summary>
    protected abstract uint ListId { get; }

    /// <summary>The page's options, in registration order.</summary>
    public IReadOnlyList<IUiOption> Options => _options;

    /// <summary>The list box (null when the layout lacks it).</summary>
    public UiListBox? List => GetChildRecursive(ListId) as UiListBox;

    /// <summary>True once the rows are built (the visibility rules act only then).</summary>
    public bool IsBuilt { get; protected set; }

    /// <summary>True while an option is changed.</summary>
    public bool Changed => _options.Any(static o => o.Changed);

    /// <summary>The Apply button.</summary>
    public UiButton? ApplyButton => GetChildRecursive(ApplyId) as UiButton;

    /// <summary>The Reset button.</summary>
    public UiButton? ResetButton => GetChildRecursive(ResetId) as UiButton;

    /// <summary>The Defaults button.</summary>
    public UiButton? DefaultsButton => GetChildRecursive(DefaultsId) as UiButton;

    /// <summary>How many times the page was committed (Apply, a confirmed change, the mouse turning defaults).</summary>
    public int Commits { get; private set; }

    /// <summary>Raised after a commit (Lifestone: the controller writes the file).</summary>
    public event Action? Committed;

    /// <summary><c>OptionPage::RegisterOption</c> (0x004F3AF0): adds the option and becomes its change handler.</summary>
    public void RegisterOption(IUiOption option)
    {
        ArgumentNullException.ThrowIfNull(option);
        option.ChangeHandler = this;
        _options.Add(option);
    }

    /// <summary>Apply: <see cref="SaveCurrentValues(bool)"/> as a commit.</summary>
    public void SaveCurrentValues() => SaveCurrentValues(commit: true);

    /// <summary><c>OptionPage::SaveCurrentValues</c> (0x004F38C0): every option's saved value = the live one, then the buttons; <paramref name="commit"/> raises <see cref="Committed"/>.</summary>
    public void SaveCurrentValues(bool commit)
    {
        foreach (var option in _options)
        {
            option.SaveCurrentValue();
        }

        OnOptionChanged(null);
        if (commit)
        {
            Commits++;
            Committed?.Invoke();
        }
    }

    /// <summary><c>OptionPage::RestoreSavedValues</c> (0x004F3960): every changed option back to its saved value.</summary>
    public void RestoreSavedValues()
    {
        foreach (var option in _options)
        {
            if (option.Changed)
            {
                option.RestoreSavedValue();
            }
        }

        OnOptionChanged(null);
    }

    /// <summary><c>OptionPage::RestoreDefaultValues</c> (0x004F3910): every option to its default.</summary>
    public virtual void RestoreDefaultValues()
    {
        foreach (var option in _options)
        {
            option.RestoreDefaultValue();
        }

        OnOptionChanged(null);
    }

    /// <summary>Retail's login reload (<c>CM_Character::SendNotice_ReloadOptions</c>, 0x006A3680): every option shows its live value; saved values untouched.</summary>
    public void ReloadOptions()
    {
        foreach (var option in _options)
        {
            option.ReloadOption();
        }

        OnOptionChanged(null);
    }

    /// <summary>The follow rule (see the remarks): an outside change of <paramref name="name"/>.</summary>
    public void Follow(string name)
    {
        foreach (var option in _options)
        {
            option.Follow(name);
        }

        OnOptionChanged(null);
    }

    /// <inheritdoc/>
    public virtual void OnOptionChanged(IUiOption? option)
    {
        var changed = Changed;
        ApplyButton?.SetState(changed ? UiStateIds.Normal : UiStateIds.Ghosted);
        ResetButton?.SetState(changed ? UiStateIds.Normal : UiStateIds.Ghosted);
    }

    /// <inheritdoc/>
    public virtual void OnOptionChangeConfirmed(IUiOption option, bool confirmed)
    {
        if (confirmed)
        {
            SaveCurrentValues();
        }

        OnOptionChanged(option);
    }

    /// <inheritdoc/>
    protected internal override UiListenResult ListenToElementMessage(in UiElementMessage message)
    {
        if (IsBuilt && message.MessageId == UiMessageIds.ButtonClick)
        {
            switch (message.Element.ElementId)
            {
                case ApplyId:
                    SaveCurrentValues();
                    return UiListenResult.Handled;
                case ResetId:
                    RestoreSavedValues();
                    return UiListenResult.Handled;
                case DefaultsId:
                    RestoreDefaultValues();
                    return UiListenResult.Handled;
            }
        }

        return base.ListenToElementMessage(message);
    }

    /// <inheritdoc/>
    protected override void OnVisibilityChanged(bool shownNow)
    {
        base.OnVisibilityChanged(shownNow);
        if (!IsBuilt)
        {
            return;
        }

        if (shownNow)
        {
            SaveCurrentValues(commit: false);
        }
        else
        {
            RestoreSavedValues();
        }
    }

    /// <summary><c>PlayerOptionPage::AddHeader</c> (0x004F3510): a header row with <paramref name="token"/> of table 0x10000003.</summary>
    protected UiElement? AddHeader(string token)
    {
        var row = List?.AddItemFromTemplateList(HeaderTemplate);
        if (row is UiTextElement text && UiOptionDialogs.TryLabel(Manager, token, out var title))
        {
            text.SetStringInfo(title);
        }
        else if (row is null)
        {
            LogMissing("AddHeader", HeaderTemplate, token);
        }

        return row;
    }

    /// <summary><c>PlayerOptionPage::AddSeperator</c> (0x004F3390).</summary>
    protected UiElement? AddSeparator()
    {
        var row = List?.AddItemFromTemplateList(SeparatorTemplate);
        if (row is null)
        {
            LogMissing("AddSeperator", SeparatorTemplate, "separator");
        }

        return row;
    }

    /// <summary><c>PlayerOptionPage::AddToggleOption</c> (0x004F35F0): a toggle row over <paramref name="source"/>, labelled and with its tooltip.</summary>
    protected UiPreferenceToggle? AddToggleOption(IUiOptionSource<bool> source, bool defaultValue, string labelToken, string tooltipToken)
    {
        var row = List?.AddItemFromTemplateList(ToggleTemplate);
        if (row?.GetChildRecursive(UiOptionCheckboxSlider.ToggleId) is not UiOptionCheckbox box)
        {
            LogMissing("AddToggleOption", ToggleTemplate, source.Name);
            return null;
        }

        var toggle = new UiPreferenceToggle(box, source, defaultValue);
        Label(box, labelToken, tooltipToken);
        RegisterOption(toggle);
        return toggle;
    }

    /// <summary><c>PlayerOptionPage::AddToggleWithSliderOption</c> (0x004F3590): a toggle-with-slider row.</summary>
    protected UiOptionCheckboxSlider? AddToggleWithSliderOption(IUiOptionSource<bool> toggle, bool toggleDefault, IUiOptionSource<float> slider, float lower, float upper, float sliderDefault, string labelToken, string tooltipToken)
    {
        var row = List?.AddItemFromTemplateList(ToggleSliderTemplate) as UiOptionCheckboxSlider;
        if (row is null || !row.Bind(toggle, toggleDefault, slider, lower, upper, sliderDefault))
        {
            LogMissing("AddToggleWithSliderOption", ToggleSliderTemplate, toggle.Name);
            return null;
        }

        Label(row.Toggle!.Box, labelToken, tooltipToken);
        RegisterOption(row);
        return row;
    }

    /// <summary><c>PlayerOptionPage::AddSliderOption</c> (0x004F36D0): a slider row, template 6 with labels or 3 without.</summary>
    protected UiOptionSlider? AddSliderOption(IUiOptionSource<float> source, float lower, float upper, float defaultValue, string labelToken, string tooltipToken, bool withLabels)
    {
        var template = withLabels ? LabelledSliderTemplate : SliderTemplate;
        var row = List?.AddItemFromTemplateList(template);
        if (row?.GetChildRecursive(UiOptionCheckboxSlider.SliderId) is not UiOptionSlider slider)
        {
            LogMissing("AddSliderOption", template, source.Name);
            return null;
        }

        slider.Bind(source, lower, upper, defaultValue);
        if (UiOptionDialogs.TryLabel(Manager, labelToken, out var label))
        {
            slider.SetLabel(label);
        }

        if (UiOptionDialogs.TryLabel(Manager, tooltipToken, out var tip))
        {
            slider.SetTooltip(tip);
        }

        RegisterOption(slider);
        return slider;
    }

    /// <summary><c>PlayerOptionPage::SetSliderLabel</c> (0x004F37E0).</summary>
    protected void SetSliderLabel(UiOptionSlider slider, string minToken, string maxToken)
    {
        ArgumentNullException.ThrowIfNull(slider);
        if (UiOptionDialogs.TryLabel(Manager, minToken, out var min) && UiOptionDialogs.TryLabel(Manager, maxToken, out var max))
        {
            slider.SetSliderLabels(min, max);
        }
    }

    /// <summary><c>PlayerOptionPage::AddMenuOption</c> (0x004F3750): a menu row; its entries are filled by the caller.</summary>
    protected UiOptionMenu? AddMenuOption(IUiOptionSource<uint> source, uint defaultValue, string labelToken, string tooltipToken)
    {
        var row = List?.AddItemFromTemplateList(MenuTemplate);
        if (row?.GetChildRecursive(0x10000224) is not UiOptionMenu menu)
        {
            LogMissing("AddMenuOption", MenuTemplate, source.Name);
            return null;
        }

        menu.Bind(source, defaultValue);
        if (UiOptionDialogs.TryLabel(Manager, labelToken, out var label))
        {
            menu.SetLabel(label);
        }

        if (UiOptionDialogs.TryLabel(Manager, tooltipToken, out var tip))
        {
            menu.SetTooltip(tip);
        }

        RegisterOption(menu);
        return menu;
    }

    private void Label(UiOptionCheckbox box, string labelToken, string tooltipToken)
    {
        if (UiOptionDialogs.TryLabel(Manager, labelToken, out var label))
        {
            box.SetStringInfo(label);
        }

        if (UiOptionDialogs.TryLabel(Manager, tooltipToken, out var tip))
        {
            box.SetTooltip(tip);
        }
    }

    private void LogMissing(string helper, int template, string what) =>
        Manager.LogOnce($"option-page:{ElementId:X8}:{template}", LogSeverity.Error, $"PlayerOptionPage::{helper}: the list 0x{ListId:X8} of page 0x{ElementId:X8} has no usable template {template} (or a child class is not registered); {what} is not listed (TODO(config-page-missing))");
}
