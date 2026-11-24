using Lifestone.Client.Chess;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// The mini-game page's texts (docs/retail-ui.md section 23.24), as <c>gmMiniGameUI</c> writes them. Retail ends each chat line with "\n"; Lifestone's chat window separates lines itself, so the
/// trailing newline is dropped.
/// </summary>
public static class MiniGameText
{
    /// <summary><c>TryToJoinGame</c> (11.6096 0x004AA4A0), the same board: a spew line.</summary>
    public const string AlreadyPlayingThis = "You are already playing this game.";

    /// <summary><c>TryToJoinGame</c>, another board: a spew line.</summary>
    public const string AlreadyPlayingAnother = "You are already playing another game.";

    /// <summary><c>TryToJoinGame</c>: the join is sent.</summary>
    public const string Joining = "Attempting to join game, please wait...";

    /// <summary><c>RecvNotice_JoinGameResponse</c> (0x004AA3E0), team -1.</summary>
    public const string CouldNotJoin = "You could not join that game.";

    /// <summary><c>RecvNotice_JoinGameResponse</c>, a team.</summary>
    public const string Joined = "You have joined the game, waiting for all players to be ready.";

    /// <summary><c>RecvNotice_StartGame</c> (0x004AA450), the player moves first.</summary>
    public const string BegunYourTurn = "The game has begun, it is your turn to move.";

    /// <summary><c>RecvNotice_StartGame</c>, the opponent moves first.</summary>
    public const string BegunWaiting = "The game has begun, waiting for your opponent to move.";

    /// <summary><c>RecvNotice_MoveResponse</c> (0x004AAC40), accepted.</summary>
    public const string WaitingForOpponent = "Waiting for your opponent to move.";

    /// <summary><c>RecvNotice_OpponentOffersStalemate</c> (0x004AA000), an offer (two spaces after the stop, as retail writes it).</summary>
    public const string OpponentOffersStalemate = "Your opponent has declared a stalemate.  To agree, press your stalemate button.";

    /// <summary><c>RecvNotice_OpponentOffersStalemate</c>, a withdrawal.</summary>
    public const string OpponentWithdrawsStalemate = "Your opponent has retracted their offer of stalemate.";

    /// <summary>The line that ends every game and the resignation (<c>RecvNotice_GameOver</c> 0x004AACD0, <c>RecvNotice_TryToQuitGame</c> 0x004AB050).</summary>
    public const string JoinHint = "To join a game, select and use the game board.";

    /// <summary>The Pass and Stalemate buttons without a game (<c>ListenToElementMessage</c>, 0x004AADB0): a spew line.</summary>
    public const string NotPlaying = "You are not currently playing a game.";

    /// <summary>The resign question (<c>ListenToElementMessage</c>, the Resign button).</summary>
    public const string ResignQuestion = "If a game is in progress, resigning will be recorded as your loss. Are you sure you want to resign?";

    /// <summary>-3 (<c>ShowMoveResult</c>, 0x004AA5C0), retail's spelling.</summary>
    public const string NotYourTurn = "Its not your turn, please wait for your opponents move.";

    /// <summary>The end of every refusal but -3.</summary>
    public const string YourTurn = "It is your turn to move.";

    /// <summary>
    /// <c>gmMiniGameUI::ShowMoveResult</c> (0x004AA5C0): a refusal names its reason, ", try again.  " and "It is your turn to move."; an accepted move says it is in progress (and that the opponent is
    /// in check) or that the player has mated.
    /// </summary>
    public static string MoveResult(int result)
    {
        if (result <= 0)
        {
            if (result == ChessMoveResult.NotYourTurn)
            {
                return NotYourTurn;
            }

            return Reason(result) + ", try again.  " + YourTurn;
        }

        if ((result & ChessMoveResult.Checkmate) != 0)
        {
            return "You have checkmated your opponent!";
        }

        return (result & ChessMoveResult.Check) != 0 ? "Move in progress.  Your opponent is in Check." : "Move in progress.";
    }

    /// <summary><c>gmMiniGameUI::ShowOpponentMoveResult</c> (0x004AA850): mated, or (in check and) the player's turn.</summary>
    public static string OpponentMoveResult(int result)
    {
        if ((result & ChessMoveResult.Checkmate) != 0)
        {
            return "You have been checkmated!";
        }

        return ((result & ChessMoveResult.Check) != 0 ? "You are in check!  " : string.Empty) + YourTurn;
    }

    /// <summary><c>RecvNotice_GameOver</c> (0x004AACD0): the outcome for <paramref name="team"/> and the join hint; winner -2 (the end of the game mode) has no outcome, only the hint.</summary>
    public static string GameOver(int winner, int team) => winner switch
    {
        -2 => JoinHint,
        -1 => "The game has ended in a stalemate.  " + JoinHint,
        _ when winner == team => "You are victorious!  " + JoinHint,
        _ => "You have been defeated!  " + JoinHint,
    };

    private static string Reason(int code) => code switch
    {
        ChessMoveResult.BadDirection => "The selected piece cannot move that direction",
        ChessMoveResult.BadDistance => "The selected piece cannot move that far",
        ChessMoveResult.NoPiece => "You tried to move an empty square",
        ChessMoveResult.NotYours => "The selected piece is not yours",
        ChessMoveResult.OffBoard => "You cannot move off the board",
        ChessMoveResult.OwnPiece => "You cannot attack your own pieces",
        ChessMoveResult.SelfCheck => "That move would put you in check",
        ChessMoveResult.Blocked => "You can only move through empty squares",
        ChessMoveResult.CastleOutOfCheck => "You cannot castle out of check",
        ChessMoveResult.CastleThroughCheck => "You cannot castle through check",
        ChessMoveResult.CastleAfterMoving => "You cannot castle after moving the King or Rook",
        _ => "That move is invalid",
    };
}
