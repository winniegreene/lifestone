namespace Lifestone.Client.Preferences;

/// <summary>
/// The client preferences the options page's Config tab shows (docs/retail-ui.md section 21.8.1), with retail's start values, ranges, file strings and UI tokens. Sources (11.6096 addresses; the decompile is
/// 11.4186, <c>acclient.c</c> line numbers where a value is a global initialiser): the ranges and tokens from <c>gmClient::InitUIPreferences</c> (0x004037B0); the start values from the subsystems that
/// register them: <c>SoundManager::InitPrefs</c> (0x00551000; acclient.c:45627-45634), <c>Render::Startup</c> (0x0054F5C0; acclient.c:45516-45612), <c>Device::InitializeDisplayPreferences</c>
/// (0x0043B2D0; acclient.c:44772-44777), <c>CInputManager::CInputManager</c> (0x00432430; acclient.c:111769-111772), <c>CameraManager::CameraManager</c> (0x004571B0) and <c>gmClient::InitPreferences</c>
/// (0x00403170; acclient.c:44348-44349); the choice strings and values acclient.c:41517-41519 and 793115-793160.
/// </summary>
/// <remarks>
/// Lifestone's start values differ from retail's in two places, each named in its row's source: the camera's stiffness and adjustment speed are the 11.6096 constructor's (0.35 and 41, the values
/// <see cref="Camera.ChaseCameraModel"/> already uses; 11.4186's are 0.45 and 40); the display preferences start as the live window (the host sets them, as retail's <c>GetValue</c> reads its live variable).
/// The interface volume, a global the decompile shows without an initialiser, starts at the word the 11.6096 build keeps at <see cref="InterfaceVolumeStartAt"/> (<c>ConfigDefaultsExeTests</c> reads it).
/// </remarks>
public static class PreferenceTable
{
    /// <summary>The string table of the labels, tooltips and menu tokens.</summary>
    public const uint StringTableEnum = 0x10000003;

    /// <summary>The string table of the option dialogs (<c>ID_Option_ConfirmChange</c>, <c>ID_Option_HighResChange</c>).</summary>
    public const uint DialogTableEnum = 0x10000004;

    /// <summary>The key map file the client loads at start (<c>gmClient::InitPreferences</c> 0x00403170 registers <c>m_strKeymapFile</c> under this name, the exe's string; docs/retail-ui.md section 21.8.2).</summary>
    public const string KeymapFile = "Input.KeymapFile";

    /// <summary>Where the 11.6096 build keeps <c>SoundManager::interface_sound_volume</c>'s start value (the <c>mov ecx</c> operand <c>SoundManager::InitPrefs</c>, 0x00551000, registers; 11.4186 0x0081F078).</summary>
    public const uint InterfaceVolumeStartAt = 0x00820088;

    private const string Sound = "SoundManager::InitPrefs 0x00551000, acclient.c:45627-45634; range gmClient::InitUIPreferences 0x004037B0";
    private const string RenderSrc = "Render::Startup 0x0054F5C0, acclient.c:45516-45612; gmClient::InitUIPreferences 0x004037B0";
    private const string Display = "Device::InitializeDisplayPreferences 0x0043B2D0, acclient.c:44772-44777; Lifestone starts from the live window";
    private const string Input = "CInputManager::CInputManager 0x00432430, acclient.c:111769-111772; range gmClient::InitUIPreferences 0x004037B0";
    private const string Camera = "CameraManager::CameraManager 0x004571B0 (11.6096 constants, docs/research/retail-addresses-m2.md); range gmClient::InitUIPreferences 0x004037B0";
    private const string Ui = "gmClient::InitPreferences 0x00403170, acclient.c:44348-44349";

    private static readonly string[] Detail = ["VeryLow", "Low", "Medium", "High", "VeryHigh"];
    private static readonly string[] DetailTokens = ["ID_Graphics_Value_VeryLow", "ID_Graphics_Value_Low", "ID_Graphics_Value_Medium", "ID_Graphics_Value_High", "ID_Graphics_Value_VeryHigh"];
    private static readonly uint[] DetailValues = [4, 3, 2, 1, 0];

    /// <summary>The preferences, in the file's order (sections in first-seen order).</summary>
    public static IReadOnlyList<PreferenceDef> All { get; } =
    [
        new("Sound.SoundFeatures", PreferenceKind.Choice, 0u, Sound + " (s_SoundFeatures, zero-initialised)") { FileChoices = ["Stereo", "Mono"], LabelToken = "ID_Sound_SoundFeatures", MenuTokens = ["ID_Sound_Stereo", "ID_Sound_Mono"] },
        new("Sound.SoundDisabled", PreferenceKind.Bool, true, Sound + " (effect_sounds_enabled: an enabled flag despite the name)") { LabelToken = "ID_Sound_DisableSound" },
        new("Sound.SoundVolume", PreferenceKind.Float, 1f, Sound + " (effect_sound_volume)") { LabelToken = "ID_Sound_EffectVolume" },
        new("Sound.AmbientSoundDisabled", PreferenceKind.Bool, true, Sound + " (ambient_sounds_enabled)") { LabelToken = "ID_Sound_DisableAmbientSound" },
        new("Sound.AmbientSoundVolume", PreferenceKind.Float, 1f, Sound + " (ambient_sound_volume)") { LabelToken = "ID_Sound_AmbientVolume" },
        new("Sound.InterfaceSoundDisabled", PreferenceKind.Bool, true, Sound + " (interface_sounds_enabled)") { LabelToken = "ID_Sound_DisableInterfaceSound" },
        new("Sound.InterfaceSoundVolume", PreferenceKind.Float, 1f, Sound + " (interface_sound_volume, a global read nowhere; its start value is the 11.6096 data word at 0x00820088, the address InitPrefs registers)") { LabelToken = "ID_Sound_InterfaceVolume" },
        new("Sound.PlaySoundOnlyWhenActive", PreferenceKind.Bool, true, Sound + " (s_bPlaySoundOnlyWhenActive)") { LabelToken = "ID_Sound_NoFocusNoSound" },
        new("Camera.Stiffness", PreferenceKind.Float, 0.35f, Camera) { Min = 0.2857143f, Max = 1f, LabelToken = "ID_Camera_Stiffness" },
        new("Camera.AdjustmentSpeed", PreferenceKind.Float, 41f, Camera) { Min = 5f, Max = 80f, LabelToken = "ID_Camera_AdjustmentSpeed" },
        new("Camera.AlignToSlope", PreferenceKind.Bool, true, Camera) { LabelToken = "ID_Camera_AlignToSlope" },
        new("Render.FieldOfView", PreferenceKind.Float, 90f, RenderSrc + " (degrees)") { Min = 10f, Max = 160f, LabelToken = "ID_Graphics_FieldOfView" },
        new("Render.ScreenBrightness", PreferenceKind.Float, 0f, RenderSrc + " (fBrightness)") { Min = -1f, Max = 1f, LabelToken = "ID_Graphics_ScreenBrightness" },
        new("Render.AutomaticDegrades", PreferenceKind.Bool, true, RenderSrc + " (auto_update_deg_mul)") { LabelToken = "ID_Graphics_AdaptiveDegrade" },
        new("Render.GraphicsPerformance", PreferenceKind.Float, 0f, RenderSrc + " (the user degrade bias, zero-initialised)") { Min = -1f, Max = 1f, LabelToken = "ID_Graphics_AdaptiveDegradeBias" },
        new("Render.DegradeDistance", PreferenceKind.Float, 50f, RenderSrc + " (s_rDegradeDistance)") { Min = 0f, Max = 100f, LabelToken = "ID_Graphics_DegradeDistance" },
        new("Render.LandscapeTextureDetail", PreferenceKind.Choice, 2u, RenderSrc + "; Render_LandscapeTextureDetail_Values acclient.c:41517") { FileChoices = Detail, ChoiceValues = DetailValues, LabelToken = "ID_Graphics_LandscapeTextureDetail", MenuTokens = DetailTokens },
        new("Render.EnvironmentTextureDetail", PreferenceKind.Choice, 1u, RenderSrc + "; Render_EnvironmentTextureDetail_Values acclient.c:41518") { FileChoices = Detail, ChoiceValues = DetailValues, LabelToken = "ID_Graphics_EnvironmentTextureDetail", MenuTokens = DetailTokens },
        new("Render.TextureFiltering", PreferenceKind.Choice, 1u, RenderSrc + "; Render_TextureFiltering_Choices acclient.c:793115") { FileChoices = ["Bilinear", "Trilinear", "Sharp", "Anisotropic"], LabelToken = "ID_Graphics_TextureFiltering", MenuTokens = ["ID_Graphics_TextureFiltering_Bilinear", "ID_Graphics_TextureFiltering_Trilinear", "ID_Graphics_TextureFiltering_Sharp", "ID_Graphics_TextureFiltering_Anisotropic"] },
        new("Render.LandscapeDrawDistance", PreferenceKind.Choice, 8u, RenderSrc + " (mid_radius); Render_LandscapeDrawDistance_Values acclient.c:41519") { FileChoices = ["VeryLow", "Low", "Medium", "High", "VeryHigh", "Extreme"], ChoiceValues = [3, 5, 8, 11, 15, 25], LabelToken = "ID_Graphics_LandscapeDrawDistance", MenuTokens = [.. DetailTokens, "ID_Graphics_Value_Extreme"] },
        new("Render.BuildingDetailTextures", PreferenceKind.Bool, true, RenderSrc) { LabelToken = "ID_Graphics_BuildingDetailTextures" },
        new("Render.MultiPassAlpha", PreferenceKind.Bool, false, RenderSrc) { LabelToken = "ID_Graphics_MultiPassAlpha" },
        new("Display.Resolution", PreferenceKind.Choice, (1024u << 16) | 768u, Display + " (m_DisplayPrefs 0x04000300 = 1024x768)") { PackedSize = true, LabelToken = "ID_Rendering_DisplayResolution" },
        new("Display.FullScreen", PreferenceKind.Bool, true, Display) { LabelToken = "ID_Rendering_FullScreen" },
        new("Display.SyncToRefresh", PreferenceKind.Bool, false, Display) { LabelToken = "ID_Rendering_SyncToDisplayRefresh" },
        new("Input.MouseLookSensitivity", PreferenceKind.Float, 0.25f, Input + " (m_MouseLookSensitivity)") { Min = 0.0099999998f, Max = 1f, LabelToken = "ID_Input_MouseLookSensitivity" },
        new("Input.MouseLookSmoothingAmount", PreferenceKind.Float, 0f, Input + " (m_MouseLookSmoothingAmount; no control on the page)"),
        new("Input.InvertMouseLookYAxis", PreferenceKind.Bool, false, Input) { LabelToken = "ID_Input_InvertMouseLookYAxis" },
        new("Input.UseMouseTurning", PreferenceKind.Bool, false, Input) { LabelToken = "ID_Input_UseMouseTurning" },
        new(KeymapFile, PreferenceKind.Text, string.Empty, Ui + " (m_strKeymapFile; empty: gmClient::InitKeymap 0x00402FE0 takes the process's name with .keymap; no control on the page)"),
        new("UI.ChatFontFace", PreferenceKind.Choice, 2u, Ui) { FileChoices = ["Arial", "CourierNew", "PalatinoLinotype", "Tahoma", "TimesNewRoman"], LabelToken = "ID_UI_ChatFontFace", MenuTokens = ["ID_UI_Value_Arial", "ID_UI_Value_CourierNew", "ID_UI_Value_PalatinoLinotype", "ID_UI_Value_Tahoma", "ID_UI_Value_TimesNewRoman"] },
        new("UI.ChatFontSize", PreferenceKind.Choice, 1u, Ui) { FileChoices = ["Tiny", "Small", "Medium", "Large", "XLarge"], LabelToken = "ID_UI_ChatFontSize", MenuTokens = ["ID_UI_Value_Tiny", "ID_UI_Value_Small", "ID_UI_Value_Medium", "ID_UI_Value_Large", "ID_UI_Value_XLarge"] },
    ];

    /// <summary>The preference named <paramref name="name"/> (case-insensitive, as the file's keys are), or null.</summary>
    public static PreferenceDef? Find(string name)
    {
        foreach (var def in All)
        {
            if (string.Equals(def.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return def;
            }
        }

        return null;
    }
}
