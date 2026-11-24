using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using static Lifestone.Client.Tests.Session.AllegianceFixtures;

namespace Lifestone.Client.Tests.Session;

/// <summary>
/// Retail-gap S07: the session's allegiance (docs/retail-ui.md section 23.18.1): the tree built as <c>AllegianceHierarchy::Add</c> builds it, the update's state and event, retail's login and info chat
/// lines, the player's Patron and Monarch instance ids, and the three actions' trackers.
/// </summary>
public sealed class ReducerAllegianceTests
{
    private static void Update(WorldActionRig r, AllegianceProfileMsg profile, uint rank = 2) =>
        r.H.R.Reducer.OnAllegianceUpdate(r.H.R.Context, new GameEventHeader(Player, 1, GameEventTypes.AllegianceUpdate), new AllegianceUpdateMsg(rank, profile));

    private static List<string> Chat(WorldActionRig r)
    {
        var chat = r.H.State.Chat;
        return [.. Enumerable.Range(0, chat.Count).Select(i => chat[i].Text)];
    }

    [Fact]
    public void The_tree_lists_vassals_in_the_reverse_of_the_wire_and_refuses_as_retail()
    {
        var profile = Profile(Full());
        Assert.Equal(MonarchId, profile.MonarchId);
        Assert.Equal(PatronId, profile.PatronOf(Player)!.Guid);
        Assert.Equal(MonarchId, profile.PatronOf(PatronId)!.Guid);
        Assert.Null(profile.PatronOf(MonarchId));
        Assert.Equal([VassalB, VassalA], profile.VassalsOf(Player).Select(static v => v.Guid)); // head insert: the reverse of the wire's order
        Assert.True(profile.Contains(VassalA));
        Assert.False(profile.Contains(Stranger));
        Assert.Null(profile.Refusal);

        // The monarch's MayPassupExperience is cleared after the unpack.
        var withPassup = new AllegianceProfileMsg(1, 0, Hierarchy("X", new AllegianceNodeRecord(0, Record(MonarchId, "M") with { Bitfield = 0x1C })));
        Assert.False(Profile(withPassup).Monarch!.MayPassup);

        // An unknown parent stops the build and keeps what it has.
        var broken = new AllegianceProfileMsg(3, 0, Hierarchy("X",
            new AllegianceNodeRecord(0, Record(MonarchId, "M")),
            new AllegianceNodeRecord(Stranger, Record(Player, "P")),
            new AllegianceNodeRecord(MonarchId, Record(VassalA, "A"))));
        var partial = Profile(broken);
        Assert.Contains("unknown parent", partial.Refusal, StringComparison.Ordinal);
        Assert.False(partial.Contains(Player));
        Assert.False(partial.Contains(VassalA));

        var duplicate = Profile(new AllegianceProfileMsg(2, 0, Hierarchy("X", new AllegianceNodeRecord(0, Record(MonarchId, "M")), new AllegianceNodeRecord(MonarchId, Record(MonarchId, "M")))));
        Assert.Contains("repeats", duplicate.Refusal, StringComparison.Ordinal);
        var zero = Profile(new AllegianceProfileMsg(1, 0, Hierarchy("X", new AllegianceNodeRecord(0, Record(0, "Z")))));
        Assert.Null(zero.Monarch);
        Assert.Contains("guid 0", zero.Refusal, StringComparison.Ordinal);
    }

    [Fact]
    public void An_update_sets_the_state_raises_the_revision_and_publishes()
    {
        var r = new WorldActionRig();
        r.H.R.ClearEvents();
        Update(r, Full());

        Assert.NotNull(r.H.State.Allegiance);
        Assert.Equal(1, r.H.State.AllegianceRevision);
        Assert.Equal(new AllegianceChanged(1), Assert.Single(r.H.R.Of<AllegianceChanged>()));
        Assert.Equal(2u, r.H.State.Allegiance!.Rank);
        Update(r, None());
        Assert.Equal(2, r.H.State.AllegianceRevision);
        Assert.Null(r.H.State.Allegiance!.Monarch);
    }

    [Fact]
    public void A_login_notice_writes_retails_line_for_a_member_and_none_for_a_co_vassal()
    {
        var r = new WorldActionRig();
        Update(r, Full());
        var before = r.H.State.Chat.Count;

        r.H.R.Reducer.OnAllegianceLoginNotification(r.H.R.Context, default, new AllegianceLoginNotificationEvent(PatronId, true));
        r.H.R.Reducer.OnAllegianceLoginNotification(r.H.R.Context, default, new AllegianceLoginNotificationEvent(VassalA, false));
        r.H.R.Reducer.OnAllegianceLoginNotification(r.H.R.Context, default, new AllegianceLoginNotificationEvent(Stranger, true)); // a co-vassal: not in the player's profile

        var lines = Chat(r).Skip(before).ToList();
        Assert.Equal(["Patron Two is logged in.", "Vassal A has logged out."], lines);
        Assert.Equal(2, r.H.R.Of<AllegianceLoginNoticed>().Count);
        Assert.False(r.H.State.Allegiance!.LoggedIn(PatronId)); // the profile stays as the 0x0020 gave it (the tab's fix applies the notice)
    }

    [Fact]
    public void The_info_response_writes_retails_lines()
    {
        var r = new WorldActionRig();
        var before = r.H.State.Chat.Count;
        r.H.R.Reducer.OnAllegianceInfoResponse(r.H.R.Context, default, new AllegianceInfoResponseMsg(Player, Full()));

        var lines = Chat(r).Skip(before).ToList();
        Assert.Equal("Note: An asterisk (*) indicates that the character is currently online.", lines[0]);
        Assert.StartsWith("Allegiance information for ", lines[1], StringComparison.Ordinal);
        Assert.EndsWith("Self Three *:", lines[1], StringComparison.Ordinal);
        Assert.StartsWith("   Patron: ", lines[2], StringComparison.Ordinal);
        Assert.EndsWith("Patron Two", lines[2], StringComparison.Ordinal); // offline: no asterisk
        Assert.Equal("   Vassals: ", lines[3]);
        Assert.EndsWith("Vassal B", lines[4], StringComparison.Ordinal);
        Assert.EndsWith("Vassal A *", lines[5], StringComparison.Ordinal);

        var none = r.H.State.Chat.Count;
        r.H.R.Reducer.OnAllegianceInfoResponse(r.H.R.Context, default, new AllegianceInfoResponseMsg(Stranger, Full()));
        Assert.Equal(none, r.H.State.Chat.Count); // a target outside its profile: no lines
    }

    [Fact]
    public void The_players_monarch_instance_id_lands_in_the_qualities_and_anothers_does_not()
    {
        var r = new WorldActionRig();
        r.H.R.ClearEvents();
        r.H.R.Reducer.OnPublicUpdateInstanceId(r.H.R.Context, new PublicUpdateInstanceIdMsg(1, Player, 26, MonarchId));
        Assert.True(r.H.State.Self.Qualities.TryGetInstanceId(26, out var monarch));
        Assert.Equal(MonarchId, monarch);
        Assert.Contains(new QualitiesChanged(QualityChange.InstanceId, 26), r.H.R.Of<QualitiesChanged>());

        r.H.R.Reducer.OnPublicUpdateInstanceId(r.H.R.Context, new PublicUpdateInstanceIdMsg(2, Player, 26, 0));
        Assert.False(r.H.State.Self.Qualities.TryGetInstanceId(26, out _));

        r.H.R.ClearEvents();
        r.H.R.Reducer.OnPublicUpdateInstanceId(r.H.R.Context, new PublicUpdateInstanceIdMsg(1, VassalA, 26, MonarchId));
        Assert.Empty(r.H.R.Of<QualitiesChanged>());
    }

    [Fact]
    public void Update_done_logs_once_a_session()
    {
        var r = new WorldActionRig();
        r.H.R.Reducer.OnAllegianceUpdateDone(r.H.R.Context, default, new AllegianceUpdateDoneEvent(0));
        r.H.R.Reducer.OnAllegianceUpdateDone(r.H.R.Context, default, new AllegianceUpdateDoneEvent(0));
        Assert.Single(r.H.R.Log.Lines, static l => l.Contains("allegiance update done", StringComparison.Ordinal));
    }

    [Fact]
    public void An_update_request_is_confirmed_by_the_next_profile()
    {
        var r = new WorldActionRig();
        var request = r.Api.RequestAllegianceUpdate(true, ActionSource.Client);
        r.Tick();
        Assert.Equal(1, Assert.Single(r.H.Net.Of(FakeSendKind.AllegianceUpdateRequest)).Index);
        Assert.False(request.IsCompleted);
        Update(r, None());
        r.Tick();
        Assert.Equal(ActionOutcomeKind.Confirmed, request.Outcome!.Value.Kind);
    }

    [Fact]
    public void A_swear_is_confirmed_when_the_target_is_the_patron_and_a_break_when_the_link_is_gone()
    {
        var r = new WorldActionRig();
        var swear = r.Api.SwearAllegiance(MonarchId, ActionSource.Ui);
        r.Tick();
        Assert.Equal(MonarchId, Assert.Single(r.H.Net.Of(FakeSendKind.SwearAllegiance)).Guid);
        Update(r, None());
        r.Tick();
        Assert.False(swear.IsCompleted); // not yet the patron
        Update(r, UnderMonarch());
        r.Tick();
        Assert.Equal(ActionOutcomeKind.Confirmed, swear.Outcome!.Value.Kind);

        // A target that is not linked when the break is sent gets nothing from ACE (IsBreakable): a later update does not confirm it, the timeout ends it.
        var stray = r.Api.BreakAllegiance(VassalA, ActionSource.Ui);
        r.Tick();
        Update(r, None());
        r.Tick();
        Assert.False(stray.IsCompleted);
        r.Tick(11);
        Assert.Equal(ActionOutcomeKind.TimedOut, stray.Outcome!.Value.Kind);

        Update(r, AsMonarch());
        r.Tick();
        var kick = r.Api.BreakAllegiance(VassalA, ActionSource.Ui);
        r.Tick();
        Update(r, AsMonarch()); // still linked
        r.Tick();
        Assert.False(kick.IsCompleted);
        Update(r, None());
        r.Tick();
        Assert.Equal(ActionOutcomeKind.Confirmed, kick.Outcome!.Value.Kind);
    }

    [Fact]
    public void A_swear_with_no_answer_times_out_and_none_is_sent_outside_the_world()
    {
        var r = new WorldActionRig();
        var swear = r.Api.SwearAllegiance(MonarchId, ActionSource.Ui);
        r.Tick();
        r.Tick(41);
        Assert.Equal(ActionOutcomeKind.TimedOut, swear.Outcome!.Value.Kind);

        var away = new WorldActionRig(present: false);
        var refused = away.Api.RequestAllegianceUpdate(true, ActionSource.Client);
        away.Tick();
        Assert.True(refused.IsCompleted);
        Assert.Empty(away.H.Net.Of(FakeSendKind.AllegianceUpdateRequest));
    }
}
