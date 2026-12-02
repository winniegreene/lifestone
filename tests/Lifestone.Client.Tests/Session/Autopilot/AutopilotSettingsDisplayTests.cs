using Lifestone.Client.Diagnostics;
using Lifestone.Client.Options;
using Lifestone.Client.Preferences;
using Lifestone.Client.Session.Autopilot;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The settings file's start values (docs/session.md section 220, "Read at the start"): the run's switches in <c>[Settings]</c>, the <c>[Display]</c> section, the quest word <c>now</c> and <c>--settings</c>; what the
/// first file and Qwinnie's template hold; the switches laid over the run's arguments; and the graphics set through the game's preferences.
/// </summary>
public sealed class AutopilotSettingsDisplayTests
{
    /// <summary>Each new key: its words read whatever their case, written back canonical, and a bad value kept out by its kind with the default kept.</summary>
    [Theory]
    [InlineData("Settings", "stop_at_level", "80", "80")]
    [InlineData("Settings", "stop_at_level", "NONE", "none")]
    [InlineData("Settings", "stop_after_minutes", "120", "120")]
    [InlineData("Settings", "stop_after_minutes", "none", "none")]
    [InlineData("Settings", "loot", "On", "on")]
    [InlineData("Settings", "buff_bot", "off", "off")]
    [InlineData("Settings", "pick", "Rating", "rating")]
    [InlineData("Settings", "pick", "report", "report")]
    [InlineData("Display", "pc_window", "2560 X 1440", "2560x1440")]
    [InlineData("Display", "pc_window", "800x600", "800x600")]
    [InlineData("Display", "mac_window", "FullScreen", "fullscreen")]
    [InlineData("Display", "pc_ui_scale", "16", "16")]
    [InlineData("Display", "mac_ui_scale", "1", "1")]
    [InlineData("Display", "graphics", "DEFAULT", "default")]
    public void A_new_key_reads_its_value_and_writes_it_canonical(string section, string key, string value, string canonical)
    {
        var read = AutopilotSettingsFile.Parse($"[{section}]\n{key} = {value}\n");
        Assert.Empty(read.Problems);
        Assert.Equal(canonical, AutopilotSettingsFile.SettingText(read.Settings, key));
        Assert.Contains($"\n{key} = {canonical}\n", AutopilotSettingsFile.Write($"[{section}]\n{key} = {canonical}\n", read.Settings), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Settings", "stop_at_level", "0", AutopilotSettingsProblemKind.NotACount)]
    [InlineData("Settings", "stop_at_level", "276", AutopilotSettingsProblemKind.NotACount)]
    [InlineData("Settings", "stop_at_level", "never", AutopilotSettingsProblemKind.NotACount)]
    [InlineData("Settings", "stop_after_minutes", "0", AutopilotSettingsProblemKind.NotACount)]
    [InlineData("Settings", "stop_after_minutes", "10081", AutopilotSettingsProblemKind.NotACount)]
    [InlineData("Settings", "loot", "yes", AutopilotSettingsProblemKind.NotAWord)]
    [InlineData("Settings", "buff_bot", "1", AutopilotSettingsProblemKind.NotAWord)]
    [InlineData("Settings", "pick", "on", AutopilotSettingsProblemKind.NotAWord)]
    [InlineData("Settings", "pc_window", "1920x1080", AutopilotSettingsProblemKind.UnknownSetting)] // a display key under [Settings]
    [InlineData("Display", "pc_window", "799x600", AutopilotSettingsProblemKind.NotAWord)]
    [InlineData("Display", "pc_window", "1920*1080", AutopilotSettingsProblemKind.NotAWord)]
    [InlineData("Display", "mac_window", "full", AutopilotSettingsProblemKind.NotAWord)]
    [InlineData("Display", "pc_ui_scale", "rule", AutopilotSettingsProblemKind.NotACount)] // the owner, 2026-12-02: a plain number only
    [InlineData("Display", "mac_ui_scale", "screen", AutopilotSettingsProblemKind.NotACount)]
    [InlineData("Display", "pc_ui_scale", "0", AutopilotSettingsProblemKind.NotACount)]
    [InlineData("Display", "pc_ui_scale", "17", AutopilotSettingsProblemKind.NotACount)]
    [InlineData("Display", "mac_ui_scale", "1.5", AutopilotSettingsProblemKind.NotACount)]
    [InlineData("Display", "graphics", "ultra", AutopilotSettingsProblemKind.NotAWord)]
    [InlineData("Display", "loot", "on", AutopilotSettingsProblemKind.UnknownSetting)]
    public void A_bad_value_of_a_new_key_is_kept_out_by_name_and_its_default_stays(string section, string key, string value, AutopilotSettingsProblemKind kind)
    {
        var read = AutopilotSettingsFile.Parse($"[{section}]\n{key} = {value}\n");
        var problem = Assert.Single(read.Problems);
        Assert.Equal((2, kind), (problem.Line, problem.Kind));
        var defaults = new AutopilotSettings();
        Assert.All(AutopilotSettingsFile.SettingKeys.Concat(AutopilotSettingsFile.DisplayKeys), k => Assert.Equal(AutopilotSettingsFile.SettingText(defaults, k), AutopilotSettingsFile.SettingText(read.Settings, k)));
    }

    [Fact]
    public void A_display_or_settings_key_is_changed_by_an_edit_and_never_taken_out()
    {
        var text = AutopilotSettingsFile.Write(null, new AutopilotSettings());
        var edit = AutopilotSettingsFile.Edit(text, "display", "pc_window", "fullscreen", null);
        Assert.Null(edit.Refusal);
        Assert.Contains("\r\npc_window = fullscreen\r\n", edit.Text, StringComparison.Ordinal);
        Assert.Equal("settings:not-a-count", AutopilotSettingsFile.Edit(text, "Display", "mac_ui_scale", "screen", null).Name);
        Assert.Equal("settings:not-a-word", AutopilotSettingsFile.Edit(text, "Display", "graphics", "", null).Name);
        Assert.Equal("settings:not-a-word", AutopilotSettingsFile.Edit(text, "Settings", "loot", "", null).Name);
        var level = AutopilotSettingsFile.Edit(text, "Settings", "stop_at_level", "40", null);
        Assert.Equal(40, AutopilotSettingsFile.Parse(level.Text).Settings.StopAtLevel);
    }

    [Fact]
    public void The_first_file_is_today_s_switches_and_the_owner_s_display()
    {
        var s = AutopilotSettingsFile.Parse(AutopilotSettingsFile.Write(null, AutopilotSettingsFile.First())).Settings;
        Assert.Equal((null, null, false, true, AutopilotPick.File), (s.StopAtLevel, s.StopAfterMinutes, s.Loot, s.BuffBot, s.Pick)); // --autopilot-level, --autopilot-minutes, --fight-loot, --autopilot-buff-bot and --rating-in-play at their defaults
        AssertDisplay(s);
    }

    [Fact]
    public void Qwinnie_s_template_has_no_level_stop_and_loots_with_the_owner_s_display()
    {
        var text = File.ReadAllText(RepositoryFiles.PathOf("tools", "templates", "Autopilot-Qwinnie.ini"));
        var read = AutopilotSettingsFile.Parse(text);
        Assert.Empty(read.Problems);
        var s = read.Settings;
        Assert.Equal(((int?)null, (int?)null, true, true, AutopilotPick.File), (s.StopAtLevel, s.StopAfterMinutes, s.Loot, s.BuffBot, s.Pick)); // M6 D149: no stop at 80; tools\lib\Climb.psm1's sprint: loot on, the bot used
        AssertDisplay(s);
    }

    private static void AssertDisplay(AutopilotSettings s)
    {
        Assert.Equal(("1920x1080", "fullscreen", 1, 2, AutopilotGraphics.High), (s.PcWindow.ToString(), s.MacWindow.ToString(), s.PcUiScale, s.MacUiScale, s.Graphics));
    }

    [Fact]
    public void The_file_s_switches_join_the_arguments_where_no_option_was_given()
    {
        var s = new AutopilotSettings { StopAtLevel = 80, StopAfterMinutes = 90, Loot = true, BuffBot = false, Pick = AutopilotPick.Report };
        var (args, notes) = AutopilotDisplay.Switches(["--autopilot-job=level-up"], s, "Autopilot-Qwinnie.ini");
        Assert.Equal(["--autopilot-job=level-up", "--autopilot-level=80", "--autopilot-minutes=90", "--fight-loot=on", "--autopilot-buff-bot=off", "--rating-in-play=report"], args);
        Assert.Empty(notes);

        // none is the option's 0; pick's file and rating are off and on
        var (none, _) = AutopilotDisplay.Switches([], new AutopilotSettings { Pick = AutopilotPick.Rating }, "f");
        Assert.Equal(["--autopilot-level=0", "--autopilot-minutes=0", "--fight-loot=off", "--autopilot-buff-bot=on", "--rating-in-play=on"], none);

        // The parsed options read them as the options would.
        var o = AutopilotOptions.FromArguments(CommandLineArgument.ParseAll(args));
        Assert.Equal((80, 90.0, true, false), (o.Level, o.Minutes, o.LootOn, o.BuffBot));
    }

    [Fact]
    public void An_option_given_overrides_the_file_for_the_run_and_says_so()
    {
        var s = new AutopilotSettings { StopAtLevel = 80, Loot = true };
        var (args, notes) = AutopilotDisplay.Switches(["--autopilot-level=10", "--fight-loot=off", "--autopilot-minutes=5", "--autopilot-buff-bot=off", "--rating-in-play=on"], s, "Autopilot-Qwinnie.ini");
        Assert.Equal(["--autopilot-level=10", "--fight-loot=off", "--autopilot-minutes=5", "--autopilot-buff-bot=off", "--rating-in-play=on"], args);
        Assert.Equal(5, notes.Count);
        Assert.Contains("--autopilot-level=10 overrides the settings file: Autopilot-Qwinnie.ini says stop_at_level = 80", notes[0], StringComparison.Ordinal);
        Assert.Contains("--fight-loot=off overrides the settings file: Autopilot-Qwinnie.ini says loot = on", notes[2], StringComparison.Ordinal);
    }

    [Fact]
    public void A_quest_now_is_run_first_at_the_start_and_is_command_after_it()
    {
        var read = AutopilotSettingsFile.Parse("[Quests]\natlan-wand = NOW\ntusker-guard-kill-task = now\n");
        Assert.Empty(read.Problems);
        var s = read.Settings;
        Assert.Equal(AutopilotQuestUse.Command, s.QuestUseAt("atlan-wand", 70));
        Assert.Contains("\natlan-wand = now\n", AutopilotSettingsFile.Write("[Quests]\natlan-wand = now\n", s), StringComparison.Ordinal);

        var (args, notes) = AutopilotDisplay.Switches([], s, "f");
        Assert.Contains("--autopilot-start-quest=atlan-wand", args);
        Assert.Contains(notes, n => n.Contains("the run starts one quest, the first, atlan-wand", StringComparison.Ordinal));
        Assert.Equal("atlan-wand", AutopilotOptions.FromArguments(CommandLineArgument.ParseAll(["--autopilot-job=level-up", .. args])).StartQuest);

        var (given, overNotes) = AutopilotDisplay.Switches(["--autopilot-start-quest=tusks"], s, "f");
        Assert.DoesNotContain("--autopilot-start-quest=atlan-wand", given);
        Assert.Contains(overNotes, n => n.StartsWith("--autopilot-start-quest=tusks overrides the settings file", StringComparison.Ordinal));

        var (notLoop, loopNotes) = AutopilotDisplay.Switches([], s, "f", startQuests: false);
        Assert.DoesNotContain(notLoop, a => a.StartsWith("--autopilot-start-quest", StringComparison.Ordinal));
        Assert.Contains(loopNotes, n => n.Contains("none is started", StringComparison.Ordinal));

        s.SetQuestWord("atlan-wand", AutopilotQuestUse.Auto);
        Assert.DoesNotContain("atlan-wand", s.QuestsNow);
    }

    [Fact]
    public void The_settings_option_names_the_file_read()
    {
        Assert.Equal("Qwinnie", AutopilotSettingsFile.NameFor("Qwinnie", CommandLineArgument.ParseAll(["--autopilot-job=level-up"])));
        Assert.Equal("Qwinnie-trial", AutopilotSettingsFile.NameFor("Qwinnie", CommandLineArgument.ParseAll(["--settings=Qwinnie-trial"])));
        Assert.Equal("Qwinnie", AutopilotSettingsFile.NameFor("Qwinnie", CommandLineArgument.ParseAll(["--settings="])));
        Assert.Equal("Autopilot-Qwinnie-trial.ini", AutopilotSettingsFile.FileName(AutopilotSettingsFile.NameFor("Qwinnie", CommandLineArgument.ParseAll(["--settings=Qwinnie-trial"]))));
        Assert.True(OptionCatalog.Registry.IsKnown(AutopilotSettingsFile.SettingsOption));
    }

    /// <summary><c>graphics = high</c> sets the four <c>[Render]</c> values through the game's preferences, and every other line of <c>UserPreferences.ini</c> is written as it was.</summary>
    [Fact]
    public void Graphics_high_sets_exactly_the_four_render_values_and_keeps_the_rest()
    {
        var prefs = new UserPreferences(log: NullLogSink.Instance);
        prefs.Load("[Render]\nLandscapeTextureDetail=Low\nFieldOfView=1.2\nTextureFiltering=Bilinear\n[Display]\nSyncToRefresh=False\n[Weather]\nMood=grey\n");
        var before = prefs.Format();
        var changed = new List<string>();
        prefs.Changed += c => changed.Add(c.Name);

        var set = AutopilotDisplay.ApplyGraphics(prefs, AutopilotGraphics.High);

        Assert.Equal(["Render.LandscapeTextureDetail=VeryHigh", "Render.EnvironmentTextureDetail=VeryHigh", "Render.TextureFiltering=Anisotropic", "Render.LandscapeDrawDistance=VeryHigh"], set);
        Assert.Equal(["Render.LandscapeTextureDetail", "Render.EnvironmentTextureDetail", "Render.TextureFiltering", "Render.LandscapeDrawDistance"], changed); // the game applies each as the Config tab would
        var after = prefs.Format();
        var differ = before.Split('\n').Zip(after.Split('\n')).Where(p => p.First != p.Second).Select(p => p.Second).ToList();
        Assert.Equal(["EnvironmentTextureDetail=VeryHigh", "LandscapeDrawDistance=VeryHigh", "LandscapeTextureDetail=VeryHigh", "TextureFiltering=Anisotropic"], differ.Select(l => l.Trim()).Order(StringComparer.Ordinal));
        Assert.Equal(before.Split('\n').Length, after.Split('\n').Length);
        Assert.Contains("Mood=grey", after, StringComparison.Ordinal); // an unknown line is kept

        Assert.Empty(AutopilotDisplay.ApplyGraphics(prefs, AutopilotGraphics.High)); // already in force
        Assert.Empty(AutopilotDisplay.ApplyGraphics(prefs, AutopilotGraphics.Default));
    }
}
