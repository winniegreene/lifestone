using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Options;
using Lifestone.Client.Preferences;
using Lifestone.Client.Session;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;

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
    [InlineData("Settings", "koji_portals", "ON", "on")]
    [InlineData("Settings", "pick", "Rating", "rating")]
    [InlineData("Settings", "pick", "report", "report")]
    [InlineData("Settings", "every_spell", "Off", "off")]
    [InlineData("Settings", "gate_scrolls_first", "OFF", "off")]
    [InlineData("Settings", "hour_load", "off", "off")]
    [InlineData("Settings", "hour_trip", "On", "on")]
    [InlineData("Settings", "travel_light", "On", "on")]
    [InlineData("Settings", "light_town_stock", "off", "off")]
    [InlineData("Settings", "self_buff_cutover", "Report", "report")]
    [InlineData("Settings", "town_sale", "REPORT", "report")]
    [InlineData("Settings", "villa", "Off", "off")]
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
    [InlineData("Settings", "koji_portals", "left", AutopilotSettingsProblemKind.NotAWord)]
    [InlineData("Settings", "pick", "on", AutopilotSettingsProblemKind.NotAWord)]
    [InlineData("Settings", "every_spell", "yes", AutopilotSettingsProblemKind.NotAWord)]
    [InlineData("Settings", "gate_scrolls_first", "1", AutopilotSettingsProblemKind.NotAWord)]
    [InlineData("Settings", "hour_load", "report", AutopilotSettingsProblemKind.NotAWord)]
    [InlineData("Settings", "hour_trip", "true", AutopilotSettingsProblemKind.NotAWord)]
    [InlineData("Settings", "travel_light", "true", AutopilotSettingsProblemKind.NotAWord)]
    [InlineData("Settings", "light_town_stock", "maybe", AutopilotSettingsProblemKind.NotAWord)]
    [InlineData("Settings", "self_buff_cutover", "yes", AutopilotSettingsProblemKind.NotAWord)]
    [InlineData("Settings", "town_sale", "sometimes", AutopilotSettingsProblemKind.NotAWord)]
    [InlineData("Settings", "villa", "no", AutopilotSettingsProblemKind.NotAWord)]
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
        Assert.Equal((null, null, false, true, AutopilotPick.Rating), (s.StopAtLevel, s.StopAfterMinutes, s.Loot, s.BuffBot, s.Pick)); // --autopilot-level, --autopilot-minutes, --fight-loot, --autopilot-buff-bot and --rating-in-play at their defaults
        AssertDisplay(s);
    }

    [Fact]
    public void Qwinnie_s_template_has_no_level_stop_and_loots_with_the_owner_s_display()
    {
        var text = File.ReadAllText(RepositoryFiles.PathOf("tools", "templates", "Autopilot-Qwinnie.ini"));
        var read = AutopilotSettingsFile.Parse(text);
        Assert.Empty(read.Problems);
        var s = read.Settings;
        Assert.Equal(((int?)null, (int?)null, true, true, AutopilotPick.Rating), (s.StopAtLevel, s.StopAfterMinutes, s.Loot, s.BuffBot, s.Pick)); // M6 D149: no stop at 80; tools\lib\Climb.psm1's sprint: loot on, the bot used
        var (args, _) = AutopilotDisplay.Switches([], s, "Autopilot-Qwinnie.ini");
        Assert.Contains("--rating-in-play=on", args);
        Assert.Equal(["--walk-group=report", "--daily-quests=on", "--gear-keep=on", "--outfit-armour=on", "--outfit-outdoor=on", "--autopilot-gate-first=on", "--quest-exit-recall=on", "--mana-charges-at-once=on", .. RemainingSwitches("on", "off")], args.TakeLast(RuleSwitchDefaults.Length));
        Assert.Equal(AutopilotGroundUse.Command, s.GroundUse("tusker-holding"));
        AssertDisplay(s);
    }

    private static void AssertDisplay(AutopilotSettings s)
    {
        Assert.Equal(("1920x1080", "fullscreen", 1, 2, AutopilotGraphics.High), (s.PcWindow.ToString(), s.MacWindow.ToString(), s.PcUiScale, s.MacUiScale, s.Graphics));
    }

    [Fact]
    public void The_file_s_switches_join_the_arguments_where_no_option_was_given()
    {
        var s = new AutopilotSettings { StopAtLevel = 80, StopAfterMinutes = 90, Loot = true, BuffBot = false, Pick = AutopilotPick.Report, Finish = FinishGoals.Wand | FinishGoals.Villa };
        var (args, notes) = AutopilotDisplay.Switches(["--autopilot-job=level-up"], s, "Autopilot-Qwinnie.ini");
        Assert.Equal(["--autopilot-job=level-up", "--autopilot-level=80", "--autopilot-minutes=90", "--fight-loot=on", "--autopilot-buff-bot=off", "--autopilot-finish=wand,villa", "--rating-in-play=report", .. RuleSwitchDefaults], args);
        Assert.Empty(notes);

        // none is the option's 0; pick's file and rating are off and on
        var (none, _) = AutopilotDisplay.Switches([], new AutopilotSettings { Pick = AutopilotPick.Rating }, "f");
        Assert.Equal(["--autopilot-level=0", "--autopilot-minutes=0", "--fight-loot=off", "--autopilot-buff-bot=on", "--autopilot-finish=none", "--rating-in-play=on", .. RuleSwitchDefaults], none);

        // The parsed options read them as the options would.
        var o = AutopilotOptions.FromArguments(CommandLineArgument.ParseAll(args));
        Assert.Equal((80, 90.0, true, false, FinishGoals.Wand | FinishGoals.Villa), (o.Level, o.Minutes, o.LootOn, o.BuffBot, o.Finish));
    }

    // The sprint template enables field upgrades and limits scroll purchases to planned spells.
    private static string[] RemainingSwitches(string fieldMode, string everySpell) =>
    [
        $"--autopilot-every-spell={everySpell}", "--autopilot-gate-scrolls-first=on", "--autopilot-hour-load=on", "--autopilot-hour-trip=off", "--autopilot-light-town-stock=on", "--autopilot-self-buff-cutover=on", "--autopilot-town-sale=on", "--autopilot-villa=on",
        "--buff-rebuff-margin-s=300", "--buff-hard-margin-s=30", "--buff-lookahead-margin-s=60", "--buff-mana-wait-s=180", "--buff-transfer-tries=8",
        "--fight-defend-forget-s=20", "--fight-defend-hold-s=30", "--fight-loot-walk-s=20", "--fight-loot-aggro-m=6", "--fight-drain-until=75",
        "--heal-below=75", "--heal-until=90", "--heal-chance=0.7", "--autopilot-watchdog-recoveries=2",
        "--fight-hold-spot=report", "--fight-walk-worth=on", "--fight-life-through=on", "--fight-survival-mana=off", "--fight-ignore-line=off", "--death-rebuff=on", "--death-recover-corpse=on",
        "--gear-spares=report", "--outfit-score=on", "--outfit-search=on", $"--outfit-field={fieldMode}", "--hub-gem=on", "--travel-aggro=pull", "--walk-portal-run=on",
        "--hop-use-reach=on", "--walk-losing-group=cost", "--lever-doors=on", "--building-legs=off", "--walk-awareness=own", "--autopilot-player-rules=on",
        "--leave-by-recall=off", "--exit-portal-cells=closed", "--plate-crossing=off", "--vitals-infight-potion=on",
        "--autopilot-early-supply-visit=on", "--autopilot-trophy-descent=on", "--autopilot-visit-scrolls=on", "--autopilot-travel-light=on",
    ];

    /// <summary>What the switches of the rules of play add from a file that names none of them: each option's own default.</summary>
    private static readonly string[] RuleSwitchDefaults =
        ["--walk-group=off", "--daily-quests=off", "--gear-keep=on", "--outfit-armour=off", "--outfit-outdoor=off", "--autopilot-gate-first=off", "--quest-exit-recall=off", "--mana-charges-at-once=off", .. RemainingSwitches("off", "on")];

    /// <summary>The word the parser that reads <paramref name="key"/>'s option holds after <paramref name="args"/>.</summary>
    private static string Parsed(string key, IReadOnlyList<string> args)
    {
        var parsed = CommandLineArgument.ParseAll(args);
        var session = SessionOptions.FromArguments(parsed);
        var autopilot = AutopilotOptions.FromArguments(parsed);
        Assert.Empty(session.Errors);
        Assert.Empty(autopilot.Errors);
        return key switch
        {
            "walk_group" => AutopilotSettingsFile.Word(session.WalkGroup),
            "daily_quests" => AutopilotSettingsFile.Word(autopilot.DailyQuests),
            "gear_keep" => AutopilotSettingsFile.Word(autopilot.GearKeep),
            "outfit_armour" => AutopilotSettingsFile.Word(autopilot.OutfitArmour),
            "outfit_outdoor" => AutopilotSettingsFile.Word(autopilot.OutfitOutdoor),
            "gate_first" => autopilot.GateFirst ? "on" : "off",
            "quest_exit_recall" => autopilot.QuestExitRecall ? "on" : "off",
            "mana_charges_at_once" => autopilot.ManaChargesAtOnce ? "on" : "off",
            "every_spell" => autopilot.EverySpell ? "on" : "off",
            "early_supply_visit" => autopilot.EarlySupplyVisit ? "on" : "off",
            "trophy_descent" => autopilot.TrophyDescent ? "on" : "off",
            "visit_scrolls" => autopilot.VisitScrolls ? "on" : "off",
            "gate_scrolls_first" => autopilot.GateScrollsFirst ? "on" : "off",
            "hour_load" => autopilot.HourLoad.On ? "on" : "off",
            "hour_trip" => autopilot.HourTrip ? "on" : "off",
            "travel_light" => autopilot.TravelLight ? "on" : "off",
            "light_town_stock" => autopilot.LightTownStock ? "on" : "off",
            "self_buff_cutover" => AutopilotSettingsFile.Word(autopilot.SelfBuffCutover),
            "town_sale" => AutopilotSettingsFile.Word(autopilot.TownSale),
            "villa" => autopilot.Villa ? "on" : "off",
            _ => throw new ArgumentOutOfRangeException(nameof(key), key, "no reader named here"),
        };
    }

    /// <summary>Each switch of a rule of play: the file's value reaches the option its parser reads, an option given wins and is named, and a file without the key plays as no option does.</summary>
    [Theory]
    [InlineData("walk_group", "--walk-group", "report", "off")]
    [InlineData("walk_group", "--walk-group", "on", "report")]
    [InlineData("daily_quests", "--daily-quests", "on", "report")]
    [InlineData("gear_keep", "--gear-keep", "report", "on")]
    [InlineData("gear_keep", "--gear-keep", "off", "report")]
    [InlineData("outfit_armour", "--outfit-armour", "on", "off")]
    [InlineData("outfit_outdoor", "--outfit-outdoor", "report", "off")]
    [InlineData("gate_first", "--autopilot-gate-first", "on", "off")]
    [InlineData("quest_exit_recall", "--quest-exit-recall", "on", "off")]
    [InlineData("mana_charges_at_once", "--mana-charges-at-once", "on", "off")]
    [InlineData("every_spell", "--autopilot-every-spell", "off", "on")]
    [InlineData("early_supply_visit", "--autopilot-early-supply-visit", "off", "on")]
    [InlineData("trophy_descent", "--autopilot-trophy-descent", "off", "on")]
    [InlineData("visit_scrolls", "--autopilot-visit-scrolls", "off", "on")]
    [InlineData("gate_scrolls_first", "--autopilot-gate-scrolls-first", "off", "on")]
    [InlineData("hour_load", "--autopilot-hour-load", "off", "on")]
    [InlineData("hour_trip", "--autopilot-hour-trip", "on", "off")]
    [InlineData("travel_light", "--autopilot-travel-light", "off", "on")]
    [InlineData("light_town_stock", "--autopilot-light-town-stock", "off", "on")]
    [InlineData("self_buff_cutover", "--autopilot-self-buff-cutover", "report", "off")]
    [InlineData("self_buff_cutover", "--autopilot-self-buff-cutover", "off", "on")]
    [InlineData("town_sale", "--autopilot-town-sale", "report", "on")]
    [InlineData("town_sale", "--autopilot-town-sale", "off", "report")]
    [InlineData("villa", "--autopilot-villa", "off", "on")]
    public void A_rule_switch_of_the_file_reaches_its_parsed_option_and_an_option_given_wins(string key, string option, string fileWord, string given)
    {
        var read = AutopilotSettingsFile.Parse($"[Settings]\n{key} = {fileWord}\n");
        Assert.Empty(read.Problems);

        var (args, notes) = AutopilotDisplay.Switches([], read.Settings, "f");
        Assert.Empty(notes);
        Assert.Equal(fileWord, Parsed(key, args));

        var (over, overNotes) = AutopilotDisplay.Switches([$"{option}={given}"], read.Settings, "f");
        Assert.Equal(given, Parsed(key, over));
        Assert.Contains(overNotes, n => n.StartsWith($"{option}={given} overrides the settings file: f says {key} = {fileWord}", StringComparison.Ordinal));

        var (unnamed, _) = AutopilotDisplay.Switches([], AutopilotSettingsFile.Parse("[Settings]\n").Settings, "f");
        Assert.Equal(Parsed(key, []), Parsed(key, unnamed));
    }

    /// <summary>A file with none of these keys plays as each option's own default does (the catalog's "default on" or "default off" of each option).</summary>
    [Fact]
    public void A_file_without_the_play_keys_hands_each_option_its_own_default()
    {
        var (args, notes) = AutopilotDisplay.Switches([], AutopilotSettingsFile.Parse("[Settings]\n").Settings, "f");
        Assert.Empty(notes);
        var options = AutopilotOptions.FromArguments(CommandLineArgument.ParseAll(args));
        Assert.Empty(options.Errors);
        Assert.Equal(
            (true, true, new CycleLoadSettings(), false, true, SelfBuffCutover.On, TownSaleMode.On, true),
            (options.EverySpell, options.GateScrollsFirst, options.HourLoad, options.HourTrip, options.LightTownStock, options.SelfBuffCutover, options.TownSale, options.Villa));
        Assert.Equal(options.HourLoad, AutopilotOptions.FromArguments(CommandLineArgument.ParseAll([])).HourLoad);
    }

    /// <summary>hour_load is the switch only: the hour's minutes and top line stay their own options, and one given keeps its figure whatever the file says.</summary>
    [Fact]
    public void The_hour_load_key_leaves_the_hours_minutes_and_top_line_to_their_own_options()
    {
        var read = AutopilotSettingsFile.Parse("[Settings]\nhour_load = off\n");
        var (args, notes) = AutopilotDisplay.Switches(["--autopilot-hour-load-minutes=30", "--autopilot-hour-load-top=120"], read.Settings, "f");
        Assert.Empty(notes);
        Assert.Equal(new CycleLoadSettings(false, 30, 120), AutopilotOptions.FromArguments(CommandLineArgument.ParseAll(args)).HourLoad);
    }

    /// <summary>
    /// The session is made before the file is read, so the file's walk_group is laid on the live session: the file's value, or the given option's. The play host makes the call; no test runs the Godot host, so its
    /// source is read for it.
    /// </summary>
    [Theory]
    [InlineData("off", null, WalkGroupMode.Off)]
    [InlineData("report", null, WalkGroupMode.Report)]
    [InlineData("on", null, WalkGroupMode.On)]
    [InlineData("on", "report", WalkGroupMode.Report)]
    public void The_files_walk_group_is_laid_on_the_session_already_made(string fileWord, string? given, WalkGroupMode expected)
    {
        string[] launch = given is null ? [] : [$"--walk-group={given}"];
        using var live = new LiveHarness(record: false, options: SessionOptions.FromArguments(CommandLineArgument.ParseAll(["--account=test", .. launch]))); // the session as SessionBootstrap made it
        var (args, _) = AutopilotDisplay.Switches(launch, AutopilotSettingsFile.Parse($"[Settings]\nwalk_group = {fileWord}\n").Settings, "f");

        AutopilotDisplay.ApplyToSession(args, live.Session, NullLogSink.Instance);

        Assert.Equal(expected, live.State.Objects.WalkAwareness.WalkGroup);
        Assert.Contains("AutopilotDisplay.ApplyToSession(arguments, live,", File.ReadAllText(RepositoryFiles.PathOf("src", "Lifestone.Game", "scripts", "Session", "AutopilotHost.cs")), StringComparison.Ordinal);
    }

    [Fact]
    public void The_finish_key_reaches_the_options_and_an_option_given_wins()
    {
        var read = AutopilotSettingsFile.Parse("[Settings]\nfinish = wand, villa");
        Assert.Empty(read.Problems);
        Assert.Equal(FinishGoals.Wand | FinishGoals.Villa, read.Settings.Finish);

        var (args, notes) = AutopilotDisplay.Switches([], read.Settings, "f");
        Assert.Empty(notes);
        Assert.Equal(FinishGoals.Wand | FinishGoals.Villa, AutopilotOptions.FromArguments(CommandLineArgument.ParseAll(args)).Finish);

        var (given, overNotes) = AutopilotDisplay.Switches(["--autopilot-finish=none"], read.Settings, "f");
        Assert.DoesNotContain("--autopilot-finish=wand,villa", given);
        Assert.Equal(FinishGoals.None, AutopilotOptions.FromArguments(CommandLineArgument.ParseAll(given)).Finish);
        Assert.Contains(overNotes, n => n.StartsWith("--autopilot-finish=none overrides the settings file: f says finish = wand,villa", StringComparison.Ordinal));
    }

    [Fact]
    public void An_option_given_overrides_the_file_for_the_run_and_says_so()
    {
        var s = new AutopilotSettings { StopAtLevel = 80, Loot = true };
        var (args, notes) = AutopilotDisplay.Switches(["--autopilot-level=10", "--fight-loot=off", "--autopilot-minutes=5", "--autopilot-buff-bot=off", "--rating-in-play=on"], s, "Autopilot-Qwinnie.ini");
        Assert.Equal(["--autopilot-level=10", "--fight-loot=off", "--autopilot-minutes=5", "--autopilot-buff-bot=off", "--rating-in-play=on", "--autopilot-finish=none", .. RuleSwitchDefaults], args);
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
