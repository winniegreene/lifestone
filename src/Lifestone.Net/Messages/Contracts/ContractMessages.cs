using System.Collections.Immutable;

namespace Lifestone.Net.Messages;

/// <summary>
/// One contract tracker on the wire (retail's <c>CContractTracker</c>, unpacked by <c>CContractTracker::UnPack</c>, 11.6096 0x0059A1E0: 28 bytes; ACE
/// <c>Network/Structure/ContractTracker.cs</c> @95ef426d, <c>ContractTrackerExtensions.Write</c> lines 168-179): u32 version, u32 contract id, u32 stage, f64 time when done,
/// f64 time when repeats. The two times are seconds from the moment the server wrote them (ACE's <c>QuestManager.GetNextSolveTime(...).TotalSeconds</c>, lines 114 and 147),
/// so the client counts them down from the tracker's arrival (retail's <c>_time_of_server_update</c>).
/// </summary>
/// <param name="Version">The contract's version word (ACE writes the dat contract's).</param>
/// <param name="ContractId">The contract id (the ContractTable's key).</param>
/// <param name="Stage">ACE's <c>ContractStage</c> (lines 40-46): 1 Available, 2 InProgress, 3 DoneOrPendingRepeat, 4 and up the ProgressCounter plus the count.</param>
/// <param name="TimeWhenDone">Seconds until the contract's timer runs out (0 when not timed).</param>
/// <param name="TimeWhenRepeats">Seconds until it may be done again (0 or less when it may now).</param>
public readonly record struct ContractTrackerDesc(uint Version, uint ContractId, uint Stage, double TimeWhenDone, double TimeWhenRepeats)
{
    /// <summary>The bytes of one tracker (<c>CContractTracker::UnPack</c> needs 0x1C).</summary>
    public const int Size = 28;
}

/// <summary>
/// GameEvent 0x0314 SendClientContractTrackerTable (quest page e1): every contract the player holds, sent at world entry (docs/protocol.md section 4, row 14). ACE writes a
/// PackableHashTable header (u16 count, u16 buckets: <c>PackableHashTable.WriteHeader</c>, <c>Network/Structure/PackableHashTable.cs</c> 14-18) with 32 buckets, then per contract the
/// u32 key and the tracker (<c>WorldObjects/Managers/ContractManager.cs</c> 255-271, @95ef426d). Retail's <c>CContractTrackerTable::UnPack</c> (11.6096 0x005D2040) and its hash table's unpack
/// (<c>PackableHashTable&lt;unsigned long,CContractTracker&gt;::UnPack</c>, 11.4186 0x00498410) read the header as one u32 (the count in the low half), accepts no buckets only with no entries, and refuses
/// a duplicate key.
/// </summary>
/// <param name="Buckets">The bucket count as sent (ACE: 32).</param>
/// <param name="Entries">The trackers in wire order, each with the key it was sent under.</param>
public sealed record ContractTrackerTableMsg(ushort Buckets, ImmutableArray<(uint Key, ContractTrackerDesc Tracker)> Entries);

/// <summary>
/// GameEvent 0x0315 SendClientContractTracker (quest page e1): one tracker added, changed or (with <see cref="DeleteContract"/>) removed. ACE writes the tracker, then
/// <c>Convert.ToUInt32(DeleteContract)</c> and <c>Convert.ToUInt32(SetAsDisplayContract)</c> (<c>GameEventSendClientContractTracker.cs</c> 13-15, @95ef426d): after an AddContract emote,
/// after a quest flag a contract watches changes, and with the delete flag after an abandon (GameAction 0x0316) or an erase. Retail's handler is
/// <c>ClientUISystem::Handle_Social__SendClientContractTracker</c> (11.6096 0x005654F0).
/// </summary>
/// <param name="Tracker">The tracker.</param>
/// <param name="DeleteContract">The delete word (non-zero: the contract leaves the table).</param>
/// <param name="SetAsDisplayContract">The display word (non-zero: retail's <c>CPlayerSystem::SetDisplayContractTracker</c>, 11.6096 0x0055EB30, raises a notice; ACE never sets it).</param>
public readonly record struct ContractTrackerEvent(ContractTrackerDesc Tracker, uint DeleteContract, uint SetAsDisplayContract)
{
    /// <summary>True when the tracker leaves the table.</summary>
    public bool Delete => DeleteContract != 0;

    /// <summary>True when the server asks the client to display the tracker.</summary>
    public bool SetAsDisplay => SetAsDisplayContract != 0;
}
