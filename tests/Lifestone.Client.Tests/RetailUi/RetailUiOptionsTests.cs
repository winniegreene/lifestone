using Lifestone.Client.Options;
using Lifestone.Client.RetailUi;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Flow;

namespace Lifestone.Client.Tests.RetailUi;

/// <summary>The Retail UI option group (docs/retail-ui.md §15) and its parser.</summary>
public sealed class RetailUiOptionsTests
{
    [Fact]
    public void Defaults_leave_the_retail_ui_off_so_the_explore_scene_is_unchanged()
    {
        var o = RetailUiOptions.Parse([]);
        Assert.Equal(RetailUiMode.Off, o.Mode);
        Assert.False(o.Enabled);
        Assert.Null(o.ScaleOverride);
        Assert.Null(o.StartMode);
        Assert.Null(o.FramesDirectory);
        Assert.False(o.UiOnly);
        Assert.Equal(UiRetailGlitches.None, o.Glitches);
        Assert.False(o.RetailDisconnect);
        Assert.Empty(o.Errors);
    }

    [Theory]
    [InlineData("--retail-ui=standin", RetailUiMode.StandIn)]
    [InlineData("--retail-ui=off", RetailUiMode.Off)]
    public void The_mode_reads_off_and_standin(string argument, RetailUiMode expected) =>
        Assert.Equal(expected, RetailUiOptions.Parse([argument]).Mode);

    [Fact]
    public void A_bad_mode_is_reported_and_the_ui_stays_off()
    {
        var o = RetailUiOptions.Parse(["--retail-ui=on"]);
        Assert.Equal(RetailUiMode.Off, o.Mode);
        Assert.Contains("standin", Assert.Single(o.Errors), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("--ui-scale=1", 1)]
    [InlineData("--ui-scale=16", 16)]
    public void The_scale_override_is_a_whole_number_from_one_to_sixteen(string argument, int expected) =>
        Assert.Equal(expected, RetailUiOptions.Parse([argument]).ScaleOverride);

    [Theory]
    [InlineData("--ui-scale=0")]
    [InlineData("--ui-scale=17")]
    [InlineData("--ui-scale=1.5")]
    [InlineData("--ui-scale=big")]
    [InlineData("--ui-scale")]
    public void A_bad_scale_is_reported_and_keeps_the_rule(string argument)
    {
        var o = RetailUiOptions.Parse([argument]);
        Assert.Null(o.ScaleOverride);
        Assert.Single(o.Errors);
    }

    [Theory]
    [InlineData("datapatch", UiModes.DataPatch)]
    [InlineData("intro", UiModes.Intro)]
    [InlineData("charmanage", UiModes.CharacterManagement)]
    [InlineData("game", UiModes.GamePlay)]
    [InlineData("epilogue", UiModes.Epilogue)]
    [InlineData("disconnected", UiModes.Disconnected)]
    [InlineData("chargen", UiModes.CharGen)]
    [InlineData("credits", UiModes.Credits)]
    public void Every_screen_name_starts_its_mode_and_implies_the_stand_in_ui(string name, uint mode)
    {
        var o = RetailUiOptions.Parse([$"--retail-ui-start={name}"]);
        Assert.Equal(mode, o.StartMode);
        Assert.Equal(RetailUiMode.StandIn, o.Mode);
        Assert.Empty(o.Errors);
    }

    [Fact]
    public void The_screen_names_cover_the_eight_modes_once_each()
    {
        Assert.Equal(UiModes.RetailOrder.Order(), RetailUiOptions.Screens.Select(s => s.Mode).Order());
        Assert.Equal(RetailUiOptions.Screens.Count, RetailUiOptions.Screens.Select(s => s.Name).Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void A_bad_start_screen_is_reported_with_the_choices()
    {
        var o = RetailUiOptions.Parse(["--retail-ui=standin", "--retail-ui-start=login"]);
        Assert.Null(o.StartMode);
        Assert.Contains("datapatch", Assert.Single(o.Errors), StringComparison.Ordinal);
    }

    [Fact]
    public void The_frames_option_takes_a_folder_or_the_default_and_implies_the_stand_in_ui()
    {
        var withFolder = RetailUiOptions.Parse(["--retail-ui-frames=cache/frames"]);
        Assert.Equal("cache/frames", withFolder.FramesDirectory);
        Assert.True(withFolder.Enabled);

        var plain = RetailUiOptions.Parse(["--retail-ui-frames"]);
        Assert.Equal(RetailUiOptions.DefaultFramesDirectory, plain.FramesDirectory);
        Assert.Equal("docs/screenshots/m2/ui", plain.FramesDirectory);
    }

    [Fact]
    public void The_flags_set_what_they_name()
    {
        var o = RetailUiOptions.Parse(["--retail-ui-only", "--retail-ui-glitches", "--retail-disconnect"]);
        Assert.True(o.UiOnly);
        Assert.True(o.Enabled);
        Assert.Equal(UiRetailGlitches.All, o.Glitches);
        Assert.True(o.RetailDisconnect);
        Assert.Empty(o.Errors);
    }

    [Fact]
    public void The_examine_icon_is_off_by_default_as_retail_and_on_only_by_its_flag()
    {
        // M4 4.1 fix (review R8): the examine window's icon is an addition to retail, so the default is retail's window and a registered flag adds it.
        Assert.False(RetailUiOptions.Parse([]).ExamineIcon);
        Assert.True(RetailUiOptions.Parse(["--examine-icon=on"]).ExamineIcon);
        Assert.False(RetailUiOptions.Parse(["--examine-icon=off"]).ExamineIcon);
        Assert.Contains("--examine-icon", Assert.Single(RetailUiOptions.Parse(["--examine-icon=maybe"]).Errors), StringComparison.Ordinal);
        Assert.Contains(OptionCatalog.RetailUi().Options, static o => o.Name == "--examine-icon");
    }

    [Fact]
    public void The_set_details_are_off_by_default_as_retail_and_on_only_by_their_flag()
    {
        // M5 7 D137 (the lead's decision): retail writes "Set: name" alone; the pieces worn and the set's spells are an addition behind --examine-set-details on.
        Assert.False(RetailUiOptions.Parse([]).ExamineSetDetails);
        Assert.True(RetailUiOptions.Parse(["--examine-set-details=on"]).ExamineSetDetails);
        Assert.False(RetailUiOptions.Parse(["--examine-set-details=off"]).ExamineSetDetails);
        Assert.Contains("--examine-set-details", Assert.Single(RetailUiOptions.Parse(["--examine-set-details=maybe"]).Errors), StringComparison.Ordinal);
        Assert.False(OptionCatalog.Registry.EndsRun(CommandLineArgument.ParseAll(["--examine-set-details=on"]), OptionScenes.Main));
    }

    [Fact]
    public void The_glitch_flag_restores_every_glitch_the_runtime_has()
    {
        var all = Enum.GetValues<UiRetailGlitches>().Where(g => g != UiRetailGlitches.None && g != UiRetailGlitches.All).Aggregate(UiRetailGlitches.None, (a, g) => a | g);
        Assert.Equal(UiRetailGlitches.All, all);
        Assert.Equal(UiRetailGlitches.All, RetailUiOptions.Parse(["--retail-ui-glitches"]).Glitches);
    }

    // M5 7 D132: --retail-stack-count restores retail's clipped stack count alone.
    [Fact]
    public void The_stack_count_flag_restores_retails_clipped_count_alone()
    {
        Assert.Equal(UiRetailGlitches.StackCountClip, RetailUiOptions.Parse(["--retail-stack-count"]).Glitches);
        Assert.Equal(UiRetailGlitches.None, RetailUiOptions.Parse([]).Glitches & UiRetailGlitches.StackCountClip);
    }

    // The Config tab's five flags (docs/retail-ui.md section 21.8.1) each restore one retail glitch alone.
    [Theory]
    [InlineData("--retail-interface-volume", UiRetailGlitches.InterfaceVolume)]
    [InlineData("--retail-ambient-volume", UiRetailGlitches.AmbientVolume)]
    [InlineData("--retail-mouse-turning-text", UiRetailGlitches.MouseTurningText)]
    [InlineData("--retail-option-slider-state", UiRetailGlitches.OptionSliderState)]
    [InlineData("--retail-option-stale-rows", UiRetailGlitches.OptionStaleRows)]
    public void Each_config_tab_flag_restores_its_glitch_alone(string flag, UiRetailGlitches glitch)
    {
        Assert.Equal(glitch, RetailUiOptions.Parse([flag]).Glitches);
        Assert.Equal(glitch, RetailUiOptions.Parse(["--retail-ui-glitches"]).Glitches & glitch);
    }

    // Quest page e2: the journal's two flags each restore one retail glitch alone (docs/retail-ui.md section 23.14.2).
    [Fact]
    public void The_journal_flags_restore_retails_double_click_and_timer_fields_alone()
    {
        Assert.Equal(UiRetailGlitches.JournalDoubleClick, RetailUiOptions.Parse(["--retail-journal-double-click"]).Glitches);
        Assert.Equal(UiRetailGlitches.JournalTimerFields, RetailUiOptions.Parse(["--retail-journal-timer-fields"]).Glitches);
        Assert.Equal(UiRetailGlitches.None, RetailUiOptions.Parse([]).Glitches & (UiRetailGlitches.JournalDoubleClick | UiRetailGlitches.JournalTimerFields));
    }

    // Quest page e1: each contracts flag restores its own retail glitch alone (docs/retail-ui.md section 23.14.1).
    [Fact]
    public void The_contracts_flags_restore_their_glitch_alone()
    {
        Assert.Equal(UiRetailGlitches.ContractsStaleDetails, RetailUiOptions.Parse(["--retail-contracts-stale-details"]).Glitches);
        Assert.Equal(UiRetailGlitches.ContractsRowSelection, RetailUiOptions.Parse(["--retail-contracts-row-selection"]).Glitches);
        Assert.Equal(UiRetailGlitches.None, RetailUiOptions.Parse([]).Glitches & (UiRetailGlitches.ContractsStaleDetails | UiRetailGlitches.ContractsRowSelection));
    }

    // Retail-gap S10's flags: the stack entry box's base-0 parse, the stale coin total (docs/retail-ui.md section 21.7) and the cross-list no-move test (section 23.10), each alone; the defaults fix them.
    [Theory]
    [InlineData("--retail-stack-entry-octal", UiRetailGlitches.StackEntryOctal)]
    [InlineData("--retail-stale-coin-total", UiRetailGlitches.StaleCoinTotal)]
    [InlineData("--retail-drop-cross-list-no-move", UiRetailGlitches.DropCrossListNoMove)]
    public void The_stack_and_drop_flags_each_restore_their_glitch_alone(string flag, UiRetailGlitches glitch)
    {
        Assert.Equal(glitch, RetailUiOptions.Parse([flag]).Glitches);
        Assert.Equal(UiRetailGlitches.None, RetailUiOptions.Parse([]).Glitches & glitch);
        Assert.Equal(glitch, UiRetailGlitches.All & glitch);
    }

    // The mini-game page: each chess flag restores its own glitches alone, and both are in --retail-ui-glitches (docs/retail-ui.md section 23.24).
    [Fact]
    public void The_chess_flags_restore_their_glitches_alone()
    {
        Assert.Equal(UiRetailGlitches.ChessRules, RetailUiOptions.Parse(["--retail-chess-rules"]).Glitches);
        Assert.Equal(UiRetailGlitches.ChessPage, RetailUiOptions.Parse(["--retail-chess-page"]).Glitches);
        Assert.Equal(UiRetailGlitches.None, RetailUiOptions.Parse([]).Glitches & (UiRetailGlitches.ChessRules | UiRetailGlitches.ChessPage));
        Assert.Equal(UiRetailGlitches.ChessRules | UiRetailGlitches.ChessPage, UiRetailGlitches.All & (UiRetailGlitches.ChessRules | UiRetailGlitches.ChessPage));
    }

    // The map page's house tab: its flag restores its own retail text alone, and the default fixes it (docs/retail-ui.md section 23.15.1).
    [Fact]
    public void The_house_tab_flag_restores_its_glitch_alone()
    {
        Assert.Equal(UiRetailGlitches.HouseTabText, RetailUiOptions.Parse(["--retail-house-tab-text"]).Glitches);
        Assert.Equal(UiRetailGlitches.None, RetailUiOptions.Parse([]).Glitches & UiRetailGlitches.HouseTabText);
        Assert.Equal(UiRetailGlitches.HouseTabText, UiRetailGlitches.All & UiRetailGlitches.HouseTabText);
        Assert.Equal(UiRetailGlitches.LanguageFilterSubstrings, RetailUiOptions.Parse(["--retail-language-filter-substrings"]).Glitches);
        Assert.Equal(UiRetailGlitches.OptionStaleText, RetailUiOptions.Parse(["--retail-option-stale-text"]).Glitches);
        Assert.Equal(UiRetailGlitches.LanguageFilterSubstrings | UiRetailGlitches.OptionStaleText, UiRetailGlitches.All & (UiRetailGlitches.LanguageFilterSubstrings | UiRetailGlitches.OptionStaleText));
        Assert.Equal(UiRetailGlitches.None, RetailUiOptions.Parse([]).Glitches & (UiRetailGlitches.LanguageFilterSubstrings | UiRetailGlitches.OptionStaleText));
        Assert.Equal(UiRetailGlitches.PaperDollReadyLine, RetailUiOptions.Parse(["--retail-paperdoll-ready-line"]).Glitches);
        Assert.Equal(UiRetailGlitches.PaperDollReadyLine, UiRetailGlitches.All & UiRetailGlitches.PaperDollReadyLine);
        Assert.Equal(UiRetailGlitches.None, RetailUiOptions.Parse([]).Glitches & UiRetailGlitches.PaperDollReadyLine);
    }

    // The item use's flag restores its two glitches alone (docs/retail-ui.md, "Using one item on another").
    [Fact]
    public void The_target_use_flag_restores_its_glitch_alone()
    {
        Assert.Equal(UiRetailGlitches.TargetUse, RetailUiOptions.Parse(["--retail-target-use"]).Glitches);
        Assert.Equal(UiRetailGlitches.None, RetailUiOptions.Parse([]).Glitches & UiRetailGlitches.TargetUse);
        Assert.Equal(UiRetailGlitches.TargetUse, UiRetailGlitches.All & UiRetailGlitches.TargetUse);
    }

    // The world keys: retail's world view answers no wheel, so the wheel's camera zoom is an addition behind --wheel-zoom on, and no glitch (docs/retail-ui.md section 10.1).
    [Fact]
    public void The_wheel_zoom_is_off_by_default_as_retail_and_on_only_by_its_flag()
    {
        Assert.False(RetailUiOptions.Parse([]).WheelZoom);
        Assert.True(RetailUiOptions.Parse(["--wheel-zoom=on"]).WheelZoom);
        Assert.False(RetailUiOptions.Parse(["--wheel-zoom=off"]).WheelZoom);
        Assert.False(RetailUiOptions.Parse(["--retail-ui-glitches"]).WheelZoom);
        Assert.Contains("--wheel-zoom", Assert.Single(RetailUiOptions.Parse(["--wheel-zoom=maybe"]).Errors), StringComparison.Ordinal);
    }

    // The drag ghost has no glitch bit: its own flag sets it, and so does --retail-ui-glitches with the bits (docs/retail-ui.md section 23.10).
    [Fact]
    public void The_retail_drag_ghost_is_off_by_default_and_set_by_its_flag_and_by_the_glitches_option()
    {
        Assert.False(RetailUiOptions.Parse([]).RetailDragGhost);
        Assert.True(RetailUiOptions.Parse(["--retail-drag-ghost"]).RetailDragGhost);
        Assert.Equal(UiRetailGlitches.None, RetailUiOptions.Parse(["--retail-drag-ghost"]).Glitches);
        Assert.True(RetailUiOptions.Parse(["--retail-ui-glitches"]).RetailDragGhost);
    }

    // Each glitch is one bit of its own, and All is exactly their union: two flags that take the same bit would restore each other's glitch.
    [Fact]
    public void Every_glitch_is_its_own_single_bit_and_all_is_their_union()
    {
        var union = UiRetailGlitches.None;
        foreach (var glitch in Enum.GetValues<UiRetailGlitches>())
        {
            if (glitch is UiRetailGlitches.None or UiRetailGlitches.All)
            {
                continue;
            }

            Assert.Equal(1, System.Numerics.BitOperations.PopCount((ulong)glitch));
            Assert.Equal(UiRetailGlitches.None, union & glitch);
            union |= glitch;
        }

        Assert.Equal(UiRetailGlitches.All, union);
    }

    // The spell pages' and the hotbar's three flags: each restores its own glitch alone, the default fixes all three, and each is part of --retail-ui-glitches.
    [Theory]
    [InlineData("--retail-spellbook-delete", UiRetailGlitches.SpellbookDelete)]
    [InlineData("--retail-buy-rate-parse", UiRetailGlitches.BuyRateParse)]
    [InlineData("--retail-hotbar-magic-ghost", UiRetailGlitches.HotbarMagicGhost)]
    public void The_spell_and_shortcut_flags_restore_their_glitch_alone(string flag, UiRetailGlitches glitch)
    {
        Assert.Equal(glitch, RetailUiOptions.Parse([flag]).Glitches);
        Assert.Equal(UiRetailGlitches.None, RetailUiOptions.Parse([]).Glitches & (UiRetailGlitches.SpellbookDelete | UiRetailGlitches.BuyRateParse | UiRetailGlitches.HotbarMagicGhost));
        Assert.Equal(glitch, UiRetailGlitches.All & glitch);
    }

    // The vendor window (retail-gap S11): its flag restores its nine retail glitches alone, and the default fixes them (docs/retail-ui.md section 23.11.1).
    [Fact]
    public void The_vendor_window_flag_restores_its_glitches_alone()
    {
        Assert.Equal(UiRetailGlitches.VendorWindow, RetailUiOptions.Parse(["--retail-vendor-window"]).Glitches);
        Assert.Equal(UiRetailGlitches.None, RetailUiOptions.Parse([]).Glitches & UiRetailGlitches.VendorWindow);
        Assert.Equal(UiRetailGlitches.VendorWindow, UiRetailGlitches.All & UiRetailGlitches.VendorWindow);
    }

    // The examine window's flags: the view rebuild at every answer and the window lifecycle, each alone (docs/retail-ui.md section 23, the examine window).
    [Fact]
    public void The_examine_flags_each_restore_their_glitch_alone()
    {
        Assert.Equal(UiRetailGlitches.ExamineViewRebuild, RetailUiOptions.Parse(["--retail-examine-view-rebuild"]).Glitches);
        Assert.Equal(UiRetailGlitches.None, RetailUiOptions.Parse([]).Glitches & UiRetailGlitches.ExamineViewRebuild);
        Assert.Equal(UiRetailGlitches.ExamineViewRebuild, UiRetailGlitches.All & UiRetailGlitches.ExamineViewRebuild);
        Assert.Equal(UiRetailGlitches.ExamineWindowLifecycle, RetailUiOptions.Parse(["--retail-examine-window"]).Glitches);
        Assert.Equal(UiRetailGlitches.None, RetailUiOptions.Parse([]).Glitches & UiRetailGlitches.ExamineWindowLifecycle);
        Assert.Equal(UiRetailGlitches.ExamineWindowLifecycle, UiRetailGlitches.All & UiRetailGlitches.ExamineWindowLifecycle);
    }

    // The plural ending of a name with no plural name, every window's (docs/retail-ui.md section 23.5, "Names").
    [Fact]
    public void The_object_plural_flag_restores_its_glitch_alone()
    {
        Assert.Equal(UiRetailGlitches.ObjectPlural, RetailUiOptions.Parse(["--retail-object-plural"]).Glitches);
        Assert.Equal(UiRetailGlitches.None, RetailUiOptions.Parse([]).Glitches & UiRetailGlitches.ObjectPlural);
        Assert.Equal(UiRetailGlitches.ObjectPlural, UiRetailGlitches.All & UiRetailGlitches.ObjectPlural);
        Assert.Equal(UiRetailGlitches.None, UiRetailGlitches.VendorWindow & UiRetailGlitches.ObjectPlural);
    }

    // The radar's four flags: each restores its own retail behaviour alone, and all four are in --retail-ui-glitches (docs/retail-ui.md section 21.4).
    [Theory]
    [InlineData("--retail-radar-coordinates", UiRetailGlitches.RadarCoordinatesCache)]
    [InlineData("--retail-radar-tooltip", UiRetailGlitches.RadarTooltipChurn)]
    [InlineData("--retail-radar-blank-pick", UiRetailGlitches.RadarBlankPick)]
    [InlineData("--retail-radar-lock-press", UiRetailGlitches.RadarLockPress)]
    public void Each_radar_flag_restores_its_glitch_alone(string flag, UiRetailGlitches glitch)
    {
        Assert.Equal(glitch, RetailUiOptions.Parse([flag]).Glitches);
        Assert.Equal(UiRetailGlitches.None, RetailUiOptions.Parse([]).Glitches & glitch);
        Assert.Equal(glitch, UiRetailGlitches.All & glitch);
    }

    // The books page: each flag restores its own retail behaviour alone, and the default fixes it (docs/retail-ui.md section 23.19).
    [Theory]
    [InlineData("--retail-book-stale-page", UiRetailGlitches.BookStalePage)]
    [InlineData("--retail-book-blank-jump", UiRetailGlitches.BookBlankJump)]
    [InlineData("--retail-book-wait", UiRetailGlitches.BookUnansweredWait)]
    public void Each_books_page_flag_restores_its_glitch_alone(string flag, UiRetailGlitches glitch)
    {
        Assert.Equal(glitch, RetailUiOptions.Parse([flag]).Glitches);
        Assert.Equal(UiRetailGlitches.None, RetailUiOptions.Parse([]).Glitches & glitch);
        Assert.Equal(glitch, UiRetailGlitches.All & glitch);
    }

    // The chat windows and the Chat tab: each flag restores its own glitch alone, and all are part of --retail-ui-glitches (docs/retail-ui.md sections 21.2.1 and 21.8).
    [Theory]
    [InlineData("--retail-chat-message-tags", UiRetailGlitches.ChatMessageTags)]
    [InlineData("--retail-chat-floaty-opacity", UiRetailGlitches.ChatFloatyOpacityAtLogin)]
    [InlineData("--retail-option-bitfield-check", UiRetailGlitches.OptionBitfieldStaleCheck)]
    [InlineData("--retail-fillcomps", UiRetailGlitches.FillComponents)]
    public void The_chat_window_flags_restore_their_glitch_alone(string flag, UiRetailGlitches glitch)
    {
        Assert.Equal(glitch, RetailUiOptions.Parse([flag]).Glitches);
        Assert.Equal(UiRetailGlitches.None, RetailUiOptions.Parse([]).Glitches & glitch);
        Assert.Equal(glitch, UiRetailGlitches.All & glitch);
    }

    // The power bar's flag restores its glitch alone (docs/retail-ui.md section 23.8.1).
    [Fact]
    public void The_power_bar_flag_restores_its_glitch_alone()
    {
        Assert.Equal(UiRetailGlitches.PowerBar, RetailUiOptions.Parse(["--retail-power-bar"]).Glitches);
        Assert.Equal(UiRetailGlitches.None, RetailUiOptions.Parse([]).Glitches & UiRetailGlitches.PowerBar);
        Assert.Equal(UiRetailGlitches.PowerBar, UiRetailGlitches.All & UiRetailGlitches.PowerBar);
    }

    // The credits: the flag restores retail's picture removal alone (docs/retail-ui.md section 18.1).
    [Fact]
    public void The_credits_pictures_flag_restores_its_glitch_alone()
    {
        Assert.Equal(UiRetailGlitches.CreditsPictures, RetailUiOptions.Parse(["--retail-credits-pictures"]).Glitches);
        Assert.Equal(UiRetailGlitches.None, RetailUiOptions.Parse([]).Glitches & UiRetailGlitches.CreditsPictures);
        Assert.Equal(UiRetailGlitches.CreditsPictures, UiRetailGlitches.All & UiRetailGlitches.CreditsPictures);
    }

    // The keyboard window's flags each restores its own glitch alone, all are part of --retail-ui-glitches, and --bindings-store parses as --layout-store (docs/retail-ui.md section 21.8.2).
    [Fact]
    public void The_keymap_flags_restore_their_glitches_alone_and_the_store_parses()
    {
        Assert.Equal(UiRetailGlitches.KeymapDefaults, RetailUiOptions.Parse(["--retail-binding-defaults"]).Glitches);
        Assert.Equal(UiRetailGlitches.KeymapRefusalRelease, RetailUiOptions.Parse(["--retail-binding-refusal-release"]).Glitches);
        Assert.Equal(UiRetailGlitches.KeymapOverwriteRejected, RetailUiOptions.Parse(["--retail-bindings-file-overwrite"]).Glitches);
        var keymap = UiRetailGlitches.KeymapDefaults | UiRetailGlitches.KeymapRefusalRelease | UiRetailGlitches.KeymapOverwriteRejected;
        Assert.Equal(keymap, UiRetailGlitches.All & keymap);
        Assert.Equal(UiRetailGlitches.None, RetailUiOptions.Parse([]).Glitches & keymap);
        Assert.Equal(LayoutStoreKind.Memory, RetailUiOptions.Parse(["--bindings-store=memory"]).KeymapStore);
        Assert.Equal(LayoutStoreKind.Auto, RetailUiOptions.Parse([]).KeymapStore);
    }

    // The allegiance tab's flag restores its three glitches alone (docs/retail-ui.md section 23.18.1).
    [Fact]
    public void The_allegiance_tab_flag_restores_its_glitches_alone()
    {
        Assert.Equal(UiRetailGlitches.AllegianceTab, RetailUiOptions.Parse(["--retail-allegiance-tab"]).Glitches);
        Assert.Equal(UiRetailGlitches.None, RetailUiOptions.Parse([]).Glitches & UiRetailGlitches.AllegianceTab);
        Assert.Equal(UiRetailGlitches.AllegianceTab, UiRetailGlitches.All & UiRetailGlitches.AllegianceTab);
    }

    // The social page's fellowship and friends tabs: each flag restores its own glitches alone, both are in --retail-ui-glitches, and the default fixes them (docs/retail-ui.md sections 23.18.2, 23.18.3).
    [Fact]
    public void The_fellowship_and_friends_tab_flags_restore_their_glitches_alone()
    {
        Assert.Equal(UiRetailGlitches.FellowshipTab, RetailUiOptions.Parse(["--retail-fellowship-tab"]).Glitches);
        Assert.Equal(UiRetailGlitches.FriendsTab, RetailUiOptions.Parse(["--retail-friends-tab"]).Glitches);
        Assert.Equal(UiRetailGlitches.None, RetailUiOptions.Parse([]).Glitches & (UiRetailGlitches.FellowshipTab | UiRetailGlitches.FriendsTab));
        Assert.Equal(UiRetailGlitches.FellowshipTab | UiRetailGlitches.FriendsTab, UiRetailGlitches.All & (UiRetailGlitches.FellowshipTab | UiRetailGlitches.FriendsTab));
    }

    // The salvage window's list flag restores its two glitches alone (docs/retail-ui.md section 23.20).
    [Fact]
    public void The_salvage_list_flag_restores_its_glitch_alone()
    {
        Assert.Equal(UiRetailGlitches.SalvageList, RetailUiOptions.Parse(["--retail-salvage-list"]).Glitches);
        Assert.Equal(UiRetailGlitches.None, RetailUiOptions.Parse([]).Glitches & UiRetailGlitches.SalvageList);
        Assert.Equal(UiRetailGlitches.SalvageList, UiRetailGlitches.All & UiRetailGlitches.SalvageList);
    }

    // The secure trade window's flag restores retail's lingering window alone; the default hides it.
    [Fact]
    public void The_trade_close_flag_restores_its_glitch_alone()
    {
        Assert.Equal(UiRetailGlitches.TradeCloseStaysOpen, RetailUiOptions.Parse(["--retail-trade-close-stays-open"]).Glitches);
        Assert.Equal(UiRetailGlitches.None, RetailUiOptions.Parse([]).Glitches & UiRetailGlitches.TradeCloseStaysOpen);
        Assert.Equal(UiRetailGlitches.TradeCloseStaysOpen, UiRetailGlitches.All & UiRetailGlitches.TradeCloseStaysOpen);
        Assert.Equal(UiRetailGlitches.TradeHiddenWhileOpen, RetailUiOptions.Parse(["--retail-trade-hidden-while-open"]).Glitches);
        Assert.Equal(UiRetailGlitches.None, RetailUiOptions.Parse([]).Glitches & UiRetailGlitches.TradeHiddenWhileOpen);
        Assert.Equal(UiRetailGlitches.TradeHiddenWhileOpen, UiRetailGlitches.All & UiRetailGlitches.TradeHiddenWhileOpen);
    }

    // The barber window: its flag restores retail's stale preview alone, and the default fixes it (docs/retail-ui.md section 23.22).
    [Fact]
    public void The_barber_preview_flag_restores_its_glitch_alone()
    {
        Assert.Equal(UiRetailGlitches.BarberPreviewSetup, RetailUiOptions.Parse(["--retail-barber-preview"]).Glitches);
        Assert.Equal(UiRetailGlitches.None, RetailUiOptions.Parse([]).Glitches & UiRetailGlitches.BarberPreviewSetup);
        Assert.Equal(UiRetailGlitches.BarberPreviewSetup, UiRetailGlitches.All & UiRetailGlitches.BarberPreviewSetup);
    }

    // The link status page: each flag restores its own retail number alone, and the default fixes it (docs/retail-ui.md section 23.23).
    [Theory]
    [InlineData("--retail-link-loss-units", UiRetailGlitches.LinkLossUnits)]
    [InlineData("--retail-number-carry", UiRetailGlitches.NumberCarry)]
    public void The_link_page_flags_restore_their_glitch_alone(string flag, UiRetailGlitches glitch)
    {
        Assert.Equal(glitch, RetailUiOptions.Parse([flag]).Glitches);
        Assert.Equal(UiRetailGlitches.None, RetailUiOptions.Parse([]).Glitches & glitch);
        Assert.Equal(glitch, UiRetailGlitches.All & glitch);
    }

    [Theory]
    [InlineData("--retail-ui-only")]
    [InlineData("--retail-ui-start=game")]
    [InlineData("--retail-ui-frames")]
    public void An_option_that_needs_the_ui_conflicts_with_an_explicit_off(string needsUi)
    {
        var o = RetailUiOptions.Parse(["--retail-ui=off", needsUi]);
        Assert.False(o.Enabled);
        Assert.Contains("--retail-ui=off", Assert.Single(o.Errors), StringComparison.Ordinal);
    }

    [Fact]
    public void Other_groups_arguments_are_skipped_and_every_option_is_registered_in_the_retail_ui_group()
    {
        Assert.Empty(RetailUiOptions.Parse(["--start=arwic", "--walk", "--mute"]).Errors);
        var registered = OptionCatalog.RetailUi().Options.Select(o => o.Name).Order(StringComparer.Ordinal);
        Assert.Equal(
            ["--bindings-store", "--examine-icon", "--examine-set-details", "--layout-store", "--retail-allegiance-tab", "--retail-ambient-volume", "--retail-barber-preview", "--retail-binding-defaults", "--retail-binding-refusal-release", "--retail-bindings-file-overwrite", "--retail-book-blank-jump", "--retail-book-stale-page", "--retail-book-unconfirmed", "--retail-book-wait", "--retail-buy-rate-parse", "--retail-chat-commands", "--retail-chat-floaty-opacity", "--retail-chat-message-tags", "--retail-chess-page", "--retail-chess-rules", "--retail-confirm-slot", "--retail-contracts-row-selection", "--retail-contracts-stale-details", "--retail-credits-pictures", "--retail-disconnect", "--retail-drag-ghost", "--retail-drop-cross-list-no-move", "--retail-effects-stale-info", "--retail-examine-view-rebuild", "--retail-examine-window", "--retail-fellowship-tab", "--retail-fillcomps", "--retail-friends-tab", "--retail-hotbar-magic-ghost", "--retail-house-tab-text", "--retail-interface-volume", "--retail-journal-double-click", "--retail-journal-timer-fields", "--retail-language-filter-substrings", "--retail-link-loss-units", "--retail-mouse-turning-text", "--retail-number-carry", "--retail-object-plural", "--retail-option-bitfield-check", "--retail-option-slider-state", "--retail-option-stale-rows", "--retail-option-stale-text", "--retail-paperdoll-ready-line", "--retail-power-bar", "--retail-radar-blank-pick", "--retail-radar-coordinates", "--retail-radar-lock-press", "--retail-radar-tooltip", "--retail-salvage-list", "--retail-spellbook-delete", "--retail-stack-count", "--retail-stack-entry-octal", "--retail-stale-coin-total", "--retail-target-use", "--retail-trade-close-stays-open", "--retail-trade-hidden-while-open", "--retail-ui", "--retail-ui-frames", "--retail-ui-glitches", "--retail-ui-only", "--retail-ui-start", "--retail-vendor-window", "--ui-scale", "--wheel-zoom"],
            registered);
    }

    // The books page's unconfirmed write has a flag with no UiRetailGlitches bit; --retail-ui-glitches sets it with the bits.
    [Fact]
    public void The_book_unconfirmed_flag_is_off_by_default_and_set_by_its_option_and_by_the_glitches_option()
    {
        Assert.False(RetailUiOptions.Parse([]).RetailBookUnconfirmed);
        Assert.True(RetailUiOptions.Parse(["--retail-book-unconfirmed"]).RetailBookUnconfirmed);
        Assert.Equal(UiRetailGlitches.None, RetailUiOptions.Parse(["--retail-book-unconfirmed"]).Glitches);
        Assert.True(RetailUiOptions.Parse(["--retail-ui-glitches"]).RetailBookUnconfirmed);
    }

    [Fact]
    public void The_layout_store_is_auto_by_default_and_takes_disk_or_memory_and_refuses_the_rest()
    {
        Assert.Equal(LayoutStoreKind.Auto, RetailUiOptions.Parse([]).LayoutStore);
        Assert.Equal(LayoutStoreKind.Memory, RetailUiOptions.Parse(["--layout-store=memory"]).LayoutStore);
        Assert.Equal(LayoutStoreKind.Disk, RetailUiOptions.Parse(["--layout-store=disk"]).LayoutStore);
        var bad = RetailUiOptions.Parse(["--layout-store=cloud"]);
        Assert.Equal(LayoutStoreKind.Auto, bad.LayoutStore);
        Assert.Single(bad.Errors);
    }

    [Fact]
    public void The_frames_option_ends_the_run_and_the_others_leave_it_interactive()
    {
        var registry = OptionCatalog.Registry;
        Assert.True(registry.EndsRun(CommandLineArgument.ParseAll(["--retail-ui-frames"]), OptionScenes.Main));
        Assert.True(registry.EndsRun(CommandLineArgument.ParseAll(["--retail-ui-checks"]), OptionScenes.Main));
        foreach (var interactive in new[] { "--retail-ui=standin", "--ui-scale=2", "--retail-ui-start=charmanage", "--retail-ui-only", "--retail-ui-glitches", "--retail-effects-stale-info", "--retail-disconnect", "--examine-icon=on" })
        {
            Assert.False(registry.EndsRun(CommandLineArgument.ParseAll([interactive]), OptionScenes.Main), interactive);
        }

        Assert.Empty(registry.Problems(CommandLineArgument.ParseAll(["--retail-ui=standin", "--ui-scale=2", "--retail-ui-only", "--retail-disconnect"]), OptionScenes.Main));
    }
}
