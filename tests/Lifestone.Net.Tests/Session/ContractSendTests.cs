using Lifestone.Net.Messages;
using Lifestone.Net.Session;
using Lifestone.Net.Types;

namespace Lifestone.Net.Tests.Session;

/// <summary>Quest page e1: GameAction 0x0316 AbandonContract goes out on the weenie queue with the next action sequence in the world, and is refused outside it.</summary>
public sealed class ContractSendTests
{
    [Fact]
    public void Abandon_reaches_the_server_as_ACE_reads_it_on_the_weenie_queue()
    {
        using var rig = new SessionRig();
        rig.ToWorld();

        var ticket = rig.Session.SendAbandonContract(183);
        rig.RunFor(TimeSpan.FromMilliseconds(200));

        var action = Assert.Single(rig.Tap.Messages, m => m.Direction == MessageDirection.Outbound && BitConverter.ToUInt32(m.Body) == MessageOpcodes.GameAction);
        Assert.Equal(MessageQueue.Weenie, action.Queue);
        Assert.Equal(16, action.Body.Length);
        Assert.Equal(GameActionTypes.AbandonContract, BitConverter.ToUInt32(action.Body, 8));
        Assert.Equal(183u, BitConverter.ToUInt32(action.Body, 12));
        Assert.Equal(ticket.MessageSequence, action.Sequence);
    }

    [Fact]
    public void Abandon_refuses_a_session_outside_the_world_and_sends_nothing()
    {
        using var rig = new SessionRig();
        rig.ToCharacterSelect();
        var sent = rig.Tap.Outbound.Count();

        Assert.Contains("InWorld", Assert.Throws<InvalidOperationException>(() => rig.Session.SendAbandonContract(183)).Message, StringComparison.Ordinal);
        Assert.Equal(sent, rig.Tap.Outbound.Count());
    }
}
