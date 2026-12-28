using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// A character's autopilot settings file: reading, every problem a line can have, writing over the owner's text, the first file, and an old <c>[Ladder]</c> section turned into ground ranges (docs/session.md section 220).
/// </summary>
public sealed class AutopilotSettingsFileTests
{
    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void An_old_sprint_gets_only_the_missing_Loyalty_setting_on_resume(string newline)
    {
        var file = AutopilotSettingsFile.FileName("Qwinnie");
        var before = $"[Settings]{newline}; my switches{newline}plays_as = climber{newline}every_spell = off{newline}";
        var after = $"{newline}[Grounds]{newline}tusker-armory = auto";
        var upgraded = AutopilotSettingsFile.AddSprintLoyalty(file, before + after);
        Assert.Equal($"{before}loyalty_from_level = 80{newline}{after}", upgraded);
        Assert.Null(AutopilotSettingsFile.AddSprintLoyalty(file, upgraded!));
        Assert.Null(AutopilotSettingsFile.AddSprintLoyalty(file, before + "LOYALTY_FROM_LEVEL = none"));
        Assert.Null(AutopilotSettingsFile.AddSprintLoyalty(file, before + "loyalty_from_level = 95"));
        Assert.Null(AutopilotSettingsFile.AddSprintLoyalty(AutopilotSettingsFile.FileName("Dora"), before));
        Assert.Equal(80, AutopilotSettingsFile.Parse(upgraded).Settings.LoyaltyFromLevel);
    }

    private const string OwnerExample =
        "[Settings]\n" +
        Who +
        "gates = check            ; check | ignore\n" +
        "restock = trip           ; trip | grant | stop\n" +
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
        "taper_keep_with_bot = 650\n" +
        "taper_keep_self_buffed = 2000\n" +
        "taper_trip_under = 25\n" +
        "scarab_keep = 50\nplatinum_scarab_keep = 100\nscarab_town_stop_under = 20\nscarab_trip_under = 1\nscarab_early_visit_percent = 20\ndiamond_scarab_keep = 0\n" +
        "leave_without_mana = off\npack_slots_kept_free = 3\nsurvival_hold_seconds = 6\nsurvival_aside_seconds = 30\nindoor_target_band = off\nplan_cast_chance = 95\nwall_hits = 3\nfinish = none\nfight_back_cap = none\ntrip_wait_seconds = none\nkoji_portals = off\ntimer_to_level = none\n" +
        "walk_group = off\ndaily_quests = off\nvilla_from_level = 50\nvilla_stone_hours = 1\ngear_keep = on\noutfit_armour = off\noutfit_outdoor = off\ngate_first = off\nquest_exit_recall = off\nmana_charges_at_once = off\nsalvage = off\nsalvage_from_level = 1\nevery_spell = on\nearly_supply_visit = on\ntrophy_descent = on\nvisit_scrolls = on\ngate_scrolls_first = on\nhour_load = on\nhour_trip = off\ntravel_light = on\nlight_town_stock = on\nself_buff_cutover = on\ntown_sale = on\nvilla = on\nrebuff_margin_seconds = 300\nbuff_hard_margin_seconds = 30\nbuff_lookahead_margin_seconds = 60\nbuff_mana_wait_seconds = 180\nbuff_transfer_tries = 8\ndefend_forget_seconds = 20\ndefend_hold_seconds = 30\nloot_walk_seconds = 20\nloot_aggro_metres = 6\ndrain_until_percent = 75\nheal_below_percent = 75\nheal_until_percent = 90\nheal_kit_chance_percent = 70\nwatchdog_recoveries = 2\nfight_hold_spot = report\nfight_walk_worth = on\nfight_life_through = on\nfight_survival_mana = off\nfight_ignore_line = off\ndeath_rebuff = on\ndeath_recover_corpse = on\ngear_spares = report\noutfit_score = on\noutfit_search = on\noutfit_field = off\nhub_gem = on\ntravel_aggro = pull\nwalk_portal_run = on\nhop_use_reach = on\nwalk_losing_group = cost\nlever_doors = on\nbuilding_legs = off\nwalk_awareness = own\nplayer_rules = on\nleave_by_recall = off\nexit_portal_cells = closed\nplate_crossing = off\nvitals_infight_potion = on\ntries_before_moving_on = 3\n" +
        "\n" +
        "[Grounds]                ; never | command | auto | from-to\n" +
        "tusker-armory = 50-80\n" +
        "tusker-holding = 50-80   ; the Armory's alternate\n" +
        "\n" +
        "[Items]                  ; KEEP | DROP by exact item name; no entry = KEEP\n" +
        "Some Junk Item = DROP\n" +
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

    /// <summary>The <c>[Settings]</c> lines past the first three, at their defaults, for a text that is complete.</summary>
    /// <summary>The keys that say who the character is, first in a new file's <c>[Settings]</c> (<c>plays_as</c> to <c>look</c>), at their defaults.</summary>
    private const string Who = "plays_as = other\ncheat_free = on\nbanks_with_buff_bot = on\nendurance_for_coordination = off\nlook = none\n";

    private const string Rest = "stop_at_level = none\nstop_after_minutes = none\nloot = off\nbuff_bot = on\npick = rating\npotions_max_level = 14\npotions_to_carry = 20\nrecall_dance = on\npress_waits_for_best = on\nstart_only_lines = none\nloyalty_from_level = none\nmelee_defense_from_level = none\nlockpick_from_level = none\ntaper_keep_with_bot = 650\ntaper_keep_self_buffed = 2000\ntaper_trip_under = 25\nscarab_keep = 50\nplatinum_scarab_keep = 100\nscarab_town_stop_under = 20\nscarab_trip_under = 1\nscarab_early_visit_percent = 20\ndiamond_scarab_keep = 0\nleave_without_mana = off\npack_slots_kept_free = 3\nsurvival_hold_seconds = 6\nsurvival_aside_seconds = 30\nindoor_target_band = off\nplan_cast_chance = 95\nwall_hits = 3\nfinish = none\nfight_back_cap = none\ntrip_wait_seconds = none\nkoji_portals = off\ntimer_to_level = none\nwalk_group = off\ndaily_quests = off\nvilla_from_level = 50\nvilla_stone_hours = 1\ngear_keep = on\noutfit_armour = off\noutfit_outdoor = off\ngate_first = off\nquest_exit_recall = off\nmana_charges_at_once = off\nsalvage = off\nsalvage_from_level = 1\nevery_spell = on\nearly_supply_visit = on\ntrophy_descent = on\nvisit_scrolls = on\ngate_scrolls_first = on\nhour_load = on\nhour_trip = off\ntravel_light = on\nlight_town_stock = on\nself_buff_cutover = on\ntown_sale = on\nvilla = on\nrebuff_margin_seconds = 300\nbuff_hard_margin_seconds = 30\nbuff_lookahead_margin_seconds = 60\nbuff_mana_wait_seconds = 180\nbuff_transfer_tries = 8\ndefend_forget_seconds = 20\ndefend_hold_seconds = 30\nloot_walk_seconds = 20\nloot_aggro_metres = 6\ndrain_until_percent = 75\nheal_below_percent = 75\nheal_until_percent = 90\nheal_kit_chance_percent = 70\nwatchdog_recoveries = 2\nfight_hold_spot = report\nfight_walk_worth = on\nfight_life_through = on\nfight_survival_mana = off\nfight_ignore_line = off\ndeath_rebuff = on\ndeath_recover_corpse = on\ngear_spares = report\noutfit_score = on\noutfit_search = on\noutfit_field = off\nhub_gem = on\ntravel_aggro = pull\nwalk_portal_run = on\nhop_use_reach = on\nwalk_losing_group = cost\nlever_doors = on\nbuilding_legs = off\nwalk_awareness = own\nplayer_rules = on\nleave_by_recall = off\nexit_portal_cells = closed\nplate_crossing = off\nvitals_infight_potion = on\ntries_before_moving_on = 3\n";

    /// <summary>The <c>[Salvage]</c> section at its defaults, as it is added to a file that lacks it.</summary>
    private const string SalvageRest = "\n[Salvage]\n; material = off | lowest workmanship, full bags to gather. A material not listed is off; any salvage material may be named.\nperidot = 1, 5\nsteel = 8, 10\n";

    /// <summary>The <c>[Display]</c> section at its defaults, as it is added at a file's end.</summary>
    private const string DisplayRest = "\n[Display]\npc_window = 1920x1080\nmac_window = fullscreen\npc_ui_scale = 1\nmac_ui_scale = 2\ngraphics = high\n";

    private static readonly IReadOnlySet<string> Known = new HashSet<string>(StringComparer.Ordinal) { "tusker-armory", "tusker-holding", "tusker-quarters" };

    [Fact]
    public void The_owner_s_example_reads_with_no_problem()
    {
        var read = AutopilotSettingsFile.Parse(OwnerExample, Known);
        Assert.Empty(read.Problems);
        var s = read.Settings;
        Assert.Equal((AutopilotGates.Check, AutopilotRestock.Trip), (s.Gates, s.Restock));
        Assert.Equal(AutopilotGroundUse.Auto, s.GroundUse("tusker-armory"));
        Assert.Equal((AutopilotGroundUse.Auto, AutopilotGroundUse.Command, AutopilotGroundUse.Command), (s.GroundUseAt("tusker-armory", 50), s.GroundUseAt("tusker-armory", 49), s.GroundUseAt("tusker-armory", 81)));
        Assert.Equal(new AutopilotLevelRange(50, 80), s.RangeOf("tusker-holding"));
        Assert.Equal(AutopilotGroundUse.Command, s.GroundUse("tusker-quarters")); // not in the file: command
        var band = Assert.Single(s.Ladder);
        Assert.Equal((50, 80), (band.From, band.To));
        Assert.Equal(["tusker-armory", "tusker-holding"], band.Grounds); // the first listed is her ground, the rest its alternates
        Assert.Equal((50, 80), (s.BandFor(65)!.From, s.BandFor(65)!.To));
        Assert.Null(s.BandFor(81));
        Assert.Equal(AutopilotItemKeep.Drop, s.ItemKeep("Some Junk Item"));
        Assert.Equal(AutopilotItemKeep.Keep, s.ItemKeep("some junk item")); // item names are exact
    }

    [Fact]
    public void Salvage_is_off_until_said_and_a_file_s_salvage_section_alone_is_its_materials()
    {
        var bare = AutopilotSettingsFile.Parse("[Settings]\ngates = check\n", Known).Settings;
        Assert.Equal(SalvageMode.Off, bare.Salvage);
        Assert.Equal([(34u, new SalvageWant(1, 5)), (64u, new SalvageWant(8, 10))], bare.SalvageWants.Select(w => (w.Key, w.Value!)));
        Assert.True(AutopilotSettingsFile.LacksSalvage("[Settings]\ngates = check\n"));

        var read = AutopilotSettingsFile.Parse("[Settings]\nsalvage = Report\n[Salvage]\nSteel = 7 , 3\nperidot = off\n", Known);
        Assert.Empty(read.Problems);
        Assert.Equal(SalvageMode.Report, read.Settings.Salvage);
        Assert.Equal(new SalvageWant(7, 3), read.Settings.SalvageWants[64]);
        Assert.Null(read.Settings.SalvageWants[34]);
        Assert.False(AutopilotSettingsFile.LacksSalvage("[Salvage]\n"));

        // what the file reads it writes back
        var written = AutopilotSettingsFile.Write("[Settings]\nsalvage = on\n[Salvage]\nsteel = 7, 3\n", read.Settings);
        var again = AutopilotSettingsFile.Parse(written, Known).Settings;
        Assert.Equal((SalvageMode.Report, new SalvageWant(7, 3)), (again.Salvage, again.SalvageWants[64]));
    }

    /// <summary>
    /// The <c>[Loot]</c> section: every coin pile and no line until said; its lines read whatever their case and spacing, a ground's own and the default, each with an optional second pair; what it reads it writes back,
    /// and a file without the section whose values are at their defaults is not given one. An old file's <c>floors</c> line is kept out with one note, and the rest of the section stands.
    /// </summary>
    [Fact]
    public void The_loot_section_reads_writes_back_and_is_added_only_when_it_says_something()
    {
        var bare = AutopilotSettingsFile.Parse("[Settings]\ngates = check\n", Known).Settings;
        Assert.True(bare.LootAtDefaults);
        Assert.Equal((0L, 0, null), (bare.LootFloorsOf().SmallestCoinPile, bare.LootFloorsOf().Grounds.Count, bare.LootFloorsOf().Default));

        var text = "[Loot]\nsmallest_coin_pile = 300 ; a comment\nTusker-Armory = 12500 ,10|21000, 20\ntusker-holding = 12750, 10\ndefault = 9000, 5\n";
        var read = AutopilotSettingsFile.Parse(text, Known);
        Assert.Empty(read.Problems);
        var floors = read.Settings.LootFloorsOf();
        Assert.Equal(300L, floors.SmallestCoinPile);
        Assert.Equal("12500, 10 | 21000, 20", floors.Grounds["tusker-armory"].ToString());
        Assert.Equal("12750, 10", floors.Grounds["tusker-holding"].ToString());
        Assert.Equal(("default", "9000, 5"), (floors.LineFor("tusker-quarters")!.Value.Key, floors.LineFor("tusker-quarters")!.Value.Line.ToString()));

        var written = AutopilotSettingsFile.Write(text, read.Settings);
        Assert.StartsWith(text, written, StringComparison.Ordinal); // the same values: the owner's lines as she wrote them
        read.Settings.LootLines["tusker-armory"] = Lifestone.Client.Session.Mage.LootFloorLine.Parse("12000, 15")!;
        Assert.Contains("Tusker-Armory = 12000, 15\n", AutopilotSettingsFile.Write(text, read.Settings), StringComparison.Ordinal); // a changed value is written canonical, the owner's key kept
        var again = AutopilotSettingsFile.Parse(written, Known);
        Assert.Empty(again.Problems);
        read = AutopilotSettingsFile.Parse(text, Known);
        Assert.Equal(read.Settings.LootLines.Select(l => (l.Key, l.Value.ToString())), again.Settings.LootLines.Select(l => (l.Key, l.Value.ToString())));
        Assert.Equal(written, AutopilotSettingsFile.Write(written, again.Settings));

        Assert.DoesNotContain("[Loot]", AutopilotSettingsFile.Write("[Settings]\ngates = check\n", bare), StringComparison.Ordinal);
        Assert.Contains("[Loot]\nsmallest_coin_pile = 0\n", AutopilotSettingsFile.Write("[Settings]\ngates = check\n[Loot]\n", bare), StringComparison.Ordinal); // a section the file has keeps its keys
        Assert.Contains("[Loot]\r\n; smallest_coin_pile = off | pyreals", AutopilotSettingsFile.Write(null, bare), StringComparison.Ordinal); // a new file has the section and its notes

        var old = AutopilotSettingsFile.Parse("[Loot]\nfloors = on\ntusker-armory = 12500, 10\n", Known); // a file from before the lines always applied
        var retired = Assert.Single(old.Problems);
        Assert.Equal((AutopilotSettingsProblemKind.UnknownSetting, 2), (retired.Kind, retired.Line));
        Assert.Contains("'floors' is retired: a ground's line always applies", retired.Text, StringComparison.Ordinal);
        Assert.Equal("12500, 10", old.Settings.LootFloorsOf().Grounds["tusker-armory"].ToString());
        Assert.Contains("floors = on\n", AutopilotSettingsFile.Write("[Loot]\nfloors = on\ntusker-armory = 12500, 10\n", old.Settings), StringComparison.Ordinal); // her line is left as she wrote it

        var off = AutopilotSettingsFile.Parse("[Loot]\nsmallest_coin_pile = Off\n", Known);
        Assert.Empty(off.Problems);
        Assert.Equal(Lifestone.Client.Session.Mage.MageLootThresholds.NoCoin, off.Settings.LootFloorsOf().SmallestCoinPile);
        Assert.Contains("smallest_coin_pile = Off\n", AutopilotSettingsFile.Write("[Loot]\nsmallest_coin_pile = Off\n", off.Settings), StringComparison.Ordinal);
        off.Settings.SmallestCoinPile = 0;
        Assert.Contains("smallest_coin_pile = 0\n", AutopilotSettingsFile.Write("[Loot]\nsmallest_coin_pile = Off\n", off.Settings), StringComparison.Ordinal);
        Assert.Equal(Lifestone.Client.Session.Mage.MageLootThresholds.NoCoin, AutopilotSettingsFile.Parse(AutopilotSettingsFile.Write("[Loot]\nsmallest_coin_pile = 0\n", AutopilotSettingsFile.Parse("[Loot]\nsmallest_coin_pile = off\n", Known).Settings), Known).Settings.LootFloorsOf().SmallestCoinPile);

        // An edit adds, changes and takes out a line; the two keys take a value.
        var edited = AutopilotSettingsFile.Edit("[Settings]\ngates = check\n", "loot", "tusker-quarters", "10250, 10", Known);
        Assert.Null(edited.Refusal);
        Assert.Contains("[Loot]\n", edited.Text!, StringComparison.Ordinal);
        Assert.Equal("10250, 10", AutopilotSettingsFile.Parse(edited.Text, Known).Settings.LootLines["tusker-quarters"].ToString());
        var coin = AutopilotSettingsFile.Edit(edited.Text, "Loot", "smallest_coin_pile", "off", Known);
        Assert.Equal(Lifestone.Client.Session.Mage.MageLootThresholds.NoCoin, AutopilotSettingsFile.Parse(coin.Text, Known).Settings.SmallestCoinPile);
        Assert.Empty(AutopilotSettingsFile.Parse(AutopilotSettingsFile.Edit(coin.Text, "Loot", "tusker-quarters", null, Known).Text, Known).Settings.LootLines);
        Assert.Equal(AutopilotSettingsProblemKind.NotAWord, AutopilotSettingsFile.Edit(coin.Text, "Loot", "smallest_coin_pile", null, Known).Refusal);
        Assert.Equal(AutopilotSettingsProblemKind.UnknownSetting, AutopilotSettingsFile.Edit(coin.Text, "Loot", "floors", "on", Known).Refusal); // the retired word is not written
        Assert.Equal(AutopilotSettingsProblemKind.UnknownGround, AutopilotSettingsFile.Edit(coin.Text, "Loot", "moon-base", "1, 1", Known).Refusal);
    }

    [Fact]
    public void Case_whitespace_and_both_comment_marks_are_tolerated()
    {
        var read = AutopilotSettingsFile.Parse(
            "# a comment\r\n  [ settings ]  # after a section\r\n  GATES=Ignore\r\n\tRestock =  GRANT ;x\r\n[GROUNDS]\r\nTusker-Armory = NEVER\r\nTusker-Holding = 1 - 9 \r\n[ladder]\r\n 1 - 9 = Tusker-Quarters ,tusker-holding \r\n[items]\r\nPack #2 = keep\r\n",
            Known);
        Assert.Empty(read.Problems);
        var s = read.Settings;
        Assert.Equal((AutopilotGates.Ignore, AutopilotRestock.Grant), (s.Gates, s.Restock));
        Assert.Equal(AutopilotGroundUse.Never, s.GroundUse("tusker-armory"));
        Assert.Equal(new AutopilotLevelRange(1, 9), s.RangeOf("tusker-holding"));
        Assert.Equal(["tusker-quarters", "tusker-holding"], Assert.Single(s.OldLadder).Grounds); // an old section is still read, to be turned into ranges
        Assert.Equal(AutopilotItemKeep.Keep, s.Items["Pack #2"]); // '#' inside a name is the name's
    }

    [Theory]
    [InlineData("[Settings]\njunk line", 2, AutopilotSettingsProblemKind.NotALine)]
    [InlineData("[Settings", 1, AutopilotSettingsProblemKind.NotALine)]
    [InlineData("= check", 1, AutopilotSettingsProblemKind.NotALine)]
    [InlineData("gates = check", 1, AutopilotSettingsProblemKind.OutsideSection)]
    [InlineData("[Spells]", 1, AutopilotSettingsProblemKind.UnknownSection)]
    [InlineData("[Settings]\nspeed = fast", 2, AutopilotSettingsProblemKind.UnknownSetting)]
    [InlineData("[Settings]\ngates = maybe", 2, AutopilotSettingsProblemKind.NotAWord)]
    [InlineData("[Settings]\nrestock = buy", 2, AutopilotSettingsProblemKind.NotAWord)]
    [InlineData("[Settings]\ngates =", 2, AutopilotSettingsProblemKind.NotAWord)]
    [InlineData("[Grounds]\ntusker-armory = sometimes", 2, AutopilotSettingsProblemKind.NotAWord)]
    [InlineData("[Grounds]\ntusker-armory = 80-50", 2, AutopilotSettingsProblemKind.BadBand)]
    [InlineData("[Grounds]\ntusker-armory = 0-50", 2, AutopilotSettingsProblemKind.BadBand)]
    [InlineData("[Items]\nSome Junk Item = sell", 2, AutopilotSettingsProblemKind.NotAWord)]
    [InlineData("[Salvage]\nunobtainium = 8, 5", 2, AutopilotSettingsProblemKind.UnknownMaterial)]
    [InlineData("[Salvage]\nsteel = 7, 16, 6", 2, AutopilotSettingsProblemKind.NotAWord)]
    [InlineData("[Salvage]\nsteel = 8, 16, 0", 2, AutopilotSettingsProblemKind.NotAWord)]
    [InlineData("[Salvage]\nopal = 8, 2, 2", 2, AutopilotSettingsProblemKind.NotAWord)]
    [InlineData("[Salvage]\nsteel = 11, 5", 2, AutopilotSettingsProblemKind.NotAWord)]
    [InlineData("[Salvage]\nsteel = 8", 2, AutopilotSettingsProblemKind.NotAWord)]
    [InlineData("[Salvage]\nsteel = 8, 5\nSteel = off", 3, AutopilotSettingsProblemKind.Duplicate)]
    [InlineData("[Settings]\npotions_to_carry = -1", 2, AutopilotSettingsProblemKind.NotACount)]
    [InlineData("[Settings]\npotions_to_carry = two", 2, AutopilotSettingsProblemKind.NotACount)]
    [InlineData("[Settings]\ngates = check\nGates = ignore", 3, AutopilotSettingsProblemKind.Duplicate)]
    [InlineData("[Grounds]\ntusker-armory = auto\nTusker-Armory = never", 3, AutopilotSettingsProblemKind.Duplicate)]
    [InlineData("[Items]\nA Thing = DROP\nA Thing = KEEP", 3, AutopilotSettingsProblemKind.Duplicate)]
    [InlineData("[Ladder]\n10-20 = tusker-armory, tusker-armory", 2, AutopilotSettingsProblemKind.Duplicate)]
    [InlineData("[Grounds]\ntusker_armory = auto", 2, AutopilotSettingsProblemKind.BadGroundName)]
    [InlineData("[Grounds]\ntusker armory = auto", 2, AutopilotSettingsProblemKind.BadGroundName)]
    [InlineData("[Ladder]\n10-20 = tusker-armory, tusker/holding", 2, AutopilotSettingsProblemKind.BadGroundName)]
    [InlineData("[Grounds]\nmoon-base = auto", 2, AutopilotSettingsProblemKind.UnknownGround)]
    [InlineData("[Ladder]\n10-20 = moon-base", 2, AutopilotSettingsProblemKind.UnknownGround)]
    [InlineData("[Ladder]\n10 = tusker-armory", 2, AutopilotSettingsProblemKind.BadBand)]
    [InlineData("[Ladder]\n20-10 = tusker-armory", 2, AutopilotSettingsProblemKind.BadBand)]
    [InlineData("[Ladder]\n0-10 = tusker-armory", 2, AutopilotSettingsProblemKind.BadBand)]
    [InlineData("[Ladder]\nten-20 = tusker-armory", 2, AutopilotSettingsProblemKind.BadBand)]
    [InlineData("[Ladder]\n10-20 = tusker-armory\n20-30 = tusker-holding", 3, AutopilotSettingsProblemKind.OverlappingBands)]
    [InlineData("[Ladder]\n10-20 = tusker-armory\n10-20 = tusker-holding", 3, AutopilotSettingsProblemKind.OverlappingBands)]
    [InlineData("[Ladder]\n10-20 =", 2, AutopilotSettingsProblemKind.NoGround)]
    [InlineData("[Ladder]\n10-20 = tusker-armory,", 2, AutopilotSettingsProblemKind.NoGround)]
    [InlineData("[Loot]\nfloors = maybe", 2, AutopilotSettingsProblemKind.UnknownSetting)] // retired: a ground's line always applies
    [InlineData("[Loot]\nsmallest_coin_pile = -1", 2, AutopilotSettingsProblemKind.NotACount)]
    [InlineData("[Loot]\nsmallest_coin_pile = lots", 2, AutopilotSettingsProblemKind.NotACount)]
    [InlineData("[Loot]\nsmallest_coin_pile = 1000001", 2, AutopilotSettingsProblemKind.NotACount)]
    [InlineData("[Loot]\ntusker_armory = 12500, 10", 2, AutopilotSettingsProblemKind.BadGroundName)]
    [InlineData("[Loot]\nmoon-base = 12500, 10", 2, AutopilotSettingsProblemKind.UnknownGround)]
    [InlineData("[Loot]\ntusker-armory = 12500", 2, AutopilotSettingsProblemKind.NotAWord)]
    [InlineData("[Loot]\ntusker-armory = 12500, 10 | 21000", 2, AutopilotSettingsProblemKind.NotAWord)]
    [InlineData("[Loot]\ntusker-armory = 1, 1 | 2, 2 | 3, 3", 2, AutopilotSettingsProblemKind.NotAWord)]
    [InlineData("[Loot]\ndefault = 12500.5, 10", 2, AutopilotSettingsProblemKind.NotAWord)]
    [InlineData("[Loot]\ntusker-armory = 1, 1\nTusker-Armory = 2, 2", 3, AutopilotSettingsProblemKind.Duplicate)]
    [InlineData("[Loot]\nsmallest_coin_pile = 300\nSmallest_Coin_Pile = 0", 3, AutopilotSettingsProblemKind.Duplicate)]
    [InlineData("[Settings]\ncheaper_swing_percent = 101", 2, AutopilotSettingsProblemKind.NotACount)]
    [InlineData("[Settings]\nswing_search_metres = 3", 2, AutopilotSettingsProblemKind.NotACount)]
    [InlineData("[Settings]\nswing_search_metres = 193", 2, AutopilotSettingsProblemKind.NotACount)]
    public void A_bad_line_is_kept_out_and_named_with_its_number(string text, int line, AutopilotSettingsProblemKind kind)
    {
        var read = AutopilotSettingsFile.Parse(text, Known);
        var problem = Assert.Single(read.Problems);
        Assert.Equal((line, kind), (problem.Line, problem.Kind));
        Assert.StartsWith($"line {line}: ", problem.ToString(), StringComparison.Ordinal);

        // Kept out: the values are those the good lines give, and a default where none did.
        var good = read.Settings;
        Assert.Equal((AutopilotGates.Check, AutopilotRestock.Trip), (good.Gates, good.Restock));
        Assert.DoesNotContain("moon-base", good.Grounds.Keys);
        Assert.Empty(good.Ladder);
        Assert.True(good.OldLadder.Count <= 1);
    }

    /// <summary>The Mana Potion rule's two keys: the defaults are the owner's figures, a good value is read, and a bad one is named by its line and leaves the default.</summary>
    [Theory]
    [InlineData("", null, null, false)] // no line: both defaults
    [InlineData("[Settings]\npotions_max_level = 25\npotions_to_carry = 3", 25, 3, false)]
    [InlineData("[Settings]\npotions_max_level = 275\npotions_to_carry = 1", 275, 1, false)] // the top level, the smallest count
    [InlineData("[Settings]\npotions_to_carry = 0", null, null, true)] // a count starts at 1
    [InlineData("[Settings]\npotions_to_carry = many", null, null, true)]
    [InlineData("[Settings]\npotions_max_level = 0", null, null, true)] // levels start at 1
    [InlineData("[Settings]\npotions_max_level = 276", null, null, true)] // past ACE's level cap
    [InlineData("[Settings]\npotions_max_level = none", null, null, true)]
    public void The_potion_rules_two_keys_are_read_with_the_owner_s_figures_as_defaults_and_a_bad_value_is_named(string text, int? maxLevel, int? carry, bool bad)
    {
        var read = AutopilotSettingsFile.Parse(text, Known);
        Assert.Equal(bad ? 1 : 0, read.Problems.Count);
        if (bad)
        {
            Assert.Equal(AutopilotSettingsProblemKind.NotACount, read.Problems[0].Kind);
            Assert.Equal(2, read.Problems[0].Line);
        }

        Assert.Equal((maxLevel ?? AutopilotSettings.DefaultPotionsMaxLevel, carry ?? AutopilotSettings.DefaultPotionsToCarry), (read.Settings.PotionsMaxLevel, read.Settings.PotionsToCarry));
        Assert.Equal((read.Settings.PotionsMaxLevel, read.Settings.PotionsToCarry), (OwnerFigures.Of(read.Settings).Potions.MaxLevel, OwnerFigures.Of(read.Settings).Potions.ToCarry));
    }

    /// <summary>The retired keys of the old way-out reserve load, change nothing and are each named in one warning.</summary>
    [Fact]
    public void An_old_file_with_the_retired_potion_keys_loads_ignores_them_and_names_each()
    {
        var read = AutopilotSettingsFile.Parse("[Settings]\nmana_potions = 3\nmana_potions_under_level = 25\npotions_to_carry = 7", Known);

        Assert.Equal(7, read.Settings.PotionsToCarry);
        Assert.Equal(AutopilotSettings.DefaultPotionsMaxLevel, read.Settings.PotionsMaxLevel);
        Assert.Equal(2, read.Problems.Count);
        Assert.Contains(read.Problems, p => p.Text.Contains("'mana_potions' is retired", StringComparison.Ordinal));
        Assert.Contains(read.Problems, p => p.Text.Contains("'mana_potions_under_level' is retired", StringComparison.Ordinal));
    }

    /// <summary>The owner's figures moved into the file (press_waits_for_best, start_only_lines, the taper keeps and trip line): absent is today's figure, a set value is read and written back, a bad one is named and leaves it.</summary>
    [Theory]
    [InlineData("press_waits_for_best", "", "on", false)]
    [InlineData("press_waits_for_best", "off", "off", false)]
    [InlineData("press_waits_for_best", "sometimes", "on", true)]
    [InlineData("start_only_lines", "", "none", false)]
    [InlineData("loyalty_from_level", "", "none", false)]
    [InlineData("loyalty_from_level", "80", "80", false)]
    [InlineData("loyalty_from_level", "0", "none", true)]
    [InlineData("start_only_lines", "Coordination Self,  Armor Self", "Coordination Self, Armor Self", false)]
    [InlineData("start_only_lines", "Armor Self,", "none", true)]
    [InlineData("start_only_lines", "Armor Self, Armor Self", "none", true)]
    [InlineData("taper_keep_with_bot", "", "650", false)]
    [InlineData("taper_keep_with_bot", "900", "900", false)]
    [InlineData("taper_keep_with_bot", "0", "650", true)]
    [InlineData("taper_keep_self_buffed", "", "2000", false)]
    [InlineData("taper_keep_self_buffed", "2000", "2000", false)]
    [InlineData("taper_keep_self_buffed", "lots", "2000", true)]
    [InlineData("taper_trip_under", "", "25", false)]
    [InlineData("taper_trip_under", "40", "40", false)]
    [InlineData("taper_trip_under", "-3", "25", true)]
    [InlineData("scarab_keep", "", "50", false)]
    [InlineData("scarab_keep", "70", "70", false)]
    [InlineData("scarab_keep", "0", "50", true)]
    [InlineData("platinum_scarab_keep", "", "100", false)]
    [InlineData("platinum_scarab_keep", "many", "100", true)]
    [InlineData("scarab_town_stop_under", "", "20", false)]
    [InlineData("scarab_trip_under", "", "1", false)]
    [InlineData("scarab_trip_under", "3", "3", false)]
    [InlineData("scarab_early_visit_percent", "", "20", false)]
    [InlineData("scarab_early_visit_percent", "35", "35", false)]
    [InlineData("scarab_early_visit_percent", "-1", "20", true)]
    [InlineData("diamond_scarab_keep", "", "0", false)]
    [InlineData("diamond_scarab_keep", "12", "12", false)]
    [InlineData("diamond_scarab_keep", "-1", "0", true)]
    public void The_owner_s_moved_figures_default_to_today_s_are_read_and_a_bad_value_is_named(string key, string given, string expected, bool bad)
    {
        var read = AutopilotSettingsFile.Parse(given.Length == 0 ? string.Empty : $"[Settings]\n{key} = {given}", Known);
        Assert.Equal(bad ? 1 : 0, read.Problems.Count);
        if (bad)
        {
            Assert.Equal(2, read.Problems[0].Line);
            Assert.Contains(key, read.Problems[0].ToString(), StringComparison.Ordinal);
        }

        Assert.Equal(expected, AutopilotSettingsFile.SettingText(read.Settings, key));
        var figures = OwnerFigures.Of(read.Settings);
        var held = key switch
        {
            "press_waits_for_best" => figures.PressWaitsForBest ? "on" : "off",
            "start_only_lines" => figures.StartOnlyLines.Count == 0 ? "none" : string.Join(", ", figures.StartOnlyLines),
            "loyalty_from_level" => figures.LoyaltyFromLevel?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "none",
            "taper_keep_with_bot" => figures.Taper.KeepWithBot.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "taper_keep_self_buffed" => figures.Taper.KeepSelfBuffed.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "scarab_keep" => figures.Scarabs.Keep.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "platinum_scarab_keep" => figures.Scarabs.PlatinumKeep.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "scarab_town_stop_under" => figures.Scarabs.TownStopUnder.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "scarab_trip_under" => figures.Scarabs.TripUnder.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "scarab_early_visit_percent" => figures.Scarabs.EarlyVisitPercent.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "diamond_scarab_keep" => figures.Scarabs.DiamondKeep.ToString(System.Globalization.CultureInfo.InvariantCulture),
            _ => figures.Taper.TripUnder.ToString(System.Globalization.CultureInfo.InvariantCulture),
        };
        Assert.Equal(expected, held);
        var again = AutopilotSettingsFile.Parse(AutopilotSettingsFile.Write(null, read.Settings), Known);
        Assert.Empty(again.Problems);
        Assert.Equal(expected, AutopilotSettingsFile.SettingText(again.Settings, key));
    }

    [Fact]
    public void The_potion_keys_are_written_back_and_the_fixtures_hold_the_defaults()
    {
        var settings = new AutopilotSettings { PotionsMaxLevel = 33, PotionsToCarry = 4 };
        var written = AutopilotSettingsFile.Write(null, settings);
        var again = AutopilotSettingsFile.Parse(written, Known);
        Assert.Empty(again.Problems);
        Assert.Equal((33, 4), (again.Settings.PotionsMaxLevel, again.Settings.PotionsToCarry));
        Assert.Contains("\r\npotions_max_level = 33\r\npotions_to_carry = 4\r\n", written, StringComparison.Ordinal);
        Assert.Contains($"potions_max_level = {AutopilotSettings.DefaultPotionsMaxLevel}\npotions_to_carry = {AutopilotSettings.DefaultPotionsToCarry}\n", Rest, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("", RecallDanceMode.On, false)] // no line: on by the owner's ruling
    [InlineData("[Settings]\nrecall_dance = on", RecallDanceMode.On, false)]
    [InlineData("[Settings]\nrecall_dance = off", RecallDanceMode.Off, false)]
    [InlineData("[Settings]\nrecall_dance = maybe",RecallDanceMode.On, true)] // a bad value is named and leaves the default
    public void The_recall_dance_key_is_read_defaults_to_on_and_is_written_back(string text, RecallDanceMode mode, bool bad)
    {
        var read = AutopilotSettingsFile.Parse(text, Known);
        Assert.Equal(bad ? 1 : 0, read.Problems.Count);
        Assert.Equal(mode, read.Settings.RecallDance);
        var again = AutopilotSettingsFile.Parse(AutopilotSettingsFile.Write(null, read.Settings), Known);
        Assert.Empty(again.Problems);
        Assert.Equal(mode, again.Settings.RecallDance);
    }

    [Fact]
    public void A_file_that_still_holds_the_retired_death_recovery_key_loads_and_names_the_line()
    {
        const string Old = "[Settings]\ndeath_recovery = off\nloot = on\n";
        var read = AutopilotSettingsFile.Parse(Old, Known);
        var problem = Assert.Single(read.Problems);
        Assert.Equal(AutopilotSettingsProblemKind.UnknownSetting, problem.Kind);
        Assert.Contains("death_recovery", problem.ToString(), StringComparison.Ordinal);
        Assert.NotEqual(AutopilotSettingsFile.Parse(string.Empty, Known).Settings.Loot, read.Settings.Loot); // the other lines are read
    }

    [Theory]
    [InlineData("", LeaveWithoutManaMode.Off, false)] // no line: today's rule
    [InlineData("[Settings]\nleave_without_mana = off", LeaveWithoutManaMode.Off, false)]
    [InlineData("[Settings]\nleave_without_mana = report", LeaveWithoutManaMode.Report, false)]
    [InlineData("[Settings]\nleave_without_mana = on", LeaveWithoutManaMode.On, false)]
    [InlineData("[Settings]\nleave_without_mana = maybe", LeaveWithoutManaMode.Off, true)] // a bad value is named and read as off
    public void The_leave_without_mana_key_is_read_defaults_to_off_and_is_written_back(string text, LeaveWithoutManaMode mode, bool bad)
    {
        var read = AutopilotSettingsFile.Parse(text, Known);
        Assert.Equal(bad ? 1 : 0, read.Problems.Count);
        Assert.All(read.Problems, problem => Assert.Contains("leave_without_mana", problem.ToString(), StringComparison.Ordinal));
        Assert.Equal(mode, read.Settings.LeaveWithoutMana);
        var again = AutopilotSettingsFile.Parse(AutopilotSettingsFile.Write(null, read.Settings), Known);
        Assert.Empty(again.Problems);
        Assert.Equal(mode, again.Settings.LeaveWithoutMana);
    }

    [Theory]
    [InlineData("off")]
    [InlineData("report")]
    [InlineData("on")]
    public void Old_fight_answer_modes_are_ignored_and_removed(string oldValue)
    {
        var read = AutopilotSettingsFile.Parse($"[Settings]\nshared_fight_answers = {oldValue}", Known);
        Assert.Empty(read.Problems);
        Assert.DoesNotContain("shared_fight_answers", AutopilotSettingsFile.Write(null, read.Settings), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("", 3, false)] // no line: the owner's 3
    [InlineData("[Settings]\npack_slots_kept_free = 0", 0, false)]
    [InlineData("[Settings]\npack_slots_kept_free = 3", 3, false)]
    [InlineData("[Settings]\npack_slots_kept_free = 10", 10, false)]
    [InlineData("[Settings]\npack_slots_kept_free = 11", 3, true)] // over 10: named and read as 3
    [InlineData("[Settings]\npack_slots_kept_free = -1", 3, true)]
    [InlineData("[Settings]\npack_slots_kept_free = some", 3, true)]
    public void The_pack_slots_kept_free_key_is_read_defaults_to_3_and_is_written_back(string text, int slots, bool bad)
    {
        var read = AutopilotSettingsFile.Parse(text, Known);
        Assert.Equal(bad ? 1 : 0, read.Problems.Count);
        Assert.All(read.Problems, problem => Assert.Contains("pack_slots_kept_free", problem.ToString(), StringComparison.Ordinal));
        Assert.Equal(slots, read.Settings.PackSlotsKeptFree);
        var again = AutopilotSettingsFile.Parse(AutopilotSettingsFile.Write(null, read.Settings), Known);
        Assert.Empty(again.Problems);
        Assert.Equal(slots, again.Settings.PackSlotsKeptFree);
    }

    [Theory]
    [InlineData("[Settings]\nsurvival_hold_seconds = 1", 1, 30, false)]
    [InlineData("[Settings]\nsurvival_hold_seconds = 60", 60, 30, false)]
    [InlineData("[Settings]\nsurvival_hold_seconds = 61", 6, 30, true)]
    [InlineData("[Settings]\nsurvival_hold_seconds = 0", 6, 30, true)]
    [InlineData("[Settings]\nsurvival_hold_seconds = some", 6, 30, true)]
    [InlineData("[Settings]\nsurvival_aside_seconds = 5", 6, 5, false)]
    [InlineData("[Settings]\nsurvival_aside_seconds = 600", 6, 600, false)]
    [InlineData("[Settings]\nsurvival_aside_seconds = 4", 6, 30, true)]
    [InlineData("[Settings]\nsurvival_aside_seconds = 601", 6, 30, true)]
    [InlineData("[Settings]\nsurvival_aside_seconds = some", 6, 30, true)]
    [InlineData("[Settings]\ngates = ignore", 6, 30, false)] // absent: the defaults
    public void The_survival_keys_are_read_default_to_6_and_30_and_are_written_back(string text, int hold, int aside, bool bad)
    {
        var read = AutopilotSettingsFile.Parse(text, Known);
        Assert.Equal(bad ? 1 : 0, read.Problems.Count);
        Assert.All(read.Problems, problem => Assert.Contains("survival_", problem.ToString(), StringComparison.Ordinal));
        Assert.Equal((hold, aside), (read.Settings.SurvivalHoldSeconds, read.Settings.SurvivalAsideSeconds));
        var again = AutopilotSettingsFile.Parse(AutopilotSettingsFile.Write(null, read.Settings), Known);
        Assert.Empty(again.Problems);
        Assert.Equal((hold, aside), (again.Settings.SurvivalHoldSeconds, again.Settings.SurvivalAsideSeconds));
    }

    [Theory]
    [InlineData("", IndoorTargetBandMode.Off, false)] // no line: today's rule
    [InlineData("[Settings]\nindoor_target_band = off", IndoorTargetBandMode.Off, false)]
    [InlineData("[Settings]\nindoor_target_band = report", IndoorTargetBandMode.Report, false)]
    [InlineData("[Settings]\nindoor_target_band = on", IndoorTargetBandMode.On, false)]
    [InlineData("[Settings]\nindoor_target_band = maybe", IndoorTargetBandMode.Off, true)] // a bad value is named and read as off
    public void The_indoor_target_band_key_is_read_defaults_to_off_and_is_written_back(string text, IndoorTargetBandMode mode, bool bad)
    {
        var read = AutopilotSettingsFile.Parse(text, Known);
        Assert.Equal(bad ? 1 : 0, read.Problems.Count);
        Assert.Equal(mode, read.Settings.IndoorTargetBand);
        var again = AutopilotSettingsFile.Parse(AutopilotSettingsFile.Write(null, read.Settings), Known);
        Assert.Empty(again.Problems);
        Assert.Equal(mode, again.Settings.IndoorTargetBand);
    }

    [Theory]
    [InlineData("", 95, false)] // no line: the owner's 95
    [InlineData("[Settings]\nplan_cast_chance = 90", 90, false)]
    [InlineData("[Settings]\nplan_cast_chance = 1", 1, false)]
    [InlineData("[Settings]\nplan_cast_chance = 100", 100, false)]
    [InlineData("[Settings]\nplan_cast_chance = 0", 95, true)]
    [InlineData("[Settings]\nplan_cast_chance = 101", 95, true)]
    [InlineData("[Settings]\nplan_cast_chance = most", 95, true)]
    public void The_plan_cast_chance_key_is_read_defaults_to_95_is_written_back_and_reaches_every_pick(string text, int percent, bool bad)
    {
        var read = AutopilotSettingsFile.Parse(text, Known);
        Assert.Equal(bad ? 1 : 0, read.Problems.Count);
        Assert.Equal(percent, read.Settings.PlanCastChancePercent);
        var again = AutopilotSettingsFile.Parse(AutopilotSettingsFile.Write(null, read.Settings), Known);
        Assert.Empty(again.Problems);
        Assert.Equal(percent, again.Settings.PlanCastChancePercent);

        // The one value reaches the state's figures and the ladder her scenario reads; the default leaves the committed ladder itself.
        var chance = percent / 100.0;
        Assert.Equal(chance, OwnerFigures.Of(read.Settings).PlanCastChance);
        var ladder = AutopilotGroundRules.Of("Autopilot-Test.ini", read.Settings).Ladder;
        Assert.Equal(chance, ladder.PlanCastChance);
        Assert.Equal(percent == 95, ReferenceEquals(ladder, LadderLoader.WarMage));
    }

    [Theory]
    [InlineData("", 3, false)] // no line: the owner's 3
    [InlineData("[Settings]\nwall_hits = 1", 1, false)]
    [InlineData("[Settings]\nwall_hits = 10", 10, false)]
    [InlineData("[Settings]\nwall_hits = 0", 3, true)]
    [InlineData("[Settings]\nwall_hits = 11", 3, true)]
    [InlineData("[Settings]\nwall_hits = many", 3, true)]
    public void The_wall_hits_key_is_read_defaults_to_3_is_written_back_and_reaches_the_state(string text, int hits, bool bad)
    {
        var read = AutopilotSettingsFile.Parse(text, Known);
        Assert.Equal(bad ? 1 : 0, read.Problems.Count);
        Assert.Equal(hits, read.Settings.WallHits);
        var again = AutopilotSettingsFile.Parse(AutopilotSettingsFile.Write(null, read.Settings), Known);
        Assert.Empty(again.Problems);
        Assert.Equal(hits, again.Settings.WallHits);
        Assert.Equal(hits, OwnerFigures.Of(read.Settings).WallHits);
        Assert.Equal(AutopilotSettings.DefaultWallHits, OwnerFigures.Defaults.WallHits);
    }

    [Theory]
    [InlineData("off")]
    [InlineData("on")]
    public void Old_combat_toggle_is_ignored_and_removed_on_save(string value)
    {
        var text = $"[Settings]\noptimize_combat = {value}\ntries_before_moving_on = 5\n";
        var read = AutopilotSettingsFile.Parse(text, Known);
        Assert.Empty(read.Problems);
        var written = AutopilotSettingsFile.Write(text, read.Settings);
        Assert.DoesNotContain("optimize_combat", written, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("tries_before_moving_on = 5", written, StringComparison.Ordinal);
    }

    /// <summary>The <c>tries_before_moving_on</c> key: 3 with no line, 1 to 10 read and written back, a value outside it a problem with the 3 kept, and the one figure reaches the state's.</summary>
    [Theory]
    [InlineData("", 3, false)] // no line: the default
    [InlineData("[Settings]\nwall_hits = 4", 3, false)] // a file without the key
    [InlineData("[Settings]\ntries_before_moving_on = 1", 1, false)]
    [InlineData("[Settings]\ntries_before_moving_on = 2", 2, false)]
    [InlineData("[Settings]\ntries_before_moving_on = 5", 5, false)]
    [InlineData("[Settings]\ntries_before_moving_on = 10", 10, false)]
    [InlineData("[Settings]\ntries_before_moving_on = 0", 3, true)]
    [InlineData("[Settings]\ntries_before_moving_on = 11", 3, true)]
    [InlineData("[Settings]\ntries_before_moving_on = many", 3, true)]
    public void The_tries_before_moving_on_key_is_read_defaults_to_3_is_written_back_and_reaches_the_state(string text, int tries, bool bad)
    {
        var read = AutopilotSettingsFile.Parse(text, Known);
        Assert.Equal(bad ? 1 : 0, read.Problems.Count);
        Assert.Equal(tries, read.Settings.TriesBeforeMovingOn);
        var again = AutopilotSettingsFile.Parse(AutopilotSettingsFile.Write(null, read.Settings), Known);
        Assert.Empty(again.Problems);
        Assert.Equal(tries, again.Settings.TriesBeforeMovingOn);
        Assert.Equal(tries, OwnerFigures.Of(read.Settings).TriesBeforeMovingOn);
        Assert.Equal(AutopilotSettings.DefaultTriesBeforeMovingOn, OwnerFigures.Defaults.TriesBeforeMovingOn);
        Assert.Equal(3, AutopilotSettings.DefaultTriesBeforeMovingOn);
        Assert.False(AutopilotSettingsFile.SettingRows.Single(r => r.Key == "tries_before_moving_on").AtStart); // read in play at each ask, not only at the start
    }

    [Theory]
    [InlineData("", FinishGoals.None, false)] // no line: none
    [InlineData("[Settings]\nfinish = none", FinishGoals.None, false)]
    [InlineData("[Settings]\nfinish = all", FinishGoals.All, false)]
    [InlineData("[Settings]\nfinish = wand,villa", FinishGoals.Wand | FinishGoals.Villa, false)]
    [InlineData("[Settings]\nfinish = VILLA", FinishGoals.Villa, false)]
    [InlineData("[Settings]\nfinish = wand,wand", FinishGoals.None, true)]
    [InlineData("[Settings]\nfinish = house", FinishGoals.None, true)]
    public void The_finish_key_is_read_defaults_to_none_and_is_written_back(string text, FinishGoals goals, bool bad)
    {
        var read = AutopilotSettingsFile.Parse(text, Known);
        Assert.Equal(bad ? 1 : 0, read.Problems.Count);
        Assert.Equal(goals, read.Settings.Finish);
        var again = AutopilotSettingsFile.Parse(AutopilotSettingsFile.Write(null, read.Settings), Known);
        Assert.Empty(again.Problems);
        Assert.Equal(goals, again.Settings.Finish);
    }

    [Theory]
    [InlineData("", null, false)] // no line: none, each place keeps its own cap
    [InlineData("[Settings]\nfight_back_cap = none", null, false)]
    [InlineData("[Settings]\nfight_back_cap = 1", 1, false)]
    [InlineData("[Settings]\nfight_back_cap = 20", 20, false)]
    [InlineData("[Settings]\nfight_back_cap = 0", null, true)]
    [InlineData("[Settings]\nfight_back_cap = 21", null, true)]
    [InlineData("[Settings]\nfight_back_cap = many", null, true)]
    public void The_fight_back_cap_key_is_read_defaults_to_none_is_written_back_and_reaches_the_state(string text, int? cap, bool bad)
    {
        var read = AutopilotSettingsFile.Parse(text, Known);
        Assert.Equal(bad ? 1 : 0, read.Problems.Count);
        Assert.Equal(cap, read.Settings.FightBackCap);
        var again = AutopilotSettingsFile.Parse(AutopilotSettingsFile.Write(null, read.Settings), Known);
        Assert.Empty(again.Problems);
        Assert.Equal(cap, again.Settings.FightBackCap);
        var figures = OwnerFigures.Of(read.Settings);
        Assert.Equal(cap ?? Skirmish.MaxWalkFightBacks, Skirmish.FightBackCap(figures, station: false));
        Assert.Equal(cap ?? Skirmish.MaxStationFightBacks, Skirmish.FightBackCap(figures, station: true));
        Assert.Null(OwnerFigures.Defaults.FightBackCap);
    }

    /// <summary>The <c>trip_wait_seconds</c> key: none by default, 45 in the sprint's file, a limit of 10 to 600 seconds read and written back, and its note names the fight-back's own wait.</summary>
    [Theory]
    [InlineData("", null, false)] // no line: none
    [InlineData("[Settings]\ntrip_wait_seconds = none", null, false)]
    [InlineData("[Settings]\ntrip_wait_seconds = 10", 10, false)]
    [InlineData("[Settings]\ntrip_wait_seconds = 45", 45, false)]
    [InlineData("[Settings]\ntrip_wait_seconds = 600", 600, false)]
    [InlineData("[Settings]\ntrip_wait_seconds = 9", null, true)]
    [InlineData("[Settings]\ntrip_wait_seconds = 601", null, true)]
    [InlineData("[Settings]\ntrip_wait_seconds = soon", null, true)]
    public void The_trip_wait_seconds_key_is_read_defaults_to_none_and_is_written_back(string text, int? seconds, bool bad)
    {
        var read = AutopilotSettingsFile.Parse(text, Known);
        Assert.Equal(bad ? 1 : 0, read.Problems.Count);
        Assert.Equal(seconds, read.Settings.TripWaitSeconds);
        var again = AutopilotSettingsFile.Parse(AutopilotSettingsFile.Write(null, read.Settings), Known);
        Assert.Empty(again.Problems);
        Assert.Equal(seconds, again.Settings.TripWaitSeconds);
        Assert.Equal((int)AutopilotScenario.KeeperTripLullSeconds, AutopilotSettingsFile.Sprint().TripWaitSeconds); // Qwinnie's file: the fight-back's own wait, 45 s
        Assert.Contains($"\r\ntrip_wait_seconds = {(int)AutopilotScenario.KeeperTripLullSeconds}\r\n", AutopilotSettingsFile.SprintText(), StringComparison.Ordinal);
        Assert.DoesNotContain("trip_wait_seconds = none", AutopilotSettingsFile.SprintText(), StringComparison.Ordinal);
        Assert.Equal(10, AutopilotSettings.MinTripWaitSeconds); // the lull's own seconds (HostileWatch.AttackQuietSeconds); the key's note says 10
        Assert.Contains($"none = a hunt's trip waits for the lull as long as it takes, and a fight-back's trip leaves after {AutopilotScenario.KeeperTripLullSeconds:0} s", AutopilotSettingsFile.Template, StringComparison.Ordinal);
        Assert.Contains($"trip_wait_seconds: none | {AutopilotSettings.MinTripWaitSeconds} to {AutopilotSettings.MaxTripWaitSeconds}.", AutopilotSettingsFile.Template, StringComparison.Ordinal);
    }

    /// <summary>The <c>timer_to_level</c> key: none by default and in the first file, a level 2 to 275 read and written back, and the run's top level in the sprint's file.</summary>
    [Theory]
    [InlineData("", null, false)] // no line: no clock
    [InlineData("[Settings]\ntimer_to_level = none", null, false)]
    [InlineData("[Settings]\ntimer_to_level = 2", 2, false)]
    [InlineData("[Settings]\ntimer_to_level = 80", 80, false)]
    [InlineData("[Settings]\ntimer_to_level = 275", 275, false)]
    [InlineData("[Settings]\ntimer_to_level = 1", null, true)]
    [InlineData("[Settings]\ntimer_to_level = 276", null, true)]
    [InlineData("[Settings]\ntimer_to_level = soon", null, true)]
    public void The_timer_to_level_key_is_read_defaults_to_none_and_is_written_back(string text, int? level, bool bad)
    {
        var read = AutopilotSettingsFile.Parse(text, Known);
        Assert.Equal(bad ? 1 : 0, read.Problems.Count);
        Assert.Equal(level, read.Settings.TimerToLevel);
        var again = AutopilotSettingsFile.Parse(AutopilotSettingsFile.Write(null, read.Settings), Known);
        Assert.Empty(again.Problems);
        Assert.Equal(level, again.Settings.TimerToLevel);
        Assert.Null(AutopilotSettingsFile.First().TimerToLevel);
        Assert.Equal(80, AutopilotSettingsFile.Sprint().TimerToLevel);
        Assert.Contains("\r\ntimer_to_level = 80\r\n", AutopilotSettingsFile.SprintText(), StringComparison.Ordinal);
    }

    /// <summary>The <c>[QuestCash]</c> section: a quest's key (the whole catalog, the first levels' quests too) with <c>gate</c> or a whole number of pyreals, read, written back and handed to the run; no line, no cash hold; the fresh climber's file has Worcer's.</summary>
    [Theory]
    [InlineData("", null, null, false, null)] // no section: no cash hold
    [InlineData("[QuestCash]\nworcer-heirlooms = gate", "worcer-heirlooms", null, true, null)]
    [InlineData("[questcash]\nWorcer-Heirlooms = GATE", "worcer-heirlooms", null, true, null)]
    [InlineData("[QuestCash]\nworcer-heirlooms = 35000", "worcer-heirlooms", 35000L, true, null)]
    [InlineData("[QuestCash]\nacademy = 1", "academy", 1L, true, null)] // a first-level quest is in the file here
    [InlineData("[QuestCash]\nworcer-heirlooms = 0", null, null, false, AutopilotSettingsProblemKind.NotAWord)]
    [InlineData("[QuestCash]\nworcer-heirlooms = -5", null, null, false, AutopilotSettingsProblemKind.NotAWord)]
    [InlineData("[QuestCash]\nworcer-heirlooms = lots", null, null, false, AutopilotSettingsProblemKind.NotAWord)]
    [InlineData("[QuestCash]\nworcer-heirlooms = 999999999999", null, null, false, AutopilotSettingsProblemKind.NotAWord)]
    [InlineData("[QuestCash]\nno-such-quest = gate", null, null, false, AutopilotSettingsProblemKind.UnknownQuest)]
    [InlineData("[QuestCash]\nBad_Name = gate", null, null, false, AutopilotSettingsProblemKind.BadQuestName)]
    [InlineData("[QuestCash]\nworcer-heirlooms = gate\nworcer-heirlooms = 5", "worcer-heirlooms", null, true, AutopilotSettingsProblemKind.Duplicate)]
    public void The_quest_cash_section_is_read_written_back_and_reaches_the_run(string text, string? key, long? pyreals, bool held, AutopilotSettingsProblemKind? problem)
    {
        var read = AutopilotSettingsFile.Parse(text, Known, AutopilotSettingsFile.QuestKeys());
        Assert.Equal(problem is null ? [] : [problem.Value], read.Problems.Select(p => p.Kind));
        Assert.Equal(held ? 1 : 0, read.Settings.QuestCash.Count);
        if (held)
        {
            Assert.Equal(pyreals, read.Settings.QuestCash[key!].Pyreals);
            Assert.Equal(pyreals, OwnerFigures.Of(read.Settings).CashOf(key!)!.Value.Pyreals);
            var again = AutopilotSettingsFile.Parse(AutopilotSettingsFile.Write(null, read.Settings), Known, AutopilotSettingsFile.QuestKeys());
            Assert.Empty(again.Problems);
            Assert.Equal(read.Settings.QuestCash, again.Settings.QuestCash);
        }
        else
        {
            Assert.Null(OwnerFigures.Of(read.Settings).CashOf("worcer-heirlooms"));
        }

        Assert.Null(OwnerFigures.Defaults.CashOf("worcer-heirlooms"));
        Assert.False(AutopilotSettingsFile.First().QuestCash.ContainsKey("worcer-heirlooms")); // the first file holds none
        Assert.True(AutopilotSettingsFile.Sprint().QuestCash["worcer-heirlooms"].IsGate); // a fresh climber's file has the gate's
        Assert.Contains("\r\nworcer-heirlooms = gate\r\n", AutopilotSettingsFile.SprintText(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_quest_cash_line_is_edited_and_taken_out_like_any_other()
    {
        var set = AutopilotSettingsFile.Edit(null, "QuestCash", "worcer-heirlooms", "20000", Known, AutopilotSettingsFile.QuestKeys());
        Assert.Null(set.Refusal);
        Assert.Contains("worcer-heirlooms = 20000", set.Text, StringComparison.Ordinal);
        var gone = AutopilotSettingsFile.Edit(set.Text, "QuestCash", "worcer-heirlooms", string.Empty, Known, AutopilotSettingsFile.QuestKeys());
        Assert.DoesNotContain("worcer-heirlooms = 20000", gone.Text, StringComparison.Ordinal);
        Assert.Equal(AutopilotSettingsProblemKind.NotAWord, AutopilotSettingsFile.Edit(null, "QuestCash", "worcer-heirlooms", "many", Known).Refusal);
    }

    [Fact]
    public void A_key_under_an_unknown_section_is_named_as_well_as_the_section()
    {
        var problems = AutopilotSettingsFile.Parse("[Settings]\n[Spells]\ngates = ignore").Problems;
        Assert.Equal([(2, AutopilotSettingsProblemKind.UnknownSection), (3, AutopilotSettingsProblemKind.UnknownSection)], problems.Select(p => (p.Line, p.Kind)));
    }

    [Fact]
    public void Without_the_catalog_any_well_formed_ground_name_is_read()
    {
        Assert.Empty(AutopilotSettingsFile.Parse("[Grounds]\nmoon-base = 1-2\n[Ladder]\n1-2 = moon-base").Problems);
    }

    [Theory]
    [InlineData(OwnerExample, true)]
    [InlineData(AutopilotSettingsFile.Template, false)]
    [InlineData("", false)]
    [InlineData("[Display]\r\npc_window = 800x600\r\nmac_window = 2560x1440\r\npc_ui_scale = 3\r\nmac_ui_scale = 1\r\ngraphics = default\r\n[Settings]\r\nplays_as = other\r\ncheat_free = on\r\nbanks_with_buff_bot = on\r\nendurance_for_coordination = off\r\nlook = none\r\ngates = ignore\r\nrestock = stop\r\nstop_at_level = 80\r\nstop_after_minutes = 90\r\nloot = on\r\nbuff_bot = off\r\npick = rating\r\npotions_max_level = 14\r\npotions_to_carry = 20\r\nrecall_dance = report\r\npress_waits_for_best = on\r\nstart_only_lines = none\r\nloyalty_from_level = none\r\nmelee_defense_from_level = none\r\nlockpick_from_level = none\r\ntaper_keep_with_bot = 650\r\ntaper_keep_self_buffed = 2000\r\ntaper_trip_under = 25\r\nscarab_keep = 50\r\nplatinum_scarab_keep = 100\r\nscarab_town_stop_under = 20\r\nscarab_trip_under = 1\r\nscarab_early_visit_percent = 20\r\ndiamond_scarab_keep = 0\r\nleave_without_mana = off\r\npack_slots_kept_free = 3\r\nsurvival_hold_seconds = 6\r\nsurvival_aside_seconds = 30\r\nindoor_target_band = off\r\nplan_cast_chance = 95\r\nwall_hits = 3\r\nfinish = none\r\nfight_back_cap = none\r\ntrip_wait_seconds = none\r\nkoji_portals = off\r\ntimer_to_level = none\r\nwalk_group = off\r\ndaily_quests = off\r\nvilla_from_level = 50\r\nvilla_stone_hours = 1\r\ngear_keep = on\r\noutfit_armour = off\r\noutfit_outdoor = off\r\ngate_first = off\r\nquest_exit_recall = off\r\nmana_charges_at_once = off\r\nsalvage = off\r\nsalvage_from_level = 1\r\nevery_spell = on\r\nearly_supply_visit = on\r\ntrophy_descent = on\r\nvisit_scrolls = on\r\ngate_scrolls_first = on\r\nhour_load = on\r\nhour_trip = off\r\ntravel_light = on\r\nlight_town_stock = on\r\nself_buff_cutover = on\r\ntown_sale = on\r\nvilla = on\r\nrebuff_margin_seconds = 300\r\nbuff_hard_margin_seconds = 30\r\nbuff_lookahead_margin_seconds = 60\r\nbuff_mana_wait_seconds = 180\r\nbuff_transfer_tries = 8\r\ndefend_forget_seconds = 20\r\ndefend_hold_seconds = 30\r\nloot_walk_seconds = 20\r\nloot_aggro_metres = 6\r\ndrain_until_percent = 75\r\nheal_below_percent = 75\r\nheal_until_percent = 90\r\nheal_kit_chance_percent = 70\r\nwatchdog_recoveries = 2\r\nfight_hold_spot = report\r\nfight_walk_worth = on\r\nfight_life_through = on\r\nfight_survival_mana = off\r\nfight_ignore_line = off\r\ndeath_rebuff = on\r\ndeath_recover_corpse = on\r\ngear_spares = report\r\noutfit_score = on\r\noutfit_search = on\r\noutfit_field = off\r\nhub_gem = on\r\ntravel_aggro = pull\r\nwalk_portal_run = on\r\nhop_use_reach = on\r\nwalk_losing_group = cost\r\nlever_doors = on\r\nbuilding_legs = off\r\nwalk_awareness = own\r\nplayer_rules = on\r\nleave_by_recall = off\r\nexit_portal_cells = closed\r\nplate_crossing = off\r\nvitals_infight_potion = on\r\ntries_before_moving_on = 3\r\n\r\n[Salvage]\r\nperidot = 1, 5\r\nsteel = 8, 10", true)] // no line ending at the end
    [InlineData("; a file's notes\n[Settings]\n" + Who + "gates=check\nrestock = trip\n" + Rest + "[Spells]\nwhatever\n[Grounds]\ntusker-armory = maybe\n" + SalvageRest + DisplayRest, true)] // bad lines stay as written
    public void Writing_the_values_read_gives_back_the_text_but_for_missing_keys(string text, bool settingsComplete)
    {
        var read = AutopilotSettingsFile.Parse(text);
        var written = AutopilotSettingsFile.Write(text, read.Settings);
        if (settingsComplete)
        {
            Assert.Equal(text, written);
        }

        // Written once, the text is a fixed point, and it reads back the same values.
        Assert.Equal(written, AutopilotSettingsFile.Write(written, AutopilotSettingsFile.Parse(written).Settings));
        AssertSame(read.Settings, AutopilotSettingsFile.Parse(written).Settings);
    }

    [Fact]
    public void A_changed_value_keeps_the_key_s_spelling_the_spacing_and_the_comment()
    {
        var read = AutopilotSettingsFile.Parse(OwnerExample);
        read.Settings.Gates = AutopilotGates.Ignore;
        read.Settings.SetWord("tusker-armory", AutopilotGroundUse.Never);
        read.Settings.SetRange("tusker-holding", 60, 80);
        var written = AutopilotSettingsFile.Write(OwnerExample, read.Settings);
        Assert.Equal(
            OwnerExample
                .Replace("gates = check            ;", "gates = ignore            ;", StringComparison.Ordinal)
                .Replace("tusker-armory = 50-80", "tusker-armory = never", StringComparison.Ordinal)
                .Replace("tusker-holding = 50-80", "tusker-holding = 60-80", StringComparison.Ordinal),
            written);
    }

    [Fact]
    public void New_keys_go_at_their_section_s_end_and_a_removed_key_s_line_goes()
    {
        var read = AutopilotSettingsFile.Parse(OwnerExample);
        read.Settings.SetRange("tusker-quarters", 81, 126);
        read.Settings.Grounds.Remove("tusker-holding");
        read.Settings.Items.Remove("Some Junk Item");
        read.Settings.Items["Other Item"] = AutopilotItemKeep.Drop;
        var written = AutopilotSettingsFile.Write(OwnerExample, read.Settings);
        Assert.Equal(
            OwnerExample
                .Replace("tusker-holding = 50-80   ; the Armory's alternate\n", "tusker-quarters = 81-126\n", StringComparison.Ordinal)
                .Replace("Some Junk Item = DROP\n", "Other Item = DROP\n", StringComparison.Ordinal),
            written);
    }

    [Fact]
    public void A_missing_section_and_its_keys_are_added_at_the_end_and_a_header_s_comments_stay_above_new_keys()
    {
        var settings = new AutopilotSettings();
        settings.Items["Junk"] = AutopilotItemKeep.Drop;
        settings.Grounds["tusker-armory"] = AutopilotGroundUse.Auto;
        var written = AutopilotSettingsFile.Write("[Settings]\n" + Who + "gates = check\nrestock = trip\n" + Rest + "\n[Grounds]\n; my note\n\n; the end\n", settings);
        Assert.Equal("[Settings]\n" + Who + "gates = check\nrestock = trip\n" + Rest + "\n[Grounds]\n; my note\ntusker-armory = auto\n\n; the end\n\n[Items]\nJunk = DROP\n" + SalvageRest + DisplayRest, written);
    }

    [Fact]
    public void A_new_file_is_the_template_with_the_keys_under_each_section_s_notes()
    {
        var settings = new AutopilotSettings();
        settings.Grounds["tusker-armory"] = AutopilotGroundUse.Auto;
        var written = AutopilotSettingsFile.Write(null, settings);
        Assert.StartsWith("; Lifestone autopilot settings", written, StringComparison.Ordinal);
        Assert.Contains("are read when the game starts.\r\nplays_as = other\r\ncheat_free = on\r\nbanks_with_buff_bot = on\r\nendurance_for_coordination = off\r\nlook = none\r\ngates = check\r\nrestock = trip\r\nstop_at_level = none\r\nstop_after_minutes = none\r\nloot = off\r\nbuff_bot = on\r\npick = rating\r\npotions_max_level = 14\r\npotions_to_carry = 20\r\nrecall_dance = on\r\npress_waits_for_best = on\r\nstart_only_lines = none\r\nloyalty_from_level = none\r\nmelee_defense_from_level = none\r\nlockpick_from_level = none\r\ntaper_keep_with_bot = 650\r\ntaper_keep_self_buffed = 2000\r\ntaper_trip_under = 25\r\nscarab_keep = 50\r\nplatinum_scarab_keep = 100\r\nscarab_town_stop_under = 20\r\nscarab_trip_under = 1\r\nscarab_early_visit_percent = 20\r\ndiamond_scarab_keep = 0\r\nleave_without_mana = off\r\npack_slots_kept_free = 3\r\nsurvival_hold_seconds = 6\r\nsurvival_aside_seconds = 30\r\nindoor_target_band = off\r\nplan_cast_chance = 95\r\nwall_hits = 3\r\nfinish = none\r\nfight_back_cap = none\r\ntrip_wait_seconds = none\r\nkoji_portals = off\r\ntimer_to_level = none\r\nwalk_group = off\r\ndaily_quests = off\r\nvilla_from_level = 50\r\nvilla_stone_hours = 1\r\ngear_keep = on\r\noutfit_armour = off\r\noutfit_outdoor = off\r\ngate_first = off\r\nquest_exit_recall = off\r\nmana_charges_at_once = off\r\nsalvage = off\r\nsalvage_from_level = 1\r\nevery_spell = on\r\nearly_supply_visit = on\r\ntrophy_descent = on\r\nvisit_scrolls = on\r\ngate_scrolls_first = on\r\nhour_load = on\r\nhour_trip = off\r\ntravel_light = on\r\nlight_town_stock = on\r\nself_buff_cutover = on\r\ntown_sale = on\r\nvilla = on\r\nrebuff_margin_seconds = 300\r\nbuff_hard_margin_seconds = 30\r\nbuff_lookahead_margin_seconds = 60\r\nbuff_mana_wait_seconds = 180\r\nbuff_transfer_tries = 8\r\ndefend_forget_seconds = 20\r\ndefend_hold_seconds = 30\r\nloot_walk_seconds = 20\r\nloot_aggro_metres = 6\r\ndrain_until_percent = 75\r\nheal_below_percent = 75\r\nheal_until_percent = 90\r\nheal_kit_chance_percent = 70\r\nwatchdog_recoveries = 2\r\nfight_hold_spot = report\r\nfight_walk_worth = on\r\nfight_life_through = on\r\nfight_survival_mana = off\r\nfight_ignore_line = off\r\ndeath_rebuff = on\r\ndeath_recover_corpse = on\r\ngear_spares = report\r\noutfit_score = on\r\noutfit_search = on\r\noutfit_field = off\r\nhub_gem = on\r\ntravel_aggro = pull\r\nwalk_portal_run = on\r\nhop_use_reach = on\r\nwalk_losing_group = cost\r\nlever_doors = on\r\nbuilding_legs = off\r\nwalk_awareness = own\r\nplayer_rules = on\r\nleave_by_recall = off\r\nexit_portal_cells = closed\r\nplate_crossing = off\r\nvitals_infight_potion = on\r\ntries_before_moving_on = 3\r\n\r\n[Grounds]", written, StringComparison.Ordinal);
        Assert.EndsWith("VeryHigh draw distance).\r\npc_window = 1920x1080\r\nmac_window = fullscreen\r\npc_ui_scale = 1\r\nmac_ui_scale = 2\r\ngraphics = high\r\n", written, StringComparison.Ordinal);
        Assert.Contains("written here at the next save.\r\ntusker-armory = auto\r\n\r\n[Items]", written, StringComparison.Ordinal);
        Assert.DoesNotContain("[Ladder]", written, StringComparison.Ordinal);
        Assert.Empty(AutopilotSettingsFile.Parse(written).Problems);
    }

    /// <summary>The table of keys (<c>AutopilotSettingsFile.Table.cs</c>): each row's default is a value the reader takes, its note and its line are in a new file, and the line reads back.</summary>
    [Fact]
    public void Every_row_of_the_table_is_in_the_template_and_its_default_reads_back()
    {
        var defaults = new AutopilotSettings();
        var written = AutopilotSettingsFile.Write(null, defaults);
        var again = AutopilotSettingsFile.Parse(written);
        Assert.Empty(again.Problems);
        Assert.All(AutopilotSettingsFile.SettingRows.Concat(AutopilotSettingsFile.DisplayRows), row =>
        {
            var text = row.Value.Text(defaults);
            Assert.Equal(text, row.Value.Read(row.Key, text).Canonical);
            Assert.Contains(row.Key.Replace("pc_", string.Empty, StringComparison.Ordinal).Replace("mac_", string.Empty, StringComparison.Ordinal), row.Help, StringComparison.Ordinal); // its own note, not another row's
            Assert.Contains(row.Help, AutopilotSettingsFile.Template, StringComparison.Ordinal);
            Assert.Contains($"\r\n{row.Key} = {text}\r\n", written, StringComparison.Ordinal);
            Assert.Equal(text, AutopilotSettingsFile.SettingText(again.Settings, row.Key));
        });

        // Template's note of the keys read at the start names the [Settings] rows so marked.
        var atStart = AutopilotSettingsFile.SettingRows.Where(r => r.AtStart).Select(r => r.Key).ToList();
        Assert.Contains($"\r\n; {string.Join(", ", atStart.SkipLast(1))} and {atStart[^1]} are read when the game starts.\r\n", AutopilotSettingsFile.Template, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("ground")]
    [InlineData("item=")]
    [InlineData("item[")]
    [InlineData("range")]
    [InlineData("range0")]
    [InlineData("count")]
    public void Writing_a_value_the_file_cannot_hold_fails_by_name(string what)
    {
        var s = new AutopilotSettings();
        switch (what)
        {
            case "ground": s.Grounds["Tusker Armory"] = AutopilotGroundUse.Auto; break;
            case "item=": s.Items["a=b"] = AutopilotItemKeep.Drop; break;
            case "item[": s.Items["[x]"] = AutopilotItemKeep.Drop; break;
            case "range": s.SetRange("tusker-armory", 5, 4); break;
            case "range0": s.SetRange("tusker-armory", 0, 4); break;
            default: s.PotionsToCarry = -1; break;
        }

        Assert.Throws<ArgumentException>(() => AutopilotSettingsFile.Write(null, s));
    }

    [Fact]
    public void The_file_is_named_for_the_character_beside_the_preferences()
    {
        Assert.Equal("Autopilot-Dora.ini", AutopilotSettingsFile.FileName("Dora"));
        Assert.Equal("Autopilot-Lifestone Smoke.ini", AutopilotSettingsFile.FileName("Lifestone Smoke"));
        Assert.Equal("Autopilot-a_b.ini", AutopilotSettingsFile.FileName("a:b"));
    }

    [Fact]
    public void The_first_file_is_today_s_ladder_every_ground_and_the_component_drops()
    {
        var ladder = LadderLoader.WarMage;
        var catalog = GroundCatalog.All.Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        var text = AutopilotSettingsFile.Write(null, AutopilotSettingsFile.First());
        var read = AutopilotSettingsFile.Parse(text, catalog);
        Assert.Empty(read.Problems);
        var s = read.Settings;
        Assert.Equal((AutopilotGates.Check, AutopilotRestock.Trip), (s.Gates, s.Restock));

        // The ranges make one band per ground rung, its ground then its alternates that have a profile, in the ladder's order.
        var rungs = ladder.Rungs.Where(r => r.Kind == LadderRungKind.Ground && r.GroundKey is not null && !r.Pending).ToList();
        Assert.Equal(
            rungs.Select(r => (r.Band.From, r.Band.To, string.Join(",", new[] { r.GroundKey! }.Concat(r.Alternates.Where(a => !a.Pending).Select(a => a.GroundKey))))),
            s.Ladder.Select(b => (b.From, b.To, string.Join(",", b.Grounds))));
        Assert.All(ladder.Rungs.Except(rungs), r => Assert.True(r.Kind == LadderRungKind.Quest || r.Pending, r.Key)); // only quest or pending rungs are left out

        // [Grounds]: every ground of the catalog; the ladder's have the levels of the rungs that name them and come first, every other one command.
        Assert.Equal(catalog.Order(StringComparer.Ordinal), s.Grounds.Keys.Order(StringComparer.Ordinal));
        var onLadder = s.Ladder.SelectMany(b => b.Grounds).ToHashSet(StringComparer.Ordinal);
        Assert.All(s.Grounds, g => Assert.Equal(onLadder.Contains(g.Key) ? AutopilotGroundUse.Auto : AutopilotGroundUse.Command, g.Value));
        Assert.Equal(onLadder.Order(StringComparer.Ordinal), s.Grounds.Keys.Take(onLadder.Count).Order(StringComparer.Ordinal));
        Assert.Equal((new AutopilotLevelRange(40, 126), new AutopilotLevelRange(50, 126), new AutopilotLevelRange(5, 9)), (s.RangeOf("tusker-quarters"), s.RangeOf("tusker-armory"), s.RangeOf("holtburg-outskirts")));
        Assert.Contains(AutopilotGroundUse.Command, s.Grounds.Values);

        // [Items]: the component list, every one DROP.
        Assert.Equal<IEnumerable<string>>(AutopilotComponentDrops.Names, s.Items.Keys);
        Assert.All(s.Items.Values, v => Assert.Equal(AutopilotItemKeep.Drop, v));
    }

    [Fact]
    public void The_component_drops_are_every_component_but_scarabs_scarab_peas_and_prismatic_tapers()
    {
        var names = AutopilotComponentDrops.Names;
        Assert.Equal(145, names.Count); // the SELECT in component-drops.json's sources.names: 152 rows, less Chorizite and the six scarab peas, which the owner kept
        Assert.DoesNotContain("Chorizite", names);
        Assert.DoesNotContain(names, n => n is "Copper Pea" or "Gold Pea" or "Iron Pea" or "Lead Pea" or "Pyreal Pea" or "Silver Pea"); // recipes 1720 to 1725: 20 scarabs each
        Assert.Equal(names.Count, names.Distinct(StringComparer.Ordinal).Count());
        Assert.DoesNotContain(names, n => n.Contains("Scarab", StringComparison.OrdinalIgnoreCase) || n.StartsWith("Prismatic Taper", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("Pink Taper", names);
        Assert.Contains("Hawthorn", names);
    }

    /// <summary>
    /// An old file with a <c>[Ladder]</c> section (Qwinnie's before the ranges: every ladder ground <c>auto</c>, the bands to 80) is read once: the bands become ground ranges that make the same bands, the section goes, and
    /// the result reads with no problem and converts no more.
    /// </summary>
    [Fact]
    public void Qwinnies_speed_run_keeps_planned_scrolls_extra_tapers_and_optional_crag_visits()
    {
        var sprint = AutopilotSettingsFile.Sprint();
        Assert.False(sprint.EverySpell);
        Assert.True(sprint.GateScrollsFirst);
        Assert.True(sprint.VisitScrolls);
        Assert.Equal(750, sprint.TaperKeepWithBot);
        Assert.Equal(2000, sprint.TaperKeepSelfBuffed);
        Assert.Equal(25, sprint.TaperTripUnder);
        Assert.Equal(AutopilotQuestUse.Command, sprint.Quests["oorjit-crystalline-wisp-kill-task"]);
        foreach (var key in new[] { "crystalline-crag", "crystalline-portal-70" })
        {
            Assert.Equal(AutopilotGroundUse.Command, sprint.Grounds[key]);
            Assert.Equal(sprint.LootLines["tusker-armory"], sprint.LootLines[key]);
        }
    }

    [Fact]
    public void An_old_ladder_section_is_turned_into_ground_ranges_and_taken_out()
    {
        var catalog = GroundCatalog.All.Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        var sprint = AutopilotSettingsFile.Sprint();
        var old = AutopilotSettingsFile.SprintText().Replace("\r\n", "\n", StringComparison.Ordinal);
        foreach (var (key, range) in sprint.Ranges)
        {
            old = old.Replace($"\n{key} = {range}\n", $"\n{key} = auto\n", StringComparison.Ordinal);
        }

        old = old.Replace("\n[Items]", "\n[Ladder]\n" + string.Concat(sprint.Ladder.Select(b => $"{b.From}-{b.To} = {string.Join(", ", b.Grounds)}\n")) + "\n[Items]", StringComparison.Ordinal);
        Assert.Empty(AutopilotSettingsFile.Parse(old, catalog).Settings.Ranges);

        var converted = AutopilotSettingsFile.ConvertLadder(old, catalog, "Autopilot-Qwinnie.ini");

        Assert.NotNull(converted);
        Assert.DoesNotContain("[Ladder]", converted.Text, StringComparison.Ordinal);
        Assert.StartsWith("[Ladder] in Autopilot-Qwinnie.ini is read once and turned into ground ranges in [Grounds] (holtburg-redoubt = 5-9, holtburg-outskirts = 5-9,", Assert.Single(converted.Notes), StringComparison.Ordinal);
        var read = AutopilotSettingsFile.Parse(converted.Text, catalog);
        Assert.Empty(read.Problems);
        AssertSame(sprint, read.Settings);
        Assert.Null(AutopilotSettingsFile.ConvertLadder(converted.Text, catalog, "Autopilot-Qwinnie.ini"));
        Assert.Null(AutopilotSettingsFile.ConvertLadder(AutopilotSettingsFile.SprintText(), catalog, "Autopilot-Qwinnie.ini"));
    }

    /// <summary>A ground the old bands name that is not <c>auto</c> in <c>[Grounds]</c> keeps its word and gets no range, and the note says the bands the ranges make instead.</summary>
    [Fact]
    public void An_old_band_ground_that_is_not_auto_keeps_its_word()
    {
        var old = "[Grounds]\ntusker-armory = auto\ntusker-quarters = never\n\n[Ladder]\n50-80 = tusker-armory, tusker-holding, tusker-quarters\n\n[Items]\nSome Junk Item = DROP\n";

        var converted = AutopilotSettingsFile.ConvertLadder(old, Known, "Autopilot-Test.ini")!;

        Assert.Equal("[Grounds]\ntusker-quarters = never\ntusker-armory = 50-80\n\n[Items]\nSome Junk Item = DROP\n\n[Settings]\n" + Who + "gates = check\nrestock = trip\n" + Rest + SalvageRest + DisplayRest, converted.Text); // a missing section is added at the end
        Assert.Contains(converted.Notes, n => n.StartsWith("tusker-holding is command in [Grounds]: kept command", StringComparison.Ordinal));
        Assert.Contains(converted.Notes, n => n.StartsWith("tusker-quarters is never in [Grounds]: kept never", StringComparison.Ordinal));
        Assert.Equal(["tusker-armory"], Assert.Single(AutopilotSettingsFile.Parse(converted.Text, Known).Settings.Ladder).Grounds);
    }

    private static void AssertSame(AutopilotSettings expected, AutopilotSettings actual)
    {
        Assert.Equal((expected.Gates, expected.Restock), (actual.Gates, actual.Restock));
        Assert.Equal(AutopilotSettingsFile.SettingKeys.Concat(AutopilotSettingsFile.DisplayKeys).Select(k => AutopilotSettingsFile.SettingText(expected, k)), AutopilotSettingsFile.SettingKeys.Concat(AutopilotSettingsFile.DisplayKeys).Select(k => AutopilotSettingsFile.SettingText(actual, k)));
        Assert.Equal(expected.Grounds.Keys.Order(StringComparer.Ordinal), actual.Grounds.Keys.Order(StringComparer.Ordinal));
        Assert.All(expected.Grounds, g => Assert.Equal((g.Value, expected.RangeOf(g.Key)), (actual.GroundUse(g.Key), actual.RangeOf(g.Key))));
        Assert.Equal(expected.Ladder.Select(b => (b.From, b.To, string.Join(",", b.Grounds))), actual.Ladder.Select(b => (b.From, b.To, string.Join(",", b.Grounds))));
        Assert.Equal(expected.Items, actual.Items);
    }
}
