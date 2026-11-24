using System.Collections.Immutable;
using Lifestone.Net.Wire;

namespace Lifestone.Net.Messages;

/// <summary>GameEvent 0x0147 ChannelBroadcast: a group channel's line (an empty sender is the speaker's own echo).</summary>
/// <param name="Channel">The channel id (ACE <c>Channel</c>; retail <c>ChannelSystem::GetChannelName</c>, 11.6096 0x005D0D20).</param>
/// <param name="Sender">The speaker's name, or empty for the player's own line.</param>
/// <param name="Text">The text.</param>
public sealed record ChannelBroadcastEvent(uint Channel, string Sender, string Text);

/// <summary>GameEvent 0x01C3 QueryAgeResponse: the target's name (empty for the player) and the age text.</summary>
/// <param name="Target">The target's name, empty for the player.</param>
/// <param name="Age">ACE's age text (<c>Player.CalculateAgeMessage</c>).</param>
public sealed record QueryAgeResponseEvent(string Target, string Age);

/// <summary>A SquelchInfo: the type mask words (retail's 128-bit <c>vlong</c>, word 0 types 0-31), the name and the account flag.</summary>
/// <param name="Masks">The mask words (ACE sends four copies of one mask for a character, 0 or 1 for the globals).</param>
/// <param name="Name">The squelched character's name.</param>
/// <param name="Account">True for an account squelch.</param>
public sealed record SquelchInfoWire(ImmutableArray<uint> Masks, string Name, bool Account);

/// <summary>GameEvent 0x01F4 SetSquelchDB: the account names, the characters and the globals.</summary>
/// <param name="Accounts">The account hash (name, guid); ACE always sends it empty.</param>
/// <param name="Characters">The character hash (guid, info) in the wire's order.</param>
/// <param name="Globals">The global filters.</param>
public sealed record SquelchDbEvent(ImmutableArray<(string Name, uint Guid)> Accounts, ImmutableArray<(uint Guid, SquelchInfoWire Info)> Characters, SquelchInfoWire Globals);

/// <summary>
/// The chat events of S05 chat-commands (docs/retail-ui.md section 21.2), each the payload of an F7B0 envelope, read as ACE writes them: 0x0147 ChannelBroadcast (<c>GameEventChannelBroadcast</c>:
/// u32, String16L, String16L), 0x01C3 QueryAgeResponse (<c>GameEventQueryAgeResponse</c>: two String16L), 0x01F4 SetSquelchDB (<c>SquelchDBExtensions.Write</c>: a PackableHashTable of
/// {String16L, u32}, one of {u32, SquelchInfo}, then a SquelchInfo; <c>PackableHashTable.WriteHeader</c> is u16 count, u16 buckets; <c>SquelchInfoExtensions.Write</c> is i32 count, that many u32, a
/// String16L, a u32 account flag). Retail's readers: <c>Handle_Communication__ChannelBroadcast</c> (11.6096 0x00571960), <c>Handle_Character__QueryAgeResponse</c> (11.6096 0x00571FA0),
/// <c>Handle_Communication__SetSquelchDB</c> (11.6096 0x0056F940). Each parser takes the whole F7B0 message and accepts it only when every byte was read.
/// </summary>
public static class ChatEventCodecs
{
    /// <summary>The most entries a squelch hash may hold before the message is malformed (Lifestone's bound; ACE writes the count as a u16).</summary>
    public const int MaxSquelchEntries = 1024;

    /// <summary>The most mask words a SquelchInfo may hold (retail's mask is 128 bits: four words).</summary>
    public const int MaxMaskWords = 16;

    /// <summary>0x0147 ChannelBroadcast.</summary>
    public static bool TryParseChannelBroadcast(ReadOnlySpan<byte> message, out ChannelBroadcastEvent? broadcast)
    {
        broadcast = null;
        var reader = new WireReader(message, GameEventEnvelope.HeaderSize);
        if (!reader.TryReadU32(out var channel) || !reader.TryReadString16L(out var sender) || !reader.TryReadString16L(out var text) || !reader.IsAtEnd)
        {
            return false;
        }

        broadcast = new ChannelBroadcastEvent(channel, sender, text);
        return true;
    }

    /// <summary>0x01C3 QueryAgeResponse.</summary>
    public static bool TryParseQueryAgeResponse(ReadOnlySpan<byte> message, out QueryAgeResponseEvent? answer)
    {
        answer = null;
        var reader = new WireReader(message, GameEventEnvelope.HeaderSize);
        if (!reader.TryReadString16L(out var target) || !reader.TryReadString16L(out var age) || !reader.IsAtEnd)
        {
            return false;
        }

        answer = new QueryAgeResponseEvent(target, age);
        return true;
    }

    /// <summary>0x01F4 SetSquelchDB.</summary>
    public static bool TryParseSquelchDb(ReadOnlySpan<byte> message, out SquelchDbEvent? db)
    {
        db = null;
        var reader = new WireReader(message, GameEventEnvelope.HeaderSize);
        if (!reader.TryReadU16(out var accountCount) || !reader.TryReadU16(out _) || accountCount > MaxSquelchEntries)
        {
            return false;
        }

        var accounts = ImmutableArray.CreateBuilder<(string, uint)>(accountCount);
        for (var i = 0; i < accountCount; i++)
        {
            if (!reader.TryReadString16L(out var name) || !reader.TryReadU32(out var guid))
            {
                return false;
            }

            accounts.Add((name, guid));
        }

        if (!reader.TryReadU16(out var characterCount) || !reader.TryReadU16(out _) || characterCount > MaxSquelchEntries)
        {
            return false;
        }

        var characters = ImmutableArray.CreateBuilder<(uint, SquelchInfoWire)>(characterCount);
        for (var i = 0; i < characterCount; i++)
        {
            if (!reader.TryReadU32(out var guid) || !TryReadInfo(ref reader, out var info))
            {
                return false;
            }

            characters.Add((guid, info!));
        }

        if (!TryReadInfo(ref reader, out var globals) || !reader.IsAtEnd)
        {
            return false;
        }

        db = new SquelchDbEvent(accounts.MoveToImmutable(), characters.MoveToImmutable(), globals!);
        return true;
    }

    private static bool TryReadInfo(ref WireReader reader, out SquelchInfoWire? info)
    {
        info = null;
        if (!reader.TryReadI32(out var count) || count < 0 || count > MaxMaskWords)
        {
            return false;
        }

        var masks = ImmutableArray.CreateBuilder<uint>(count);
        for (var i = 0; i < count; i++)
        {
            if (!reader.TryReadU32(out var mask))
            {
                return false;
            }

            masks.Add(mask);
        }

        if (!reader.TryReadString16L(out var name) || !reader.TryReadU32(out var account))
        {
            return false;
        }

        info = new SquelchInfoWire(masks.MoveToImmutable(), name, account != 0);
        return true;
    }
}
