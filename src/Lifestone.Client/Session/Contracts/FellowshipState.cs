namespace Lifestone.Client.Session.Contracts;

/// <summary>One fellow (retail <c>Fellow</c>; GameEvent 0x02BE or 0x02C0; retail-gap S08, docs/retail-ui.md section 23.18.2).</summary>
/// <param name="Guid">The fellow's guid.</param>
/// <param name="Name">The fellow's name.</param>
/// <param name="Level">The fellow's level.</param>
/// <param name="MaxHealth">Maximum health.</param>
/// <param name="MaxStamina">Maximum stamina.</param>
/// <param name="MaxMana">Maximum mana.</param>
/// <param name="CurHealth">Current health.</param>
/// <param name="CurStamina">Current stamina.</param>
/// <param name="CurMana">Current mana.</param>
/// <param name="ShareLoot">The raw loot word as sent (ACE writes 0x10 in a FullUpdate and 0 or 2 in an UpdateFellow; nothing in the client reads it).</param>
public sealed record FellowEntry(uint Guid, string Name, uint Level, uint MaxHealth, uint MaxStamina, uint MaxMana, uint CurHealth, uint CurStamina, uint CurMana, uint ShareLoot);

/// <summary>
/// The player's fellowship (<see cref="GameState.Fellowship"/>; retail-gap S08, docs/retail-ui.md section 23.18.2): what retail's <c>ClientFellowshipSystem</c> keeps from the last GameEvent 0x02BE
/// FullUpdate and the 0x02C0 UpdateFellow, 0x00A3 Quit and 0x00A4 Dismiss after it. Immutable: the reducer replaces it on every change.
/// </summary>
/// <remarks>
/// <para><b>Two orders.</b> Retail keeps the fellows in a <c>PackableHashTable&lt;unsigned long,Fellow&gt;</c> walked bucket by bucket (the key modulo the table size the message carries) and, inside a
/// bucket, from the chain head. Its <c>add</c> (11.6096 0x0056A530) puts a new key at the head, and its copy (<c>operator=</c>, 0x0056A9C0) re-adds each chain from the head, so every copy reverses
/// each bucket. The unpack reverses the wire order, the system's copy (<c>Handle_Fellowship__FullUpdate</c>, 0x0056A160) reverses it back, and the tab's copy (<c>gmFellowshipUI::Update</c>,
/// 0x0048F720) reverses it again. <see cref="SystemOrder"/> is <c>ClientFellowshipSystem</c>'s order, which <c>SelectNextFellow</c> (0x0056A290) and <c>SelectPreviousFellow</c> (0x0056A360) walk;
/// <see cref="Members"/> is the tab's, which its rows and <c>GetNonLeaderFellowID</c> (0x005BA340) read.</para>
/// <para><b>Even split.</b> A FullUpdate's flag is kept as sent (<c>Fellowship::operator=</c> copies it). An added, changed or removed fellow recalculates it as
/// <c>Fellowship::RecalculateEvenXPSplitting</c> (0x005BA420) does (<see cref="RecalculatedEvenSplit"/>).</para>
/// </remarks>
public sealed class FellowshipState
{
    /// <summary>A fellowship of nine or more is full (<c>Fellowship::IsFull</c>, 11.6096 0x005BA1B0; ACE <c>Fellowship.MaxFellows</c> = 9).</summary>
    public const int FullCount = 9;

    /// <summary>The level under which <c>RecalculateEvenXPSplitting</c> applies its level window (11.6096 0x005BA420: 0x32).</summary>
    public const uint EvenSplitWindowBelowLevel = 50;

    /// <summary>The level window around the leader's level (<c>RecalculateEvenXPSplitting</c>: 5).</summary>
    public const uint EvenSplitWindow = 5;

    /// <summary>The lowest level's starting value in <c>RecalculateEvenXPSplitting</c> (100000), so an empty table is even.</summary>
    private const uint EvenSplitLowestStart = 100000;

    /// <summary>A fellowship. Only the session creates one. <paramref name="systemOrder"/> is <see cref="SystemOrder"/>; <see cref="Members"/> is derived from it.</summary>
    internal FellowshipState(string name, uint leader, bool shareXp, bool evenSplit, bool open, bool locked, ushort tableSize, IReadOnlyList<FellowEntry> systemOrder, IReadOnlyList<(uint Guid, int Time)> departed, int lockCount)
    {
        Name = name;
        Leader = leader;
        ShareXp = shareXp;
        EvenSplit = evenSplit;
        Open = open;
        Locked = locked;
        TableSize = tableSize;
        SystemOrder = systemOrder;
        Members = ReverseEachBucket(systemOrder, tableSize);
        Departed = departed;
        LockCount = lockCount;
    }

    /// <summary>The fellowship's name.</summary>
    public string Name { get; }

    /// <summary>The leader's guid.</summary>
    public uint Leader { get; }

    /// <summary>True when the fellowship shares experience.</summary>
    public bool ShareXp { get; }

    /// <summary>True when the shared experience is split evenly (ACE <c>Fellowship.EvenShare</c>).</summary>
    public bool EvenSplit { get; }

    /// <summary>True when any member may recruit.</summary>
    public bool Open { get; }

    /// <summary>True when the fellowship is locked (ACE <c>Fellowship.IsLocked</c>).</summary>
    public bool Locked { get; }

    /// <summary>The fellows table's bucket count as the server sent it (ACE: 16).</summary>
    public ushort TableSize { get; }

    /// <summary>The members in the tab's order: its rows (see the remarks).</summary>
    public IReadOnlyList<FellowEntry> Members { get; }

    /// <summary>The members in <c>ClientFellowshipSystem</c>'s order: the next and previous fellow keys (see the remarks).</summary>
    public IReadOnlyList<FellowEntry> SystemOrder { get; }

    /// <summary>The departed table (guid, time) as sent; shown nowhere in retail's tab.</summary>
    public IReadOnlyList<(uint Guid, int Time)> Departed { get; }

    /// <summary>How many locks ACE's lock table held. Retail never reads the table (<c>Fellowship::UnPack</c>, 11.6096 0x005BA630, stops after the departed table), so nothing shows it; the count is for the log.</summary>
    public int LockCount { get; }

    /// <summary>True when <paramref name="guid"/> is a member.</summary>
    public bool IsFellow(uint guid) => Find(guid) is not null;

    /// <summary>The member <paramref name="guid"/>, or null.</summary>
    public FellowEntry? Find(uint guid)
    {
        foreach (var member in Members)
        {
            if (member.Guid == guid)
            {
                return member;
            }
        }

        return null;
    }

    /// <summary>The leader's entry, or null when the leader is not listed.</summary>
    public FellowEntry? LeaderEntry => Find(Leader);

    /// <summary><c>Fellowship::IsFull</c>: nine or more members.</summary>
    public bool IsFull => Members.Count >= FullCount;

    /// <summary><c>Fellowship::GetNonLeaderFellowID</c> (11.6096 0x005BA340) on the tab's copy: the first member of <see cref="Members"/> who is not the leader, or 0.</summary>
    public uint FirstNonLeader
    {
        get
        {
            foreach (var member in Members)
            {
                if (member.Guid != Leader)
                {
                    return member.Guid;
                }
            }

            return 0;
        }
    }

    /// <summary>
    /// The system's order of a table of <paramref name="tableSize"/> buckets filled in <paramref name="wireOrder"/>: bucket by bucket (guid modulo the size), the wire order inside a bucket (the unpack's
    /// reversal and the system copy's reversal cancel). A size of 0 keeps the wire order.
    /// </summary>
    public static List<FellowEntry> SystemOrderOf(IReadOnlyList<FellowEntry> wireOrder, ushort tableSize)
    {
        ArgumentNullException.ThrowIfNull(wireOrder);
        var ordered = new List<FellowEntry>(wireOrder.Count);
        if (tableSize == 0)
        {
            ordered.AddRange(wireOrder);
            return ordered;
        }

        for (uint bucket = 0; bucket < tableSize; bucket++)
        {
            foreach (var entry in wireOrder)
            {
                if (entry.Guid % tableSize == bucket)
                {
                    ordered.Add(entry);
                }
            }
        }

        return ordered;
    }

    /// <summary>The tab's order of the same table: bucket by bucket, the later wire entry first inside a bucket. A size of 0 keeps the wire order.</summary>
    public static List<FellowEntry> RetailOrder(IReadOnlyList<FellowEntry> wireOrder, ushort tableSize) => ReverseEachBucket(SystemOrderOf(wireOrder, tableSize), tableSize);

    /// <summary>
    /// <c>Fellowship::RecalculateEvenXPSplitting</c> (11.6096 0x005BA420): with shared experience, even unless the lowest level is under 50 and either the highest level is above the leader's plus 5 or
    /// the lowest plus 5 is below the leader's. The sums are 32-bit unsigned as retail's are, and a missing leader reads as level 0xFFFFFFFF (<c>GetLeadersLevel</c>, 0x005BA2F0). Without shared
    /// experience the flag is left as it was.
    /// </summary>
    public static bool RecalculatedEvenSplit(bool shareXp, bool evenSplit, uint leader, IReadOnlyList<FellowEntry> members)
    {
        ArgumentNullException.ThrowIfNull(members);
        if (!shareXp)
        {
            return evenSplit;
        }

        var leaderLevel = uint.MaxValue;
        var lowest = EvenSplitLowestStart;
        uint highest = 0;
        foreach (var member in members)
        {
            if (member.Guid == leader)
            {
                leaderLevel = member.Level;
            }

            lowest = Math.Min(lowest, member.Level);
            highest = Math.Max(highest, member.Level);
        }

        if (lowest >= EvenSplitWindowBelowLevel)
        {
            return true;
        }

        return highest <= unchecked(leaderLevel + EvenSplitWindow) && unchecked(lowest + EvenSplitWindow) >= leaderLevel;
    }

    /// <summary>
    /// This fellowship with <paramref name="fellow"/> replaced in place, or added at its bucket's head in the system's order (so at the bucket's tail in the tab's), then the even split recalculated
    /// (<c>Fellowship::UpdateFellow</c>, 11.6096 0x005BA870, and <c>AddFellow</c>, 0x005BA5C0).
    /// </summary>
    internal FellowshipState With(FellowEntry fellow)
    {
        var members = new List<FellowEntry>(SystemOrder.Count + 1);
        var replaced = false;
        foreach (var member in SystemOrder)
        {
            if (member.Guid == fellow.Guid)
            {
                members.Add(fellow);
                replaced = true;
            }
            else
            {
                members.Add(member);
            }
        }

        if (!replaced)
        {
            // A new key goes to its bucket's head: before the first member of the same bucket, else before the first member of a later bucket, else at the end.
            var at = members.Count;
            if (TableSize != 0)
            {
                var bucket = fellow.Guid % TableSize;
                for (var i = 0; i < members.Count; i++)
                {
                    if (members[i].Guid % TableSize >= bucket)
                    {
                        at = i;
                        break;
                    }
                }
            }

            members.Insert(at, fellow);
        }

        return new FellowshipState(Name, Leader, ShareXp, RecalculatedEvenSplit(ShareXp, EvenSplit, Leader, members), Open, Locked, TableSize, members, Departed, LockCount);
    }

    /// <summary>This fellowship without <paramref name="guid"/>, then the even split recalculated (<c>Fellowship::RemoveFellow</c>, 11.6096 0x005BA7C0).</summary>
    internal FellowshipState Without(uint guid)
    {
        List<FellowEntry> members = [.. SystemOrder.Where(m => m.Guid != guid)];
        return new(Name, Leader, ShareXp, RecalculatedEvenSplit(ShareXp, EvenSplit, Leader, members), Open, Locked, TableSize, members, Departed, LockCount);
    }

    // Each bucket's run reversed: the system's order to the tab's (one copy, operator= 0x0056A9C0). The runs are contiguous because both orders walk the buckets in turn.
    private static List<FellowEntry> ReverseEachBucket(IReadOnlyList<FellowEntry> ordered, ushort tableSize)
    {
        var result = new List<FellowEntry>(ordered.Count);
        if (tableSize == 0)
        {
            result.AddRange(ordered);
            return result;
        }

        var start = 0;
        while (start < ordered.Count)
        {
            var bucket = ordered[start].Guid % tableSize;
            var end = start;
            while (end < ordered.Count && ordered[end].Guid % tableSize == bucket)
            {
                end++;
            }

            for (var i = end - 1; i >= start; i--)
            {
                result.Add(ordered[i]);
            }

            start = end;
        }

        return result;
    }
}

/// <summary>What changed in the player's fellowship (<see cref="FellowshipChanged"/>).</summary>
public enum FellowshipChange
{
    /// <summary>A FullUpdate replaced the fellowship (<c>ClientFellowshipSystem::Handle_Fellowship__FullUpdate</c>, 11.6096 0x0056A160; the UI's <c>RecvNotice_FellowshipUpdate</c>).</summary>
    FullUpdate,

    /// <summary>A FullUpdate named a new leader of an existing fellowship (<c>RecvNotice_FellowshipLeaderChanged</c>).</summary>
    LeaderChanged,

    /// <summary>An UpdateFellow added a fellow who was not one (<c>RecvNotice_FellowAdded</c>, 0x004908E0).</summary>
    FellowAdded,

    /// <summary>An UpdateFellow changed a fellow (<c>RecvNotice_FellowUpdated</c>, 0x004908F0; <see cref="FellowshipChanged.UpdateType"/> 1 full, 2 stats, 3 vitals).</summary>
    FellowUpdated,

    /// <summary>The fellowship was disbanded (<c>Handle_Fellowship__Disband</c>, 11.4186 0x00569E70; <c>RecvNotice_FellowshipDisbanded</c> 0x004908B0).</summary>
    Disbanded,

    /// <summary>A member quit (the player's own id: the fellowship is gone; <c>Handle_Fellowship__Quit</c> 0x0056AC30, <c>RecvNotice_FellowQuit</c> 0x004908C0).</summary>
    Quit,

    /// <summary>A member was dismissed (the player's own id: the fellowship is gone; <c>Handle_Fellowship__Dismiss</c> 0x0056ACB0, <c>RecvNotice_FellowDismissed</c> 0x004908D0).</summary>
    Dismissed,

    /// <summary>The world was left: the fellowship is dropped silently (<c>OnEndCharacterSession</c>, 0x00569E40).</summary>
    Dropped,
}

/// <summary>
/// The player's fellowship changed (retail-gap S08). The names are read before the change, as retail's UI reads its own copy: the member's, the leader's and the fellowship's.
/// </summary>
/// <param name="Change">What changed.</param>
/// <param name="Fellow">The fellow the change names (the new leader for <see cref="FellowshipChange.LeaderChanged"/>; 0 for the fellowship as a whole).</param>
/// <param name="UpdateType">For <see cref="FellowshipChange.FellowUpdated"/>: 1 full, 2 stats, 3 vitals; else 0.</param>
/// <param name="NewFellowship">For <see cref="FellowshipChange.FullUpdate"/>: true when there was no fellowship before.</param>
/// <param name="Previous">For <see cref="FellowshipChange.LeaderChanged"/>: the old leader.</param>
/// <param name="MemberName">The named member's name ("" when not known).</param>
/// <param name="LeaderName">The leader's name before the change ("" when not known).</param>
/// <param name="FellowshipName">The fellowship's name before the change.</param>
/// <param name="PlayerLed">True when the player led before the change.</param>
/// <param name="WasFellow">For <see cref="FellowshipChange.Quit"/> and <see cref="FellowshipChange.Dismissed"/>: true when the id named the player or a member before the change.</param>
public readonly record struct FellowshipChanged(
    FellowshipChange Change,
    uint Fellow,
    uint UpdateType = 0,
    bool NewFellowship = false,
    uint Previous = 0,
    string MemberName = "",
    string LeaderName = "",
    string FellowshipName = "",
    bool PlayerLed = false,
    bool WasFellow = false) : IGameEvent;

/// <summary>One friend (retail <c>FriendData</c>; GameEvent 0x0021; retail-gap S08, docs/retail-ui.md section 23.18.3).</summary>
/// <param name="Id">The friend's character guid.</param>
/// <param name="Online">True when the server says the friend is online.</param>
/// <param name="AppearOffline">The raw appear-offline word (ACE writes 0).</param>
/// <param name="Name">The friend's name.</param>
public sealed record FriendRecord(uint Id, bool Online, uint AppearOffline, string Name);

/// <summary>
/// The player's friends list (<see cref="GameState.Friends"/>; retail-gap S08): what retail's <c>gmFriendsUI</c> keeps in <c>m_friendsList</c> from GameEvent 0x0021 FriendsListUpdate. A full list is kept in
/// wire order and an added friend goes to the head (<c>ServerSays_AddFriend</c>, 11.6096 0x0048E1D0); <c>/friends remove</c> walks this order.
/// </summary>
public sealed class FriendsState
{
    /// <summary>The list. Only the session creates one.</summary>
    internal FriendsState(bool known, IReadOnlyList<FriendRecord> ordered)
    {
        Known = known;
        Ordered = ordered;
    }

    /// <summary>No list yet (before the world entry's 0x0021).</summary>
    public static FriendsState Unknown { get; } = new(false, []);

    /// <summary>True once a full list arrived (or the list was cleared locally).</summary>
    public bool Known { get; }

    /// <summary>The friends in retail's list order.</summary>
    public IReadOnlyList<FriendRecord> Ordered { get; }

    /// <summary>How many friends are listed.</summary>
    public int Count => Ordered.Count;

    /// <summary>The friend <paramref name="id"/>, or null.</summary>
    public FriendRecord? Find(uint id)
    {
        foreach (var friend in Ordered)
        {
            if (friend.Id == id)
            {
                return friend;
            }
        }

        return null;
    }
}

/// <summary>What changed in the friends list (<see cref="FriendsChanged"/>).</summary>
public enum FriendsChange
{
    /// <summary>A full list (update type 0; <c>RefreshFriendsDisplay</c>, 11.6096 0x0048DF20).</summary>
    Full,

    /// <summary>A friend added (type 1; <c>ServerSays_AddFriend</c>, 0x0048E1D0).</summary>
    Added,

    /// <summary>A friend removed (types 2 and 3; <c>ServerSays_RemoveFriend</c>, 0x0048E290).</summary>
    Removed,

    /// <summary>A friend's status changed (type 4; <c>ServerSays_UpdateFriend</c>, 0x0048DFB0).</summary>
    Status,

    /// <summary>The list was cleared locally (<c>/friends remove -all</c>; <c>RecvNotice_ChatCommand_RemoveAllFriends</c>, 0x0048E300).</summary>
    Cleared,

    /// <summary>The world was left: the list is forgotten.</summary>
    Dropped,
}

/// <summary>The friends list changed (retail-gap S08).</summary>
/// <param name="Change">What changed.</param>
/// <param name="Id">The friend it names (0 for the whole list).</param>
public readonly record struct FriendsChanged(FriendsChange Change, uint Id) : IGameEvent;
