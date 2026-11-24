using Lifestone.Client.Tests;

namespace Lifestone.ServerMod.Tests;

/// <summary>
/// ACE's two chess gaps, filled by the mod's <c>ChessEndGuard</c>: a mate of either side ends the game, and a finished game leaves the game mode with GameOver(0, -2) two seconds later (<see cref="ChessEndRules"/>). ACE's
/// assemblies are not in this project, so the rules run here and the seam is pinned on the source; the guard's own run is the lead's live check (the ACE log's <c>Lifestone chess end:</c> lines).
/// </summary>
public sealed class ChessEndRulesTests
{
    private const uint Winnie = 0x500000F0;
    private const uint Koji = 0x500000F1;
    private const uint Board = 0x7A9B2002;

    private static string Guard => File.ReadAllText(RepositoryFiles.PathOf("server", "mod", "Lifestone.ServerMod", "ChessEndGuard.cs"));

    [Fact]
    public void The_guard_is_on_unless_the_flag_says_ace()
    {
        Assert.True(ChessEndRules.IsOn(null));
        Assert.True(ChessEndRules.IsOn("on"));
        Assert.False(ChessEndRules.IsOn("ace"));
        Assert.False(ChessEndRules.IsOn(" Ace "));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    public void The_mated_side_loses_to_the_other_colour(int sideToMove, int winner) => Assert.Equal(winner, ChessEndRules.Winner(sideToMove));

    [Theory]
    [InlineData(false, true, 3, false)] // not in progress
    [InlineData(true, false, 3, false)] // not settled
    [InlineData(true, true, 0, false)] // no move made yet
    [InlineData(true, true, 3, true)]
    public void A_position_is_tested_only_once_it_has_settled(bool inProgress, bool settled, int moves, bool tested) =>
        Assert.Equal(tested, new ChessEndRules().ShouldTest(Board, moves, inProgress, settled));

    [Theory]
    [InlineData(false, (int)ChessEndRules.AiPhase.Idle, false, 0, true)] // a player to move, nothing pending
    [InlineData(false, (int)ChessEndRules.AiPhase.Idle, true, 0, false)] // a piece still moving
    [InlineData(false, (int)ChessEndRules.AiPhase.Idle, false, 1, false)] // an action queued: ACE runs it first
    [InlineData(false, (int)ChessEndRules.AiPhase.Working, false, 0, false)]
    [InlineData(true, (int)ChessEndRules.AiPhase.ToStart, false, 0, true)] // the AI to move, before it looks
    [InlineData(true, (int)ChessEndRules.AiPhase.NoMove, false, 0, true)] // the AI found no move: FinishAiMove would test the player's colour (ChessMatch.cs:446-453)
    [InlineData(true, (int)ChessEndRules.AiPhase.NoMove, false, 2, true)] // ACE runs queued actions only once its AI is idle
    [InlineData(true, (int)ChessEndRules.AiPhase.NoMove, true, 0, false)]
    [InlineData(true, (int)ChessEndRules.AiPhase.Working, false, 0, false)]
    [InlineData(true, (int)ChessEndRules.AiPhase.Moved, false, 0, false)] // the AI's move is on the board, not yet logged
    [InlineData(true, (int)ChessEndRules.AiPhase.Idle, false, 0, false)]
    public void A_position_settles_for_a_player_with_the_ai_idle_and_for_the_ai_before_it_moves(bool aiToMove, int ai, bool pieceMoving, int queued, bool settled) =>
        Assert.Equal(settled, ChessEndRules.Settled(aiToMove, (ChessEndRules.AiPhase)ai, pieceMoving, queued));

    [Fact]
    public void Each_position_is_tested_once_and_a_finished_board_starts_over()
    {
        var rules = new ChessEndRules();
        Assert.True(rules.ShouldTest(Board, 3, true, true));
        Assert.False(rules.ShouldTest(Board, 3, true, true));
        Assert.True(rules.ShouldTest(Board, 4, true, true));

        rules.Keep([Winnie], []); // the match finished: the board has none
        Assert.True(rules.ShouldTest(Board, 4, true, true));
    }

    [Fact]
    public void The_clients_wait_and_stand_in_use_the_mods_exit_delay() =>
        Assert.Equal(ChessEndRules.ExitDelaySeconds, Lifestone.Client.Chess.ChessEndWatch.ServerExitDelaySeconds);

    [Fact]
    public void A_game_that_ended_with_a_result_leaves_the_game_mode_two_seconds_later_once()
    {
        var rules = new ChessEndRules();
        rules.InGame(Winnie, Board, totalGames: 5);
        Assert.True(rules.OutOfGame(Winnie, totalGames: 6, now: 10.0));

        Assert.Empty(rules.Due(11.9));
        Assert.Equal([(Winnie, Board)], rules.Due(12.0));
        Assert.Empty(rules.Due(20.0));
        Assert.False(rules.OutOfGame(Winnie, totalGames: 6, now: 20.0)); // no game since
    }

    [Fact]
    public void A_quit_while_waiting_adds_no_game_and_gets_no_second_end()
    {
        // ACE's Finish(-2) sends the -2 itself and counts no game (ChessMatch.cs:346-353).
        var rules = new ChessEndRules();
        rules.InGame(Winnie, Board, totalGames: 5);
        Assert.False(rules.OutOfGame(Winnie, totalGames: 5, now: 10.0));
        Assert.Empty(rules.Due(30.0));
    }

    [Fact]
    public void A_new_game_or_a_logout_before_the_end_drops_it()
    {
        var rules = new ChessEndRules();
        rules.InGame(Winnie, Board, 5);
        rules.InGame(Koji, Board, 9);
        Assert.True(rules.OutOfGame(Winnie, 6, 10.0));
        Assert.True(rules.OutOfGame(Koji, 10, 10.0));

        rules.InGame(Winnie, Board, 6); // a new game within the two seconds: its board must not be reset by the old end
        rules.Keep([Winnie], [Board]); // Koji logged out
        Assert.Empty(rules.Due(12.0));
    }

    [Fact]
    public void The_guard_uses_aces_own_mate_test_and_finish_and_sends_the_end_for_board_zero()
    {
        var guard = Guard;
        Assert.Contains("match.Logic.InCheckmate(turn, true)", guard, StringComparison.Ordinal);
        Assert.Contains("ChessEndRules.Settled(side.IsAi(), Phase(match), match.WaitingForMotion, match.Actions.Count)", guard, StringComparison.Ordinal);
        Assert.Contains("match.AiFuture?.Result == ChessMoveResult.NoMoveResult ? ChessEndRules.AiPhase.NoMove : ChessEndRules.AiPhase.Moved", guard, StringComparison.Ordinal);
        Assert.Contains("match.Finish(winner)", guard, StringComparison.Ordinal);
        Assert.Contains("new GameEventGameOver(player.Session, new ObjectGuid(0), ChessEndRules.EndGameWinner)", guard, StringComparison.Ordinal);
        Assert.Contains("PlayerManager.GetOnlinePlayer(who) is { ChessMatch: null }", guard, StringComparison.Ordinal);
        Assert.Contains("WorldManager.DelayManager.EnqueueAction(new Pass(this))", guard, StringComparison.Ordinal);
    }
}
