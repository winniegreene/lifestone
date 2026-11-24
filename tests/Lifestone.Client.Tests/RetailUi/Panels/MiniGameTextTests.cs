using Lifestone.Client.Chess;
using Lifestone.Client.RetailUi.Panels;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>The mini-game page's texts (<see cref="MiniGameText"/>): every refusal, the accepted and the opponent's results, and the game's end, as <c>gmMiniGameUI</c> words them.</summary>
public sealed class MiniGameTextTests
{
    [Theory]
    [InlineData(ChessMoveResult.BadDirection, "The selected piece cannot move that direction")]
    [InlineData(ChessMoveResult.BadDistance, "The selected piece cannot move that far")]
    [InlineData(ChessMoveResult.NoPiece, "You tried to move an empty square")]
    [InlineData(ChessMoveResult.NotYours, "The selected piece is not yours")]
    [InlineData(ChessMoveResult.OffBoard, "You cannot move off the board")]
    [InlineData(ChessMoveResult.OwnPiece, "You cannot attack your own pieces")]
    [InlineData(ChessMoveResult.SelfCheck, "That move would put you in check")]
    [InlineData(ChessMoveResult.Blocked, "You can only move through empty squares")]
    [InlineData(ChessMoveResult.CastleOutOfCheck, "You cannot castle out of check")]
    [InlineData(ChessMoveResult.CastleThroughCheck, "You cannot castle through check")]
    [InlineData(ChessMoveResult.CastleAfterMoving, "You cannot castle after moving the King or Rook")]
    [InlineData(ChessMoveResult.Invalid, "That move is invalid")]
    [InlineData(ChessMoveResult.BadBoard, "That move is invalid")]
    [InlineData(0, "That move is invalid")]
    public void A_refusal_names_its_reason_and_asks_again(int code, string reason) =>
        Assert.Equal(reason + ", try again.  It is your turn to move.", MiniGameText.MoveResult(code));

    [Fact]
    public void Not_your_turn_is_its_own_line_in_retail_s_spelling() =>
        Assert.Equal("Its not your turn, please wait for your opponents move.", MiniGameText.MoveResult(ChessMoveResult.NotYourTurn));

    [Fact]
    public void An_accepted_move_says_it_is_in_progress_with_the_check_or_the_mate()
    {
        Assert.Equal("Move in progress.", MiniGameText.MoveResult(ChessMoveResult.ToEmpty));
        Assert.Equal("Move in progress.  Your opponent is in Check.", MiniGameText.MoveResult(ChessMoveResult.ToOccupied | ChessMoveResult.Check));
        Assert.Equal("You have checkmated your opponent!", MiniGameText.MoveResult(ChessMoveResult.ToEmpty | ChessMoveResult.Checkmate));
    }

    [Fact]
    public void The_opponent_s_move_gives_the_turn_the_check_or_the_mate()
    {
        Assert.Equal("It is your turn to move.", MiniGameText.OpponentMoveResult(ChessMoveResult.ToEmpty));
        Assert.Equal("You are in check!  It is your turn to move.", MiniGameText.OpponentMoveResult(ChessMoveResult.ToEmpty | ChessMoveResult.Check));
        Assert.Equal("You have been checkmated!", MiniGameText.OpponentMoveResult(ChessMoveResult.ToEmpty | ChessMoveResult.Checkmate));
    }

    [Fact]
    public void The_game_s_end_says_the_outcome_for_the_team_and_the_hint_and_minus_two_only_the_hint()
    {
        Assert.Equal("The game has ended in a stalemate.  To join a game, select and use the game board.", MiniGameText.GameOver(-1, 0));
        Assert.Equal("You are victorious!  To join a game, select and use the game board.", MiniGameText.GameOver(1, 1));
        Assert.Equal("You have been defeated!  To join a game, select and use the game board.", MiniGameText.GameOver(0, 1));
        Assert.Equal(MiniGameText.JoinHint, MiniGameText.GameOver(-2, 0));
    }
}
