using System.Text;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Packets;
using Lifestone.Net.Session;
using Lifestone.Net.Tests.Session;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Net.Tests.Messages.Inventory;

/// <summary>
/// The salvage window's wire: GameEvent 0x02B4 as ACE writes it (<c>GameEventSalvageOperationsResult</c>: u32 skill, u32 0,
/// the count, then each <c>SalvageResultExtensions.Write</c> {u32 material, f64 workmanship, u32 units}, i32 aug) and as retail reads it
/// (<c>SalvageOperationsResultData::UnPack</c>, 11.6096 0x005CA770, a real not-salvageable list), the dispatcher's routing, and GameAction
/// 0x027D CreateTinkeringTool in ACE's reader order.
/// </summary>
public sealed class SalvageCodecTests
{
    private const uint Player = 0x50000001;
    private const uint Ust = 0x80000101;
    private static readonly InboundContext Context = new(3, MessageQueue.Ui, 99);

    internal static byte[] Results(uint sequence, uint skill, uint[] notSalvageable, (uint Material, double Workmanship, uint Units)[] results, int aug)
    {
        using var stream = new MemoryStream();
        using (var w = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true))
        {
            w.Write(skill);
            w.Write(notSalvageable.Length);
            foreach (var id in notSalvageable)
            {
                w.Write(id);
            }

            w.Write(results.Length);
            foreach (var (material, workmanship, units) in results)
            {
                w.Write(material);
                w.Write(workmanship);
                w.Write(units);
            }

            w.Write(aug);
        }

        return AceWireWriters.GameEvent(Player, sequence, 0x02B4, stream.ToArray());
    }

    [Fact]
    public void ACE_one_result_reads_the_skill_the_material_the_workmanship_and_the_aug_bonus()
    {
        var message = Results(4, 40, [], [(75, 8.0, 12)], 50);

        Assert.True(SalvageCodecs.TryParseSalvageResults(message, out var parsed, out var reason), reason);
        Assert.Equal(40u, parsed.Skill);
        Assert.Empty(parsed.NotSalvageable);
        Assert.Equal(new SalvageResultEntry(75, 8.0, 12), Assert.Single(parsed.Results));
        Assert.Equal(50, parsed.AugBonus);
    }

    [Fact]
    public void Two_results_keep_their_order_and_a_retail_not_salvageable_list_parses()
    {
        var message = Results(5, 18, [0x80000201, 0x80000202], [(75, 7.5, 3), (53, 8.25, 9)], 0);

        Assert.True(SalvageCodecs.TryParseSalvageResults(message, out var parsed, out var reason), reason);
        Assert.Equal([0x80000201u, 0x80000202u], parsed.NotSalvageable.ToArray());
        Assert.Equal([new SalvageResultEntry(75, 7.5, 3), new SalvageResultEntry(53, 8.25, 9)], parsed.Results.ToArray());
    }

    [Fact]
    public void A_short_count_and_trailing_bytes_are_refused_with_their_reason()
    {
        var message = Results(6, 40, [], [(75, 8.0, 12)], 0);

        Assert.False(SalvageCodecs.TryParseSalvageResults([.. message, 0], out _, out var longer));
        Assert.Contains("unread bytes", longer, StringComparison.Ordinal);
        Assert.False(SalvageCodecs.TryParseSalvageResults(message.AsSpan(0, message.Length - 4), out _, out var noAug));
        Assert.Contains("augmentation", noAug, StringComparison.Ordinal);
        var tooMany = Results(7, 40, [], [], 0);
        tooMany[^8] = 5; // the result count says 5 with 4 bytes left
        Assert.False(SalvageCodecs.TryParseSalvageResults(tooMany, out _, out var count));
        Assert.Contains("result count", count, StringComparison.Ordinal);
    }

    [Fact]
    public void The_dispatcher_routes_0x02B4_and_a_malformed_one_is_reported()
    {
        var handler = new Recorder();

        Assert.Equal(DispatchOutcome.Decoded, InboundDispatcher.Dispatch(Context, Results(1, 40, [], [(75, 8.0, 12)], 0), handler).Outcome);
        Assert.Equal(["salvage:40:1"], handler.Calls);

        var bad = InboundDispatcher.Dispatch(Context, Results(2, 40, [], [], 0).AsSpan(0, 20), handler);
        Assert.Equal(DispatchOutcome.Malformed, bad.Outcome);
        Assert.StartsWith("F7B0 GameEvent 0x02B4 SalvageOperationsResult: ", handler.Malformed[0], StringComparison.Ordinal);
    }

    [Fact]
    public void CreateTinkeringTool_is_the_tool_then_a_counted_item_list()
    {
        var writer = new PacketWriter();
        SalvageActionCodecs.WriteCreateTinkeringTool(writer, 9, Ust, [0x80000003, 0x80000002]);

        Assert.Equal(Convert.FromHexString("B1F70000" + "09000000" + "7D020000" + "01010080" + "02000000" + "03000080" + "02000080"), writer.ToArray());
    }

    [Fact]
    public void An_empty_list_throws_and_writes_nothing()
    {
        var writer = new PacketWriter();

        Assert.Throws<ArgumentException>(() => SalvageActionCodecs.WriteCreateTinkeringTool(writer, 1, Ust, []));
        Assert.Empty(writer.ToArray());
    }

    [Fact]
    public void The_session_sends_it_on_the_weenie_queue_in_the_world_and_refuses_it_outside()
    {
        using (var rig = new SessionRig())
        {
            rig.ToWorld();
            var ticket = rig.Session.SendCreateTinkeringTool(Ust, [0x80000003]);
            rig.RunFor(TimeSpan.FromMilliseconds(200));

            var action = Assert.Single(rig.Tap.Messages, m => m.Direction == MessageDirection.Outbound && BitConverter.ToUInt32(m.Body) == MessageOpcodes.GameAction);
            Assert.Equal(MessageQueue.Weenie, action.Queue);
            Assert.Equal(GameActionTypes.CreateTinkeringTool, BitConverter.ToUInt32(action.Body, 8));
            Assert.Equal(Ust, BitConverter.ToUInt32(action.Body, 12));
            Assert.Equal(1u, BitConverter.ToUInt32(action.Body, 16));
            Assert.Equal(ticket.MessageSequence, action.Sequence);
        }

        using (var rig = new SessionRig())
        {
            rig.ToCharacterSelect();
            var sent = rig.Tap.Outbound.Count();
            Assert.Contains("InWorld", Assert.Throws<InvalidOperationException>(() => rig.Session.SendCreateTinkeringTool(Ust, [1])).Message, StringComparison.Ordinal);
            Assert.Equal(sent, rig.Tap.Outbound.Count());
        }
    }

    private sealed class Recorder : IInboundMessageHandler
    {
        public List<string> Calls { get; } = [];

        public List<string> Malformed { get; } = [];

        public void OnSalvageResults(in InboundContext context, in GameEventHeader header, SalvageResultsMsg message) => Calls.Add($"salvage:{message.Skill}:{message.Results.Length}");

        public void OnMalformed(in InboundContext context, uint opcode, int length, string reason) => Malformed.Add(reason);
    }
}
