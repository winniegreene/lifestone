using System.Text;
using Lifestone.Net.Messages;
using Lifestone.Net.Packets;
using Lifestone.Net.Tests.Support;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Net.Tests.Messages;

/// <summary>
/// S05 chat-commands: the TurbineChat blob, the channel, age and squelch events, and the allow-listed command actions, each against bytes built (or read) the way ACE's own writers and readers do
/// (<c>GameMessageTurbineChat</c>, <c>TurbineChatHandler.TurbineChatReceived</c>, <c>GameEventChannelBroadcast</c>, <c>GameEventQueryAgeResponse</c>, <c>SquelchDBExtensions.Write</c>, the
/// <c>GameAction*.cs</c> readers), written here independently of Lifestone.Net's codecs.
/// </summary>
public sealed class ChatChannelCodecTests
{
    private const uint Player = 0x50000001;

    [Theory]
    [InlineData(5)]
    [InlineData(200)]
    public void A_TurbineChat_request_reads_back_field_by_field_as_ACE_reads_it(int length)
    {
        var text = new string('x', length - 1) + "!";
        var writer = new PacketWriter();
        TurbineChatCodec.WriteRequest(writer, 7, 2, 2, Player, text);
        var bytes = writer.ToArray();

        using var r = new BinaryReader(new MemoryStream(bytes));
        Assert.Equal(MessageOpcodes.TurbineChat, r.ReadUInt32());
        var firstSize = r.ReadUInt32();
        Assert.Equal((uint)(bytes.Length - 8), firstSize); // the true count after the word
        Assert.Equal(TurbineChatBlobTypes.Request, r.ReadUInt32());
        Assert.Equal(2u, r.ReadUInt32()); // SENDTOROOMBYID
        Assert.Equal(1u, r.ReadUInt32());
        for (var i = 0; i < 4; i++)
        {
            Assert.Equal(0u, r.ReadUInt32());
        }

        Assert.Equal((uint)(bytes.Length - 40), r.ReadUInt32());
        Assert.Equal(7u, r.ReadUInt32()); // context
        Assert.Equal(2u, r.ReadUInt32());
        Assert.Equal(2u, r.ReadUInt32());
        Assert.Equal(2u, r.ReadUInt32()); // room
        int len = r.ReadByte();
        if ((len & 0x80) != 0)
        {
            len = ((len & 0x7F) << 8) | r.ReadByte();
        }

        Assert.Equal(length, len);
        Assert.Equal(text, Encoding.Unicode.GetString(r.ReadBytes(len * 2)));
        Assert.Equal(0x0Cu, r.ReadUInt32());
        Assert.Equal(Player, r.ReadUInt32());
        Assert.Equal(0u, r.ReadUInt32());
        Assert.Equal(2u, r.ReadUInt32()); // chat type
        Assert.Equal(bytes.Length, (int)r.BaseStream.Position);
    }

    [Fact]
    public void A_TurbineChat_event_as_ACE_writes_it_parses_with_its_odd_size_words_and_dispatch_1()
    {
        var bytes = AceTurbineEvent(3, "Bob", "wts sword", 0x50000002, 3);
        Assert.True(TurbineChatCodec.TryParse(bytes, out var chat));
        Assert.Equal(TurbineChatBlobTypes.Event, chat!.BlobType);
        Assert.Equal(3u, chat.Room);
        Assert.Equal("Bob", chat.SenderName);
        Assert.Equal("wts sword", chat.Text);
        Assert.Equal(0x50000002u, chat.SenderGuid);
        Assert.Equal(3u, chat.ChatType);
    }

    [Fact]
    public void A_TurbineChat_event_of_200_characters_reads_ACEs_two_byte_length()
    {
        var text = new string('a', 200);
        Assert.True(TurbineChatCodec.TryParse(AceTurbineEvent(2, "Bob", text, 1, 2), out var chat));
        Assert.Equal(text, chat!.Text);
    }

    [Fact]
    public void A_TurbineChat_response_carries_the_context_id()
    {
        Assert.True(TurbineChatCodec.TryParse(AceTurbineResponse(9), out var chat));
        Assert.Equal(TurbineChatBlobTypes.Response, chat!.BlobType);
        Assert.Equal(9u, chat.ContextId);
        Assert.Equal(0, chat.HResult);
    }

    [Fact]
    public void An_unknown_blob_and_a_truncated_message_are_refused()
    {
        var unknown = AceTurbineResponse(1);
        unknown[8] = 4;
        Assert.False(TurbineChatCodec.TryParse(unknown, out _));
        var whole = AceTurbineEvent(2, "Bob", "hi", 1, 2);
        Assert.False(TurbineChatCodec.TryParse(whole.AsSpan(0, whole.Length - 3), out _));
    }

    [Fact]
    public void A_ChannelBroadcast_parses_its_channel_sender_and_text()
    {
        var bytes = Event(0x0147, w =>
        {
            w.Write(0x800u);
            AceWireWriters.WriteString16L(w, string.Empty);
            AceWireWriters.WriteString16L(w, "inc!");
        });
        Assert.True(ChatEventCodecs.TryParseChannelBroadcast(bytes, out var e));
        Assert.Equal(new ChannelBroadcastEvent(0x800, string.Empty, "inc!"), e);
    }

    [Fact]
    public void A_QueryAgeResponse_parses_the_two_strings()
    {
        var bytes = Event(0x01C3, w =>
        {
            AceWireWriters.WriteString16L(w, string.Empty);
            AceWireWriters.WriteString16L(w, "1d 2h");
        });
        Assert.True(ChatEventCodecs.TryParseQueryAgeResponse(bytes, out var e));
        Assert.Equal("1d 2h", e!.Age);
    }

    [Fact]
    public void A_SquelchDB_parses_an_empty_db_one_character_and_the_globals()
    {
        Assert.True(ChatEventCodecs.TryParseSquelchDb(SquelchDb([], 0), out var empty));
        Assert.Empty(empty!.Characters);
        Assert.Empty(empty.Globals.Masks);

        Assert.True(ChatEventCodecs.TryParseSquelchDb(SquelchDb([(0x50000002, 1u << 2, "Bob", false), (0x50000003, uint.MaxValue, "Zed", true)], 1u << 6), out var db));
        Assert.Equal(2, db!.Characters.Length);
        Assert.Equal(0x50000002u, db.Characters[0].Guid);
        Assert.Equal([4u, 4u, 4u, 4u], db.Characters[0].Info.Masks.ToArray());
        Assert.Equal("Bob", db.Characters[0].Info.Name);
        Assert.True(db.Characters[1].Info.Account);
        Assert.Equal([1u << 6], db.Globals.Masks.ToArray());
    }

    [Fact]
    public void A_SquelchDB_with_a_count_past_the_bound_is_malformed()
    {
        var bytes = Event(0x01F4, w =>
        {
            w.Write((ushort)0);
            w.Write((ushort)0);
            w.Write((ushort)(ChatEventCodecs.MaxSquelchEntries + 1));
            w.Write((ushort)32);
        });
        Assert.False(ChatEventCodecs.TryParseSquelchDb(bytes, out _));
    }

    [Fact]
    public void Every_command_action_row_writes_its_fields_in_order_and_ACE_reads_them()
    {
        foreach (var row in CommandActions.Table)
        {
            var args = row.Shape.Select((c, i) => c == 's' ? CommandArg.Str("n" + i) : CommandArg.U32((uint)(i + 1))).ToArray();
            var writer = new PacketWriter();
            CommandActions.Write(writer, 3, CommandAction.Of(row.Opcode, args));
            var (sequence, actionType, reader) = AceClientReaders.ReadGameAction(writer.ToArray());
            using (reader)
            {
                Assert.Equal(3u, sequence);
                Assert.Equal(row.Opcode, actionType);
                for (var i = 0; i < row.Shape.Length; i++)
                {
                    if (row.Shape[i] == 's')
                    {
                        Assert.Equal("n" + i, AceClientReaders.ReadString16L(reader));
                    }
                    else
                    {
                        Assert.Equal((uint)(i + 1), reader.ReadUInt32());
                    }
                }

                Assert.Equal(0, AceClientReaders.Unread(reader));
            }
        }
    }

    [Fact]
    public void An_opcode_outside_the_table_a_wrong_shape_and_a_non_ascii_inner_string_write_nothing()
    {
        var writer = new PacketWriter();
        Assert.Throws<ArgumentException>(() => CommandActions.Write(writer, 1, CommandAction.Of(0x001D, CommandArg.U32(1)))); // swear: S07's, not a row
        Assert.Throws<ArgumentException>(() => CommandActions.Write(writer, 1, CommandAction.Of(CommandActions.ModifyAccountSquelch, CommandArg.Str("x"))));
        Assert.Throws<ArgumentException>(() => CommandActions.Write(writer, 1, CommandAction.Of(0x02A0, CommandArg.Str("Zoë"), CommandArg.Str("why"))));
        Assert.Empty(writer.ToArray());
        Assert.Null(CommandActions.Problem(CommandAction.Of(CommandActions.ChatChannel, CommandArg.U32(0x800), CommandArg.Str("Zoë says hi")))); // the last string may be CP1252
    }

    [Fact]
    public void QueryAge_writes_a_u32_0_that_is_the_bytes_of_ACEs_empty_string()
    {
        var writer = new PacketWriter();
        CommandActions.Write(writer, 1, CommandAction.Of(CommandActions.QueryAge, CommandArg.U32(0)));
        var (_, _, reader) = AceClientReaders.ReadGameAction(writer.ToArray());
        using (reader)
        {
            Assert.Equal(string.Empty, AceClientReaders.ReadString16L(reader));
            Assert.Equal(0, AceClientReaders.Unread(reader));
        }
    }

    [Fact]
    public void The_0005_row_writes_the_bytes_of_the_existing_option_codec()
    {
        var a = new PacketWriter();
        CommandActions.Write(a, 4, CommandAction.Of(CommandActions.SetSingleCharacterOption, CommandArg.U32(0x23), CommandArg.Flag(true)));
        var b = new PacketWriter();
        MagicActionCodecs.WriteSetSingleCharacterOption(b, 4, 0x23, true);
        Assert.Equal(b.ToArray(), a.ToArray());
    }

    // GameMessageTurbineChat, NETBLOB_EVENT_BINARY with dispatch 1 and ACE's header and size words (each + 8).
    private static byte[] AceTurbineEvent(uint room, string name, string text, uint sender, uint chatType) =>
        AceWireWriters.Message(MessageOpcodes.TurbineChat, w =>
        {
            w.Write(0u);
            w.Write(1u);
            w.Write(1u);
            w.Write(1u);
            w.Write(0x000B00B5);
            w.Write(1u);
            w.Write(0x000B00B5);
            w.Write(0u);
            w.Write(0u);
            w.Write(room);
            Packed(w, name);
            Packed(w, text);
            w.Write(0x0Cu);
            w.Write(sender);
            w.Write(0u);
            w.Write(chatType);
        });

    private static byte[] AceTurbineResponse(uint context) =>
        AceWireWriters.Message(MessageOpcodes.TurbineChat, w =>
        {
            w.Write(48u);
            w.Write(5u);
            w.Write(1u);
            w.Write(1u);
            w.Write(0x000B00B5);
            w.Write(1u);
            w.Write(0x000B00B5);
            w.Write(0u);
            w.Write(24u);
            w.Write(context);
            w.Write(2u);
            w.Write(2u);
            w.Write(0u);
        });

    // ACE's packed length: one byte below 128, else (ushort)(0x80 | (length << 8)) little-endian.
    private static void Packed(BinaryWriter w, string s)
    {
        if (s.Length < 128)
        {
            w.Write((byte)s.Length);
        }
        else
        {
            w.Write((ushort)(0x80 | (s.Length << 8)));
        }

        w.Write(Encoding.Unicode.GetBytes(s));
    }

    private static byte[] SquelchDb((uint Guid, uint Mask, string Name, bool Account)[] characters, uint globals) =>
        Event(0x01F4, w =>
        {
            w.Write((ushort)0);
            w.Write((ushort)0);
            w.Write((ushort)characters.Length);
            w.Write((ushort)32);
            foreach (var (guid, mask, name, account) in characters)
            {
                w.Write(guid);
                w.Write(4);
                for (var i = 0; i < 4; i++)
                {
                    w.Write(mask);
                }

                AceWireWriters.WriteString16L(w, name);
                w.Write(account ? 1u : 0u);
            }

            w.Write(globals == 0 ? 0 : 1);
            if (globals != 0)
            {
                w.Write(globals);
            }

            AceWireWriters.WriteString16L(w, null);
            w.Write(0u);
        });

    private static byte[] Event(uint type, Action<BinaryWriter> payload)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true))
        {
            payload(writer);
        }

        return AceWireWriters.GameEvent(Player, 1, type, stream.ToArray());
    }
}
