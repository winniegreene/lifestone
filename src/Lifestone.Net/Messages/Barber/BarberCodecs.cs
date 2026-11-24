using Lifestone.Net.Packets;
using Lifestone.Net.Wire;

namespace Lifestone.Net.Messages;

/// <summary>
/// The barber's two messages (docs/retail-ui.md section 23.22): GameEvent 0x0075 StartBarber, the F7B0 envelope then sixteen little-endian u32
/// (ACE <c>Network/GameEvent/Events/GameEventStartBarber.cs</c>; retail <c>CM_Character::DispatchUI_StartBarber</c>, 11.6096 0x006A2BF0, reads the same
/// sixteen), and GameAction 0x0311 FinishBarber, F7B1 {sequence, 0x0311} then the same sixteen u32 in the same order (retail
/// <c>CM_Character::Event_FinishBarber</c>, 0x006A2CE0; ACE <c>Network/GameAction/Actions/GameActionFinishBarber.cs</c> into
/// <c>Player.HandleActionFinishBarber</c>, <c>WorldObjects/Player_Character.cs</c> 404-428 reads them).
/// </summary>
internal static class BarberCodecs
{
    /// <summary>0x0075 StartBarber: exactly sixteen u32 after the envelope.</summary>
    public static bool TryParseStartBarber(ReadOnlySpan<byte> message, out StartBarberEvent start, out string reason)
    {
        start = default;
        if (message.Length < GameEventEnvelope.HeaderSize)
        {
            reason = "shorter than the GameEvent envelope";
            return false;
        }

        var reader = new WireReader(message, GameEventEnvelope.HeaderSize);
        Span<uint> words = stackalloc uint[BarberAppearance.WordCount];
        for (var i = 0; i < words.Length; i++)
        {
            if (!reader.TryReadU32(out words[i]))
            {
                reason = $"not exactly sixteen u32 (cut short at word {i})";
                return false;
            }
        }

        if (!reader.IsAtEnd)
        {
            reason = $"not exactly sixteen u32 ({reader.Remaining} bytes after the sixteenth)";
            return false;
        }

        start = new StartBarberEvent(BarberAppearance.FromWords(words));
        reason = string.Empty;
        return true;
    }

    /// <summary>Writes F7B1 {<paramref name="sequence"/>, 0x0311} and the sixteen words of <paramref name="appearance"/>.</summary>
    public static void WriteFinishBarber(PacketWriter writer, uint sequence, in BarberAppearance appearance)
    {
        ArgumentNullException.ThrowIfNull(writer);
        GameActionEnvelope.WriteHeader(writer, sequence, GameActionTypes.FinishBarber);
        foreach (var word in appearance.ToWords())
        {
            writer.WriteUInt32(word);
        }
    }
}
