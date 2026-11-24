using System.Collections.Immutable;
using Lifestone.Net.Types;

namespace Lifestone.Net.Messages;

// Retail-gap S07 (allegiance): the allegiance game events (docs/retail-ui.md section 23.18.1).

/// <summary>
/// One allegiance member's record, <c>AllegianceData</c> as retail unpacks it (<c>AllegianceData::UnPack</c>, 11.6096 0x005B7940) and ACE writes it
/// (<c>Network/Structure/AllegianceData.cs</c>, <c>AllegianceDataExtensions.Write</c>): u32 id, u32 cp cached, u32 cp tithed, u32 bitfield, u8 gender,
/// u8 heritage, u16 rank, the level when bit 8 (HasPackedLevel), u16 loyalty, u16 leadership, then two u32 (time online, allegiance age) when bit 4
/// (HasAllegianceAge) else one f64 time online, and the String16L name.
/// </summary>
/// <param name="Id">The member's guid.</param>
/// <param name="CpCached">Experience gained for the member while it was offline (ACE <c>AllegianceXPCached</c>).</param>
/// <param name="CpTithed">The member's total experience passed up (ACE <c>AllegianceXPGenerated</c>, "total allegiance XP contribution").</param>
/// <param name="Bitfield">The <c>AllegianceIndex</c> bits as read; retail adds MayPassupExperience 0x10 when the level is not packed.</param>
/// <param name="Gender">The member's gender (for the title).</param>
/// <param name="Heritage">The member's heritage (for the title).</param>
/// <param name="Rank">The member's allegiance rank.</param>
/// <param name="Level">The member's level when packed (bit 8), else null.</param>
/// <param name="Loyalty">The member's loyalty skill.</param>
/// <param name="Leadership">The member's leadership skill.</param>
/// <param name="TimeOnline">The time online (the u32, or the f64 truncated to a u32 as retail truncates it).</param>
/// <param name="AllegianceAge">The allegiance age (0 when not packed).</param>
/// <param name="Name">The member's name.</param>
public sealed record AllegianceRecord(
    uint Id,
    uint CpCached,
    uint CpTithed,
    uint Bitfield,
    byte Gender,
    byte Heritage,
    ushort Rank,
    uint? Level,
    ushort Loyalty,
    ushort Leadership,
    uint TimeOnline,
    uint AllegianceAge,
    string Name)
{
    /// <summary>AllegianceIndex LoggedIn (ACE <c>Network/Enum/AllegianceIndex.cs</c>; retail <c>AllegianceData::IsLoggedIn</c>, 11.4186 0x005B6550).</summary>
    public const uint LoggedInBit = 0x1;

    /// <summary>AllegianceIndex HasAllegianceAge.</summary>
    public const uint HasAllegianceAgeBit = 0x4;

    /// <summary>AllegianceIndex HasPackedLevel.</summary>
    public const uint HasPackedLevelBit = 0x8;

    /// <summary>AllegianceIndex MayPassupExperience.</summary>
    public const uint MayPassupExperienceBit = 0x10;

    /// <summary>True when the member is logged in (bit 1).</summary>
    public bool LoggedIn => (Bitfield & LoggedInBit) != 0;
}

/// <summary>One node of the hierarchy as sent: the record and its parent's guid (0 for the first record, the monarch).</summary>
/// <param name="Parent">The tree parent's guid (0 for the monarch).</param>
/// <param name="Data">The member's record.</param>
public sealed record AllegianceNodeRecord(uint Parent, AllegianceRecord Data);

/// <summary>
/// <c>AllegianceHierarchy</c> as retail unpacks it (<c>AllegianceHierarchy::UnPack</c>, 11.6096 0x005B8660) and ACE writes it
/// (<c>Network/Structure/AllegianceHierarchy.cs</c>): u16 record count, u16 old version (ACE 0x000B), then the fields each version gates, then the records.
/// </summary>
/// <param name="OldVersion">The version word (ACE 0x000B).</param>
/// <param name="Officers">The officers table (version 6 and later), guid and level.</param>
/// <param name="OfficerBuckets">The officers table's bucket word as sent (ACE 256).</param>
/// <param name="OfficerTitles">The custom officer titles (version 9 and later).</param>
/// <param name="MonarchBroadcastTime">The monarch's last broadcast (version 2 and later).</param>
/// <param name="MonarchBroadcastsToday">The monarch's broadcasts today.</param>
/// <param name="SpokesBroadcastTime">The speakers' last broadcast.</param>
/// <param name="SpokesBroadcastsToday">The speakers' broadcasts today.</param>
/// <param name="Motd">The message of the day (version 3 and later).</param>
/// <param name="MotdSetBy">Who set it.</param>
/// <param name="ChatRoomId">The allegiance chat room (version 4 and later; ACE the allegiance biota's id).</param>
/// <param name="Bindpoint">The allegiance's bind point (version 7 and later).</param>
/// <param name="Name">The allegiance's name (version 8 and later; ACE falls back to the monarch's name).</param>
/// <param name="NameLastSetTime">When the name was last set.</param>
/// <param name="IsLocked">The lock word (version 10 and later).</param>
/// <param name="ApprovedVassal">The approved vassal (version 11).</param>
/// <param name="Nodes">The records in the wire's order; the first is the monarch.</param>
public sealed record AllegianceHierarchyMsg(
    ushort OldVersion,
    ImmutableArray<(uint Guid, uint Level)> Officers,
    ushort OfficerBuckets,
    ImmutableArray<string> OfficerTitles,
    uint MonarchBroadcastTime,
    uint MonarchBroadcastsToday,
    uint SpokesBroadcastTime,
    uint SpokesBroadcastsToday,
    string Motd,
    string MotdSetBy,
    uint ChatRoomId,
    AcPosition Bindpoint,
    string Name,
    uint NameLastSetTime,
    uint IsLocked,
    uint ApprovedVassal,
    ImmutableArray<AllegianceNodeRecord> Nodes);

/// <summary>
/// <c>AllegianceProfile</c> (<c>AllegianceProfile::UnPack</c>, 11.6096 0x005B7C80; ACE <c>AllegianceProfileExtensions.Write</c>): u32 total members (the
/// monarch counted), u32 total vassals (the player's own followers), then the hierarchy.
/// </summary>
/// <param name="TotalMembers">The allegiance's members, the monarch included (ACE <c>Monarch.TotalFollowers + 1</c>).</param>
/// <param name="TotalVassals">The player's followers (ACE <c>Node.TotalFollowers</c>).</param>
/// <param name="Hierarchy">The hierarchy.</param>
public sealed record AllegianceProfileMsg(uint TotalMembers, uint TotalVassals, AllegianceHierarchyMsg Hierarchy);

/// <summary>GameEvent 0x0020 AllegianceUpdate {u32 rank, AllegianceProfile} (ACE <c>GameEventAllegianceUpdate</c>; retail <c>ClientAllegianceSystem::Handle_Allegiance__AllegianceUpdate</c>, 11.6096 0x0056AEC0).</summary>
/// <param name="Rank">The rank word ACE writes first (the player's node rank); retail's window ignores it and reads the player's record.</param>
/// <param name="Profile">The profile.</param>
public sealed record AllegianceUpdateMsg(uint Rank, AllegianceProfileMsg Profile);

/// <summary>GameEvent 0x027C AllegianceInfoResponse {u32 target, AllegianceProfile} (ACE <c>GameEventAllegianceInfoResponse</c>; retail <c>ClientAllegianceSystem::Handle_Allegiance__AllegianceInfoResponseEvent</c>, 11.6096 0x0056AF70).</summary>
/// <param name="Target">The member the answer is about.</param>
/// <param name="Profile">The target's profile.</param>
public sealed record AllegianceInfoResponseMsg(uint Target, AllegianceProfileMsg Profile);

/// <summary>GameEvent 0x027A AllegianceLoginNotificationEvent {u32 member, u32 logged in} (ACE <c>GameEventAllegianceLoginNotification</c>).</summary>
/// <param name="Member">The member who logged in or out.</param>
/// <param name="LoggedIn">True for a login.</param>
public readonly record struct AllegianceLoginNotificationEvent(uint Member, bool LoggedIn);

/// <summary>GameEvent 0x0003 AllegianceUpdateAborted {u32 error} (ACE defines it and never sends it; retail <c>CM_Allegiance::DispatchUI_AllegianceUpdateAborted</c>, 11.6096 0x006A78B0).</summary>
/// <param name="Error">The WeenieError word.</param>
public readonly record struct AllegianceUpdateAbortedEvent(uint Error);

/// <summary>GameEvent 0x01C8 AllegianceAllegianceUpdateDone {u32 error} (ACE sends one after every 0x0020, always WeenieError None; retail's dispatcher has no case for it).</summary>
/// <param name="Error">The WeenieError word.</param>
public readonly record struct AllegianceUpdateDoneEvent(uint Error);
