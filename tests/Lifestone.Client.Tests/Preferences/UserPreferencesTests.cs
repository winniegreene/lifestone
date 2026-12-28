using Lifestone.Client.Audio;
using Lifestone.Client.Camera;
using Lifestone.Client.Preferences;
using Lifestone.Client.RetailUi.Core;

namespace Lifestone.Client.Tests.Preferences;

/// <summary>The client preferences' table, file and model (docs/retail-ui.md section 21.8.1).</summary>
public sealed class PreferenceTableTests
{
    [Fact]
    public void The_table_has_the_config_tab_s_30_preferences_the_smoothing_and_the_keymap_file_with_retail_s_values()
    {
        Assert.Equal(32, PreferenceTable.All.Count);
        Assert.Equal((PreferenceKind.Text, ""), (PreferenceTable.Find(PreferenceTable.KeymapFile)!.Kind, PreferenceTable.Find(PreferenceTable.KeymapFile)!.Start)); // empty: the exe's name with .keymap
        Assert.Equal(30, PreferenceTable.All.Count(static d => d.LabelToken.Length != 0));
        Assert.All(PreferenceTable.All.Where(static d => d.LabelToken.Length != 0), static d => Assert.Equal(d.LabelToken + "_Help", d.TooltipToken));
        Assert.Equal(["Sound", "Camera", "Render", "Display", "Input", "UI"], PreferenceTable.All.Select(static d => d.Section).Distinct());

        var draw = PreferenceTable.Find("Render.LandscapeDrawDistance")!;
        Assert.Equal([3u, 5u, 8u, 11u, 15u, 25u], draw.ChoiceValues); // Render_LandscapeDrawDistance_Values, acclient.c:41519
        Assert.Equal(8u, draw.Start); // mid_radius 8: Medium
        Assert.Equal("Medium", draw.FileChoices[draw.IndexOfValue(8)]);
        Assert.Equal([4u, 3u, 2u, 1u, 0u], PreferenceTable.Find("Render.LandscapeTextureDetail")!.ChoiceValues); // acclient.c:41517
        Assert.Equal((0.2857143f, 1f), (PreferenceTable.Find("Camera.Stiffness")!.Min, PreferenceTable.Find("Camera.Stiffness")!.Max));
        Assert.Equal((5f, 80f), (PreferenceTable.Find("Camera.AdjustmentSpeed")!.Min, PreferenceTable.Find("Camera.AdjustmentSpeed")!.Max));
        Assert.Equal((10f, 160f), (PreferenceTable.Find("Render.FieldOfView")!.Min, PreferenceTable.Find("Render.FieldOfView")!.Max));
        Assert.Equal((-1f, 1f), (PreferenceTable.Find("Render.ScreenBrightness")!.Min, PreferenceTable.Find("Render.ScreenBrightness")!.Max));
        Assert.Equal((0f, 100f), (PreferenceTable.Find("Render.DegradeDistance")!.Min, PreferenceTable.Find("Render.DegradeDistance")!.Max));
        Assert.Equal(0.25f, PreferenceTable.Find("Input.MouseLookSensitivity")!.Start); // CInputManager::CInputManager, acclient.c:111769
        Assert.Equal(true, PreferenceTable.Find("Sound.PlaySoundOnlyWhenActive")!.Start); // acclient.c:45634
        Assert.Equal((0.35f, 41f), ((float)PreferenceTable.Find("Camera.Stiffness")!.Start, (float)PreferenceTable.Find("Camera.AdjustmentSpeed")!.Start)); // the 11.6096 constructor's
        Assert.Equal((ChaseCameraModel.Stiffness, ChaseCameraModel.AdjustmentSpeed), ((float)PreferenceTable.Find("Camera.Stiffness")!.Start, (float)PreferenceTable.Find("Camera.AdjustmentSpeed")!.Start));
        Assert.Equal(["Stereo", "Mono"], PreferenceTable.Find("Sound.SoundFeatures")!.FileChoices);
    }
}

/// <summary>The INI text.</summary>
public sealed class UserPreferencesFileTests
{
    [Fact]
    public void Parse_reads_sections_keys_and_skips_comments_and_blank_lines_and_counts_bad_ones()
    {
        var entries = UserPreferencesFile.Parse("; a comment\r\n\r\n[Sound]\r\nSoundVolume = 0.50\r\nnot a key\r\n[Camera]\nStiffness=0.29\n", out var bad);
        Assert.Equal([new UserPreferencesFile.Entry("Sound", "SoundVolume", "0.50"), new UserPreferencesFile.Entry("Camera", "Stiffness", "0.29")], entries);
        Assert.Equal(1, bad);
    }

    [Fact]
    public void Values_are_written_in_retail_s_formats()
    {
        Assert.Equal("True", UserPreferencesFile.FormatValue(PreferenceTable.Find("Sound.SoundDisabled")!, true));
        Assert.Equal("0.29", UserPreferencesFile.FormatValue(PreferenceTable.Find("Camera.Stiffness")!, 0.2857143f)); // %.2f
        Assert.Equal("-0.20", UserPreferencesFile.FormatValue(PreferenceTable.Find("Render.ScreenBrightness")!, -0.2f));
        Assert.Equal("Anisotropic", UserPreferencesFile.FormatValue(PreferenceTable.Find("Render.TextureFiltering")!, 3u));
        Assert.Equal("VeryHigh", UserPreferencesFile.FormatValue(PreferenceTable.Find("Render.LandscapeTextureDetail")!, 0u));
        Assert.Equal("1024x768", UserPreferencesFile.FormatValue(PreferenceTable.Find("Display.Resolution")!, DisplayModes.Pack(1024, 768)));
        Assert.Equal(0x03200258u, DisplayModes.Pack(800, 600)); // gmConfigUI::InitOptions's default
        Assert.Equal("6", UserPreferencesFile.FormatValue(PreferenceTable.Find("Render.LandscapeDrawDistance")!, 6u)); // no matching choice: %i (ConvertToString types 3 and 4), as @render radius 6 saves
    }

    [Fact]
    public void A_choice_string_reads_back_case_insensitively_as_its_value()
    {
        var def = PreferenceTable.Find("Render.LandscapeDrawDistance")!;
        Assert.True(UserPreferencesFile.TryParseValue(def, "extreme", out var value));
        Assert.Equal(25u, value);
        Assert.False(UserPreferencesFile.TryParseValue(def, "Enormous", out _));
        Assert.True(UserPreferencesFile.TryParseValue(PreferenceTable.Find("Display.Resolution")!, "1280x720", out var size));
        Assert.Equal(DisplayModes.Pack(1280, 720), size);
    }
}

/// <summary>The model.</summary>
public sealed class UserPreferencesTests
{
    [Fact]
    public void Set_clamps_raises_one_change_with_old_new_and_the_user_flag_and_marks_the_file_dirty()
    {
        var prefs = new UserPreferences();
        var seen = new List<PreferenceChanged>();
        prefs.Changed += seen.Add;

        Assert.True(prefs.Set("Render.FieldOfView", 500f, userRequested: true));
        Assert.False(prefs.Set("Render.FieldOfView", 160f, userRequested: false)); // the same value
        Assert.False(prefs.Set("No.Such", 1f, false));
        Assert.False(prefs.Set("Render.FieldOfView", true, false)); // the wrong type

        var change = Assert.Single(seen);
        Assert.Equal(("Render.FieldOfView", (object)90f, (object)160f, true), (change.Name, change.Old, change.New, change.UserRequested));
        Assert.True(prefs.Dirty);
    }

    [Fact]
    public void Load_takes_known_keys_keeps_unknown_ones_raises_nothing_and_a_save_round_trips()
    {
        var store = new MemoryScreenLayoutStore();
        var log = new RecordingLogSink();
        var prefs = new UserPreferences(log: log) { Store = store };
        var raised = 0;
        prefs.Changed += _ => raised++;

        var load = prefs.Load("[Sound]\r\nSoundVolume=0.40\r\nSoundFeatures=Mono\r\n[Render]\r\nTextureFiltering=Fuzzy\r\n[Mystery]\r\nKey=Value\r\n");
        Assert.Equal(new PreferencesLoad(2, 1, 1), load);
        Assert.Equal(0, raised);
        Assert.False(prefs.Dirty);
        Assert.Equal(0.4f, prefs.GetFloat("Sound.SoundVolume"));
        Assert.Equal(1u, prefs.GetChoice("Sound.SoundFeatures"));
        Assert.Equal(1u, prefs.GetChoice("Render.TextureFiltering")); // the bad string keeps the start value
        Assert.Contains(log.Lines, static l => l.Contains("TextureFiltering=Fuzzy", StringComparison.Ordinal));

        Assert.True(prefs.Save());
        var text = store.Read(UserPreferences.FileName)!;
        Assert.Contains("[Sound]\r\n", text, StringComparison.Ordinal);
        Assert.Contains("SoundVolume=0.40\r\n", text, StringComparison.Ordinal);
        Assert.Contains("SoundFeatures=Mono\r\n", text, StringComparison.Ordinal);
        Assert.Contains("[Mystery]\r\nKey=Value\r\n", text, StringComparison.Ordinal);
        Assert.True(text.IndexOf("[Sound]", StringComparison.Ordinal) < text.IndexOf("[Camera]", StringComparison.Ordinal));

        var again = new UserPreferences();
        Assert.Equal(new PreferencesLoad(PreferenceTable.All.Count, 1, 0), again.Load(text));
        Assert.Equal(prefs.Format(), again.Format());
    }

    [Fact]
    public void A_second_registration_keeps_the_first_and_a_late_preference_registers()
    {
        var prefs = new UserPreferences();
        Assert.False(prefs.Register(PreferenceTable.Find(PreferenceTable.KeymapFile)!)); // the table's already
        Assert.True(prefs.Register(new PreferenceDef("Input.LateFile", PreferenceKind.Text, "default.txt", "a test's")));
        Assert.False(prefs.Register(new PreferenceDef("Input.LateFile", PreferenceKind.Text, "other", "a test's")));
        Assert.Equal("default.txt", prefs.GetText("Input.LateFile"));
        Assert.Contains("[Input]", prefs.Format(), StringComparison.Ordinal);
        Assert.Contains("LateFile=default.txt", prefs.Format(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_preference_registered_after_the_load_takes_the_file_s_value_and_is_written_once()
    {
        var prefs = new UserPreferences();
        Assert.Equal(1, prefs.Load("[Input]\r\nLateFile=mine.txt\r\n").Unknown); // the load comes before the late registration
        Assert.True(prefs.Register(new PreferenceDef("Input.LateFile", PreferenceKind.Text, "default.txt", "a test's")));
        Assert.Equal("mine.txt", prefs.GetText("Input.LateFile"));
        var text = prefs.Format();
        Assert.Single(text.Split("\r\n"), static l => l.StartsWith("LateFile=", StringComparison.Ordinal));
        Assert.Contains("LateFile=mine.txt", text, StringComparison.Ordinal);

        var again = new UserPreferences();
        again.Load(text);
        again.Register(new PreferenceDef("Input.LateFile", PreferenceKind.Text, "default.txt", "a test's"));
        Assert.Equal(text, again.Format()); // no copy added by a second session
    }

    [Fact]
    public void The_sound_preferences_give_the_audio_levels_with_the_two_glitch_flags()
    {
        var prefs = new UserPreferences();
        prefs.Set("Sound.SoundVolume", 0.3f, false);
        prefs.Set("Sound.AmbientSoundDisabled", false, false); // an enabled flag despite the name
        prefs.Set("Sound.AmbientSoundVolume", 0.6f, false);
        prefs.Set("Sound.InterfaceSoundVolume", 0.2f, false);
        prefs.Set("Sound.SoundFeatures", 1u, false);

        var levels = AudioPreferences.LevelsOf(prefs);
        Assert.Equal((0.3f, true, true, true, true), (levels.EffectVolume, levels.EffectsEnabled, levels.InterfaceEnabled, levels.Mono, levels.PlayOnlyWhenActive));
        Assert.Equal((false, 0.6f, 0.2f, false, false), (levels.AmbientEnabled, levels.AmbientVolume, levels.InterfaceVolume, levels.InterfaceFollowsEffects, levels.AmbientVolumeTwice));

        var retail = AudioPreferences.LevelsOf(prefs, retailInterfaceVolume: true, retailAmbientVolume: true, playOnlyWhenActive: false);
        Assert.Equal((true, true, false), (retail.InterfaceFollowsEffects, retail.AmbientVolumeTwice, retail.PlayOnlyWhenActive));
    }

    [Fact]
    public void The_camera_follows_its_preferences_until_the_follow_is_disposed()
    {
        var prefs = new UserPreferences();
        var model = new ChaseCameraModel();
        CameraPreferences.Apply(prefs, model);
        Assert.Equal((0.35f, 41f, 0.25f, false, false), (model.CurrentStiffness, model.CameraAdjustmentSpeed, model.MouseLookSensitivity, model.InvertMouseLookY, model.MouseTurning));

        var follow = CameraPreferences.Follow(prefs, model);
        prefs.Set("Camera.Stiffness", 0.95f, true);
        prefs.Set("Camera.AdjustmentSpeed", 50f, true);
        prefs.Set("Input.InvertMouseLookYAxis", true, true);
        Assert.Equal((0.95f, 0.95f, 0.95f, 50f, true), (model.CurrentStiffness, model.TranslationalStiffness, model.RotationalStiffness, model.CameraAdjustmentSpeed, model.InvertMouseLookY));

        model.SetInHead();
        prefs.Set("Camera.Stiffness", 0.5f, true); // CameraSet::SetStiffness in first person: the rotational one only
        Assert.Equal((0.5f, 1f, 0.5f), (model.CurrentStiffness, model.TranslationalStiffness, model.RotationalStiffness));

        follow.Dispose();
        prefs.Set("Camera.AdjustmentSpeed", 70f, true);
        Assert.Equal(50f, model.CameraAdjustmentSpeed);
    }

    [Theory]
    [InlineData("godot|--path|game|--resolution|1920x1080|--|--connect", true)]
    [InlineData("godot|--path|game|--fullscreen", true)]
    [InlineData("godot|--path|game|--windowed|--", true)]
    [InlineData("godot|-m", true)]
    [InlineData("godot|--path|game|--|--resolution|800x600", false)] // the game's own arguments
    [InlineData("godot|--path|game|--position|0,0", false)]
    public void The_window_is_asked_for_by_the_engine_s_arguments_only(string processArgs, bool asked) =>
        Assert.Equal(asked, DisplayModes.AskedFor(processArgs.Split('|')));

    [Fact]
    public void The_display_list_is_the_adapter_s_modes_as_device_initializedisplaypreferences_filters_and_sorts_them()
    {
        AdapterMode[] adapter =
        [
            new(1920, 1080, 32, 60), new(1920, 1080, 32, 144), // one entry per size, whatever the refresh rate
            new(640, 480, 32, 60), new(800, 576, 32, 60), new(720, 600, 32, 60), // under 800x600: skipped
            new(1600, 1200, 16, 60), // under 32 bits per pixel: skipped
            new(800, 600, 32, 60), new(1280, 1024, 32, 60), new(1366, 960, 32, 60), new(2560, 1440, 32, 60),
        ];

        // 1024x768 always joins (the loop's extra entry); sorted by pixel count, the narrower first on a tie (1280x1024 and 1366x960 differ: 1,310,720 and 1,311,360).
        Assert.Equal([(800, 600), (1024, 768), (1280, 1024), (1366, 960), (1920, 1080), (2560, 1440)], DisplayModes.FromAdapter(adapter));

        // Lifestone's window size joins when it is not a mode, so the menu can show it; a mode already listed is not repeated.
        Assert.Equal([(800, 600), (1024, 768), (1000, 800), (1280, 1024), (1366, 960), (1920, 1080), (2560, 1440)], DisplayModes.FromAdapter(adapter, (1000, 800)));
        Assert.Equal(6, DisplayModes.FromAdapter(adapter, (1920, 1080)).Count);
        Assert.Equal([(1024, 768)], DisplayModes.FromAdapter([new(640, 480, 32, 60)]));
    }
}
