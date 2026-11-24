using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Session.State;

/// <summary>
/// The player's chess game as the server says it (docs/retail-ui.md section 23.24): <see cref="GameState.MiniGame"/> from the six chess game events, each published as its session event for the
/// page. Retail's <c>ClientMiniGameSystem</c> (11.6096 0x00586520 to 0x005865C0) forwards each message unchanged as a UI notice; the page keeps the game.
/// </summary>
/// <remarks>
/// <para><b>The end of the game mode.</b> Retail's page leaves the game mode (the page hides, the indicator ghosts) only on GameOver with winner -2. ACE's <c>ChessMatch.Finish</c> does not send it after a
/// won, lost or drawn game; the server mod's <c>ChessEndGuard</c> sends GameOver(0, -2) <see cref="Lifestone.Client.Chess.ChessEndWatch.ServerExitDelaySeconds"/> later (docs/retail-ui.md section 23.24). The page's bounded
/// wait for it logs <c>TODO(chess-exit-game-mode)</c> when it does not come.</para>
/// </remarks>
internal sealed partial class GameStateReducer
{

    /// <summary>GameEvent 0x0281.</summary>
    public void OnChessJoinResponse(in InboundContext context, in GameEventHeader header, in ChessJoinResponseEvent message)
    {
        var game = _state.MiniGame;
        game.Board = message.Board;
        game.Team = message.Team;
        game.FirstTeam = null;
        game.LastMoveResult = null;
        game.LastOpponentMove = null;
        game.OpponentOffersStalemate = false;
        game.Winner = null;
        game.JoinAnswers++;
        ChessChanged("the chess join was answered", new LogField("board", message.Board), new LogField("team", message.Team));
        Publish(new ChessJoinAnswered(message.Board, message.Team));
    }

    /// <summary>GameEvent 0x0282.</summary>
    public void OnChessStartGame(in InboundContext context, in GameEventHeader header, in ChessStartGameEvent message)
    {
        _state.MiniGame.Board = message.Board;
        _state.MiniGame.FirstTeam = message.Team;
        ChessChanged("the chess game began", new LogField("board", message.Board), new LogField("first", message.Team));
        Publish(new ChessGameStarted(message.Board, message.Team));
    }

    /// <summary>GameEvent 0x0283.</summary>
    public void OnChessMoveResponse(in InboundContext context, in GameEventHeader header, in ChessMoveResponseEvent message)
    {
        _state.MiniGame.LastMoveResult = message.Result;
        _state.MiniGame.MoveAnswers++;
        ChessChanged("the chess move was answered", new LogField("board", message.Board), new LogField("result", message.Result));
        Publish(new ChessMoveAnswered(message.Board, message.Result));
    }

    /// <summary>GameEvent 0x0284.</summary>
    public void OnChessOpponentTurn(in InboundContext context, in GameEventHeader header, in ChessOpponentTurnEvent message)
    {
        var m = message.Move;
        var move = new ChessMove((ChessMoveKind)m.Type, m.Player, m.X0, m.Y0, m.X1, m.Y1, m.Piece);
        _state.MiniGame.LastOpponentMove = move;
        ChessChanged(
            "the chess opponent moved",
            new LogField("board", message.Board),
            new LogField("team", message.Team),
            new LogField("kind", m.Type),
            new LogField("player", m.Player),
            new LogField("from", $"{m.X0},{m.Y0}"),
            new LogField("to", $"{m.X1},{m.Y1}"));
        Publish(new ChessOpponentMoved(message.Board, message.Team, move));
    }

    /// <summary>GameEvent 0x0285.</summary>
    public void OnChessOpponentStalemate(in InboundContext context, in GameEventHeader header, in ChessOpponentStalemateEvent message)
    {
        _state.MiniGame.OpponentOffersStalemate = message.On;
        ChessChanged("the chess opponent's stalemate state", new LogField("board", message.Board), new LogField("team", message.Team), new LogField("on", message.On));
        Publish(new ChessOpponentStalemate(message.Board, message.Team, message.On));
    }

    /// <summary>GameEvent 0x028C.</summary>
    public void OnChessGameOver(in InboundContext context, in GameEventHeader header, in ChessGameOverEvent message)
    {
        _state.MiniGame.Board = message.Board;
        _state.MiniGame.Winner = message.Winner;
        _state.MiniGame.OpponentOffersStalemate = false;
        ChessChanged("the chess game is over", new LogField("board", message.Board), new LogField("winner", message.Winner));
        Publish(new ChessGameOver(message.Board, message.Winner));
    }

    /// <summary>The world was left: the chess record is forgotten (called from <c>LeaveWorld</c>).</summary>
    private void DropMiniGameForLeave()
    {
        if (_state.MiniGame.Board == 0 && _state.MiniGame.Team is null && _state.MiniGame.Winner is null)
        {
            return;
        }

        _state.MiniGame.Clear();
    }

    private void ChessChanged(string what, params LogField[] fields)
    {
        _state.MiniGame.Revision++;
        Changed();
        _log.Info(SessionLog.Category, what, fields);
    }
}
