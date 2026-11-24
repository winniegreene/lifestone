using Lifestone.Net.Packets;

namespace Lifestone.Net.Messages;

/// <summary>
/// Retail-gap S07 (allegiance): the allegiance tab's game actions, each F7B1 {sequence, type} then one u32, in ACE's reader order
/// (<c>ACE.Server/Network/GameAction/Actions/</c>):
/// <list type="bullet">
/// <item>0x001D SwearAllegiance {u32 target}: <c>GameActionSwearAllegiance.cs</c>; retail <c>CM_Allegiance::Event_SwearAllegiance</c> (11.6096 0x006A80F0).</item>
/// <item>0x001E BreakAllegiance {u32 target}: <c>GameActionBreakAllegiance.cs</c>; retail <c>CM_Allegiance::Event_BreakAllegiance</c> (0x006A78E0).</item>
/// <item>0x001F AllegianceUpdateRequest {u32 on}: <c>GameActionAllegianceUpdateRequest.cs</c> (ACE ignores the word and always answers 0x0020 then 0x01C8);
/// retail <c>CM_Allegiance::Event_UpdateRequest</c> (0x006A81C0), 1 when the tab shows, 0 when it hides.</item>
/// </list>
/// The u32 bodies need no alignment pad. AllegianceInfoRequest 0x027B is sent by the chat commands (slice S05), not here.
/// </summary>
internal static class AllegianceActionCodecs
{
    /// <summary>Writes F7B1 {<paramref name="sequence"/>, 0x001D, target}.</summary>
    public static void WriteSwearAllegiance(PacketWriter writer, uint sequence, uint target)
    {
        GameActionEnvelope.WriteHeader(writer, sequence, GameActionTypes.SwearAllegiance);
        writer.WriteUInt32(target);
    }

    /// <summary>Writes F7B1 {<paramref name="sequence"/>, 0x001E, target}.</summary>
    public static void WriteBreakAllegiance(PacketWriter writer, uint sequence, uint target)
    {
        GameActionEnvelope.WriteHeader(writer, sequence, GameActionTypes.BreakAllegiance);
        writer.WriteUInt32(target);
    }

    /// <summary>Writes F7B1 {<paramref name="sequence"/>, 0x001F, on (1 or 0)}.</summary>
    public static void WriteAllegianceUpdateRequest(PacketWriter writer, uint sequence, bool on)
    {
        GameActionEnvelope.WriteHeader(writer, sequence, GameActionTypes.AllegianceUpdateRequest);
        writer.WriteUInt32(on ? 1u : 0u);
    }
}
