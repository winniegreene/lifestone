using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.Session;

/// <summary>
/// The chess record (<see cref="GameState.MiniGame"/>) from the six chess game events, the session events the page hears, the world exit, the exit-game-mode TODO, and the five chess actions'
/// outcomes against the server's answers.
/// </summary>
public sealed class ChessReducerTests
{
    private const uint Player = WorldActionRig.Player;
    private const uint Board = 0x7A9B2002;

    private static GameEventHeader Header(uint type) => new(Player, 3, type);

    private static void Join(WorldActionRig r, int team) => r.H.R.Reducer.OnChessJoinResponse(r.H.R.Context, Header(GameEventTypes.JoinGameResponse), new ChessJoinResponseEvent(Board, team));

    private static void Answer(WorldActionRig r, int result) => r.H.R.Reducer.OnChessMoveResponse(r.H.R.Context, Header(GameEventTypes.MoveResponse), new ChessMoveResponseEvent(Board, result));

    private static void Over(WorldActionRig r, uint board, int winner) => r.H.R.Reducer.OnChessGameOver(r.H.R.Context, Header(GameEventTypes.GameOver), new ChessGameOverEvent(board, winner));

    [Fact]
    public void Each_event_is_kept_and_published()
    {
        var r = new WorldActionRig();
        var reducer = r.H.R.Reducer;
        var start = r.H.State.MiniGame.Revision;

        Join(r, 0);
        reducer.OnChessStartGame(r.H.R.Context, Header(GameEventTypes.StartGame), new ChessStartGameEvent(Board, 0));
        Answer(r, 0x0401);
        reducer.OnChessOpponentTurn(r.H.R.Context, Header(GameEventTypes.OpponentTurn), new ChessOpponentTurnEvent(Board, 1, new ChessGameMove(5, 0x50000002, 4, 6, 4, 4, 0)));
        reducer.OnChessOpponentStalemate(r.H.R.Context, Header(GameEventTypes.OpponentStalemateState), new ChessOpponentStalemateEvent(Board, 1, true));

        var game = r.H.State.MiniGame;
        Assert.Equal((Board, 0, 0, 0x0401, true), (game.Board, game.Team, game.FirstTeam, game.LastMoveResult, game.OpponentOffersStalemate));
        Assert.Equal(new ChessMove(ChessMoveKind.FromTo, 0x50000002, 4, 6, 4, 4, 0), game.LastOpponentMove);
        Assert.Equal(start + 5, game.Revision);
        Assert.Equal(new ChessJoinAnswered(Board, 0), Assert.Single(r.H.R.Of<ChessJoinAnswered>()));
        Assert.Single(r.H.R.Of<ChessGameStarted>());
        Assert.Equal(0x0401, Assert.Single(r.H.R.Of<ChessMoveAnswered>()).Result);
        Assert.Equal(1, Assert.Single(r.H.R.Of<ChessOpponentMoved>()).Team);
        Assert.True(Assert.Single(r.H.R.Of<ChessOpponentStalemate>()).On);

        Over(r, Board, -1);
        Assert.Equal(-1, game.Winner);
        Assert.False(game.OpponentOffersStalemate);
        Assert.Single(r.H.R.Of<ChessGameOver>());
    }

    [Fact]
    public void A_result_then_the_end_of_the_game_mode_leave_board_zero_and_winner_minus_two()
    {
        // The server mod's ChessEndGuard follows a result with GameOver(0, -2); the reducer keeps what each says and logs no gap.
        var r = new WorldActionRig();
        Over(r, Board, 0);
        Assert.Equal((Board, 0), (r.H.State.MiniGame.Board, r.H.State.MiniGame.Winner));
        Over(r, 0, -2);
        Assert.Equal((0u, -2), (r.H.State.MiniGame.Board, r.H.State.MiniGame.Winner));
        Assert.Equal([new ChessGameOver(Board, 0), new ChessGameOver(0, -2)], r.H.R.Of<ChessGameOver>());
        Assert.DoesNotContain(r.H.Log.Lines, static l => l.Contains("TODO(chess-", StringComparison.Ordinal));
    }

    [Fact]
    public void Leaving_the_world_forgets_the_game()
    {
        var r = new WorldActionRig();
        Join(r, 1);
        r.H.R.Reducer.OnCharacterLogOff(r.H.R.Context);
        var game = r.H.State.MiniGame;
        Assert.Equal((0u, (int?)null, (int?)null), (game.Board, game.Team, game.Winner));
    }

    [Fact]
    public void The_join_is_confirmed_by_a_team_refused_by_minus_one_and_refused_at_once_for_board_zero()
    {
        var r = new WorldActionRig();
        var joined = r.Api.ChessJoin(Board, ActionSource.Ui);
        r.H.Tick();
        Assert.Equal(Board, Assert.Single(r.H.Net.Of(FakeSendKind.ChessJoin)).Guid);
        Join(r, 0);
        r.H.Tick();
        Assert.Equal(ActionOutcomeKind.Confirmed, joined.Outcome!.Value.Kind);

        var refused = r.Api.ChessJoin(Board, ActionSource.Ui);
        r.H.Tick();
        Join(r, -1);
        r.H.Tick();
        Assert.Equal((ActionOutcomeKind.ServerError, uint.MaxValue), (refused.Outcome!.Value.Kind, refused.Outcome.Value.Code));

        var zero = r.Api.ChessJoin(0, ActionSource.Ui);
        r.H.Tick();
        Assert.Equal(ActionOutcomeKind.Refused, zero.Outcome!.Value.Kind);
    }

    [Fact]
    public void An_unanswered_join_times_out_naming_the_todo()
    {
        var r = new WorldActionRig();
        var join = r.Api.ChessJoin(Board, ActionSource.Ui);
        r.H.Tick();
        r.H.Tick(31);
        Assert.Equal(ActionOutcomeKind.TimedOut, join.Outcome!.Value.Kind);
        Assert.Contains(r.H.Log.Lines, static l => l.Contains("TODO(chess-join-unanswered)", StringComparison.Ordinal));
    }

    [Fact]
    public void A_move_is_confirmed_or_refused_by_its_answer_and_a_square_off_the_board_is_refused()
    {
        var r = new WorldActionRig();
        var ok = r.Api.ChessMove(4, 1, 4, 3, ActionSource.Ui);
        r.H.Tick();
        var sent = Assert.Single(r.H.Net.Of(FakeSendKind.ChessMove));
        Assert.Equal((12, 28u), (sent.Index, sent.Amount));
        Answer(r, 1);
        r.H.Tick();
        Assert.Equal(ActionOutcomeKind.Confirmed, ok.Outcome!.Value.Kind);

        var bad = r.Api.ChessMove(4, 1, 4, 4, ActionSource.Ui);
        r.H.Tick();
        Answer(r, -1);
        r.H.Tick();
        Assert.Equal((ActionOutcomeKind.ServerError, uint.MaxValue), (bad.Outcome!.Value.Kind, bad.Outcome.Value.Code));

        var off = r.Api.ChessMove(4, 1, 4, 8, ActionSource.Ui);
        r.H.Tick();
        Assert.Equal(ActionOutcomeKind.Refused, off.Outcome!.Value.Kind);
    }

    [Fact]
    public void A_move_waits_for_its_own_answer_past_other_chess_events()
    {
        var r = new WorldActionRig();
        r.Api.ChessMove(4, 1, 4, 3, ActionSource.Ui);
        r.H.Tick();
        Answer(r, 1);
        r.H.Tick();
        var second = r.Api.ChessMove(3, 1, 3, 3, ActionSource.Ui);
        r.H.Tick();
        r.H.R.Reducer.OnChessOpponentStalemate(r.H.R.Context, Header(GameEventTypes.OpponentStalemateState), new ChessOpponentStalemateEvent(Board, 1, true));
        r.H.Tick();
        Assert.Null(second.Outcome); // the earlier answer is not this move's
        Answer(r, -1);
        r.H.Tick();
        Assert.Equal(ActionOutcomeKind.ServerError, second.Outcome!.Value.Kind);
    }

    [Fact]
    public void Quit_pass_and_stalemate_complete_as_sent()
    {
        var r = new WorldActionRig();
        var quit = r.Api.ChessQuit(ActionSource.Ui);
        var pass = r.Api.ChessMovePass(ActionSource.Ui);
        var on = r.Api.ChessStalemate(true, ActionSource.Ui);
        var off = r.Api.ChessStalemate(false, ActionSource.Ui);
        r.H.Tick();
        Assert.All([quit, pass, on, off], static h => Assert.Equal(ActionOutcomeKind.Sent, h.Outcome!.Value.Kind));
        Assert.Single(r.H.Net.Of(FakeSendKind.ChessQuit));
        Assert.Single(r.H.Net.Of(FakeSendKind.ChessMovePass));
        Assert.Equal([1u, 0u], r.H.Net.Of(FakeSendKind.ChessStalemate).Select(static s => s.Guid));
    }

    [Fact]
    public void Outside_the_world_every_chess_action_is_refused()
    {
        var h = new ActionHarness();
        h.AtCharacterSelect();
        ActionHandle[] all = [h.Api.ChessJoin(Board), h.Api.ChessMove(0, 1, 0, 2), h.Api.ChessQuit(), h.Api.ChessMovePass(), h.Api.ChessStalemate(true)];
        h.Tick();
        Assert.All(all, static a => Assert.Equal(ActionOutcomeKind.Refused, a.Outcome!.Value.Kind));
    }
}
