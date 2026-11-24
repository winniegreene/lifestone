using Lifestone.Net.Packets;
using Lifestone.Net.Wire;

namespace Lifestone.Net.Messages;

/// <summary>
/// The support pages' game actions (docs/retail-ui.md section 23.23), each F7B1 {sequence, type} then the payload:
/// <list type="bullet">
/// <item>0x01E9 PingRequest, no payload: <c>CM_Character::Event_RequestPing</c> (11.6096 0x006A27C0), sent by the link status page.
/// ACE's <c>GameActionPingRequest</c> answers GameEvent 0x01EA PingResponse at once.</item>
/// <item>0x0140 AbuseLogRequest {String16L name, u32 status, String16L complaint}: <c>CM_Character::Event_AbuseLogRequest</c>
/// (11.6096 0x006A3850), sent by the abuse report page with status 1. ACE has no handler for it
/// (<c>InboundMessageManager.HandleGameAction</c> logs it unhandled) and answers nothing.</item>
/// </list>
/// </summary>
internal static class SupportActionCodecs
{
    /// <summary>Writes F7B1 {<paramref name="sequence"/>, 0x01E9}.</summary>
    public static void WritePingRequest(PacketWriter writer, uint sequence) =>
        GameActionEnvelope.WriteHeader(writer, sequence, GameActionTypes.PingRequest);

    /// <summary>Writes F7B1 {<paramref name="sequence"/>, 0x0140, name, status, complaint}.</summary>
    /// <exception cref="ArgumentException">The name is empty or not ASCII (it is not the last field, and ACE reads a client string by UTF-8 characters), the
    /// complaint has no CP1252 byte for a character, or either is too long; nothing is written.</exception>
    public static void WriteAbuseLogRequest(PacketWriter writer, uint sequence, ReadOnlySpan<char> name, uint status, ReadOnlySpan<char> complaint)
    {
        Validate(name, complaint);
        GameActionEnvelope.WriteHeader(writer, sequence, GameActionTypes.AbuseLogRequest);
        writer.WriteAsciiString16L(name, "AbuseLogRequest name");
        writer.WriteUInt32(status);
        writer.WriteString16L(complaint, "AbuseLogRequest complaint");
    }

    /// <summary>The checks of <see cref="WriteAbuseLogRequest"/>, run before a sequence is taken.</summary>
    /// <exception cref="ArgumentException">As <see cref="WriteAbuseLogRequest"/>.</exception>
    public static void Validate(ReadOnlySpan<char> name, ReadOnlySpan<char> complaint)
    {
        if (name.IsEmpty)
        {
            throw new ArgumentException("an abuse report names a character.", nameof(name));
        }

        AsciiGuard.Require(name, "AbuseLogRequest name");
        _ = PacketWriter.String16LSize(name, "AbuseLogRequest name");
        _ = PacketWriter.String16LSize(complaint, "AbuseLogRequest complaint");
    }
}
