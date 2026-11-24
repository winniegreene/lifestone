using System.Collections.Immutable;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Session.Contracts;

// Retail-gap S07 (allegiance): the player's allegiance as the last GameEvent 0x0020 AllegianceUpdate gave it (docs/retail-ui.md section 23.18.1).

/// <summary>One allegiance member as the profile holds it (an <c>AllegianceData</c> record without its wire type).</summary>
/// <param name="Guid">The member's guid.</param>
/// <param name="Name">The member's name.</param>
/// <param name="Rank">The member's allegiance rank.</param>
/// <param name="Heritage">The member's heritage (for the title).</param>
/// <param name="Gender">The member's gender (for the title).</param>
/// <param name="Level">The member's level when the server packed it, else null.</param>
/// <param name="CpCached">Experience gained for the member while it was offline.</param>
/// <param name="CpTithed">The member's total experience passed up (ACE <c>AllegianceXPGenerated</c>).</param>
/// <param name="LoggedIn">True when the member is logged in (AllegianceIndex bit 1, or the last login notice with the tab's fix on).</param>
/// <param name="MayPassup">AllegianceIndex MayPassupExperience (0x10); always false for the monarch (retail clears it after the unpack).</param>
public sealed record AllegianceMember(uint Guid, string Name, int Rank, int Heritage, int Gender, uint? Level, uint CpCached, uint CpTithed, bool LoggedIn, bool MayPassup);

/// <summary>
/// The player's allegiance profile (<see cref="GameState.Allegiance"/>): retail's <c>ClientAllegianceSystem</c> copy of the last 0x0020
/// (<c>Handle_Allegiance__AllegianceUpdate</c>, 11.6096 0x0056AEC0), the tree built as <c>AllegianceHierarchy::Add</c> (0x005B7F80) builds it.
/// </summary>
/// <remarks>
/// <para><b>The tree.</b> The first record is the monarch; each later record names its parent. A new node is put at the head of its parent's vassal list,
/// so <see cref="VassalsOf"/> lists vassals in the reverse of the wire's order, as retail's window does. A record with an unknown parent, a duplicate guid
/// or guid 0 is refused and the build stops there, keeping what it has (retail's unpack stops at the refused record); <see cref="Refusal"/> says why.</para>
/// <para><b>ACE's records</b> (<c>AllegianceHierarchy.cs</c> Write): the monarch, the patron (when not the monarch) with the monarch as its parent even when
/// levels lie between them, the player (when not the monarch) and the player's vassals. So the tree is flat above the player; the window reads only the
/// monarch, the player's patron and the player's vassals.</para>
/// </remarks>
public sealed class AllegianceProfile
{
    private readonly ImmutableDictionary<uint, AllegianceMember> _members;
    private readonly ImmutableDictionary<uint, uint> _parents;
    private readonly ImmutableDictionary<uint, ImmutableArray<uint>> _vassals;

    private AllegianceProfile(
        uint rank,
        uint totalMembers,
        uint totalVassals,
        AllegianceHierarchyMsg hierarchy,
        uint monarch,
        ImmutableDictionary<uint, AllegianceMember> members,
        ImmutableDictionary<uint, uint> parents,
        ImmutableDictionary<uint, ImmutableArray<uint>> vassals,
        string? refusal,
        long revision,
        DateTimeOffset receivedAt)
    {
        Rank = rank;
        TotalMembers = totalMembers;
        TotalVassals = totalVassals;
        Hierarchy = hierarchy;
        MonarchId = monarch;
        _members = members;
        _parents = parents;
        _vassals = vassals;
        Refusal = refusal;
        Revision = revision;
        ReceivedAt = receivedAt;
    }

    /// <summary>The 0x0020's first word (ACE's node rank); retail's window ignores it and reads the player's own record.</summary>
    public uint Rank { get; }

    /// <summary>The allegiance's members, the monarch counted (the profile word at offset 272, <c>_total_members</c>).</summary>
    public uint TotalMembers { get; }

    /// <summary>The player's own followers (<c>_total_vassals</c>).</summary>
    public uint TotalVassals { get; }

    /// <summary>The hierarchy as sent (its officers, broadcast words, message of the day, chat room, bind point and lock, for later slices).</summary>
    public AllegianceHierarchyMsg Hierarchy { get; }

    /// <summary>The allegiance's name (version 8 and later; ACE falls back to the monarch's name).</summary>
    public string Name => Hierarchy.Name;

    /// <summary>The allegiance chat room (ACE: the allegiance biota's id).</summary>
    public uint ChatRoomId => Hierarchy.ChatRoomId;

    /// <summary>True when the allegiance is locked.</summary>
    public bool IsLocked => Hierarchy.IsLocked != 0;

    /// <summary>The message of the day.</summary>
    public string Motd => Hierarchy.Motd;

    /// <summary>The monarch's guid, 0 when the player is in no allegiance.</summary>
    public uint MonarchId { get; }

    /// <summary>The monarch's record, or null (<c>AllegianceProfile::GetMonarch</c>, 11.6096 0x005B7B70).</summary>
    public AllegianceMember? Monarch => MonarchId == 0 ? null : _members.GetValueOrDefault(MonarchId);

    /// <summary>Why the tree build stopped early, or null when every record was added.</summary>
    public string? Refusal { get; }

    /// <summary>The session's allegiance revision when this profile arrived.</summary>
    public long Revision { get; }

    /// <summary>When this profile arrived.</summary>
    public DateTimeOffset ReceivedAt { get; }

    /// <summary>Every member in the profile.</summary>
    public IEnumerable<AllegianceMember> Members => _members.Values;

    /// <summary>The member's record, or null (<c>AllegianceProfile::GetData</c>).</summary>
    public AllegianceMember? Get(uint guid) => _members.GetValueOrDefault(guid);

    /// <summary>True when the member is in the profile.</summary>
    public bool Contains(uint guid) => guid != 0 && _members.ContainsKey(guid);

    /// <summary>True when the member is in the profile and logged in.</summary>
    public bool LoggedIn(uint guid) => _members.TryGetValue(guid, out var member) && member.LoggedIn;

    /// <summary>The member's patron (tree parent), or null for the monarch, a member not in the profile or no allegiance (<c>AllegianceProfile::GetPatron</c>, 11.6096 0x005B7BA0).</summary>
    public AllegianceMember? PatronOf(uint guid) => _parents.TryGetValue(guid, out var parent) ? _members.GetValueOrDefault(parent) : null;

    /// <summary>The member's vassals in retail's order (the reverse of the wire's; <c>GetFirstVassal</c> / <c>GetNextVassal</c>, 0x005B7BB0 / 0x005B7BC0).</summary>
    public IReadOnlyList<AllegianceMember> VassalsOf(uint guid)
    {
        if (!_vassals.TryGetValue(guid, out var list))
        {
            return [];
        }

        var result = new AllegianceMember[list.Length];
        for (var i = 0; i < list.Length; i++)
        {
            result[i] = _members[list[i]];
        }

        return result;
    }

    /// <summary>A copy with one member's logged-in state changed (the login notice, applied with the allegiance tab's fix on); the same profile when the member is absent or already so.</summary>
    public AllegianceProfile WithLogin(uint guid, bool loggedIn)
    {
        if (!_members.TryGetValue(guid, out var member) || member.LoggedIn == loggedIn)
        {
            return this;
        }

        return new AllegianceProfile(Rank, TotalMembers, TotalVassals, Hierarchy, MonarchId, _members.SetItem(guid, member with { LoggedIn = loggedIn }), _parents, _vassals, Refusal, Revision, ReceivedAt);
    }

    /// <summary>
    /// Builds the profile from a decoded 0x0020 (or a 0x027C's profile) as <c>AllegianceHierarchy::UnPack</c> (11.6096 0x005B8660) and <c>Add</c> (0x005B7F80) build it,
    /// then clears the monarch's MayPassupExperience (<c>SetMayPassupExperience(monarch, 0)</c>).
    /// </summary>
    public static AllegianceProfile From(uint rank, AllegianceProfileMsg message, long revision, DateTimeOffset receivedAt)
    {
        ArgumentNullException.ThrowIfNull(message);
        var members = ImmutableDictionary.CreateBuilder<uint, AllegianceMember>();
        var parents = ImmutableDictionary.CreateBuilder<uint, uint>();
        var vassals = new Dictionary<uint, List<uint>>();
        uint monarch = 0;
        string? refusal = null;
        var nodes = message.Hierarchy.Nodes;
        for (var i = 0; i < nodes.Length; i++)
        {
            var record = nodes[i].Data;
            if (record.Id == 0)
            {
                refusal = $"record {i} has guid 0";
                break;
            }

            if (members.ContainsKey(record.Id))
            {
                refusal = $"record {i} repeats 0x{record.Id:X8}";
                break;
            }

            if (i > 0 && !members.ContainsKey(nodes[i].Parent))
            {
                refusal = $"record {i} (0x{record.Id:X8}) names the unknown parent 0x{nodes[i].Parent:X8}";
                break;
            }

            var mayPassup = i > 0 && (record.Bitfield & AllegianceRecord.MayPassupExperienceBit) != 0;
            members[record.Id] = new AllegianceMember(record.Id, record.Name, record.Rank, record.Heritage, record.Gender, record.Level, record.CpCached, record.CpTithed, record.LoggedIn, mayPassup);
            if (i == 0)
            {
                monarch = record.Id;
                continue;
            }

            parents[record.Id] = nodes[i].Parent;
            if (!vassals.TryGetValue(nodes[i].Parent, out var list))
            {
                vassals[nodes[i].Parent] = list = [];
            }

            // AllegianceHierarchy::Add: the new node goes to the head of its parent's vassal list.
            list.Insert(0, record.Id);
        }

        var vassalLists = vassals.ToImmutableDictionary(pair => pair.Key, pair => pair.Value.ToImmutableArray());
        return new AllegianceProfile(rank, message.TotalMembers, message.TotalVassals, message.Hierarchy, monarch, members.ToImmutable(), parents.ToImmutable(), vassalLists, refusal, revision, receivedAt);
    }
}

/// <summary>A GameEvent 0x0020 AllegianceUpdate replaced <see cref="GameState.Allegiance"/> (retail <c>CM_Allegiance::SendNotice_AllegianceUpdate</c>, 11.6096 0x006A82E0).</summary>
/// <param name="Revision">The new <see cref="GameState.AllegianceRevision"/>.</param>
public readonly record struct AllegianceChanged(long Revision) : IGameEvent;

/// <summary>A GameEvent 0x0003 AllegianceUpdateAborted arrived (ACE never sends it).</summary>
/// <param name="Error">The WeenieError word.</param>
public readonly record struct AllegianceUpdateAborted(uint Error) : IGameEvent;

/// <summary>A GameEvent 0x027A login notice for a member of the player's profile arrived (retail <c>CM_Allegiance::SendNotice_AllegianceLogin</c>, 11.6096 0x006A8290).</summary>
/// <param name="Member">The member.</param>
/// <param name="LoggedIn">True for a login.</param>
public readonly record struct AllegianceLoginNoticed(uint Member, bool LoggedIn) : IGameEvent;
