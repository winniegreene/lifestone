using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Session;

namespace Lifestone.Client.Session.Actions.Trackers;

/// <summary>
/// <see cref="IActionApi.ChessJoin"/>: GameAction 0x0269 ChessJoin {board, -1}, as retail's <c>gmMiniGameUI::TryToJoinGame</c> (11.6096 0x004AA4A0) sends it through <c>CM_Game::Event_Join</c>
/// (0x006A9950). ACE walks the player to the board (UseRadius 6.5, <c>Game.SetEphemeralValues</c>) and answers JoinGameResponse 0x0281 (<c>ChessMatch.Join</c>): <see cref="ActionOutcomeKind.Confirmed"/>
/// with a team, <see cref="ActionOutcomeKind.ServerError"/> -1 with team -1 (both sides taken). ACE answers nothing when the board is not on the player's landblock or the walk fails
/// (<c>Player_Chess.HandleActionChessJoin</c>): the timeout logs <c>TODO(chess-join-unanswered)</c>. Refused at once outside the world and for board 0. Lane Query.
/// </summary>
internal sealed class ChessJoinTracker(ActionHandle handle, uint board) : ActionTracker(handle, ActionLane.Query, ActionPolicyChess.JoinSeconds)
{
    private long _answersAtSend = -1;

    /// <inheritdoc/>
    internal override string WouldSend => "GameAction 0x0269 ChessJoin board=" + ActionText.Hex(board);

    /// <inheritdoc/>
    internal override string? Refusal(ActionApi api) =>
        WorldTrackers.NotInWorld(api) ?? (board == 0 ? "board 0 is no game board (retail's page joins the board the player used)" : null);

    /// <inheritdoc/>
    internal override ActionOutcome? Send(IAcSession? session, ActionApi api)
    {
        _answersAtSend = api.State.MiniGame.JoinAnswers;
        session!.SendChessJoin(board);
        return null;
    }

    /// <inheritdoc/>
    internal override void Poll(ActionApi api)
    {
        var game = api.State.MiniGame;
        if (_answersAtSend < 0 || Resolution is not null || game.JoinAnswers <= _answersAtSend || game.Board != board || game.Team is not { } team)
        {
            return;
        }

        Resolve(team >= 0
            ? new ActionOutcome(ActionOutcomeKind.Confirmed, 0, "joined as team " + team)
            : new ActionOutcome(ActionOutcomeKind.ServerError, unchecked((uint)-1), "the server refused the join (no free side)"));
    }

    /// <inheritdoc/>
    internal override void OnTimedOut(ActionApi api) =>
        api.Log.Warn(
            SessionLog.Category,
            "TODO(chess-join-unanswered): no JoinGameResponse came for the chess join: ACE answers nothing when the board is not on the player's landblock or the walk to it fails (Player_Chess.HandleActionChessJoin), and the page stays joining until Resign",
            new LogField("board", ActionText.Hex(board)));
}

/// <summary>
/// <see cref="IActionApi.ChessMove"/>: GameAction 0x026B ChessMove {x0, y0, x1, y1} (<c>gmMiniGameUI::DoMove</c> 0x004A8090, <c>CM_Game::Event_Move</c> 0x006A9A60). ACE answers MoveResponse 0x0283 once its
/// piece creatures stop (<c>ChessMatch.FinishTurn</c>), or at once when it refuses (<c>ChessMatch.MoveDelayed</c>): <see cref="ActionOutcomeKind.Confirmed"/> above 0, <see cref="ActionOutcomeKind.ServerError"/>
/// with the code at 0 or below. ACE drops a move sent out of turn or outside a game unanswered; the timeout says so. Refused at once outside the world and for a square off the board. Lane Query.
/// </summary>
internal sealed class ChessMoveTracker(ActionHandle handle, int x0, int y0, int x1, int y1) : ActionTracker(handle, ActionLane.Query, ActionPolicyChess.MoveSeconds)
{
    private long _answersAtSend = -1;

    /// <inheritdoc/>
    internal override string WouldSend => $"GameAction 0x026B ChessMove from={x0},{y0} to={x1},{y1}";

    /// <inheritdoc/>
    internal override string? Refusal(ActionApi api) =>
        WorldTrackers.NotInWorld(api) ?? (OnBoard(x0, y0) && OnBoard(x1, y1) ? null : "a square off the board (the page sends only squares of its 8 x 8 board)");

    /// <inheritdoc/>
    internal override ActionOutcome? Send(IAcSession? session, ActionApi api)
    {
        _answersAtSend = api.State.MiniGame.MoveAnswers;
        session!.SendChessMove(x0, y0, x1, y1);
        return null;
    }

    /// <inheritdoc/>
    internal override void Poll(ActionApi api)
    {
        var game = api.State.MiniGame;
        if (_answersAtSend < 0 || Resolution is not null || game.MoveAnswers <= _answersAtSend || game.LastMoveResult is not { } result)
        {
            return;
        }

        Resolve(result > 0
            ? new ActionOutcome(ActionOutcomeKind.Confirmed, 0, "move accepted: " + ActionText.Hex(unchecked((uint)result)))
            : new ActionOutcome(ActionOutcomeKind.ServerError, unchecked((uint)result), "the server refused the move: " + result));
    }

    /// <inheritdoc/>
    internal override void OnTimedOut(ActionApi api) =>
        api.Log.Warn(SessionLog.Category, "no MoveResponse came for the chess move: ACE drops a move sent out of turn or outside a game unanswered (ChessMatch.MoveDelayed, MoveEnqueue)", new LogField("move", $"{x0},{y0}-{x1},{y1}"));

    private static bool OnBoard(int x, int y) => x >= 0 && y >= 0 && x < Chess.ChessLogic.Size && y < Chess.ChessLogic.Size;
}

/// <summary>
/// <see cref="IActionApi.ChessQuit"/>, <see cref="IActionApi.ChessMovePass"/> and <see cref="IActionApi.ChessStalemate"/>: GameAction 0x026A ChessQuit, 0x026D ChessMovePass and 0x026E ChessStalemate {on}
/// (<c>CM_Game::Event_Quit</c> 0x006A9C80, <c>Event_MovePass</c> 0x006A9BF0, <c>Event_Stalemate</c> 0x006A9D10). None has an answer of its own (a quit or an agreed stalemate ends in a GameOver the page hears;
/// ACE does nothing with a pass), so each completes as <see cref="ActionOutcomeKind.Sent"/>. Refused at once outside the world. Lane Immediate.
/// </summary>
internal sealed class ChessSignalTracker(ActionHandle handle, uint type, bool on) : ActionTracker(handle, ActionLane.Immediate, double.PositiveInfinity)
{
    /// <inheritdoc/>
    internal override string WouldSend => type switch
    {
        Net.Messages.GameActionTypes.ChessQuit => "GameAction 0x026A ChessQuit",
        Net.Messages.GameActionTypes.ChessMovePass => "GameAction 0x026D ChessMovePass",
        _ => "GameAction 0x026E ChessStalemate on=" + (on ? 1 : 0),
    };

    /// <inheritdoc/>
    internal override string? Refusal(ActionApi api) => WorldTrackers.NotInWorld(api);

    /// <inheritdoc/>
    internal override ActionOutcome? Send(IAcSession? session, ActionApi api)
    {
        switch (type)
        {
            case Net.Messages.GameActionTypes.ChessQuit:
                session!.SendChessQuit();
                return new ActionOutcome(ActionOutcomeKind.Sent, 0, "quit sent");
            case Net.Messages.GameActionTypes.ChessMovePass:
                session!.SendChessMovePass();
                return new ActionOutcome(ActionOutcomeKind.Sent, 0, "pass sent (ACE does nothing with it)");
            default:
                session!.SendChessStalemate(on);
                return new ActionOutcome(ActionOutcomeKind.Sent, 0, on ? "stalemate offered" : "stalemate withdrawn");
        }
    }
}

/// <summary>The chess actions' time limits (a Lifestone choice under owner decision D49: retail waits without one).</summary>
internal static class ActionPolicyChess
{
    /// <summary>A join: ACE walks the player up to the board before it answers, so the wait covers a walk across a landblock's open ground.</summary>
    internal const double JoinSeconds = 30;

    /// <summary>A move: ACE answers once its piece creatures have walked to their squares.</summary>
    internal const double MoveSeconds = 20;
}
