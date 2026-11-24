using System.Collections.Immutable;

namespace Lifestone.Net.Messages;

/// <summary>
/// One fellow of a fellowship message (retail <c>Fellow::UnPack</c>, 11.6096 0x005BAC10; ACE <c>GameEventFellowshipFullUpdate.WriteFellow</c> and <c>GameEventFellowshipUpdateFellow</c>): ten words and the name.
/// </summary>
/// <param name="CpCache">ACE writes 0 (its TODO: "cp stored up before distribution").</param>
/// <param name="LumCache">ACE writes 0.</param>
/// <param name="Level">The fellow's level.</param>
/// <param name="MaxHealth">Maximum health.</param>
/// <param name="MaxStamina">Maximum stamina.</param>
/// <param name="MaxMana">Maximum mana.</param>
/// <param name="CurHealth">Current health.</param>
/// <param name="CurStamina">Current stamina.</param>
/// <param name="CurMana">Current mana.</param>
/// <param name="ShareLoot">The raw loot word (ACE writes 0x10 in a FullUpdate, <c>shareLoot &lt;&lt; 1</c> in an UpdateFellow; nothing in the client reads it).</param>
/// <param name="Name">The fellow's name.</param>
public readonly record struct FellowDesc(
    uint CpCache,
    uint LumCache,
    uint Level,
    uint MaxHealth,
    uint MaxStamina,
    uint MaxMana,
    uint CurHealth,
    uint CurStamina,
    uint CurMana,
    uint ShareLoot,
    string Name)
{
    /// <summary>The fixed part's size: ten u32 words (the name follows).</summary>
    public const int FixedSize = 10 * sizeof(uint);
}

/// <summary>One entry of the lock table ACE appends to a FullUpdate (ACE <c>FellowshipLockData</c>: name, three unknown words, the timestamp and the sequence).</summary>
/// <param name="Name">The lock's name (a quest's).</param>
/// <param name="Unknown1">Always 0 in ACE.</param>
/// <param name="Unknown2">Always 0 in ACE.</param>
/// <param name="Unknown3">Always 0 in ACE.</param>
/// <param name="Timestamp">When the lock was set.</param>
/// <param name="Sequence">ACE's sequence word.</param>
public readonly record struct FellowshipLockDesc(string Name, uint Unknown1, uint Unknown2, uint Unknown3, uint Timestamp, uint Sequence);

/// <summary>
/// GameEvent 0x02BE FellowshipFullUpdate (retail <c>CM_Fellowship::DispatchUI_FullUpdate</c>, 11.6096 0x006A7800, <c>Fellowship::UnPack</c> 0x005BA630; ACE <c>GameEventFellowshipFullUpdate</c>): the fellows
/// as a hash table (its bucket count kept: retail's member order is by bucket), the name, the leader, the four flags and the departed table. ACE also appends a lock table that the 11.4186 unpack
/// does not read (<see cref="HasLockTable"/>).
/// </summary>
/// <param name="TableSize">The fellows table's bucket count as sent (ACE: 16).</param>
/// <param name="Fellows">The fellows in wire order, each with its key (the guid).</param>
/// <param name="Name">The fellowship's name.</param>
/// <param name="Leader">The leader's guid.</param>
/// <param name="ShareXp">The share-experience word.</param>
/// <param name="EvenSplit">The even-split word.</param>
/// <param name="Open">The open word.</param>
/// <param name="Locked">The locked word.</param>
/// <param name="Departed">The departed table: guid and time.</param>
/// <param name="HasLockTable">True when the message carried ACE's lock table.</param>
/// <param name="Locks">The lock table (empty when absent).</param>
public sealed record FellowshipFullUpdateMsg(
    ushort TableSize,
    ImmutableArray<(uint Guid, FellowDesc Fellow)> Fellows,
    string Name,
    uint Leader,
    uint ShareXp,
    uint EvenSplit,
    uint Open,
    uint Locked,
    ImmutableArray<(uint Guid, int Time)> Departed,
    bool HasLockTable,
    ImmutableArray<FellowshipLockDesc> Locks);

/// <summary>GameEvent 0x02C0 FellowshipUpdateFellow (retail <c>CM_Fellowship::DispatchUI_UpdateFellow</c>, 11.6096 0x006A7660; ACE <c>GameEventFellowshipUpdateFellow</c>).</summary>
/// <param name="Guid">The fellow's guid.</param>
/// <param name="Fellow">The fellow.</param>
/// <param name="UpdateType">1 full, 2 stats, 3 vitals (ACE <c>FellowUpdateType</c>; retail <c>gmFellowshipUI::FellowUpdated</c>).</param>
public readonly record struct FellowshipUpdateFellowEvent(uint Guid, FellowDesc Fellow, uint UpdateType);

/// <summary>GameEvent 0x00A3 FellowshipQuit or 0x00A4 FellowshipDismiss: the member's guid (retail <c>CM_Fellowship::DispatchUI_Quit</c> 11.6096 0x006A6EA0, <c>DispatchUI_Dismiss</c> 0x006A6E10).</summary>
/// <param name="Guid">The member who quit or was dismissed.</param>
public readonly record struct FellowshipMemberEvent(uint Guid);
