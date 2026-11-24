namespace Lifestone.Net.Messages;

/// <summary>
/// One move as GameMoveData carries it (retail <c>GameMoveData::UnPack</c>, 11.6096 0x006B8680; ACE <c>ChessMoveData</c> and its <c>Write</c>, <c>Network/Structure/ChessMoveData.cs</c>):
/// u32 type, u32 player, then by type: 4 (grid) x and y; 5 (from-to) x from, y from, x to, y to; 6 (selected piece) the piece's guid; any other type nothing.
/// </summary>
/// <param name="Type">The move type (ACE's <c>ChessMoveType</c>: 0 invalid, 1 pass, 2 resign, 3 stalemate, 4 grid, 5 from-to, 6 selected piece).</param>
/// <param name="Player">The guid of the player who moved (0 for ACE's AI).</param>
/// <param name="X0">Type 5: the file moved from; type 4: the grid x.</param>
/// <param name="Y0">Type 5: the rank moved from; type 4: the grid y.</param>
/// <param name="X1">Type 5: the file moved to.</param>
/// <param name="Y1">Type 5: the rank moved to.</param>
/// <param name="Piece">Type 6: the piece's guid.</param>
public readonly record struct ChessGameMove(uint Type, uint Player, int X0, int Y0, int X1, int Y1, uint Piece)
{
    /// <summary>ACE's <c>ChessMoveType.Grid</c>.</summary>
    public const uint GridType = 4;

    /// <summary>ACE's <c>ChessMoveType.FromTo</c>: the only type ACE sends (<c>ChessMatch.FinishTurn</c>).</summary>
    public const uint FromToType = 5;

    /// <summary>ACE's <c>ChessMoveType.SelectedPiece</c>.</summary>
    public const uint SelectedPieceType = 6;

    /// <summary>The bytes of the move's body after its two header words, by type (<c>GameMoveData::GetPackSize</c>, 11.6096 0x006B85A0, less the 8 of the header).</summary>
    public static int BodySize(uint type) => type switch
    {
        GridType => 8,
        FromToType => 16,
        SelectedPieceType => 4,
        _ => 0,
    };
}

/// <summary>GameEvent 0x0281 JoinGameResponse {u32 board, i32 team} (ACE <c>GameEventJoinGameResponse</c>): the team the player joined, or -1 when both sides are taken.</summary>
/// <param name="Board">The board's guid.</param>
/// <param name="Team">0 White, 1 Black, -1 refused.</param>
public readonly record struct ChessJoinResponseEvent(uint Board, int Team);

/// <summary>GameEvent 0x0282 StartGame {u32 board, i32 team} (ACE <c>GameEventStartGame</c>): the game began, and the team that moves first.</summary>
/// <param name="Board">The board's guid.</param>
/// <param name="Team">The team to move (ACE sends <c>Logic.Turn</c>, White 0).</param>
public readonly record struct ChessStartGameEvent(uint Board, int Team);

/// <summary>GameEvent 0x0283 MoveResponse {u32 board, i32 result} (ACE <c>GameEventMoveResponse</c>): the server's answer to the player's move.</summary>
/// <param name="Board">The board's guid.</param>
/// <param name="Result">ACE's <c>ChessMoveResult</c>: above 0 accepted with its bits, 0 or below refused.</param>
public readonly record struct ChessMoveResponseEvent(uint Board, int Result);

/// <summary>GameEvent 0x0284 OpponentTurn {u32 board, i32 team, GameMoveData} (ACE <c>GameEventOpponentTurn</c>): the opponent's move.</summary>
/// <param name="Board">The board's guid.</param>
/// <param name="Team">The team that moved.</param>
/// <param name="Move">The move.</param>
public readonly record struct ChessOpponentTurnEvent(uint Board, int Team, ChessGameMove Move);

/// <summary>GameEvent 0x0285 OpponentStalemateState {u32 board, i32 team, i32 on} (ACE <c>GameEventOpponentStalemate</c>): the opponent offers or withdraws a stalemate.</summary>
/// <param name="Board">The board's guid.</param>
/// <param name="Team">The opponent's team.</param>
/// <param name="On">True for an offer, false for a withdrawal.</param>
public readonly record struct ChessOpponentStalemateEvent(uint Board, int Team, bool On);

/// <summary>GameEvent 0x028C GameOver {u32 board, i32 winner} (ACE <c>GameEventGameOver</c>): the game ended.</summary>
/// <param name="Board">The board's guid (0 in the legacy server's end of the game mode).</param>
/// <param name="Winner">The winning team, -1 a stalemate, -2 no game (the game mode ends).</param>
public readonly record struct ChessGameOverEvent(uint Board, int Winner);
