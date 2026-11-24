using System.Text;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Packets;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Net.Tests.Messages.Trade;

/// <summary>
/// ACE's secure trade writers, written here from ACE's source independently of Lifestone.Net's codecs:
/// <c>GameEventRegisterTrade</c> (two guids, then <c>Write(0L)</c>), <c>GameEventCloseTrade</c>, <c>GameEventAddToTrade</c> (item, side, 0),
/// <c>GameEventAcceptTrade</c>, <c>GameEventDeclineTrade</c>, <c>GameEventResetTrade</c> (a guid each), <c>GameEventTradeFailure</c>
/// (item, WeenieError) and <c>GameEventClearTradeAcceptance</c> (nothing).
/// </summary>
internal static class AceTradeWriters
{
    public const uint Player = 0x50000001;

    public static byte[] Register(uint initiator, uint partner) => Event(0x01FD, w =>
    {
        w.Write(initiator);
        w.Write(partner);
        w.Write(0L);
    });

    public static byte[] Close(uint reason) => Event(0x01FF, w => w.Write(reason));

    public static byte[] Add(uint item, uint side) => Event(0x0200, w =>
    {
        w.Write(item);
        w.Write(side);
        w.Write(0);
    });

    public static byte[] Remove(uint item, uint side) => Event(0x0201, w =>
    {
        w.Write(item);
        w.Write(side);
    });

    public static byte[] Source(uint type, uint source) => Event(type, w => w.Write(source));

    public static byte[] Failure(uint item, uint error) => Event(0x0207, w =>
    {
        w.Write(item);
        w.Write(error);
    });

    public static byte[] ClearAcceptance() => Event(0x0208, static _ => { });

    private static byte[] Event(uint type, Action<BinaryWriter> payload)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true))
        {
            payload(writer);
        }

        return AceWireWriters.GameEvent(Player, 4, type, stream.ToArray());
    }
}

/// <summary>The trade codecs against ACE's writers, the dispatcher's routing, and the actions' bytes in retail's and ACE's order.</summary>
public sealed class TradeCodecTests
{
    private const uint Partner = 0x50000002;
    private const string Envelope = "B1F70000";
    private static readonly InboundContext Context = new(3, MessageQueue.Ui, 99);

    [Fact]
    public void Register_reads_ACE_s_i64_zero_as_a_zero_stamp()
    {
        Assert.True(TradeCodecs.TryParseRegisterTrade(AceTradeWriters.Register(AceTradeWriters.Player, Partner), out var register, out var reason), reason);

        Assert.Equal(new RegisterTradeEvent(AceTradeWriters.Player, Partner, 0.0), register);
    }

    [Fact]
    public void Each_event_reads_its_fields()
    {
        Assert.True(TradeCodecs.TryParseAddToTrade(AceTradeWriters.Add(0x80000010, TradeSides.Partner), out var add, out _));
        Assert.Equal(new AddToTradeEvent(0x80000010, TradeSides.Partner, 0), add);
        Assert.True(TradeCodecs.TryParseRemoveFromTrade(AceTradeWriters.Remove(0x80000011, TradeSides.Self), out var remove, out _));
        Assert.Equal(new RemoveFromTradeEvent(0x80000011, TradeSides.Self), remove);
        Assert.True(TradeCodecs.TryParseCloseTrade(AceTradeWriters.Close(EndTradeReasons.EnteredCombat), out var close, out _));
        Assert.Equal(EndTradeReasons.EnteredCombat, close.Reason);
        Assert.True(TradeCodecs.TryParseSource(AceTradeWriters.Source(0x0202, Partner), out var accept, out _));
        Assert.Equal(Partner, accept.Source);
        Assert.True(TradeCodecs.TryParseTradeFailure(AceTradeWriters.Failure(0x80000012, 0x0426), out var failure, out _));
        Assert.Equal(new TradeFailureEvent(0x80000012, 0x0426), failure);
        Assert.True(TradeCodecs.TryParseEmpty(AceTradeWriters.ClearAcceptance(), out _));
    }

    [Fact]
    public void A_body_of_the_wrong_length_is_refused_with_its_size()
    {
        var add = AceTradeWriters.Add(1, 1);

        Assert.False(TradeCodecs.TryParseAddToTrade(add.AsSpan(0, add.Length - 4), out _, out var reason));
        Assert.Contains("8-byte body", reason, StringComparison.Ordinal);
        Assert.False(TradeCodecs.TryParseEmpty(AceTradeWriters.Source(0x0208, 1), out _));
        Assert.False(TradeCodecs.TryParseRegisterTrade(AceTradeWriters.Source(0x01FD, 1), out _, out _));
    }

    [Fact]
    public void The_dispatcher_routes_each_trade_event_to_its_callback()
    {
        var handler = new Recorder();
        byte[][] messages =
        [
            AceTradeWriters.Register(1, 2),
            AceTradeWriters.Source(0x01FE, 3),
            AceTradeWriters.Close(1),
            AceTradeWriters.Add(4, 1),
            AceTradeWriters.Remove(5, 2),
            AceTradeWriters.Source(0x0202, 6),
            AceTradeWriters.Source(0x0203, 7),
            AceTradeWriters.Source(0x0205, 8),
            AceTradeWriters.Failure(9, 0x0426),
            AceTradeWriters.ClearAcceptance(),
        ];

        foreach (var message in messages)
        {
            Assert.Equal(DispatchOutcome.Decoded, InboundDispatcher.Dispatch(Context, message, handler).Outcome);
        }

        Assert.Equal(["register:1:2", "open:3", "close:1", "add:4:1", "remove:5:2", "accept:6", "decline:7", "reset:8", "failure:9:1062", "clear"], handler.Calls);
        var bad = InboundDispatcher.Dispatch(Context, AceTradeWriters.Source(0x0208, 1), handler);
        Assert.Equal(DispatchOutcome.Malformed, bad.Outcome);
        Assert.StartsWith("F7B0 GameEvent 0x0208 ClearTradeAcceptance: ", handler.Malformed[0], StringComparison.Ordinal);
    }

    [Fact]
    public void The_payload_free_and_small_actions_have_their_types_and_fields()
    {
        Assert.Equal(Convert.FromHexString(Envelope + "01000000" + "F6010000" + "02000050"), Build(w => TradeActionCodecs.WriteOpenTradeNegotiations(w, 1, Partner)));
        Assert.Equal(Convert.FromHexString(Envelope + "02000000" + "F7010000"), Build(w => TradeActionCodecs.WriteCloseTradeNegotiations(w, 2)));
        Assert.Equal(Convert.FromHexString(Envelope + "03000000" + "F8010000" + "10000080" + "00000000"), Build(w => TradeActionCodecs.WriteAddToTrade(w, 3, 0x80000010, 0)));
        Assert.Equal(Convert.FromHexString(Envelope + "04000000" + "FB010000"), Build(w => TradeActionCodecs.WriteDeclineTrade(w, 4)));
        Assert.Equal(Convert.FromHexString(Envelope + "05000000" + "04020000"), Build(w => TradeActionCodecs.WriteResetTrade(w, 5)));
    }

    [Fact]
    public void Accept_packs_the_whole_trade_as_retail_s_Trade_Pack()
    {
        var block = new TradeAcceptBlock(Partner, 0.0, 2, Initiator: true, Accepted: true, PartnerAccepted: false, [0x80000010, 0x80000011], [0x80000020, 0x80000021]);

        var bytes = Build(w => TradeActionCodecs.WriteAcceptTrade(w, 6, block));

        Assert.Equal(
            Convert.FromHexString(Envelope + "06000000" + "FA010000" + "02000050" + "0000000000000000" + "02000000" + "01000000" + "01000000" + "00000000"
                + "02000000" + "10000080" + "00000000" + "11000080" + "00000000"
                + "02000000" + "20000080" + "00000000" + "21000080" + "00000000"),
            bytes);
    }

    [Fact]
    public void ACE_s_accept_reader_reads_the_first_six_fields_of_the_pack()
    {
        var bytes = Build(w => TradeActionCodecs.WriteAcceptTrade(w, 6, new TradeAcceptBlock(Partner, 0.0, 2, false, true, true, [], [])));
        using var reader = new BinaryReader(new MemoryStream(bytes, 12, bytes.Length - 12));

        Assert.Equal(Partner, reader.ReadUInt32());
        Assert.Equal(0.0, reader.ReadDouble());
        Assert.Equal(2u, reader.ReadUInt32());
        Assert.False(Convert.ToBoolean(reader.ReadUInt32()));
        Assert.True(Convert.ToBoolean(reader.ReadUInt32()));
        Assert.True(Convert.ToBoolean(reader.ReadUInt32()));
    }

    private static byte[] Build(Action<PacketWriter> write)
    {
        var writer = new PacketWriter();
        write(writer);
        return writer.ToArray();
    }

    private sealed class Recorder : IInboundMessageHandler
    {
        public List<string> Calls { get; } = [];

        public List<string> Malformed { get; } = [];

        public void OnRegisterTrade(in InboundContext context, in GameEventHeader header, in RegisterTradeEvent message) => Calls.Add($"register:{message.Initiator}:{message.Partner}");

        public void OnOpenTrade(in InboundContext context, in GameEventHeader header, in TradeSourceEvent message) => Calls.Add($"open:{message.Source}");

        public void OnCloseTrade(in InboundContext context, in GameEventHeader header, in CloseTradeEvent message) => Calls.Add($"close:{message.Reason}");

        public void OnAddToTrade(in InboundContext context, in GameEventHeader header, in AddToTradeEvent message) => Calls.Add($"add:{message.Item}:{message.Side}");

        public void OnRemoveFromTrade(in InboundContext context, in GameEventHeader header, in RemoveFromTradeEvent message) => Calls.Add($"remove:{message.Item}:{message.Side}");

        public void OnAcceptTrade(in InboundContext context, in GameEventHeader header, in TradeSourceEvent message) => Calls.Add($"accept:{message.Source}");

        public void OnDeclineTrade(in InboundContext context, in GameEventHeader header, in TradeSourceEvent message) => Calls.Add($"decline:{message.Source}");

        public void OnResetTrade(in InboundContext context, in GameEventHeader header, in TradeSourceEvent message) => Calls.Add($"reset:{message.Source}");

        public void OnTradeFailure(in InboundContext context, in GameEventHeader header, in TradeFailureEvent message) => Calls.Add($"failure:{message.Item}:{message.Reason}");

        public void OnClearTradeAcceptance(in InboundContext context, in GameEventHeader header) => Calls.Add("clear");

        public void OnMalformed(in InboundContext context, uint opcode, int length, string reason) => Malformed.Add(reason);
    }
}
