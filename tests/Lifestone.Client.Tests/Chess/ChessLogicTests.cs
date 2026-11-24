using System.Text;
using Lifestone.Client.Chess;

namespace Lifestone.Client.Tests.Chess;

/// <summary>
/// The client's chess rules (<see cref="ChessLogic"/>, retail's <c>CChessLogic</c> re-expressed): the start, every refusal code with a position that gives it, the special moves, check and mate,
/// the two glitch fixes against retail's behaviour, and the Lifestone helpers (the legal moves, the forced server move).
/// </summary>
public sealed class ChessLogicTests
{
    private static ChessSquare S(string name) => new(name[0] - 'a', name[1] - '1');

    private static ChessLogic Kings(string white = "e1", string black = "e8")
    {
        var logic = new ChessLogic();
        logic.Place(ChessPieceType.King, 0, S(white).X, S(white).Y);
        logic.Place(ChessPieceType.King, 1, S(black).X, S(black).Y);
        return logic;
    }

    private static void Put(ChessLogic logic, ChessPieceType type, int side, string at) => logic.Place(type, side, S(at).X, S(at).Y);

    private static int Play(ChessLogic logic, string from, string to)
    {
        logic.PrepareNewMove();
        var result = logic.Move(S(from), S(to));
        if (result > 0)
        {
            logic.CommitMoves();
        }

        return result;
    }

    private static string Picture(ChessLogic logic)
    {
        var text = new StringBuilder();
        for (var y = 7; y >= 0; y--)
        {
            for (var x = 0; x < 8; x++)
            {
                text.Append(logic.PieceAt(x, y) is { } p ? (char)((p.Side == 0 ? 'A' : 'a') + (int)p.Type) : '.');
            }

            text.Append('/');
        }

        return text.Append(logic.SideToMove).ToString();
    }

    [Fact]
    public void The_start_has_32_pieces_kings_first_and_white_has_20_moves()
    {
        var logic = new ChessLogic();
        logic.Reset();

        Assert.Equal(16, logic.PiecesOf(0).Count);
        Assert.Equal(16, logic.PiecesOf(1).Count);
        Assert.Equal(ChessPieceType.King, logic.PiecesOf(0)[0].Type);
        Assert.Equal(ChessPieceType.King, logic.PiecesOf(1)[0].Type);
        Assert.Equal(ChessPieceType.Queen, logic.PieceAt(S("d1"))!.Type);
        Assert.Equal(ChessPieceType.King, logic.PieceAt(S("e8"))!.Type);
        Assert.Equal(0, logic.SideToMove);
        var moves = logic.LegalMoves(0).ToList();
        Assert.Equal(20, moves.Count);
        Assert.Equal((S("a2"), S("a3")), moves[0]); // board order: file a first, then rank, each target in the same order
        Assert.Equal((S("b1"), S("a3")), moves[2]);
    }

    [Fact]
    public void Each_refusal_code_has_a_position_that_gives_it()
    {
        var logic = Kings();
        Put(logic, ChessPieceType.Rook, 0, "a1");
        Put(logic, ChessPieceType.Pawn, 0, "a2");
        Assert.Equal(ChessMoveResult.BadDirection, logic.Move(S("a1"), S("b2")));
        Assert.Equal(ChessMoveResult.NoPiece, logic.Move(S("c3"), S("c4")));
        Assert.Equal(ChessMoveResult.NotYours, logic.Move(S("e8"), S("e7")));
        Assert.Equal(ChessMoveResult.OffBoard, logic.Move(S("a1"), new ChessSquare(8, 0)));
        Assert.Equal(ChessMoveResult.OwnPiece, logic.Move(S("a1"), S("e1")));
        Assert.Equal(ChessMoveResult.Blocked, logic.Move(S("a1"), S("a4")));

        var pinned = Kings("e1", "a8");
        Put(pinned, ChessPieceType.Bishop, 0, "e2");
        Put(pinned, ChessPieceType.Rook, 1, "e7");
        Assert.Equal(ChessMoveResult.SelfCheck, pinned.Move(S("e2"), S("d3")));

        var lost = new ChessLogic();
        lost.Place(ChessPieceType.Rook, 0, 0, 0);
        lost.Place(ChessPieceType.King, 1, 4, 7);
        Assert.Equal(ChessMoveResult.BadBoard, lost.Move(S("a1"), S("a2")));
    }

    [Fact]
    public void No_move_from_the_start_gives_the_distance_refusal()
    {
        var logic = new ChessLogic();
        logic.Reset();
        for (var from = 0; from < 64; from++)
        {
            for (var to = 0; to < 64; to++)
            {
                var trial = logic.Snapshot();
                Assert.NotEqual(ChessMoveResult.BadDistance, trial.Move(new ChessSquare(from % 8, from / 8), new ChessSquare(to % 8, to / 8)));
            }
        }
    }

    [Fact]
    public void A_pawn_steps_one_or_two_and_only_one_after_it_moved()
    {
        var logic = new ChessLogic();
        logic.Reset();
        Assert.Equal(ChessMoveResult.ToEmpty, Play(logic, "e2", "e4"));
        Assert.Equal(ChessMoveResult.ToEmpty, Play(logic, "e7", "e6"));
        Assert.Equal(ChessMoveResult.BadDirection, logic.Snapshot().Move(S("e4"), S("e6"))); // two from a moved pawn, onto a piece: not an attack shape
        Assert.Equal(ChessMoveResult.ToEmpty, Play(logic, "d2", "d3"));
        Assert.Equal(ChessMoveResult.ToEmpty, Play(logic, "a7", "a6"));
        Assert.Equal(ChessMoveResult.BadDirection, logic.Move(S("d3"), S("d5")));
        Assert.Equal(ChessMoveResult.BadDirection, logic.Move(S("d3"), S("d2"))); // never backwards
    }

    [Fact]
    public void A_knight_jumps_and_a_bishop_is_blocked()
    {
        var logic = new ChessLogic();
        logic.Reset();
        Assert.Equal(ChessMoveResult.Blocked, logic.Move(S("c1"), S("e3")));
        Assert.Equal(ChessMoveResult.ToEmpty, Play(logic, "b1", "c3"));
        Assert.Equal(ChessMoveResult.ToEmpty, Play(logic, "g8", "f6"));
    }

    [Fact]
    public void A_capture_is_two_and_the_captured_piece_leaves_its_list()
    {
        var logic = new ChessLogic();
        logic.Reset();
        Play(logic, "e2", "e4");
        Play(logic, "d7", "d5");
        Assert.Equal(ChessMoveResult.ToOccupied, Play(logic, "e4", "d5"));
        Assert.Equal(15, logic.PiecesOf(1).Count);
        Assert.Equal(0, logic.PieceAt(S("d5"))!.Side);
    }

    [Fact]
    public void En_passant_is_three_only_right_after_the_double_step_and_takes_the_victim()
    {
        var logic = Kings();
        Put(logic, ChessPieceType.Pawn, 0, "e5");
        Put(logic, ChessPieceType.Pawn, 1, "d7");
        Put(logic, ChessPieceType.Pawn, 1, "h7");
        logic.SetSideToMove(1);
        var late = logic.Snapshot();

        Assert.Equal(ChessMoveResult.ToEmpty, Play(logic, "d7", "d5"));
        Assert.Equal(ChessMoveResult.EnPassant, Play(logic, "e5", "d6") & ChessMoveResult.KindMask);
        Assert.Null(logic.PieceAt(S("d5")));
        Assert.Equal(2, logic.PiecesOf(1).Count);

        Play(late, "d7", "d5");
        Play(late, "e1", "e2");
        Play(late, "h7", "h6");
        Assert.Equal(ChessMoveResult.BadDirection, late.Move(S("e5"), S("d6")));
    }

    [Fact]
    public void Castling_both_ways_and_each_castling_refusal()
    {
        static ChessLogic Castle(params (ChessPieceType Type, int Side, string At)[] more)
        {
            var logic = Kings("e1", "b8");
            Put(logic, ChessPieceType.Rook, 0, "a1");
            Put(logic, ChessPieceType.Rook, 0, "h1");
            foreach (var (type, side, at) in more)
            {
                Put(logic, type, side, at);
            }

            return logic;
        }

        var king = Castle();
        Assert.Equal(ChessMoveResult.ToEmpty, Play(king, "e1", "g1"));
        Assert.Equal(ChessPieceType.Rook, king.PieceAt(S("f1"))!.Type);
        Assert.Equal(ChessPieceType.King, king.PieceAt(S("g1"))!.Type);
        var queen = Castle();
        Assert.Equal(ChessMoveResult.ToEmpty, Play(queen, "e1", "c1"));
        Assert.Equal(ChessPieceType.Rook, queen.PieceAt(S("d1"))!.Type);

        Assert.Equal(ChessMoveResult.CastleThroughCheck, Castle((ChessPieceType.Rook, 1, "f8")).Move(S("e1"), S("g1")));
        Assert.Equal(ChessMoveResult.SelfCheck, Castle((ChessPieceType.Rook, 1, "g8")).Move(S("e1"), S("g1")));
        Assert.Equal(ChessMoveResult.Blocked, Castle((ChessPieceType.Knight, 0, "g1")).Move(S("e1"), S("g1")));

        var check = Castle((ChessPieceType.Rook, 1, "d7"));
        check.SetSideToMove(1);
        Assert.Equal(ChessMoveResult.Check, Play(check, "d7", "e7") & ChessMoveResult.Check);
        Assert.True(check.LastMoveWasCheck);
        Assert.Equal(ChessMoveResult.CastleOutOfCheck, check.Move(S("e1"), S("g1")));

        var kingMoved = Castle((ChessPieceType.Pawn, 1, "h7"));
        Play(kingMoved, "e1", "f1");
        Play(kingMoved, "b8", "b7");
        Play(kingMoved, "f1", "e1");
        Play(kingMoved, "b7", "b8");
        Assert.Equal(ChessMoveResult.CastleAfterMoving, kingMoved.Move(S("e1"), S("g1")));

        var rookMoved = Castle();
        Play(rookMoved, "h1", "h2");
        Play(rookMoved, "b8", "b7");
        Play(rookMoved, "h2", "h1");
        Play(rookMoved, "b7", "b8");
        Assert.Equal(ChessMoveResult.CastleAfterMoving, rookMoved.Move(S("e1"), S("g1")));
        Assert.Equal(ChessMoveResult.ToEmpty, rookMoved.Move(S("e1"), S("c1"))); // the other rook has not moved
    }

    [Fact]
    public void Promotion_sets_its_bit_and_the_queen_adds_the_check_it_gives()
    {
        var logic = Kings("e1", "h8");
        Put(logic, ChessPieceType.Pawn, 0, "a7");
        logic.PrepareNewMove();
        var result = logic.Move(S("a7"), S("a8"));
        Assert.Equal(ChessMoveResult.Promotion | ChessMoveResult.ToEmpty, result);
        var promoted = logic.Promote(S("a8"), result);
        logic.CommitMoves();
        Assert.Equal(ChessPieceType.Queen, logic.PieceAt(S("a8"))!.Type);
        Assert.Equal(ChessMoveResult.Check, promoted & ChessMoveResult.Check);
        Assert.DoesNotContain(logic.PiecesOf(0), static p => p.Type == ChessPieceType.Pawn);
    }

    [Fact]
    public void The_fools_mate_is_checkmate_under_both_rules()
    {
        foreach (var retail in new[] { false, true })
        {
            var logic = new ChessLogic { RetailCheckmate = retail };
            logic.Reset();
            Play(logic, "f2", "f3");
            Play(logic, "e7", "e5");
            Play(logic, "g2", "g4");
            var mate = Play(logic, "d8", "h4");
            Assert.Equal(ChessMoveResult.Checkmate, mate & ChessMoveResult.Checkmate);
            Assert.True(logic.InCheckmate(0));
            Assert.Empty(logic.LegalMoves(0));
        }
    }

    [Fact]
    public void A_pawn_check_answered_only_en_passant_is_check_by_default_and_mate_under_the_retail_rule()
    {
        static ChessLogic Trap(bool retail)
        {
            var logic = Kings("a4", "h8");
            logic.RetailCheckmate = retail;
            Put(logic, ChessPieceType.Pawn, 0, "a3");
            Put(logic, ChessPieceType.Pawn, 0, "b3");
            Put(logic, ChessPieceType.Knight, 0, "b4");
            Put(logic, ChessPieceType.Pawn, 0, "a5");
            Put(logic, ChessPieceType.Pawn, 1, "c6");
            Put(logic, ChessPieceType.Pawn, 1, "b7");
            logic.SetSideToMove(1);
            return logic;
        }

        var fixedRule = Trap(retail: false);
        Assert.Equal(ChessMoveResult.Check | ChessMoveResult.ToEmpty, Play(fixedRule, "b7", "b5"));
        Assert.Contains((S("a5"), S("b6")), fixedRule.LegalMoves(0));

        var retailRule = Trap(retail: true);
        Assert.Equal(ChessMoveResult.Checkmate | ChessMoveResult.ToEmpty, Play(retailRule, "b7", "b5"));
    }

    [Fact]
    public void The_full_restore_lets_the_player_move_again_and_retails_board_copy_does_not()
    {
        var logic = new ChessLogic();
        logic.Reset();
        logic.PrepareNewMove();
        var before = logic.Snapshot();
        Assert.True(logic.Move(S("e2"), S("e4")) > 0);
        logic.Restore(before);
        Assert.Equal(0, logic.SideToMove);
        Assert.False(logic.PieceAt(S("e2"))!.Moved);
        Assert.True(logic.Move(S("e2"), S("e4")) > 0);

        var retail = new ChessLogic();
        retail.Reset();
        retail.PrepareNewMove();
        Assert.True(retail.Move(S("e2"), S("e4")) > 0);
        retail.UndoMovesRetail();
        Assert.NotNull(retail.PieceAt(S("e2"))); // the drawing is back
        Assert.Equal(1, retail.SideToMove); // the turn is not
        Assert.Equal(ChessMoveResult.NotYours, retail.Move(S("d2"), S("d4")));
    }

    [Fact]
    public void A_refused_move_keeps_the_side_to_move_so_the_players_next_move_is_not_his()
    {
        var logic = new ChessLogic();
        logic.Reset();
        Play(logic, "e2", "e4");
        Assert.Equal(ChessMoveResult.Blocked, logic.Move(S("f8"), S("b4"))); // the opponent's move the client refuses
        Assert.Equal(ChessMoveResult.NotYours, logic.Snapshot().Move(S("d2"), S("d4"))); // glitch G5's cause

        Assert.True(logic.ForceMove(S("f8"), S("b4")) > 0);
        Assert.Equal(0, logic.SideToMove);
        Assert.True(logic.Move(S("g1"), S("f3")) > 0);
    }

    [Fact]
    public void A_forced_move_leaves_the_board_an_accepted_move_leaves()
    {
        static void Same(ChessLogic position, string from, string to)
        {
            var moved = position.Snapshot();
            var forced = position.Snapshot();
            moved.PrepareNewMove();
            var expected = moved.Move(S(from), S(to));
            Assert.True(expected > 0, $"{from}-{to} is not legal here");
            moved.CommitMoves();
            forced.PrepareNewMove();
            Assert.Equal(expected, forced.ForceMove(S(from), S(to)));
            forced.CommitMoves();
            Assert.Equal(Picture(moved), Picture(forced));
        }

        var start = new ChessLogic();
        start.Reset();
        Same(start, "g1", "f3");

        var capture = new ChessLogic();
        capture.Reset();
        Play(capture, "e2", "e4");
        Play(capture, "d7", "d5");
        Same(capture, "e4", "d5");

        var passant = Kings();
        Put(passant, ChessPieceType.Pawn, 0, "e5");
        Put(passant, ChessPieceType.Pawn, 1, "d7");
        passant.SetSideToMove(1);
        Play(passant, "d7", "d5");
        Same(passant, "e5", "d6");

        var castle = Kings("e1", "a8");
        Put(castle, ChessPieceType.Rook, 0, "h1");
        Same(castle, "e1", "g1");

        var promote = Kings("e1", "h8");
        Put(promote, ChessPieceType.Pawn, 0, "a7");
        Same(promote, "a7", "a8");

        Assert.Equal(ChessMoveResult.NoPiece, start.Snapshot().ForceMove(S("e4"), S("e5")));
    }

    [Fact]
    public void The_legal_moves_are_the_moves_a_fresh_copy_accepts_at_every_ply_of_a_game()
    {
        var logic = new ChessLogic();
        logic.Reset();
        for (var ply = 0; ply < 80; ply++)
        {
            var side = logic.SideToMove;
            var expected = new List<(ChessSquare, ChessSquare)>();
            for (var x = 0; x < 8; x++)
            {
                for (var y = 0; y < 8; y++)
                {
                    if (logic.PieceAt(x, y) is not { } piece || piece.Side != side)
                    {
                        continue;
                    }

                    for (var target = 0; target < 64; target++)
                    {
                        var to = new ChessSquare(target / 8, target % 8);
                        if (to != new ChessSquare(x, y) && logic.Snapshot().Move(new ChessSquare(x, y), to) > 0)
                        {
                            expected.Add((new ChessSquare(x, y), to));
                        }
                    }
                }
            }

            var moves = logic.LegalMoves(side).ToList();
            Assert.Equal(expected, moves);
            if (moves.Count == 0)
            {
                break;
            }

            var (from, dest) = moves[(ply * 7 + 3) % moves.Count];
            Assert.True(Play(logic, $"{(char)('a' + from.X)}{from.Y + 1}", $"{(char)('a' + dest.X)}{dest.Y + 1}") > 0);
        }
    }

    [Fact]
    public void Reset_after_a_game_with_black_to_move_gives_white_to_move()
    {
        var logic = new ChessLogic();
        logic.Reset();
        Play(logic, "e2", "e4");
        Assert.Equal(1, logic.SideToMove);
        logic.Reset();
        Assert.Equal(0, logic.SideToMove);
        Assert.Equal(ChessSquare.None, logic.EnPassantAttackSite);
        Assert.False(logic.LastMoveWasCheck);
    }
}
