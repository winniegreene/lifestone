using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Vitals;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

public sealed class AutopilotReloadTests(ITestOutputHelper output)
{
    private const string File = "Autopilot-Alternate.ini";
    private const string Legacy = "[Settings]\nplays_as = climber\ncheat_free = on\nbanks_with_buff_bot = on\nopener_tries = 4\n";
    private const string Collection = "salvage = on\nsalvage_from_level = 40\nmelee_defense_from_level = 80\nlockpick_from_level = 110\n[Salvage]\nsteel = 8, 16\nperidot = off\n";

    internal static AutopilotSettingsLive Open(string initial, Func<string?> read, IReadOnlySet<string>? launch = null)
    {
        var catalog = GroundCatalog.All.Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        AutopilotGroundRules Build(AutopilotSettings settings) => AutopilotGroundRules.Of(File, settings);
        return new(File, read, _ => Assert.Fail("A local reload must not write the file"), catalog, Build, Build(AutopilotSettingsFile.Parse(initial, catalog).Settings)) { LaunchOptions = launch };
    }

    [Fact]
    public void A_legacy_profile_picks_up_collection_and_training_in_a_quiet_hunt_without_a_new_job()
    {
        // The den job's legacy file predates the role and salvage sections.
        const string denProfile = "[Settings]\nrestock = trip\nopener_tries = 4\n";
        var text = denProfile;
        var live = Open(text, () => text);
        var world = new ApWorld(Den, output, sidePacks: 3);
        world.OwnKit();
        var options = new AutopilotOptions().WithSettings(live);
        var scenario = world.Autopilot(options);
        var messages = new List<string>();
        live.Reloaded += messages.Add;
        world.Run(scenario, a => a.State == AutopilotState.Fight);
        Assert.Equal(AutopilotState.Fight, scenario.State);
        var state = world.Trip.View.State;
        var goals = SalvageGoals.For(state);
        Assert.False(goals.Acting);
        Assert.Null(state.OwnerFigures.MeleeDefenseFromLevel);
        world.Level(81);
        text += Collection + "[Loot]\nsmallest_coin_pile = 77\n";
        var preview = live.Reload(preview: true);
        Assert.Contains(preview, l => l.Contains("melee_defense_from_level", StringComparison.Ordinal));
        Assert.Contains(preview, l => l.Contains("[Salvage] steel", StringComparison.Ordinal));
        Assert.Equal(0, live.Revision);
        Assert.Contains("queued", live.Reload(preview: false)[0], StringComparison.Ordinal);
        Assert.Null(state.OwnerFigures.MeleeDefenseFromLevel);
        Assert.False(goals.Acting);
        text = denProfile; // editing again cannot alter the approved snapshot
        world.Run(scenario, _ => live.ReadRevision == 1, frames: 100);
        Assert.Equal(1, live.ReadRevision);
        Assert.Equal(AutopilotState.Fight, scenario.State);
        Assert.Equal(80, state.OwnerFigures.MeleeDefenseFromLevel);
        Assert.Equal(110, state.OwnerFigures.LockpickFromLevel);
        Assert.Equal(77, state.Policy.LootFloors!.SmallestCoinPile);
        Assert.True(goals.Acting);
        Assert.Equal(new SalvageWant(8, 16), Assert.Single(goals.Wants).Value);
        Assert.Contains(messages, l => l.Contains($"applied {File} revision 1", StringComparison.Ordinal));
        Assert.Contains("queued", live.Reload(preview: false)[0], StringComparison.Ordinal);
        world.Run(scenario, _ => live.ReadRevision == 2, frames: 100);
        Assert.Equal(2, live.ReadRevision);
        Assert.False(goals.Acting);
        Assert.Null(state.OwnerFigures.MeleeDefenseFromLevel);
    }

    [Fact]
    public void Live_tuning_updates_the_current_run_and_its_next_stations_and_can_be_reversed()
    {
        const string start = "[Settings]\nloot = on\noutfit_score = on\ngear_spares = on\n";
        var text = start;
        var live = Open(start, () => text);
        var options = new AutopilotOptions().WithSettings(live);
        var world = new ApWorld(Den, output, sidePacks: 3);
        world.OwnKit();
        var context = world.Context();
        var scenario = new AutopilotScenario(options, world.Factory, context);
        world.Run(scenario, a => a.State == AutopilotState.Fight);
        text = """
            [Settings]
            loot = off
            loot_walk_seconds = 17
            loot_aggro_metres = 9
            travel_light = off
            outfit_score = off
            gear_spares = off
            visit_scrolls = off
            light_town_stock = off
            mana_charges_at_once = on
            rebuff_margin_seconds = 179
            buff_transfer_tries = 4
            heal_below_percent = 83
            heal_until_percent = 76
            heal_kit_chance_percent = 81
            stop_after_minutes = 87
            stop_at_level = 92
            """;
        Assert.Contains("queued", live.Reload(false)[0], StringComparison.Ordinal);
        Assert.True(options.TravelLight);
        world.Run(scenario, _ => live.ReadRevision == 1, frames: 100);
        Assert.Equal(1, live.ReadRevision);
        Assert.Equal(AutopilotState.Fight, scenario.State);
        var state = world.Trip.View.State;
        Assert.False(ReserveGear.For(state).TravelLight);
        Assert.Equal(GearJudgeMode.Off, OutfitScoreDesk.For(state).Mode);
        Assert.Equal(GearJudgeMode.Off, options.GearSpares);
        Assert.False(context.Facts.LightTownStock);
        Assert.False(context.Facts.VisitScrolls);
        Assert.True(options.ManaChargesAtOnce);
        Assert.Equal(179, context.Facts.Buff.RebuffMarginSeconds);
        Assert.Equal(4, context.Facts.Buff.TransferTries);
        Assert.Null(context.Facts.KillLoot);
        Assert.Equal(17, context.Facts.CombatOptions.LootWalkSeconds);
        Assert.Equal(9, context.Facts.CombatOptions.LootAggroMetres);
        Assert.Equal(87, options.Minutes);
        Assert.Equal(92, options.Level);
        var recovery = live.Tuning!.Apply(new VitalsOptions()).Recovery;
        Assert.Equal(83, recovery.BelowPercent);
        Assert.Equal(83, recovery.UntilPercent);
        Assert.Equal(0.81, recovery.Chance, 4);
        text = start;
        live.Reload(false);
        world.Run(scenario, _ => live.ReadRevision == 2, frames: 100);
        Assert.Equal(2, live.ReadRevision);
        Assert.True(ReserveGear.For(state).TravelLight);
        Assert.True(options.LootOn);
        Assert.NotNull(context.Facts.KillLoot);
        Assert.Equal(0, options.Minutes);
        Assert.Equal(0, options.Level);
    }

    [Fact]
    public void Changing_the_minutes_limit_counts_elapsed_time_before_and_after_a_handoff()
    {
        var text = Legacy;
        var live = Open(Legacy, () => text);
        var options = new AutopilotOptions().WithSettings(live);
        var carry = new AutopilotCarry(1, new(), new(), 600);
        var run = carry.Remaining(options);
        text += "stop_after_minutes = 17\n";
        live.Reload(false);
        Assert.NotNull(live.TakeChange(new RecordingLogSink(), "test"));
        Assert.Equal(7, run.Minutes);
        Assert.Equal(17, options.Minutes);
        Assert.Equal(7, carry.Remaining(options).Minutes);
        text = Legacy + "stop_after_minutes = none\n";
        live.Reload(false);
        Assert.NotNull(live.TakeChange(new RecordingLogSink(), "test"));
        Assert.Equal(0, run.Minutes);
    }

    [Fact]
    public void A_launch_override_wins_while_an_unrelated_value_updates()
    {
        var live = Open(Legacy, () => Legacy + "stop_at_level = 91\nloot = on\n", new HashSet<string> { AutopilotDisplay.LevelOption });
        var options = new AutopilotOptions { Level = 75, LootOn = false }.WithSettings(live);
        Assert.Contains(live.Reload(false), line => line.Contains("Launch override: --autopilot-level", StringComparison.Ordinal));
        Assert.NotNull(live.TakeChange(new RecordingLogSink(), "test"));
        Assert.Equal(75, options.Level);
        Assert.True(options.LootOn);
    }

    [Fact]
    public void A_climber_applies_the_saved_profile_on_the_first_decision_without_starting_a_new_job()
    {
        var live = Open(Legacy, () => Legacy + Collection.Replace("8, 16", "8, 16, 6", StringComparison.Ordinal) + "white sapphire = 4, 9\ngreen garnet = 8, 6, 2\n");
        var world = new ApWorld(Den, output);
        world.Level(81);
        var scenario = world.Autopilot(new AutopilotOptions().WithSettings(live));
        live.Reload(preview: false);
        world.Run(scenario, _ => live.ReadRevision == 1, frames: 5);
        var state = world.Trip.View.State;
        Assert.True(state.Policy.CheatFree);
        Assert.True(state.Policy.BanksWithBuffBot);
        Assert.True(SalvageGoals.For(state).Acting);
        Assert.Equal(new SalvageWant(8, 16, 6), SalvageGoals.For(state).Wants[64]);
        Assert.Equal(new SalvageWant(8, 6, 2), SalvageGoals.For(state).Wants[23]);
        Assert.Equal(new SalvageWant(4, 9), SalvageGoals.For(state).Wants[SalvageMaterials.ByName("White Sapphire")!.Id]);
        Assert.Equal(80, state.OwnerFigures.MeleeDefenseFromLevel);
    }

    [Fact]
    public void Mixed_edits_keep_identity_and_pairing_but_change_the_stop_level()
    {
        var text = Legacy.Replace("= on", "= off", StringComparison.Ordinal) + "stop_at_level = 90\ngates = ignore\n" + Collection;
        var live = Open(Legacy, () => text);
        var options = new AutopilotOptions().WithSettings(live);
        var lines = live.Reload(preview: false);
        Assert.Equal(2, lines.Count(l => l.StartsWith("Next launch:", StringComparison.Ordinal)));
        Assert.False(options.RungHoldsReportOnly);
        var applied = live.TakeChange(new RecordingLogSink(), "test")!;
        Assert.True(options.RungHoldsReportOnly);
        Assert.True(applied.Policy.CheatFree);
        Assert.True(applied.Policy.BanksWithBuffBot);
        Assert.Equal(90, applied.Settings.StopAtLevel);
        Assert.Equal(90, options.Level);
        Assert.Equal(80, applied.Settings.MeleeDefenseFromLevel);
        Assert.Equal(2, live.Reload(preview: true).Count(l => l.StartsWith("Next launch:", StringComparison.Ordinal)));
        Assert.Contains("No live changes", live.Reload(preview: false)[0], StringComparison.Ordinal);
        Assert.Equal(1, live.Revision);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("; a comment = not a setting\n[Settings]\n")]
    [InlineData("[Settings]\nsalvage = on\nmelee_defense_from_level = oops")]
    [InlineData("[Settings]\nlockpick_from_level = 0")]
    [InlineData("[Settings]\nsalvage = on\nsalvage = off")]
    [InlineData("[Grounds]\nno-such-ground = auto")]
    [InlineData("[Salvage]\nsteel = 8, 16\nperidot = broken")]
    public void Invalid_disk_edits_leave_both_the_active_and_the_queued_settings_intact(string? invalid)
    {
        string? text = Legacy + Collection;
        var live = Open(Legacy, () => text);
        var active = live.Rules;
        live.Reload(preview: false);
        text = invalid;
        var answer = live.Reload(preview: false);
        Assert.Contains("No changes made", answer[0], StringComparison.Ordinal);
        Assert.Equal((1L, 0L), (live.Revision, live.ReadRevision));
        Assert.Same(active, live.Rules);
        var log = new RecordingLogSink();
        Assert.Equal(80, live.TakeChange(log, "test")!.Settings.MeleeDefenseFromLevel);
        Assert.Null(live.TakeChange(log, "test"));
    }

    [Fact]
    public void A_locked_file_and_a_mistyped_line_report_the_problem_and_never_reset_to_defaults()
    {
        var live = Open(Legacy, () => throw new IOException("file busy"));
        Assert.Contains("file busy", live.Reload(preview: false)[0], StringComparison.Ordinal);
        live = Open(Legacy, () => "[Settings]\nsalvage = oops");
        Assert.Contains(live.Reload(preview: false), line => line.Contains("line 2", StringComparison.Ordinal));
        Assert.Equal(0, live.Revision);
    }

    [Fact]
    public void Preview_handles_a_mistyped_range_end_without_visiting_every_level()
    {
        var settings = AutopilotSettingsFile.Parse("[Grounds]\ntusker-holding = 1-2147483647").Settings;
        Assert.Equal(int.MaxValue, Assert.Single(settings.Ladder).To);
    }

    [Fact]
    public void A_range_that_cuts_a_rung_refuses_the_whole_reload()
    {
        var live = Open(Legacy, () => Legacy + Collection + "[Grounds]\ntusker-holding = 60-126");
        Assert.Contains(live.Reload(preview: false), line => line.Contains("cuts the rung", StringComparison.Ordinal));
        Assert.Equal(0, live.Revision);
    }

    [Fact]
    public void A_quest_start_request_waits_while_the_rest_of_the_profile_changes()
    {
        const string start = Legacy + "[Quests]\natlan-wand = off\n";
        var live = Open(start, () => Legacy + Collection + "[Quests]\natlan-wand = now\n");
        var lines = live.Reload(preview: false);
        Assert.Contains(lines, l => l.StartsWith("Next launch: [Quests] atlan-wand", StringComparison.Ordinal));
        var rules = live.TakeChange(new RecordingLogSink(), "test")!;
        Assert.Equal(AutopilotQuestUse.Off, rules.QuestUse("atlan-wand", 80));
        Assert.Empty(rules.Settings.QuestsNow);
        Assert.Equal(80, rules.Settings.MeleeDefenseFromLevel);
    }

    [Fact]
    public void A_ground_can_be_enabled_again_without_releasing_another_hold()
    {
        const string ground = "tusker-armory";
        var text = AutopilotSettingsFile.SprintText();
        var live = Open(text, () => text);
        var holds = new ApproachHolds();
        holds.NoteLaunch("other", "launch switch");
        var log = new RecordingLogSink();
        var original = text;
        text = AutopilotSettingsFile.Edit(text, "Grounds", ground, "never", null).Text!;
        live.Reload(preview: false);
        live.TakeChange(log, "test")!.NoteHolds(holds);
        Assert.True(holds.IsHeld(ground));
        holds.GiveUp(ground, "retreat");
        text = original;
        live.Reload(preview: false);
        live.TakeChange(log, "test")!.NoteHolds(holds);
        Assert.Null(holds.LaunchHeldOf(ground));
        Assert.Equal("retreat", holds.GivenUpOf(ground));
        Assert.True(holds.IsHeld("other"));
    }
}
