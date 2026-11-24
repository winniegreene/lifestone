using Lifestone.Client.Session.Contracts;
using Lifestone.Tests.Shared.Net;
using F = Lifestone.Tests.Shared.Net.AceFellowshipWriters.Fellow;

namespace Lifestone.Client.Tests.Session;

/// <summary>
/// Retail-gap S08, the read model: the player's fellowship (<see cref="GameState.Fellowship"/>) as retail's <c>ClientFellowshipSystem</c> keeps it (<c>Handle_Fellowship__FullUpdate</c> 11.6096
/// 0x0056A160, <c>_UpdateFellow</c> 0x00569E60, <c>_Quit</c> 0x0056AC30, <c>_Dismiss</c> 0x0056ACB0, 11.4186 <c>_Disband</c> 0x00569E70), the friends list (<see cref="GameState.Friends"/>, retail's
/// <c>gmFriendsUI::RecvNotice_UpdateFriendsList</c> 0x0048E550), the world exit, and the eleven verbs' gates, sends and answers.
/// </summary>
public sealed class FellowshipReducerTests
{
    private const uint Player = WorldActionRig.Player;
    private static readonly F Me = new(Player, 20, 100, 200, 300, "Me");
    private static readonly F Bob = new(0x50000002, 30, 150, 250, 350, "Bob");
    private static readonly F Cy = new(0x50000012, 5, 50, 60, 70, "Cy");
    private uint _event;

    private static WorldActionRig InWorld()
    {
        var r = new WorldActionRig();
        r.H.R.ClearEvents();
        return r;
    }

    private void Full(WorldActionRig r, uint leader, bool open = false, params F[] fellows) =>
        r.Raw(AceFellowshipWriters.FullUpdate(++_event, "Wanderers", leader, shareXp: true, evenSplit: false, open, locked: false, departed: null, locks: [], fellows));

    private void FullEven(WorldActionRig r, uint leader, bool even, params F[] fellows) =>
        r.Raw(AceFellowshipWriters.FullUpdate(++_event, "Wanderers", leader, shareXp: true, evenSplit: even, open: false, locked: false, departed: null, locks: [], fellows));

    [Fact]
    public void A_full_update_makes_a_new_fellowship_in_retail_member_order()
    {
        var r = InWorld();
        Full(r, Player, false, Me, Bob, Cy); // buckets of 16: 0x...01 -> 1, 0x...02 -> 2, 0x...12 -> 2 (later first)

        var f = r.H.R.State.Fellowship!;
        Assert.Equal([Me.Guid, Cy.Guid, Bob.Guid], f.Members.Select(static m => m.Guid));
        Assert.Equal([Me.Guid, Bob.Guid, Cy.Guid], f.SystemOrder.Select(static m => m.Guid)); // the system's copy: wire order inside a bucket
        Assert.Equal(("Wanderers", Player, true, false, false), (f.Name, f.Leader, f.ShareXp, f.EvenSplit, f.Open));
        Assert.Equal(new FellowEntry(Bob.Guid, "Bob", 30, 150, 250, 350, 149, 248, 347, 0x10), f.Find(Bob.Guid));
        Assert.Equal(Cy.Guid, f.FirstNonLeader);
        var change = Assert.Single(r.H.R.Of<FellowshipChanged>());
        Assert.Equal((FellowshipChange.FullUpdate, true, true, "Me"), (change.Change, change.NewFellowship, change.PlayerLed, change.LeaderName));
    }

    [Fact]
    public void A_new_leader_of_the_same_fellowship_raises_the_leader_change()
    {
        var r = InWorld();
        Full(r, Player, false, Me, Bob);
        r.H.R.ClearEvents();
        Full(r, Bob.Guid, false, Me, Bob);

        var changes = r.H.R.Of<FellowshipChanged>();
        Assert.Equal([FellowshipChange.FullUpdate, FellowshipChange.LeaderChanged], changes.Select(static c => c.Change));
        Assert.False(changes[0].NewFellowship);
        Assert.Equal((Bob.Guid, Player, "Bob"), (changes[1].Fellow, changes[1].Previous, changes[1].MemberName));
    }

    [Fact]
    public void Update_fellow_adds_at_the_system_bucket_head_which_is_the_tab_bucket_tail_or_replaces_and_is_ignored_without_a_fellowship()
    {
        var r = InWorld();
        r.Raw(AceFellowshipWriters.UpdateFellow(++_event, Bob, false, 1));
        Assert.Null(r.H.R.State.Fellowship);
        Assert.Contains(r.H.R.Log.Entries, e => e.Message.Contains("dereferences none", StringComparison.Ordinal));

        Full(r, Player, false, Me, Bob);
        r.H.R.ClearEvents();
        r.Raw(AceFellowshipWriters.UpdateFellow(++_event, Cy, false, 1));
        Assert.Equal([Me.Guid, Cy.Guid, Bob.Guid], r.H.R.State.Fellowship!.SystemOrder.Select(static m => m.Guid));
        Assert.Equal([Me.Guid, Bob.Guid, Cy.Guid], r.H.R.State.Fellowship.Members.Select(static m => m.Guid));
        Assert.Equal([FellowshipChange.FellowAdded, FellowshipChange.FellowUpdated], r.H.R.Of<FellowshipChanged>().Select(static c => c.Change));

        r.H.R.ClearEvents();
        r.Raw(AceFellowshipWriters.UpdateFellow(++_event, Bob with { Level = 31 }, true, 2));
        Assert.Equal(31u, r.H.R.State.Fellowship!.Find(Bob.Guid)!.Level);
        Assert.Equal([Me.Guid, Bob.Guid, Cy.Guid], r.H.R.State.Fellowship.Members.Select(static m => m.Guid));
        var updated = Assert.Single(r.H.R.Of<FellowshipChanged>());
        Assert.Equal((FellowshipChange.FellowUpdated, 2u), (updated.Change, updated.UpdateType));
    }

    [Fact]
    public void Quit_and_dismiss_capture_the_names_before_the_change()
    {
        var r = InWorld();
        Full(r, Bob.Guid, false, Me, Bob, Cy);
        r.H.R.ClearEvents();
        r.Raw(AceFellowshipWriters.Member(++_event, 0x00A4, Cy.Guid));
        var dismissed = Assert.Single(r.H.R.Of<FellowshipChanged>());
        Assert.Equal((FellowshipChange.Dismissed, Cy.Guid, "Cy", "Bob", "Wanderers", false), (dismissed.Change, dismissed.Fellow, dismissed.MemberName, dismissed.LeaderName, dismissed.FellowshipName, dismissed.PlayerLed));
        Assert.False(r.H.R.State.Fellowship!.IsFellow(Cy.Guid));

        r.H.R.ClearEvents();
        r.Raw(AceFellowshipWriters.Member(++_event, 0x00A3, Player));
        Assert.Null(r.H.R.State.Fellowship);
        var quit = Assert.Single(r.H.R.Of<FellowshipChanged>());
        Assert.Equal((FellowshipChange.Quit, Player, "Wanderers"), (quit.Change, quit.Fellow, quit.FellowshipName));
    }

    [Fact]
    public void A_quit_or_dismiss_naming_no_member_changes_nothing_and_says_so()
    {
        var r = InWorld();
        Full(r, Player, false, Me, Bob);
        var before = r.H.R.State.Fellowship;
        var revision = r.H.R.State.FellowshipRevision;
        r.H.R.ClearEvents();
        r.Raw(AceFellowshipWriters.Member(++_event, 0x00A3, 0x50000077));
        r.Raw(AceFellowshipWriters.Member(++_event, 0x00A4, 0x50000077));

        Assert.Same(before, r.H.R.State.Fellowship);
        Assert.Equal(revision, r.H.R.State.FellowshipRevision);
        var changes = r.H.R.Of<FellowshipChanged>();
        Assert.Equal([FellowshipChange.Quit, FellowshipChange.Dismissed], changes.Select(static c => c.Change));
        Assert.All(changes, static c => Assert.False(c.WasFellow));
    }

    [Fact]
    public void The_even_split_is_recalculated_on_a_quit_and_a_level_through_vitals_but_a_full_update_is_kept_as_sent()
    {
        // Fellowship::RecalculateEvenXPSplitting (11.6096 0x005BA420) from RemoveFellow (0x005BA7C0) and UpdateFellow (0x005BA870); Fellowship::operator= copies a FullUpdate's flag.
        var r = InWorld();
        var leader = Me with { Level = 40 };
        var high = Bob with { Level = 41 };
        var low = Cy with { Level = 30 };
        FullEven(r, Player, false, leader, high, low);
        Assert.False(r.H.R.State.Fellowship!.EvenSplit);
        r.Raw(AceFellowshipWriters.Member(++_event, 0x00A3, low.Guid)); // ACE's Fellowship.QuitFellowship sends only 0x00A3 for a non-leader
        Assert.True(r.H.R.State.Fellowship!.EvenSplit);

        FullEven(r, Player, false, leader, Bob with { Level = 34 });
        Assert.False(r.H.R.State.Fellowship!.EvenSplit); // 34 + 5 < 40
        r.Raw(AceFellowshipWriters.UpdateFellow(++_event, Bob with { Level = 35 }, true, 3)); // the level comes in the next vitals update (ACE OnFellowLevelUp)
        Assert.True(r.H.R.State.Fellowship!.EvenSplit); // 35 + 5 = 40

        FullEven(r, Player, false, leader, Bob with { Level = 35 });
        Assert.False(r.H.R.State.Fellowship!.EvenSplit); // a FullUpdate is not recalculated
    }

    [Fact]
    public void Disband_drops_the_fellowship_and_the_world_exit_drops_it_silently()
    {
        var r = InWorld();
        Full(r, Player, false, Me, Bob);
        r.H.R.ClearEvents();
        r.Raw(AceFellowshipWriters.Empty(++_event, 0x02BF));
        Assert.Null(r.H.R.State.Fellowship);
        var disband = Assert.Single(r.H.R.Of<FellowshipChanged>());
        Assert.Equal((FellowshipChange.Disbanded, true, "Me"), (disband.Change, disband.PlayerLed, disband.LeaderName));

        Full(r, Player, false, Me);
        r.Raw(AceFellowshipWriters.Friends(++_event, 0, (0x50000009, true, "Ann")));
        r.H.R.ClearEvents();
        r.H.R.Reducer.OnCharacterLogOff(r.H.R.Context);
        Assert.Null(r.H.R.State.Fellowship);
        Assert.False(r.H.R.State.Friends.Known);
        Assert.Equal(FellowshipChange.Dropped, Assert.Single(r.H.R.Of<FellowshipChanged>()).Change);
        Assert.Equal(FriendsChange.Dropped, Assert.Single(r.H.R.Of<FriendsChanged>()).Change);
    }

    [Fact]
    public void The_friends_list_keeps_wire_order_adds_at_the_head_and_follows_removes_and_status()
    {
        var r = InWorld();
        Assert.False(r.H.R.State.Friends.Known);
        r.Raw(AceFellowshipWriters.Friends(++_event, 0, (0x50000009, true, "Zed"), (0x5000000A, false, "Amy")));
        Assert.True(r.H.R.State.Friends.Known);
        Assert.Equal(["Zed", "Amy"], r.H.R.State.Friends.Ordered.Select(static f => f.Name));

        r.Raw(AceFellowshipWriters.Friends(++_event, 1, (0x5000000B, false, "Kai")));
        Assert.Equal(["Kai", "Zed", "Amy"], r.H.R.State.Friends.Ordered.Select(static f => f.Name));

        r.Raw(AceFellowshipWriters.Friends(++_event, 4, (0x5000000A, true, "Amy")));
        Assert.True(r.H.R.State.Friends.Find(0x5000000A)!.Online);

        r.Raw(AceFellowshipWriters.Friends(++_event, 2, (0x50000009, true, "Zed")));
        r.Raw(AceFellowshipWriters.Friends(++_event, 3, (0x5000000B, false, "Kai")));
        Assert.Equal(["Amy"], r.H.R.State.Friends.Ordered.Select(static f => f.Name));
        Assert.Equal(
            [FriendsChange.Full, FriendsChange.Added, FriendsChange.Status, FriendsChange.Removed, FriendsChange.Removed],
            r.H.R.Of<FriendsChanged>().Select(static c => c.Change));

        r.Raw(AceFellowshipWriters.Friends(++_event, 8, (0x5000000A, true, "Amy")));
        Assert.Contains(r.H.R.Log.Entries, e => e.Message.Contains("TODO(friends-update-type)", StringComparison.Ordinal));
        Assert.Equal(5, r.H.R.Of<FriendsChanged>().Count);
    }

    [Fact]
    public void The_fellowship_verbs_send_in_call_order_and_are_answered_by_the_model()
    {
        var r = InWorld();
        var refused = r.Api.QuitFellowship(false, ActionSource.Ui);
        var create = r.Api.CreateFellowship("Wanderers", true, ActionSource.Ui);
        r.Tick();
        Assert.Equal(ActionOutcomeKind.Refused, refused.Outcome!.Value.Kind);
        Assert.Contains("no fellowship", refused.Outcome.Value.Detail, StringComparison.Ordinal);
        var sent = Assert.Single(r.H.Net.Of(FakeSendKind.FellowshipCreate));
        Assert.Equal(("Wanderers", 1u), (sent.Text, sent.Guid));
        Assert.Null(create.Outcome);

        Full(r, Player, false, Me, Bob);
        r.Tick();
        Assert.Equal(ActionOutcomeKind.Confirmed, create.Outcome!.Value.Kind);

        r.Raw(AceFellowshipWriters.UpdateFellow(++_event, Bob, true, 3)); // a vitals update answers none of the verbs below
        var leader = r.Api.AssignFellowshipLeader(Bob.Guid, ActionSource.Ui);
        var quit = r.Api.QuitFellowship(false, ActionSource.Ui);
        var open = r.Api.SetFellowshipOpenness(true, ActionSource.Ui);
        var dismiss = r.Api.DismissFellow(Bob.Guid, ActionSource.Ui);
        var recruit = r.Api.RecruitFellow(0x50000033, ActionSource.Ui);
        var panel = r.Api.FellowshipUpdateRequest(true, ActionSource.Ui);
        r.Tick();
        Assert.Equal(
            [FakeSendKind.FellowshipAssignNewLeader, FakeSendKind.FellowshipQuit, FakeSendKind.FellowshipChangeOpenness, FakeSendKind.FellowshipDismiss, FakeSendKind.FellowshipRecruit, FakeSendKind.FellowshipUpdateRequest],
            r.H.Net.Kinds().SkipWhile(static k => k != FakeSendKind.FellowshipAssignNewLeader).Take(6));
        Assert.Equal(ActionOutcomeKind.Sent, recruit.Outcome!.Value.Kind);
        Assert.Equal(ActionOutcomeKind.Sent, panel.Outcome!.Value.Kind);

        r.Raw(AceFellowshipWriters.UpdateFellow(++_event, Bob, true, 3));
        r.Tick();
        Assert.Null(leader.Outcome);
        Assert.Null(open.Outcome);
        Assert.Null(dismiss.Outcome);

        // ACE's leader hand-over: the new-leader FullUpdate, then the player's own quit, both reduced before the next tick.
        Full(r, Bob.Guid, true, Me, Bob);
        r.Raw(AceFellowshipWriters.Member(++_event, 0x00A3, Player));
        r.Tick();
        Assert.Equal(ActionOutcomeKind.Confirmed, leader.Outcome!.Value.Kind);
        Assert.Equal(ActionOutcomeKind.Confirmed, open.Outcome!.Value.Kind);
        Assert.Equal(ActionOutcomeKind.Confirmed, quit.Outcome!.Value.Kind);
        Assert.Null(dismiss.Outcome); // the player's fellowship went, but Bob was not dismissed: no answer
    }

    [Fact]
    public void Dismiss_is_confirmed_by_the_dismissal_of_that_fellow_and_refused_for_a_stranger()
    {
        var r = InWorld();
        Full(r, Player, false, Me, Bob, Cy);
        var stranger = r.Api.DismissFellow(0x50000077, ActionSource.Ui);
        var dismiss = r.Api.DismissFellow(Bob.Guid, ActionSource.Ui);
        r.Tick();
        Assert.Equal(ActionOutcomeKind.Refused, stranger.Outcome!.Value.Kind);
        r.Raw(AceFellowshipWriters.Member(++_event, 0x00A4, Cy.Guid));
        r.Tick();
        Assert.Null(dismiss.Outcome);
        r.Raw(AceFellowshipWriters.Member(++_event, 0x00A4, Bob.Guid));
        r.Tick();
        Assert.Equal(ActionOutcomeKind.Confirmed, dismiss.Outcome!.Value.Kind);
    }

    [Fact]
    public void An_empty_fellowship_name_is_sent_as_retail_sends_it()
    {
        var r = InWorld();
        var empty = r.Api.CreateFellowship(string.Empty, true, ActionSource.Ui);
        r.Tick();
        Assert.Null(empty.Outcome);
        Assert.Equal(string.Empty, Assert.Single(r.H.Net.Of(FakeSendKind.FellowshipCreate)).Text);
    }

    [Fact]
    public void The_friends_verbs_and_the_single_option_send_and_apply()
    {
        var r = InWorld();
        r.Raw(AceFellowshipWriters.Friends(++_event, 0, (0x50000009, true, "Zed")));
        var again = r.Api.AddFriend("Zed", ActionSource.Ui); // ACE refuses with a chat line only
        var add = r.Api.AddFriend("amy ", ActionSource.Ui);
        var remove = r.Api.RemoveFriend(0x50000009, ActionSource.Ui);
        var unlisted = r.Api.RemoveFriend(0x50000044, ActionSource.Ui);
        r.Tick();
        Assert.Equal(["Zed", "amy "], r.H.Net.Of(FakeSendKind.AddFriend).Select(static s => s.Text));
        Assert.Equal(0x50000009u, Assert.Single(r.H.Net.Of(FakeSendKind.RemoveFriend)).Guid);
        Assert.Equal(ActionOutcomeKind.Refused, unlisted.Outcome!.Value.Kind);
        r.Raw(AceFellowshipWriters.Friends(++_event, 4, (0x50000009, false, "Zed"))); // a status change answers neither verb
        r.Tick();
        Assert.Null(again.Outcome);
        Assert.Null(add.Outcome);
        Assert.Null(remove.Outcome);
        r.Raw(AceFellowshipWriters.Friends(++_event, 1, (0x5000000A, false, "Amy")));
        r.Raw(AceFellowshipWriters.Friends(++_event, 2, (0x50000009, true, "Zed")));
        r.Tick();
        Assert.Equal(ActionOutcomeKind.Confirmed, add.Outcome!.Value.Kind);
        Assert.Equal(ActionOutcomeKind.Confirmed, remove.Outcome!.Value.Kind);
        Assert.Null(again.Outcome);

        r.H.R.ClearEvents();
        var all = r.Api.RemoveAllFriends(ActionSource.Ui);
        r.Tick();
        Assert.Equal(ActionOutcomeKind.Sent, all.Outcome!.Value.Kind);
        Assert.Single(r.H.Net.Of(FakeSendKind.RemoveAllFriends));
        Assert.Equal(0, r.H.R.State.Friends.Count);
        Assert.True(r.H.R.State.Friends.Known);
        Assert.Equal(FriendsChange.Cleared, Assert.Single(r.H.R.Of<FriendsChanged>()).Change);

        r.H.R.Reducer.OnPlayerDescription(r.H.R.Context, new Lifestone.Net.Types.GameEventHeader(Player, ++_event, Lifestone.Net.Messages.GameEventTypes.PlayerDescription), new Lifestone.Net.Messages.PlayerDescriptionMsg { Options1 = 0x1, Options2 = 0x2 });
        var word2 = r.H.R.State.Self.Qualities.CharacterOptions2;
        var option = r.Api.SetCharacterOption(0x27, true, ActionSource.Ui); // AppearOffline: word 2 bit 0x1000
        r.Tick();
        Assert.Equal(ActionOutcomeKind.Sent, option.Outcome!.Value.Kind);
        var single = Assert.Single(r.H.Net.Of(FakeSendKind.SetSingleCharacterOption));
        Assert.Equal((0x27u, 1u), (single.Guid, single.Amount));
        Assert.Equal(word2 | 0x1000, r.H.R.State.Self.Qualities.CharacterOptions2);
    }
}
