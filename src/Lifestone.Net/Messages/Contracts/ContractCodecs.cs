using System.Collections.Immutable;
using Lifestone.Net.Packets;
using Lifestone.Net.Wire;

namespace Lifestone.Net.Messages;

/// <summary>
/// The contract tracker messages of the quest page (quest page e1, docs/retail-ui.md section 23.14.1), laid out as ACE writes and reads them (@95ef426d): GameEvent 0x0314
/// SendClientContractTrackerTable (<see cref="ContractTrackerTableMsg"/>), GameEvent 0x0315 SendClientContractTracker (<see cref="ContractTrackerEvent"/>) and GameAction 0x0316
/// AbandonContract. Every parser reads the whole F7B0 message, reads every byte and says why it refused.
/// </summary>
internal static class ContractCodecs
{
    /// <summary>0x0314 SendClientContractTrackerTable: the hash table's u16 count and u16 buckets, then count x (u32 key, tracker).</summary>
    public static bool TryParseTrackerTable(ReadOnlySpan<byte> message, out ContractTrackerTableMsg table, out string reason)
    {
        table = null!;
        if (!Begin(message, out var reader, out reason))
        {
            return false;
        }

        if (!reader.TryReadU16(out var count) || !reader.TryReadU16(out var buckets))
        {
            reason = $"the hash table header is cut short at offset {reader.Position}";
            return false;
        }

        if (buckets == 0 && count != 0)
        {
            reason = $"{count} trackers in a table of no buckets (retail's unpack accepts no buckets only with no entries)";
            return false;
        }

        if (count > reader.Remaining / (4 + ContractTrackerDesc.Size))
        {
            reason = $"{count} trackers cannot fit in the {reader.Remaining} bytes left (offset {reader.Position})";
            return false;
        }

        var entries = ImmutableArray.CreateBuilder<(uint Key, ContractTrackerDesc Tracker)>(count);
        var keys = new HashSet<uint>(count);
        for (var i = 0; i < count; i++)
        {
            if (!reader.TryReadU32(out var key) || !TryReadTracker(ref reader, out var tracker))
            {
                reason = $"tracker {i} of {count} is cut short at offset {reader.Position}";
                return false;
            }

            if (!keys.Add(key))
            {
                reason = $"the key {key} appears twice (tracker {i} of {count}; retail's hash table refuses the duplicate and the unpack fails)";
                return false;
            }

            entries.Add((key, tracker));
        }

        if (!reader.IsAtEnd)
        {
            reason = $"{reader.Remaining} unread bytes after the trackers (offset {reader.Position})";
            return false;
        }

        table = new ContractTrackerTableMsg(buckets, entries.MoveToImmutable());
        return true;
    }

    /// <summary>0x0315 SendClientContractTracker: the tracker, then u32 delete and u32 set as display.</summary>
    public static bool TryParseTracker(ReadOnlySpan<byte> message, out ContractTrackerEvent tracker, out string reason)
    {
        tracker = default;
        if (!Begin(message, out var reader, out reason))
        {
            return false;
        }

        if (!TryReadTracker(ref reader, out var desc))
        {
            reason = $"the tracker is cut short at offset {reader.Position}";
            return false;
        }

        if (!reader.TryReadU32(out var delete) || !reader.TryReadU32(out var display))
        {
            reason = $"the delete and display words are cut short at offset {reader.Position}";
            return false;
        }

        if (!reader.IsAtEnd)
        {
            reason = $"{reader.Remaining} unread bytes after the display word (offset {reader.Position})";
            return false;
        }

        tracker = new ContractTrackerEvent(desc, delete, display);
        return true;
    }

    /// <summary>
    /// Writes F7B1 {<paramref name="sequence"/>, 0x0316, <paramref name="contractId"/>}: retail's <c>CM_Social::Event_AbandonContract</c> (11.6096 0x006A6450) packs the order header, the
    /// type and the id; ACE's <c>GameActionAbandonContract.Handle</c> reads one <c>ReadUInt32</c> (<c>Network/GameAction/Actions/GameActionAbandonContract.cs</c> 16, @95ef426d).
    /// </summary>
    public static void WriteAbandonContract(PacketWriter writer, uint sequence, uint contractId)
    {
        GameActionEnvelope.WriteHeader(writer, sequence, GameActionTypes.AbandonContract);
        writer.WriteUInt32(contractId);
    }

    /// <summary><c>CContractTracker::UnPack</c> (11.6096 0x0059A1E0): version, id, stage, then the two times as doubles.</summary>
    private static bool TryReadTracker(ref WireReader reader, out ContractTrackerDesc tracker)
    {
        tracker = default;
        if (!reader.TryReadU32(out var version)
            || !reader.TryReadU32(out var id)
            || !reader.TryReadU32(out var stage)
            || !reader.TryReadF64(out var done)
            || !reader.TryReadF64(out var repeats))
        {
            return false;
        }

        tracker = new ContractTrackerDesc(version, id, stage, done, repeats);
        return true;
    }

    private static bool Begin(ReadOnlySpan<byte> message, out WireReader reader, out string reason)
    {
        if (message.Length < GameEventEnvelope.HeaderSize)
        {
            reader = default;
            reason = "shorter than the GameEvent envelope";
            return false;
        }

        reader = new WireReader(message, GameEventEnvelope.HeaderSize);
        reason = string.Empty;
        return true;
    }
}
