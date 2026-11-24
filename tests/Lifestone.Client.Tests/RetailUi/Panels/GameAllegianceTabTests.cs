using System.Collections.Immutable;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Dialogs;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.StandIn;
using Lifestone.Client.Session.State;
using Lifestone.Client.Tests.RetailUi.Screens;
using Lifestone.Client.Tests.Session;
using Lifestone.Data.Tests;
using Lifestone.Data.Ui;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Session;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// Retail-gap S07: the social page's allegiance tab over the real layout (<see cref="GameAllegianceTab"/>; docs/retail-ui.md section 23.18.1), through the shell the game builds (the seam
/// <c>GamePanels.S07.cs</c>) and the stand-in server's scripted allegiance: built on page 12, it asks at its build with the busy count up and the answer clears it; show and hide ask on and off; a tree
/// draws the blocks and the rows of the dats' template; the buttons ask and send; a swear request opens the tab's own dialog. The names are made up.
/// </summary>
public sealed class GameAllegianceTabTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint Monarch = 0x7E000101;
    private const uint Patron = 0x7E000102;
    private const uint VassalA = 0x7E000201;
    private const uint VassalB = 0x7E000202;
    private const uint Candidate = 0x7E000301;

    private static readonly StandInAllegiance Tree = new(
        "(stand-in) Order",
        new StandInAllegianceMember(Monarch, "(stand-in) Monarch", 3, 60),
        new StandInAllegianceMember(Patron, "(stand-in) Patron", 2, 40, LoggedIn: false),
        [new StandInAllegianceMember(VassalA, "(stand-in) Vassal A", 1, 10, CpTithed: 55), new StandInAllegianceMember(VassalB, "(stand-in) Vassal B", 1, 11, LoggedIn: false, CpTithed: 66)],
        PlayerPassUp: 1234);

    private sealed class Rig(LoginRig login, GamePlayScreen screen, GameStateReducer reducer) : IDisposable
    {
        public LoginRig Login { get; } = login;

        public GamePlayScreen Screen { get; } = screen;

        public StandInWorld World => reducer.LocalResponder!.World!;

        public StandInResponder Responder => reducer.LocalResponder!;

        public IAcSessionSink Sink => reducer;

        public GameAllegianceTab Tab => Assert.Single(Screen.PanelControllers!.ControllersOf(GameAllegianceTab.Page).OfType<GameAllegianceTab>());

        public void Dispose() => Login.Dispose();

        public void OpenPage()
        {
            if (!Tab.Tab.IsShown)
            {
                Assert.True(Screen.PanelHost!.Toggle(GameAllegianceTab.Page));
                Login.Frame();
            }

            Assert.True(Tab.Tab.IsShown);
        }

        public void Yes(uint dialog)
        {
            var open = Assert.IsAssignableFrom<UiDialog>(Login.Dialog(dialog));
            Assert.True(Login.Click(open.GetChildRecursive(UiConfirmationDialog.YesButton)!));
            Login.Frame();
        }

        public string Render(string token, params (string Name, string Value)[] texts)
        {
            var strings = Login.Manager.Services.Strings!;
            Assert.True(strings.TryReference(AllegianceRules.TableEnum, token, out var reference));
            var variables = new UiStringVariables();
            foreach (var (name, value) in texts)
            {
                variables.SetText(name, value);
            }

            Assert.True(strings.TryGetString(reference, variables, out var text));
            return text;
        }
    }

    private Rig EnterWorld(StandInVisit? visit = null, UiRetailGlitches glitches = UiRetailGlitches.None)
    {
        IInboundMessageHandler? handler = null;
        var login = new LoginRig(fixture, h =>
        {
            handler = h;
            StandInSessions.DataCheckThenCharacterSelect(h, TimeSpan.FromSeconds(2));
            StandInSessions.AnswerLocally(h, TimeSpan.FromSeconds(0.6));
        }, liveGame: true, glitches: glitches);
        login.Run(2.5);
        StandInSessions.AnswerWorld(handler!, visit ?? new StandInVisit(), TimeSpan.FromSeconds(0.1));
        login.Flow.QueueUIMode(Lifestone.Client.RetailUi.Flow.UiModes.GamePlay);
        login.Frame();
        login.Frame();
        var screen = Assert.IsType<GamePlayScreen>(login.Flow.CurrentScreen);
        var sink = Assert.IsAssignableFrom<IAcSessionSink>(handler);
        sink.OnSessionEvent(SessionEvent.PhaseChanged(login.Time.GetTimestamp(), SessionPhase.CharacterSelect, SessionPhase.InWorld));
        sink.OnPlayerCreate(new InboundContext(0, MessageQueue.SmartBox, 0), new PlayerCreateMsg(ReducerHarness.PlayerGuid));
        sink.OnCreateObject(new InboundContext(0, MessageQueue.SmartBox, 0), ReducerHarness.Create(ReducerHarness.PlayerGuid, ReducerHarness.Stamps(), ReducerHarness.Position(0xA9B40019), name: "Tester"), isUpdate: false); // the player's body: the tab asks once the player is in the world
        login.Frame();
        Assert.True(login.RunUntil(() => screen.PanelControllers?.ControllersOf(GameAllegianceTab.Page).OfType<GameAllegianceTab>().Any() == true, 5), "the allegiance tab was not built");
        var rig = new Rig(login, screen, Assert.IsType<GameStateReducer>(handler));
        Assert.True(login.RunUntil(() => rig.Tab.Updates >= 1 && !rig.Tab.Awaiting, 5), "the stand-in did not answer the update request: " + string.Join(" | ", login.Log.Lines.Where(static l => l.Contains("llegiance", StringComparison.Ordinal))));
        return rig;
    }

    [RequiresLocalDatsFact]
    public void The_tab_is_built_on_page_12_and_asks_at_its_build_with_the_busy_count_up_until_the_answer()
    {
        using var rig = EnterWorld();
        Assert.Equal(PanelPageKind.Built, rig.Screen.PanelHost!.KindOf(GameAllegianceTab.Page));
        Assert.Contains((0x001Fu, 1u), rig.World.AllegianceSends);
        Assert.False(rig.Tab.Awaiting);
        Assert.Equal(0, rig.Login.Manager.Busy.Count);

        // ACE's no-allegiance answer: no monarch, no patron, no rows, every button ghosted.
        Assert.False(rig.Tab.MonarchShown);
        Assert.False(rig.Tab.PatronShown);
        Assert.Empty(rig.Tab.RowElements);
        Assert.Equal((UiStateIds.Ghosted, UiStateIds.Ghosted, UiStateIds.Ghosted), (rig.Tab.SwearState, rig.Tab.BreakState, rig.Tab.KickState));
    }

    // UpdatePlayerData (11.6096 0x00491610) reads the rank with CBaseQualities::InqInt(0x1E, raw 0), which applies the player's int enchantments (CEnchantmentRegistry::EnchantInt 0x00595710);
    // RecvNotice_EnchantmentsChanged (0x00492330) re-runs it. No allegiance record: the rank is 0, so the property 0 shows the plain line and a +2 enchantment the buffed one.
    [RequiresLocalDatsFact]
    public void An_enchantment_of_the_rank_shows_the_buffed_line()
    {
        using var rig = EnterWorld();
        rig.Login.Session.UseStatTablesFrom(fixture.Dats); // the shipped quality filter, which keeps AllegianceRank: with none, retail leaves every int raw
        var context = new InboundContext(0, MessageQueue.SmartBox, 0);
        rig.Sink.OnPrivateUpdate(context, new PrivateUpdateMsg(PrivateUpdateKind.PropertyInt, 1, AllegianceRules.RankProperty, 0, default, default, default));
        rig.Login.Frame();
        Assert.NotEqual(AllegianceRules.RankBuffedState, rig.Tab.PlayerRankState);
        var plain = rig.Tab.PlayerRankText;

        const uint AdditiveInt = 0x2000000 | EnchantmentRules.Additive | 0x1000 | EnchantmentRules.IntKind;
        var buff = new EnchantmentDesc(4001, 1, 901, 0, 100, 0, -1.0, 0x50000001, 0f, 0f, 0.0, AdditiveInt, AllegianceRules.RankProperty, 2f, 0, EnchantmentBucket.Additive);
        rig.Sink.OnMagicUpdateEnchantment(context, new GameEventHeader(1, 1, 0x02C2), new MagicUpdateEnchantmentEvent(buff));
        rig.Login.Frame();
        Assert.Equal(AllegianceRules.RankBuffedState, rig.Tab.PlayerRankState);
        Assert.NotEqual(plain, rig.Tab.PlayerRankText);
        Assert.True(rig.Login.Session.State.Self.Qualities!.TryGetEnchantedInt(AllegianceRules.RankProperty, out var shown));
        Assert.Equal(2, shown);
    }

    [RequiresLocalDatsFact]
    public void Showing_asks_on_and_hiding_asks_off()
    {
        using var rig = EnterWorld();
        var before = rig.Tab.Requests.Count;
        rig.OpenPage();
        rig.Login.Frame();
        Assert.True(rig.Tab.Requests.Count > before);
        Assert.True(rig.Tab.Requests.LastOn);
        Assert.True(rig.Login.RunUntil(() => !rig.Tab.Awaiting, 3));

        Assert.True(rig.Screen.PanelHost!.Toggle(GameAllegianceTab.Page));
        rig.Login.Frame();
        Assert.False(rig.Tab.Requests.LastOn);
        Assert.True(rig.Login.RunUntil(() => rig.World.AllegianceSends.Contains((0x001Fu, 0u)), 3));
        Assert.Equal(0, rig.Login.Manager.Busy.Count);
    }

    [RequiresLocalDatsFact]
    public void A_scripted_tree_draws_the_blocks_and_the_rows_of_the_template()
    {
        using var rig = EnterWorld(new StandInVisit { Allegiance = Tree });
        var tab = rig.Tab;
        Assert.True(tab.MonarchShown);
        Assert.Equal(rig.Render(AllegianceRules.MonarchLabel), tab.MonarchLabelText);
        Assert.False(tab.PassUpShown); // the patron is not the monarch
        Assert.Equal(UiStateIds.Normal, tab.MonarchState);
        Assert.Equal(rig.Render(AllegianceRules.CharacterName, ("NAME", ExamineCreatureLines.AllegianceTitle(3, 1, 2) + " (stand-in) Monarch")), tab.MonarchNameText);
        Assert.True(tab.PatronShown);
        Assert.Equal(UiStateIds.Ghosted, tab.PatronState); // offline
        Assert.Equal(rig.Render(AllegianceRules.CharacterName, ("NAME", "(stand-in) Order")), tab.AllegianceNameText);

        // Two rows of template 0, in the reverse of the wire's order, each with its guid; the offline one's mark shows.
        Assert.Equal(2, tab.RowElements.Count);
        Assert.Equal([VassalB, VassalA], tab.VassalRows.Select(static r => r.Guid));
        var rowB = tab.RowElements[0];
        Assert.True(rowB.InqProperty(GameAllegianceTab.RowInstanceIdProperty, out var iid));
        Assert.Equal(VassalB, Assert.IsType<UiInstanceIdProperty>(iid).Value);
        Assert.True(rowB.GetChildRecursive(GameAllegianceTab.RowOfflineId)!.Visible);
        Assert.False(tab.RowElements[1].GetChildRecursive(GameAllegianceTab.RowOfflineId)!.Visible);
        Assert.EndsWith("(stand-in) Vassal B", Assert.IsAssignableFrom<UiTextElement>(rowB.GetChildRecursive(GameAllegianceTab.RowNameId)).Text, StringComparison.Ordinal);

        Assert.Equal(UiStateIds.Normal, tab.BreakState);
        Assert.Equal(UiStateIds.Ghosted, tab.SwearState);
        Assert.Equal(UiStateIds.Ghosted, tab.KickState);
    }

    [RequiresLocalDatsFact]
    public void The_tabs_talk_focus_enables_drive_the_main_chats_rows()
    {
        using var rig = EnterWorld(new StandInVisit { Allegiance = Tree });
        var chat = rig.Screen.Chat!;
        Assert.Equal((false, true, true), rig.Tab.TalkFocusNow); // the patron is offline; the monarch and a vassal are online
        Assert.True(chat.FocusRules.GroupRowsDriven);
        Assert.False(chat.IsFocusEnabled(Lifestone.Client.RetailUi.Chat.TalkFocus.Patron));
        Assert.True(chat.IsFocusEnabled(Lifestone.Client.RetailUi.Chat.TalkFocus.Monarch));
        Assert.True(chat.IsFocusEnabled(Lifestone.Client.RetailUi.Chat.TalkFocus.Vassals));
        Assert.DoesNotContain(rig.Login.Log.Lines, static l => l.Contains("TODO(allegiance-talk-focus)", StringComparison.Ordinal));
    }

    [RequiresLocalDatsFact]
    public void A_selected_row_enables_kick_escape_clears_it_and_kick_asks_then_breaks_with_the_guid_it_opened_with()
    {
        using var rig = EnterWorld(new StandInVisit { Allegiance = Tree });
        rig.OpenPage();
        var tab = rig.Tab;
        tab.VassalList!.SetSelectedItem(tab.RowElements[0], true);
        Assert.Equal(VassalB, tab.SelectedVassal);
        Assert.Equal(UiStateIds.Normal, tab.KickState);

        tab.ListenToGlobalMessage(UiGlobalMessageIds.ActionStart, GameAllegianceTab.ClearSelectionAction);
        Assert.Equal(0u, tab.SelectedVassal);
        Assert.Equal(UiStateIds.Ghosted, tab.KickState);

        tab.VassalList!.SetSelectedItem(tab.RowElements[0], true);
        Assert.True(rig.Login.Click(tab.Buttons.Kick!));
        rig.Login.Frame();
        var kick = tab.OpenDialogs.Kick;
        Assert.NotEqual(0u, kick);
        tab.Update(); // a flush while the dialog is open does not change the guid Yes sends
        rig.Yes(kick);
        Assert.True(rig.Login.RunUntil(() => rig.World.AllegianceSends.Contains((0x001Eu, VassalB)), 3));
        Assert.True(rig.Login.RunUntil(() => tab.RowElements.Count == 1, 3));
        Assert.Equal(VassalA, tab.VassalRows[0].Guid);
    }

    [RequiresLocalDatsFact]
    public void Break_asks_then_sends_the_patrons_guid()
    {
        using var rig = EnterWorld(new StandInVisit { Allegiance = Tree });
        rig.OpenPage();
        Assert.True(rig.Login.Click(rig.Tab.Buttons.Break!));
        rig.Login.Frame();
        Assert.NotEqual(0u, rig.Tab.OpenDialogs.Break);
        rig.Yes(rig.Tab.OpenDialogs.Break);
        Assert.True(rig.Login.RunUntil(() => rig.World.AllegianceSends.Contains((0x001Eu, Patron)), 3));
        Assert.True(rig.Login.RunUntil(() => !rig.Tab.PatronShown && !rig.Tab.MonarchShown, 3));
        Assert.Equal(UiStateIds.Ghosted, rig.Tab.BreakState);
    }

    [RequiresLocalDatsFact]
    public void Swear_asks_for_the_selected_player_then_sends_and_the_update_shows_the_patron()
    {
        var candidate = new StandInObject(Candidate, "(stand-in) Candidate", default, DescriptionFlags: 0x8);
        using var rig = EnterWorld();
        rig.World.PlaceObject(candidate, ReducerHarness.Position(0xA9B40019));
        Assert.True(rig.Login.RunUntil(() => rig.Login.Session.State.Objects.TryGet(Candidate, out _), 3));
        rig.OpenPage();
        rig.Screen.SelectionUi!.SelectedProvider = static () => Candidate;
        rig.Login.Frame();
        rig.Login.Frame();
        Assert.Equal(UiStateIds.Normal, rig.Tab.SwearState);
        Assert.True(rig.Login.Click(rig.Tab.Buttons.Swear!));
        rig.Login.Frame();
        Assert.NotEqual(0u, rig.Tab.OpenDialogs.Swear);
        rig.Yes(rig.Tab.OpenDialogs.Swear);
        Assert.True(rig.Login.RunUntil(() => rig.World.AllegianceSends.Contains((0x001Du, Candidate)), 3));
        Assert.True(rig.Login.RunUntil(() => rig.Tab.MonarchShown, 3));
        Assert.Equal(rig.Render(AllegianceRules.PatronSlashMonarchLabel), rig.Tab.MonarchLabelText);
        Assert.True(rig.Tab.PassUpShown);
        Assert.Equal(UiStateIds.Ghosted, rig.Tab.SwearState); // a patron now
        Assert.Equal(Candidate, rig.World.Allegiance!.Monarch!.Guid);
    }

    [RequiresLocalDatsFact]
    public void A_swear_request_opens_the_tabs_dialog_not_the_gameplay_one_and_yes_answers_it()
    {
        using var rig = EnterWorld();
        var context = rig.World.AskSwearRequest("(stand-in) Hopeful");
        Assert.True(rig.Login.RunUntil(() => rig.Tab.OpenDialogs.Accept != 0, 3));
        Assert.Equal(0, rig.Screen.Confirmations!.Open);
        Assert.Equal(context, rig.Tab.AcceptContext);
        rig.Yes(rig.Tab.OpenDialogs.Accept);
        Assert.True(rig.Login.RunUntil(() => rig.World.QuestionAnswers.Contains((1u, context, true)), 3));
        Assert.True(rig.Login.RunUntil(() => rig.Tab.RowElements.Count == 1, 3));
    }

    [RequiresLocalDatsTheory]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    public void The_servers_close_shuts_the_accept_dialog_and_only_retails_flag_answers_no(bool retail, int noes)
    {
        using var rig = EnterWorld(glitches: retail ? UiRetailGlitches.AllegianceTab : UiRetailGlitches.None);
        var context = rig.World.AskSwearRequest("(stand-in) Hopeful");
        Assert.True(rig.Login.RunUntil(() => rig.Tab.OpenDialogs.Accept != 0, 3));
        rig.Sink.OnConfirmationDone(new InboundContext(0, MessageQueue.SmartBox, 0), new GameEventHeader(ReducerHarness.PlayerGuid, 0, 0x0276), new ConfirmationDoneEvent(1, context));
        rig.Login.Frame();
        Assert.Equal(0u, rig.Tab.OpenDialogs.Accept);
        rig.Login.Run(0.5);

        // Only the flag makes the No (RespondToConfirmation type 1, that context, not accepted); the Action API refuses a reply to a type-1 question the server closed, so no 0x0275 reaches the wire either way.
        Assert.Equal(noes, rig.Login.Log.Lines.Count(static l => l.Contains("retail answers No", StringComparison.Ordinal)));
        if (retail)
        {
            var no = Assert.IsAssignableFrom<ActionHandle>(rig.Tab.RetailNo);
            Assert.Equal(ActionKind.RespondToConfirmation, no.Kind);
            Assert.Contains("type=1 context=" + context + " accepted=0", no.Summary, StringComparison.Ordinal);
            Assert.Equal(ActionOutcomeKind.Refused, no.Outcome!.Value.Kind);
        }
        else
        {
            Assert.Null(rig.Tab.RetailNo);
        }

        Assert.DoesNotContain(rig.Responder.ActionSends, a => a.Type == GameActionTypes.ConfirmationResponse && a.Second == context);
        Assert.DoesNotContain(rig.World.QuestionAnswers, a => a.Context == context);
    }

    [RequiresLocalDatsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_login_notice_writes_the_line_and_only_the_fix_marks_the_member(bool retail)
    {
        using var rig = EnterWorld(new StandInVisit { Allegiance = Tree }, retail ? UiRetailGlitches.AllegianceTab : UiRetailGlitches.None);
        Assert.Equal(UiStateIds.Ghosted, rig.Tab.PatronState);
        rig.Sink.OnAllegianceLoginNotification(new InboundContext(0, MessageQueue.SmartBox, 0), new GameEventHeader(ReducerHarness.PlayerGuid, 0, 0x027A), new AllegianceLoginNotificationEvent(Patron, true));
        rig.Login.Frame();
        var chat = rig.Login.Session.State.Chat;
        Assert.Equal("(stand-in) Patron is logged in.", chat[chat.Count - 1].Text);
        Assert.Equal(retail ? UiStateIds.Ghosted : UiStateIds.Normal, rig.Tab.PatronState);
    }

    [RequiresLocalDatsFact]
    public void A_login_notice_marks_the_row_in_place_and_keeps_the_selection_and_kick()
    {
        using var rig = EnterWorld(new StandInVisit { Allegiance = Tree });
        rig.OpenPage();
        var tab = rig.Tab;
        var rows = tab.RowElements.ToArray();
        Assert.Equal(VassalB, tab.VassalRows[0].Guid);
        Assert.True(tab.VassalRows[0].OfflineShown);
        tab.VassalList!.SetSelectedItem(rows[1], true);
        Assert.Equal(VassalA, tab.SelectedVassal);
        Assert.Equal(UiStateIds.Normal, tab.KickState);
        var updates = tab.Updates;

        // Another member (vassal B, row 0) logs in: only its mark changes (RecvNotice_AllegianceLogin 0x00492500 leaves the list alone).
        rig.Sink.OnAllegianceLoginNotification(new InboundContext(0, MessageQueue.SmartBox, 0), new GameEventHeader(ReducerHarness.PlayerGuid, 0, 0x027A), new AllegianceLoginNotificationEvent(VassalB, true));
        rig.Login.Frame();
        Assert.Equal(updates, tab.Updates);
        Assert.Equal(VassalA, tab.SelectedVassal);
        Assert.Equal(UiStateIds.Normal, tab.KickState);
        Assert.Same(rows[1], tab.VassalList.SelectedItem);
        Assert.Equal(rows, tab.RowElements);
        Assert.False(rows[0].GetChildRecursive(GameAllegianceTab.RowOfflineId)!.Visible);
        Assert.False(tab.VassalRows[0].OfflineShown);
        Assert.Equal(VassalB, tab.VassalRows[0].Guid);
    }

    [RequiresLocalDatsFact]
    public void A_tab_built_while_the_session_holds_a_profile_draws_it_and_keeps_the_wait_until_the_answer()
    {
        using var rig = EnterWorld(new StandInVisit { Allegiance = Tree });
        Assert.NotNull(rig.Login.Session.State.Allegiance);
        var busy = rig.Login.Manager.Busy.Count;
        var second = GameAllegianceTab.Create(rig.Screen.PanelControllers!);
        Assert.NotNull(second);
        try
        {
            // PostInit (0x00491170): the busy count up and a request out; the profile at hand is drawn, and the wait holds.
            Assert.True(second.Awaiting);
            Assert.Equal(busy + 1, rig.Login.Manager.Busy.Count);
            Assert.Equal(0, second.Updates);
            Assert.True(second.MonarchShown);
            Assert.Equal(2, second.RowElements.Count);
            Assert.True(rig.Login.RunUntil(() => !second.Awaiting, 3), "the answer did not end the wait");
            Assert.True(second.Updates >= 1);
            Assert.Equal(busy, rig.Login.Manager.Busy.Count);
        }
        finally
        {
            second.Dispose();
        }
    }

    [RequiresLocalDatsFact]
    public void The_ignore_box_sets_the_option_at_once()
    {
        using var rig = EnterWorld();
        // The option words need the player's description (GameOptions refuses a change before one).
        rig.Sink.OnPlayerDescription(new InboundContext(0, MessageQueue.SmartBox, 0), new GameEventHeader(ReducerHarness.PlayerGuid, 1, 0x0013), new PlayerDescriptionMsg
        {
            Options1 = StandInPlayerStats.AceDefaultOptions1,
            Options2 = PlayerOptionTable.DefaultWord2,
        });
        rig.Login.Frame();
        rig.OpenPage();
        var box = rig.Tab.IgnoreBox!;
        var option = PlayerOptionTable.All.Single(static o => o.Name == "IgnoreAllegianceRequests");
        var options = rig.Screen.Options!;
        var before = options.Get(option);
        var (singles, blocks) = (options.SingleSendCount, options.SendCount);
        Assert.True(option.AutoSave);
        Assert.True(rig.Login.Click(box));
        rig.Login.Frame();
        Assert.Equal(!before, options.Get(option));

        // An auto-save option goes alone as GameAction 0x0005, with no 0x01A1 block (PlayerOptionTable's row; docs/retail-ui.md section 21.8).
        Assert.Equal((singles + 1, blocks), (options.SingleSendCount, options.SendCount));
        Assert.Equal(!before, box.Current);
    }

    [RequiresLocalDatsFact]
    public void Outside_the_world_it_asks_nothing_and_a_request_that_ends_unanswered_ends_the_wait()
    {
        // Outside the world (the shell built at character selection): no request, no busy count.
        using (var outside = new LoginRig(fixture, liveGame: true))
        {
            outside.Run(2.5);
            outside.Flow.QueueUIMode(Lifestone.Client.RetailUi.Flow.UiModes.GamePlay);
            outside.Frame();
            var screen = Assert.IsType<GamePlayScreen>(outside.Flow.CurrentScreen);
            Assert.True(outside.RunUntil(() => screen.PanelControllers?.ControllersOf(GameAllegianceTab.Page).OfType<GameAllegianceTab>().Any() == true, 5));
            var tab = screen.PanelControllers!.ControllersOf(GameAllegianceTab.Page).OfType<GameAllegianceTab>().Single();
            Assert.Equal(0, tab.Requests.Count);
            Assert.False(tab.Awaiting);
            Assert.Equal(0, outside.Manager.Busy.Count);
        }

        // In the world with no server answers (the offline stand-in refuses every world action): the request fails and Lifestone's guard ends the wait, logged.
        IInboundMessageHandler? handler = null;
        using var login = new LoginRig(fixture, h =>
        {
            handler = h;
            StandInSessions.DataCheckThenCharacterSelect(h, TimeSpan.FromSeconds(2));
            StandInSessions.AnswerLocally(h, TimeSpan.FromSeconds(0.6));
        }, liveGame: true);
        login.Run(2.5);
        login.Flow.QueueUIMode(Lifestone.Client.RetailUi.Flow.UiModes.GamePlay);
        login.Frame();
        var shell = Assert.IsType<GamePlayScreen>(login.Flow.CurrentScreen);
        Assert.True(login.RunUntil(() => shell.PanelControllers?.ControllersOf(GameAllegianceTab.Page).OfType<GameAllegianceTab>().Any() == true, 5));
        var sink = Assert.IsAssignableFrom<IAcSessionSink>(handler);
        sink.OnSessionEvent(SessionEvent.PhaseChanged(login.Time.GetTimestamp(), SessionPhase.CharacterSelect, SessionPhase.InWorld));
        sink.OnPlayerCreate(new InboundContext(0, MessageQueue.SmartBox, 0), new PlayerCreateMsg(ReducerHarness.PlayerGuid));
        sink.OnCreateObject(new InboundContext(0, MessageQueue.SmartBox, 0), ReducerHarness.Create(ReducerHarness.PlayerGuid, ReducerHarness.Stamps(), ReducerHarness.Position(0x860201AD), name: "Tester"), isUpdate: false);
        login.Frame();
        var unanswered = shell.PanelControllers!.ControllersOf(GameAllegianceTab.Page).OfType<GameAllegianceTab>().Single();
        Assert.True(login.RunUntil(() => unanswered.Requests.Count > 0 && !unanswered.Awaiting, 8), "the wait did not end with its request");
        Assert.Contains(login.Log.Lines, static l => l.Contains("the busy wait ends", StringComparison.Ordinal));
        Assert.Equal(0, login.Manager.Busy.Count);
        unanswered.Dispose();
        Assert.Equal(0, login.Manager.Busy.Count);
    }
}
