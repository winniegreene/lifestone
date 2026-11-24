namespace Lifestone.Client.Chess;

/// <summary>What <see cref="ChessEndWatch.Step"/> found overdue.</summary>
public enum ChessEndOverdue
{
    /// <summary>Nothing is overdue.</summary>
    None,

    /// <summary>A mate stood answered and no GameOver came.</summary>
    GameOver,

    /// <summary>A game ended with a result and no GameOver with winner -2 came.</summary>
    EndOfGameMode,
}

/// <summary>
/// The client's bounded wait for the two messages ACE alone never sends after a chess game (docs/retail-ui.md section 23.24): the GameOver after a mate, and the GameOver(0, -2) after a result, which the
/// server mod's <c>ChessEndGuard</c> sends. When the mod is not installed or is turned off, the page logs the gap once by name instead of waiting in silence.
/// </summary>
public sealed class ChessEndWatch
{
    /// <summary>
    /// The seconds the server mod waits between a result and GameOver(0, -2): the client's copy of <c>ChessEndRules.ExitDelaySeconds</c>, pinned equal by ChessEndRulesTests. A Lifestone choice: retail's
    /// server delay is not known (<c>TODO(chess-exit-delay)</c>).
    /// </summary>
    public const double ServerExitDelaySeconds = 2.0;

    /// <summary>
    /// The longest wait for the GameOver after an answered mate. The mod ends the game in the first world pass after <c>ChessMatch.FinishTurn</c>, which sends the answer that carries the mate; the bound
    /// only leaves room for a slow server.
    /// </summary>
    public const double MateGameOverWaitSeconds = 10.0;

    /// <summary>The longest wait for GameOver(0, -2) after a result: the mod's delay and the same room.</summary>
    public const double EndOfGameModeWaitSeconds = ServerExitDelaySeconds + MateGameOverWaitSeconds;

    private double? _gameOverBy;
    private double? _endOfGameModeBy;

    /// <summary>True while a wait runs.</summary>
    public bool Waiting => _gameOverBy is not null || _endOfGameModeBy is not null;

    /// <summary>A mate was answered at <paramref name="now"/>: a GameOver is due.</summary>
    public void Mated(double now) => _gameOverBy ??= now + MateGameOverWaitSeconds;

    /// <summary>A GameOver with a result (a winner or a stalemate) came at <paramref name="now"/>: the end of the game mode is due.</summary>
    public void Result(double now)
    {
        _gameOverBy = null;
        _endOfGameModeBy = now + EndOfGameModeWaitSeconds;
    }

    /// <summary>The game mode ended (GameOver -2 or a resignation), or a new game began, for which the mod drops the -2: nothing is due.</summary>
    public void Clear()
    {
        _gameOverBy = null;
        _endOfGameModeBy = null;
    }

    /// <summary>At <paramref name="now"/>: the wait that ran out, which ends; <see cref="ChessEndOverdue.None"/> while none did.</summary>
    public ChessEndOverdue Step(double now)
    {
        if (_gameOverBy is { } gameOverBy && now >= gameOverBy)
        {
            _gameOverBy = null;
            return ChessEndOverdue.GameOver;
        }

        if (_endOfGameModeBy is { } endBy && now >= endBy)
        {
            _endOfGameModeBy = null;
            return ChessEndOverdue.EndOfGameMode;
        }

        return ChessEndOverdue.None;
    }
}
