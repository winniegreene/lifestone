using System.Globalization;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Options;

/// <summary>The kind of a Config tab row (the list template <c>PlayerOptionPage</c>'s <c>Add*</c> helper uses).</summary>
public enum ConfigRowKind
{
    /// <summary>A section header (<c>AddHeader</c> 0x004F3510, template 0).</summary>
    Header,

    /// <summary>A separator (<c>AddSeperator</c> 0x004F3390, template 1).</summary>
    Separator,

    /// <summary>A toggle (<c>AddToggleOption</c> 0x004F35F0, template 2).</summary>
    Toggle,

    /// <summary>A toggle with a slider (<c>AddToggleWithSliderOption</c> 0x004F3590, template 5).</summary>
    ToggleSlider,

    /// <summary>A slider without its labels (<c>AddSliderOption</c> 0x004F36D0, template 3).</summary>
    Slider,

    /// <summary>A slider with its minimum and maximum labels (<c>AddSliderOption</c>, template 6).</summary>
    SliderLabelled,

    /// <summary>A menu (<c>AddMenuOption</c> 0x004F3750, template 4).</summary>
    Menu,
}

/// <summary>
/// One row of the Config tab (<c>gmConfigUI::InitOptions</c>, 11.6096 0x0049E680; 11.4186 acclient.c:215494-215631).
/// </summary>
/// <param name="Kind">The row's template.</param>
/// <param name="Token">A header's token (table 0x10000003); empty otherwise.</param>
/// <param name="Preference">The preference (the toggle's for a toggle with a slider).</param>
/// <param name="SliderPreference">The slider's preference of a toggle with a slider; empty otherwise.</param>
/// <param name="Default">The Defaults button's value (<c>SetDefaultValue</c>): bool, float or uint; the toggle's for a toggle with a slider.</param>
/// <param name="SliderDefault">The slider's Defaults value of a toggle with a slider.</param>
/// <param name="MinToken">A labelled slider's minimum label token.</param>
/// <param name="MaxToken">A labelled slider's maximum label token.</param>
/// <param name="FromUi">A menu of the UI's enum tokens (true) or of the engine's literal choice strings (false).</param>
/// <param name="Confirm">A menu whose change the player confirms (delayed: <c>SetConfirmChange</c>).</param>
/// <param name="DefaultAt">Where the 11.6096 build pushes <paramref name="Default"/> for <c>SetDefaultValue</c> (an option row's; null for a header or separator).</param>
/// <param name="SliderDefaultAt">Where it pushes <paramref name="SliderDefault"/> (a toggle with a slider's).</param>
public sealed record ConfigRow(
    ConfigRowKind Kind,
    string Token = "",
    string Preference = "",
    string SliderPreference = "",
    object? Default = null,
    float SliderDefault = 0f,
    string MinToken = "",
    string MaxToken = "",
    bool FromUi = true,
    bool Confirm = false,
    ExeValueSite? DefaultAt = null,
    ExeValueSite? SliderDefaultAt = null);

/// <summary>One of the mouse turning defaults (<c>gmConfigUI::SetMouseTurningDefaults</c>, 11.6096 0x0049EB70).</summary>
/// <param name="Preference">The preference.</param>
/// <param name="Value">Its mouse turning value (float or bool).</param>
public sealed record MouseTurningDefault(string Preference, object Value);

/// <summary>
/// The rules of the options page's Config tab (<c>gmConfigUI</c>, class 0x10000028; docs/retail-ui.md section 21.8.1): its rows, its Defaults values, the mouse turning defaults and the high-resolution
/// texture message. Pure.
/// </summary>
public static class ConfigPageRules
{
    /// <summary>
    /// The 27 option rows, 6 headers and 6 separators in <c>gmConfigUI::InitOptions</c>'s order; the defaults are the 11.4186 decompile's <c>SetDefaultValue</c> bit patterns decoded (e.g. 0x3EE66666 =
    /// 0.45). Each row names where the 11.6096 build (0x0049E680) pushes the same value; <c>ConfigDefaultsExeTests</c> reads them from the user's exe and finds every one equal.
    /// </summary>
    public static IReadOnlyList<ConfigRow> Rows { get; } =
    [
        new(ConfigRowKind.Header, "ID_Sound_SoundSection"),
        new(ConfigRowKind.Menu, Preference: "Sound.SoundFeatures", Default: 0u, DefaultAt: B(0x0049E6A0)),
        new(ConfigRowKind.ToggleSlider, Preference: "Sound.SoundDisabled", SliderPreference: "Sound.SoundVolume", Default: true, SliderDefault: 1f, DefaultAt: B(0x0049E6C2), SliderDefaultAt: F(0x0049E6BD)),
        new(ConfigRowKind.ToggleSlider, Preference: "Sound.AmbientSoundDisabled", SliderPreference: "Sound.AmbientSoundVolume", Default: true, SliderDefault: 1f, DefaultAt: B(0x0049E6E4), SliderDefaultAt: F(0x0049E6DF)),
        new(ConfigRowKind.ToggleSlider, Preference: "Sound.InterfaceSoundDisabled", SliderPreference: "Sound.InterfaceSoundVolume", Default: true, SliderDefault: 1f, DefaultAt: B(0x0049E706), SliderDefaultAt: F(0x0049E701)),
        new(ConfigRowKind.Toggle, Preference: "Sound.PlaySoundOnlyWhenActive", Default: true, DefaultAt: B(0x0049E71E)),
        new(ConfigRowKind.Separator),
        new(ConfigRowKind.Header, "ID_Camera_CameraSection"),
        new(ConfigRowKind.SliderLabelled, Preference: "Camera.Stiffness", Default: 0.45f, MinToken: "ID_Graphics_Value_Soft", MaxToken: "ID_Graphics_Value_Hard", DefaultAt: F(0x0049E76E)),
        new(ConfigRowKind.SliderLabelled, Preference: "Camera.AdjustmentSpeed", Default: 40f, MinToken: "ID_Graphics_Value_Slow", MaxToken: "ID_Graphics_Value_Fast", DefaultAt: F(0x0049E7AB)),
        new(ConfigRowKind.SliderLabelled, Preference: "Render.FieldOfView", Default: 90f, MinToken: "ID_Graphics_Value_Narrow", MaxToken: "ID_Graphics_Value_Wide", DefaultAt: F(0x0049E7DE)),
        new(ConfigRowKind.Toggle, Preference: "Camera.AlignToSlope", Default: true, DefaultAt: B(0x0049E7FF)),
        new(ConfigRowKind.Separator),
        new(ConfigRowKind.Header, "ID_Graphics_GraphicsSection"),
        new(ConfigRowKind.Menu, Preference: "Display.Resolution", Default: 0x03200258u, FromUi: false, Confirm: true, DefaultAt: F(0x0049E82F)),
        new(ConfigRowKind.Toggle, Preference: "Display.FullScreen", Default: true, DefaultAt: B(0x0049E853)),
        new(ConfigRowKind.Toggle, Preference: "Display.SyncToRefresh", Default: false, DefaultAt: B(0x0049E86B)),
        new(ConfigRowKind.SliderLabelled, Preference: "Render.ScreenBrightness", Default: 0f, MinToken: "ID_Graphics_Value_Dark", MaxToken: "ID_Graphics_Value_Bright", DefaultAt: B(0x0049E89C)),
        new(ConfigRowKind.Toggle, Preference: "Render.AutomaticDegrades", Default: false, DefaultAt: B(0x0049E8B4)),
        new(ConfigRowKind.SliderLabelled, Preference: "Render.GraphicsPerformance", Default: 0f, MinToken: "ID_Graphics_Value_Speed", MaxToken: "ID_Graphics_Value_Detail", DefaultAt: B(0x0049E8E5)),
        new(ConfigRowKind.SliderLabelled, Preference: "Render.DegradeDistance", Default: 50f, MinToken: "ID_Graphics_Value_Close", MaxToken: "ID_Graphics_Value_Far", DefaultAt: F(0x0049E916)),
        new(ConfigRowKind.Separator),
        new(ConfigRowKind.Header, "ID_Graphics_TextureSection"),
        new(ConfigRowKind.Menu, Preference: "Render.LandscapeTextureDetail", Default: 2u, DefaultAt: B(0x0049E947)),
        new(ConfigRowKind.Menu, Preference: "Render.EnvironmentTextureDetail", Default: 1u, DefaultAt: B(0x0049E961)),
        new(ConfigRowKind.Menu, Preference: "Render.TextureFiltering", Default: 1u, DefaultAt: B(0x0049E97B)),
        new(ConfigRowKind.Menu, Preference: "Render.LandscapeDrawDistance", Default: 8u, DefaultAt: B(0x0049E995)),
        new(ConfigRowKind.Toggle, Preference: "Render.BuildingDetailTextures", Default: true, DefaultAt: B(0x0049E9AD)),
        new(ConfigRowKind.Toggle, Preference: "Render.MultiPassAlpha", Default: false, DefaultAt: B(0x0049E9C5)),
        new(ConfigRowKind.Separator),
        new(ConfigRowKind.Header, "ID_Input_InputSection"),
        new(ConfigRowKind.Slider, Preference: "Input.MouseLookSensitivity", Default: 0.55f, DefaultAt: F(0x0049E9F9)),
        new(ConfigRowKind.Toggle, Preference: "Input.InvertMouseLookYAxis", Default: false, DefaultAt: B(0x0049EA1A)),
        new(ConfigRowKind.Toggle, Preference: UseMouseTurningPreference, Default: false, DefaultAt: B(0x0049EA38)),
        new(ConfigRowKind.Separator),
        new(ConfigRowKind.Header, "ID_UI_UISection"),
        new(ConfigRowKind.Menu, Preference: "UI.ChatFontFace", Default: 2u, DefaultAt: B(0x0049EA66)),
        new(ConfigRowKind.Menu, Preference: "UI.ChatFontSize", Default: 1u, DefaultAt: B(0x0049EA80)),
        new(ConfigRowKind.Separator),
    ];

    /// <summary>Every 11.6096 site of a Defaults value, in row order (the toggle's before its slider's).</summary>
    public static IReadOnlyList<ExeValueSite> DefaultSites { get; } =
        [.. Rows.SelectMany(static r => new[] { r.DefaultAt, r.SliderDefaultAt }).OfType<ExeValueSite>()];

    /// <summary>The number of option rows (27).</summary>
    public static int OptionCount => Rows.Count(static r => r.Kind is not (ConfigRowKind.Header or ConfigRowKind.Separator));

    /// <summary>The preference that makes a mouse look turn the body instead of the camera.</summary>
    public const string UseMouseTurningPreference = "Input.UseMouseTurning";

    /// <summary>The global message the Gameplay tab's Mouse Turning button broadcasts (<c>gmGameplayOptionsUI::ListenToElementMessage</c> 0x0049E390) and the page hears (<c>ListenToGlobalMessage</c> 0x0049EE10).</summary>
    public const uint MouseTurningMessage = 12;

    /// <summary>The chat text type of the mouse turning lines (<c>ClientSystem::AddTextToScroll(text, 7, ...)</c>).</summary>
    public const int MouseTurningTextType = 7;

    /// <summary>The mouse turning defaults (<c>SetMouseTurningDefaults</c>): stiffness 0.95, adjustment 50, sensitivity 0.7, no slope alignment, inverted, mouse turning.</summary>
    public static IReadOnlyList<MouseTurningDefault> MouseTurning { get; } =
    [
        new("Camera.Stiffness", 0.95f),
        new("Camera.AdjustmentSpeed", 50f),
        new("Input.MouseLookSensitivity", 0.7f),
        new("Camera.AlignToSlope", false),
        new("Input.InvertMouseLookYAxis", true),
        new(UseMouseTurningPreference, true),
    ];

    /// <summary>
    /// A mouse turning line from its <paramref name="template"/> (retail's literal, with two <c>%f</c> for a slider row, none for a toggle): the old value and the new one, each <c>%f</c> (six decimals). Retail
    /// passes the stiffness's 0.95 as the new value of all three slider lines (glitch G3); with <paramref name="retailText"/> so does this.
    /// </summary>
    public static string MouseTurningLine(string template, MouseTurningDefault row, object oldValue, bool retailText)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(row);
        if (row.Value is not float value)
        {
            return template;
        }

        var shown = retailText ? (float)MouseTurning[0].Value : value;
        var first = template.IndexOf("%f", StringComparison.Ordinal);
        var second = first < 0 ? -1 : template.IndexOf("%f", first + 2, StringComparison.Ordinal);
        if (second < 0)
        {
            return template;
        }

        var old = Convert.ToDouble(oldValue, CultureInfo.InvariantCulture).ToString("F6", CultureInfo.InvariantCulture);
        var now = ((double)shown).ToString("F6", CultureInfo.InvariantCulture);
        return template[..first] + old + template[(first + 2)..second] + now + template[(second + 2)..];
    }

    /// <summary>
    /// <c>gmConfigUI::RecvNotice_UserPreferenceChanged_Menu</c> (0x0049EE20): a texture detail menu whose saved value (<paramref name="saved"/>, the notice's "old") or applied value is 0 (VeryHigh) asks with
    /// the high-resolution message. It runs on every menu Apply, Reset, Defaults and the hide revert included.
    /// </summary>
    public static bool AsksHighResChange(string preference, uint saved, uint applied) =>
        (string.Equals(preference, "Render.LandscapeTextureDetail", StringComparison.OrdinalIgnoreCase) || string.Equals(preference, "Render.EnvironmentTextureDetail", StringComparison.OrdinalIgnoreCase))
        && (saved == 0 || applied == 0);

    private static ExeValueSite B(uint operand) => new(operand, ExeValueKind.PushImm8);

    private static ExeValueSite F(uint operand) => new(operand, ExeValueKind.PushImm32);
}

/// <summary>The executable's text of the mouse turning lines (retail's literals in <c>gmConfigUI::SetMouseTurningDefaults</c>, 0x0049EB70; neither in the dats nor in ACE, so none is in the repository).</summary>
public interface IMouseTurningText
{
    /// <summary>The template of the line for <paramref name="preference"/>, or null when unknown.</summary>
    string? Template(string preference);
}

/// <summary>
/// The mouse turning lines read at run time from the user's own <c>acclient.exe</c> (<see cref="RetailExeText"/>: the strings <c>gmConfigUI::SetMouseTurningDefaults</c>, 11.6096 0x0049EB70, pushes,
/// one for each row of <see cref="ConfigPageRules.MouseTurning"/>). A read that found nothing gives no template.
/// </summary>
public sealed class ExeMouseTurningText(Func<RetailExeText> read) : IMouseTurningText
{
    /// <inheritdoc/>
    public string? Template(string preference) => AddressOf(preference) is { } address ? read().Line(address) : null;

    /// <summary>The exe address of <paramref name="preference"/>'s line, or null for a preference the function does not set.</summary>
    public static uint? AddressOf(string preference) => preference switch
    {
        "Camera.Stiffness" => RetailExeText.ConfigStiffnessLine,
        "Camera.AdjustmentSpeed" => RetailExeText.ConfigAdjustmentSpeedLine,
        "Input.MouseLookSensitivity" => RetailExeText.ConfigSensitivityLine,
        "Camera.AlignToSlope" => RetailExeText.ConfigAlignToSlopeLine,
        "Input.InvertMouseLookYAxis" => RetailExeText.ConfigInvertLine,
        "Input.UseMouseTurning" => RetailExeText.ConfigMouseTurningLine,
        _ => null,
    };
}
