using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.State;
using Lifestone.Net.Session;

namespace Lifestone.Client.Session.Actions.Trackers;

// Retail-gap S08: the social page's fellowship and friends verbs (docs/retail-ui.md sections 23.18.2 and 23.18.3). All are lane Immediate and go out in call order, which the leader's Quit
// (retail's gmFellowshipUI hands leadership over first, then quits) needs.

/// <summary>
/// A social verb's shared shape: refused outside the world; the send; then confirmed by the event that answers it (an <c>Answers</c> override, read only after the send), or sent when it has no answer
/// to wait for. A model that already looked done at the send confirms nothing.
/// </summary>
internal abstract class SocialTracker(ActionHandle handle, double timeoutSeconds) : ActionTracker(handle, ActionLane.Immediate, timeoutSeconds)
{
    private bool _sent;

    /// <summary>The extra refusal after the world check (null for none).</summary>
    protected virtual string? Refuse(ActionApi api) => null;

    /// <summary>Sends the message.</summary>
    protected abstract void Put(IAcSession session, ActionApi api);

    /// <summary>The outcome detail when the verb is answered by nothing (null: wait for the answering event).</summary>
    protected virtual string? SentDetail => null;

    /// <summary>True when this fellowship change is the server's answer to the verb.</summary>
    protected virtual bool Answers(in FellowshipChanged e, ActionApi api) => false;

    /// <summary>True when this friends change is the server's answer to the verb.</summary>
    protected virtual bool Answers(in FriendsChanged e, ActionApi api) => false;

    /// <summary>The confirmed outcome's detail.</summary>
    protected virtual string DoneDetail => "the server answered";

    /// <inheritdoc/>
    internal sealed override string? Refusal(ActionApi api) => WorldTrackers.NotInWorld(api) ?? Refuse(api);

    /// <inheritdoc/>
    internal sealed override ActionOutcome? Send(IAcSession? session, ActionApi api)
    {
        _sent = true;
        Put(session!, api);
        return SentDetail is { } detail ? new ActionOutcome(ActionOutcomeKind.Sent, 0, detail) : null;
    }

    /// <inheritdoc/>
    internal sealed override void OnFellowship(in FellowshipChanged e, ActionApi api)
    {
        if (_sent && Resolution is null && Answers(in e, api))
        {
            Resolve(new ActionOutcome(ActionOutcomeKind.Confirmed, 0, DoneDetail));
        }
    }

    /// <inheritdoc/>
    internal sealed override void OnFriends(in FriendsChanged e, ActionApi api)
    {
        if (_sent && Resolution is null && Answers(in e, api))
        {
            Resolve(new ActionOutcome(ActionOutcomeKind.Confirmed, 0, DoneDetail));
        }
    }

    /// <summary>The refusal when the player is in no fellowship.</summary>
    protected static string? NoFellowship(ActionApi api) => api.State.Fellowship is null ? "the player is in no fellowship" : null;
}

/// <summary>
/// <see cref="IActionApi.CreateFellowship"/>: GameAction 0x00A2; ACE answers a FullUpdate (<c>Player.FellowshipCreate</c>). An empty name goes out as retail's <c>CreateFellowship</c> sends it (the tab's
/// default holds it back first: glitch 6.1f).
/// </summary>
internal sealed class CreateFellowshipTracker(ActionHandle handle, string name, bool shareXp) : SocialTracker(handle, ActionPolicySocial.AnswerSeconds)
{
    internal override string WouldSend => "GameAction 0x00A2 FellowshipCreate name=" + name + " share_xp=" + (shareXp ? 1 : 0);

    protected override void Put(IAcSession session, ActionApi api) => session.SendFellowshipCreate(name, shareXp);

    protected override bool Answers(in FellowshipChanged e, ActionApi api) =>
        e is { Change: FellowshipChange.FullUpdate, NewFellowship: true } && api.State.Fellowship is { } f && f.Leader == api.State.Self.Guid;

    protected override string DoneDetail => "the player leads a fellowship";
}

/// <summary><see cref="IActionApi.QuitFellowship"/>: GameAction 0x00A3 {disband}; ACE answers Quit or Disband.</summary>
internal sealed class QuitFellowshipTracker(ActionHandle handle, bool disband) : SocialTracker(handle, ActionPolicySocial.AnswerSeconds)
{
    internal override string WouldSend => "GameAction 0x00A3 FellowshipQuit disband=" + (disband ? 1 : 0);

    protected override string? Refuse(ActionApi api) => NoFellowship(api);

    protected override void Put(IAcSession session, ActionApi api) => session.SendFellowshipQuit(disband);

    protected override bool Answers(in FellowshipChanged e, ActionApi api) =>
        e.Change == FellowshipChange.Disbanded || (e.Change is FellowshipChange.Quit or FellowshipChange.Dismissed && e.Fellow == api.State.Self.Guid);

    protected override string DoneDetail => "the player is in no fellowship";
}

/// <summary><see cref="IActionApi.DismissFellow"/>: GameAction 0x00A4 {guid}; ACE answers Dismiss and a FullUpdate.</summary>
internal sealed class DismissFellowTracker(ActionHandle handle, uint guid) : SocialTracker(handle, ActionPolicySocial.AnswerSeconds)
{
    internal override string WouldSend => "GameAction 0x00A4 FellowshipDismiss guid=" + ActionText.Hex(guid);

    protected override string? Refuse(ActionApi api) => NoFellowship(api) ?? (api.State.Fellowship!.IsFellow(guid) ? null : "that id is no member of the fellowship");

    protected override void Put(IAcSession session, ActionApi api) => session.SendFellowshipDismiss(guid);

    protected override bool Answers(in FellowshipChanged e, ActionApi api) => e is { Change: FellowshipChange.Dismissed, WasFellow: true } && e.Fellow == guid;

    protected override string DoneDetail => "the member was dismissed";
}

/// <summary><see cref="IActionApi.RecruitFellow"/>: GameAction 0x00A5 {guid}; the answer is the other player's, so it is only sent.</summary>
internal sealed class RecruitFellowTracker(ActionHandle handle, uint guid) : SocialTracker(handle, double.PositiveInfinity)
{
    internal override string WouldSend => "GameAction 0x00A5 FellowshipRecruit guid=" + ActionText.Hex(guid);

    protected override string? Refuse(ActionApi api) => NoFellowship(api);

    protected override void Put(IAcSession session, ActionApi api) => session.SendFellowshipRecruit(guid);

    protected override string? SentDetail => "the invitation is the other player's to answer";
}

/// <summary><see cref="IActionApi.FellowshipUpdateRequest"/>: GameAction 0x00A6 {panel open}; sent.</summary>
internal sealed class FellowshipUpdateRequestTracker(ActionHandle handle, bool panelOpen) : SocialTracker(handle, double.PositiveInfinity)
{
    internal override string WouldSend => "GameAction 0x00A6 FellowshipUpdateRequest open=" + (panelOpen ? 1 : 0);

    protected override void Put(IAcSession session, ActionApi api) => session.SendFellowshipUpdateRequest(panelOpen);

    protected override string? SentDetail => panelOpen ? "the tab shows" : "the tab hides";
}

/// <summary><see cref="IActionApi.AssignFellowshipLeader"/>: GameAction 0x0290 {guid}; ACE answers a FullUpdate with the new leader.</summary>
internal sealed class AssignFellowshipLeaderTracker(ActionHandle handle, uint guid) : SocialTracker(handle, ActionPolicySocial.AnswerSeconds)
{
    internal override string WouldSend => "GameAction 0x0290 FellowshipAssignNewLeader guid=" + ActionText.Hex(guid);

    protected override string? Refuse(ActionApi api) => NoFellowship(api);

    protected override void Put(IAcSession session, ActionApi api) => session.SendFellowshipAssignNewLeader(guid);

    protected override bool Answers(in FellowshipChanged e, ActionApi api) => e.Change == FellowshipChange.LeaderChanged && e.Fellow == guid;

    protected override string DoneDetail => "the leader changed";
}

/// <summary><see cref="IActionApi.SetFellowshipOpenness"/>: GameAction 0x0291 {open}; ACE answers a FullUpdate (a locked fellowship refuses).</summary>
internal sealed class SetFellowshipOpennessTracker(ActionHandle handle, bool open) : SocialTracker(handle, ActionPolicySocial.AnswerSeconds)
{
    internal override string WouldSend => "GameAction 0x0291 FellowshipChangeOpenness open=" + (open ? 1 : 0);

    protected override string? Refuse(ActionApi api) => NoFellowship(api);

    protected override void Put(IAcSession session, ActionApi api) => session.SendFellowshipChangeOpenness(open);

    protected override bool Answers(in FellowshipChanged e, ActionApi api) => e.Change == FellowshipChange.FullUpdate && api.State.Fellowship is { } f && f.Open == open;

    protected override string DoneDetail => open ? "the fellowship is open" : "the fellowship is closed";
}

/// <summary>
/// <see cref="IActionApi.AddFriend"/>: GameAction 0x0018 {name}; ACE answers a FriendsListUpdate of type 1, or refuses with one of its Broadcast chat lines (<c>HandleActionAddFriend</c>,
/// <c>Player_Character.cs</c> 141-171), which ends the add as a <see cref="ActionOutcomeKind.ServerError"/>. The name goes out as given, empty included, as retail's <c>Request_AddFriend</c>
/// (11.6096 0x0048D520) sends it.
/// </summary>
internal sealed class AddFriendTracker(ActionHandle handle, string name) : SocialTracker(handle, ActionPolicySocial.AnswerSeconds)
{
    /// <summary>ACE's refusal lines, in the order <c>HandleActionAddFriend</c> checks them (its own name, no such character, listed already).</summary>
    internal static readonly string[] RefusalLines =
    [
        "Sorry, but you can't be friends with yourself.",
        "That character does not exist",
        "That character is already in your friends list",
    ];

    internal override string WouldSend => "GameAction 0x0018 AddFriend name=" + name;

    protected override void Put(IAcSession session, ActionApi api) => session.SendAddFriend(name);

    protected override bool Answers(in FriendsChanged e, ActionApi api) =>
        e.Change == FriendsChange.Added && api.State.Friends.Find(e.Id) is { } added && string.Equals(added.Name, name.Trim(), StringComparison.OrdinalIgnoreCase);

    protected override string DoneDetail => "the friend is listed";

    // ChatPacket.SendServerMessage: an F7E0 line of ChatMessageType.Broadcast (0). Only the add in flight reads it, the oldest first.
    internal override bool OnChat(in ChatReceived e, ActionApi api)
    {
        var line = e.Line;
        if (line.Kind == ChatKind.System && line.ChatType == 0 && Array.IndexOf(RefusalLines, line.Text) >= 0)
        {
            Resolve(new ActionOutcome(ActionOutcomeKind.ServerError, 0, line.Text));
            return true;
        }

        return false;
    }
}

/// <summary><see cref="IActionApi.RemoveFriend"/>: GameAction 0x0017 {id}; ACE answers a FriendsListUpdate of type 2.</summary>
internal sealed class RemoveFriendTracker(ActionHandle handle, uint friendId) : SocialTracker(handle, ActionPolicySocial.AnswerSeconds)
{
    internal override string WouldSend => "GameAction 0x0017 RemoveFriend id=" + ActionText.Hex(friendId);

    protected override string? Refuse(ActionApi api) => api.State.Friends.Known && api.State.Friends.Find(friendId) is null ? "that id is not on the friends list" : null;

    protected override void Put(IAcSession session, ActionApi api) => session.SendRemoveFriend(friendId);

    protected override bool Answers(in FriendsChanged e, ActionApi api) => e.Change == FriendsChange.Removed && e.Id == friendId;

    protected override string DoneDetail => "the friend left the list";
}

/// <summary><see cref="IActionApi.RemoveAllFriends"/>: GameAction 0x0025; ACE answers nothing, and the list is cleared locally at the send (<see cref="SessionNotices.FriendsCleared"/>).</summary>
internal sealed class RemoveAllFriendsTracker(ActionHandle handle) : SocialTracker(handle, double.PositiveInfinity)
{
    internal override string WouldSend => "GameAction 0x0025 RemoveAllFriends";

    protected override void Put(IAcSession session, ActionApi api)
    {
        session.SendRemoveAllFriends();
        api.ApplyLocal(SessionNotices.FriendsCleared);
    }

    protected override string? SentDetail => "the list is cleared";
}

/// <summary>The social verbs' time limit (a Lifestone choice under owner decision D49: retail has none): ACE answers inside the same action, so the house query's 5 s.</summary>
internal static class ActionPolicySocial
{
    /// <summary>A verb ACE answers with one event.</summary>
    internal const double AnswerSeconds = 5;
}
