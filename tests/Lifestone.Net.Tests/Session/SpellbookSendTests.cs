using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Packets;
using Lifestone.Net.Session;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Net.Tests.Session;

/// <summary>
/// Retail gap S09: the spellbook and component page's wire. GameAction 0x01A8 RemoveSpell, 0x0286 SpellbookFilter and 0x0224 SetDesiredComponentLevel are written as ACE's handlers read them
/// (<c>GameActionMagicRemoveSpellId</c>, <c>GameActionSpellbookFilter</c>, <c>GameActionSetDesiredComponentLevel</c>: one u32, one u32, two u32s) and go out on the weenie queue with the next action sequence in the world,
/// refused outside it; GameEvent 0x01A8 MagicRemoveSpell (ACE's <c>GameEventMagicRemoveSpell</c>: u16 spell, u16 layer) reaches its own callback, and a body a byte long or short is malformed.
/// </summary>
public sealed class SpellbookSendTests
{
    private const uint Player = 0x50000001;

    private static byte[] Build(Action<PacketWriter> write)
    {
        var writer = new PacketWriter();
        write(writer);
        return writer.ToArray();
    }

    [Fact]
    public void The_three_bodies_are_the_envelope_then_exactly_the_fields_ACE_reads()
    {
        var remove = Build(w => SpellbookActionCodecs.WriteRemoveSpell(w, 7, 0x0C8B));
        Assert.Equal(16, remove.Length);
        Assert.Equal(0xF7B1u, BitConverter.ToUInt32(remove, 0));
        Assert.Equal(7u, BitConverter.ToUInt32(remove, 4));
        Assert.Equal(0x01A8u, BitConverter.ToUInt32(remove, 8));
        Assert.Equal(0x0C8Bu, BitConverter.ToUInt32(remove, 12));

        var filter = Build(w => SpellbookActionCodecs.WriteSpellbookFilter(w, 8, 0x3FF7));
        Assert.Equal(16, filter.Length);
        Assert.Equal(0x0286u, BitConverter.ToUInt32(filter, 8));
        Assert.Equal(0x3FF7u, BitConverter.ToUInt32(filter, 12));

        var level = Build(w => SpellbookActionCodecs.WriteSetDesiredComponentLevel(w, 9, 691, 5000));
        Assert.Equal(20, level.Length);
        Assert.Equal(0x0224u, BitConverter.ToUInt32(level, 8));
        Assert.Equal(691u, BitConverter.ToUInt32(level, 12));
        Assert.Equal(5000, BitConverter.ToInt32(level, 16));
    }

    [Fact]
    public void Each_send_goes_out_once_on_the_weenie_queue_with_the_next_action_sequence_in_the_world()
    {
        using var rig = new SessionRig();
        rig.ToWorld();

        var first = rig.Session.SendRemoveSpell(0x0C8B);
        var second = rig.Session.SendSpellbookFilter(0x3FF7);
        var third = rig.Session.SendSetDesiredComponentLevel(691, 50);
        rig.RunFor(TimeSpan.FromMilliseconds(200));

        var actions = rig.Tap.Messages.Where(m => m.Direction == MessageDirection.Outbound && BitConverter.ToUInt32(m.Body) == MessageOpcodes.GameAction).ToList();
        Assert.Equal(3, actions.Count);
        Assert.All(actions, a => Assert.Equal(MessageQueue.Weenie, a.Queue));
        Assert.Equal([GameActionTypes.RemoveSpell, GameActionTypes.SpellbookFilter, GameActionTypes.SetDesiredComponentLevel], actions.Select(a => BitConverter.ToUInt32(a.Body, 8)));
        var sequences = actions.Select(a => BitConverter.ToUInt32(a.Body, 4)).ToList();
        Assert.Equal(sequences[0] + 1, sequences[1]);
        Assert.Equal(sequences[1] + 1, sequences[2]);
        Assert.Equal([first.MessageSequence, second.MessageSequence, third.MessageSequence], actions.Select(a => a.Sequence));
        Assert.Equal(50, BitConverter.ToInt32(actions[2].Body, 16));
    }

    [Fact]
    public void Outside_the_world_each_send_throws_and_sends_nothing()
    {
        using var rig = new SessionRig();
        rig.ToCharacterSelect();
        var sent = rig.Tap.Outbound.Count();

        Assert.Contains("InWorld", Assert.Throws<InvalidOperationException>(() => rig.Session.SendRemoveSpell(1)).Message, StringComparison.Ordinal);
        Assert.Contains("InWorld", Assert.Throws<InvalidOperationException>(() => rig.Session.SendSpellbookFilter(1)).Message, StringComparison.Ordinal);
        Assert.Contains("InWorld", Assert.Throws<InvalidOperationException>(() => rig.Session.SendSetDesiredComponentLevel(691, 1)).Message, StringComparison.Ordinal);
        Assert.Equal(sent, rig.Tap.Outbound.Count());
    }

    [Fact]
    public void GameEvent_01A8_reaches_its_own_callback_and_a_byte_long_or_short_is_malformed()
    {
        var context = new InboundContext(3, MessageQueue.Ui, 99);
        var body = AceWireWriters.GameEvent(Player, 21, GameEventTypes.MagicRemoveSpell, [0x8B, 0x0C, 0x00, 0x00]);
        var handler = new RemoveSpellHandler();
        var result = InboundDispatcher.Dispatch(context, body, handler);
        Assert.Equal(new DispatchResult(DispatchOutcome.Decoded, MessageOpcodes.GameEvent, GameEventTypes.MagicRemoveSpell), result);
        Assert.Equal([new MagicRemoveSpellEvent(0x0C8B, 0)], handler.Removed);
        Assert.Equal(new GameEventHeader(Player, 21, GameEventTypes.MagicRemoveSpell), handler.Header);

        foreach (var bad in new[] { (byte[])[.. body, 0xAA], body[..^1] })
        {
            var malformed = new RemoveSpellHandler();
            Assert.Equal(DispatchOutcome.Malformed, InboundDispatcher.Dispatch(context, bad, malformed).Outcome);
            Assert.Empty(malformed.Removed);
            Assert.StartsWith("F7B0 GameEvent 0x01A8 MagicRemoveSpell", malformed.Reason, StringComparison.Ordinal);
        }
    }

    private sealed class RemoveSpellHandler : IInboundMessageHandler
    {
        public List<MagicRemoveSpellEvent> Removed { get; } = [];

        public GameEventHeader Header { get; private set; }

        public string? Reason { get; private set; }

        public void OnMagicRemoveSpell(in InboundContext context, in GameEventHeader header, in MagicRemoveSpellEvent message)
        {
            Removed.Add(message);
            Header = header;
        }

        public void OnMalformed(in InboundContext context, uint opcode, int length, string reason) => Reason = reason;

        public void OnUnknown(in InboundContext context, uint opcode, ReadOnlySpan<byte> body)
        {
        }

        public void OnGameEvent(in InboundContext context, in GameEventHeader header, ReadOnlySpan<byte> payload)
        {
        }
    }
}
