using Lifestone.Net.Packets;

namespace Lifestone.Net.Messages;

/// <summary>
/// The secure trade game actions, each F7B1 {sequence, type} then little-endian fields. The layouts are retail's
/// senders (<c>CM_Trade::Event_*</c>, 11.6096 0x006ADF70 to 0x006AE330, and <c>Trade::Pack</c> 0x005BB130 for the accept) and agree with
/// ACE's readers (<c>ACE.Server/Network/GameAction/Actions/GameAction{OpenTradeNegotiations,CloseTradeNegotiations,AddToTrade,
/// AcceptTrade,DeclineTrade,ResetTrade}.cs</c>):
/// <list type="bullet">
/// <item>0x01F6 OpenTradeNegotiations {u32 partner}.</item>
/// <item>0x01F7 CloseTradeNegotiations, 0x01FB DeclineTrade and 0x0204 ResetTrade: no payload.</item>
/// <item>0x01F8 AddToTrade {u32 item, u32 slot}.</item>
/// <item>0x01FA AcceptTrade {the packed Trade}: ACE reads its first six fields and ignores the two lists.</item>
/// </list>
/// </summary>
internal static class TradeActionCodecs
{
    /// <summary>Writes F7B1 {<paramref name="sequence"/>, 0x01F6, partner}.</summary>
    public static void WriteOpenTradeNegotiations(PacketWriter writer, uint sequence, uint partner)
    {
        GameActionEnvelope.WriteHeader(writer, sequence, GameActionTypes.OpenTradeNegotiations);
        writer.WriteUInt32(partner);
    }

    /// <summary>Writes F7B1 {<paramref name="sequence"/>, 0x01F7}.</summary>
    public static void WriteCloseTradeNegotiations(PacketWriter writer, uint sequence) =>
        GameActionEnvelope.WriteHeader(writer, sequence, GameActionTypes.CloseTradeNegotiations);

    /// <summary>Writes F7B1 {<paramref name="sequence"/>, 0x01F8, item, slot}.</summary>
    public static void WriteAddToTrade(PacketWriter writer, uint sequence, uint item, uint slot)
    {
        GameActionEnvelope.WriteHeader(writer, sequence, GameActionTypes.AddToTrade);
        writer.WriteUInt32(item);
        writer.WriteUInt32(slot);
    }

    /// <summary>Writes F7B1 {<paramref name="sequence"/>, 0x01FA, the packed trade}.</summary>
    public static void WriteAcceptTrade(PacketWriter writer, uint sequence, TradeAcceptBlock block)
    {
        ArgumentNullException.ThrowIfNull(block);
        GameActionEnvelope.WriteHeader(writer, sequence, GameActionTypes.AcceptTrade);
        writer.WriteUInt32(block.Partner);
        writer.WriteDouble(block.Stamp);
        writer.WriteUInt32(block.Status);
        writer.WriteUInt32(block.Initiator ? 1u : 0u);
        writer.WriteUInt32(block.Accepted ? 1u : 0u);
        writer.WriteUInt32(block.PartnerAccepted ? 1u : 0u);
        WriteList(writer, block.Self);
        WriteList(writer, block.PartnerItems);
    }

    /// <summary>Writes F7B1 {<paramref name="sequence"/>, 0x01FB}.</summary>
    public static void WriteDeclineTrade(PacketWriter writer, uint sequence) =>
        GameActionEnvelope.WriteHeader(writer, sequence, GameActionTypes.DeclineTrade);

    /// <summary>Writes F7B1 {<paramref name="sequence"/>, 0x0204}.</summary>
    public static void WriteResetTrade(PacketWriter writer, uint sequence) =>
        GameActionEnvelope.WriteHeader(writer, sequence, GameActionTypes.ResetTrade);

    private static void WriteList(PacketWriter writer, System.Collections.Immutable.ImmutableArray<uint> items)
    {
        var list = items.IsDefault ? System.Collections.Immutable.ImmutableArray<uint>.Empty : items;
        writer.WriteUInt32((uint)list.Length);
        foreach (var item in list)
        {
            // ContentProfile {iid, containerProperties}: the client's ContentProfile(iid) writes 0 (11.4186 0x006AFED0).
            writer.WriteUInt32(item);
            writer.WriteUInt32(0);
        }
    }
}
