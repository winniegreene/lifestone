using System.Text;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Packets;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Net.Tests.Messages.Contracts;

/// <summary>
/// ACE's contract writers (quest page e1), written here from ACE's source (@95ef426d) independently of Lifestone.Net's codecs: <c>ContractTrackerExtensions.Write</c>
/// (<c>Network/Structure/ContractTracker.cs</c> 168-179: u32 version, u32 id, u32 stage, f64 done, f64 repeats), <c>ContractManagerExtensions.Write</c>
/// (<c>WorldObjects/Managers/ContractManager.cs</c> 255-271: <c>PackableHashTable.WriteHeader</c> u16 count and u16 32 buckets, then the u32 key and the tracker) and
/// <c>GameEventSendClientContractTracker</c> (13-15: the tracker, then <c>Convert.ToUInt32</c> of the delete and the display flags).
/// </summary>
internal static class AceContractWriters
{
    public const uint Player = 0x50000001;

    public static byte[] Table(uint sequence, params (uint Version, uint Id, uint Stage, double Done, double Repeats)[] trackers) =>
        Event(sequence, 0x0314, w =>
        {
            w.Write((ushort)trackers.Length);
            w.Write((ushort)32);
            foreach (var t in trackers)
            {
                w.Write(t.Id);
                Tracker(w, t);
            }
        });

    public static byte[] One(uint sequence, (uint Version, uint Id, uint Stage, double Done, double Repeats) tracker, bool delete, bool display = false) =>
        Event(sequence, 0x0315, w =>
        {
            Tracker(w, tracker);
            w.Write(Convert.ToUInt32(delete));
            w.Write(Convert.ToUInt32(display));
        });

    private static void Tracker(BinaryWriter w, (uint Version, uint Id, uint Stage, double Done, double Repeats) t)
    {
        w.Write(t.Version);
        w.Write(t.Id);
        w.Write(t.Stage);
        w.Write(t.Done);
        w.Write(t.Repeats);
    }

    private static byte[] Event(uint sequence, uint type, Action<BinaryWriter> payload)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true))
        {
            payload(writer);
        }

        return AceWireWriters.GameEvent(Player, sequence, type, stream.ToArray());
    }
}

/// <summary>The contract tracker codecs (quest page e1) against ACE's writers, the dispatcher's routing and malformed path, and the abandon action's bytes in ACE's reader order.</summary>
public sealed class ContractCodecTests
{
    private static readonly InboundContext Context = new(3, MessageQueue.Ui, 99);

    [Fact]
    public void The_table_reads_every_tracker_in_wire_order()
    {
        var message = AceContractWriters.Table(7, (0, 183, 2, 0, 0), (0, 50, 3, 0, 72_000.5), (0, 297, 9, 0, 0));

        Assert.True(ContractCodecs.TryParseTrackerTable(message, out var table, out var reason), reason);
        Assert.Equal((ushort)32, table.Buckets);
        Assert.Equal(3, table.Entries.Length);
        Assert.Equal((183u, new ContractTrackerDesc(0, 183, 2, 0, 0)), table.Entries[0]);
        Assert.Equal(new ContractTrackerDesc(0, 50, 3, 0, 72_000.5), table.Entries[1].Tracker);
        Assert.Equal(9u, table.Entries[2].Tracker.Stage);
    }

    [Fact]
    public void An_empty_table_is_the_header_alone()
    {
        var message = AceContractWriters.Table(1);

        Assert.Equal(Convert.FromHexString("B0F70000" + "01000050" + "01000000" + "14030000" + "0000" + "2000"), message);
        Assert.True(ContractCodecs.TryParseTrackerTable(message, out var table, out _));
        Assert.Empty(table.Entries);
    }

    [Fact]
    public void A_table_a_byte_longer_or_shorter_or_with_a_repeated_key_is_refused_with_its_reason()
    {
        var message = AceContractWriters.Table(7, (0, 183, 2, 0, 0));

        Assert.False(ContractCodecs.TryParseTrackerTable([.. message, 0], out _, out var longer));
        Assert.Contains("unread bytes", longer, StringComparison.Ordinal);
        Assert.False(ContractCodecs.TryParseTrackerTable(message.AsSpan(0, message.Length - 1), out _, out var shorter));
        Assert.Contains("cannot fit", shorter, StringComparison.Ordinal);
        Assert.False(ContractCodecs.TryParseTrackerTable(AceContractWriters.Table(8, (0, 183, 2, 0, 0), (0, 183, 1, 0, 0)), out _, out var twice));
        Assert.Contains("appears twice", twice, StringComparison.Ordinal);

        var noBuckets = AceWireWriters.GameEvent(AceContractWriters.Player, 9, 0x0314, Convert.FromHexString("0100" + "0000" + "B7000000" + "00000000B7000000020000000000000000000000000000000000000000000000"));
        Assert.False(ContractCodecs.TryParseTrackerTable(noBuckets, out _, out var none));
        Assert.Contains("no buckets", none, StringComparison.Ordinal);
    }

    [Fact]
    public void One_tracker_carries_its_delete_and_display_words()
    {
        var message = AceContractWriters.One(4, (0, 184, 3, 0, 3_600.25), delete: true);

        Assert.Equal(12 + 4 + ContractTrackerDesc.Size + 8, message.Length); // F7B0 envelope (opcode, guid, sequence, type), then 28 + 8 bytes
        Assert.True(ContractCodecs.TryParseTracker(message, out var tracker, out var reason), reason);
        Assert.Equal(new ContractTrackerDesc(0, 184, 3, 0, 3_600.25), tracker.Tracker);
        Assert.True(tracker.Delete);
        Assert.False(tracker.SetAsDisplay);
        Assert.False(ContractCodecs.TryParseTracker(message.AsSpan(0, message.Length - 4), out _, out var cut));
        Assert.Contains("display", cut, StringComparison.Ordinal);
        Assert.False(ContractCodecs.TryParseTracker([.. message, 1, 0, 0, 0], out _, out var trailing));
        Assert.Contains("unread bytes", trailing, StringComparison.Ordinal);
    }

    [Fact]
    public void The_dispatcher_routes_both_events_and_names_a_malformed_one()
    {
        var handler = new Recorder();

        Assert.Equal(DispatchOutcome.Decoded, InboundDispatcher.Dispatch(Context, AceContractWriters.Table(1, (0, 183, 2, 0, 0)), handler).Outcome);
        Assert.Equal(DispatchOutcome.Decoded, InboundDispatcher.Dispatch(Context, AceContractWriters.One(2, (0, 183, 2, 0, 0), delete: false), handler).Outcome);
        Assert.Equal(["table:1", "tracker:183:0"], handler.Calls);

        var bad = InboundDispatcher.Dispatch(Context, AceContractWriters.One(3, (0, 183, 2, 0, 0), delete: true).AsSpan(0, 30), handler);
        Assert.Equal(DispatchOutcome.Malformed, bad.Outcome);
        Assert.Equal(0x0315u, bad.EventType);
        Assert.StartsWith("F7B0 GameEvent 0x0315 SendClientContractTracker: ", handler.Malformed[0], StringComparison.Ordinal);
        var badTable = InboundDispatcher.Dispatch(Context, [.. AceContractWriters.Table(4), 0], handler);
        Assert.Equal(DispatchOutcome.Malformed, badTable.Outcome);
        Assert.StartsWith("F7B0 GameEvent 0x0314 SendClientContractTrackerTable: ", handler.Malformed[1], StringComparison.Ordinal);
    }

    [Fact]
    public void Abandon_is_the_contract_id_after_the_header()
    {
        var writer = new PacketWriter();
        ContractCodecs.WriteAbandonContract(writer, 9, 183);

        // F7B1, sequence 9, type 0x0316 (CM_Social::Event_AbandonContract packs 790), then the id ACE reads with one ReadUInt32.
        Assert.Equal(Convert.FromHexString("B1F70000" + "09000000" + "16030000" + "B7000000"), writer.ToArray());
    }

    private sealed class Recorder : IInboundMessageHandler
    {
        public List<string> Calls { get; } = [];

        public List<string> Malformed { get; } = [];

        public void OnContractTrackerTable(in InboundContext context, in GameEventHeader header, ContractTrackerTableMsg message) => Calls.Add($"table:{message.Entries.Length}");

        public void OnContractTracker(in InboundContext context, in GameEventHeader header, in ContractTrackerEvent message) => Calls.Add($"tracker:{message.Tracker.ContractId}:{message.DeleteContract}");

        public void OnMalformed(in InboundContext context, uint opcode, int length, string reason) => Malformed.Add(reason);
    }
}
