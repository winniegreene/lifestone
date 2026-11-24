using System.Buffers.Binary;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Packets;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Net.Tests.Messages.Barber;

/// <summary>
/// The barber's two messages against ACE: GameEvent 0x0075 as <c>GameEventStartBarber</c> writes it (sixteen u32 after the envelope) and GameAction 0x0311 in the order
/// <c>Player.HandleActionFinishBarber</c> reads it (<c>Player_Character.cs</c> 409-428), and the dispatcher's routing.
/// </summary>
public sealed class BarberCodecTests
{
    private const uint Player = 0x50000001;
    private static readonly InboundContext Context = new(3, MessageQueue.Ui, 99);
    private static readonly uint[] Words = [0x0400007E, 0x01004619, 0x05002FEF, 0x05002FEF, 0x0500306D, 0x05003044, 0x05003070, 0x05003045, 0x05003080, 0x05003046, 0x04001B50, 0x04001C00, 0x04001D00, 0x02001A9C, 0, 0];

    private static byte[] Event(int words)
    {
        var payload = new byte[words * 4];
        for (var i = 0; i < words; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(i * 4), i < Words.Length ? Words[i] : 0xDEADBEEF);
        }

        return AceWireWriters.GameEvent(Player, 7, 0x0075, payload);
    }

    [Fact]
    public void Sixteen_words_parse_back_in_ace_writer_order()
    {
        Assert.True(BarberCodecs.TryParseStartBarber(Event(16), out var start, out var reason), reason);
        Assert.Equal(Words, start.Appearance.ToWords());
        Assert.Equal(0x01004619u, start.Appearance.HeadObject);
        Assert.Equal(0x02001A9Cu, start.Appearance.SetupId);
    }

    [Theory]
    [InlineData(15)]
    [InlineData(17)]
    public void Fifteen_or_seventeen_words_are_malformed_with_the_reason(int words)
    {
        Assert.False(BarberCodecs.TryParseStartBarber(Event(words), out _, out var reason));
        Assert.StartsWith("not exactly sixteen u32", reason, StringComparison.Ordinal);

        var handler = new Recorder();
        Assert.Equal(DispatchOutcome.Malformed, InboundDispatcher.Dispatch(Context, Event(words), handler).Outcome);
        Assert.StartsWith("F7B0 GameEvent 0x0075 StartBarber: not exactly sixteen u32", Assert.Single(handler.Malformed), StringComparison.Ordinal);
    }

    [Fact]
    public void Finish_barber_is_the_envelope_then_the_sixteen_words_in_ace_reader_order()
    {
        var writer = new PacketWriter();
        BarberCodecs.WriteFinishBarber(writer, 9, BarberAppearance.FromWords(Words));
        var expected = new byte[12 + (16 * 4)];
        BinaryPrimitives.WriteUInt32LittleEndian(expected, 0xF7B1);
        BinaryPrimitives.WriteUInt32LittleEndian(expected.AsSpan(4), 9);
        BinaryPrimitives.WriteUInt32LittleEndian(expected.AsSpan(8), 0x0311);
        for (var i = 0; i < 16; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(expected.AsSpan(12 + (i * 4)), Words[i]);
        }

        Assert.Equal(expected, writer.ToArray());
    }

    [Fact]
    public void The_dispatcher_routes_0x0075_to_on_start_barber()
    {
        var handler = new Recorder();
        Assert.Equal(DispatchOutcome.Decoded, InboundDispatcher.Dispatch(Context, Event(16), handler).Outcome);
        Assert.Equal(Words, Assert.Single(handler.Starts).ToWords());
    }

    private sealed class Recorder : IInboundMessageHandler
    {
        public List<BarberAppearance> Starts { get; } = [];

        public List<string> Malformed { get; } = [];

        public void OnStartBarber(in InboundContext context, in GameEventHeader header, in StartBarberEvent message) => Starts.Add(message.Appearance);

        public void OnMalformed(in InboundContext context, uint opcode, int length, string reason) => Malformed.Add(reason);
    }
}
