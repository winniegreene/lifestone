using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.StandIn;
using Lifestone.Client.Tests.RetailUi.Screens;
using Lifestone.Client.Tests.Session;
using Lifestone.Data.Tests;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Session;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// S05 chat-commands: the social page's squelch tab over the real layout (<see cref="GameSquelchTab"/>; docs/retail-ui.md section 23.17), through the shell the game builds (the seam <c>GamePanels.S05.cs</c>):
/// the page's four tabs, the tab's elements, the rows from the dats' template in their character or account state, the buttons' states and each click's message; and with the stand-in, a squelch typed in the
/// chat comes back as a row.
/// </summary>
public sealed class GameSquelchTabTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private sealed class Rig(LoginRig login, GamePlayScreen screen) : IDisposable
    {
        public LoginRig Login { get; } = login;

        public GamePlayScreen Screen { get; } = screen;

        public GameSquelchTab Tab => Assert.Single(Screen.PanelControllers!.ControllersOf(GameSquelchTab.Page).OfType<GameSquelchTab>());

        public UiPanel Panel => Assert.IsType<UiPanel>(Screen.PanelHost!.ElementFor(GameSquelchTab.Page));

        public void Dispose() => Login.Dispose();

        public void OpenSquelchTab()
        {
            Assert.True(Screen.PanelHost!.Toggle(GameSquelchTab.Page));
            Login.Frame();
            Assert.True(Panel.OpenTab(GameSquelchTab.TabButtonId));
            Login.Frame();
            Assert.True(Panel.GetChildRecursive(GameSquelchTab.TabPageId)!.IsShown);
        }
    }

    private Rig Enter()
    {
        var login = new LoginRig(fixture, liveGame: true);
        login.Run(2.5);
        login.Flow.QueueUIMode(Lifestone.Client.RetailUi.Flow.UiModes.GamePlay);
        login.Frame();
        var screen = Assert.IsType<GamePlayScreen>(login.Flow.CurrentScreen);
        Assert.True(login.RunUntil(() => screen.PanelControllers?.ControllersOf(GameSquelchTab.Page).OfType<GameSquelchTab>().Any() == true, 5), "the squelch tab was not built");
        return new Rig(login, screen);
    }

    private Rig EnterWorld()
    {
        IInboundMessageHandler? handler = null;
        var login = new LoginRig(fixture, h =>
        {
            handler = h;
            StandInSessions.DataCheckThenCharacterSelect(h, TimeSpan.FromSeconds(2));
            StandInSessions.AnswerLocally(h, TimeSpan.FromSeconds(0.6));
        }, liveGame: true);
        login.Run(2.5);
        StandInSessions.AnswerWorld(handler!, new StandInVisit(), TimeSpan.FromSeconds(0.1));
        login.Flow.QueueUIMode(Lifestone.Client.RetailUi.Flow.UiModes.GamePlay);
        login.Frame();
        login.Frame();
        var screen = Assert.IsType<GamePlayScreen>(login.Flow.CurrentScreen);
        var sink = Assert.IsAssignableFrom<IAcSessionSink>(handler);
        sink.OnSessionEvent(SessionEvent.PhaseChanged(login.Time.GetTimestamp(), SessionPhase.CharacterSelect, SessionPhase.InWorld));
        sink.OnPlayerCreate(new InboundContext(0, MessageQueue.SmartBox, 0), new PlayerCreateMsg(ReducerHarness.PlayerGuid));
        login.Frame();
        Assert.True(login.RunUntil(() => screen.PanelControllers?.ControllersOf(GameSquelchTab.Page).OfType<GameSquelchTab>().Any() == true, 5), "the squelch tab was not built");
        return new Rig(login, screen);
    }

    private static SquelchState Db(params (uint Guid, string Name, uint Mask, bool Account)[] entries) => SquelchState.From(new SquelchDbEvent(
        [],
        [.. entries.Select(static e => (e.Guid, new SquelchInfoWire([e.Mask, e.Mask, e.Mask, e.Mask], e.Name, e.Account)))],
        new SquelchInfoWire([], string.Empty, false)));

    [RequiresLocalDatsFact]
    public void The_social_page_holds_the_four_tabs_and_the_squelch_tabs_elements()
    {
        using var rig = Enter();
        var panel = rig.Panel;
        foreach (var id in new uint[] { 0x1000028C, 0x1000028E, 0x10000512, GameSquelchTab.TabButtonId, GameSquelchTab.TabPageId })
        {
            Assert.NotNull(panel.GetChildRecursive(id));
        }

        Assert.True(panel.TryGetTabOfPage(GameSquelchTab.TabPageId, out var tab) && tab == GameSquelchTab.TabButtonId);
        var page = panel.GetChildRecursive(GameSquelchTab.TabPageId)!;
        Assert.IsAssignableFrom<UiListBox>(page.GetChildRecursive(GameSquelchTab.ListId));
        Assert.IsAssignableFrom<UiTextElement>(page.GetChildRecursive(GameSquelchTab.EditId));
        foreach (var id in new uint[] { GameSquelchTab.RemoveId, GameSquelchTab.SquelchCharacterId, GameSquelchTab.SquelchAccountId })
        {
            Assert.NotNull(page.GetChildRecursive(id));
        }

        // Every tab has its controller, so the page says no tab is a placeholder.
        Assert.True(rig.Login.RunUntil(() => rig.Screen.PanelControllers!.ControllersOf(GameSquelchTab.Page).OfType<GameFriendsTab>().Any(), 5), "the friends tab was not built");
        var controllers = rig.Screen.PanelControllers!.ControllersOf(GameSquelchTab.Page);
        Assert.Single(controllers.OfType<GameAllegianceTab>());
        Assert.Single(controllers.OfType<GameFellowshipTab>());
        Assert.Single(controllers.OfType<GameFriendsTab>());
        Assert.Empty(controllers.OfType<SocialTabPlaceholders>());
        Assert.DoesNotContain(rig.Login.Log.Lines, static l => l.Contains("TODO(s05-social-tabs)", StringComparison.Ordinal) || l.Contains("TODO(social-tab-placeholder)", StringComparison.Ordinal));
    }

    [RequiresLocalDatsFact]
    public void The_rows_are_the_dats_template_sorted_ordinally_in_their_state_and_the_buttons_follow_the_rules()
    {
        using var rig = Enter();
        rig.Login.Session.State.Squelches = Db((3, "bob", 4, false), (2, "Zed", uint.MaxValue, true), (4, "Amy", 4, false));
        var tab = rig.Tab;
        tab.Rebuild();
        Assert.Equal([new SquelchRow("Amy", false), new SquelchRow("Zed", true), new SquelchRow("bob", false)], tab.Rows);
        Assert.Equal(3, tab.RowElements.Count);
        for (var i = 0; i < 3; i++)
        {
            var element = tab.RowElements[i];
            var text = Assert.IsAssignableFrom<UiTextElement>(element.ElementId == GameSquelchTab.RowTextId ? element : element.GetChildRecursive(GameSquelchTab.RowTextId));
            Assert.Equal(tab.Rows[i].Name, text.Text);
            Assert.Equal(tab.Rows[i].Account ? GameSquelchTab.AccountState : GameSquelchTab.CharacterState, text.State);
        }

        Assert.Equal(new SquelchButtons(SquelchRules.Disabled, SquelchRules.Disabled, SquelchRules.Disabled), tab.Buttons); // G4 fixed: an empty name box keeps both squelch buttons off
        Assert.Null(tab.Squelch(account: false)); // nothing to send
        Assert.Null(tab.Remove());
    }

    [RequiresLocalDatsFact]
    public void A_squelch_typed_in_the_chat_comes_back_from_the_stand_in_as_a_row_and_Remove_takes_it_away()
    {
        using var rig = EnterWorld();
        var chat = rig.Screen.Chat!;
        chat.Main!.TypeIntoEntry("/squelch " + StandInWorld.KnownName);
        chat.Main.ProcessCommand();
        Assert.True(rig.Login.RunUntil(() => rig.Tab.Rows.Count == 1, 5), "the stand-in's SetSquelchDB did not arrive: " + chat.Main.LogText);
        Assert.Equal(new SquelchRow(StandInWorld.KnownName, false), rig.Tab.Rows[0]);
        Assert.Contains(StandInWorld.KnownName + " has been squelched.", chat.Main.LogText, StringComparison.Ordinal);

        rig.OpenSquelchTab();
        var list = Assert.IsAssignableFrom<UiListBox>(rig.Panel.GetChildRecursive(GameSquelchTab.ListId));
        list.SetSelectedIndex(0, true);
        rig.Login.Frame();
        Assert.Equal(SquelchRules.Enabled, rig.Tab.Buttons.Remove);
        Assert.NotNull(rig.Tab.Remove());
        Assert.True(rig.Login.RunUntil(() => rig.Tab.Rows.Count == 0, 5), "the unsquelch did not come back");
        Assert.Contains(StandInWorld.KnownName + " has been unsquelched.", chat.Main.LogText, StringComparison.Ordinal);
    }

    [Fact]
    public void The_rules_skip_an_empty_entry_or_stop_there_under_the_flag()
    {
        var db = Db((1, "Amy", 4, false), (2, "Empty", 0, false), (3, "Bob", 4, false));
        Assert.Equal(["Amy", "Bob"], SquelchRules.Rows(db, retail: false).Select(static r => r.Name));
        Assert.Equal(["Amy"], SquelchRules.Rows(db, retail: true).Select(static r => r.Name)); // G5
    }

    [Fact]
    public void The_buttons_follow_the_selection_and_the_name_box_and_the_flag_restores_retails_refresh()
    {
        Assert.Equal(new SquelchButtons(SquelchRules.Enabled, SquelchRules.Enabled, SquelchRules.Enabled), SquelchRules.Buttons(true, "Bob", retail: false, afterRefresh: false));
        Assert.Equal(new SquelchButtons(SquelchRules.Disabled, SquelchRules.Disabled, SquelchRules.Disabled), SquelchRules.Buttons(false, string.Empty, retail: false, afterRefresh: true));
        Assert.Equal(new SquelchButtons(SquelchRules.Disabled, SquelchRules.Enabled, SquelchRules.Enabled), SquelchRules.Buttons(false, string.Empty, retail: true, afterRefresh: true)); // G4

        // G4 after a click: the clicked button alone goes off; the other keeps its state.
        var on = new SquelchButtons(SquelchRules.Disabled, SquelchRules.Enabled, SquelchRules.Enabled);
        Assert.Equal(on with { SquelchCharacter = SquelchRules.Disabled }, SquelchRules.AfterSquelchClick(on, account: false));
        Assert.Equal(on with { SquelchAccount = SquelchRules.Disabled }, SquelchRules.AfterSquelchClick(on, account: true));
    }

    [RequiresLocalDatsFact]
    public void A_server_command_the_stand_in_has_no_handler_for_gets_aces_unknown_command_line()
    {
        // Here because this rig is the one in the stand-in's world. A help-only name: DoChannelCommand sends it as the Talk "@commands"; ACE has no "commands" handler, so GameActionTalk (line 86)
        // answers "Unknown command: commands" of type Help, and the talk, a server command, completes as Sent.
        using var rig = EnterWorld();
        var chat = rig.Screen.Chat!;
        chat.Main!.TypeIntoEntry("/commands");
        chat.Main.ProcessCommand();
        Assert.True(rig.Login.RunUntil(() => chat.Main.LogText.Contains("Unknown command: commands", StringComparison.Ordinal), 5), chat.Main.LogText);
        Assert.Equal(ActionOutcomeKind.Sent, chat.LastTalk!.Outcome!.Value.Kind);
        Assert.DoesNotContain("your message was not sent", chat.Main.LogText, StringComparison.Ordinal);
    }

    [RequiresLocalDatsFact]
    public void The_stand_in_answers_the_per_channel_and_account_squelches_as_aces_squelch_manager()
    {
        using var rig = EnterWorld();
        var chat = rig.Screen.Chat!;
        void Type(string line)
        {
            chat.Main!.TypeIntoEntry(line);
            chat.Main.ProcessCommand();
        }

        Type("/unsquelch -speech " + StandInWorld.KnownName);
        Assert.True(rig.Login.RunUntil(() => chat.Main!.LogText.Contains(StandInWorld.KnownName + " is not squelched.", StringComparison.Ordinal), 5), chat.Main!.LogText); // no entry at all
        Type("/squelch -tell " + StandInWorld.KnownName);
        Assert.True(rig.Login.RunUntil(() => rig.Tab.Rows.Count == 1, 5), chat.Main.LogText);
        Type("/unsquelch -speech " + StandInWorld.KnownName);
        Assert.True(rig.Login.RunUntil(() => chat.Main.LogText.Contains(StandInWorld.KnownName + " is not squelched on the Speech channel.", StringComparison.Ordinal), 5), chat.Main.LogText);
        Type("/squelch -account " + StandInWorld.KnownName);
        Assert.True(rig.Login.RunUntil(() => rig.Tab.Rows.Count == 1 && rig.Tab.Rows[0].Account, 5), chat.Main.LogText); // CharactersPlus flags the one entry
        Type("/unsquelch " + StandInWorld.KnownName);
        Assert.True(rig.Login.RunUntil(() => chat.Main.LogText.Contains(StandInWorld.KnownName + " has been unsquelched.", StringComparison.Ordinal), 5), chat.Main.LogText);
        Assert.Equal([new SquelchRow(StandInWorld.KnownName, true)], rig.Tab.Rows); // the account squelch stays
    }

    [Fact]
    public void Each_click_builds_ACEs_message()
    {
        Assert.Equal(CommandOpcodes.ModifyAccountSquelch, SquelchRules.RemoveMessage(new SquelchRow("Zed", true)).Opcode);
        var remove = SquelchRules.RemoveMessage(new SquelchRow("Bob", false));
        Assert.Equal((CommandOpcodes.ModifyCharacterSquelch, 0u, 0u, "Bob", 1u), (remove.Opcode, remove.Fields[0].Number, remove.Fields[1].Number, remove.Fields[2].Text, remove.Fields[3].Number));
        var squelch = SquelchRules.SquelchMessage("Bob", account: true);
        Assert.Equal((CommandOpcodes.ModifyAccountSquelch, 1u, "Bob"), (squelch.Opcode, squelch.Fields[0].Number, squelch.Fields[1].Text));
        Assert.True(Lifestone.Net.Messages.CommandActions.TryGet(squelch.Opcode, out _));
    }
}
