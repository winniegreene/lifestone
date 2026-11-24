using System.Collections.Immutable;
using Lifestone.Net.Packets;
using Lifestone.Net.Wire;

namespace Lifestone.Net.Messages;

/// <summary>
/// The social page's fellowship and friends messages (retail-gap S08; docs/protocol.md section 5.8), laid out as ACE writes and reads them (@95ef426d) and as retail's <c>CM_Fellowship</c> and
/// <c>CM_Social</c> pack and unpack them. Every parser reads the whole F7B0 message, reads every byte and says why it refused.
/// </summary>
internal static class SocialCodecs
{
    /// <summary>The smallest fellows-table entry: the key, the fellow's ten words and an empty name's length.</summary>
    private const int MinimumFellowEntrySize = sizeof(uint) + FellowDesc.FixedSize + sizeof(ushort);

    /// <summary>
    /// 0x02BE FellowshipFullUpdate: the fellows table (u16 count, u16 buckets, count x {u32 key, fellow}), String16L name, u32 leader, u32 share XP, u32 even split, u32 open, u32 locked, the departed
    /// table (u16 count, u16 buckets, count x {u32 guid, i32 time}) and, as ACE writes it, the lock table (u16 count, u16 buckets, count x {String16L, five u32}). <c>Fellowship::UnPack</c> (11.6096
    /// 0x005BA630) reads up to the departed table; the lock table is accepted present or absent.
    /// </summary>
    public static bool TryParseFullUpdate(ReadOnlySpan<byte> message, out FellowshipFullUpdateMsg update, out string reason)
    {
        update = null!;
        if (!Begin(message, out var reader, out reason))
        {
            return false;
        }

        if (!reader.TryReadU16(out var count) || !reader.TryReadU16(out var buckets))
        {
            reason = $"the fellows table header is cut short at offset {reader.Position}";
            return false;
        }

        if (buckets == 0 && count != 0)
        {
            reason = $"{count} fellows in a table of no buckets (retail's unpack accepts no buckets only with no entries)";
            return false;
        }

        if (count > reader.Remaining / MinimumFellowEntrySize)
        {
            reason = $"{count} fellows cannot fit in the {reader.Remaining} bytes left (offset {reader.Position})";
            return false;
        }

        var fellows = ImmutableArray.CreateBuilder<(uint, FellowDesc)>(count);
        var keys = new HashSet<uint>(count);
        for (var i = 0; i < count; i++)
        {
            if (!reader.TryReadU32(out var key) || !TryReadFellow(ref reader, out var fellow))
            {
                reason = $"fellow {i} of {count} is cut short at offset {reader.Position}";
                return false;
            }

            if (!keys.Add(key))
            {
                reason = $"the fellow {key:X8} appears twice (fellow {i} of {count}; retail's hash table refuses the duplicate and the unpack fails)";
                return false;
            }

            fellows.Add((key, fellow));
        }

        if (!reader.TryReadString16L(out var name))
        {
            reason = $"the fellowship's name is cut short at offset {reader.Position}";
            return false;
        }

        if (!reader.TryReadU32(out var leader)
            || !reader.TryReadU32(out var shareXp)
            || !reader.TryReadU32(out var evenSplit)
            || !reader.TryReadU32(out var open)
            || !reader.TryReadU32(out var locked))
        {
            reason = $"the leader and the four flags are cut short at offset {reader.Position}";
            return false;
        }

        if (!reader.TryReadU16(out var departedCount) || !reader.TryReadU16(out var departedBuckets))
        {
            reason = $"the departed table header is cut short at offset {reader.Position}";
            return false;
        }

        if (departedBuckets == 0 && departedCount != 0)
        {
            reason = $"{departedCount} departed fellows in a table of no buckets";
            return false;
        }

        if (departedCount > reader.Remaining / 8)
        {
            reason = $"{departedCount} departed fellows cannot fit in the {reader.Remaining} bytes left (offset {reader.Position})";
            return false;
        }

        var departed = ImmutableArray.CreateBuilder<(uint, int)>(departedCount);
        for (var i = 0; i < departedCount; i++)
        {
            if (!reader.TryReadU32(out var guid) || !reader.TryReadI32(out var time))
            {
                reason = $"departed fellow {i} of {departedCount} is cut short at offset {reader.Position}";
                return false;
            }

            departed.Add((guid, time));
        }

        var locks = ImmutableArray<FellowshipLockDesc>.Empty;
        var hasLocks = false;
        if (!reader.IsAtEnd)
        {
            if (!TryReadLocks(ref reader, out locks, out reason))
            {
                return false;
            }

            hasLocks = true;
        }

        if (!reader.IsAtEnd)
        {
            reason = $"{reader.Remaining} unread bytes after the lock table (offset {reader.Position})";
            return false;
        }

        update = new FellowshipFullUpdateMsg(buckets, fellows.MoveToImmutable(), name, leader, shareXp, evenSplit, open, locked, departed.MoveToImmutable(), hasLocks, locks);
        return true;
    }

    /// <summary>0x02C0 FellowshipUpdateFellow: u32 guid, the fellow, u32 update type.</summary>
    public static bool TryParseUpdateFellow(ReadOnlySpan<byte> message, out FellowshipUpdateFellowEvent update, out string reason)
    {
        update = default;
        if (!Begin(message, out var reader, out reason))
        {
            return false;
        }

        if (!reader.TryReadU32(out var guid) || !TryReadFellow(ref reader, out var fellow) || !reader.TryReadU32(out var type))
        {
            reason = $"the fellow is cut short at offset {reader.Position}";
            return false;
        }

        if (!reader.IsAtEnd)
        {
            reason = $"{reader.Remaining} unread bytes after the update type (offset {reader.Position})";
            return false;
        }

        update = new FellowshipUpdateFellowEvent(guid, fellow, type);
        return true;
    }

    /// <summary>0x00A3 FellowshipQuit and 0x00A4 FellowshipDismiss: one u32 guid.</summary>
    public static bool TryParseMember(ReadOnlySpan<byte> message, out FellowshipMemberEvent member, out string reason)
    {
        member = default;
        if (!Begin(message, out var reader, out reason))
        {
            return false;
        }

        if (!reader.TryReadU32(out var guid) || !reader.IsAtEnd)
        {
            reason = "not exactly one u32 guid";
            return false;
        }

        member = new FellowshipMemberEvent(guid);
        return true;
    }

    /// <summary>0x02BF FellowshipDisband: no payload.</summary>
    public static bool TryParseEmpty(ReadOnlySpan<byte> message, out string reason)
    {
        if (!Begin(message, out var reader, out reason))
        {
            return false;
        }

        if (!reader.IsAtEnd)
        {
            reason = $"{reader.Remaining} bytes where none are expected";
            return false;
        }

        return true;
    }

    /// <summary>
    /// 0x01C9 FellowUpdateDone and 0x01CA FellowStatsDone: ACE writes nothing after the header; retail's <c>DispatchUI_FellowUpdateDone</c> (11.6096 0x006A6E70) and <c>..StatsDone</c> (0x006A6E40)
    /// read one word. Accepted empty or with one word.
    /// </summary>
    public static bool TryParseUpdateDone(ReadOnlySpan<byte> message, out uint? word, out string reason)
    {
        word = null;
        if (!Begin(message, out var reader, out reason))
        {
            return false;
        }

        if (reader.IsAtEnd)
        {
            return true;
        }

        if (!reader.TryReadU32(out var value) || !reader.IsAtEnd)
        {
            reason = "neither empty nor exactly one u32";
            return false;
        }

        word = value;
        return true;
    }

    /// <summary>F7B1 0x00A2 FellowshipCreate {String16L name, u32 share XP}: <c>CM_Fellowship::Event_Create</c> (11.6096 0x006A7700); ACE <c>GameActionFellowshipCreate.Handle</c> reads a string and a u32.</summary>
    public static void WriteCreate(PacketWriter writer, uint sequence, string name, bool shareXp)
    {
        GameActionEnvelope.WriteHeader(writer, sequence, GameActionTypes.FellowshipCreate);
        writer.WriteString16L(name);
        writer.WriteUInt32(shareXp ? 1u : 0u);
    }

    /// <summary>F7B1 0x00A3 FellowshipQuit {u32 disband}: <c>Event_Quit</c> (11.6096 0x006A7140); ACE reads one u32 (non-zero disbands).</summary>
    public static void WriteQuit(PacketWriter writer, uint sequence, bool disband) => WriteWord(writer, sequence, GameActionTypes.FellowshipQuit, disband ? 1u : 0u);

    /// <summary>F7B1 0x00A4 FellowshipDismiss {u32 guid}: <c>Event_Dismiss</c> (11.6096 0x006A7070).</summary>
    public static void WriteDismiss(PacketWriter writer, uint sequence, uint guid) => WriteWord(writer, sequence, GameActionTypes.FellowshipDismiss, guid);

    /// <summary>F7B1 0x00A5 FellowshipRecruit {u32 guid}: <c>Event_Recruit</c> (11.6096 0x006A7210).</summary>
    public static void WriteRecruit(PacketWriter writer, uint sequence, uint guid) => WriteWord(writer, sequence, GameActionTypes.FellowshipRecruit, guid);

    /// <summary>F7B1 0x00A6 FellowshipUpdateRequest {u32 panel open}: <c>Event_UpdateRequest</c> (11.6096 0x006A72E0).</summary>
    public static void WriteUpdateRequest(PacketWriter writer, uint sequence, bool panelOpen) => WriteWord(writer, sequence, GameActionTypes.FellowshipUpdateRequest, panelOpen ? 1u : 0u);

    /// <summary>F7B1 0x0290 FellowshipAssignNewLeader {u32 guid}: <c>Event_AssignNewLeader</c> (11.6096 0x006A6ED0).</summary>
    public static void WriteAssignNewLeader(PacketWriter writer, uint sequence, uint guid) => WriteWord(writer, sequence, GameActionTypes.FellowshipAssignNewLeader, guid);

    /// <summary>F7B1 0x0291 FellowshipChangeOpenness {u32 open}: <c>Event_ChangeFellowOpeness</c> (11.6096 0x006A6FA0).</summary>
    public static void WriteChangeOpenness(PacketWriter writer, uint sequence, bool open) => WriteWord(writer, sequence, GameActionTypes.FellowshipChangeOpenness, open ? 1u : 0u);

    /// <summary>F7B1 0x0018 AddFriend {String16L name}: <c>CM_Social::Event_AddFriend</c> (11.6096 0x006A6B70); ACE <c>GameActionAddFriend.Handle</c> reads a string (and trims it).</summary>
    public static void WriteAddFriend(PacketWriter writer, uint sequence, string name)
    {
        GameActionEnvelope.WriteHeader(writer, sequence, GameActionTypes.AddFriend);
        writer.WriteString16L(name);
    }

    /// <summary>F7B1 0x0017 RemoveFriend {u32 id}: <c>CM_Social::Event_RemoveFriend</c> (11.6096 0x006A65B0).</summary>
    public static void WriteRemoveFriend(PacketWriter writer, uint sequence, uint friendId) => WriteWord(writer, sequence, GameActionTypes.RemoveFriend, friendId);

    /// <summary>F7B1 0x0025 RemoveAllFriends (no payload): <c>CM_Social::Event_ClearFriends</c> (11.6096 0x006A6520).</summary>
    public static void WriteRemoveAllFriends(PacketWriter writer, uint sequence) => GameActionEnvelope.WriteHeader(writer, sequence, GameActionTypes.RemoveAllFriends);

    /// <summary>
    /// The top-level message 0xF7CD {u32 command, String16L player}: <c>Proto_UI::SendFriendsCommand</c> (11.6096 0x00547810) on the control queue, which <c>/friends old</c> sends as command 0 with an
    /// empty name. ACE's <c>FriendsOldHandler</c> reads nothing of it and answers "That command is not used in the emulator.".
    /// </summary>
    public static void WriteFriendsOld(PacketWriter writer, uint command, string player)
    {
        writer.WriteUInt32(MessageOpcodes.FriendsOld);
        writer.WriteUInt32(command);
        writer.WriteString16L(player);
    }

    private static void WriteWord(PacketWriter writer, uint sequence, uint type, uint word)
    {
        GameActionEnvelope.WriteHeader(writer, sequence, type);
        writer.WriteUInt32(word);
    }

    /// <summary><c>Fellow::UnPack</c> (11.6096 0x005BAC10): ten words, then the name.</summary>
    private static bool TryReadFellow(ref WireReader reader, out FellowDesc fellow)
    {
        fellow = default;
        if (!reader.TryReadU32(out var cp)
            || !reader.TryReadU32(out var lum)
            || !reader.TryReadU32(out var level)
            || !reader.TryReadU32(out var maxHealth)
            || !reader.TryReadU32(out var maxStamina)
            || !reader.TryReadU32(out var maxMana)
            || !reader.TryReadU32(out var curHealth)
            || !reader.TryReadU32(out var curStamina)
            || !reader.TryReadU32(out var curMana)
            || !reader.TryReadU32(out var shareLoot)
            || !reader.TryReadString16L(out var name))
        {
            return false;
        }

        fellow = new FellowDesc(cp, lum, level, maxHealth, maxStamina, maxMana, curHealth, curStamina, curMana, shareLoot, name);
        return true;
    }

    /// <summary>ACE's <c>FellowshipLockDataExtensions.Write</c>: u16 count, u16 buckets (32), count x {String16L name, five u32}.</summary>
    private static bool TryReadLocks(ref WireReader reader, out ImmutableArray<FellowshipLockDesc> locks, out string reason)
    {
        locks = [];
        reason = string.Empty;
        if (!reader.TryReadU16(out var count) || !reader.TryReadU16(out var buckets))
        {
            reason = $"{reader.Remaining} bytes after the departed table that are not a lock table header (offset {reader.Position})";
            return false;
        }

        if (buckets == 0 && count != 0)
        {
            reason = $"{count} fellowship locks in a table of no buckets";
            return false;
        }

        if (count > reader.Remaining / (sizeof(ushort) + (5 * sizeof(uint))))
        {
            reason = $"{count} fellowship locks cannot fit in the {reader.Remaining} bytes left (offset {reader.Position})";
            return false;
        }

        var builder = ImmutableArray.CreateBuilder<FellowshipLockDesc>(count);
        for (var i = 0; i < count; i++)
        {
            if (!reader.TryReadString16L(out var name)
                || !reader.TryReadU32(out var u1)
                || !reader.TryReadU32(out var u2)
                || !reader.TryReadU32(out var u3)
                || !reader.TryReadU32(out var stamp)
                || !reader.TryReadU32(out var sequence))
            {
                reason = $"fellowship lock {i} of {count} is cut short at offset {reader.Position}";
                return false;
            }

            builder.Add(new FellowshipLockDesc(name, u1, u2, u3, stamp, sequence));
        }

        locks = builder.MoveToImmutable();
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
