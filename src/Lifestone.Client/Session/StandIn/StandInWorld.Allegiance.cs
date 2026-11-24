// Re-expresses ACEmulator/ACE@95ef426d Source/ACE.Server/Network/GameAction/Actions/GameActionAllegianceUpdateRequest.cs, WorldObjects/Player_Allegiance.cs (SwearAllegiance, BreakAllegiance,
// IsPledgable, HandleActionAllegianceInfoRequest), Entity/AllegianceNode.cs (CalculateRank) and Network/Structure/Allegiance{Profile,Hierarchy,Data}.cs (the record order) (AGPL-3.0) [with changes: a scripted
// allegiance instead of ACE's database; the patron accepts at once (the stand-in has no second client to ask); no Kneel motion, no officers, no allegiance house, no experience passed up].
using System.Collections.Immutable;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.State;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Session;
using Lifestone.Net.Types;

namespace Lifestone.Client.Session.StandIn;

/// <summary>
/// One scripted member of the stand-in's allegiance (retail-gap S07). Names are Lifestone-authored placeholders, never a real character's.
/// </summary>
/// <param name="Guid">The member's guid (a stand-in id).</param>
/// <param name="Name">The member's name (a placeholder).</param>
/// <param name="Rank">The member's allegiance rank (1 to 10).</param>
/// <param name="Level">The member's level.</param>
/// <param name="Heritage">The member's heritage (1 Aluvian ...).</param>
/// <param name="Gender">The member's gender (1 male, 2 female).</param>
/// <param name="LoggedIn">True when the member is online.</param>
/// <param name="CpTithed">The member's experience passed up.</param>
public sealed record StandInAllegianceMember(uint Guid, string Name, int Rank = 1, uint Level = 1, byte Heritage = 1, byte Gender = 2, bool LoggedIn = true, uint CpTithed = 0);

/// <summary>
/// The stand-in's scripted allegiance (retail-gap S07; <see cref="StandInVisit.Allegiance"/>, <see cref="StandInServer.SetAllegiance"/>): the monarch (null when the player is the monarch), the player's
/// patron (null when the patron is the monarch, or when the player is the monarch), the player's vassals in the wire's order, the player's rank and pass-up.
/// </summary>
/// <param name="Name">The allegiance's name (ACE falls back to the monarch's name).</param>
/// <param name="Monarch">The monarch, or null when the player is the monarch.</param>
/// <param name="Patron">The player's patron when it is not the monarch, else null.</param>
/// <param name="Vassals">The player's vassals.</param>
/// <param name="PlayerPassUp">The player's experience passed up (<c>AllegianceXPGenerated</c>).</param>
/// <param name="Between">Members between the monarch and the patron that the tree does not carry (ACE flattens them): counted in the members only.</param>
public sealed record StandInAllegiance(
    string Name,
    StandInAllegianceMember? Monarch,
    StandInAllegianceMember? Patron,
    ImmutableArray<StandInAllegianceMember> Vassals,
    uint PlayerPassUp = 0,
    int Between = 0)
{
    /// <summary>The player's rank, as ACE's <c>AllegianceNode.CalculateRank</c> computes it from the vassals.</summary>
    public int PlayerRank => StandInWorld.CalculateRank(Vassals.IsDefault ? [] : Vassals.Select(v => v.Rank));
}

internal sealed partial class StandInWorld
{
    /// <summary>The stand-in allegiance's chat room id (a placeholder: ACE's is the allegiance biota's id, which the stand-in has none of).</summary>
    internal const uint StandInAllegianceRoom = 0x7E000001;

    /// <summary>ACE's vassal cap (<c>Player_Allegiance.cs</c> <c>IsPledgable</c> 356-361: <c>TotalVassals &gt;= 11</c>).</summary>
    internal const int MaxVassals = 11;

    /// <summary>The allegiance confirmation type (ACE <c>ConfirmationType.SwearAllegiance</c> = 1).</summary>
    internal const uint SwearAllegianceType = 1;

    private StandInAllegiance? _allegiance;
    private bool _allegianceRead;
    private byte _allegianceIntSequence;
    private readonly Dictionary<uint, string> _swearRequests = [];

    /// <summary>The allegiance actions the stand-in took: the type (0x001D, 0x001E, 0x001F) and its word.</summary>
    internal List<(uint Type, uint Word)> AllegianceSends { get; } = [];

    /// <summary>The stand-in's allegiance now (the visit's, or the last <see cref="SetAllegiance"/>).</summary>
    internal StandInAllegiance? Allegiance
    {
        get
        {
            if (!_allegianceRead)
            {
                _allegianceRead = true;
                _allegiance = _visit.Allegiance;
            }

            return _allegiance;
        }
    }

    /// <summary>Replaces the scripted allegiance (null: none); it takes effect at the next request or change.</summary>
    internal void SetAllegiance(StandInAllegiance? allegiance)
    {
        _allegianceRead = true;
        _allegiance = allegiance;
    }

    /// <summary>ACE's <c>AllegianceNode.CalculateRank</c>: one higher than the lower of the two highest vassals' ranks, or the highest, whichever is greater; at most 10.</summary>
    internal static int CalculateRank(IEnumerable<int> vassalRanks)
    {
        var sorted = vassalRanks.OrderByDescending(r => r).ToArray();
        var r1 = sorted.Length > 0 ? sorted[0] : 0;
        var r2 = sorted.Length > 1 ? sorted[1] : 0;
        return Math.Min(10, Math.Max(Math.Min(r1, r2) + 1, Math.Max(r1, r2)));
    }

    /// <summary>An AllegianceUpdateRequest (0x001F): ACE ignores the word and answers 0x0020 then 0x01C8 (<c>GameActionAllegianceUpdateRequest.cs</c>).</summary>
    internal OutboundTicket RequestAllegianceUpdate(bool on)
    {
        AllegianceSends.Add((0x001F, on ? 1u : 0u));
        Later(SendAllegianceUpdate);
        return Ticket();
    }

    /// <summary>
    /// A SwearAllegiance (0x001D), ACE's <c>HandleActionSwearAllegiance</c> and <c>IsPledgable</c>: a target that is not a placed stand-in player gets nothing (ACE: no online player, a silent return);
    /// with a patron already, "You've already sworn allegiance." and WeenieError 0x040B; the player itself, "You cannot swear allegiance to yourself."; a scripted patron with an open question, "&lt;name&gt; is busy.";
    /// else (placeholder, <c>TODO(standin-allegiance-patron-confirm)</c>: no second client to ask) the patron accepts at once: "&lt;name&gt; has accepted your oath of Allegiance!", the target becomes patron and monarch,
    /// the player's Monarch instance id (0x02DA 26) and AllegianceRank (0x02CD 30), then 0x0020 and 0x01C8. ACE's Kneel motion is not played.
    /// </summary>
    internal OutboundTicket SwearAllegiance(uint target)
    {
        AllegianceSends.Add((0x001D, target));
        var self = _reducer.State.Self.Guid;
        if (target == self)
        {
            Later(sink => Broadcast(sink, "You cannot swear allegiance to yourself."));
            return Ticket();
        }

        if (!TryGetStandInPlayer(target, out var placed))
        {
            return Ticket();
        }

        var current = Allegiance;
        if (current is not null && current.Monarch is not null)
        {
            Later(sink =>
            {
                Broadcast(sink, "You've already sworn allegiance.");
                sink.OnWeenieError(Context(sink), new GameEventHeader(self, 0, 0x028A), new WeenieErrorEvent(0x040B, null));
            });
            return Ticket();
        }

        var vassals = current?.Vassals ?? [];
        var playerRank = CalculateRank(vassals.Select(v => v.Rank));
        var patron = new StandInAllegianceMember(target, placed.Name, CalculateRank([playerRank]), 1, 1, 1, true, 0);
        var name = current?.Name is { Length: > 0 } kept && current.Monarch is not null ? kept : placed.Name;
        _allegiance = new StandInAllegiance(name, patron, null, vassals, 0);
        _allegianceRead = true;
        PlaceholderLoud("standin-allegiance-patron-confirm", "the stand-in's patron accepts a swear at once; ACE asks the patron a type-1 question and waits up to 30 s (ConfirmationManager.EnqueueSend)");
        Later(sink =>
        {
            Broadcast(sink, placed.Name + " has accepted your oath of Allegiance!");
            Instance(sink, self, GameStateReducer.MonarchInstanceProperty, target);
            RankUpdate(sink, playerRank);
            SendAllegianceUpdate(sink);
        });
        return Ticket();
    }

    /// <summary>
    /// A BreakAllegiance (0x001E), ACE's <c>BreakAllegiance</c> and <c>IsBreakable</c>: with the patron, "You have broken your Allegiance to &lt;name&gt;!", the patron and the monarch cleared (Monarch 26 -&gt; 0) and an
    /// update; with a vassal, the same line, the vassal removed and an update; anything else, nothing.
    /// </summary>
    internal OutboundTicket BreakAllegiance(uint target)
    {
        AllegianceSends.Add((0x001E, target));
        var current = Allegiance;
        if (current is null)
        {
            return Ticket();
        }

        var self = _reducer.State.Self.Guid;
        var patron = current.Patron ?? current.Monarch;
        if (patron is not null && patron.Guid == target)
        {
            var vassals = current.Vassals;
            _allegiance = vassals.IsDefaultOrEmpty ? null : new StandInAllegiance(_reducer.State.Self.Name ?? string.Empty, null, null, vassals, current.PlayerPassUp);
            Later(sink =>
            {
                Broadcast(sink, "You have broken your Allegiance to " + patron.Name + "!");
                Instance(sink, self, GameStateReducer.MonarchInstanceProperty, _allegiance is null ? 0 : self);
                RankUpdate(sink, _allegiance?.PlayerRank ?? 0);
                SendAllegianceUpdate(sink);
            });
            return Ticket();
        }

        if (!current.Vassals.IsDefaultOrEmpty && current.Vassals.FirstOrDefault(v => v.Guid == target) is { } vassal)
        {
            var rest = current.Vassals.Remove(vassal);
            _allegiance = rest.IsEmpty && current.Monarch is null ? null : current with { Vassals = rest };
            Later(sink =>
            {
                Broadcast(sink, "You have broken your Allegiance to " + vassal.Name + "!");
                RankUpdate(sink, _allegiance?.PlayerRank ?? 0);
                SendAllegianceUpdate(sink);
            });
        }

        return Ticket();
    }

    /// <summary>A swear request to the player (ACE's patron side of <c>SwearAllegiance</c>, 89-94): a type-1 question whose text is the would-be vassal's bare name. The context, or 0 when one is open.</summary>
    internal uint AskSwearRequest(string name)
    {
        var context = AskQuestion(SwearAllegianceType, name);
        if (context != 0)
        {
            _swearRequests[context] = name;
        }

        return context;
    }

    /// <summary>
    /// The player answered a type-1 question (from <see cref="AnswerQuestion"/>): on Yes the requester joins as a vassal (rank 1, online, a stand-in guid), "&lt;name&gt; has sworn Allegiance to you." and an
    /// update; on No nothing reaches the player (ACE's "declined" line goes to the vassal, who has no client here).
    /// </summary>
    private void OnSwearAnswered(uint context, bool accepted)
    {
        if (!_swearRequests.Remove(context, out var name) || !accepted)
        {
            return;
        }

        var current = Allegiance;
        var guid = StandInVassalGuidBase + (uint)(current?.Vassals.Length ?? 0) + context;
        var vassal = new StandInAllegianceMember(guid, name, 1, 1, 1, 2, true, 0);
        _allegiance = current is null
            ? new StandInAllegiance(_reducer.State.Self.Name ?? string.Empty, null, null, [vassal])
            : current with { Vassals = (current.Vassals.IsDefault ? [] : current.Vassals).Add(vassal) };
        _allegianceRead = true;
        Later(sink =>
        {
            Broadcast(sink, name + " has sworn Allegiance to you.");
            RankUpdate(sink, _allegiance.PlayerRank);
            SendAllegianceUpdate(sink);
        });
    }

    /// <summary>A login notice now (GameEvent 0x027A), as ACE's <c>HandleAllegianceOnLogin</c> sends one to members whose ShowAllegianceLogons is on.</summary>
    internal void SendAllegianceLogin(uint member, bool online)
    {
        if (Allegiance is { } current)
        {
            _allegiance = current with
            {
                Monarch = current.Monarch?.Guid == member ? current.Monarch with { LoggedIn = online } : current.Monarch,
                Patron = current.Patron?.Guid == member ? current.Patron with { LoggedIn = online } : current.Patron,
                Vassals = current.Vassals.IsDefault ? [] : current.Vassals.Select(v => v.Guid == member ? v with { LoggedIn = online } : v).ToImmutableArray(),
            };
        }

        Later(sink =>
        {
            AnswerLog.Add("027A");
            sink.OnAllegianceLoginNotification(Context(sink), Header(0x027A), new AllegianceLoginNotificationEvent(member, online));
        });
    }

    /// <summary>
    /// An AllegianceInfoRequest (0x027B, the chat command's send, answered from <see cref="CommandAction"/>), ACE's <c>HandleActionAllegianceInfoRequest</c> (914-947): not in an allegiance, WeenieError 0x0414; below Seneschal (the
    /// stand-in's player passes only as monarch), 0x0535; an unknown name, "&lt;name&gt; not found"; a name outside the allegiance, "&lt;name&gt; not found in this allegiance"; else the 0x027C built from the
    /// target's node.
    /// </summary>
    internal void AnswerAllegianceInfo(IAcSessionSink sink, string name)
    {
        var self = _reducer.State.Self.Guid;
        var current = Allegiance;
        if (current is null)
        {
            sink.OnWeenieError(Context(sink), new GameEventHeader(self, 0, 0x028A), new WeenieErrorEvent(0x0414, null));
            return;
        }

        if (current.Monarch is not null)
        {
            sink.OnWeenieError(Context(sink), new GameEventHeader(self, 0, 0x028A), new WeenieErrorEvent(0x0535, null));
            return;
        }

        uint target = 0;
        foreach (var member in Members(current))
        {
            if (string.Equals(member.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                target = member.Guid;
                break;
            }
        }

        var placedPlayer = _placed.Values.Concat(_visit.Objects).Any(p => (p.DescriptionFlags & PlayerDescriptionBit) != 0 && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        if (target == 0)
        {
            Broadcast(sink, placedPlayer ? name + " not found in this allegiance" : name + " not found");
            return;
        }

        AnswerLog.Add("027C");
        sink.OnAllegianceInfoResponse(Context(sink), Header(0x027C), new AllegianceInfoResponseMsg(target, BuildProfile(current, target)));
    }

    private const uint PlayerDescriptionBit = 0x8;

    // A stand-in "player": an object placed or in the visit whose description flags carry the player bit (0x8, RadarRules.PlayerBit).
    private bool TryGetStandInPlayer(uint guid, out StandInObject player)
    {
        if (_placed.TryGetValue(guid, out player) || (player = _visit.Objects.FirstOrDefault(o => o.Guid == guid)).Guid == guid)
        {
            return guid != 0 && (player.DescriptionFlags & PlayerDescriptionBit) != 0;
        }

        return false;
    }
    private const uint StandInVassalGuidBase = 0x7E100000;

    private void SendAllegianceUpdate(IAcSessionSink sink)
    {
        var self = _reducer.State.Self.Guid;
        var current = Allegiance;
        AnswerLog.Add("0020");
        sink.OnAllegianceUpdate(Context(sink), Header(0x0020), new AllegianceUpdateMsg((uint)(current?.PlayerRank ?? 0), current is null ? NoAllegianceProfile() : BuildProfile(current, self)));
        AnswerLog.Add("01C8");
        sink.OnAllegianceUpdateDone(Context(sink), Header(0x01C8), new AllegianceUpdateDoneEvent(0));
    }

    private void Broadcast(IAcSessionSink sink, string text) => sink.OnServerMessage(Context(sink), new ServerMessageMsg(text, BroadcastChat));

    private void RankUpdate(IAcSessionSink sink, int rank)
    {
        AnswerLog.Add("02CD");
        sink.OnPrivateUpdate(Context(sink), new PrivateUpdateMsg(PrivateUpdateKind.PropertyInt, ++_allegianceIntSequence, AllegianceRankProperty, rank, default, default, default));
    }

    /// <summary>PropertyInt AllegianceRank (ACE <c>PropertyInt.AllegianceRank</c> = 30).</summary>
    internal const uint AllegianceRankProperty = 30;

    // The members the stand-in knows: (guid, name), monarch first.
    private IEnumerable<(uint Guid, string Name)> Members(StandInAllegiance a)
    {
        if (a.Monarch is { } m)
        {
            yield return (m.Guid, m.Name);
        }

        if (a.Patron is { } p)
        {
            yield return (p.Guid, p.Name);
        }

        yield return (_reducer.State.Self.Guid, _reducer.State.Self.Name ?? string.Empty);
        foreach (var v in a.Vassals.IsDefault ? [] : a.Vassals)
        {
            yield return (v.Guid, v.Name);
        }
    }

    // ACE's AllegianceProfile for the member `target` (the player, or an info request's target), AllegianceHierarchyExtensions.Write's record order: the monarch; the target's patron under the monarch when that
    // patron is not the monarch; the target under its patron; the target's vassals under it. The counts are AllegianceProfileExtensions.Write's: the monarch's followers + 1, and the target's followers.
    private AllegianceProfileMsg BuildProfile(StandInAllegiance a, uint target)
    {
        var self = _reducer.State.Self.Guid;
        var vassals = a.Vassals.IsDefault ? [] : a.Vassals;
        var player = new StandInAllegianceMember(self, _reducer.State.Self.Name ?? string.Empty, a.PlayerRank, PlayerInt(PlayerQualities.LevelProperty, 1, "level"),
            (byte)PlayerInt(SelfEquipJudge.HeritageGroupInt, 1, "heritage"), (byte)PlayerInt(GenderProperty, 2, "gender"), true, a.PlayerPassUp);
        var monarch = a.Monarch ?? player;
        var total = (uint)(1 + (a.Patron is null ? 0 : 1) + (a.Monarch is null ? 0 : 1) + a.Between + vassals.Length);

        // The stand-in's chain: the monarch, the members between it and the patron (counted, not carried), the patron, the player, the player's vassals.
        StandInAllegianceMember? Member(uint guid) =>
            guid == self ? player : guid == monarch.Guid ? monarch : guid == a.Patron?.Guid ? a.Patron : vassals.FirstOrDefault(v => v.Guid == guid);
        StandInAllegianceMember? PatronOf(uint guid) =>
            guid == self ? a.Patron ?? a.Monarch : guid == a.Patron?.Guid ? (a.Between == 0 ? a.Monarch : null) : vassals.Any(v => v.Guid == guid) ? player : null;
        IReadOnlyList<StandInAllegianceMember> VassalsOf(uint guid) =>
            guid == self ? vassals : guid == a.Patron?.Guid ? [player] : guid == monarch.Guid && a.Between == 0 ? [a.Patron ?? player] : [];
        uint FollowersOf(uint guid) =>
            guid == monarch.Guid ? total - 1 : guid == self ? (uint)vassals.Length : guid == a.Patron?.Guid ? 1u + (uint)vassals.Length : 0;

        if (a.Between > 0 && (target == monarch.Guid || target == a.Patron?.Guid))
        {
            PlaceholderLoud("standin-allegiance-between", "the stand-in carries no members between the monarch and the patron; an answer about either leaves them out");
        }

        var nodes = ImmutableArray.CreateBuilder<AllegianceNodeRecord>();
        nodes.Add(new AllegianceNodeRecord(0, Record(monarch)));
        if (Member(target) is { } node && node.Guid != monarch.Guid)
        {
            // ACE writes the target's patron with the monarch as its parent whatever lies between (AllegianceHierarchy.cs 122-124).
            var patron = PatronOf(target) ?? monarch;
            if (patron.Guid != monarch.Guid)
            {
                nodes.Add(new AllegianceNodeRecord(monarch.Guid, Record(patron)));
            }

            nodes.Add(new AllegianceNodeRecord(patron.Guid, Record(node)));
        }

        foreach (var v in VassalsOf(target))
        {
            nodes.Add(new AllegianceNodeRecord(target, Record(v)));
        }

        return new AllegianceProfileMsg(total, FollowersOf(target), Hierarchy(a.Name.Length > 0 ? a.Name : monarch.Name, StandInAllegianceRoom, nodes.ToImmutable()));
    }

    // ACE sets MayPassupExperience only for a non-monarch that ExistedBeforeAllegianceXpChanges; the stand-in's members did not.
    private static AllegianceRecord Record(StandInAllegianceMember m)
    {
        var bits = AllegianceRecord.HasAllegianceAgeBit | AllegianceRecord.HasPackedLevelBit | (m.LoggedIn ? AllegianceRecord.LoggedInBit : 0);
        return new AllegianceRecord(m.Guid, 0, m.CpTithed, bits, m.Gender, m.Heritage, (ushort)m.Rank, m.Level, 0, 0, 0, 0, m.Name);
    }

    private static AllegianceHierarchyMsg Hierarchy(string name, uint room, ImmutableArray<AllegianceNodeRecord> nodes) =>
        new(0x000B, [], 256, [], 0, 0, 0, 0, string.Empty, string.Empty, room, default, name, 0, 0, 0, nodes);

    /// <summary>ACE's no-allegiance form: counts 0, version 0x000B, empty tables and strings, chat room 0, the default position, no records.</summary>
    internal static AllegianceProfileMsg NoAllegianceProfile() => new(0, 0, Hierarchy(string.Empty, 0, []));

    /// <summary>PropertyInt Gender (ACE <c>PropertyInt.Gender</c> = 113).</summary>
    private const uint GenderProperty = 113;

    // The player's record reads its level, heritage and gender from the player's qualities; a missing one is a placeholder, logged.
    private uint PlayerInt(uint key, uint fallback, string what)
    {
        if (_reducer.State.Self.Qualities is { } q && q.TryGetInt(key, out var value) && value > 0)
        {
            return (uint)value;
        }

        PlaceholderLoud("standin-allegiance-player-" + what, $"the player has no PropertyInt {key} ({what}); the stand-in's allegiance record carries {fallback}");
        return fallback;
    }

    // A placeholder in the allegiance answers, logged once at Warning.
    private void PlaceholderLoud(string todo, string what)
    {
        if (Log is { } log && _placeholdersLogged.Add(todo))
        {
            log.Warn(SessionLog.Category, "TODO(" + todo + "): " + what);
        }
    }
}
