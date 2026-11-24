using Lifestone.Client.Diagnostics;
using Lifestone.Client.Preferences;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Options;

/// <summary>
/// The options page's Config tab (<c>gmConfigUI</c>, class 0x10000028, page 0x10000213 under the options page 0x1000018D, tab 0x1000020F; 11.6096 0x0049E680 to 0x0049EE20; docs/retail-ui.md section
/// 21.8.1): the client's sound, camera, graphics, texture, input and chat-font preferences as 27 rows under 6 headers (<see cref="ConfigPageRules.Rows"/>), each applied at once.
/// </summary>
/// <remarks>
/// <para><b>Built</b> by <see cref="InitOptionSteps"/> (<c>gmConfigUI::PostInit</c> 0x0049EAC0 and <c>InitOptions</c> 0x0049E680) over the list 0x10000200. The display resolution asks to confirm a change
/// (<see cref="UiOptionMenu.ConfirmChange"/>); a texture detail change from or to VeryHigh shows the high-resolution message (<c>RecvNotice_UserPreferenceChanged_Menu</c> 0x0049EE20).</para>
/// <para><b>The mouse turning defaults</b>: global message 12 (the Gameplay tab's Mouse Turning button) sets six options to their mouse turning values, says each change in the chat (type 7) and commits
/// the page (<c>ListenToGlobalMessage</c> 0x0049EE10, <c>SetMouseTurningDefaults</c> 0x0049EB70). The lines are the executable's literals, which the repository does not hold: the host passes
/// <see cref="MouseTurningText"/>, read from the user's exe (<see cref="ExeMouseTurningText"/>); without a line the value changes, nothing is written, and <c>TODO(s03-mouse-turning-lines)</c> is
/// logged once.</para>
/// </remarks>
public sealed class UiConfigPage : UiOptionPage
{
    /// <summary>The element class.</summary>
    public const uint RetailClassId = 0x10000028;

    /// <summary>The page's element id.</summary>
    public const uint PageId = 0x10000213;

    /// <summary>The page's tab button on the options page.</summary>
    public const uint TabButtonId = 0x1000020F;

    /// <summary>The option list.</summary>
    public const uint OptionListId = 0x10000200;

    private readonly Dictionary<string, IUiOption> _byPreference = new(StringComparer.OrdinalIgnoreCase);
    private UserPreferences? _prefs;

    /// <summary>A page of <paramref name="init"/>.</summary>
    public UiConfigPage(in UiElementInit init)
        : base(init)
    {
    }

    /// <summary>Registers the class (<c>gmConfigUI::Register</c>, 0x0049EB50).</summary>
    public static void Register(UiClassRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        registry.Register(RetailClassId, static (in UiElementInit init) => new UiConfigPage(init));
    }

    /// <inheritdoc/>
    protected override uint ListId => OptionListId;

    /// <summary>The executable's text of the mouse turning lines; null writes none (see the remarks).</summary>
    public IMouseTurningText? MouseTurningText { get; set; }

    /// <summary>Where the mouse turning lines go (the chat; type 7).</summary>
    public IUiNoticeSink? Chat { get; set; }

    /// <summary>Retail's glitch G3 (<c>--retail-mouse-turning-text</c>): every slider line names 0.950000.</summary>
    public bool RetailMouseTurningText { get; set; }

    /// <summary>How many mouse turning lines went to <see cref="Chat"/>.</summary>
    public int MouseTurningLines { get; private set; }

    /// <summary>How many high-resolution messages were shown.</summary>
    public int HighResMessages { get; private set; }

    /// <summary>The option that shows <paramref name="preference"/> (the composite for a toggle with a slider), or null.</summary>
    public IUiOption? OptionOf(string preference) => _byPreference.TryGetValue(preference, out var option) ? option : null;

    /// <summary>The slider of <paramref name="preference"/> (a slider row's, or a toggle-with-slider's), or null.</summary>
    public UiOptionSlider? SliderOf(string preference) => OptionOf(preference) switch
    {
        UiOptionSlider slider => slider,
        UiOptionCheckboxSlider both when string.Equals(both.Slider?.Name, preference, StringComparison.OrdinalIgnoreCase) => both.Slider,
        _ => null,
    };

    /// <summary>The toggle of <paramref name="preference"/>, or null.</summary>
    public UiPreferenceToggle? ToggleOf(string preference) => OptionOf(preference) switch
    {
        UiPreferenceToggle toggle => toggle,
        UiOptionCheckboxSlider both when string.Equals(both.Toggle?.Name, preference, StringComparison.OrdinalIgnoreCase) => both.Toggle,
        _ => null,
    };

    /// <summary>The menu of <paramref name="preference"/>, or null.</summary>
    public UiOptionMenu? MenuOf(string preference) => OptionOf(preference) as UiOptionMenu;

    /// <summary>
    /// <c>gmConfigUI::InitOptions</c>: the rows of <see cref="ConfigPageRules.Rows"/> over <paramref name="prefs"/>, a header's rows a step (retail builds them all at once; the steps let the shell's
    /// staged wiring spread the build over frames). <paramref name="displayModes"/> lists the resolution menu's sizes (the adapter's, <see cref="DisplayModes.FromAdapter"/>; empty: the current size
    /// alone). <paramref name="retailSliderState"/> restores glitch G4. Each step yields the number of options registered so far; the page is built after the last.
    /// </summary>
    public IEnumerable<int> InitOptionSteps(UserPreferences prefs, IReadOnlyList<(int Width, int Height)> displayModes, bool retailSliderState)
    {
        ArgumentNullException.ThrowIfNull(prefs);
        ArgumentNullException.ThrowIfNull(displayModes);
        return InitSteps(prefs, displayModes, retailSliderState);
    }

    private IEnumerable<int> InitSteps(UserPreferences prefs, IReadOnlyList<(int Width, int Height)> displayModes, bool retailSliderState)
    {
        _prefs = prefs;
        if (List is null)
        {
            Manager.LogOnce("config-page:list", LogSeverity.Error, $"gmConfigUI::PostInit: the Config tab lacks its list 0x{OptionListId:X8}; the tab is empty (TODO(config-page-missing))");
            yield break;
        }

        var rows = ConfigPageRules.Rows;
        for (var i = 0; i < rows.Count; i++)
        {
            if (i > 0 && rows[i].Kind == ConfigRowKind.Header)
            {
                yield return Options.Count;
            }

            AddRow(prefs, rows[i], displayModes, retailSliderState);
        }

        Manager.RegisterForGlobalMessage(this, ConfigPageRules.MouseTurningMessage);
        IsBuilt = true;
        OnOptionChanged(null);
        yield return Options.Count;
    }

    /// <summary><c>gmConfigUI::SetMouseTurningDefaults</c> (0x0049EB70): see the remarks. Returns the number of options it changed.</summary>
    public int SetMouseTurningDefaults()
    {
        var changed = 0;
        foreach (var row in ConfigPageRules.MouseTurning)
        {
            object? old = null;
            if (row.Value is float value && SliderOf(row.Preference) is { } slider)
            {
                if (slider.Current != value)
                {
                    old = slider.Current;
                    slider.SetCurrentValue(value);
                }
            }
            else if (row.Value is bool on && ToggleOf(row.Preference) is { } toggle)
            {
                if (toggle.Current != on)
                {
                    old = toggle.Current;
                    toggle.SetCurrentValue(on);
                }
            }

            if (old is null)
            {
                continue;
            }

            changed++;
            if (MouseTurningText?.Template(row.Preference) is { } template)
            {
                if (Chat is { } chat)
                {
                    chat.DisplayStringInfo(ConfigPageRules.MouseTurningTextType, UiStringRef.FromLiteral(ConfigPageRules.MouseTurningLine(template, row, old, RetailMouseTurningText)));
                    MouseTurningLines++;
                }
            }
            else
            {
                Manager.LogOnce("config:mouse-turning-text", LogSeverity.Warning, "TODO(s03-mouse-turning-lines): retail says each mouse turning default it sets in the chat (gmConfigUI::SetMouseTurningDefaults, 11.6096 0x0049EB70); its lines are read from the user's acclient.exe (ExeMouseTurningText), which gave none here, so the values change without a line");
            }
        }

        SaveCurrentValues();
        return changed;
    }

    /// <inheritdoc/>
    protected internal override void ListenToGlobalMessage(uint messageId, int data)
    {
        base.ListenToGlobalMessage(messageId, data);
        if (messageId == ConfigPageRules.MouseTurningMessage && IsBuilt)
        {
            SetMouseTurningDefaults();
        }
    }

    private void AddRow(UserPreferences prefs, ConfigRow row, IReadOnlyList<(int Width, int Height)> modes, bool retailSliderState)
    {
        if (row.Kind == ConfigRowKind.Header)
        {
            AddHeader(row.Token);
            return;
        }

        if (row.Kind == ConfigRowKind.Separator)
        {
            AddSeparator();
            return;
        }

        if (prefs.Def(row.Preference) is not { } def)
        {
            Manager.LogOnce($"config:pref:{row.Preference}", LogSeverity.Error, $"gmConfigUI::InitOptions: no preference {row.Preference}; its row is not listed");
            return;
        }

        IUiOption? option = null;
        switch (row.Kind)
        {
            case ConfigRowKind.Toggle:
                option = AddToggleOption(new PreferenceSource<bool>(prefs, def.Name), (bool)row.Default!, def.LabelToken, def.TooltipToken);
                break;
            case ConfigRowKind.ToggleSlider when prefs.Def(row.SliderPreference) is { } sliderDef:
                var both = AddToggleWithSliderOption(new PreferenceSource<bool>(prefs, def.Name), (bool)row.Default!, new PreferenceSource<float>(prefs, sliderDef.Name), sliderDef.Min, sliderDef.Max, row.SliderDefault, def.LabelToken, def.TooltipToken);
                if (both is not null)
                {
                    both.RetailSliderState = retailSliderState;
                    if (UiOptionDialogs.TryLabel(Manager, sliderDef.TooltipToken, out var tip))
                    {
                        both.Slider?.SetTooltip(tip);
                    }

                    _byPreference[sliderDef.Name] = both;
                }

                option = both;
                break;
            case ConfigRowKind.Slider:
            case ConfigRowKind.SliderLabelled:
                var slider = AddSliderOption(new PreferenceSource<float>(prefs, def.Name), def.Min, def.Max, (float)row.Default!, def.LabelToken, def.TooltipToken, row.Kind == ConfigRowKind.SliderLabelled);
                if (slider is not null && row.Kind == ConfigRowKind.SliderLabelled)
                {
                    SetSliderLabel(slider, row.MinToken, row.MaxToken);
                }

                option = slider;
                break;
            case ConfigRowKind.Menu:
                var menu = AddMenuOption(new PreferenceSource<uint>(prefs, def.Name), (uint)row.Default!, def.LabelToken, def.TooltipToken);
                if (menu is not null)
                {
                    FillMenu(menu, prefs, def, row, modes);
                    menu.MenuChanged += OnMenuChanged;
                }

                option = menu;
                break;
        }

        if (option is not null)
        {
            _byPreference[def.Name] = option;
        }
    }

    private void FillMenu(UiOptionMenu menu, UserPreferences prefs, PreferenceDef def, ConfigRow row, IReadOnlyList<(int Width, int Height)> modes)
    {
        if (def.PackedSize)
        {
            var list = modes.Count > 0 ? modes : [DisplayModes.Unpack(prefs.GetChoice(def.Name))];
            menu.SetLiteralEntries([.. list.Select(DisplayModes.Text)], [.. list.Select(static m => DisplayModes.Pack(m.Width, m.Height))]);
            menu.ConfirmChange = row.Confirm;
            return;
        }

        var values = Enumerable.Range(0, def.ChoiceCount).Select(def.ChoiceValue).ToArray();
        if (row.FromUi && def.MenuTokens.Count > 0)
        {
            var texts = new List<UiStringRef>(def.MenuTokens.Count);
            foreach (var token in def.MenuTokens)
            {
                texts.Add(UiOptionDialogs.TryLabel(Manager, token, out var text) ? text : UiStringRef.FromLiteral(string.Empty));
            }

            menu.SetEntries(texts, values);
        }
        else
        {
            menu.SetLiteralEntries(def.FileChoices, values);
        }
    }

    // gmConfigUI::RecvNotice_UserPreferenceChanged_Menu: a texture detail from or to VeryHigh shows the high-resolution message.
    private void OnMenuChanged(UiOptionMenu menu, uint saved, uint applied)
    {
        if (!ConfigPageRules.AsksHighResChange(menu.Name, saved, applied) || UiOptionDialogs.HighResChange(Manager) is not { } data)
        {
            return;
        }

        HighResMessages++;
        Manager.Dialogs.MakeDialog(data);
    }
}
