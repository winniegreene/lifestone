using Lifestone.Client.RetailUi.Chat;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.Tests.Session;
using Lifestone.Data.Tests;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>The social page's friends tab over the real layout (retail-gap S08; <see cref="GameFriendsTab"/>; docs/retail-ui.md section 23.18.3), in the stand-in server's world.</summary>
public sealed class GameFriendsTabTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint Player = ReducerHarness.PlayerGuid;
    private const uint Zed = 0x50000009;
    private const uint Amy = 0x5000000A;
    private const uint Kai = 0x5000000B;

    private static void List(GameFellowshipTabTests.Rig rig, uint type, params (uint Id, bool Online, string Name)[] friends)
    {
        var entries = friends.Select(static f => new FriendEntry(f.Id, f.Online ? 1u : 0u, 0, f.Name, [], [])).ToArray();
        rig.Sink.OnFriendsListUpdate(new InboundContext(0, MessageQueue.Ui, 0), new GameEventHeader(Player, 0, GameEventTypes.FriendsListUpdate), new FriendsListUpdateEvent([.. entries], type));
        rig.Login.Frame();
    }

    [RequiresLocalDatsFact]
    public void Before_the_list_the_buttons_keep_their_ghosted_layout_states_and_a_list_sorts_online_first()
    {
        using var rig = GameFellowshipTabTests.EnterWorld(fixture);
        var tab = rig.Friends;
        Assert.Equal(UiStateIds.Ghosted, tab.Element(GameFriendsTab.AddId)!.State);
        Assert.Equal(UiStateIds.Ghosted, tab.Element(GameFriendsTab.RemoveId)!.State);
        Assert.Equal(UiStateIds.Ghosted, tab.Element(GameFriendsTab.TellId)!.State);

        List(rig, 0, (Zed, true, "Zed"), (Amy, false, "Amy"), (Kai, true, "Kai"));
        Assert.Equal([(Kai, "Kai", true), (Zed, "Zed", true), (Amy, "Amy", false)], tab.Rows);
        var name = Assert.IsAssignableFrom<UiTextElement>(tab.RowElements[2].GetChildRecursive(GameFriendsTab.RowNameId));
        Assert.Equal(GameFriendsTab.OfflineState, name.State);
        Assert.Equal(GameFriendsTab.OnlineState, Assert.IsAssignableFrom<UiTextElement>(tab.RowElements[0].GetChildRecursive(GameFriendsTab.RowNameId)).State);
        Assert.Equal(UiStateIds.Ghosted, tab.Element(GameFriendsTab.AddId)!.State); // the default: no name typed

        Assert.Same(tab, rig.Screen.Chat!.Commands.Friends);
        Assert.Empty(rig.Screen.Chat.Commands.Run("/friends").Lines); // DoFriends with no word: the DisplayFriends notice; the tab writes the lines
        Assert.Equal(["Your friends:", "  Kai (Online)", "  Zed (Online)", "  Amy"], tab.Lines);
    }

    [RequiresLocalDatsFact]
    public void In_retail_mode_an_empty_entry_leaves_add_normal_and_its_click_sends_the_empty_name()
    {
        // 6.2b; gmFriendsUI::ListenToElementMessage (11.6096 0x0048D800) calls Request_AddFriend with the entry as it is.
        using var rig = GameFellowshipTabTests.EnterWorld(fixture, UiRetailGlitches.FriendsTab);
        var tab = rig.Friends;
        rig.OpenTab(GameFriendsTab.TabId);
        List(rig, 0, (Zed, true, "Zed"));
        Assert.Equal(UiStateIds.Normal, tab.Element(GameFriendsTab.AddId)!.State);
        Assert.True(rig.Login.Click(tab.Element(GameFriendsTab.AddId)!));
        Assert.True(rig.Login.RunUntil(() => rig.World.SocialSends.ContainsKey(GameActionTypes.AddFriend), 3), "the empty AddFriend did not reach the stand-in");
        Assert.Equal(UiStateIds.Ghosted, tab.Element(GameFriendsTab.AddId)!.State);
    }

    [RequiresLocalDatsFact]
    public void Selecting_a_row_drives_remove_and_tell_and_remove_and_add_go_to_the_server()
    {
        using var rig = GameFellowshipTabTests.EnterWorld(fixture);
        var tab = rig.Friends;
        rig.OpenTab(GameFriendsTab.TabId);
        List(rig, 0, (Zed, true, "Zed"), (Amy, false, "Amy"));
        var list = Assert.IsType<Lifestone.Client.RetailUi.Widgets.UiListBox>(tab.Element(GameFriendsTab.ListId));
        list.SetSelectedItem(tab.RowElements[1], broadcast: true);
        rig.Login.Frame();
        Assert.Equal(Amy, tab.SelectedFriend);
        Assert.Equal(UiStateIds.Normal, tab.Element(GameFriendsTab.RemoveId)!.State);
        Assert.Equal(UiStateIds.Ghosted, tab.Element(GameFriendsTab.TellId)!.State); // offline

        list.SetSelectedItem(tab.RowElements[0], broadcast: true);
        rig.Login.Frame();
        Assert.Equal(UiStateIds.Normal, tab.Element(GameFriendsTab.TellId)!.State);
        Assert.True(rig.Login.Click(tab.Element(GameFriendsTab.TellId)!));
        rig.Login.Frame();
        Assert.Equal("@tell Zed, ", rig.Screen.Chat!.Main!.Entry!.Text);

        Assert.True(rig.Login.Click(tab.Element(GameFriendsTab.RemoveId)!));
        Assert.True(rig.Login.RunUntil(() => rig.World.SocialSends.ContainsKey(GameActionTypes.RemoveFriend), 3), "no RemoveFriend reached the stand-in");

        var entry = Assert.IsAssignableFrom<UiTextElement>(tab.Element(GameFriendsTab.EntryId));
        rig.Type(entry, tab, "Nobody Here");
        Assert.Equal(UiStateIds.Normal, tab.Element(GameFriendsTab.AddId)!.State);
        Assert.True(rig.Login.Click(tab.Element(GameFriendsTab.AddId)!));
        rig.Login.Frame();
        Assert.Equal(string.Empty, entry.Text);
        Assert.Equal(UiStateIds.Ghosted, tab.Element(GameFriendsTab.AddId)!.State);
        Assert.True(rig.Login.RunUntil(() => rig.World.SocialSends.ContainsKey(GameActionTypes.AddFriend), 3), "no AddFriend reached the stand-in");
        Assert.True(rig.Login.RunUntil(() => Enumerable.Range(0, rig.Login.Session.State.Chat.Count).Any(i => rig.Login.Session.State.Chat[i].Text.Contains("That character does not exist", StringComparison.Ordinal)), 3), "ACE's refusal line did not arrive");
    }

    [RequiresLocalDatsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_status_change_of_the_selected_friend_keeps_it_selected_only_in_the_default(bool retail)
    {
        using var rig = GameFellowshipTabTests.EnterWorld(fixture, retail ? Lifestone.Client.RetailUi.Core.UiRetailGlitches.FriendsTab : Lifestone.Client.RetailUi.Core.UiRetailGlitches.None);
        var tab = rig.Friends;
        List(rig, 0, (Zed, true, "Zed"), (Amy, false, "Amy"));
        var list = Assert.IsType<Lifestone.Client.RetailUi.Widgets.UiListBox>(tab.Element(GameFriendsTab.ListId));
        list.SetSelectedItem(tab.RowElements[1], broadcast: true);
        List(rig, 4, (Amy, true, "Amy"));
        Assert.Equal([(Amy, "Amy", true), (Zed, "Zed", true)], tab.Rows);
        Assert.Equal(retail ? 0u : Amy, tab.SelectedFriend); // 6.2a
        Assert.Equal(retail ? UiStateIds.Ghosted : UiStateIds.Normal, tab.Element(GameFriendsTab.RemoveId)!.State);

        // Another friend's change keeps the selection in both modes.
        list.SetSelectedItem(tab.RowElements[1], broadcast: true);
        List(rig, 4, (Amy, false, "Amy"));
        Assert.Equal(Zed, tab.SelectedFriend);
    }

    [RequiresLocalDatsFact]
    public void Appear_offline_sends_the_single_option_and_the_friends_commands_answer_as_retail()
    {
        using var rig = GameFellowshipTabTests.EnterWorld(fixture);
        var tab = rig.Friends;
        rig.Sink.OnPlayerDescription(new InboundContext(0, MessageQueue.Ui, 0), new GameEventHeader(Player, 1, GameEventTypes.PlayerDescription), new PlayerDescriptionMsg { Options1 = 0x1, Options2 = 0x2 });
        rig.Login.Frame();
        rig.OpenTab(GameFriendsTab.TabId);
        var box = Assert.IsType<Lifestone.Client.RetailUi.Options.UiOptionCheckbox>(tab.Element(GameFriendsTab.AppearOfflineId));
        Assert.True(rig.Login.Click(box));
        Assert.True(rig.Login.RunUntil(() => rig.World.SocialSends.ContainsKey(GameActionTypes.SetSingleCharacterOption), 3), "no SetSingleCharacterOption reached the stand-in");
        Assert.True(box.Current);
        Assert.NotEqual(0u, (rig.World.StoredOptions?.Two ?? 0) & 0x1000);

        // The commands parse the words (DoFriends 11.6096 0x0057C9D0, DoFriendsAdd 0x00579D80, DoFriendsRemove 0x00579E50) and post the notices; the tab writes the lines.
        var commands = rig.Screen.Chat!.Commands;
        Assert.Empty(commands.Run("/friends").Lines);
        Assert.Equal("Your friends list is empty!", tab.Lines[^1]);
        Assert.Empty(commands.Run("/friends remove nobody").Lines);
        Assert.Equal("That character is not on your friends list!", tab.Lines[^1]); // WeenieError 0x563
        Assert.Empty(commands.Run("/friends_remove +nobody").Lines); // JoinArgsAsName drops the leading '+'
        Assert.Equal("That character is not on your friends list!", tab.Lines[^1]);
        List(rig, 0, (Zed, false, "Zed"));
        Assert.Empty(commands.Run("/friends ONLINE extra words").Lines);
        Assert.Equal(["Your friends:", "  You have no friends that are online."], tab.Lines.TakeLast(2));
        var count = tab.Lines.Count;
        Assert.Equal(new ChatCommandLine(ChatTextTypes.SpewBox, "Invalid friends command specified."), Assert.Single(commands.Run("/friends bogus").Lines));
        Assert.Equal(new ChatCommandLine(ChatTextTypes.SpewBox, "You must specify the name of the friend you wish to add."), Assert.Single(commands.Run("/friends add").Lines));
        Assert.Equal(new ChatCommandLine(ChatTextTypes.SpewBox, "You must specify the name of the friend you wish to remove."), Assert.Single(commands.Run("/friends_remove").Lines));
        Assert.Equal(count, tab.Lines.Count); // the commands' own lines are not the tab's
        Assert.False(rig.World.SocialSends.ContainsKey(GameActionTypes.AddFriend));

        Assert.Empty(commands.Run("/friends_add Nobody Here").Lines);
        Assert.True(rig.Login.RunUntil(() => rig.World.SocialSends.ContainsKey(GameActionTypes.AddFriend), 3), "/friends_add sent no AddFriend");
        Assert.Empty(commands.Run("/friends remove -ALL").Lines);
        rig.Login.Frame();
        Assert.Equal("Your friends list has been cleared.", tab.Lines[^1]);
        Assert.Empty(tab.Rows);
        Assert.True(rig.Login.RunUntil(() => rig.World.SocialSends.ContainsKey(GameActionTypes.RemoveAllFriends), 3), "/friends remove -all sent no RemoveAllFriends");
        Assert.DoesNotContain(rig.Login.Log.Lines, static l => l.Contains("TODO(s05-friends-s08)", StringComparison.Ordinal));
    }
}
