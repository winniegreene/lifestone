using Lifestone.Net.Wire;

namespace Lifestone.Net.Messages;

/// <summary>
/// The secure trade game events, laid out as ACE writes them (<c>Network/GameEvent/Events/GameEvent*Trade*.cs</c>,
/// <c>GameEventClearTradeAcceptance.cs</c>) and as retail's <c>CM_Trade::DispatchUI_Recv_*</c> read them (11.6096 0x006ADD50 to
/// 0x006ADF40). Every parser reads the whole F7B0 message and accepts only the exact body length.
/// </summary>
internal static class TradeCodecs
{
    /// <summary>0x01FD RegisterTrade: two u32 and an f64 (16 bytes).</summary>
    public static bool TryParseRegisterTrade(ReadOnlySpan<byte> message, out RegisterTradeEvent register, out string reason)
    {
        register = default;
        if (!Begin(message, 16, out var reader, out reason))
        {
            return false;
        }

        reader.TryReadU32(out var initiator);
        reader.TryReadU32(out var partner);
        reader.TryReadF64(out var stamp);
        register = new RegisterTradeEvent(initiator, partner, stamp);
        return true;
    }

    /// <summary>0x01FE OpenTrade, 0x0202 AcceptTrade, 0x0203 DeclineTrade, 0x0205 ResetTrade: one u32 source (4 bytes).</summary>
    public static bool TryParseSource(ReadOnlySpan<byte> message, out TradeSourceEvent source, out string reason)
    {
        source = default;
        if (!Begin(message, 4, out var reader, out reason))
        {
            return false;
        }

        reader.TryReadU32(out var guid);
        source = new TradeSourceEvent(guid);
        return true;
    }

    /// <summary>0x01FF CloseTrade: one u32 reason (4 bytes).</summary>
    public static bool TryParseCloseTrade(ReadOnlySpan<byte> message, out CloseTradeEvent close, out string reason)
    {
        close = default;
        if (!Begin(message, 4, out var reader, out reason))
        {
            return false;
        }

        reader.TryReadU32(out var word);
        close = new CloseTradeEvent(word);
        return true;
    }

    /// <summary>0x0200 AddToTrade: item, side, slot (12 bytes).</summary>
    public static bool TryParseAddToTrade(ReadOnlySpan<byte> message, out AddToTradeEvent add, out string reason)
    {
        add = default;
        if (!Begin(message, 12, out var reader, out reason))
        {
            return false;
        }

        reader.TryReadU32(out var item);
        reader.TryReadU32(out var side);
        reader.TryReadU32(out var slot);
        add = new AddToTradeEvent(item, side, slot);
        return true;
    }

    /// <summary>0x0201 RemoveFromTrade: item, side (8 bytes).</summary>
    public static bool TryParseRemoveFromTrade(ReadOnlySpan<byte> message, out RemoveFromTradeEvent remove, out string reason)
    {
        remove = default;
        if (!Begin(message, 8, out var reader, out reason))
        {
            return false;
        }

        reader.TryReadU32(out var item);
        reader.TryReadU32(out var side);
        remove = new RemoveFromTradeEvent(item, side);
        return true;
    }

    /// <summary>0x0207 TradeFailure: item, WeenieError (8 bytes).</summary>
    public static bool TryParseTradeFailure(ReadOnlySpan<byte> message, out TradeFailureEvent failure, out string reason)
    {
        failure = default;
        if (!Begin(message, 8, out var reader, out reason))
        {
            return false;
        }

        reader.TryReadU32(out var item);
        reader.TryReadU32(out var error);
        failure = new TradeFailureEvent(item, error);
        return true;
    }

    /// <summary>0x0208 ClearTradeAcceptance: no payload (0 bytes).</summary>
    public static bool TryParseEmpty(ReadOnlySpan<byte> message, out string reason) => Begin(message, 0, out _, out reason);

    private static bool Begin(ReadOnlySpan<byte> message, int bodyLength, out WireReader reader, out string reason)
    {
        if (message.Length < GameEventEnvelope.HeaderSize)
        {
            reader = default;
            reason = "shorter than the GameEvent envelope";
            return false;
        }

        var body = message.Length - GameEventEnvelope.HeaderSize;
        if (body != bodyLength)
        {
            reader = default;
            reason = $"a {body}-byte body where the layout has exactly {bodyLength}";
            return false;
        }

        reader = new WireReader(message, GameEventEnvelope.HeaderSize);
        reason = string.Empty;
        return true;
    }
}
