// Re-expresses ACEmulator/ACE Source/ACE.Server/Entity/Chess/ChessMatch.cs (Join, Start, MoveDelayed, FinishTurn, QuitDelayed, StalemateDelayed, Finish) and
// WorldObjects/Player_Chess.cs (AGPL-3.0) [with changes: one board at a time, no piece creatures, no ranks, a placeholder second player who plays the first legal move, and the Lifestone server
// mod's ChessEndGuard: a mate ends the game and a result is followed by GameOver(0, -2)].
using Lifestone.Client.Chess;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Session;
using Lifestone.Net.Types;

namespace Lifestone.Client.Session.StandIn;

/// <summary>
/// The stand-in's chess board (docs/retail-ui.md section 23.24): weenie 14341 "Chess Board" with the world database's Setup and icon (<see cref="StandInWeenieArt"/>), ItemType Gameboard and the
/// Stuck description bit, as ACE's <c>Game</c> object sends it. A placed object only: ACE's 32 piece creatures are not made (the stand-in holds no creature, D23).
/// </summary>
public static class StandInChessBoard
{
    /// <summary>The chess board's weenie class (the world database's Chess Board, WeenieType 60 Game).</summary>
    public const uint Wcid = 14341;

    /// <summary>The weenie's name.</summary>
    public const string Name = "Chess Board";

    /// <summary>ITEM_TYPE::TYPE_GAMEBOARD (ACE <c>ItemType.Gameboard</c>).</summary>
    public const uint GameboardItemType = 0x80000000;

    /// <summary>ACE's <c>ObjectDescriptionFlags.Stuck</c>: the board cannot be picked up (the weenie's Stuck bool).</summary>
    public const uint StuckFlag = 0x4;

    /// <summary>A board for a placement (<see cref="StandInServer.PlaceChessBoard"/>).</summary>
    /// <param name="guid">The object id.</param>
    public static StandInObject Make(uint guid) => new(guid, Name, default, StandInWeenieArt.SetupOr(Wcid, StandInVisit.HumanSetup), 0, DescriptionFlags: StuckFlag, WeenieClassId: Wcid);
}

// The stand-in's chess match: ACE's ChessMatch for one board, the player always White, and a labelled placeholder second player as Black.
internal sealed partial class StandInWorld
{
    /// <summary>The placeholder opponent's guid in OpponentTurn (made up by the stand-in; ACE sends the second player's guid, or 0 for its AI).</summary>
    internal const uint ChessOpponentGuid = 0x50000F00;

    /// <summary>The line the stand-in says when its placeholder opponent joins (on screen, so the offline player knows who moves Black).</summary>
    internal const string ChessOpponentLine = "Stand-in placeholder: a made-up second player joins the chess game as Black and plays the first legal move it finds (offline only).";

    private const string ChessPlaceholder = "the stand-in's chess opponent is a made-up second player that plays the first legal move in board order and offers a stalemate when it has no move; ACE pairs two players (its AI is off on this server: chess_ai_start_time -1), moves 32 piece creatures and updates the ranks";

    /// <summary>The seconds between a result and the end of the game mode, as the server mod waits (<see cref="ChessEndWatch.ServerExitDelaySeconds"/>).</summary>
    internal const double ChessExitDelaySeconds = ChessEndWatch.ServerExitDelaySeconds;

    private uint _chessBoard;
    private ChessLogic? _chessLogic;
    private bool _chessInProgress;
    private bool _chessOpponentOffers;
    private int? _refuseNextChessMove;

    /// <summary>True (the default) when a second side joins after the player, so the game starts; false: the player waits, as on a live server with nobody else at the board.</summary>
    internal bool ChessOpponent { get; set; } = true;

    /// <summary>The next chess move is refused with <paramref name="code"/> (ACE's -1 for a move outside its legal list), whatever the rules say.</summary>
    internal void RefuseNextChessMove(int code) => _refuseNextChessMove = code;

    /// <summary>The board the stand-in's match is on (0 for none).</summary>
    internal uint ChessBoard => _chessBoard;

    /// <summary>The stand-in's own copy of the game (null without a match).</summary>
    internal ChessLogic? ChessGame => _chessLogic;

    /// <summary>
    /// ChessJoin 0x0269 (<c>Player_Chess.HandleActionChessJoin</c>, <c>ChessMatch.Join</c>): a board the stand-in did not place gets no answer (ACE finds no <c>Game</c>); a board whose match already
    /// holds the player answers -1; else JoinGameResponse {board, 0} (White, the first free colour) and, with <see cref="ChessOpponent"/>, StartGame {board, 0} one delay later.
    /// </summary>
    internal OutboundTicket ChessJoin(uint board)
    {
        if (!_placed.TryGetValue(board, out var placed) || placed.WeenieClassId != StandInChessBoard.Wcid)
        {
            AnswerLog.Add("chess-join-unanswered");
            return Ticket();
        }

        if (_chessBoard == board)
        {
            Later(sink => ChessEvent(sink, GameEventTypes.JoinGameResponse, s => s.OnChessJoinResponse(Context(s), Header(GameEventTypes.JoinGameResponse), new ChessJoinResponseEvent(board, -1))));
            return Ticket();
        }

        _chessBoard = board;
        _chessLogic = new ChessLogic();
        _chessLogic.Reset();
        _chessInProgress = false;
        _chessOpponentOffers = false;
        Later(sink =>
        {
            ChessEvent(sink, GameEventTypes.JoinGameResponse, s => s.OnChessJoinResponse(Context(s), Header(GameEventTypes.JoinGameResponse), new ChessJoinResponseEvent(board, 0)));
            if (ChessOpponent)
            {
                Placeholder("chess-standin-opponent", ChessPlaceholder);
                sink.OnServerMessage(Context(sink), new ServerMessageMsg(ChessOpponentLine, BroadcastChat));
                Later(next =>
                {
                    if (_chessBoard != board)
                    {
                        return;
                    }

                    _chessInProgress = true;
                    ChessEvent(next, GameEventTypes.StartGame, s => s.OnChessStartGame(Context(s), Header(GameEventTypes.StartGame), new ChessStartGameEvent(board, 0)));
                });
            }
        });
        return Ticket();
    }

    /// <summary>
    /// ChessMove 0x026B (<c>ChessMatch.MoveDelayed</c>): dropped unanswered outside a game in progress or out of turn; refused with its code at once; accepted: MoveResponse with the result a delay later
    /// (ACE answers when its pieces stop), then the placeholder opponent's turn.
    /// </summary>
    internal OutboundTicket ChessMove(int x0, int y0, int x1, int y1)
    {
        if (!_chessInProgress || _chessLogic is not { } logic || logic.SideToMove != 0)
        {
            AnswerLog.Add("chess-move-dropped");
            return Ticket();
        }

        var board = _chessBoard;
        if (_refuseNextChessMove is { } code)
        {
            _refuseNextChessMove = null;
            Later(sink => MoveResponse(sink, board, code));
            return Ticket();
        }

        var result = Apply(logic, new ChessSquare(x0, y0), new ChessSquare(x1, y1));
        Later(sink =>
        {
            MoveResponse(sink, board, result);
            if (result > 0)
            {
                Later(OpponentTurn);
            }
        });
        return Ticket();
    }

    /// <summary>
    /// ChessQuit 0x026A (<c>ChessMatch.QuitDelayed</c>): waiting, GameOver -2; in progress, the other side wins (GameOver 1, then the end of the game mode). No rank or game-count updates (ACE's
    /// PrivateUpdatePropertyInt; the stand-in keeps no ranks).
    /// </summary>
    internal OutboundTicket ChessQuit()
    {
        if (_chessBoard != 0)
        {
            var board = _chessBoard;
            var winner = _chessInProgress ? 1 : -2;
            EndChess();
            Later(sink => Finish(sink, board, winner));
        }

        return Ticket();
    }

    /// <summary>ChessStalemate 0x026E (<c>ChessMatch.StalemateDelayed</c>): with the opponent's offer standing, an offer ends the game (GameOver -1, then the end of the game mode); else nothing reaches the player.</summary>
    internal OutboundTicket ChessStalemate(bool on)
    {
        if (_chessInProgress && on && _chessOpponentOffers)
        {
            var board = _chessBoard;
            EndChess();
            Later(sink => Finish(sink, board, -1));
        }

        return Ticket();
    }

    /// <summary>ChessMovePass 0x026D: ACE's <c>MovePassDelayed</c> does nothing.</summary>
    internal OutboundTicket ChessMovePass() => Ticket();

    private void OpponentTurn(IAcSessionSink sink)
    {
        if (!_chessInProgress || _chessLogic is not { } logic || logic.SideToMove != 1)
        {
            return;
        }

        var board = _chessBoard;
        var moves = logic.LegalMoves(1).ToList();
        if (moves.Count == 0)
        {
            if (logic.InCheck(1))
            {
                // Mated: the server mod's ChessEndGuard ends the game for the other colour (ACE's Finish).
                EndChess();
                Finish(sink, board, 0);
            }
            else
            {
                // No move and no check: it offers a stalemate (ACE's StalemateDelayed for a human side).
                _chessOpponentOffers = true;
                ChessEvent(sink, GameEventTypes.OpponentStalemateState, s => s.OnChessOpponentStalemate(Context(s), Header(GameEventTypes.OpponentStalemateState), new ChessOpponentStalemateEvent(board, 1, true)));
            }

            return;
        }

        var (from, to) = moves[0];
        Apply(logic, from, to);
        var move = new ChessGameMove(ChessGameMove.FromToType, ChessOpponentGuid, from.X, from.Y, to.X, to.Y, 0);
        ChessEvent(sink, GameEventTypes.OpponentTurn, s => s.OnChessOpponentTurn(Context(s), Header(GameEventTypes.OpponentTurn), new ChessOpponentTurnEvent(board, 1, move)));
        if (!logic.LegalMoves(0).Any() && logic.InCheck(0))
        {
            // The player is mated: the server mod's ChessEndGuard ends the game for the placeholder once the move has settled.
            EndChess();
            Later(next => Finish(next, board, 1));
        }
    }

    // ChessMatch.Finish's GameOver, and for a result (any winner but -2) the server mod's GameOver(0, -2) two seconds later unless a new game has begun (ChessEndRules.OutOfGame, InGame).
    private void Finish(IAcSessionSink sink, uint board, int winner)
    {
        GameOver(sink, board, winner);
        if (winner < -1)
        {
            return;
        }

        _reducer.StandIn!.At(_reducer.Clock.Now + ChessExitDelaySeconds, next =>
        {
            if (_chessBoard == 0)
            {
                GameOver(next, 0, -2);
            }
        });
    }

    private static int Apply(ChessLogic logic, ChessSquare from, ChessSquare to)
    {
        logic.PrepareNewMove();
        var result = logic.Move(from, to);
        if (result > 0 && (result & ChessMoveResult.Promotion) != 0)
        {
            result = logic.Promote(to, result);
        }

        logic.CommitMoves();
        return result;
    }

    private void MoveResponse(IAcSessionSink sink, uint board, int result) =>
        ChessEvent(sink, GameEventTypes.MoveResponse, s => s.OnChessMoveResponse(Context(s), Header(GameEventTypes.MoveResponse), new ChessMoveResponseEvent(board, result)));

    private void GameOver(IAcSessionSink sink, uint board, int winner) =>
        ChessEvent(sink, GameEventTypes.GameOver, s => s.OnChessGameOver(Context(s), Header(GameEventTypes.GameOver), new ChessGameOverEvent(board, winner)));

    private void ChessEvent(IAcSessionSink sink, uint type, Action<IAcSessionSink> send)
    {
        AnswerLog.Add(type.ToString("X4", System.Globalization.CultureInfo.InvariantCulture));
        send(sink);
    }

    private void EndChess()
    {
        _chessBoard = 0;
        _chessLogic = null;
        _chessInProgress = false;
        _chessOpponentOffers = false;
    }
}
