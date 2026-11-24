using System.Collections.Immutable;
using Lifestone.Net.Types;
using Lifestone.Net.Wire;

namespace Lifestone.Net.Messages;

/// <summary>
/// Retail-gap S07 (allegiance): the allegiance game events, laid out as ACE writes them (<c>Network/GameEvent/Events/GameEventAllegiance*.cs</c>,
/// <c>Network/Structure/Allegiance{Profile,Hierarchy,Data}.cs</c>) and read with retail's version gates (<c>AllegianceProfile::UnPack</c> 11.6096 0x005B7C80,
/// <c>AllegianceHierarchy::UnPack</c> 0x005B8660, <c>AllegianceData::UnPack</c> 0x005B7940). Every parser reads the whole F7B0 message, reads every byte and
/// says why it refused.
/// </summary>
/// <remarks>
/// Retail keeps a partial profile: <c>UIQueueManager::ProcessNetBlobData</c>'s 0x0020 case (0x0055BCD0) ignores the unpack's result and applies what was read
/// before a failed record. These parsers refuse a short or over-long message instead, as the house codecs do; the two differ only on bytes ACE never writes,
/// so there is no flag (docs/retail-ui.md section 23.18.1). The allegiance tab's busy wait ends with its request's handle when a refused message never arrives.
/// </remarks>
internal static class AllegianceCodecs
{
    /// <summary>Retail refuses a record unless at least this many bytes remain before it is read (<c>AllegianceData::UnPack</c>, 11.6096 0x005B7940).</summary>
    internal const int MinimumRecordSize = 0x20;

    /// <summary>0x0020 AllegianceUpdate.</summary>
    public static bool TryParseAllegianceUpdate(ReadOnlySpan<byte> message, out AllegianceUpdateMsg update, out string reason)
    {
        update = null!;
        if (!Begin(message, out var reader, out reason))
        {
            return false;
        }

        if (!reader.TryReadU32(out var rank))
        {
            reason = $"the rank is cut short at offset {reader.Position}";
            return false;
        }

        if (!TryReadProfile(ref reader, out var profile, out reason))
        {
            return false;
        }

        if (!reader.IsAtEnd)
        {
            reason = $"{reader.Remaining} unread bytes after the profile (offset {reader.Position})";
            return false;
        }

        update = new AllegianceUpdateMsg(rank, profile);
        return true;
    }

    /// <summary>0x027C AllegianceInfoResponse.</summary>
    public static bool TryParseAllegianceInfoResponse(ReadOnlySpan<byte> message, out AllegianceInfoResponseMsg response, out string reason)
    {
        response = null!;
        if (!Begin(message, out var reader, out reason))
        {
            return false;
        }

        if (!reader.TryReadU32(out var target))
        {
            reason = $"the target is cut short at offset {reader.Position}";
            return false;
        }

        if (!TryReadProfile(ref reader, out var profile, out reason))
        {
            return false;
        }

        if (!reader.IsAtEnd)
        {
            reason = $"{reader.Remaining} unread bytes after the profile (offset {reader.Position})";
            return false;
        }

        response = new AllegianceInfoResponseMsg(target, profile);
        return true;
    }

    /// <summary>0x027A AllegianceLoginNotificationEvent {u32 member, u32 logged in}.</summary>
    public static bool TryParseLoginNotification(ReadOnlySpan<byte> message, out AllegianceLoginNotificationEvent notice)
    {
        notice = default;
        if (message.Length < GameEventEnvelope.HeaderSize)
        {
            return false;
        }

        var reader = new WireReader(message, GameEventEnvelope.HeaderSize);
        if (!reader.TryReadU32(out var member) || !reader.TryReadU32(out var loggedIn) || !reader.IsAtEnd)
        {
            return false;
        }

        notice = new AllegianceLoginNotificationEvent(member, loggedIn != 0);
        return true;
    }

    /// <summary>0x0003 AllegianceUpdateAborted {u32 error}.</summary>
    public static bool TryParseUpdateAborted(ReadOnlySpan<byte> message, out AllegianceUpdateAbortedEvent aborted)
    {
        aborted = default;
        if (!TryReadOneWord(message, out var word))
        {
            return false;
        }

        aborted = new AllegianceUpdateAbortedEvent(word);
        return true;
    }

    /// <summary>0x01C8 AllegianceAllegianceUpdateDone {u32 error}.</summary>
    public static bool TryParseUpdateDone(ReadOnlySpan<byte> message, out AllegianceUpdateDoneEvent done)
    {
        done = default;
        if (!TryReadOneWord(message, out var word))
        {
            return false;
        }

        done = new AllegianceUpdateDoneEvent(word);
        return true;
    }

    /// <summary><c>AllegianceProfile::UnPack</c> (11.6096 0x005B7C80): the two counts, then the hierarchy.</summary>
    internal static bool TryReadProfile(ref WireReader reader, out AllegianceProfileMsg profile, out string reason)
    {
        profile = null!;
        if (!reader.TryReadU32(out var totalMembers) || !reader.TryReadU32(out var totalVassals))
        {
            reason = $"the profile's counts are cut short at offset {reader.Position}";
            return false;
        }

        if (!TryReadHierarchy(ref reader, out var hierarchy, out reason))
        {
            return false;
        }

        profile = new AllegianceProfileMsg(totalMembers, totalVassals, hierarchy);
        return true;
    }

    // AllegianceHierarchy::UnPack (11.6096 0x005B8660): the u32 (version << 16 | record count), then each field its version gates, then the records.
    private static bool TryReadHierarchy(ref WireReader reader, out AllegianceHierarchyMsg hierarchy, out string reason)
    {
        hierarchy = null!;
        if (!reader.TryReadU16(out var recordCount) || !reader.TryReadU16(out var version))
        {
            reason = $"the hierarchy's header is cut short at offset {reader.Position}";
            return false;
        }

        var officers = ImmutableArray<(uint Guid, uint Level)>.Empty;
        ushort buckets = 0;
        if (version >= 6)
        {
            if (!reader.TryReadCount16(8, out var count) || !reader.TryReadU16(out buckets))
            {
                reason = $"the officers' table header is cut short or too large at offset {reader.Position}";
                return false;
            }

            var builder = ImmutableArray.CreateBuilder<(uint Guid, uint Level)>(count);
            for (var i = 0; i < count; i++)
            {
                reader.TryReadU32(out var guid);
                reader.TryReadU32(out var level);
                builder.Add((guid, level));
            }

            officers = builder.MoveToImmutable();
        }
        else if (version >= 1 && reader.Remaining >= 4)
        {
            // Versions 1 to 5 carry one older word in the officers' place, skipped when it is there.
            reader.TrySkip(4);
        }

        var titles = ImmutableArray<string>.Empty;
        if (version >= 9)
        {
            if (!reader.TryReadCount(4, out var count))
            {
                reason = $"the officer titles' count is cut short or too large at offset {reader.Position}";
                return false;
            }

            var builder = ImmutableArray.CreateBuilder<string>(count);
            for (var i = 0; i < count; i++)
            {
                if (!reader.TryReadString16L(out var title))
                {
                    reason = $"officer title {i} of {count} is cut short at offset {reader.Position}";
                    return false;
                }

                builder.Add(title);
            }

            titles = builder.MoveToImmutable();
        }

        uint monarchTime = 0, monarchToday = 0, spokesTime = 0, spokesToday = 0, chatRoom = 0, nameSet = 0, locked = 0, approved = 0;
        string motd = string.Empty, motdBy = string.Empty, name = string.Empty;
        AcPosition bindpoint = default;
        if (version >= 2
            && (!reader.TryReadU32(out monarchTime) || !reader.TryReadU32(out monarchToday) || !reader.TryReadU32(out spokesTime) || !reader.TryReadU32(out spokesToday)))
        {
            reason = $"the broadcast words are cut short at offset {reader.Position}";
            return false;
        }

        if (version >= 3 && (!reader.TryReadString16L(out motd) || !reader.TryReadString16L(out motdBy)))
        {
            reason = $"the message of the day is cut short at offset {reader.Position}";
            return false;
        }

        if (version >= 4 && !reader.TryReadU32(out chatRoom))
        {
            reason = $"the chat room is cut short at offset {reader.Position}";
            return false;
        }

        if (version >= 7 && !PositionCodec.TryRead(ref reader, out bindpoint))
        {
            reason = $"the bind point is cut short at offset {reader.Position}";
            return false;
        }

        if (version >= 8 && (!reader.TryReadString16L(out name) || !reader.TryReadU32(out nameSet)))
        {
            reason = $"the allegiance name is cut short at offset {reader.Position}";
            return false;
        }

        if (version >= 10 && !reader.TryReadU32(out locked))
        {
            reason = $"the lock word is cut short at offset {reader.Position}";
            return false;
        }

        if (version >= 11 && !reader.TryReadU32(out approved))
        {
            reason = $"the approved vassal is cut short at offset {reader.Position}";
            return false;
        }

        var nodes = ImmutableArray.CreateBuilder<AllegianceNodeRecord>(Math.Min((int)recordCount, reader.Remaining / MinimumRecordSize + 1));
        for (var i = 0; i < recordCount; i++)
        {
            uint parent = 0;
            if (i > 0 && !reader.TryReadU32(out parent))
            {
                reason = $"record {i} of {recordCount}'s parent is cut short at offset {reader.Position}";
                return false;
            }

            if (!TryReadRecord(ref reader, out var record))
            {
                reason = $"record {i} of {recordCount} is cut short at offset {reader.Position}";
                return false;
            }

            nodes.Add(new AllegianceNodeRecord(parent, record));
        }

        hierarchy = new AllegianceHierarchyMsg(version, officers, buckets, titles, monarchTime, monarchToday, spokesTime, spokesToday, motd, motdBy, chatRoom, bindpoint, name, nameSet, locked, approved, nodes.ToImmutable());
        reason = string.Empty;
        return true;
    }

    // AllegianceData::UnPack (11.6096 0x005B7940).
    private static bool TryReadRecord(ref WireReader reader, out AllegianceRecord record)
    {
        record = null!;
        if (reader.Remaining < MinimumRecordSize)
        {
            return false;
        }

        reader.TryReadU32(out var id);
        reader.TryReadU32(out var cached);
        reader.TryReadU32(out var tithed);
        reader.TryReadU32(out var bits);
        reader.TryReadU8(out var gender);
        reader.TryReadU8(out var heritage);
        reader.TryReadU16(out var rank);
        uint? level = null;
        if ((bits & AllegianceRecord.HasPackedLevelBit) != 0)
        {
            reader.TryReadU32(out var packed);
            level = packed;
        }
        else
        {
            bits |= AllegianceRecord.MayPassupExperienceBit;
        }

        if (!reader.TryReadU16(out var loyalty) || !reader.TryReadU16(out var leadership))
        {
            return false;
        }

        uint online, age = 0;
        if ((bits & AllegianceRecord.HasAllegianceAgeBit) != 0)
        {
            if (!reader.TryReadU32(out online) || !reader.TryReadU32(out age))
            {
                return false;
            }
        }
        else
        {
            if (!reader.TryReadF64(out var time))
            {
                return false;
            }

            // Retail truncates the f64 to a u32.
            online = time is > 0 and < uint.MaxValue ? (uint)time : 0;
        }

        if (!reader.TryReadString16L(out var name))
        {
            return false;
        }

        record = new AllegianceRecord(id, cached, tithed, bits, gender, heritage, rank, level, loyalty, leadership, online, age, name);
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

    private static bool TryReadOneWord(ReadOnlySpan<byte> message, out uint word)
    {
        word = 0;
        if (message.Length < GameEventEnvelope.HeaderSize)
        {
            return false;
        }

        var reader = new WireReader(message, GameEventEnvelope.HeaderSize);
        return reader.TryReadU32(out word) && reader.IsAtEnd;
    }
}
