using Lifestone.Client.Play;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Dialogs;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Tests.RetailUi.Screens;
using Lifestone.Data.Tests;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The panel seam (M3 2.2 s0, <see cref="GamePanels"/>): a page with a registered controller opens as a page and calls the controller's OnShown, Step and OnHidden; a page without one shows the NotInM3 message;
/// the staged wiring builds one controller a unit. A fake controller stands in for the slices'.
/// </summary>
public sealed class GamePanelsTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint InventoryButton = 0x100001B1;
    private const uint SocialButton = 0x10000197;
    private const uint InventoryPanel = 7;

    private sealed class Fake(uint panelId) : IGamePanel
    {
        public uint PanelId => panelId;

        public int Shown { get; private set; }

        public int Hidden { get; private set; }

        public int Steps { get; private set; }

        public double LastNow { get; private set; }

        public void OnShown() => Shown++;

        public void OnHidden() => Hidden++;

        public void Step(double now)
        {
            Steps++;
            LastNow = now;
        }
    }

    private static GamePlayScreen EnterGame(LoginRig rig)
    {
        rig.Run(2.5);
        rig.Flow.QueueUIMode(UiModes.GamePlay);
        rig.Frame();
        rig.Frame();
        return Assert.IsType<GamePlayScreen>(rig.Flow.CurrentScreen);
    }

    private static string TextOf(UiDialog dialog) => Assert.IsType<UiTextElement>(dialog.GetChildRecursive(UiDialog.TextElement)).Text;

    [RequiresLocalDatsFact]
    public void A_page_without_a_registered_controller_answers_NotInM3_and_the_g6_pages_are_always_built()
    {
        using var rig = new LoginRig(fixture, liveGame: true);
        var screen = EnterGame(rig);
        var panels = Assert.IsType<GamePanels>(screen.PanelControllers);
        Assert.Equal(panels.RegisteredPages.Sum(id => panels.ControllersOf(id).Count), panels.ControllerCount); // M3 2.2: the slices register their pages here, so the count is whatever they added
        foreach (var page in GamePanelHost.Pages)
        {
            var expected = page.PanelId is 3 or 10 || panels.RegisteredPages.Contains(page.PanelId) ? PanelPageKind.Built : PanelPageKind.NotInM3;
            Assert.Equal(expected, screen.PanelHost!.KindOf(page.PanelId));
        }
    }

    /// <summary>
    /// Every page a shell without extra registrations answers NotInM3 for, as a literal list (the panel ids of <see cref="GamePanelHost.Pages"/>): a page a slice builds or drops moves this list and is seen here, where the check above
    /// derives its expectation from <c>RegisteredPages</c> and cannot see it. M4 and later items shrink the list as they build pages.
    /// </summary>
    private static readonly uint[] NotInM3Pages = []; // none: every page is built (the quest page 25 since quest page e1 and e2, the map page 16 since docs/retail-ui.md section 23.15, the social page 12 since its squelch tab, section 23.17, and its allegiance, fellowship and friends tabs, section 23.18, the books page 2 since section 23.19, the support pages 1, 8 and 14 since section 23.23, the mini-game page 9 since section 23.24)

    [Fact]
    public void The_mini_game_page_has_one_frame_for_the_whole_page()
    {
        var frames = PanelFramesPlan.FramesFor([GameMiniGamePage.Page]);
        Assert.Equal(["9-mini-games.png"], frames.Select(PanelFramesPlan.FileName).ToArray());
    }

    [RequiresLocalDatsFact]
    public void The_pages_that_answer_NotInM3_are_exactly_the_pinned_list()
    {
        using var rig = new LoginRig(fixture, liveGame: true);
        var screen = EnterGame(rig);
        var notBuilt = GamePanelHost.Pages.Where(page => screen.PanelHost!.KindOf(page.PanelId) == PanelPageKind.NotInM3).Select(page => page.PanelId).Order().ToArray();

        Assert.Equal(string.Join(",", NotInM3Pages.Order()), string.Join(",", notBuilt));
    }

    [RequiresLocalDatsFact]
    public void A_page_with_a_controller_opens_as_a_page_and_calls_OnShown_Step_and_OnHidden()
    {
        using var rig = new LoginRig(fixture, liveGame: true);
        var screen = EnterGame(rig);
        var panels = screen.PanelControllers!;
        var host = screen.PanelHost!;
        var fake = new Fake(InventoryPanel);
        var other = new Fake(InventoryPanel); // two controllers on one page: the tabs
        panels.RegisterPage(InventoryPanel, fake);
        panels.RegisterPage(InventoryPanel, other);
        Assert.Equal(PanelPageKind.Built, host.KindOf(InventoryPanel));
        Assert.Equal([fake, other], panels.ControllersOf(InventoryPanel).OfType<Fake>().ToArray()); // the inventory slice (b1) has its own controller on the page too
        var button = Assert.IsAssignableFrom<UiButton>(screen.Root!.GetChildRecursive(InventoryButton));

        rig.Frame();
        Assert.Equal(0, fake.Steps); // hidden: no step

        Assert.True(rig.Click(button));
        rig.Frame();
        Assert.Empty(rig.Manager.Dialogs.OpenDialogs); // a page, not the message
        Assert.True(host.IsOpen);
        Assert.Equal(InventoryPanel, host.CurrentPanel);
        Assert.True(host.ElementFor(InventoryPanel)!.Visible);
        Assert.Equal((1, 0, 1, 0), (fake.Shown, fake.Hidden, other.Shown, other.Hidden));

        var steps = fake.Steps;
        rig.Frame();
        rig.Frame();
        Assert.Equal(steps + 2, fake.Steps); // once per shell frame while shown
        Assert.Equal(other.Steps, fake.Steps);
        Assert.Equal(rig.Manager.Now, fake.LastNow);

        Assert.True(rig.Click(button)); // the same button closes it
        rig.Frame();
        Assert.False(host.IsOpen);
        Assert.Equal((1, 1, 1, 1), (fake.Shown, fake.Hidden, other.Shown, other.Hidden));
        steps = fake.Steps;
        rig.Frame();
        Assert.Equal(steps, fake.Steps); // hidden again: no step
    }

    [RequiresLocalDatsFact]
    public void A_page_that_another_replaces_is_hidden_and_the_new_one_shown_and_a_page_without_a_controller_still_says_NotInM3()
    {
        using var rig = new LoginRig(fixture, liveGame: true);
        var screen = EnterGame(rig);
        var panels = screen.PanelControllers!;
        var host = screen.PanelHost!;
        var inventory = new Fake(InventoryPanel);
        var skills = new Fake(11);
        panels.RegisterPage(InventoryPanel, inventory);
        panels.RegisterPage(11, skills);

        host.Toggle(InventoryPanel);
        rig.Frame();
        host.Toggle(11);
        rig.Frame();
        Assert.Equal(11u, host.CurrentPanel);
        Assert.Equal((1, 1), (inventory.Shown, inventory.Hidden));
        Assert.Equal((1, 0), (skills.Shown, skills.Hidden));

        // A page with no controller (every page is built, so the mini-game page with its handler withheld): its toggle shows the message and the shown page stays.
        const uint unbuilt = 9;
        Assert.True(host.ElementFor(unbuilt)?.VisibilityToggleAction is > 0);
        host.WithholdPageHandler(unbuilt);
        Assert.True(host.Toggle(unbuilt));
        rig.Frame();
        var dialog = Assert.Single(rig.Manager.Dialogs.OpenDialogs);
        Assert.StartsWith(NotInM3.Prefix, TextOf(dialog), StringComparison.Ordinal);
        Assert.Equal(11u, host.CurrentPanel);
        Assert.Equal(PanelPageKind.NotInM3, host.KindOf(unbuilt));

        // The social page has controllers (its allegiance, fellowship, friends and squelch tabs): its button shows the page in place of the shown one.
        rig.Manager.Dialogs.CloseDialog(dialog.Context);
        var social = Assert.IsAssignableFrom<UiButton>(screen.Root!.GetChildRecursive(SocialButton));
        Assert.True(rig.Click(social));
        rig.Frame();
        Assert.Empty(rig.Manager.Dialogs.OpenDialogs);
        Assert.Equal(12u, host.CurrentPanel);
        Assert.Equal(PanelPageKind.Built, host.KindOf(12));
    }

    [RequiresLocalDatsFact]
    public void The_staged_wiring_builds_one_controller_a_unit_and_registers_what_each_returns()
    {
        using var rig = new LoginRig(fixture, liveGame: true);
        var screen = EnterGame(rig);
        var ready = screen.PanelControllers!;

        var panels = new GamePanels(ready.Context, screen.PanelHost!, screen);
        var built = new List<int>();
        // Pages 12 and 14 belong to no slice of M3 2.2 (the slices' controllers are queued after these four by Build and are units of their own).
        panels.Queue(p => { built.Add(1); return new Fake(12); });
        panels.Queue(p => { built.Add(2); return new Fake(12); });
        panels.Queue(p => { built.Add(3); return null; }); // a page missing from the layout: nothing registered, the unit still yields
        panels.Queue(p => { built.Add(4); return new Fake(14); });

        var units = 0;
        var wiring = panels.Build();
        while (wiring.MoveNext())
        {
            units++;
            Assert.Equal(Math.Min(units, 4), built.Count); // exactly one construction between two yields
        }

        Assert.True(units >= 4);
        Assert.True(panels.ControllerCount >= 3);
        Assert.Equal(2, panels.ControllersOf(12).OfType<Fake>().Count()); // beside the social page's own controllers (its four tabs)
        Assert.Single(panels.ControllersOf(14).OfType<Fake>()); // beside the assistance page's own controller
        Assert.Equal(PanelPageKind.Built, screen.PanelHost!.KindOf(14));
    }

    [RequiresLocalDatsFact]
    public void A_controller_queued_in_steps_runs_one_step_a_unit_and_is_registered_after_its_last()
    {
        using var rig = new LoginRig(fixture, liveGame: true);
        var screen = EnterGame(rig);
        var panels = new GamePanels(screen.PanelControllers!.Context, screen.PanelHost!, screen);
        var steps = new List<int>();

        // Scripted unit lengths in ms, one per build unit in order (the second step of ThreeSteps is the slowest): no wall clock.
        double[] unitMilliseconds = [1, 20, 1, 1, 1];
        long now = 0;
        var reads = 0;
        panels.Timestamp = () =>
        {
            if (reads++ % 2 == 1)
            {
                var unit = reads / 2 - 1; // later units (the real slices queued before these two) take no time
                now += unit < unitMilliseconds.Length ? (long)(unitMilliseconds[unit] * System.Diagnostics.Stopwatch.Frequency / 1000) : 0;
            }

            return now;
        };

        IEnumerable<IGamePanel?> ThreeSteps(GamePanels p)
        {
            steps.Add(1);
            yield return null;
            steps.Add(2);
            yield return null;
            steps.Add(3);
            yield return new Fake(14);
        }

        IEnumerable<IGamePanel?> PageMissing(GamePanels p)
        {
            steps.Add(9);
            yield return null;
        }

        panels.QueueSteps(ThreeSteps);
        panels.QueueSteps(PageMissing);
        var wiring = panels.Build();
        var units = 0;
        while (wiring.MoveNext() && units < 4)
        {
            units++;
            Assert.Equal(units, steps.Count); // exactly one step between two yields
            Assert.Equal(units >= 3, panels.ControllersOf(14).OfType<Fake>().Any()); // registered with its last step, not before
        }

        Assert.Equal(new[] { 1, 2, 3, 9 }, steps);
        Assert.Equal("Fake step 2 of 3", panels.LongestControllerName);
        while (wiring.MoveNext())
        {
        }

        Assert.Single(panels.ControllersOf(14).OfType<Fake>()); // a build that ends without a controller registers nothing
    }

    [RequiresLocalDatsFact]
    public void The_staged_shell_runs_the_panel_wiring_inside_its_units()
    {
        using var rig = new LoginRig(fixture, liveGame: true, stageShell: true);
        rig.Run(2.5);
        rig.Flow.QueueUIMode(UiModes.GamePlay);
        rig.Frame();
        var screen = Assert.IsType<GamePlayScreen>(rig.Flow.CurrentScreen);
        for (var i = 0; i < 400 && !screen.IsBuilt; i++)
        {
            rig.Frame();
        }

        Assert.True(screen.IsBuilt);
        Assert.NotNull(screen.PanelControllers);
        Assert.NotNull(screen.CharacterInfo); // the controllers are built after the shell's own
        Assert.NotNull(screen.IndicatorsUi);
    }

    [RequiresLocalDatsFact]
    public void The_S10_seam_wires_the_stack_split_the_drag_and_the_inventory_buttons_drop_on_the_inventory_page()
    {
        // Retail-gap S10 (docs/retail-ui.md sections 21.7 and 23.10): QueueS10 builds one GameStackWiring on page 7 after the page's own controller, the paperdoll and the container window.
        using var rig = new LoginRig(fixture, liveGame: true, stageShell: true);
        rig.Run(2.5);
        rig.Flow.QueueUIMode(UiModes.GamePlay);
        rig.Frame();
        var screen = Assert.IsType<GamePlayScreen>(rig.Flow.CurrentScreen);
        for (var i = 0; i < 400 && !screen.IsBuilt; i++)
        {
            rig.Frame();
        }

        var wiring = Assert.Single(screen.PanelControllers!.ControllersOf(7).OfType<GameStackWiring>());
        Assert.Same(wiring.Split, screen.SelectionUi!.Split);
        Assert.NotNull(wiring.PackDrop);
        Assert.Same(screen.PanelControllers.WorldDrop, wiring.WorldDrop);
        Assert.Equal(4, wiring.Lists.Count); // the pack list, the side packs, the player's cell and the container window's row
        Assert.NotNull(rig.Manager.Input.Drag.AmountOf);
        Assert.True(rig.Manager.Input.Drag.IsTarget(screen.Toolbar!.GetChildRecursive(GameToolbarPackDrop.InventoryButtonId)!));

        // The world keys' split key and the hotbar's focus guard reach the same split (gmToolbarUI::RecvNotice_SplitStack 0x004BDF30, ListenToGlobalMessage 0x004BF170).
        var keys = Assert.IsType<GameWorldKeys>(screen.PanelControllers.WorldKeys);
        Assert.NotNull(keys.BeginStackSplit);
        Assert.False(keys.BeginStackSplit!()); // nothing is selected, so there is no stack to type an amount for
        var hotbar = Assert.IsType<Lifestone.Client.RetailUi.Toolbar.GameHotbar>(screen.ToolbarUi?.Hotbar);
        Assert.NotNull(hotbar.StackBoxHasFocus);
        Assert.False(hotbar.StackBoxHasFocus!());
        rig.Manager.SetFocusElement(wiring.Split.EntryBox);
        Assert.True(hotbar.StackBoxHasFocus!());
    }

    [RequiresLocalDatsFact]
    public void The_S11_seam_gives_the_stack_split_the_vendor_the_window_shows()
    {
        // docs/retail-ui.md section 23.11: gmToolbarUI::HandleSelectionChanged (11.6096 0x004C0010) starts a vendor's shop stack at one, so the split reads the open vendor from the vendor window.
        using var rig = new LoginRig(fixture, liveGame: true, stageShell: true);
        rig.Run(2.5);
        rig.Flow.QueueUIMode(UiModes.GamePlay);
        rig.Frame();
        var screen = Assert.IsType<GamePlayScreen>(rig.Flow.CurrentScreen);
        for (var i = 0; i < 400 && !screen.IsBuilt; i++)
        {
            rig.Frame();
        }

        var window = Assert.IsType<GameVendorPanel>(screen.Root!.GetChildRecursive(GameVendorPanel.WindowId));
        var split = screen.SelectionUi!.Split!;
        Assert.NotNull(split.OpenVendor);
        Assert.False(window.Visible);
        Assert.Equal(0u, split.OpenVendor!()); // no vendor window shows
        Assert.Equal(window.ShownVendor, split.OpenVendor!());
    }

    [RequiresLocalDatsFact]
    public void No_frame_of_the_staged_build_shows_the_combat_or_spellcasting_window_or_their_floaty_in_non_combat()
    {
        // M3 3.2 fix B (3.2-R9): the layout shows the two windows by default; their PostInit hides them (and the floaty that holds them), so the frames between the root and the controllers' Attach draw neither.
        using var rig = new LoginRig(fixture, liveGame: true, stageShell: true);
        rig.Run(2.5);
        rig.Flow.QueueUIMode(UiModes.GamePlay);
        rig.Frame();
        var screen = Assert.IsType<GamePlayScreen>(rig.Flow.CurrentScreen);
        var framesWithRootBeforeBuilt = 0;
        for (var i = 0; i < 400 && !screen.IsBuilt; i++)
        {
            rig.Frame();
            if (screen.Root is { } root)
            {
                if (!screen.IsBuilt)
                {
                    framesWithRootBeforeBuilt++;
                }

                var combat = root.GetChildRecursive(GameCombatPanel.WindowId);
                var spells = root.GetChildRecursive(GameSpellcastingPanel.WindowId);
                Assert.NotNull(combat);
                Assert.NotNull(spells);
                Assert.False(combat.Visible, $"the combat window shows at build frame {i}");
                Assert.False(spells.Visible, $"the spellcasting window shows at build frame {i}");
                Assert.False(spells.Parent!.Visible, $"their floaty shows at build frame {i}");
            }
        }

        Assert.True(screen.IsBuilt);
        Assert.True(framesWithRootBeforeBuilt > 0, "the build left no frame between the root and the last controller to look at");
        Assert.False(screen.Root!.GetChildRecursive(GameSpellcastingPanel.WindowId)!.Parent!.Visible); // built, in NonCombat: still hidden
    }

    [Fact]
    public void The_panel_frames_name_each_page_by_its_id_and_name_and_go_under_panels()
    {
        Assert.Equal("11-skills-and-attributes.png", PanelFramesPlan.FileName(GamePanelHost.Pages.Single(p => p.PanelId == 11)));
        Assert.Equal("7-inventory-backpack-and-paperdoll.png", PanelFramesPlan.FileName(GamePanelHost.Pages.Single(p => p.PanelId == 7)));
        Assert.Equal("out/800x600/panels", PanelFramesPlan.FolderFor("out/800x600/"));
        Assert.Equal([11u, 7u], PanelFramesPlan.PagesWithFrames([11u, 7u, 99u]).Select(p => p.PanelId).Reverse().ToArray()); // in the host's page order, unknown ids dropped
        Assert.Empty(PanelFramesPlan.PagesWithFrames([]));
        Assert.Equal("panel frames done captured=3 failures=0", PanelFramesPlan.Verdict(3, 0));
    }

    [Fact]
    public void The_panel_frames_are_one_per_page_and_tab_and_the_file_names_say_the_tab()
    {
        // M3 2.2 fix B, 2.2-R4: 11 attributes and skills, 13 spellbook and components, then 7, 4, 5, 15 once each.
        var frames = PanelFramesPlan.FramesFor([7u, 11u, 13u, 4u, 5u, 15u, 99u]);
        Assert.Equal(
            ["7-inventory-backpack-and-paperdoll.png", "11a-attributes.png", "11b-skills.png", "11c-titles.png", "13a-spellbook.png", "13b-components.png", "4-beneficial-effects.png", "5-harmful-effects.png", "15-vitae.png"],
            frames.Select(PanelFramesPlan.FileName).ToArray());
        Assert.Equal([0x10000228u, 0x10000229u, 0x10000538u], frames.Where(f => f.Page.PanelId == 11).Select(f => f.TabButton).ToArray()); // retail-gap S15: the titles tab
        Assert.Equal([0x100002A9u, 0x100002AAu], frames.Where(f => f.Page.PanelId == 13).Select(f => f.TabButton).ToArray());
        Assert.All(frames.Where(f => f.Page.PanelId is not (11 or 13)), f => Assert.Equal(0u, f.TabButton));
        Assert.Empty(PanelFramesPlan.FramesFor([]));
    }

    [Fact]
    public void The_social_page_has_a_frame_per_tab_through_their_tab_headers()
    {
        // The layout's tab list (property 0x2E) of page 12: allegiance 0x1000028C, fellowship 0x1000028E, friends 0x10000512, squelch 0x1000053B.
        var frames = PanelFramesPlan.FramesFor([12u]);
        Assert.Equal(["12a-allegiance.png", "12b-fellowship.png", "12c-friends.png", "12d-squelch.png"], frames.Select(PanelFramesPlan.FileName).ToArray());
        Assert.Equal([0x1000028Cu, 0x1000028Eu, 0x10000512u, 0x1000053Bu], frames.Select(f => f.TabButton).ToArray());
    }

    [Fact]
    public void The_map_page_has_a_frame_per_tab_map_and_house_through_their_tab_headers()
    {
        // docs/retail-ui.md section 23.15: the layout's tab list (property 0x2E) pairs header 0x100001F3 with the map tab 0x100001F6 and 0x100001F4 with the house tab 0x100001F7.
        var frames = PanelFramesPlan.FramesFor([16u]);
        Assert.Equal(["16a-map.png", "16b-house.png"], frames.Select(PanelFramesPlan.FileName).ToArray());
        Assert.Equal([0x100001F3u, 0x100001F4u], frames.Select(f => f.TabButton).ToArray());
    }

    [Fact]
    public void The_quest_page_has_a_frame_per_tab_contracts_journal_and_page_list_through_their_tab_headers()
    {
        // docs/retail-ui.md section 23.14: the layout's tab list (property 0x2E) pairs header 0x100005D3 with the contracts page, 0x10000560 with the journal, 0x10000561 with the page list.
        var frames = PanelFramesPlan.FramesFor([25u]);
        Assert.Equal(["25a-contracts.png", "25b-journal.png", "25c-pagelist.png"], frames.Select(PanelFramesPlan.FileName).ToArray());
        Assert.Equal([0x100005D3u, 0x10000560u, 0x10000561u], frames.Select(f => f.TabButton).ToArray());
    }

    [Fact]
    public void The_panel_shots_option_is_parsed_and_registered()
    {
        Assert.Equal("cache/x", PlayOptions.Parse(["--play-panel-shots=cache/x"]).PanelShotsDirectory);
        Assert.Null(PlayOptions.Parse([]).PanelShotsDirectory);
        Assert.NotEmpty(PlayOptions.Parse(["--play-panel-shots"]).Errors);
        Assert.Contains(Lifestone.Client.Options.OptionCatalog.Play().Options, o => o.Name == "--play-panel-shots");
    }
}
