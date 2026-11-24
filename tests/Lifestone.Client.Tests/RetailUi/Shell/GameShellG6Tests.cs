using System.Collections.Immutable;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Dialogs;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.RetailUi.Indicators;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.StandIn;
using Lifestone.Client.Tests.RetailUi.Screens;
using Lifestone.Data.Tests;
using Lifestone.Data.Ui;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.RetailUi.Shell;

/// <summary>
/// Character information, the options panel, the logout confirmation and the UI's busy count (docs/retail-ui.md section 21.8): the report from a scripted PlayerDescription, an honoured option
/// that takes effect and a ghosted one that cannot change, the confirmation (Yes logs off, No stays), and the busy count.
/// </summary>
public sealed class GameShellG6Tests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private static PlayerDescriptionMsg Description(uint options1 = StandInPlayerStats.AceDefaultOptions1, uint options2 = PlayerOptionTable.DefaultWord2, int deaths = 1, int burden = 0) => new()
    {
        Options1 = options1,
        Options2 = options2,
        IntProperties = ImmutableDictionary<uint, int>.Empty.Add(0x62, 1_000_000_000).Add(0x7D, 93_784).Add(0x2B, deaths).Add(5, burden),
        Attributes =
        [
            new AttributeDesc(1, 0, 90, 0), new AttributeDesc(2, 0, 80, 0), new AttributeDesc(3, 0, 70, 0),
            new AttributeDesc(4, 0, 60, 0), new AttributeDesc(5, 0, 50, 0), new AttributeDesc(6, 0, 40, 0),
        ],
        Vitals = [new VitalDesc(1, 5, 0, 0, 52), new VitalDesc(3, 0, 0, 0, 120), new VitalDesc(5, 0, 0, 0, 75)],
    };

    private (LoginRig Rig, GamePlayScreen Screen, IInboundMessageHandler Handler) EnterGame(bool describe = true, uint options1 = StandInPlayerStats.AceDefaultOptions1, IScreenLayoutStore? layouts = null,
        bool inWorld = false, Func<IUiStringSource, IUiStringSource>? wrapStrings = null)
    {
        IInboundMessageHandler? handler = null;
        var rig = new LoginRig(fixture, h =>
        {
            handler = h;
            StandInSessions.DataCheckThenCharacterSelect(h, TimeSpan.FromSeconds(2));
            StandInSessions.AnswerLocally(h, TimeSpan.FromSeconds(0.6));
        }, liveGame: true, wrapStrings: wrapStrings);
        rig.Run(2.5);
        rig.Manager.Services.ScreenLayouts = layouts;
        rig.Flow.QueueUIMode(UiModes.GamePlay);
        rig.Frame();
        rig.Frame();
        var screen = Assert.IsType<GamePlayScreen>(rig.Flow.CurrentScreen);
        if (inWorld)
        {
            // The character's options exist in the world (retail's PlayerModule): the session enters it, as the world keys' rig does.
            Assert.IsAssignableFrom<IAcSessionSink>(handler).OnSessionEvent(
                Lifestone.Net.Session.SessionEvent.PhaseChanged(rig.Time.GetTimestamp(), Lifestone.Net.Session.SessionPhase.CharacterSelect, Lifestone.Net.Session.SessionPhase.InWorld));
            handler!.OnPlayerCreate(new InboundContext(0, MessageQueue.SmartBox, 0), new PlayerCreateMsg(1));
            rig.Frame();
        }

        if (describe)
        {
            handler!.OnPlayerDescription(new InboundContext(0, MessageQueue.SmartBox, 0), new GameEventHeader(1, 1, 0x0013), Description(options1));
            rig.Frame();
        }

        return (rig, screen, handler!);
    }

    private static UiDialog OnlyDialog(LoginRig rig) => Assert.Single(rig.Manager.Dialogs.OpenDialogs);

    // ------------------------------------------------------------------ no dats

    [Fact]
    public void The_option_table_lists_retails_49_toggles_once_and_honours_the_built_ones()
    {
        var all = PlayerOptionTable.All.ToList();
        Assert.Equal(49, all.Count);
        Assert.Equal(all.Count, all.Select(static o => o.Name).Distinct().Count());
        Assert.Equal(all.Count, all.Select(static o => (o.Word, o.Mask)).Distinct().Count());
        Assert.All(all, static o => Assert.Equal(1, System.Numerics.BitOperations.PopCount(o.Mask)));
        Assert.Equal(all.Where(static o => o.Owner is "built" or "S23" or "server").Select(static o => o.Name), PlayerOptionTable.Honoured.Select(static o => o.Name));
        Assert.Contains(PlayerOptionTable.SideBySideVitals, PlayerOptionTable.Honoured);
        Assert.Contains(PlayerOptionTable.VividTargetingIndicator, PlayerOptionTable.Honoured);
        Assert.Equal(PlayerQualities.SideBySideVitalsOption, PlayerOptionTable.SideBySideVitals.Mask);
        Assert.True(PlayerOptionTable.VividTargetingIndicator.Default);
        Assert.False(PlayerOptionTable.SideBySideVitals.Default);
        Assert.False(PlayerOptionTable.All.First(static o => o.Name == "ShowCloak").Default); // PlayerModule::GetDefaultOptionValue 0x005D3A30 leaves 0x32 off (ACE's new character has it on)
    }

    [Fact]
    public void The_busy_count_is_a_counter_that_picks_the_busy_pointer_while_it_is_up()
    {
        var log = new RecordingLogSink();
        var busy = new UiBusyCount(log);
        Assert.False(busy.IsBusy);
        Assert.Equal(0, busy.CursorIndex);
        busy.Increment();
        busy.Increment();
        Assert.Equal(2, busy.Count);
        Assert.Equal(UiBusyCount.BusyCursor, busy.CursorIndex);
        busy.OverObject = true;
        Assert.Equal(UiBusyCount.BusyCursorOverObject, busy.CursorIndex);
        busy.Decrement();
        Assert.True(busy.IsBusy);
        busy.Decrement();
        Assert.False(busy.IsBusy);
        Assert.Equal(2, busy.CursorUpdates); // 0 to 1 and 1 to 0
        busy.Decrement(); // below zero: reported, not applied
        Assert.Equal(0, busy.Count);
        Assert.DoesNotContain(log.Entries, static e => e.Message.Contains("TODO(g6-busy-cursor-image)", StringComparison.Ordinal)); // closed: UiCursorState draws the busy pointer
        Assert.Contains(log.Entries, static e => e.Message.Contains("already 0", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(200u, "None")]
    [InlineData(201u, "Poor")]
    [InlineData(320u, "Mediocre")]
    [InlineData(380u, "Hardy")]
    [InlineData(440u, "Resilient")]
    [InlineData(441u, "Indomitable")]
    public void The_resist_word_follows_retails_thresholds(uint sum, string word) =>
        Assert.Equal(word, GameCharacterInfo.Word(sum, 200, 260, 320, 380, 440));

    // ------------------------------------------------------------------ character information

    [RequiresLocalDatsFact]
    public void Character_information_is_a_text_report_of_the_description()
    {
        var (rig, screen, handler) = EnterGame();
        using var _ = rig;
        var host = screen.PanelHost!;
        var info = Assert.IsType<GameCharacterInfo>(screen.CharacterInfo);
        Assert.Equal(string.Empty, info.Report); // nothing before the page shows
        Assert.NotEqual(0u, host.ElementFor(3)!.VisibilityToggleAction);
        Assert.True(rig.Manager.DoVisibilityToggleAction(host.ElementFor(3)!.VisibilityToggleAction), "the key action of the character page reaches the host");
        rig.Frame();

        Assert.Equal(3u, host.CurrentPanel);
        Assert.True(host.ElementFor(3)!.Visible);
        var report = info.Report;
        Assert.Contains("You have died only once!", report, StringComparison.Ordinal);
        Assert.StartsWith("You were born on ", report, StringComparison.Ordinal); // the date is in local time
        // Retail-gap S15: TimeUtils::QueryDuration through the dat's ID_DurationFormat (labels and choice blocks): 93,784 s is 1 day, 2 hours, 3 minutes and 4 seconds.
        Assert.Equal("1 day 2 hours 3 minutes 4 seconds", DurationText.Render(93_784, rig.Manager.Services.Strings));
        Assert.Contains("You have played for 1 day 2 hours 3 minutes 4 seconds.", report, StringComparison.Ordinal);
        Assert.DoesNotContain("the played line is left out", string.Join("\n", rig.Log.Lines), StringComparison.Ordinal);
        Assert.Contains("Regeneration Bonus: Poor", report, StringComparison.Ordinal); // Strength 90 + 2 * Endurance 80 = 250
        Assert.Contains("Natural Resistances: None", report, StringComparison.Ordinal); // 90 + 80 = 170
        Assert.Contains("Innate Strength: 90", report, StringComparison.Ordinal);
        Assert.Contains("Innate Self: 40", report, StringComparison.Ordinal);
        Assert.Contains("Chess Rank: 1,400", report, StringComparison.Ordinal); // the default rank
        Assert.Contains("Fishing Skill: 0", report, StringComparison.Ordinal);
        Assert.Contains("You are not overburdened at this time.", report, StringComparison.Ordinal);
        Assert.DoesNotContain("string table error", report, StringComparison.Ordinal);
        Assert.DoesNotContain(rig.Log.Lines, static l => l.Contains("TODO(g6-character-info-augmentations)", StringComparison.Ordinal)); // retail-gap S15: UpdateAugmentations is built
        Assert.DoesNotContain("{", report, StringComparison.Ordinal);
        // A change while the page shows rebuilds the report.
        var before = info.Updates;
        handler.OnPlayerDescription(new InboundContext(0, MessageQueue.SmartBox, 0), new GameEventHeader(1, 1, 0x0013), Description());
        Assert.Equal(before + 1, info.Updates);

        // A load over the capacity (150 * Strength 90 = 13,500) is reported with the penalty (UpdateLoad).
        handler.OnPlayerDescription(new InboundContext(0, MessageQueue.SmartBox, 0), new GameEventHeader(1, 1, 0x0013), Description(deaths: 5, burden: 20_000));
        rig.Frame();
        Assert.Contains("You have died 5 times.", info.Report, StringComparison.Ordinal);
        Assert.Contains("overburdened by 6,500 burden units", info.Report, StringComparison.Ordinal);
        Assert.Contains("by 50%", info.Report, StringComparison.Ordinal); // LoadMod(1.48) = 0.52: 10 - 5 = 5 tenths of the skills
    }

    [RequiresLocalDatsFact]
    public void A_played_time_that_does_not_render_leaves_its_line_out_and_is_logged_once()
    {
        var (rig, screen, handler) = EnterGame(wrapStrings: static s => new WithoutDuration(s));
        using var _ = rig;
        var host = screen.PanelHost!;
        var info = Assert.IsType<GameCharacterInfo>(screen.CharacterInfo);
        Assert.True(rig.Manager.DoVisibilityToggleAction(host.ElementFor(3)!.VisibilityToggleAction));
        rig.Frame();
        handler.OnPlayerDescription(new InboundContext(0, MessageQueue.SmartBox, 0), new GameEventHeader(1, 1, 0x0013), Description(deaths: 5));
        rig.Frame();

        Assert.Null(DurationText.Render(93_784, rig.Manager.Services.Strings));
        Assert.DoesNotContain("You have played", info.Report, StringComparison.Ordinal);
        Assert.Contains("You have died 5 times.", info.Report, StringComparison.Ordinal); // the lines after it are still written
        Assert.Single(rig.Log.Lines, static l => l.Contains("the played line is left out (TODO(g6-character-info-strings))", StringComparison.Ordinal));
    }

    /// <summary>The dat's strings without <see cref="DurationText.Token"/>: what a client whose table enum 2 lacks the duration string sees.</summary>
    private sealed class WithoutDuration(IUiStringSource strings) : IUiStringSource
    {
        public UiLanguageInfo? Language => strings.Language;

        public bool TryGetString(in UiStringRef reference, out string text) => strings.TryGetString(reference, out text);

        public bool TryGetString(in UiStringRef reference, UiStringVariables? variables, out string text) => strings.TryGetString(reference, variables, out text);

        public bool TryReference(uint tableEnum, string token, out UiStringRef reference)
        {
            if (tableEnum == DurationText.TableEnum && token == DurationText.Token)
            {
                reference = default;
                return false;
            }

            return strings.TryReference(tableEnum, token, out reference);
        }

        public bool Exists(in UiStringRef reference) => strings.Exists(reference);
    }

    // ------------------------------------------------------------------ options

    [RequiresLocalDatsFact]
    public void The_options_panel_lists_every_option_and_ghosts_none()
    {
        var (rig, screen, _) = EnterGame();
        using var _ = rig;
        var panel = Assert.IsType<GameOptionsPanel>(screen.OptionsPanel);
        Assert.Equal(49, panel.Boxes.Count);
        foreach (var box in panel.Boxes)
        {
            Assert.True(box.State != UiStateIds.Ghosted && !box.Ghosted, box.Option!.Name); // M5 6 u1 (D32): all 49 are settable
            Assert.False(string.IsNullOrWhiteSpace(box.Text), box.Option.Name);
        }

        Assert.Equal("Side By Side Vitals", panel.BoxOf(PlayerOptionTable.SideBySideVitals)!.Text);
        Assert.False(panel.BoxOf(PlayerOptionTable.SideBySideVitals)!.Current); // ACE's default word
        Assert.True(panel.BoxOf(PlayerOptionTable.VividTargetingIndicator)!.Current);
        Assert.True(panel.Boxes.First(static b => b.Option!.Name == "ShowCloak").Current); // word 2 comes from the description too
        Assert.True(panel.Apply!.Ghosted); // nothing changed yet
        Assert.True(panel.Reset!.Ghosted);
    }

    // This rig's stand-in has no world part (AnswerLocally), so the Action API refuses GameAction 0x01A1 as "offline session"; the answered path (the words stored, returned in the next description) is StandInRetail6Tests and the play-check. These tests read what the panel ASKED for from the
    // action log and let the words arrive the way the server's description would (IActionApi.SetSessionOption sets the model's words).
    [RequiresLocalDatsFact]
    public void Apply_sets_the_option_and_the_vitals_window_follows_at_once_while_the_block_waits()
    {
        var (rig, screen, _) = EnterGame(inWorld: true);
        using var _ = rig;
        var panel = screen.OptionsPanel!;
        Assert.True(screen.StackedVitals!.Visible);
        Assert.False(screen.SideBySideVitals!.Visible);
        var options1Before = rig.Session.State.Self.Qualities.CharacterOptions1;

        Assert.True(rig.Click(screen.Root!.GetChildRecursive(0x1000019B)!)); // the toolbar's options button
        rig.Frame();
        Assert.True(Assert.IsType<UiPanel>(panel.Page).OpenTab(0x1000020E)); // the Character tab
        rig.Frame();
        var box = panel.BoxOf(PlayerOptionTable.SideBySideVitals)!;
        Assert.True(panel.ScrollTo(PlayerOptionTable.SideBySideVitals));
        rig.Frame();
        Assert.True(rig.Click(box));
        rig.Frame();
        Assert.True(box.Current);
        Assert.True(screen.StackedVitals.Visible); // a click changes the box, not the option: Apply does (retail's Apply and Reset)
        Assert.False(panel.Apply!.Ghosted);
        Assert.False(panel.Reset!.Ghosted);

        Assert.True(rig.Click(panel.Apply));
        rig.Frame();
        Assert.Equal(options1Before | PlayerQualities.SideBySideVitalsOption, rig.Session.State.Self.Qualities.CharacterOptions1); // the player's words hold it at once
        Assert.False(screen.StackedVitals.Visible);
        Assert.True(screen.SideBySideVitals.Visible);
        Assert.True(screen.Options!.SideBySideVitals);
        Assert.True(box.Saved);
        Assert.True(panel.Apply.Ghosted);
        Assert.True(screen.Options.Unsaved); // the 0x01A1 waits for the next Apply, the log off or 480 s
        Assert.DoesNotContain(rig.Log.Lines, static l => l.Contains("SetCharacterOptions options1=", StringComparison.Ordinal));

        // Reset undoes a pending change; Defaults sets every option's default for Apply to send.
        Assert.True(rig.Click(box));
        Assert.False(box.Current);
        Assert.True(rig.Click(panel.Reset));
        Assert.True(box.Current);
        panel.RestoreDefaults();
        Assert.False(box.Current);
        Assert.Equal(PlayerOptionTable.All.Count(static o => o.Default), panel.Boxes.Count(static b => b.Current));
    }

    [RequiresLocalDatsFact]
    public void An_option_with_no_client_effect_is_not_ghosted_is_set_at_once_and_a_refused_save_keeps_it_waiting()
    {
        var (rig, screen, _) = EnterGame(inWorld: true);
        using var _ = rig;
        var panel = screen.OptionsPanel!;
        var options = screen.Options!;
        var run = PlayerOptionTable.All.First(static o => o.Name == "DisableHouseRestrictionEffects"); // a non-auto-save option (0x01A1) with no client effect
        Assert.False(run.Honoured);
        var was = options.Get(run);
        Assert.NotEqual(UiStateIds.Ghosted, panel.BoxOf(run)!.State);

        Assert.True(options.TrySet(run, !was));
        rig.Frame();
        Assert.Equal(!was, options.Get(run));
        Assert.Equal(1, options.ChangeCount);
        Assert.Contains(rig.Log.Lines, static l => l.Contains("TODO(g6-option-effects): the option DisableHouseRestrictionEffects", StringComparison.Ordinal));
        Assert.DoesNotContain(rig.Log.Lines, static l => l.Contains("ghosted", StringComparison.Ordinal) && l.Contains("DisableHouseRestrictionEffects", StringComparison.Ordinal));

        Assert.True(options.Unsaved);
        Assert.False(options.SaveToServer(force: false)); // this rig's stand-in is an offline session: the Action API refuses the block at once
        rig.Frame();
        Assert.True(options.Unsaved); // the change keeps waiting for the next save
        Assert.Equal(!was, options.Get(run)); // and stays the player's
        Assert.Contains(rig.Log.Lines, static l => l.Contains("the options block (GameAction 0x01A1) was not sent at a save: offline session", StringComparison.Ordinal));
    }

    [RequiresLocalDatsFact]
    public void The_vivid_indicator_option_follows_the_words_the_model_holds()
    {
        var (rig, screen, _) = EnterGame();
        using var _ = rig;
        var options = screen.Options!;
        Assert.True(options.VividTargetingIndicator);
        rig.Session.Actions.SetSessionOption(1, 0x8000, false); // the words as the server returns them
        rig.Frame();
        Assert.False(options.VividTargetingIndicator);
        Assert.Equal(StandInPlayerStats.AceDefaultOptions1 & ~0x8000u, rig.Session.State.Self.Qualities.CharacterOptions1);
    }

    // ------------------------------------------------------------------ the window layout (M5 6 u1, D33)

    [RequiresLocalDatsFact]
    public void A_window_moved_and_a_chat_mask_changed_are_still_so_at_the_next_world_entry()
    {
        var store = new MemoryScreenLayoutStore();
        var (rig, screen, _) = EnterGame(layouts: store);
        using var _ = rig;
        rig.Frame();
        Assert.True(screen.LayoutLoaded);
        var name = Assert.IsType<string>(screen.LayoutFileName);
        Assert.StartsWith("UI-", name, StringComparison.Ordinal);
        Assert.EndsWith(".txt", name, StringComparison.Ordinal);
        Assert.Empty(store.Names); // nothing is written before the player leaves
        var toolbar = screen.Toolbar!;
        var home = (toolbar.Box.X0, toolbar.Box.Y0);
        var moved = (X: home.Item1, Y: Math.Max(0, home.Item2 - 24));
        toolbar.MoveTo(moved.X, moved.Y);
        var chat = screen.Chat!.Windows.First(static w => w.Window.ElementId == GamePlayScreen.MainChatId);
        var defaultMask = chat.TextTypeMask;
        chat.TextTypeMask = defaultMask & ~1UL << 3;

        rig.Flow.QueueUIMode(UiModes.CharacterManagement); // leaving the world writes the layout
        rig.Frame();
        Assert.Contains(name, store.Names);
        Assert.Contains($"<TBAR> X:{moved.X} Y: {moved.Y} ", store.Read(name), StringComparison.Ordinal);

        rig.Flow.QueueUIMode(UiModes.GamePlay);
        rig.Frame();
        rig.Frame();
        var again = Assert.IsType<GamePlayScreen>(rig.Flow.CurrentScreen);
        Assert.NotSame(screen, again);
        Assert.Equal(moved, (again.Toolbar!.Box.X0, again.Toolbar.Box.Y0));
        Assert.Equal(defaultMask & ~1UL << 3, again.Chat!.Windows.First(static w => w.Window.ElementId == GamePlayScreen.MainChatId).TextTypeMask);
    }

    [RequiresLocalDatsFact]
    public void A_resize_saves_the_places_under_the_old_size_loads_the_new_size_and_the_exit_names_the_file_by_the_size_at_the_save()
    {
        var store = new MemoryScreenLayoutStore();
        var (rig, screen, _) = EnterGame(layouts: store);
        using var _ = rig;
        rig.Frame();
        Assert.True(screen.LayoutLoaded);
        var small = Assert.IsType<string>(screen.LayoutFileName);
        Assert.Equal(1, screen.LayoutReads);
        var toolbar = screen.Toolbar!;
        var homeSmall = (toolbar.Box.X0, toolbar.Box.Y0);
        toolbar.MoveTo(homeSmall.Item1, Math.Max(0, homeSmall.Item2 - 24));
        var movedSmall = (toolbar.Box.X0, toolbar.Box.Y0);
        Assert.NotEqual(homeSmall, movedSmall);

        rig.Manager.SetScale(UiScalePolicy.Choose(1280, 720, 1)); // the player drags the window larger
        rig.Frame();

        Assert.Equal(2, screen.LayoutReads); // the new size's file was looked for (retail reloads "#auto" for the new size)
        var large = Assert.IsType<string>(screen.LayoutFileName);
        Assert.NotEqual(small, large);
        Assert.EndsWith("-1280-720.txt", large, StringComparison.Ordinal);
        Assert.False(screen.LastLayoutLoad.Found); // no file for the large size yet: the windows stay as they are
        Assert.Contains($"<TBAR> X:{movedSmall.Item1} Y: {movedSmall.Item2} ", store.Read(small), StringComparison.Ordinal); // the small size's places were written under the small size's name
        Assert.Null(store.Read(large));

        toolbar.MoveTo(10, 10);
        rig.Flow.QueueUIMode(UiModes.CharacterManagement); // leaving the world writes the layout, under the size at the time of the save
        rig.Frame();
        Assert.Contains("<TBAR> X:10 Y: 10 ", store.Read(large), StringComparison.Ordinal);
        Assert.Contains($"<TBAR> X:{movedSmall.Item1} Y: {movedSmall.Item2} ", store.Read(small), StringComparison.Ordinal); // and the small size's file is not overwritten by the large size's places
    }

    // ------------------------------------------------------------------ logout

    [RequiresLocalDatsFact]
    public void The_options_panels_exit_button_asks_first_and_No_stays()
    {
        var (rig, screen, _) = EnterGame();
        using var _ = rig;
        Assert.True(rig.Click(screen.Root!.GetChildRecursive(0x1000019B)!));
        rig.Frame();
        var exit = screen.Root.GetChildRecursive(0x10000203)!;
        Assert.True(rig.Click(exit));
        rig.Frame();

        var dialog = OnlyDialog(rig);
        Assert.IsType<UiConfirmationDialog>(dialog);
        Assert.Equal("This will exit your character from the game world.\n\nAre you sure?", Assert.IsType<UiTextElement>(dialog.GetChildRecursive(UiDialog.TextElement)).Text.Replace("\r", string.Empty, StringComparison.Ordinal));
        Assert.True(screen.Logout!.IsOpen);
        Assert.False(screen.Logout.RequestEndCharacterSession()); // a second one is refused while it is open

        Assert.True(rig.Click(dialog.GetChildRecursive(UiConfirmationDialog.NoButton)!));
        rig.Frame();
        Assert.Empty(rig.Manager.Dialogs.OpenDialogs);
        Assert.False(screen.Logout.IsOpen);
        Assert.Equal(0, screen.Logout.Confirmed);
        Assert.Null(screen.Logout.Last);
        Assert.IsType<GamePlayScreen>(rig.Flow.CurrentScreen);
    }

    [RequiresLocalDatsFact]
    public void Yes_logs_off()
    {
        var (rig, screen, _) = EnterGame();
        using var _ = rig;
        Assert.True(rig.Click(screen.Root!.GetChildRecursive(0x1000019B)!));
        rig.Frame();
        Assert.True(rig.Click(screen.Root.GetChildRecursive(0x10000203)!));
        rig.Frame();
        Assert.True(rig.Click(OnlyDialog(rig).GetChildRecursive(UiConfirmationDialog.YesButton)!));
        rig.Frame();

        Assert.Empty(rig.Manager.Dialogs.OpenDialogs);
        Assert.Equal(1, screen.Logout!.Confirmed);
        Assert.NotNull(screen.Logout.Last);
        Assert.Equal(0, screen.Logout.Refused); // the rig binds no body, so nothing is in the air
        Assert.DoesNotContain(rig.Log.Lines, static l => l.Contains("TODO(g6-logoff-midair)", StringComparison.Ordinal)); // the mid-air refusal is built (EndSessionRules)
    }

    [RequiresLocalDatsFact]
    public void Yes_in_the_air_is_refused_with_retails_spew_line_and_No_is_untouched()
    {
        var (rig, screen, _) = EnterGame();
        using var _ = rig;
        var body = new Panels.EndSessionRulesTests.Body { Contact = false };
        rig.Session.Actions.Move.Bind(body, runByDefault: false);
        Assert.True(rig.Click(screen.Root!.GetChildRecursive(0x1000019B)!));
        rig.Frame();

        Assert.True(rig.Click(screen.Root.GetChildRecursive(0x10000203)!));
        rig.Frame();
        Assert.True(rig.Click(OnlyDialog(rig).GetChildRecursive(UiConfirmationDialog.NoButton)!)); // No: nothing is checked, nothing said
        rig.Frame();
        Assert.Equal(0, screen.Logout!.Refused);
        Assert.False(screen.Chat!.Spew!.Contains(EndSessionRules.MidAirText));

        Assert.True(rig.Click(screen.Root.GetChildRecursive(0x10000203)!));
        rig.Frame();
        Assert.True(rig.Click(OnlyDialog(rig).GetChildRecursive(UiConfirmationDialog.YesButton)!));
        rig.Frame();

        Assert.Equal(1, screen.Logout.Confirmed);
        Assert.Equal(1, screen.Logout.Refused);
        Assert.Null(screen.Logout.Last);
        Assert.True(screen.Chat.Spew.Contains(EndSessionRules.MidAirText)); // gmGamePlayUI::UseTime 0x004EB030: text type 26, the spew box's
        Assert.Equal(UiModes.GamePlay, rig.Flow.CurrentMode);
    }

    [RequiresLocalDatsFact]
    public void The_log_off_indicator_asks_the_logout_confirmation()
    {
        // gmFloatyIndicatorsUI::ListenToElementMessage (11.6096 0x004D3BF0) sends CM_UI::SendNotice_EndCharacterSession(1) for a click on element 0x100000FA, which the floaty indicators window holds,
        // as does gmIndicatorsUI's own window (layout 0x21000015, which the shell does not build).
        var (rig, screen, _) = EnterGame();
        using var _ = rig;
        var button = Assert.IsAssignableFrom<UiButton>(screen.Indicators!.GetChildRecursive(GameIndicators.LogOffIndicatorId));

        Assert.True(rig.Click(button));
        rig.Frame();

        Assert.IsType<UiConfirmationDialog>(OnlyDialog(rig));
        Assert.True(screen.Logout!.IsOpen);
        Assert.Equal(1, screen.IndicatorsUi!.LogOffClicks);
        Assert.True(rig.Click(OnlyDialog(rig).GetChildRecursive(UiConfirmationDialog.NoButton)!));
        rig.Frame();
        Assert.Empty(rig.Manager.Dialogs.OpenDialogs);

        var indicators = Assert.IsAssignableFrom<UiElement>(rig.Manager.CreateRootElement(0x10000016, 0x100000F0)); // gmIndicatorsUI
        Assert.NotNull(indicators.GetChildRecursive(0x100000F9)); // its help indicator
        Assert.NotNull(indicators.GetChildRecursive(GameIndicators.LogOffIndicatorId));
        rig.Manager.DeleteElement(indicators);
    }

    [RequiresLocalDatsFact]
    public void Exit_Game_is_not_gated_by_the_air()
    {
        var (rig, screen, _) = EnterGame();
        using var _ = rig;
        rig.Session.Actions.Move.Bind(new Panels.EndSessionRulesTests.Body { Contact = false }, runByDefault: false);
        Assert.True(rig.Click(screen.Root!.GetChildRecursive(0x1000019B)!));
        rig.Frame();
        Assert.True(rig.Click(screen.Root.GetChildRecursive(0x10000617)!));
        rig.Frame();
        Assert.Empty(rig.Manager.Dialogs.OpenDialogs); // Exit Game asks nothing (D-S03-4)
        rig.Run(0.3);

        Assert.Equal(1, screen.Logout!.ExitConfirmed); // retail's quit-on-logout queues the epilogue before the air check (gmGamePlayUI::UseTime 0x004EB030)
        Assert.Equal(0, screen.Logout.Refused);
        Assert.Equal(UiModes.Epilogue, rig.Flow.CurrentMode);
    }

    // Exit Game asks nothing (retail; D-S03-4) and the other five Gameplay buttons are GameKeyboardWindowTests' (docs/retail-ui.md section 21.8.2).

    [RequiresLocalDatsFact]
    public void The_managers_busy_count_starts_at_zero()
    {
        var (rig, _, _) = EnterGame(describe: false);
        using var _ = rig;
        Assert.Equal(0, rig.Manager.Busy.Count);
    }
}
