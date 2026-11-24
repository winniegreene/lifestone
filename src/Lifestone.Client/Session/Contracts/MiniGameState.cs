namespace Lifestone.Client.Session.Contracts;

/// <summary>
/// What the server last said about the player's chess game (<see cref="GameState.MiniGame"/>; docs/retail-ui.md section 23.24): the six game events as they arrived, kept as the server said
/// them. The page (<c>gmMiniGameUI</c>) keeps its own game state; this is the record the trackers, the play checks and automation read. Emptied when the world is left.
/// </summary>
public sealed class MiniGameState
{
    /// <summary>The board the last chess event named (0 before any, and the legacy server's end of the game mode).</summary>
    public uint Board { get; internal set; }

    /// <summary>The team the last JoinGameResponse gave: 0 White, 1 Black, -1 refused; null before one.</summary>
    public int? Team { get; internal set; }

    /// <summary>The team the last StartGame said moves first, or null.</summary>
    public int? FirstTeam { get; internal set; }

    /// <summary>The result of the last MoveResponse (above 0 accepted, 0 or below refused), or null.</summary>
    public int? LastMoveResult { get; internal set; }

    /// <summary>The last OpponentTurn's move, or null.</summary>
    public ChessMove? LastOpponentMove { get; internal set; }

    /// <summary>True while the opponent's last OpponentStalemateState offered a stalemate.</summary>
    public bool OpponentOffersStalemate { get; internal set; }

    /// <summary>The last GameOver's winner (a team, -1 a stalemate, -2 no game), or null.</summary>
    public int? Winner { get; internal set; }

    /// <summary>Rises by one with every chess event applied.</summary>
    public long Revision { get; internal set; }

    /// <summary>How many JoinGameResponses arrived (a sent join's answer is a rise after its send).</summary>
    public long JoinAnswers { get; internal set; }

    /// <summary>How many MoveResponses arrived (a sent move's answer is a rise after its send).</summary>
    public long MoveAnswers { get; internal set; }

    /// <summary>Forgets everything (the world was left).</summary>
    internal void Clear()
    {
        Board = 0;
        Team = null;
        FirstTeam = null;
        LastMoveResult = null;
        LastOpponentMove = null;
        OpponentOffersStalemate = false;
        Winner = null;
        Revision++;
    }
}

/// <summary>The kind of a move in an OpponentTurn's GameMoveData (ACE's <c>ChessMoveType</c>).</summary>
public enum ChessMoveKind
{
    /// <summary>0: no move.</summary>
    Invalid = 0,

    /// <summary>1: a pass.</summary>
    Pass = 1,

    /// <summary>2: a resignation.</summary>
    Resign = 2,

    /// <summary>3: a stalemate.</summary>
    Stalemate = 3,

    /// <summary>4: a grid square (x0, y0).</summary>
    Grid = 4,

    /// <summary>5: from (x0, y0) to (x1, y1): the only kind ACE sends.</summary>
    FromTo = 5,

    /// <summary>6: a selected piece's guid.</summary>
    SelectedPiece = 6,
}

/// <summary>The opponent's move as the server sent it (GameMoveData), without the net layer's type.</summary>
/// <param name="Kind">The move's kind (a value the enum lacks is kept raw).</param>
/// <param name="Player">The guid of the player who moved (0 for ACE's AI).</param>
/// <param name="X0">The file moved from (a grid move's x).</param>
/// <param name="Y0">The rank moved from (a grid move's y).</param>
/// <param name="X1">The file moved to.</param>
/// <param name="Y1">The rank moved to.</param>
/// <param name="Piece">A selected-piece move's guid.</param>
public readonly record struct ChessMove(ChessMoveKind Kind, uint Player, int X0, int Y0, int X1, int Y1, uint Piece);

/// <summary>GameEvent 0x0281 JoinGameResponse arrived. Read <see cref="GameState.MiniGame"/>.</summary>
/// <param name="Board">The board's guid.</param>
/// <param name="Team">0 White, 1 Black, -1 refused.</param>
public readonly record struct ChessJoinAnswered(uint Board, int Team) : IGameEvent;

/// <summary>GameEvent 0x0282 StartGame arrived.</summary>
/// <param name="Board">The board's guid.</param>
/// <param name="FirstTeam">The team that moves first.</param>
public readonly record struct ChessGameStarted(uint Board, int FirstTeam) : IGameEvent;

/// <summary>GameEvent 0x0283 MoveResponse arrived.</summary>
/// <param name="Board">The board's guid.</param>
/// <param name="Result">Above 0 accepted with its bits, 0 or below refused.</param>
public readonly record struct ChessMoveAnswered(uint Board, int Result) : IGameEvent;

/// <summary>GameEvent 0x0284 OpponentTurn arrived.</summary>
/// <param name="Board">The board's guid.</param>
/// <param name="Team">The team that moved.</param>
/// <param name="Move">The move.</param>
public readonly record struct ChessOpponentMoved(uint Board, int Team, ChessMove Move) : IGameEvent;

/// <summary>GameEvent 0x0285 OpponentStalemateState arrived.</summary>
/// <param name="Board">The board's guid.</param>
/// <param name="Team">The opponent's team.</param>
/// <param name="On">True for an offer, false for a withdrawal.</param>
public readonly record struct ChessOpponentStalemate(uint Board, int Team, bool On) : IGameEvent;

/// <summary>GameEvent 0x028C GameOver arrived.</summary>
/// <param name="Board">The board's guid.</param>
/// <param name="Winner">The winning team, -1 a stalemate, -2 no game.</param>
public readonly record struct ChessGameOver(uint Board, int Winner) : IGameEvent;
