using System.Text;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Packets;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Net.Tests.Messages.Chess;

/// <summary>
/// ACE's chess event writers, written here from ACE's source independently of Lifestone.Net's codecs: <c>GameEventJoinGameResponse</c>, <c>GameEventStartGame</c>, <c>GameEventMoveResponse</c>
/// and <c>GameEventGameOver</c> (u32 board, i32), <c>GameEventOpponentStalemate</c> (u32 board, i32 colour, i32 on) and <c>GameEventOpponentTurn</c> (u32 board, i32 colour, then
/// <c>ChessMoveData.Write</c>: i32 type, u32 player, and for type 5 the two <c>ChessPieceCoord</c>).
/// </summary>
internal static class AceChessWriters
{
    public const uint Player = 0x50000001;

    public const uint Board = 0x7A9B2002;

    public static byte[] Two(uint type, uint board, int value) => Event(type, w =>
    {
        w.Write(board);
        w.Write(value);
    });

    public static byte[] Stalemate(uint board, int color, bool on) => Event(0x0285, w =>
    {
        w.Write(board);
        w.Write(color);
        w.Write(Convert.ToInt32(on));
    });

    public static byte[] FromTo(uint board, int color, uint player, int x0, int y0, int x1, int y1) => Event(0x0284, w =>
    {
        w.Write(board);
        w.Write(color);
        w.Write(5);
        w.Write(player);
        w.Write(x0);
        w.Write(y0);
        w.Write(x1);
        w.Write(y1);
    });

    public static byte[] Event(uint type, Action<BinaryWriter> payload)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true))
        {
            payload(writer);
        }

        return AceWireWriters.GameEvent(Player, 3, type, stream.ToArray());
    }
}

/// <summary>The chess codecs (the mini-game page) against ACE's writers, the dispatcher's six routes and its malformed path, and the five actions' bytes in ACE's reader order.</summary>
public sealed class ChessCodecTests
{
    private static readonly InboundContext Context = new(3, MessageQueue.Ui, 99);

    [Fact]
    public void The_join_answer_reads_a_team_or_the_refusal()
    {
        Assert.True(ChessCodecs.TryParseJoinGameResponse(AceChessWriters.Two(0x0281, AceChessWriters.Board, 0), out var white, out var reason), reason);
        Assert.Equal(new ChessJoinResponseEvent(AceChessWriters.Board, 0), white);
        Assert.True(ChessCodecs.TryParseJoinGameResponse(AceChessWriters.Two(0x0281, AceChessWriters.Board, -1), out var refused, out _));
        Assert.Equal(-1, refused.Team);
    }

    [Fact]
    public void Start_move_response_and_game_over_are_two_words()
    {
        Assert.True(ChessCodecs.TryParseStartGame(AceChessWriters.Two(0x0282, AceChessWriters.Board, 0), out var start, out _));
        Assert.Equal(new ChessStartGameEvent(AceChessWriters.Board, 0), start);
        Assert.True(ChessCodecs.TryParseMoveResponse(AceChessWriters.Two(0x0283, AceChessWriters.Board, 0x0401), out var ok, out _));
        Assert.Equal(0x0401, ok.Result);
        Assert.True(ChessCodecs.TryParseMoveResponse(AceChessWriters.Two(0x0283, AceChessWriters.Board, -1), out var bad, out _));
        Assert.Equal(-1, bad.Result);
        Assert.True(ChessCodecs.TryParseGameOver(AceChessWriters.Two(0x028C, 0, -2), out var over, out _));
        Assert.Equal(new ChessGameOverEvent(0, -2), over);
    }

    [Fact]
    public void The_stalemate_state_reads_an_offer_and_a_withdrawal()
    {
        Assert.True(ChessCodecs.TryParseOpponentStalemate(AceChessWriters.Stalemate(AceChessWriters.Board, 1, true), out var on, out var reason), reason);
        Assert.Equal(new ChessOpponentStalemateEvent(AceChessWriters.Board, 1, true), on);
        Assert.True(ChessCodecs.TryParseOpponentStalemate(AceChessWriters.Stalemate(AceChessWriters.Board, 1, false), out var off, out _));
        Assert.False(off.On);
    }

    [Fact]
    public void The_opponent_turn_reads_a_from_to_move_of_32_bytes()
    {
        var message = AceChessWriters.FromTo(AceChessWriters.Board, 1, 0x50000002, 4, 6, 4, 4);

        Assert.Equal(16 + 32, message.Length); // the F7B0 envelope, then board, colour, type, player and four coordinates
        Assert.True(ChessCodecs.TryParseOpponentTurn(message, out var turn, out var reason), reason);
        Assert.Equal(1, turn.Team);
        Assert.Equal(new ChessGameMove(5, 0x50000002, 4, 6, 4, 4, 0), turn.Move);
    }

    [Fact]
    public void The_opponent_turn_reads_the_other_move_types_by_their_sizes()
    {
        var grid = AceChessWriters.Event(0x0284, w => { w.Write(AceChessWriters.Board); w.Write(0); w.Write(4); w.Write(0u); w.Write(3); w.Write(5); });
        Assert.True(ChessCodecs.TryParseOpponentTurn(grid, out var g, out _));
        Assert.Equal((3, 5), (g.Move.X0, g.Move.Y0));

        var piece = AceChessWriters.Event(0x0284, w => { w.Write(AceChessWriters.Board); w.Write(0); w.Write(6); w.Write(0u); w.Write(0x80001234u); });
        Assert.True(ChessCodecs.TryParseOpponentTurn(piece, out var p, out _));
        Assert.Equal(0x80001234u, p.Move.Piece);

        var pass = AceChessWriters.Event(0x0284, w => { w.Write(AceChessWriters.Board); w.Write(0); w.Write(1); w.Write(0u); });
        Assert.True(ChessCodecs.TryParseOpponentTurn(pass, out var none, out _));
        Assert.Equal(1u, none.Move.Type);
    }

    [Fact]
    public void Short_and_trailing_bodies_are_refused_with_their_reason()
    {
        var turn = AceChessWriters.FromTo(AceChessWriters.Board, 1, 0, 4, 6, 4, 4);
        Assert.False(ChessCodecs.TryParseOpponentTurn(turn.AsSpan(0, turn.Length - 4), out _, out var cut));
        Assert.Contains("needs 16 bytes", cut, StringComparison.Ordinal);
        Assert.False(ChessCodecs.TryParseOpponentTurn([.. turn, 0], out _, out var trailing));
        Assert.Contains("unread bytes", trailing, StringComparison.Ordinal);

        var join = AceChessWriters.Two(0x0281, AceChessWriters.Board, 0);
        Assert.False(ChessCodecs.TryParseJoinGameResponse(join.AsSpan(0, join.Length - 1), out _, out var shortJoin));
        Assert.Contains("cut short", shortJoin, StringComparison.Ordinal);
        Assert.False(ChessCodecs.TryParseGameOver([.. join, 1, 0, 0, 0], out _, out var longOver));
        Assert.Contains("unread bytes", longOver, StringComparison.Ordinal);
        var stalemate = AceChessWriters.Stalemate(AceChessWriters.Board, 1, true);
        Assert.False(ChessCodecs.TryParseOpponentStalemate(stalemate.AsSpan(0, stalemate.Length - 4), out _, out var shortOffer));
        Assert.Contains("cut short", shortOffer, StringComparison.Ordinal);
        Assert.False(ChessCodecs.TryParseStartGame(stalemate, out _, out var startTrailing));
        Assert.Contains("unread bytes", startTrailing, StringComparison.Ordinal);
    }

    [Fact]
    public void The_dispatcher_routes_all_six_and_names_a_malformed_one()
    {
        var handler = new Recorder();
        var b = AceChessWriters.Board;
        byte[][] messages =
        [
            AceChessWriters.Two(0x0281, b, 0),
            AceChessWriters.Two(0x0282, b, 0),
            AceChessWriters.Two(0x0283, b, 1),
            AceChessWriters.FromTo(b, 1, 0, 4, 6, 4, 4),
            AceChessWriters.Stalemate(b, 1, true),
            AceChessWriters.Two(0x028C, b, -1),
        ];
        foreach (var m in messages)
        {
            Assert.Equal(DispatchOutcome.Decoded, InboundDispatcher.Dispatch(Context, m, handler).Outcome);
        }

        Assert.Equal(["join:0", "start:0", "move:1", "turn:4,6-4,4", "stalemate:True", "over:-1"], handler.Calls);

        var bad = InboundDispatcher.Dispatch(Context, AceChessWriters.Two(0x0283, b, 1).AsSpan(0, 20), handler);
        Assert.Equal(DispatchOutcome.Malformed, bad.Outcome);
        Assert.Equal(0x0283u, bad.EventType);
        Assert.StartsWith("F7B0 GameEvent 0x0283 MoveResponse: ", handler.Malformed[0], StringComparison.Ordinal);
    }

    [Fact]
    public void The_five_actions_are_what_ace_reads()
    {
        var join = new PacketWriter();
        ChessCodecs.WriteJoin(join, 9, AceChessWriters.Board);
        Assert.Equal(Convert.FromHexString("B1F70000" + "09000000" + "69020000" + "02209B7A" + "FFFFFFFF"), join.ToArray()); // CM_Game::Event_Join's team -1

        var move = new PacketWriter();
        ChessCodecs.WriteMove(move, 9, 4, 1, 4, 3);
        Assert.Equal(Convert.FromHexString("B1F70000" + "09000000" + "6B020000" + "04000000" + "01000000" + "04000000" + "03000000"), move.ToArray());

        var on = new PacketWriter();
        ChessCodecs.WriteStalemate(on, 9, true);
        Assert.Equal(Convert.FromHexString("B1F70000" + "09000000" + "6E020000" + "01000000"), on.ToArray());
        var off = new PacketWriter();
        ChessCodecs.WriteStalemate(off, 9, false);
        Assert.Equal(Convert.FromHexString("B1F70000" + "09000000" + "6E020000" + "00000000"), off.ToArray());

        var quit = new PacketWriter();
        ChessCodecs.WriteQuit(quit, 9);
        Assert.Equal(Convert.FromHexString("B1F70000" + "09000000" + "6A020000"), quit.ToArray());
        var pass = new PacketWriter();
        ChessCodecs.WriteMovePass(pass, 9);
        Assert.Equal(Convert.FromHexString("B1F70000" + "09000000" + "6D020000"), pass.ToArray());
    }

    private sealed class Recorder : IInboundMessageHandler
    {
        public List<string> Calls { get; } = [];

        public List<string> Malformed { get; } = [];

        public void OnChessJoinResponse(in InboundContext context, in GameEventHeader header, in ChessJoinResponseEvent message) => Calls.Add($"join:{message.Team}");

        public void OnChessStartGame(in InboundContext context, in GameEventHeader header, in ChessStartGameEvent message) => Calls.Add($"start:{message.Team}");

        public void OnChessMoveResponse(in InboundContext context, in GameEventHeader header, in ChessMoveResponseEvent message) => Calls.Add($"move:{message.Result}");

        public void OnChessOpponentTurn(in InboundContext context, in GameEventHeader header, in ChessOpponentTurnEvent message) =>
            Calls.Add($"turn:{message.Move.X0},{message.Move.Y0}-{message.Move.X1},{message.Move.Y1}");

        public void OnChessOpponentStalemate(in InboundContext context, in GameEventHeader header, in ChessOpponentStalemateEvent message) => Calls.Add($"stalemate:{message.On}");

        public void OnChessGameOver(in InboundContext context, in GameEventHeader header, in ChessGameOverEvent message) => Calls.Add($"over:{message.Winner}");

        public void OnMalformed(in InboundContext context, uint opcode, int length, string reason) => Malformed.Add(reason);
    }
}
