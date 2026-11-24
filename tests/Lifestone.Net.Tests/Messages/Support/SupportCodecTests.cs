using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Packets;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Net.Tests.Messages.Support;

/// <summary>
/// The support pages' messages (docs/retail-ui.md section 23.23): GameAction 0x01E9 PingRequest and 0x0140 AbuseLogRequest in retail's
/// sender order (<c>CM_Character::Event_RequestPing</c> 11.6096 0x006A27C0, <c>Event_AbuseLogRequest</c> 0x006A3850), and ACE's GameEvent 0x01EA PingResponse
/// (<c>GameEventPingResponse</c>: the header only) and the portal storm's 0x02C9 to 0x02CC (<c>GameEventPortalStorm*</c>: a float extent for the first two, nothing
/// for the others), written here from ACE's writers.
/// </summary>
public sealed class SupportCodecTests
{
    private const uint Player = 0x50000001;
    private const string Envelope = "B1F70000";
    private static readonly InboundContext Context = new(3, MessageQueue.Ui, 99);

    [Fact]
    public void A_ping_request_is_its_type_and_nothing_else()
    {
        Assert.Equal(Convert.FromHexString(Envelope + "05000000" + "E9010000"), Build(w => SupportActionCodecs.WritePingRequest(w, 5)));
    }

    [Fact]
    public void An_abuse_report_is_the_name_the_status_then_the_complaint()
    {
        Assert.Equal(
            Convert.FromHexString(Envelope + "07000000" + "40010000" + "0300" + "416E6E" + "000000" + "01000000" + "0200" + "6869"),
            Build(w => SupportActionCodecs.WriteAbuseLogRequest(w, 7, "Ann", 1, "hi")));
    }

    [Theory]
    [InlineData("", "a complaint")]
    [InlineData("N\u00e9e", "a complaint")]
    public void A_name_that_is_empty_or_not_ascii_is_refused_before_anything_is_written(string name, string complaint)
    {
        var writer = new PacketWriter();

        Assert.Throws<ArgumentException>(() => SupportActionCodecs.WriteAbuseLogRequest(writer, 1, name, 1, complaint));
        Assert.Empty(writer.ToArray());
    }

    [Fact]
    public void A_complaint_too_long_for_a_string16l_is_refused_before_anything_is_written()
    {
        var writer = new PacketWriter();

        Assert.Throws<ArgumentException>(() => SupportActionCodecs.WriteAbuseLogRequest(writer, 1, "Ann", 1, new string('x', 70000)));
        Assert.Empty(writer.ToArray());
    }

    [Fact]
    public void A_ping_response_is_the_header_alone()
    {
        var answer = AceWireWriters.GameEvent(Player, 2, 0x01EA, []);

        Assert.True(SupportEventCodecs.TryParsePingResponse(answer));
        Assert.False(SupportEventCodecs.TryParsePingResponse([.. answer, 0, 0, 0, 0]));
    }

    [Fact]
    public void The_four_storm_events_parse_their_stage_and_extent()
    {
        Assert.True(SupportEventCodecs.TryParsePortalStorm(0x02C9, Storm(0x02C9, BitConverter.GetBytes(0.4f)), out var brewing));
        Assert.Equal(new PortalStormEvent(PortalStormStage.Brewing, 0.4f), brewing);
        Assert.True(SupportEventCodecs.TryParsePortalStorm(0x02CA, Storm(0x02CA, BitConverter.GetBytes(0.6f)), out var imminent));
        Assert.Equal(new PortalStormEvent(PortalStormStage.Imminent, 0.6f), imminent);
        Assert.True(SupportEventCodecs.TryParsePortalStorm(0x02CB, Storm(0x02CB, []), out var stormed));
        Assert.Equal(new PortalStormEvent(PortalStormStage.Stormed, 0f), stormed);
        Assert.True(SupportEventCodecs.TryParsePortalStorm(0x02CC, Storm(0x02CC, []), out var subsided));
        Assert.Equal(new PortalStormEvent(PortalStormStage.Subsided, 0f), subsided);
    }

    [Fact]
    public void A_storm_event_of_the_wrong_length_is_malformed()
    {
        Assert.False(SupportEventCodecs.TryParsePortalStorm(0x02C9, Storm(0x02C9, []), out _));
        Assert.False(SupportEventCodecs.TryParsePortalStorm(0x02CA, Storm(0x02CA, new byte[8]), out _));
        Assert.False(SupportEventCodecs.TryParsePortalStorm(0x02CB, Storm(0x02CB, new byte[4]), out _));
        Assert.False(SupportEventCodecs.TryParsePortalStorm(0x02CC, Storm(0x02CC, new byte[1]), out _));
    }

    [Fact]
    public void The_dispatcher_routes_the_ping_answer_and_each_storm_stage()
    {
        var handler = new Recorder();

        Assert.Equal(DispatchOutcome.Decoded, InboundDispatcher.Dispatch(Context, AceWireWriters.GameEvent(Player, 1, 0x01EA, []), handler).Outcome);
        Assert.Equal(DispatchOutcome.Decoded, InboundDispatcher.Dispatch(Context, Storm(0x02C9, BitConverter.GetBytes(0.4f)), handler).Outcome);
        Assert.Equal(DispatchOutcome.Decoded, InboundDispatcher.Dispatch(Context, Storm(0x02CA, BitConverter.GetBytes(0.6f)), handler).Outcome);
        Assert.Equal(DispatchOutcome.Decoded, InboundDispatcher.Dispatch(Context, Storm(0x02CB, []), handler).Outcome);
        Assert.Equal(DispatchOutcome.Decoded, InboundDispatcher.Dispatch(Context, Storm(0x02CC, []), handler).Outcome);
        Assert.Equal(["ping", "Brewing:0.4", "Imminent:0.6", "Stormed:0", "Subsided:0"], handler.Calls);

        Assert.Equal(DispatchOutcome.Malformed, InboundDispatcher.Dispatch(Context, AceWireWriters.GameEvent(Player, 1, 0x01EA, new byte[4]), handler).Outcome);
        Assert.Equal(DispatchOutcome.Malformed, InboundDispatcher.Dispatch(Context, Storm(0x02C9, []), handler).Outcome);
        Assert.Equal(2, handler.Malformed.Count);
    }

    private static byte[] Storm(uint type, byte[] payload) => AceWireWriters.GameEvent(Player, 4, type, payload);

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

        public void OnPingResponse(in InboundContext context, in GameEventHeader header) => Calls.Add("ping");

        public void OnPortalStorm(in InboundContext context, in GameEventHeader header, in PortalStormEvent storm) =>
            Calls.Add(FormattableString.Invariant($"{storm.Stage}:{storm.Extent}"));

        public void OnMalformed(in InboundContext context, uint opcode, int length, string reason) => Malformed.Add(reason);
    }
}
