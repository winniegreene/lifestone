using Lifestone.Net.Packets;

namespace Lifestone.Net.Messages;

/// <summary>
/// The spellbook and component page's game actions (retail gap S09): each is F7B1 {sequence, type} then 32-bit little-endian
/// fields, nothing else, as retail's senders write them and ACE's handlers read them
/// (<c>Source/ACE.Server/Network/GameAction/Actions/</c>).
/// <list type="bullet">
/// <item>0x01A8 RemoveSpell {u32 spell}: retail <c>CM_Magic::Event_RemoveSpell</c> (11.6096 0x006A4040); ACE
/// <c>GameActionMagicRemoveSpellId</c> reads one <c>ReadUInt32</c>.</item>
/// <item>0x0286 SpellbookFilter {u32 filters}: retail <c>CM_Character::Event_SpellbookFilterEvent</c> (11.6096 0x006A2850); ACE
/// <c>GameActionSpellbookFilter</c> reads one <c>ReadUInt32</c>.</item>
/// <item>0x0224 SetDesiredComponentLevel {u32 wcid, i32 amount}: retail <c>CM_Character::Event_SetDesiredComponentLevel</c>
/// (11.6096 0x006A3170); ACE <c>GameActionSetDesiredComponentLevel</c> reads two <c>ReadUInt32</c>s (the amount unsigned; the
/// client only sends 0 to 5000, where the bytes are the same).</item>
/// </list>
/// </summary>
internal static class SpellbookActionCodecs
{
    /// <summary>Writes F7B1 {<paramref name="sequence"/>, 0x01A8, <paramref name="spellId"/>}.</summary>
    public static void WriteRemoveSpell(PacketWriter writer, uint sequence, uint spellId)
    {
        GameActionEnvelope.WriteHeader(writer, sequence, GameActionTypes.RemoveSpell);
        writer.WriteUInt32(spellId);
    }

    /// <summary>Writes F7B1 {<paramref name="sequence"/>, 0x0286, <paramref name="filters"/>}.</summary>
    public static void WriteSpellbookFilter(PacketWriter writer, uint sequence, uint filters)
    {
        GameActionEnvelope.WriteHeader(writer, sequence, GameActionTypes.SpellbookFilter);
        writer.WriteUInt32(filters);
    }

    /// <summary>Writes F7B1 {<paramref name="sequence"/>, 0x0224, <paramref name="wcid"/>, <paramref name="amount"/>}: the component's weenie class, then the amount.</summary>
    public static void WriteSetDesiredComponentLevel(PacketWriter writer, uint sequence, uint wcid, int amount)
    {
        GameActionEnvelope.WriteHeader(writer, sequence, GameActionTypes.SetDesiredComponentLevel);
        writer.WriteUInt32(wcid);
        writer.WriteInt32(amount);
    }
}
