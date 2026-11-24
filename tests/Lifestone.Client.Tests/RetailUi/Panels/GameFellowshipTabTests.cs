using System.Collections.Immutable;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Dialogs;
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
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Session;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The social page's fellowship and friends tabs over the real layout (retail-gap S08; <see cref="GameFellowshipTab"/>, <see cref="GameFriendsTab"/>; docs/retail-ui.md sections 23.18.2 and 23.18.3), through the
/// shell the game builds (the seam <c>GamePanels.S08.cs</c>) in the stand-in server's world, which answers the fellowship and friends actions as ACE does for one player.
/// </summary>
public sealed class GameFellowshipTabTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint Player = ReducerHarness.PlayerGuid;

    internal sealed class Rig(LoginRig login, GamePlayScreen screen, IAcSessionSink sink) : IDisposable
    {
        public LoginRig Login { get; } = login;

        public GamePlayScreen Screen { get; } = screen;

        public IAcSessionSink Sink { get; } = sink;

        public GameFellowshipTab Tab => Assert.Single(Screen.PanelControllers!.ControllersOf(GameFellowshipTab.Page).OfType<GameFellowshipTab>());

        public GameFriendsTab Friends => Assert.Single(Screen.PanelControllers!.ControllersOf(GameFellowshipTab.Page).OfType<GameFriendsTab>());

        public UiPanel Panel => Assert.IsType<UiPanel>(Screen.PanelHost!.ElementFor(GameFellowshipTab.Page));

        public StandInWorld World => ((GameStateReducer)Sink).LocalResponder!.World!;

        public void Dispose() => Login.Dispose();

        public void OpenTab(uint header)
        {
            if (!Panel.IsShown)
            {
                Assert.True(Screen.PanelHost!.Toggle(GameFellowshipTab.Page));
                Login.Frame();
            }

            Assert.True(Panel.OpenTab(header));
            Login.Frame();
        }

        public void Type(UiTextElement entry, IUiElementListener listener, string text)
        {
            entry.SetText(text);
            listener.ListenToElementMessage(new UiElementMessage(entry, UiMessageIds.CharacterTyped, 0, 0));
        }

        public void FullUpdate(string name, uint leader, bool open, bool even, params (uint Guid, string Name, uint Level)[] fellows)
        {
            var list = fellows.Select(static f => (f.Guid, new FellowDesc(0, 0, f.Level, 100, 200, 300, 50, 150, 300, 0x10, f.Name))).ToImmutableArray();
            Sink.OnFellowshipFullUpdate(new InboundContext(0, MessageQueue.Ui, 0), new GameEventHeader(Player, 0, GameEventTypes.FellowshipFullUpdate), new FellowshipFullUpdateMsg(16, list, name, leader, 1, even ? 1u : 0u, open ? 1u : 0u, 0, [], true, []));
            Login.Frame();
        }
    }

    internal static Rig EnterWorld(DatSetFixture fixture, UiRetailGlitches glitches = UiRetailGlitches.None)
    {
        IInboundMessageHandler? handler = null;
        var login = new LoginRig(fixture, h =>
        {
            handler = h;
            StandInSessions.DataCheckThenCharacterSelect(h, TimeSpan.FromSeconds(2));
            StandInSessions.AnswerLocally(h, TimeSpan.FromSeconds(0.6));
        }, liveGame: true, glitches: glitches);
        login.Run(2.5);
        StandInSessions.AnswerWorld(handler!, new StandInVisit(), TimeSpan.FromSeconds(0.1));
        login.Flow.QueueUIMode(Lifestone.Client.RetailUi.Flow.UiModes.GamePlay);
        login.Frame();
        login.Frame();
        var screen = Assert.IsType<GamePlayScreen>(login.Flow.CurrentScreen);
        var sink = Assert.IsAssignableFrom<IAcSessionSink>(handler);
        sink.OnSessionEvent(SessionEvent.PhaseChanged(login.Time.GetTimestamp(), SessionPhase.CharacterSelect, SessionPhase.InWorld));
        sink.OnPlayerCreate(new InboundContext(0, MessageQueue.SmartBox, 0), new PlayerCreateMsg(Player));
        login.Frame();
        Assert.True(login.RunUntil(() => screen.PanelControllers?.ControllersOf(GameFellowshipTab.Page).OfType<GameFriendsTab>().Any() == true, 5), "the social page's tabs were not built");
        return new Rig(login, screen, sink);
    }

    [RequiresLocalDatsFact]
    public void The_page_is_built_and_the_tab_shows_the_create_form_with_its_options_and_tells_the_server()
    {
        using var rig = EnterWorld(fixture);
        Assert.Contains(GameFellowshipTab.Page, rig.Screen.PanelControllers!.RegisteredPages);
        var tab = rig.Tab;
        Assert.False(tab.InFellowship);
        Assert.True(tab.Element(GameFellowshipTab.NotInFrameId)!.Visible);
        Assert.False(tab.Element(GameFellowshipTab.InFrameId)!.Visible);
        Assert.Equal(UiStateIds.Ghosted, tab.Element(GameFellowshipTab.CreateId)!.State);
        Assert.Equal(["IgnoreFellowshipRequests", "FellowshipAutoAcceptRequests", "FellowshipShareXP", "FellowshipShareLoot"], tab.OptionBoxes.Select(static b => b.Option!.Name));

        rig.OpenTab(GameFellowshipTab.TabId);
        Assert.True(tab.Tab.IsShown);
        Assert.Equal((1, true), (tab.UpdateRequests, tab.LastUpdateRequest));
        Assert.True(rig.Login.RunUntil(() => rig.World.FellowshipPanelOpen, 3), "no FellowshipUpdateRequest of 1 reached the stand-in");

        // The invitation's type is the tab's: the shell's generic dialog no longer shows it.
        Assert.Equal("gmFellowshipUI", rig.Screen.Confirmations!.ClaimedBy(GameFellowshipTab.InviteType));
    }

    [RequiresLocalDatsFact]
    public void Create_formats_the_name_and_the_stand_in_answers_with_the_fellowship_and_its_one_row()
    {
        using var rig = EnterWorld(fixture);
        var tab = rig.Tab;
        rig.OpenTab(GameFellowshipTab.TabId);
        var entry = Assert.IsAssignableFrom<UiTextElement>(tab.Element(GameFellowshipTab.NameEntryId));
        rig.Type(entry, tab, "the  wanderers");
        Assert.Equal(UiStateIds.Normal, tab.Element(GameFellowshipTab.CreateId)!.State);
        Assert.True(rig.Login.Click(tab.Element(GameFellowshipTab.CreateId)!));
        rig.Login.Frame();
        Assert.Equal(Lifestone.Client.RetailUi.CharacterCreation.CharGenNames.Format("the  wanderers"), entry.Text);
        Assert.True(rig.Login.RunUntil(() => tab.InFellowship, 3), "the stand-in did not answer the FellowshipCreate");

        Assert.True(tab.Element(GameFellowshipTab.InFrameId)!.Visible);
        Assert.False(tab.Element(GameFellowshipTab.NotInFrameId)!.Visible);
        Assert.Equal([Player], tab.RowGuids);
        var row = tab.Rows[0];
        Assert.NotEmpty(GameFellowshipTab.RowText(row, 0x10000283));
        Assert.NotEmpty(GameFellowshipTab.RowText(row, 0x10000284));
        Assert.StartsWith("You have created the Fellowship of ", Assert.Single(tab.Lines), StringComparison.Ordinal);
        Assert.Equal(UiStateIds.Normal, tab.ButtonStates[GameFellowshipTab.QuitId]);
        Assert.Equal(UiStateIds.Normal, tab.ButtonStates[GameFellowshipTab.DisbandId]);
        Assert.Equal(UiStateIds.Normal, tab.ButtonStates[GameFellowshipTab.OpenId]);
        Assert.Equal(UiStateIds.Ghosted, tab.ButtonStates[GameFellowshipTab.DismissId]);

        // Open goes through the server: the word follows the FullUpdate.
        var closedWord = tab.OpenText;
        Assert.True(rig.Login.Click(tab.Element(GameFellowshipTab.OpenId)!));
        Assert.True(rig.Login.RunUntil(() => rig.Login.Session.State.Fellowship?.Open == true, 3), "the openness did not change");
        rig.Login.Frame();
        Assert.NotEqual(closedWord, tab.OpenText);

        // Disband: back to the create form.
        Assert.True(rig.Login.Click(tab.Element(GameFellowshipTab.DisbandId)!));
        Assert.True(rig.Login.RunUntil(() => !tab.InFellowship, 3), "the stand-in did not disband");
        Assert.True(tab.Element(GameFellowshipTab.NotInFrameId)!.Visible);
        Assert.Equal("You have disbanded your Fellowship.", tab.Lines[^1]);
    }

    [RequiresLocalDatsFact]
    public void An_invitation_is_the_tabs_own_dialog_and_yes_joins_a_fellowship_with_the_even_share()
    {
        using var rig = EnterWorld(fixture);
        var tab = rig.Tab;
        var context = rig.World.AskFellowshipInvite("Stand-in Fellow");
        Assert.NotEqual(0u, context);
        Assert.True(rig.Login.RunUntil(() => tab.RequestDialogOpen, 3), "the invitation's dialog did not open: " + string.Join(" | ", rig.Login.Log.Lines.Where(static l => l.Contains("question", StringComparison.OrdinalIgnoreCase) || l.Contains("confirm", StringComparison.OrdinalIgnoreCase) || l.Contains("Fellow", StringComparison.Ordinal)).TakeLast(8)));
        Assert.Equal(0, rig.Screen.Confirmations!.Open); // the generic dialog shows no type 4
        var dialog = rig.Login.Dialog(tab.RequestDialog)!;
        Assert.Contains("Stand-in Fellow", rig.Login.DialogText(tab.RequestDialog), StringComparison.Ordinal);
        Assert.False(dialog.Data.TryGet(Lifestone.Data.Ui.UiPropertyIds.DialogModal, out _)); // not modal

        Assert.True(rig.Login.Click(Assert.IsAssignableFrom<UiElement>(dialog.GetChildRecursive(UiConfirmationDialog.YesButton))));
        Assert.True(rig.Login.RunUntil(() => tab.InFellowship, 3), "Yes did not join a fellowship");
        Assert.Equal((4u, context, true), rig.World.QuestionAnswers[^1]);
        Assert.Equal(2, tab.Rows.Count);
        Assert.All(tab.Rows, r => Assert.Contains("75", GameFellowshipTab.RowText(r, 0x10000284), StringComparison.Ordinal)); // GetEvenSplitXPPctg(2) = 0.75
        Assert.Equal(UiStateIds.Ghosted, tab.ButtonStates[GameFellowshipTab.DisbandId]);
        Assert.Equal(UiStateIds.Normal, tab.ButtonStates[GameFellowshipTab.QuitId]);
        Assert.StartsWith("You have been recruited into the ", tab.Lines[^1], StringComparison.Ordinal);

        rig.OpenTab(GameFellowshipTab.TabId);
        Assert.True(rig.Login.Click(tab.Element(GameFellowshipTab.QuitId)!));
        Assert.True(rig.Login.RunUntil(() => !tab.InFellowship, 3), "the quit was not answered");
        Assert.StartsWith("You are no longer a member of the ", tab.Lines[^1], StringComparison.Ordinal);
    }

    [RequiresLocalDatsFact]
    public void A_question_asked_before_the_tab_was_built_moves_to_the_tab_and_a_server_close_closes_it_silently()
    {
        using var rig = EnterWorld(fixture);
        var tab = rig.Tab;
        rig.Sink.OnConfirmationRequest(new InboundContext(0, MessageQueue.Ui, 0), new GameEventHeader(Player, 0, 0x0274), new ConfirmationRequestEvent(4, 77, "Bob"));
        rig.Login.Frame();
        Assert.True(tab.RequestDialogOpen);
        rig.Sink.OnConfirmationDone(new InboundContext(0, MessageQueue.Ui, 0), new GameEventHeader(Player, 0, 0x0276), new ConfirmationDoneEvent(4, 77));
        rig.Login.Frame();
        Assert.False(tab.RequestDialogOpen);
        Assert.DoesNotContain(rig.World.QuestionAnswers, static a => a.Context == 77);
    }

    [RequiresLocalDatsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_world_selection_of_a_fellow_selects_its_row_and_the_buttons_follow_only_in_the_default(bool retail)
    {
        using var rig = EnterWorld(fixture, retail ? UiRetailGlitches.FellowshipTab : UiRetailGlitches.None);
        var tab = rig.Tab;
        rig.FullUpdate("F", Player, open: false, even: true, (Player, "Me", 10), (0x50000002, "Bob", 12));
        Assert.Equal(UiStateIds.Ghosted, tab.ButtonStates[GameFellowshipTab.DismissId]);
        var selected = 0x50000002u;
        rig.Screen.SelectionUi!.SelectedProvider = () => selected;
        tab.SelectionChanged();
        Assert.Equal(0x50000002u, tab.SelectedFellow);
        Assert.Equal(retail ? UiStateIds.Ghosted : UiStateIds.Normal, tab.ButtonStates[GameFellowshipTab.DismissId]); // 6.1a
        Assert.Contains("75", GameFellowshipTab.RowText(tab.Rows[0], 0x10000284), StringComparison.Ordinal);
    }

    [RequiresLocalDatsFact]
    public void The_seam_gives_the_fellow_keys_the_system_order_and_the_talk_focus_drives_the_fellows_row()
    {
        using var rig = EnterWorld(fixture);
        var keys = Assert.IsType<GameWorldKeys>(rig.Screen.PanelControllers!.WorldKeys);
        var chat = rig.Screen.Chat!;
        Assert.NotNull(keys.FellowMembers);
        Assert.Null(keys.FellowMembers!()); // no fellowship: the keys do nothing
        Assert.False(chat.IsFocusEnabled(Lifestone.Client.RetailUi.Chat.TalkFocus.Fellows));

        rig.FullUpdate("F", Player, open: false, even: true, (Player, "Me", 10), (0x50000002, "Bob", 12));
        Assert.Equal(rig.Login.Session.State.Fellowship!.SystemOrder.Select(static f => f.Guid), keys.FellowMembers!());
        Assert.True(rig.Tab.TalkFocusNow);
        Assert.True(chat.FocusRules.GroupRowsDriven);
        Assert.True(chat.IsFocusEnabled(Lifestone.Client.RetailUi.Chat.TalkFocus.Fellows));
        Assert.DoesNotContain(rig.Login.Log.Lines, static l => l.Contains("TODO(fellowship-talk-focus)", StringComparison.Ordinal));
    }

    [RequiresLocalDatsFact]
    public void A_tab_with_no_runtime_says_in_chat_that_it_is_a_placeholder_each_time_it_shows()
    {
        using var rig = EnterWorld(fixture);
        var unbuilt = new List<uint>();
        foreach (var classId in (uint[])[0x1000002C, 0x10000047])
        {
            if (!rig.Login.Manager.Registry.IsImplemented(classId))
            {
                unbuilt.Add(classId == 0x1000002C ? 0x10000291u : 0x1000054Au); // the allegiance and squelch tab pages
            }
        }

        var found = rig.Screen.PanelControllers!.ControllersOf(GameFellowshipTab.Page).OfType<SocialTabPlaceholders>().ToList();
        if (unbuilt.Count == 0)
        {
            // Every tab's class is registered (the allegiance, fellowship, friends and squelch tabs): no notice is built and nothing says placeholder.
            Assert.Empty(found);
            Assert.True(rig.Screen.PanelHost!.Toggle(GameFellowshipTab.Page));
            rig.Login.Frame();
            Assert.DoesNotContain(rig.Login.Log.Lines, static l => l.Contains("TODO(social-tab-placeholder)", StringComparison.Ordinal));
            return;
        }

        var placeholders = Assert.Single(found);
        Assert.Equal(unbuilt, placeholders.PlaceholderTabs);
        Assert.True(rig.Screen.PanelHost!.Toggle(GameFellowshipTab.Page)); // the page opens on its first tab, allegiance
        rig.Login.Frame();
        var expected = unbuilt.Contains(0x10000291) ? 1 : 0;
        Assert.Equal(expected, placeholders.Lines.Count);
        rig.OpenTab(GameFellowshipTab.TabId);
        Assert.Equal(expected, placeholders.Lines.Count);
        Assert.True(rig.Panel.OpenTab(0x1000028C));
        rig.Login.Frame();
        Assert.Equal(2 * expected, placeholders.Lines.Count);
        Assert.All(placeholders.Lines, static l => Assert.StartsWith("Placeholder: ", l, StringComparison.Ordinal));
    }

    [RequiresLocalDatsFact]
    public void Closing_and_reopening_the_page_on_the_tab_tells_the_server_0_then_1()
    {
        // gmFellowshipUI::OnVisibilityChanged (11.6096 0x0048E740) runs on any change of whether the tab shows, its page's hide included.
        using var rig = EnterWorld(fixture);
        var tab = rig.Tab;
        rig.OpenTab(GameFellowshipTab.TabId);
        Assert.True(rig.Login.RunUntil(() => rig.World.FellowshipPanelOpen, 3), "no 1 on opening the tab");

        Assert.True(rig.Screen.PanelHost!.Toggle(GameFellowshipTab.Page));
        rig.Login.Frame();
        Assert.False(tab.Tab.IsShown);
        Assert.Equal((2, false), (tab.UpdateRequests, tab.LastUpdateRequest));
        Assert.True(rig.Login.RunUntil(() => !rig.World.FellowshipPanelOpen, 3), "no 0 reached the stand-in when the page closed");

        Assert.True(rig.Screen.PanelHost.Toggle(GameFellowshipTab.Page));
        rig.Login.Frame();
        Assert.True(tab.Tab.IsShown);
        Assert.Equal((3, true), (tab.UpdateRequests, tab.LastUpdateRequest));
        Assert.True(rig.Login.RunUntil(() => rig.World.FellowshipPanelOpen, 3), "no 1 reached the stand-in when the page reopened on the tab");
    }

    [RequiresLocalDatsFact]
    public void The_option_boxes_send_singly_and_turning_ignore_on_turns_auto_accept_off_first()
    {
        using var rig = EnterWorld(fixture);
        var tab = rig.Tab;
        rig.Sink.OnPlayerDescription(new InboundContext(0, MessageQueue.Ui, 0), new GameEventHeader(Player, 1, GameEventTypes.PlayerDescription), new PlayerDescriptionMsg { Options1 = 0x1, Options2 = 0x2 }); // the four fellowship bits off
        rig.Login.Frame();
        rig.OpenTab(GameFellowshipTab.TabId);
        var ignore = tab.OptionBoxes[0];
        var autoAccept = tab.OptionBoxes[1];
        Assert.False(ignore.Current);
        Assert.False(autoAccept.Current);
        var before = rig.World.SingleOptionSends.Count;
        Assert.True(rig.Login.Click(autoAccept));
        Assert.True(rig.Login.RunUntil(() => rig.World.SingleOptionSends.Count == before + 1, 3), "AutoAccept's send did not arrive");
        Assert.True(rig.Login.Click(ignore));
        Assert.True(rig.Login.RunUntil(() => rig.World.SingleOptionSends.Count == before + 3, 3), "the exclusion's two sends did not arrive");

        // CPlayerModule::OnChanged (11.6096 0x0059B8F0): the nested AutoAccept off goes before IgnoreFellowshipRequests on.
        Assert.Equal(
            [(FellowshipRules.FellowshipAutoAcceptRequests, true), (FellowshipRules.FellowshipAutoAcceptRequests, false), (FellowshipRules.IgnoreFellowshipRequests, true)],
            rig.World.SingleOptionSends.Skip(before));
        rig.Login.Frame();
        Assert.True(ignore.Current);
        Assert.False(autoAccept.Current);
    }

    [RequiresLocalDatsFact]
    public void Leader_Dismiss_and_the_leaders_Quit_send_in_order_with_the_hand_over_first()
    {
        using var rig = EnterWorld(fixture);
        var tab = rig.Tab;
        rig.OpenTab(GameFellowshipTab.TabId);
        const uint Bob = 0x50000002;
        rig.FullUpdate("F", Player, open: false, even: true, (Player, "Me", 10), (Bob, "Bob", 12));
        rig.Screen.SelectionUi!.SelectedProvider = () => Bob;
        tab.SelectionChanged();
        Assert.Equal(Bob, tab.SelectedFellow);
        var before = rig.World.SocialSendOrder.Count;

        Assert.True(rig.Login.Click(tab.Element(GameFellowshipTab.LeaderId)!));
        Assert.True(rig.Login.Click(tab.Element(GameFellowshipTab.DismissId)!));
        Assert.True(rig.Login.Click(tab.Element(GameFellowshipTab.QuitId)!));
        Assert.True(rig.Login.RunUntil(() => rig.World.SocialSendOrder.Count >= before + 4, 3), "the sends did not arrive");
        Assert.Equal(
            [GameActionTypes.FellowshipAssignNewLeader, GameActionTypes.FellowshipDismiss, GameActionTypes.FellowshipAssignNewLeader, GameActionTypes.FellowshipQuit],
            rig.World.SocialSendOrder.Skip(before).Take(4));
    }

    [RequiresLocalDatsFact]
    public void An_invitation_closed_with_no_button_answers_no()
    {
        // RecvNotice_CloseDialog (11.6096 0x0048F5A0): the answer property reads false unless Yes set it.
        using var rig = EnterWorld(fixture);
        var tab = rig.Tab;
        var context = rig.World.AskFellowshipInvite("Stand-in Fellow");
        Assert.True(rig.Login.RunUntil(() => tab.RequestDialogOpen, 3), "the invitation's dialog did not open");
        rig.Login.Manager.Dialogs.CloseDialog(tab.RequestDialog);
        Assert.True(rig.Login.RunUntil(() => rig.World.QuestionAnswers.Any(a => a.Context == context), 3), "no answer reached the stand-in");
        Assert.Equal((4u, context, false), rig.World.QuestionAnswers.Last(a => a.Context == context));
        Assert.False(tab.InFellowship);
    }

    [RequiresLocalDatsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_name_that_formats_to_nothing_is_sent_only_in_retail_mode(bool retail)
    {
        using var rig = EnterWorld(fixture, retail ? UiRetailGlitches.FellowshipTab : UiRetailGlitches.None);
        var tab = rig.Tab;
        rig.OpenTab(GameFellowshipTab.TabId);
        var entry = Assert.IsAssignableFrom<UiTextElement>(tab.Element(GameFellowshipTab.NameEntryId));
        rig.Type(entry, tab, "   ");
        Assert.Equal(UiStateIds.Normal, tab.Element(GameFellowshipTab.CreateId)!.State);
        Assert.True(rig.Login.Click(tab.Element(GameFellowshipTab.CreateId)!));
        rig.Login.Run(0.3);
        Assert.Equal(string.Empty, entry.Text);
        Assert.Equal(retail, rig.World.SocialSends.ContainsKey(GameActionTypes.FellowshipCreate)); // 6.1f
    }

    [RequiresLocalDatsFact]
    public void A_quit_or_dismiss_of_no_member_writes_no_line_and_a_dismiss_still_forgets_the_remembered_fellow()
    {
        using var rig = EnterWorld(fixture);
        var tab = rig.Tab;
        const uint Bob = 0x50000002;
        rig.FullUpdate("F", Player, open: false, even: true, (Player, "Me", 10), (Bob, "Bob", 12));
        rig.Screen.SelectionUi!.SelectedProvider = () => Bob;
        tab.SelectionChanged();
        rig.Screen.SelectionUi.SelectedProvider = () => 0;
        var lines = tab.Lines.Count;

        rig.Sink.OnFellowshipQuit(new InboundContext(0, MessageQueue.Ui, 0), new GameEventHeader(Player, 0, GameEventTypes.FellowshipQuit), new FellowshipMemberEvent(0x50000077));
        rig.Login.Frame();
        Assert.Equal(Bob, tab.SelectedFellow);
        rig.Sink.OnFellowshipDismiss(new InboundContext(0, MessageQueue.Ui, 0), new GameEventHeader(Player, 0, GameEventTypes.FellowshipDismiss), new FellowshipMemberEvent(0x50000077));
        rig.Login.Frame();
        Assert.Equal(0u, tab.SelectedFellow);
        Assert.Equal(lines, tab.Lines.Count);
        Assert.Equal([Player, Bob], tab.RowGuids);
    }
}
