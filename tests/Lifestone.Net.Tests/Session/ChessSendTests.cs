using Lifestone.Net.Messages;
using Lifestone.Net.Session;
using Lifestone.Net.Types;

namespace Lifestone.Net.Tests.Session;

/// <summary>The five chess actions (the mini-game page) go out on the weenie queue with the next action sequence in the world, and are refused outside it.</summary>
public sealed class ChessSendTests
{
    [Fact]
    public void The_five_sends_reach_the_server_in_order_with_their_types()
    {
        using var rig = new SessionRig();
        rig.ToWorld();

        rig.Session.SendChessJoin(0x7A9B2002);
        rig.Session.SendChessMove(4, 1, 4, 3);
        rig.Session.SendChessStalemate(true);
        rig.Session.SendChessMovePass();
        var last = rig.Session.SendChessQuit();
        rig.RunFor(TimeSpan.FromMilliseconds(200));

        var actions = rig.Tap.Messages.Where(m => m.Direction == MessageDirection.Outbound && BitConverter.ToUInt32(m.Body) == MessageOpcodes.GameAction).TakeLast(5).ToArray();
        Assert.All(actions, a => Assert.Equal(MessageQueue.Weenie, a.Queue));
        Assert.Equal(
            [GameActionTypes.ChessJoin, GameActionTypes.ChessMove, GameActionTypes.ChessStalemate, GameActionTypes.ChessMovePass, GameActionTypes.ChessQuit],
            actions.Select(a => BitConverter.ToUInt32(a.Body, 8)));
        Assert.Equal([20, 28, 16, 12, 12], actions.Select(a => a.Body.Length));
        Assert.Equal(last.MessageSequence, actions[^1].Sequence);
    }

    [Fact]
    public void A_send_outside_the_world_is_refused_and_sends_nothing()
    {
        using var rig = new SessionRig();
        rig.ToCharacterSelect();
        var sent = rig.Tap.Outbound.Count();

        Assert.Contains("InWorld", Assert.Throws<InvalidOperationException>(() => rig.Session.SendChessJoin(1)).Message, StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() => rig.Session.SendChessMove(0, 0, 0, 1));
        Assert.Throws<InvalidOperationException>(() => rig.Session.SendChessQuit());
        Assert.Throws<InvalidOperationException>(() => rig.Session.SendChessMovePass());
        Assert.Throws<InvalidOperationException>(() => rig.Session.SendChessStalemate(false));
        Assert.Equal(sent, rig.Tap.Outbound.Count());
    }
}
