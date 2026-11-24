namespace Lifestone.ServerMod;

/// <summary>
/// The rules of <see cref="ChessEndGuard"/>, with nothing from ACE in it, so Lifestone.ServerMod.Tests runs them (ChessEndRulesTests): when a position is tested for a mate, who wins it, and when a
/// player who finished a game is sent the end of the game mode.
/// </summary>
/// <remarks>
/// <para><b>The two ACE gaps.</b> <c>ChessMatch.FinishTurn</c> (@95ef426d Entity/Chess/ChessMatch.cs:404-425) answers the move and hands the turn over, and never asks whether the side to move is mated. The AI's
/// own turn asks, but about the wrong colour: when the AI finds no move, <c>FinishAiMove</c> (:446-466) tests <c>InverseColor(Logic.Turn)</c>, the player, while <c>Logic.Turn</c> is still the AI's
/// (<c>ChessLogic.AsyncCalculateAiSimpleMove</c> returns NoMoveResult without moving), so a mated AI takes the stalemate branch. So a mated player, or a mated AI, waits until someone resigns. And
/// <c>ChessMatch.Finish</c> (:326-402) sends GameOver with the result and no more. Retail's page leaves the game mode only on a GameOver with winner -2 (<c>gmMiniGameUI::RecvNotice_GameOver</c>, 11.6096
/// 0x004AACD0; docs/retail-ui.md section 23.24), so without one the mini-game indicator stays lit.</para>
/// <para><b>The fill.</b> A settled position whose side to move is in checkmate ends the game for the other colour, with ACE's own <c>InCheckmate(color, true)</c> and <c>Finish</c>; and a player whose game ended with a
/// result (ACE counts it in PropertyInt 182 ChessTotalGames, which <c>Finish</c> adds to for every winner but -2) is sent GameOver(0, -2) <see cref="ExitDelaySeconds"/> later unless a new game has started.</para>
/// <para><b>The default and the flag.</b> These are server gaps, so the fill is the default; <see cref="EnvironmentVariable"/> set to <see cref="Off"/> restores ACE's behaviour.</para>
/// </remarks>
internal sealed class ChessEndRules
{
    /// <summary>The environment variable that turns the guard off, read once when the world opens.</summary>
    public const string EnvironmentVariable = "LIFESTONE_ACE_CHESS_END";

    /// <summary>The value that restores ACE's behaviour.</summary>
    public const string Off = "ace";

    /// <summary>
    /// The seconds between a game's result and the end of the game mode: a Lifestone choice. Retail's server delay is not known (<c>TODO(chess-exit-delay)</c>: a retail packet capture of a finished
    /// game would answer it). The only source is ACE's placeholder chain for an unbuilt game (WorldObjects/Game.cs:249-283), whose <c>AddDelaySeconds(2)</c> (:271) comes before its own GameOver(0, -2).
    /// The client's copy is <c>ChessGameEnd.ServerExitDelaySeconds</c>, pinned equal by ChessEndRulesTests.
    /// </summary>
    public const double ExitDelaySeconds = 2.0;

    /// <summary>The GameOver winner that ends the game mode (<c>Chess.ChessWinnerEndGame</c>, Entity/Chess/Chess.cs:16).</summary>
    public const int EndGameWinner = -2;

    private readonly Dictionary<uint, int> testedAt = [];
    private readonly Dictionary<uint, Seen> players = [];
    private readonly List<Pending> pending = [];

    /// <summary>True unless the variable's value says <see cref="Off"/> (compared ignoring case and spaces at its ends; any other value leaves the guard on).</summary>
    /// <param name="value">The variable's value, or null when it is not set.</param>
    public static bool IsOn(string? value) => !string.Equals(value?.Trim(), Off, StringComparison.OrdinalIgnoreCase);

    /// <summary>The winner of a position whose side to move is mated: the other colour (0 White, 1 Black; <c>Chess.InverseColor</c>).</summary>
    /// <param name="sideToMove">The colour to move.</param>
    public static int Winner(int sideToMove) => sideToMove == 0 ? 1 : 0;

    /// <summary>
    /// True when the last move has settled, so the side to move can be tested: no piece is moving, and then either a player is to move with ACE's AI idle and no action queued, or ACE's AI is to move and
    /// has not moved: it waits to start, or it found no move and waits for <c>FinishAiMove</c>, whose own test reads the wrong colour. ACE runs queued actions only while its AI is idle
    /// (<c>ChessMatch.Update</c>, Entity/Chess/ChessMatch.cs:98-100), so they do not hold the AI's case. The guard runs before the landblock tick, but <c>StartAiMove</c> works the AI's move at once, so
    /// the guard may first see the AI's turn in either state.
    /// </summary>
    /// <param name="aiToMove">The side to move is ACE's AI.</param>
    /// <param name="ai">Where ACE's AI is in its move.</param>
    /// <param name="pieceMoving">A piece is still moving or attacking (<c>ChessMatch.WaitingForMotion</c>).</param>
    /// <param name="queuedActions">The match's queued actions (<c>ChessMatch.Actions.Count</c>).</param>
    public static bool Settled(bool aiToMove, AiPhase ai, bool pieceMoving, int queuedActions)
    {
        if (pieceMoving)
        {
            return false;
        }

        return aiToMove ? ai is AiPhase.ToStart or AiPhase.NoMove : ai == AiPhase.Idle && queuedActions == 0;
    }

    /// <summary>
    /// True when the position of <paramref name="board"/> after <paramref name="moves"/> moves should be tested for a mate now: the game is in progress and its last move has settled (<see cref="Settled"/>).
    /// Each position is tested once.
    /// </summary>
    /// <param name="board">The board's guid.</param>
    /// <param name="moves">The moves the match has logged (<c>ChessMatch.Log.Count</c>).</param>
    /// <param name="inProgress">The match is <c>ChessState.InProgress</c>.</param>
    /// <param name="settled">What <see cref="Settled"/> answers.</param>
    public bool ShouldTest(uint board, int moves, bool inProgress, bool settled)
    {
        if (!inProgress || !settled || moves == 0)
        {
            return false;
        }

        if (testedAt.TryGetValue(board, out var at) && at == moves)
        {
            return false;
        }

        testedAt[board] = moves;
        return true;
    }

    /// <summary>Notes that <paramref name="player"/> is in a game on <paramref name="board"/> with <paramref name="totalGames"/> games counted; a pending end of the game mode for it is dropped (a new game began).</summary>
    /// <param name="player">The player's guid.</param>
    /// <param name="board">The board's guid.</param>
    /// <param name="totalGames">PropertyInt 182 now (0 when absent).</param>
    public void InGame(uint player, uint board, int totalGames)
    {
        players[player] = new Seen(board, totalGames);
        pending.RemoveAll(p => p.Player == player);
    }

    /// <summary>
    /// Notes that <paramref name="player"/> is in no game at <paramref name="now"/> seconds. When it was in one and its game count went up, the game ended with a result: the end of the game mode is due
    /// <see cref="ExitDelaySeconds"/> later. A game that ended with -2 (a quit while waiting) adds no count, and ACE already sent its -2.
    /// </summary>
    /// <param name="player">The player's guid.</param>
    /// <param name="totalGames">PropertyInt 182 now (0 when absent).</param>
    /// <param name="now">The guard's clock, in seconds.</param>
    /// <returns>True when an end of the game mode was scheduled.</returns>
    public bool OutOfGame(uint player, int totalGames, double now)
    {
        if (!players.Remove(player, out var seen))
        {
            return false;
        }

        if (totalGames <= seen.TotalGames)
        {
            return false;
        }

        pending.Add(new Pending(player, seen.Board, now + ExitDelaySeconds));
        return true;
    }

    /// <summary>The players whose end of the game mode is due at <paramref name="now"/>, each once, and the board each game was on (for the log; the event names board 0).</summary>
    /// <param name="now">The guard's clock, in seconds.</param>
    public IReadOnlyList<(uint Player, uint Board)> Due(double now)
    {
        if (pending.Count == 0)
        {
            return [];
        }

        var due = pending.Where(p => p.At <= now).Select(p => (p.Player, p.Board)).ToList();
        pending.RemoveAll(p => p.At <= now);
        return due;
    }

    /// <summary>Forgets the players not in <paramref name="online"/> and the boards not in <paramref name="boards"/>, so a logout drops its pending end and a finished match its tested position.</summary>
    /// <param name="online">The guids online now.</param>
    /// <param name="boards">The boards with a match now.</param>
    public void Keep(IReadOnlyCollection<uint> online, IReadOnlyCollection<uint> boards)
    {
        foreach (var player in players.Keys.Where(k => !online.Contains(k)).ToList())
        {
            players.Remove(player);
        }

        pending.RemoveAll(p => !online.Contains(p.Player));
        foreach (var board in testedAt.Keys.Where(k => !boards.Contains(k)).ToList())
        {
            testedAt.Remove(board);
        }
    }

    /// <summary>Where ACE's AI is in its move: ACE's <c>ChessAiState</c> (Enum/ChessAiState.cs of its entity project), with WaitingForFinish split by <c>ChessMatch.AiFuture.Result</c>.</summary>
    public enum AiPhase
    {
        /// <summary>None: no AI move under way.</summary>
        Idle,

        /// <summary>WaitingToStart: <c>FinishTurn</c> gave the AI the turn and it has not looked yet.</summary>
        ToStart,

        /// <summary>WaitingForWorker or InProgress: the AI is choosing.</summary>
        Working,

        /// <summary>WaitingForFinish with NoMoveResult: the AI found no move, so it is mated or stalemated and the board is as it was.</summary>
        NoMove,

        /// <summary>WaitingForFinish with a move: the AI's move is on the board but not yet logged.</summary>
        Moved,
    }

    private readonly record struct Seen(uint Board, int TotalGames);

    private readonly record struct Pending(uint Player, uint Board, double At);
}
