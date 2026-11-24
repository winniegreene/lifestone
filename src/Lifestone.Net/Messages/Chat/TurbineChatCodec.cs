using System.Text;
using Lifestone.Net.Packets;
using Lifestone.Net.Wire;

namespace Lifestone.Net.Messages;

/// <summary>The blob types of a TurbineChat message (ACE <c>ChatNetworkBlobType</c>).</summary>
public static class TurbineChatBlobTypes
{
    /// <summary>NETBLOB_EVENT_BINARY: a line said in a room (server to client).</summary>
    public const uint Event = 1;

    /// <summary>NETBLOB_REQUEST_BINARY: the client's line (client to server).</summary>
    public const uint Request = 3;

    /// <summary>NETBLOB_RESPONSE_BINARY: the server's answer to a request (server to client).</summary>
    public const uint Response = 5;
}

/// <summary>A TurbineChat message from the server: a room's line (<see cref="TurbineChatBlobTypes.Event"/>) or the answer to the client's own (<see cref="TurbineChatBlobTypes.Response"/>).</summary>
/// <param name="BlobType">The blob type.</param>
/// <param name="Room">The room id (an event), or 0.</param>
/// <param name="SenderName">The speaker's name (an event), or empty.</param>
/// <param name="Text">The text (an event), or empty.</param>
/// <param name="SenderGuid">The speaker's id (an event), or 0.</param>
/// <param name="HResult">The result word: 0 for success.</param>
/// <param name="ChatType">ACE's <c>ChatType</c> (an event), or 0.</param>
/// <param name="ContextId">The request's context id (a response), or 0.</param>
public sealed record TurbineChatMsg(uint BlobType, uint Room, string SenderName, string Text, uint SenderGuid, int HResult, uint ChatType, uint ContextId);

/// <summary>
/// The TurbineChat message 0xF7DE (S05 chat-commands; docs/retail-ui.md section 21.2): top level, not inside a game action. Not a port: written from ACE's reader
/// (<c>TurbineChatHandler.TurbineChatReceived</c>) and writer (<c>GameMessageTurbineChat</c>). Retail's sender is <c>ClientCommunicationSystem::SendTurbineChat</c> (11.6096 0x0057E820) through
/// <c>CCommunicationSystem::CSendToTurbineRoomByID</c> (11.6096 0x00556F00).
/// </summary>
/// <remarks>
/// <para><b>Request</b> (client to server): u32 bytes to follow, u32 blob type 3, u32 dispatch 2 (send to room by id), u32 1, four u32 0, u32 bytes to follow, then u32 context id, u32 2, u32 2,
/// u32 room, the text as a packed-length UTF-16 string, u32 0x0C, u32 sender, u32 0 (hResult), u32 chat type. ACE reads the header words and ignores them; the two size words are written as the true
/// count of bytes after each (retail's exact count is not read: <c>TODO(s05-turbine-blob-size)</c>).</para>
/// <para><b>Event and response</b> (server to client): ACE writes both size words as (bytes after the word) + 8 and dispatch 1, so the parser reads field by field within the message, never checks
/// the size words or the dispatch, and decides by the blob type alone. A packed length is one byte below 128 characters, else two bytes <c>0x80 | high</c>, <c>low</c>; ACE's writer loses the high bits
/// from 256 characters (its defect), so such a message is read as written and dropped when it does not fit.</para>
/// </remarks>
public static class TurbineChatCodec
{
    /// <summary>The longest text a packed length holds (15 bits).</summary>
    public const int MaxTextLength = 0x7FFF;

    /// <summary>ACE's <c>ChatNetworkBlobDispatchType.ASYNCMETHOD_SENDTOROOMBYID</c>.</summary>
    public const uint DispatchSendToRoomById = 2;

    /// <summary>Writes the request message (opcode first).</summary>
    /// <exception cref="ArgumentException">The text is longer than <see cref="MaxTextLength"/>; nothing is written.</exception>
    internal static void WriteRequest(PacketWriter writer, uint contextId, uint room, uint chatType, uint sender, ReadOnlySpan<char> text)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (text.Length > MaxTextLength)
        {
            throw new ArgumentException("a TurbineChat text holds at most " + MaxTextLength + " characters.", nameof(text));
        }

        var packed = text.Length < 0x80 ? 1 : 2;
        var payload = (4 * sizeof(uint)) + packed + (text.Length * 2) + (4 * sizeof(uint));
        var afterFirst = (7 * sizeof(uint)) + sizeof(uint) + payload;
        writer.WriteUInt32(MessageOpcodes.TurbineChat);
        writer.WriteUInt32((uint)afterFirst);
        writer.WriteUInt32(TurbineChatBlobTypes.Request);
        writer.WriteUInt32(DispatchSendToRoomById);
        writer.WriteUInt32(1);
        writer.WriteUInt32(0);
        writer.WriteUInt32(0);
        writer.WriteUInt32(0);
        writer.WriteUInt32(0);
        writer.WriteUInt32((uint)payload);
        writer.WriteUInt32(contextId);
        writer.WriteUInt32(2);
        writer.WriteUInt32(2);
        writer.WriteUInt32(room);
        WritePacked(writer, text);
        writer.WriteUInt32(0x0C);
        writer.WriteUInt32(sender);
        writer.WriteUInt32(0);
        writer.WriteUInt32(chatType);
    }

    /// <summary>Reads a server TurbineChat message (event or response); false for a request, an unknown blob type, or a message that does not fit.</summary>
    public static bool TryParse(ReadOnlySpan<byte> message, out TurbineChatMsg? chat)
    {
        chat = null;
        var reader = new WireReader(message);
        if (!reader.TryReadU32(out var opcode) || opcode != MessageOpcodes.TurbineChat
            || !reader.TryReadU32(out _)
            || !reader.TryReadU32(out var blobType)
            || !reader.TryReadU32(out _)
            || !reader.TrySkip(5 * sizeof(uint))
            || !reader.TryReadU32(out _))
        {
            return false;
        }

        switch (blobType)
        {
            case TurbineChatBlobTypes.Event:
                if (!reader.TryReadU32(out var room)
                    || !TryReadPacked(ref reader, out var name)
                    || !TryReadPacked(ref reader, out var text)
                    || !reader.TryReadU32(out _)
                    || !reader.TryReadU32(out var speaker)
                    || !reader.TryReadI32(out var hResult)
                    || !reader.TryReadU32(out var chatType))
                {
                    return false;
                }

                chat = new TurbineChatMsg(blobType, room, name, text, speaker, hResult, chatType, 0);
                return true;
            case TurbineChatBlobTypes.Response:
                if (!reader.TryReadU32(out var context)
                    || !reader.TryReadU32(out _)
                    || !reader.TryReadU32(out _)
                    || !reader.TryReadI32(out var result))
                {
                    return false;
                }

                chat = new TurbineChatMsg(blobType, 0, string.Empty, string.Empty, 0, result, 0, context);
                return true;
            default:
                return false;
        }
    }

    private static void WritePacked(PacketWriter writer, ReadOnlySpan<char> text)
    {
        if (text.Length < 0x80)
        {
            writer.WriteByte((byte)text.Length);
        }
        else
        {
            writer.WriteByte((byte)(0x80 | (text.Length >> 8)));
            writer.WriteByte((byte)(text.Length & 0xFF));
        }

        Span<byte> bytes = text.Length <= 256 ? stackalloc byte[text.Length * 2] : new byte[text.Length * 2];
        _ = Encoding.Unicode.GetBytes(text, bytes);
        writer.WriteBytes(bytes);
    }

    private static bool TryReadPacked(ref WireReader reader, out string text)
    {
        text = string.Empty;
        if (!reader.TryReadU8(out var first))
        {
            return false;
        }

        int length = first;
        if ((first & 0x80) != 0)
        {
            if (!reader.TryReadU8(out var low))
            {
                return false;
            }

            length = ((first & 0x7F) << 8) | low;
        }

        if (!reader.TryReadBytes(length * 2, out var bytes))
        {
            return false;
        }

        text = Encoding.Unicode.GetString(bytes);
        return true;
    }
}
