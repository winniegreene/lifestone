using System.Numerics;
using Lifestone.Client.Chess;
using Lifestone.Client.Session;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.StandIn;
using Lifestone.Net.Messages;
using Lifestone.Tests.Shared;

namespace Lifestone.Client.Tests.Session;

/// <summary>
/// The stand-in's chess match (<c>StandInWorld.Chess.cs</c>, ACE's <c>ChessMatch</c> for one board with a labelled placeholder second player, and the server mod's <c>ChessEndGuard</c>): join, start, a move
/// answered and the opponent's turn, a refused move, an unknown board unanswered, the stalemate, the quit while waiting and in progress, either side mated, the stalemated placeholder, and the end of the game
/// mode two seconds after a result, each through the real Action API and the read model.
/// </summary>
public sealed class StandInChessTests
{
    private const uint Board = 0x7A9B2002;

    private sealed class Rig : IDisposable
    {
        private readonly ManualTimeProvider _time = new();

        public Rig(bool opponent = true, bool place = true)
        {
            Log = new RecordingLogSink();
            var visit = new StandInVisit { EnterAfter = 0.2, UnhideAfter = 1.0 };
            Session = GameSession.Offline(
                h =>
                {
                    StandInSessions.CharacterSelect(h, new StandInCharacter("Stand-in Alpha"));
                    StandInSessions.PlayerVisits(h, visit);
                    StandInSessions.AnswerWorld(h, visit);
                },
                _time,
                Log);
            Run(3.0);
            Session.Events.Subscribe<ChessGameOver>((in ChessGameOver e) => Overs.Add(e));
            Server = StandInSessions.Server(Session.Reducer);
            Server.ChessOpponent = opponent;
            if (place)
            {
                Assert.NotNull(Server.PlaceChessBoard(Board, new Vector3(0, 3, 0)));
                Run(0.5);
            }
        }

        public RecordingLogSink Log { get; }

        /// <summary>Every GameOver the session published, in order.</summary>
        public List<ChessGameOver> Overs { get; } = [];

        public GameSession Session { get; }

        public StandInServer Server { get; }

        public StandInWorld World => Session.Reducer.LocalResponder!.World!;

        public MiniGameState Game => Session.State.MiniGame;

        public void Run(double seconds)
        {
            for (var t = 0.0; t < seconds - 1e-9; t += 0.1)
            {
                _time.Advance(TimeSpan.FromSeconds(0.1));
                Session.Tick(Session.Clock.Now);
            }
        }

        public ActionHandle Join()
        {
            var join = Session.Actions.ChessJoin(Board, ActionSource.Ui);
            Run(1.0);
            return join;
        }

        public void Dispose() => Session.Dispose();
    }

    [Fact]
    public void The_board_is_a_stuck_gameboard_with_its_weenie_s_art()
    {
        using var rig = new Rig();
        Assert.True(rig.Session.State.Objects.TryGet(Board, out var board));
        Assert.Equal(StandInChessBoard.Name, board.Name);
        Assert.Equal(StandInChessBoard.GameboardItemType, board.ItemType);
    }

    [Fact]
    public void A_join_is_answered_white_and_the_placeholder_starts_the_game_and_says_so()
    {
        using var rig = new Rig();
        var join = rig.Join();

        Assert.Equal(ActionOutcomeKind.Confirmed, join.Outcome!.Value.Kind);
        Assert.Equal((0, 0), (rig.Game.Team, rig.Game.FirstTeam));
        Assert.Equal([GameActionTypes.ChessJoin], rig.Server.ChessSends.Select(static s => s.Type));
        var chat = rig.Session.State.Chat;
        Assert.Contains(Enumerable.Range(0, chat.Count).Select(i => chat[i].Text), static t => t == StandInWorld.ChessOpponentLine);
        Assert.Single(rig.Log.Entries, static e => e.Message.Contains("TODO(chess-standin-opponent)", StringComparison.Ordinal));

        var again = rig.Join();
        Assert.Equal(ActionOutcomeKind.ServerError, again.Outcome!.Value.Kind);
    }

    [Fact]
    public void Without_the_opponent_the_player_waits_and_a_quit_ends_with_no_game()
    {
        using var rig = new Rig(opponent: false);
        rig.Join();
        Assert.Null(rig.Game.FirstTeam);

        var move = rig.Session.Actions.ChessMove(4, 1, 4, 3, ActionSource.Ui);
        rig.Run(1.0);
        Assert.Null(move.Outcome); // ACE drops a move outside a game in progress
        Assert.Contains("chess-move-dropped", rig.World.AnswerLog);

        rig.Session.Actions.ChessQuit(ActionSource.Ui);
        rig.Run(4.0);
        Assert.Equal([new ChessGameOver(Board, -2)], rig.Overs); // ACE's own -2 ends the game mode; no second one follows
    }

    [Fact]
    public void A_move_is_answered_then_the_opponent_plays_its_first_legal_move()
    {
        using var rig = new Rig();
        rig.Join();
        var move = rig.Session.Actions.ChessMove(4, 1, 4, 3, ActionSource.Ui);
        rig.Run(2.0);

        Assert.Equal(ActionOutcomeKind.Confirmed, move.Outcome!.Value.Kind);
        Assert.Equal(ChessMoveResult.ToEmpty, rig.Game.LastMoveResult);
        Assert.Equal(new ChessMove(ChessMoveKind.FromTo, StandInWorld.ChessOpponentGuid, 0, 6, 0, 4, 0), rig.Game.LastOpponentMove); // a7-a5: black's first legal move in board order (file, then rank, each target likewise)
        Assert.Equal((12u, 28u), (rig.Server.ChessSends[^1].First, rig.Server.ChessSends[^1].Second));
    }

    [Fact]
    public void A_refused_move_is_answered_with_its_code_and_the_opponent_does_not_move()
    {
        using var rig = new Rig();
        rig.Join();
        var illegal = rig.Session.Actions.ChessMove(4, 1, 4, 4, ActionSource.Ui);
        rig.Run(1.0);
        Assert.Equal(ActionOutcomeKind.ServerError, illegal.Outcome!.Value.Kind);
        Assert.Equal(ChessMoveResult.BadDirection, rig.Game.LastMoveResult);

        rig.Server.RefuseNextChessMove(ChessMoveResult.Invalid);
        rig.Session.Actions.ChessMove(4, 1, 4, 3, ActionSource.Ui);
        rig.Run(2.0);
        Assert.Equal(ChessMoveResult.Invalid, rig.Game.LastMoveResult);
        Assert.Null(rig.Game.LastOpponentMove);
    }

    [Fact]
    public void An_unknown_board_gets_no_answer()
    {
        using var rig = new Rig(place: false);
        var join = rig.Join();
        Assert.Null(join.Outcome);
        Assert.Contains("chess-join-unanswered", rig.World.AnswerLog);
    }

    [Fact]
    public void A_quit_in_progress_gives_the_game_to_black_and_leaves_the_game_mode_two_seconds_later()
    {
        using var rig = new Rig();
        rig.Join();
        rig.Session.Actions.ChessQuit(ActionSource.Ui);
        rig.Run(1.0);
        Assert.Equal([new ChessGameOver(Board, 1)], rig.Overs);

        rig.Run(StandInWorld.ChessExitDelaySeconds);
        Assert.Equal([new ChessGameOver(Board, 1), new ChessGameOver(0, -2)], rig.Overs);
        Assert.Equal((0u, -2), (rig.Game.Board, rig.Game.Winner));
    }

    [Fact]
    public void A_new_game_within_the_two_seconds_gets_no_end_of_the_game_mode()
    {
        using var rig = new Rig();
        rig.Join();
        rig.Session.Actions.ChessQuit(ActionSource.Ui);
        rig.Run(1.0);
        rig.Join();
        rig.Run(StandInWorld.ChessExitDelaySeconds);
        Assert.Equal([new ChessGameOver(Board, 1)], rig.Overs);
        Assert.Equal(Board, rig.Game.Board);
    }

    [Fact]
    public void A_mated_placeholder_loses_and_a_stalemated_one_offers_a_stalemate_the_player_can_take()
    {
        using var mate = new Rig();
        mate.Join();
        var game = mate.World.ChessGame!;
        game.Clear();
        game.Place(ChessPieceType.King, 0, 6, 5); // g6
        game.Place(ChessPieceType.King, 1, 7, 7); // h8
        game.Place(ChessPieceType.Queen, 0, 0, 6); // a7
        mate.Session.Actions.ChessMove(0, 6, 6, 6, ActionSource.Ui); // Qg7 mate
        mate.Run(2.0);
        Assert.Equal(ChessMoveResult.Checkmate, mate.Game.LastMoveResult & ChessMoveResult.Checkmate);
        Assert.Equal(new ChessGameOver(Board, 0), Assert.Single(mate.Overs));
        mate.Run(StandInWorld.ChessExitDelaySeconds);
        Assert.Equal(new ChessGameOver(0, -2), mate.Overs[^1]);

        using var stale = new Rig();
        stale.Join();
        var draw = stale.World.ChessGame!;
        draw.Clear();
        draw.Place(ChessPieceType.King, 0, 5, 6); // f7
        draw.Place(ChessPieceType.King, 1, 7, 7); // h8
        draw.Place(ChessPieceType.Queen, 0, 0, 5); // a6
        stale.Session.Actions.ChessMove(0, 5, 6, 5, ActionSource.Ui); // Qg6: no check, no move
        stale.Run(2.0);
        Assert.True(stale.Game.OpponentOffersStalemate);
        stale.Session.Actions.ChessStalemate(true, ActionSource.Ui);
        stale.Run(1.0 + StandInWorld.ChessExitDelaySeconds);
        Assert.Equal([new ChessGameOver(Board, -1), new ChessGameOver(0, -2)], stale.Overs);
    }

    [Fact]
    public void A_mated_player_loses_once_the_opponent_s_move_has_arrived()
    {
        using var rig = new Rig();
        rig.Join();
        var game = rig.World.ChessGame!;
        game.Clear();
        game.Place(ChessPieceType.King, 0, 6, 0); // g1
        game.Place(ChessPieceType.Pawn, 0, 5, 1); // f2
        game.Place(ChessPieceType.Pawn, 0, 6, 1); // g2
        game.Place(ChessPieceType.Pawn, 0, 7, 1); // h2
        game.Place(ChessPieceType.Pawn, 0, 7, 3); // h4
        game.Place(ChessPieceType.King, 1, 7, 7); // h8
        game.Place(ChessPieceType.Queen, 1, 0, 7); // a8: its first legal move in board order is Qa1, the back-rank mate
        rig.Session.Actions.ChessMove(7, 3, 7, 4, ActionSource.Ui); // h5
        rig.Run(2.0 + StandInWorld.ChessExitDelaySeconds);

        Assert.Equal(new ChessMove(ChessMoveKind.FromTo, StandInWorld.ChessOpponentGuid, 0, 7, 0, 0, 0), rig.Game.LastOpponentMove);
        Assert.Equal([new ChessGameOver(Board, 1), new ChessGameOver(0, -2)], rig.Overs);
    }
}
