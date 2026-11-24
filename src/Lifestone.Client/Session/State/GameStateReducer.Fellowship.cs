using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Session.State;

/// <summary>
/// The player's fellowship and friends list (retail-gap S08, docs/retail-ui.md sections 23.18.2 and 23.18.3): <see cref="GameState.Fellowship"/> from the fellowship events and
/// <see cref="GameState.Friends"/> from GameEvent 0x0021 FriendsListUpdate, kept as retail's <c>ClientFellowshipSystem</c> and <c>gmFriendsUI</c> keep them; one read model the tabs read.
/// </summary>
/// <remarks>
/// <para><b>Full update</b> (<c>Handle_Fellowship__FullUpdate</c>, 11.6096 0x0056A160): the fellowship is replaced; a new leader of an existing fellowship also raises the leader-changed notice.</para>
/// <para><b>Update fellow</b> (<c>Handle_Fellowship__UpdateFellow</c>, 0x00569E60): added or replaced (<c>Fellowship::UpdateFellow</c>, 0x005BA870); the added notice when it was not a fellow, then the
/// updated notice with its type. Retail dereferences the fellowship with no null check; ACE sends it only to members; with none it is ignored and logged once.</para>
/// <para><b>Disband, quit and dismiss</b> (11.4186 <c>Handle_Fellowship__Disband</c> 0x00569E70; 11.6096 <c>_Quit</c> 0x0056AC30, <c>_Dismiss</c> 0x0056ACB0): the player's own id deletes the fellowship,
/// another id is removed. The events carry the names read before the change.</para>
/// <para><b>Friends</b> (<c>gmFriendsUI::RecvNotice_UpdateFriendsList</c>, 11.6096 0x0048E550; ACE <c>FriendsUpdateTypeFlag</c>): 0 replaces the list, 1 puts the first friend at the head, 2 and 3 remove the
/// first friend by id, 4 changes the first friend's online flag. A duplicate add replaces in place (ACE refuses duplicates; retail would list a ghost row).</para>
/// </remarks>
internal sealed partial class GameStateReducer
{
    /// <summary>The reducer's log, for the offline stand-in's own named TODOs (retail-gap S08).</summary>
    internal ILogSink StandInLog => _log;

    private bool _fellowNoFellowshipLogged;
    private bool _fellowLockTableLogged;
    private bool _friendsTypeLogged;
    private readonly HashSet<uint> _fellowDoneLogged = [];

    /// <summary>GameEvent 0x02BE FellowshipFullUpdate.</summary>
    public void OnFellowshipFullUpdate(in InboundContext context, in GameEventHeader header, FellowshipFullUpdateMsg message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var before = _state.Fellowship;
        var wire = new List<FellowEntry>(message.Fellows.Length);
        foreach (var (guid, fellow) in message.Fellows)
        {
            wire.Add(Of(guid, fellow));
        }

        if (message.HasLockTable && message.Locks.Length > 0 && !_fellowLockTableLogged)
        {
            _fellowLockTableLogged = true;
            _log.Info(SessionLog.Category, "ACE's fellowship FullUpdate carries a lock table, which retail's Fellowship::UnPack (11.6096 0x005BA630) never reads; it is counted and shown nowhere, as in retail", new LogField("locks", message.Locks.Length));
        }

        var state = new FellowshipState(
            message.Name,
            message.Leader,
            message.ShareXp != 0,
            message.EvenSplit != 0,
            message.Open != 0,
            message.Locked != 0,
            message.TableSize,
            FellowshipState.SystemOrderOf(wire, message.TableSize),
            [.. message.Departed],
            message.Locks.IsDefault ? 0 : message.Locks.Length);
        _state.Fellowship = state;
        _state.FellowshipRevision++;
        Changed();
        _log.Info(
            SessionLog.Category,
            "the fellowship arrived",
            new LogField("name", state.Name),
            new LogField("leader", state.Leader),
            new LogField("members", state.Members.Count),
            new LogField("share_xp", state.ShareXp),
            new LogField("even", state.EvenSplit),
            new LogField("open", state.Open),
            new LogField("locked", state.Locked));
        Publish(new FellowshipChanged(FellowshipChange.FullUpdate, 0, NewFellowship: before is null, LeaderName: state.LeaderEntry?.Name ?? string.Empty, FellowshipName: state.Name, PlayerLed: state.Leader == _state.Self.Guid));
        if (before is not null && before.Leader != state.Leader)
        {
            Publish(new FellowshipChanged(FellowshipChange.LeaderChanged, state.Leader, Previous: before.Leader, MemberName: state.LeaderEntry?.Name ?? string.Empty, FellowshipName: state.Name));
        }
    }

    /// <summary>GameEvent 0x02C0 FellowshipUpdateFellow.</summary>
    public void OnFellowshipUpdateFellow(in InboundContext context, in GameEventHeader header, in FellowshipUpdateFellowEvent message)
    {
        if (_state.Fellowship is not { } before)
        {
            if (!_fellowNoFellowshipLogged)
            {
                _fellowNoFellowshipLogged = true;
                _log.Warn(SessionLog.Category, "a FellowshipUpdateFellow (0x02C0) with no fellowship: ignored (retail's Handle_Fellowship__UpdateFellow, 11.6096 0x00569E60, dereferences none; ACE sends it only to members)", new LogField("fellow", message.Guid));
            }

            return;
        }

        var added = !before.IsFellow(message.Guid);
        var entry = Of(message.Guid, message.Fellow);
        _state.Fellowship = before.With(entry);
        _state.FellowshipRevision++;
        Changed();
        if (added)
        {
            _log.Info(SessionLog.Category, "a fellow joined", new LogField("fellow", message.Guid), new LogField("name", entry.Name));
            Publish(new FellowshipChanged(FellowshipChange.FellowAdded, message.Guid, MemberName: entry.Name, FellowshipName: before.Name, PlayerLed: before.Leader == _state.Self.Guid));
        }

        Publish(new FellowshipChanged(FellowshipChange.FellowUpdated, message.Guid, message.UpdateType, MemberName: entry.Name, FellowshipName: before.Name));
    }

    /// <summary>GameEvent 0x02BF FellowshipDisband.</summary>
    public void OnFellowshipDisband(in InboundContext context, in GameEventHeader header)
    {
        if (_state.Fellowship is not { } before)
        {
            _log.Info(SessionLog.Category, "a FellowshipDisband (0x02BF) with no fellowship: nothing to delete");
            return;
        }

        _state.Fellowship = null;
        _state.FellowshipRevision++;
        Changed();
        _log.Info(SessionLog.Category, "the fellowship was disbanded", new LogField("name", before.Name));
        Publish(new FellowshipChanged(FellowshipChange.Disbanded, 0, LeaderName: before.LeaderEntry?.Name ?? string.Empty, FellowshipName: before.Name, PlayerLed: before.Leader == _state.Self.Guid));
    }

    /// <summary>GameEvent 0x00A3 FellowshipQuit.</summary>
    public void OnFellowshipQuit(in InboundContext context, in GameEventHeader header, in FellowshipMemberEvent message) => MemberLeft(FellowshipChange.Quit, message.Guid);

    /// <summary>GameEvent 0x00A4 FellowshipDismiss.</summary>
    public void OnFellowshipDismiss(in InboundContext context, in GameEventHeader header, in FellowshipMemberEvent message) => MemberLeft(FellowshipChange.Dismissed, message.Guid);

    /// <summary>GameEvent 0x01C9 FellowUpdateDone or 0x01CA FellowStatsDone: retail reads a word and does nothing visible (<c>DispatchUI_FellowUpdateDone</c> 11.6096 0x006A6E70, <c>..StatsDone</c> 0x006A6E40).</summary>
    public void OnFellowshipUpdateDone(in InboundContext context, in GameEventHeader header, uint eventType)
    {
        if (_fellowDoneLogged.Add(eventType))
        {
            _log.Info(SessionLog.Category, (eventType == GameEventTypes.FellowshipFellowUpdateDone ? "GameEvent 0x01C9 FellowUpdateDone" : "GameEvent 0x01CA FellowStatsDone") + ": decoded; retail does nothing visible with it (later ones are not logged)");
        }
    }

    /// <summary>GameEvent 0x0021 FriendsListUpdate (M5 6 w1 counted it; retail-gap S08 keeps the list).</summary>
    public void OnFriendsListUpdate(in InboundContext context, in GameEventHeader header, FriendsListUpdateEvent message)
    {
        _friendsListUpdates++;
        var friends = message.Friends.IsDefault ? [] : message.Friends;
        var list = new List<FriendRecord>(_state.Friends.Ordered);
        FriendsChange change;
        uint id = 0;
        switch (message.UpdateType)
        {
            case (uint)FriendsUpdateType.FullList:
                list.Clear();
                foreach (var f in friends)
                {
                    list.Add(Of(f));
                }

                change = FriendsChange.Full;
                break;
            case (uint)FriendsUpdateType.FriendAdded when friends.Length > 0:
            {
                var added = Of(friends[0]);
                id = added.Id;
                var at = list.FindIndex(f => f.Id == added.Id);
                if (at >= 0)
                {
                    _log.Warn(SessionLog.Category, "a friend added who is listed already: replaced in place (ACE refuses duplicates; retail's ServerSays_AddFriend would list a second row)", new LogField("friend", added.Id));
                    list[at] = added;
                }
                else
                {
                    list.Insert(0, added);
                }

                change = FriendsChange.Added;
                break;
            }

            case (uint)FriendsUpdateType.FriendRemoved or 3 when friends.Length > 0:
                id = friends[0].FriendId;
                list.RemoveAll(f => f.Id == id);
                change = FriendsChange.Removed;
                break;
            case (uint)FriendsUpdateType.FriendStatusChanged when friends.Length > 0:
            {
                var update = friends[0];
                id = update.FriendId;
                var at = list.FindIndex(f => f.Id == id);
                if (at < 0)
                {
                    _log.Info(SessionLog.Category, "a friend status change for a friend not listed: ignored", new LogField("friend", id));
                    return;
                }

                var old = list[at];
                list[at] = old with { Online = update.IsOnline != 0, Name = string.IsNullOrEmpty(update.Name) ? old.Name : update.Name };
                change = FriendsChange.Status;
                break;
            }

            default:
                if (!_friendsTypeLogged)
                {
                    _friendsTypeLogged = true;
                    _log.Warn(SessionLog.Category, "TODO(friends-update-type): a FriendsListUpdate of an update type retail's gmFriendsUI::RecvNotice_UpdateFriendsList (11.6096 0x0048E550) does not handle, or with no friend: ignored", new LogField("type", message.UpdateType), new LogField("friends", friends.Length));
                }

                return;
        }

        _state.Friends = new FriendsState(true, list);
        _state.FriendsRevision++;
        Changed();
        _log.Info(SessionLog.Category, "the friends list " + change.ToString().ToLowerInvariant(), new LogField("friend", id), new LogField("count", list.Count));
        Publish(new FriendsChanged(change, id));
    }

    /// <summary><see cref="SessionNotices.FriendsCleared"/>: <c>/friends remove -all</c> clears the list locally (<c>gmFriendsUI::RecvNotice_ChatCommand_RemoveAllFriends</c>, 11.6096 0x0048E300; ACE answers nothing).</summary>
    private void ApplyFriendsCleared()
    {
        _state.Friends = new FriendsState(true, []);
        _state.FriendsRevision++;
        Changed();
        _log.Info(SessionLog.Category, "the friends list was cleared (remove all)");
        Publish(new FriendsChanged(FriendsChange.Cleared, 0));
    }

    /// <summary>The world exit (<c>ClientFellowshipSystem::OnEndCharacterSession</c>, 11.6096 0x00569E40): the fellowship and the friends list are dropped silently (called from <c>LeaveWorld</c>).</summary>
    private void DropSocialForLeave()
    {
        if (_state.Fellowship is not null)
        {
            _state.Fellowship = null;
            _state.FellowshipRevision++;
            Changed();
            Publish(new FellowshipChanged(FellowshipChange.Dropped, 0));
        }

        if (_state.Friends.Known || _state.Friends.Count != 0)
        {
            _state.Friends = FriendsState.Unknown;
            _state.FriendsRevision++;
            Changed();
            Publish(new FriendsChanged(FriendsChange.Dropped, 0));
        }
    }

    private void MemberLeft(FellowshipChange change, uint guid)
    {
        var name = change == FellowshipChange.Quit ? "FellowshipQuit (0x00A3)" : "FellowshipDismiss (0x00A4)";
        if (_state.Fellowship is not { } before)
        {
            _log.Info(SessionLog.Category, "a " + name + " with no fellowship: ignored (retail dereferences none; ACE sends it only to members)", new LogField("fellow", guid));
            return;
        }

        var memberName = before.Find(guid)?.Name ?? string.Empty;
        var self = guid == _state.Self.Guid;
        var wasFellow = self || before.IsFellow(guid);
        if (wasFellow)
        {
            _state.Fellowship = self ? null : before.Without(guid);
            _state.FellowshipRevision++;
            Changed();
            _log.Info(SessionLog.Category, self ? "the player left the fellowship" : "a fellow left the fellowship", new LogField("event", name), new LogField("fellow", guid), new LogField("name", memberName));
        }
        else
        {
            // Fellowship::RemoveFellow (11.6096 0x005BA7C0) finds no such key and changes nothing; the notice still goes out (Handle_Fellowship__Quit 0x0056AC30, _Dismiss 0x0056ACB0).
            _log.Info(SessionLog.Category, "a " + name + " naming no member: the fellowship is unchanged", new LogField("fellow", guid));
        }

        Publish(new FellowshipChanged(change, guid, MemberName: memberName, LeaderName: before.LeaderEntry?.Name ?? string.Empty, FellowshipName: before.Name, PlayerLed: before.Leader == _state.Self.Guid, WasFellow: wasFellow));
    }

    private static FellowEntry Of(uint guid, in FellowDesc f) =>
        new(guid, f.Name, f.Level, f.MaxHealth, f.MaxStamina, f.MaxMana, f.CurHealth, f.CurStamina, f.CurMana, f.ShareLoot);

    private static FriendRecord Of(in FriendEntry f) => new(f.FriendId, f.IsOnline != 0, f.AppearOffline, f.Name);
}
