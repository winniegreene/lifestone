// Re-expresses ACEmulator/ACE@95ef426d Source/ACE.Server/WorldObjects/Player_Fellowship.cs (FellowshipCreate, FellowshipQuit, FellowshipDismissPlayer, FellowshipRecruit, FellowshipNewLeader,
// FellowshipSetOpen, HandleFellowshipUpdateRequest), Entity/Fellowship.cs (the constructor, AddConfirmedMember, QuitFellowship, RemoveFellowshipMember, AssignNewLeader, UpdateOpenness,
// CalculateXPSharing) and WorldObjects/Player_Character.cs (HandleActionAddFriend, HandleActionRemoveFriend, HandleActionRemoveAllFriends) (AGPL-3.0)
// [with changes: the stand-in has one player and no other players online, so recruiting finds no one and an invitation comes from a placeholder fellow outside the world; its friends are the
// names its one registry finds (FindPlayerByName), online only for the placeholder fellow].
using System.Collections.Immutable;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Session;
using Lifestone.Net.Types;

namespace Lifestone.Client.Session.StandIn;

// Retail-gap S08: what ACE answers to the social page's fellowship and friends actions (docs/retail-ui.md sections 23.18.2 and 23.18.3).
internal sealed partial class StandInWorld
{
    /// <summary>The placeholder fellow's guid (outside the world's objects: it is never drawn), the leader of a fellowship the stand-in invites the player into.</summary>
    internal const uint PlaceholderFellowGuid = 0x50000F01;

    /// <summary>ACE's fellowship confirmation type (<c>ConfirmationType.Fellowship</c>).</summary>
    internal const uint FellowshipQuestionType = 4;

    /// <summary>The fellows table's bucket count ACE writes (<c>GameEventFellowshipFullUpdate</c>'s <c>HashComparer(16)</c>).</summary>
    private const ushort FellowsBuckets = 16;

    /// <summary>The loot word ACE writes for a fellow in a FullUpdate (<c>WriteFellow</c>: 0x10).</summary>
    private const uint FullUpdateShareLoot = 0x10;

    private const uint WeenieErrorFellowshipNotLeader = 0x041D;
    private const uint WeenieErrorFellowshipNowOpen = 0x050B;
    private const uint WeenieErrorFellowshipNowClosed = 0x050C;
    private const uint WeenieErrorFellowshipLeaderChanged = 0x050D;
    private const uint WeenieErrorYouHavePassedFellowshipLeadership = 0x050E;
    private const string NoLootLine = "You no longer have permission to loot anyone else's kills.";

    private StandInFellowship? _fellowship;
    private bool _fellowshipPanelOpen;
    private string _inviter = string.Empty;
    private bool _fellowInvited;

    /// <summary>The placeholder fellow's name: the inviter's, or "Stand-in Fellow" when the invitation named none.</summary>
    private string FellowName => _inviter.Length == 0 ? "Stand-in Fellow" : _inviter;

    /// <summary>The social sends the stand-in took, by GameAction type (tests and the play checks read it).</summary>
    internal Dictionary<uint, int> SocialSends { get; } = [];

    /// <summary>The social sends' GameAction types in the order the stand-in took them.</summary>
    internal List<uint> SocialSendOrder { get; } = [];

    /// <summary>The panel flag of the last FellowshipUpdateRequest (ACE's <c>Player.FellowshipPanelOpen</c>; false before one).</summary>
    internal bool FellowshipPanelOpen => _fellowshipPanelOpen;

    /// <summary>The members of the stand-in's last FullUpdate (0 before one).</summary>
    internal int LastFullUpdateMembers { get; private set; }

    /// <summary>
    /// A FellowshipCreate (0x00A2): ACE's <c>Player.FellowshipCreate</c> makes a fellowship led by the player (the <c>Fellowship</c> constructor: ShareXP as sent, ShareLoot from the player's option word,
    /// even split false, closed, unlocked) and sends the FullUpdate, then 0x01C9.
    /// </summary>
    internal OutboundTicket FellowshipCreate(string name, bool shareXp)
    {
        Note(GameActionTypes.FellowshipCreate);
        if (_fellowship is null)
        {
            var self = _reducer.State.Self;
            var loot = PlayerOptionTable.ById(FellowshipRules.FellowshipShareLoot);
            var shareLoot = loot is { } l && ((l.Word == 1 ? self.Qualities.CharacterOptions1 : self.Qualities.CharacterOptions2) & l.Mask) != 0;
            _fellowship = new StandInFellowship(name, self.Guid, shareXp, shareLoot, EvenSplit: false, Open: false, [self.Guid]);
            Later(sink =>
            {
                FullUpdate(sink);
                AnswerLog.Add("01C9");
                sink.OnFellowshipUpdateDone(Context(sink), Header(GameEventTypes.FellowshipFellowUpdateDone), GameEventTypes.FellowshipFellowUpdateDone);
            });
        }

        return Ticket();
    }

    /// <summary>
    /// A FellowshipQuit (0x00A3): ACE's <c>Fellowship.QuitFellowship</c>: the leader's disband sends Disband (and the loot line when loot was shared); a member's quit sends the player's own Quit and the loot
    /// line; a non-leader's disband is ignored.
    /// </summary>
    internal OutboundTicket FellowshipQuit(bool disband)
    {
        Note(GameActionTypes.FellowshipQuit);
        if (_fellowship is not { } f)
        {
            return Ticket();
        }

        var self = _reducer.State.Self.Guid;
        if (f.Leader == self && disband)
        {
            _fellowship = null;
            Later(sink =>
            {
                AnswerLog.Add("02BF");
                sink.OnFellowshipDisband(Context(sink), Header(GameEventTypes.FellowshipDisband));
                if (f.ShareLoot)
                {
                    Line(sink, NoLootLine);
                }
            });
        }
        else if (!disband)
        {
            _fellowship = f.Leader == self && f.Members.Length > 1 ? f with { Leader = f.Members.First(m => m != self), Members = [.. f.Members.Where(m => m != self)] } : null;
            Later(sink =>
            {
                AnswerLog.Add("00A3");
                sink.OnFellowshipQuit(Context(sink), Header(GameEventTypes.FellowshipQuit), new FellowshipMemberEvent(self));
                Line(sink, NoLootLine);
            });
        }

        return Ticket();
    }

    /// <summary>
    /// A FellowshipDismiss (0x00A4): ACE's <c>Player.FellowshipDismissPlayer</c>: not the leader: WeenieError 0x041D; the player herself: ACE's chat line; the placeholder fellow: Dismiss, the fellowship line
    /// and a FullUpdate (<c>RemoveFellowshipMember</c>).
    /// </summary>
    internal OutboundTicket FellowshipDismiss(uint guid)
    {
        Note(GameActionTypes.FellowshipDismiss);
        if (_fellowship is not { } f)
        {
            return Ticket();
        }

        var self = _reducer.State.Self.Guid;
        if (f.Leader != self)
        {
            Later(sink => FellowError(sink, WeenieErrorFellowshipNotLeader));
        }
        else if (guid == self)
        {
            Later(sink => Line(sink, "You can't dismiss yourself from the fellowship"));
        }
        else if (f.Members.Contains(guid))
        {
            _fellowship = f with { Members = [.. f.Members.Where(m => m != guid)] };
            var name = _inviter;
            Later(sink =>
            {
                AnswerLog.Add("00A4");
                sink.OnFellowshipDismiss(Context(sink), Header(GameEventTypes.FellowshipDismiss), new FellowshipMemberEvent(guid));
                sink.OnServerMessage(Context(sink), new ServerMessageMsg($"{name} dismissed from fellowship", 0x13));
                FullUpdate(sink);
            });
        }

        return Ticket();
    }

    /// <summary>A FellowshipRecruit (0x00A5): ACE finds only online players (<c>PlayerManager.GetOnlinePlayer</c>); the stand-in has none but the player, so nothing is answered.</summary>
    internal OutboundTicket FellowshipRecruit(uint guid)
    {
        Note(GameActionTypes.FellowshipRecruit);
        return Ticket();
    }

    /// <summary>A FellowshipUpdateRequest (0x00A6): ACE keeps the panel flag and, when it is on in a fellowship, sends the FullUpdate (<c>HandleFellowshipUpdateRequest</c>).</summary>
    internal OutboundTicket FellowshipUpdateRequest(bool panelOpen)
    {
        Note(GameActionTypes.FellowshipUpdateRequest);
        _fellowshipPanelOpen = panelOpen;
        if (panelOpen && _fellowship is not null)
        {
            Later(FullUpdate);
        }

        return Ticket();
    }

    /// <summary>
    /// A FellowshipAssignNewLeader (0x0290): ACE's <c>Fellowship.AssignNewLeader</c> for a member: 0x050E (<c>YouHavePassedFellowshipLeadershipTo_</c>) with the new leader's name to the old leader, then
    /// 0x050D (<c>_IsNowLeaderOfFellowship</c>) with it to every member and a FullUpdate. The player herself or a non-leader: nothing.
    /// </summary>
    internal OutboundTicket FellowshipAssignNewLeader(uint guid)
    {
        Note(GameActionTypes.FellowshipAssignNewLeader);
        var self = _reducer.State.Self.Guid;
        if (_fellowship is { } f && f.Leader == self && guid != self && f.Members.Contains(guid))
        {
            _fellowship = f with { Leader = guid };
            var name = _inviter;
            Later(sink =>
            {
                FellowError(sink, WeenieErrorYouHavePassedFellowshipLeadership, name);
                FellowError(sink, WeenieErrorFellowshipLeaderChanged, name);
                FullUpdate(sink);
            });
        }

        return Ticket();
    }

    /// <summary>A FellowshipChangeOpenness (0x0291): not the leader: 0x041D; else the openness set, 0x050B (open) or 0x050C (closed) with the fellowship's name, and a FullUpdate (<c>UpdateOpenness</c>).</summary>
    internal OutboundTicket FellowshipChangeOpenness(bool open)
    {
        Note(GameActionTypes.FellowshipChangeOpenness);
        if (_fellowship is not { } f)
        {
            return Ticket();
        }

        if (f.Leader != _reducer.State.Self.Guid)
        {
            Later(sink => FellowError(sink, WeenieErrorFellowshipNotLeader));
            return Ticket();
        }

        _fellowship = f with { Open = open };
        Later(sink =>
        {
            FellowError(sink, open ? WeenieErrorFellowshipNowOpen : WeenieErrorFellowshipNowClosed, f.Name);
            FullUpdate(sink);
        });
        return Ticket();
    }

    /// <summary>
    /// The stand-in's fellowship invitation (<see cref="StandInServer.AskFellowshipInvite"/>): ACE's <c>Fellowship.AddFellowshipMember</c> asks the player a question of type 4 whose text is the inviter's name
    /// (<c>ConfirmationManager.EnqueueSend(..., inviter.Name)</c>). Returns the context (0 when a question of the type is open).
    /// </summary>
    internal uint AskFellowshipInvite(string inviter)
    {
        _inviter = inviter;
        _fellowInvited = true;
        return AskQuestion(FellowshipQuestionType, inviter);
    }

    /// <summary>
    /// The answer to the invitation (from <see cref="AnswerQuestion"/>): Yes makes a two-member fellowship led by the placeholder fellow (<c>AddConfirmedMember</c>: closed, ShareXP on, and even split true:
    /// <c>CalculateXPSharing</c> finds no level difference), then the FullUpdate (<c>UpdateAllMembers</c>); No sends nothing to the player.
    /// </summary>
    private void AnswerFellowshipInvite(bool accepted)
    {
        if (!accepted || _fellowship is not null)
        {
            return;
        }

        var self = _reducer.State.Self.Guid;
        _fellowship = new StandInFellowship(_inviter.Length == 0 ? FellowName : _inviter + "'s Fellowship", PlaceholderFellowGuid, ShareXp: true, ShareLoot: false, EvenSplit: true, Open: false, [PlaceholderFellowGuid, self]);
        Later(FullUpdate);
    }

    /// <summary>
    /// An AddFriend (0x0018): ACE's <c>GameActionAddFriend</c> trims the name and <c>HandleActionAddFriend</c> (<c>Player_Character.cs</c> 141-171) answers the player's own name, a name the registry does
    /// not find (<see cref="FindPlayerByName"/>, ACE's <c>PlayerManager.FindByName</c>), or a friend listed already with its chat line; else the friend is kept (on the responder, across visits),
    /// FriendsListUpdate type 1 with the online bit ACE reads from <c>PlayerManager.FindByGuid</c> (<c>GameEventFriendsListUpdate.WriteEventBody</c>: the registry's) and "&lt;name&gt; has been added to
    /// your friends list.". The kept entry is offline: a later visit's full list comes before any invitation, so no other character of the stand-in is online then.
    /// </summary>
    internal OutboundTicket AddFriend(string name)
    {
        Note(GameActionTypes.AddFriend);
        var trimmed = name.Trim();
        var self = _reducer.State.Self;
        var friends = KeptFriends;
        if (string.Equals(trimmed, self.Name, StringComparison.OrdinalIgnoreCase))
        {
            Later(sink => Line(sink, "Sorry, but you can't be friends with yourself."));
            return Ticket();
        }

        if (FindPlayerByName(trimmed) is not { } character)
        {
            Later(sink => Line(sink, "That character does not exist"));
            return Ticket();
        }

        if (friends.Exists(f => f.FriendId == character.Guid))
        {
            Later(sink => Line(sink, "That character is already in your friends list"));
            return Ticket();
        }

        var entry = new FriendEntry(character.Guid, 0, 0, character.Name, [], []);
        friends.Add(entry);
        Later(sink =>
        {
            AnswerLog.Add("0021");
            sink.OnFriendsListUpdate(Context(sink), Header(GameEventTypes.FriendsListUpdate), new FriendsListUpdateEvent([entry with { IsOnline = character.Online ? 1u : 0u }], (uint)FriendsUpdateType.FriendAdded));
            Line(sink, $"{character.Name} has been added to your friends list.");
        });
        return Ticket();
    }

    /// <summary>A RemoveFriend (0x0017): ACE's <c>HandleActionRemoveFriend</c>: not listed: its chat line; else FriendsListUpdate type 2 and "&lt;name&gt; has been removed from your friends list.".</summary>
    internal OutboundTicket RemoveFriend(uint id)
    {
        Note(GameActionTypes.RemoveFriend);
        var friends = KeptFriends;
        var at = friends.FindIndex(f => f.FriendId == id);
        if (at < 0)
        {
            Later(sink => Line(sink, "That character is not in your friends list!"));
            return Ticket();
        }

        var entry = friends[at];
        friends.RemoveAt(at);
        Later(sink =>
        {
            AnswerLog.Add("0021");
            sink.OnFriendsListUpdate(Context(sink), Header(GameEventTypes.FriendsListUpdate), new FriendsListUpdateEvent([entry], (uint)FriendsUpdateType.FriendRemoved));
            Line(sink, $"{entry.Name} has been removed from your friends list.");
        });
        return Ticket();
    }

    /// <summary>A RemoveAllFriends (0x0025): ACE's <c>HandleActionRemoveAllFriends</c> clears the list and answers nothing (its line is commented out).</summary>
    internal OutboundTicket RemoveAllFriends()
    {
        Note(GameActionTypes.RemoveAllFriends);
        KeptFriends.Clear();
        return Ticket();
    }

    /// <summary>The friends list the stand-in keeps (on the responder, so it outlives the visit as ACE's database does).</summary>
    internal List<FriendEntry> KeptFriends => _reducer.LocalResponder?.KeptFriends ?? _ownFriends;

    /// <summary>The friends list ACE sends at the world entry (<c>Player_Networking.SendSelf</c>), when the stand-in holds friends; null with none (the earlier checks' event counts stand).</summary>
    internal FriendsListUpdateEvent? LoginFriendsList => KeptFriends.Count == 0 ? null : new FriendsListUpdateEvent([.. KeptFriends], (uint)FriendsUpdateType.FullList);

    private readonly List<FriendEntry> _ownFriends = [];

    private void Note(uint type)
    {
        SocialSends[type] = SocialSends.TryGetValue(type, out var n) ? n + 1 : 1;
        SocialSendOrder.Add(type);
    }

    private void FullUpdate(IAcSessionSink sink)
    {
        if (_fellowship is not { } f)
        {
            return;
        }

        var fellows = ImmutableArray.CreateBuilder<(uint, FellowDesc)>(f.Members.Length);
        foreach (var guid in f.Members)
        {
            fellows.Add((guid, FellowOf(guid)));
        }

        LastFullUpdateMembers = f.Members.Length;
        AnswerLog.Add("02BE");
        var message = new FellowshipFullUpdateMsg(FellowsBuckets, fellows.MoveToImmutable(), f.Name, f.Leader, f.ShareXp ? 1u : 0u, f.EvenSplit ? 1u : 0u, f.Open ? 1u : 0u, 0, [], true, []);
        sink.OnFellowshipFullUpdate(Context(sink), Header(GameEventTypes.FellowshipFullUpdate), message);
    }

    // The player's Fellow from the read model (ACE WriteFellow: two zero words, the level, the three maxima and currents, 0x10, the name); the placeholder fellow mirrors the player (derived, a placeholder).
    private FellowDesc FellowOf(uint guid)
    {
        var self = _reducer.State.Self;
        var q = self.Qualities;
        uint Max(uint id) => q.TryGetVitalLevels(id, out _, out var max) ? max : 0;
        uint Cur(uint id) => q.TryGetVitalLevels(id, out var cur, out _) ? cur : 0;
        var name = guid == self.Guid ? self.Name ?? "You" : FellowName;
        return new FellowDesc(0, 0, (uint)Math.Max(1, q.Level), Max(1), Max(3), Max(5), Cur(1), Cur(3), Cur(5), FullUpdateShareLoot, name);
    }

    private void FellowError(IAcSessionSink sink, uint code, string? text = null)
    {
        AnswerLog.Add(text is null ? "028A" : "028B");
        sink.OnWeenieError(Context(sink), Header(text is null ? 0x028Au : 0x028Bu), new WeenieErrorEvent(code, text));
    }

    /// <summary>The stand-in's fellowship as ACE keeps it.</summary>
    private sealed record StandInFellowship(string Name, uint Leader, bool ShareXp, bool ShareLoot, bool EvenSplit, bool Open, ImmutableArray<uint> Members);
}
