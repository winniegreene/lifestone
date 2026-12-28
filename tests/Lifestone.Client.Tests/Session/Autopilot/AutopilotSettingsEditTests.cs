using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Grounds;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// Her settings file changed in play (docs/session.md section 220, "Changed in play"): one line through <see cref="AutopilotSettingsFile.Edit"/>, the catalog's new grounds at the start's save
/// (<see cref="AutopilotSettingsFile.WithCatalog"/>), and the holder that writes and puts the file in force at her safe point (<see cref="AutopilotSettingsLive"/>).
/// </summary>
public sealed class AutopilotSettingsEditTests
{
    private const string Text =
        "; her file\n" +
        "[Settings]\n" +
        "plays_as = other\n" +
        "cheat_free = on\n" +
        "banks_with_buff_bot = on\n" +
        "endurance_for_coordination = off\n" +
        "look = none\n" +
        "gates = check   ; kept\n" +
        "restock = trip\n" +
        "stop_at_level = none\n" +
        "stop_after_minutes = none\n" +
        "loot = off\n" +
        "buff_bot = on\n" +
        "pick = rating\n" +
        "potions_max_level = 14\n" +
        "potions_to_carry = 20\n" +
        "recall_dance = report\n" +
        "press_waits_for_best = on\n" +
        "start_only_lines = none\n" +
        "loyalty_from_level = none\n" +
        "melee_defense_from_level = none\n" +
        "lockpick_from_level = none\n" +
        "taper_keep_with_bot = 750\n" +
        "taper_keep_self_buffed = 1500\n" +
        "taper_trip_under = 25\n" +
        "scarab_keep = 50\nplatinum_scarab_keep = 100\nscarab_town_stop_under = 20\nscarab_trip_under = 1\nscarab_early_visit_percent = 20\ndiamond_scarab_keep = 0\n" +
        "leave_without_mana = off\npack_slots_kept_free = 3\nsurvival_hold_seconds = 6\nsurvival_aside_seconds = 30\nindoor_target_band = off\nplan_cast_chance = 95\nwall_hits = 3\nfinish = none\nfight_back_cap = none\ntimer_to_level = none\nkoji_portals = off\n" +
        "walk_group = off\ndaily_quests = off\nvilla_from_level = 50\nvilla_stone_hours = 1\ngear_keep = on\noutfit_armour = off\noutfit_outdoor = off\ngate_first = off\nquest_exit_recall = off\nmana_charges_at_once = off\ntrip_wait_seconds = none\nsalvage = off\nsalvage_from_level = 1\nevery_spell = on\nearly_supply_visit = on\ntrophy_descent = on\nvisit_scrolls = on\ngate_scrolls_first = on\nhour_load = on\nhour_trip = off\ntravel_light = on\nlight_town_stock = on\nself_buff_cutover = on\ntown_sale = on\nvilla = on\nrebuff_margin_seconds = 300\nbuff_hard_margin_seconds = 30\nbuff_lookahead_margin_seconds = 60\nbuff_mana_wait_seconds = 180\nbuff_transfer_tries = 8\ndefend_forget_seconds = 20\ndefend_hold_seconds = 30\nloot_walk_seconds = 20\nloot_aggro_metres = 6\ndrain_until_percent = 75\nheal_below_percent = 75\nheal_until_percent = 90\nheal_kit_chance_percent = 70\nwatchdog_recoveries = 2\nfight_hold_spot = report\nfight_walk_worth = on\nfight_life_through = on\nfight_survival_mana = off\nfight_ignore_line = off\ndeath_rebuff = on\ndeath_recover_corpse = on\ngear_spares = report\noutfit_score = on\noutfit_search = on\noutfit_field = off\nhub_gem = on\ntravel_aggro = pull\nwalk_portal_run = on\nhop_use_reach = on\nwalk_losing_group = cost\nlever_doors = on\nbuilding_legs = off\nwalk_awareness = own\nplayer_rules = on\nleave_by_recall = off\nexit_portal_cells = closed\nplate_crossing = off\nvitals_infight_potion = on\ntries_before_moving_on = 3\n" +
        "\n" +
        "[Grounds]\n" +
        "tusker-armory = 50-80   ; her ground\n" +
        "tusker-holding = command\n" +
        "\n" +
        "[Items]\n" +
        "Pink Taper = DROP\n" +
        "\n" +
        "[Salvage]\n" +
        "peridot = 1, 5\n" +
        "steel = 8, 10\n" +
        "\n" +
        "[Display]\n" +
        "pc_window = 1920x1080\n" +
        "mac_window = fullscreen\n" +
        "pc_ui_scale = 1\n" +
        "mac_ui_scale = 2\n" +
        "graphics = high\n";

    private static readonly IReadOnlySet<string> Known = new HashSet<string>(StringComparer.Ordinal) { "tusker-armory", "tusker-holding", "tusker-quarters" };

    /// <summary>Each section's one line: the new value in place with its spacing and comment, every other line as it was; a line taken out; a range given, changed or made a word where its ground stands.</summary>
    [Theory]
    [InlineData("Settings", "restock", "stop", "restock = stop\n", "restock = trip\n")]
    [InlineData("settings", "GATES", "Ignore", "gates = ignore   ; kept\n", "gates = check   ; kept\n")]
    [InlineData("Settings", "potions_to_carry", "30", "potions_to_carry = 30\n", "potions_to_carry = 20\n")]
    [InlineData("Grounds", "tusker-holding", "never", "tusker-holding = never\n", "tusker-holding = command\n")]
    [InlineData("Grounds", "tusker-quarters", "81-126", "tusker-holding = command\ntusker-quarters = 81-126\n", null)]
    [InlineData("Grounds", "tusker-holding", "", null, "tusker-holding = command\n")]
    [InlineData("Grounds", "tusker-holding", "40-49", "tusker-armory = 50-80   ; her ground\ntusker-holding = 40-49\n", "tusker-holding = command\n")]
    [InlineData("Grounds", "tusker-armory", "auto", "tusker-armory = auto   ; her ground\n", "50-80")]
    [InlineData("Grounds", "tusker-armory", "60 - 90", "tusker-armory = 60-90   ; her ground\n", "50-80")]
    [InlineData("Items", "Pink Taper", "KEEP", "Pink Taper = KEEP\n", "Pink Taper = DROP\n")]
    [InlineData("Items", "Some Junk Item", "drop", "Pink Taper = DROP\nSome Junk Item = DROP\n", null)]
    public void One_line_changes_and_every_other_line_stays(string section, string key, string value, string? holds, string? gone)
    {
        var edit = AutopilotSettingsFile.Edit(Text, section, key, value, Known);

        Assert.Null(edit.Refusal);
        var text = edit.Text!;
        if (holds is not null)
        {
            Assert.Contains(holds, text, StringComparison.Ordinal);
        }

        if (gone is not null)
        {
            Assert.DoesNotContain(gone, text, StringComparison.Ordinal);
        }

        Assert.StartsWith("; her file\n[Settings]\n", text, StringComparison.Ordinal);
        Assert.Empty(AutopilotSettingsFile.Parse(text, Known).Problems);
    }

    [Fact]
    public void A_value_the_file_says_already_gives_the_text_back_unchanged()
    {
        var edit = AutopilotSettingsFile.Edit(Text, "Grounds", "tusker-armory", " 50 - 80", Known);
        Assert.Equal(Text, edit.Text);
        Assert.Equal("the file already says so; nothing changed", edit.Detail);
    }

    /// <summary>A value <see cref="AutopilotSettingsFile.Parse"/> would keep out is refused by its kind and nothing is made.</summary>
    [Theory]
    [InlineData("Weather", "rain", "yes", "settings:unknown-section")]
    [InlineData("Settings", "speed", "fast", "settings:unknown-setting")]
    [InlineData("Settings", "gates", "maybe", "settings:not-a-word")]
    [InlineData("Settings", "gates", "", "settings:not-a-word")]
    [InlineData("Settings", "potions_to_carry", "-1", "settings:not-a-count")]
    [InlineData("Grounds", "Tusker Armory", "auto", "settings:bad-ground-name")]
    [InlineData("Grounds", "no-such-ground", "auto", "settings:unknown-ground")]
    [InlineData("Grounds", "tusker-armory", "80-50", "settings:bad-band")]
    [InlineData("Grounds", "tusker-armory", "0-50", "settings:bad-band")]
    [InlineData("Grounds", "tusker-armory", "50-80, 90", "settings:not-a-word")]
    [InlineData("Ladder", "50-80", "tusker-armory", "settings:unknown-section")] // the section is gone: a ground's range says it
    [InlineData("Items", "Pink Taper", "SELL", "settings:not-a-word")]
    [InlineData("Items", "Pink Taper", "DROP ; and more", "settings:bad-text")]
    [InlineData("Items", "Two\nLines", "DROP", "settings:bad-text")]
    public void A_bad_line_is_refused_by_name_and_nothing_is_made(string section, string key, string value, string name)
    {
        var edit = AutopilotSettingsFile.Edit(Text, section, key, value, Known);

        Assert.Null(edit.Text);
        Assert.Equal(name, edit.Name);
        Assert.NotEmpty(edit.Detail);
    }

    [Fact]
    public void Reproving_a_ground_keeps_its_inactive_permission_and_loot_floor_across_other_saves()
    {
        const string ground = "auto-olthoi-arcade-5d49";
        const string floor = "auto-olthoi-arcade-5d49 = 21000, 20  ; keep for South";
        const string text = "[Grounds]\n" + ground + " = command\n[Loot]\n" + floor + "\n";
        var known = new HashSet<string> { "tusker-armory" };
        var inactive = AutopilotSettingsFile.Parse(text, known);
        Assert.Equal(2, inactive.Problems.Count);
        Assert.False(inactive.Settings.Grounds.ContainsKey(ground));
        var saved = AutopilotSettingsFile.WithCatalog(text, inactive.Settings, known);
        Assert.Contains(floor, saved, StringComparison.Ordinal);
        var edited = AutopilotSettingsFile.Edit(saved!, "Loot", "tusker-armory", "12500, 10", known).Text;
        Assert.Contains(floor, edited, StringComparison.Ordinal);
        known.Add(ground);
        var active = AutopilotSettingsFile.Parse(edited, known);
        Assert.Empty(active.Problems);
        Assert.Equal(AutopilotGroundUse.Command, active.Settings.Grounds[ground]);
        Assert.Contains(floor, AutopilotSettingsFile.Write(edited, active.Settings, known), StringComparison.Ordinal);
        var removed = AutopilotSettingsFile.Edit(edited!, "Loot", ground, "", known);
        Assert.DoesNotContain(floor, removed.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void The_catalogs_new_grounds_are_written_as_command_and_a_file_naming_them_all_is_not_written()
    {
        var read = AutopilotSettingsFile.Parse(Text, Known);
        string[] catalog = ["tusker-armory", "tusker-holding", "tusker-quarters", "auto-ground-cave"];
        var text = AutopilotSettingsFile.WithCatalog(Text, read.Settings, catalog);

        Assert.NotNull(text);
        Assert.Contains("tusker-holding = command\ntusker-quarters = command\nauto-ground-cave = command\n", text, StringComparison.Ordinal);
        Assert.Contains("tusker-armory = 50-80   ; her ground\n", text, StringComparison.Ordinal);
        Assert.Equal(AutopilotGroundUse.Command, AutopilotSettingsFile.Parse(text, null).Settings.GroundUse("auto-ground-cave"));
        Assert.Null(AutopilotSettingsFile.WithCatalog(text, AutopilotSettingsFile.Parse(text, null).Settings, catalog));
    }

    /// <summary>
    /// The holder: a change is written at once and the rules in force stay the start's until her safe point reads the file again, once; a dry run and a refusal write nothing; the options read the holder's rules.
    /// </summary>
    [Fact]
    public void A_change_is_written_at_once_and_in_force_only_from_her_next_safe_point()
    {
        var store = new MemoryFile(AutopilotSettingsFile.SprintText());
        var catalog = GroundCatalog.All.Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        const string file = "Autopilot-Test.ini";
        AutopilotGroundRules Build(AutopilotSettings s) => AutopilotGroundRules.Of(file, s);
        var live = new AutopilotSettingsLive(file, () => store.Text, t => store.Text = t, catalog, Build, Build(AutopilotSettingsFile.Parse(store.Text, catalog).Settings));
        var options = new AutopilotOptions { SettingsLive = live };
        var start = options.GroundRules;
        Assert.Same(live.Rules, start);
        Assert.Equal(AutopilotGroundUse.Auto, start!.Use("tusker-armory"));
        var log = new RecordingLogSink();
        Assert.Null(live.TakeChange(log, "autopilot")); // nothing written yet

        var dry = live.Set("Grounds", "tusker-armory", "never", dryRun: true);
        Assert.Equal((false, 0L), (dry.Written, dry.Revision));
        var refused = live.Set("Grounds", "tusker-armory", "sometimes", dryRun: false);
        Assert.Equal(("settings:not-a-word", false), (refused.Edit.Name, refused.Written));
        Assert.Equal(AutopilotSettingsFile.SprintText(), store.Text);

        var set = live.Set("Grounds", "tusker-armory", "never", dryRun: false);
        Assert.Equal((true, 1L, 0L), (set.Written, live.Revision, live.ReadRevision));
        Assert.Contains("tusker-armory = never", store.Text, StringComparison.Ordinal);
        Assert.Same(start, options.GroundRules); // not before her safe point
        Assert.False(live.Set("Grounds", "tusker-armory", "never", dryRun: false).Written); // already so: nothing written

        var taken = live.TakeChange(log, "autopilot");
        Assert.NotNull(taken);
        Assert.Same(taken, options.GroundRules);
        Assert.Equal(AutopilotGroundUse.Never, options.GroundRules!.Use("tusker-armory"));
        Assert.Contains("tusker-armory", taken.LadderHeld);
        Assert.Equal(1L, live.ReadRevision);
        Assert.Null(live.TakeChange(log, "autopilot")); // read once
        Assert.Contains(log.Entries, e => e.Message.Contains("read again at her safe point, revision 1", StringComparison.Ordinal));
    }

    /// <summary>
    /// A file written before <c>leave_after_retreats</c> was retired still holds it: the one line is named once as retired and left as written, nothing else is kept out, the rest of the file is in force,
    /// and the holder logs that one note when the file is read again, with no failed run.
    /// </summary>
    [Fact]
    public void A_file_that_still_names_the_retired_leave_after_retreats_loads_with_that_one_note() => RetiredLineLoadsWithOneNote("leave_after_retreats", "leave_after_retreats = 0", "set aside");

    /// <summary>The same for <c>opener_tries</c>, which <c>tries_before_moving_on</c> took in: the file's own figure for the opener's casts is no longer read, and the note says where the count lives now.</summary>
    [Fact]
    public void A_file_that_still_names_the_retired_opener_tries_loads_with_that_one_note() => RetiredLineLoadsWithOneNote("opener_tries", "opener_tries = 5", "tries_before_moving_on");

    private static void RetiredLineLoadsWithOneNote(string key, string retired, string says)
    {
        var catalog = GroundCatalog.All.Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        var sprint = AutopilotSettingsFile.SprintText();
        var after = sprint.IndexOf('\n', sprint.IndexOf("restock = trip", StringComparison.Ordinal)) + 1;
        var text = sprint.Insert(after, retired + "\n"); // a file from before the key was retired still has the line
        var line = text[..after].Count(c => c == '\n') + 1;
        var read = AutopilotSettingsFile.Parse(text, catalog);

        var problem = Assert.Single(read.Problems);
        Assert.Equal((AutopilotSettingsProblemKind.UnknownSetting, line), (problem.Kind, problem.Line));
        Assert.Contains($"'{key}' is retired", problem.Text, StringComparison.Ordinal);
        Assert.Contains(says, problem.Text, StringComparison.Ordinal);
        Assert.Equal(AutopilotSettings.DefaultTriesBeforeMovingOn, read.Settings.TriesBeforeMovingOn); // the retired line moves no figure
        Assert.Equal((AutopilotGates.Check, AutopilotRestock.Trip, 20), (read.Settings.Gates, read.Settings.Restock, read.Settings.PotionsToCarry)); // the lines around it stand
        Assert.DoesNotContain(key, AutopilotSettingsFile.SettingKeys); // the key is gone from the table
        Assert.Contains(retired + "\n", AutopilotSettingsFile.Write(text, read.Settings), StringComparison.Ordinal); // her line is left as she wrote it

        var store = new MemoryFile(text);
        const string file = "Autopilot-Test.ini";
        AutopilotGroundRules Build(AutopilotSettings s) => AutopilotGroundRules.Of(file, s);
        var live = new AutopilotSettingsLive(file, () => store.Text, t => store.Text = t, catalog, Build, Build(read.Settings));
        Assert.True(live.Set("Settings", "stop_at_level", "30", dryRun: false).Written);
        var log = new RecordingLogSink();

        Assert.NotNull(live.TakeChange(log, "autopilot"));

        var warnings = log.Entries.Where(e => e.Severity == LogSeverity.Warning).ToList();
        Assert.True(warnings.Count == 1, string.Join(" | ", warnings.Select(w => w.Message)));
        Assert.Contains("a line kept out: ", warnings[0].Message, StringComparison.Ordinal);
        Assert.Contains($"'{key}' is retired", warnings[0].Message, StringComparison.Ordinal);
        Assert.Contains("1 line(s) kept out", log.Entries.Last().Message, StringComparison.Ordinal);
    }

    private sealed class MemoryFile(string text)
    {
        public string Text { get; set; } = text;
    }
}
