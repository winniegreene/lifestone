using Lifestone.Client.Chess;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Dialogs;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.Session.StandIn;
using Lifestone.Client.Tests.RetailUi.Screens;
using Lifestone.Client.Tests.Session;
using Lifestone.Data.Tests;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Session;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The mini-game page over the real layout (<see cref="GameMiniGamePage"/>; docs/retail-ui.md section 23.24), through the shell the game builds (the seam <c>GamePanels.S24.cs</c>), in the world of
/// the stand-in. The server's chess events are fed to the session's reducer as ACE writes them, so each step is the page's own; the sends are read back from the stand-in.
/// </summary>
public sealed class GameMiniGamePageTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint Board = 0x7A9B2002;

    private sealed class Rig(LoginRig login, GamePlayScreen screen, IAcSessionSink sink) : IDisposable
    {
        public LoginRig Login { get; } = login;

        public GamePlayScreen Screen { get; } = screen;

        public GameMiniGamePage Page => Assert.Single(Screen.PanelControllers!.ControllersOf(GameMiniGamePage.Page).OfType<GameMiniGamePage>());

        public UiElement Element => Screen.PanelHost!.ElementFor(GameMiniGamePage.Page)!;

        public StandInServer Server => StandInSessions.Server(Login.Session.Reducer);

        public IEnumerable<uint> Sent => Server.ChessSends.Select(static s => s.Type);

        public void Dispose() => Login.Dispose();

        public void Feed(Action<IAcSessionSink, InboundContext, GameEventHeader> send)
        {
            send(sink, new InboundContext(0, MessageQueue.Ui, Login.Time.GetTimestamp()), new GameEventHeader(ReducerHarness.PlayerGuid, 1, 0));
            Login.Frame();
        }

        /// <summary>The stand-in's board in the world, as its CreateObject carries it (ItemType Gameboard, Stuck, weenie 14341).</summary>
        public void CreateBoard()
        {
            var basis = ReducerHarness.Create(Board, ReducerHarness.Stamps(), null, name: StandInChessBoard.Name);
            var board = basis with
            {
                Weenie = basis.Weenie with
                {
                    WeenieClassId = StandInChessBoard.Wcid,
                    ItemType = StandInChessBoard.GameboardItemType,
                    ContainerId = null,
                    ObjectDescriptionFlags = StandInChessBoard.StuckFlag,
                },
            };
            sink.OnCreateObject(new InboundContext(0, MessageQueue.SmartBox, 0), board, isUpdate: false);
            Login.Frame();
        }

        public void Joined(int team = 0) => Feed((s, c, h) => s.OnChessJoinResponse(c, h, new ChessJoinResponseEvent(Board, team)));

        public void Started(int first = 0) => Feed((s, c, h) => s.OnChessStartGame(c, h, new ChessStartGameEvent(Board, first)));

        public void Answer(int result) => Feed((s, c, h) => s.OnChessMoveResponse(c, h, new ChessMoveResponseEvent(Board, result)));

        public void Opponent(int x0, int y0, int x1, int y1) =>
            Feed((s, c, h) => s.OnChessOpponentTurn(c, h, new ChessOpponentTurnEvent(Board, 1, new ChessGameMove(5, 0x50000002, x0, y0, x1, y1, 0))));

        public void Over(uint board, int winner) => Feed((s, c, h) => s.OnChessGameOver(c, h, new ChessGameOverEvent(board, winner)));

        /// <summary>The page in a game as White, the player to move.</summary>
        public void Playing()
        {
            Page.BeginGame(Board);
            Login.Frame();
            Joined();
            Started();
            Assert.Equal(MiniGameStep.YourTurn, Page.GameStep);
        }

        /// <summary>Clicks a board cell with the mouse through the input router (a hidden cell's press lands on the list box).</summary>
        public void ClickCell(int cell)
        {
            Login.Click(Page.Board.Cells[cell]);
            Login.Frame();
        }

        public bool MarkShown(int cell) => Page.Board.Cells[cell].GetChildRecursive(ChessBoardGrid.SelectionId)!.Visible;
    }

    private Rig Enter(UiRetailGlitches glitches = UiRetailGlitches.None)
    {
        IInboundMessageHandler? handler = null;
        var login = new LoginRig(fixture, h =>
        {
            handler = h;
            StandInSessions.DataCheckThenCharacterSelect(h, TimeSpan.FromSeconds(2));
            StandInSessions.AnswerLocally(h, TimeSpan.FromSeconds(0.6));
        }, liveGame: true, glitches: glitches);
        login.Run(2.5);
        StandInSessions.AnswerWorld(handler!, new StandInVisit(), TimeSpan.FromSeconds(0.1));
        login.Flow.QueueUIMode(Lifestone.Client.RetailUi.Flow.UiModes.GamePlay);
        login.Frame();
        login.Frame();
        var screen = Assert.IsType<GamePlayScreen>(login.Flow.CurrentScreen);
        var sink = Assert.IsAssignableFrom<IAcSessionSink>(handler);
        sink.OnSessionEvent(SessionEvent.PhaseChanged(login.Time.GetTimestamp(), SessionPhase.CharacterSelect, SessionPhase.InWorld));
        sink.OnPlayerCreate(new InboundContext(0, MessageQueue.SmartBox, 0), new PlayerCreateMsg(ReducerHarness.PlayerGuid));
        login.Frame();
        Assert.True(login.RunUntil(() => screen.PanelControllers?.ControllersOf(GameMiniGamePage.Page).OfType<GameMiniGamePage>().Any() == true, 5), "the mini-game page was not built");
        return new Rig(login, screen, sink);
    }

    [RequiresLocalDatsFact]
    public void The_page_is_built_with_64_cells_and_the_pass_button_hidden()
    {
        using var rig = Enter();
        Assert.Equal(PanelPageKind.Built, rig.Screen.PanelHost!.KindOf(GameMiniGamePage.Page));
        Assert.Equal(64, rig.Page.Board.Cells.Count);
        Assert.False(rig.Element.GetChildRecursive(GameMiniGamePage.PassId)!.Visible);
        Assert.True(rig.Element.GetChildRecursive(GameMiniGamePage.ResignId)!.Visible);
        Assert.True(rig.Element.GetChildRecursive(GameMiniGamePage.StalemateId)!.Visible);
        Assert.NotNull(rig.Page.Indicator);
        Assert.Equal(GameMiniGamePage.IndicatorGhosted, rig.Page.Indicator!.State);
        Assert.DoesNotContain(rig.Login.Log.Lines, static l => l.Contains("TODO(chess-begin-game-hook)", StringComparison.Ordinal)); // the shell has an item use, which the seam hooks
    }

    [RequiresLocalDatsFact]
    [Trait("Tier", "Timing")] // a wall-clock bound on one staged unit, which a loaded machine misses
    public void The_controller_is_built_in_one_staged_unit_under_the_budget()
    {
        using var rig = Enter();
        var panels = rig.Screen.PanelControllers!;
        GameMiniGamePage.Create(panels)!.Dispose(); // warm
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var second = GameMiniGamePage.Create(panels);
        clock.Stop();
        Assert.NotNull(second);
        second.Dispose();
        Assert.True(clock.Elapsed.TotalMilliseconds < 8, $"building the controller took {clock.Elapsed.TotalMilliseconds:F2} ms");
    }

    [RequiresLocalDatsFact]
    public void A_use_of_a_board_through_the_item_use_begins_the_game_as_UsingItem_s_result_7_and_sends_no_use()
    {
        // CPlayerSystem::UsingItem's result 7 (11.6096 0x00563D10, a stuck board the player does not own): the item use's BeginGame hook, set by the seam, is the page's BeginGame.
        using var rig = Enter();
        var use = Assert.IsType<GameItemUse>(rig.Login.Manager.ItemUse);
        Assert.NotNull(use.BeginGame);
        rig.CreateBoard();
        Assert.True(rig.Login.Session.State.Objects.Contains(Board), "the board never reached the session");
        var uses = use.Uses;

        var result = use.UseObject(Board);
        rig.Login.Frame();

        Assert.Equal(7, result.UseResult);
        Assert.Equal(uses, use.Uses); // no 0x0036
        Assert.Equal(GameMiniGamePage.Page, rig.Screen.PanelHost!.CurrentPanel);
        Assert.Equal(GameMiniGamePage.IndicatorLit, rig.Page.Indicator!.State);
        Assert.Equal(Board, rig.Page.CurrentGame);
        Assert.Equal([GameActionTypes.ChessJoin], rig.Sent);
        Assert.DoesNotContain(rig.Login.Log.Lines, static l => l.Contains("TODO(target-use-begin-game)", StringComparison.Ordinal));
    }

    [RequiresLocalDatsFact]
    public void Begin_game_shows_the_page_lights_the_indicator_and_asks_to_join_once()
    {
        using var rig = Enter();
        Assert.True(rig.Page.BeginGame(Board));
        rig.Login.Frame();

        Assert.Equal(GameMiniGamePage.Page, rig.Screen.PanelHost!.CurrentPanel);
        Assert.True(rig.Element.Visible);
        Assert.Equal(GameMiniGamePage.IndicatorLit, rig.Page.Indicator!.State);
        Assert.Equal([GameActionTypes.ChessJoin], rig.Sent);
        Assert.Equal(MiniGameText.Joining, rig.Page.Lines[^1]);
        Assert.Equal(MiniGameStep.Joining, rig.Page.GameStep);

        rig.Page.BeginGame(Board);
        rig.Login.Frame();
        Assert.Equal(MiniGameText.AlreadyPlayingThis, rig.Page.Lines[^1]);
        rig.Page.BeginGame(Board + 1);
        Assert.Equal(MiniGameText.AlreadyPlayingAnother, rig.Page.Lines[^1]);
        Assert.Single(rig.Sent);
    }

    [RequiresLocalDatsFact]
    public void The_join_draws_the_board_from_white_s_side_and_the_start_gives_the_turn()
    {
        using var rig = Enter();
        rig.Page.BeginGame(Board);
        rig.Joined();

        var board = rig.Page.Board;
        Assert.Equal(32, board.Cells.Count(static c => c.Visible));
        Assert.Equal(board.IconFor(ChessPieceType.Rook, 1), board.PictureOf(0)); // a8, the top-left cell from White's side
        Assert.Equal(board.IconFor(ChessPieceType.King, 0), board.PictureOf(60)); // e1
        Assert.NotEqual(0u, board.PictureOf(60));
        Assert.Equal(MiniGameText.Joined, rig.Page.Lines[^1]);

        rig.Started();
        Assert.Equal(MiniGameText.BegunYourTurn, rig.Page.Lines[^1]);
    }

    [RequiresLocalDatsFact]
    public void Two_clicks_send_the_move_and_the_answers_bring_the_opponent_s_move_and_the_turn()
    {
        using var rig = Enter();
        rig.Playing();

        rig.ClickCell(52); // e2
        Assert.True(rig.MarkShown(52));
        rig.ClickCell(36); // e4: an empty cell, hidden, so the press lands on the list box
        Assert.Equal(MiniGameStep.MoveSent, rig.Page.GameStep);
        Assert.Equal((GameActionTypes.ChessMove, 12u, 28u), rig.Server.ChessSends[^1]);
        Assert.True(rig.MarkShown(36));
        Assert.Equal("Move in progress.", rig.Page.Lines[^1]);

        rig.Answer(ChessMoveResult.ToEmpty);
        Assert.Equal(MiniGameText.WaitingForOpponent, rig.Page.Lines[^1]);
        Assert.False(rig.MarkShown(36));
        rig.Opponent(4, 6, 4, 4);
        Assert.Equal(MiniGameStep.YourTurn, rig.Page.GameStep);
        Assert.Equal(MiniGameText.YourTurn, rig.Page.Lines[^1]);
        Assert.Equal(rig.Page.Board.IconFor(ChessPieceType.Pawn, 1), rig.Page.Board.PictureOf(28)); // e5
    }

    [RequiresLocalDatsFact]
    public void A_refused_move_restores_the_board_and_the_player_moves_again()
    {
        using var rig = Enter();
        rig.Playing();
        rig.Page.PressCell(52);
        rig.Page.PressCell(36);
        rig.Answer(ChessMoveResult.Invalid);

        Assert.Equal(MiniGameStep.YourTurn, rig.Page.GameStep);
        Assert.Equal("That move is invalid, try again.  It is your turn to move.", rig.Page.Lines[^1]);
        Assert.Equal(rig.Page.Board.IconFor(ChessPieceType.Pawn, 0), rig.Page.Board.PictureOf(52));
        Assert.DoesNotContain(Enumerable.Range(0, 64), rig.MarkShown);
        rig.Page.PressCell(52);
        rig.Page.PressCell(44); // e3
        Assert.Equal(MiniGameStep.MoveSent, rig.Page.GameStep);
        rig.Login.Run(1.0); // the action lane's rate limit
        Assert.Equal((GameActionTypes.ChessMove, 12u, 20u), rig.Server.ChessSends[^1]);
    }

    [RequiresLocalDatsFact]
    public void Under_the_retail_rules_a_refused_move_leaves_the_game_stuck()
    {
        using var rig = Enter(UiRetailGlitches.ChessRules);
        rig.Playing();
        rig.Page.PressCell(52);
        rig.Page.PressCell(36);
        rig.Answer(ChessMoveResult.Invalid);

        Assert.True(rig.MarkShown(36)); // the mark stays on the destination, now empty
        rig.Page.PressCell(44);
        Assert.Equal("You tried to move an empty square, try again.  It is your turn to move.", rig.Page.Lines[^1]);
        rig.Page.PressCell(52);
        rig.Page.PressCell(44);
        Assert.Equal("The selected piece is not yours, try again.  It is your turn to move.", rig.Page.Lines[^1]);
        Assert.Single(rig.Server.ChessSends, static s => s.Type == GameActionTypes.ChessMove);
    }

    [RequiresLocalDatsFact]
    public void An_opponent_move_the_rules_refuse_is_applied_by_default_and_dropped_under_the_retail_rules()
    {
        using var fixedRig = Enter();
        fixedRig.Playing();
        fixedRig.Page.PressCell(52);
        fixedRig.Page.PressCell(36);
        fixedRig.Answer(ChessMoveResult.ToEmpty);
        fixedRig.Opponent(5, 7, 1, 3); // f8-b4 through its own pawn on e7
        Assert.Contains(fixedRig.Login.Log.Lines, static l => l.Contains("TODO(chess-move-disagreement)", StringComparison.Ordinal));
        Assert.Equal(fixedRig.Page.Board.IconFor(ChessPieceType.Bishop, 1), fixedRig.Page.Board.PictureOf(33)); // b4
        fixedRig.Page.PressCell(62); // g1
        fixedRig.Page.PressCell(45); // f3
        Assert.Equal(MiniGameStep.MoveSent, fixedRig.Page.GameStep);

        using var retail = Enter(UiRetailGlitches.ChessRules);
        retail.Playing();
        retail.Page.PressCell(52);
        retail.Page.PressCell(36);
        retail.Answer(ChessMoveResult.ToEmpty);
        retail.Opponent(5, 7, 1, 3);
        Assert.Equal(0u, retail.Page.Board.PictureOf(33));
        retail.Page.PressCell(62);
        retail.Page.PressCell(45);
        Assert.Equal("The selected piece is not yours, try again.  It is your turn to move.", retail.Page.Lines[^1]);
    }

    [RequiresLocalDatsFact]
    public void The_stalemate_button_offers_then_withdraws_and_without_a_game_says_so()
    {
        using var rig = Enter();
        Assert.True(rig.Screen.PanelHost!.Toggle(GameMiniGamePage.Page));
        rig.Login.Frame();
        rig.Login.Click(rig.Element.GetChildRecursive(GameMiniGamePage.StalemateId)!);
        rig.Login.Frame();
        Assert.Equal(MiniGameText.NotPlaying, rig.Page.Lines[^1]);
        Assert.Empty(rig.Sent);

        rig.Playing();
        rig.Login.Click(rig.Element.GetChildRecursive(GameMiniGamePage.StalemateId)!);
        rig.Login.Frame();
        rig.Login.Click(rig.Element.GetChildRecursive(GameMiniGamePage.StalemateId)!);
        rig.Login.Frame();
        rig.Login.Run(0.5);
        Assert.Equal([1u, 0u], rig.Server.ChessSends.Where(static s => s.Type == GameActionTypes.ChessStalemate).Select(static s => s.First));
    }

    [RequiresLocalDatsFact]
    public void Resign_asks_once_and_yes_quits_and_ends_the_game_mode()
    {
        using var rig = Enter();
        rig.Playing();
        var resign = rig.Element.GetChildRecursive(GameMiniGamePage.ResignId)!;
        rig.Login.Click(resign);
        rig.Login.Frame();
        var question = rig.Page.ResignDialog;
        Assert.NotEqual(0u, question);
        Assert.Equal(MiniGameText.ResignQuestion, rig.Login.DialogText(question));
        rig.Login.Click(resign);
        rig.Login.Frame();
        Assert.Single(rig.Login.Manager.Dialogs.OpenDialogs);

        rig.Login.Click(rig.Login.Dialog(question)!.GetChildRecursive(UiConfirmationDialog.YesButton)!);
        rig.Login.Frame();
        Assert.Equal(GameActionTypes.ChessQuit, rig.Sent.Last());
        Assert.False(rig.Element.Visible);
        Assert.Equal(GameMiniGamePage.IndicatorGhosted, rig.Page.Indicator!.State);
        Assert.Equal(MiniGameText.JoinHint, rig.Page.Lines[^1]);
        Assert.Equal(0u, rig.Page.CurrentGame);
    }

    [RequiresLocalDatsFact]
    public void A_resign_question_closed_unanswered_is_forgotten_by_default_and_kept_under_the_retail_page()
    {
        using var fixedRig = Enter();
        fixedRig.Page.Resign();
        fixedRig.Login.Manager.Dialogs.CloseDialog(fixedRig.Page.ResignDialog);
        fixedRig.Login.Frame();
        Assert.Equal(0u, fixedRig.Page.ResignDialog);
        fixedRig.Page.Resign();
        Assert.NotEqual(0u, fixedRig.Page.ResignDialog);

        using var retail = Enter(UiRetailGlitches.ChessPage);
        retail.Page.Resign();
        var kept = retail.Page.ResignDialog;
        retail.Login.Manager.Dialogs.CloseDialog(kept);
        retail.Login.Frame();
        Assert.Equal(kept, retail.Page.ResignDialog);
        retail.Page.Resign();
        Assert.Empty(retail.Login.Manager.Dialogs.OpenDialogs);
    }

    [RequiresLocalDatsFact]
    public void A_refused_join_ghosts_the_indicator_by_default_and_leaves_it_lit_under_the_retail_page()
    {
        using var fixedRig = Enter();
        fixedRig.Page.BeginGame(Board);
        fixedRig.Joined(-1);
        Assert.Equal(MiniGameText.CouldNotJoin, fixedRig.Page.Lines[^1]);
        Assert.Equal((MiniGameStep.Idle, 0u), (fixedRig.Page.GameStep, fixedRig.Page.CurrentGame));
        Assert.Equal(GameMiniGamePage.IndicatorGhosted, fixedRig.Page.Indicator!.State);

        using var retail = Enter(UiRetailGlitches.ChessPage);
        retail.Page.BeginGame(Board);
        retail.Joined(-1);
        Assert.Equal(GameMiniGamePage.IndicatorLit, retail.Page.Indicator!.State);
    }

    [RequiresLocalDatsFact]
    public void Game_over_says_the_outcome_minus_two_ends_the_game_mode_and_another_board_is_ignored()
    {
        using var rig = Enter();
        rig.Playing();
        rig.Over(Board + 1, 1);
        Assert.Equal(MiniGameStep.YourTurn, rig.Page.GameStep);

        rig.Over(Board, 1);
        Assert.Equal(MiniGameText.GameOver(1, 0), rig.Page.Lines[^1]);
        Assert.Equal((MiniGameStep.Idle, 0u, -1), (rig.Page.GameStep, rig.Page.CurrentGame, rig.Page.Team));
        Assert.True(rig.Element.Visible); // the page stays until the game mode ends
        Assert.Equal(GameMiniGamePage.IndicatorLit, rig.Page.Indicator!.State);

        rig.Over(0, -2); // the server mod's end of the game mode, as ACE's legacy board sent it: the current game is 0 now
        Assert.False(rig.Element.Visible);
        Assert.Equal(GameMiniGamePage.IndicatorGhosted, rig.Page.Indicator.State);
        Assert.Equal(MiniGameText.JoinHint, rig.Page.Lines[^1]); // every winner, -2 too, writes the join hint (RecvNotice_GameOver)
    }

    [RequiresLocalDatsFact]
    public void A_game_s_end_clears_the_selection_mark_by_default_and_leaves_it_drawn_under_the_retail_page()
    {
        using var fixedRig = Enter();
        fixedRig.Playing();
        fixedRig.Page.PressCell(53); // f2
        Assert.True(fixedRig.MarkShown(53));
        fixedRig.Over(Board, 1); // the opponent resigned
        Assert.Null(fixedRig.Page.Board.Selection);
        Assert.False(fixedRig.MarkShown(53));

        using var retail = Enter(UiRetailGlitches.ChessPage);
        retail.Playing();
        retail.Page.PressCell(53);
        retail.Over(Board, 1);
        Assert.Null(retail.Page.Board.Selection);
        Assert.True(retail.MarkShown(53)); // GotoDefaultState draws nothing
    }

    [RequiresLocalDatsFact]
    public void A_waiting_game_s_minus_two_ends_the_game_mode_with_the_join_hint()
    {
        using var rig = Enter();
        rig.Page.BeginGame(Board);
        rig.Login.Frame();
        rig.Joined();
        var lines = rig.Page.Lines.Count;
        rig.Over(Board, -2); // ACE's ChessMatch.QuitDelayed: Finish(-2) while the match waits for a second player
        Assert.Equal(lines + 1, rig.Page.Lines.Count);
        Assert.Equal(MiniGameText.JoinHint, rig.Page.Lines[^1]);
        Assert.Equal((MiniGameStep.Idle, 0u), (rig.Page.GameStep, rig.Page.CurrentGame));
        Assert.False(rig.Element.Visible);
        Assert.Equal(GameMiniGamePage.IndicatorGhosted, rig.Page.Indicator!.State);
    }

    [RequiresLocalDatsFact]
    public void The_close_button_hides_the_page_the_game_goes_on_and_the_lit_indicator_reopens_it()
    {
        using var rig = Enter();
        rig.Login.Click(rig.Page.Indicator!);
        rig.Login.Frame();
        Assert.False(rig.Element.Visible); // a ghosted indicator takes no click

        rig.Playing();
        rig.Login.Click(rig.Element.GetChildRecursive(GameMiniGamePage.CloseId)!);
        rig.Login.Frame();
        Assert.False(rig.Element.Visible);
        Assert.Equal((Board, MiniGameStep.YourTurn), (rig.Page.CurrentGame, rig.Page.GameStep));
        Assert.Equal(GameMiniGamePage.IndicatorLit, rig.Page.Indicator!.State);

        rig.Login.Click(rig.Page.Indicator);
        rig.Login.Frame();
        Assert.True(rig.Element.Visible);
        Assert.Equal(GameMiniGamePage.Page, rig.Screen.PanelHost!.CurrentPanel);
    }

    [RequiresLocalDatsFact]
    public void A_mate_is_followed_by_the_servers_game_over_and_the_end_of_the_game_mode()
    {
        using var rig = Enter();
        rig.Playing();
        rig.Page.PressCell(53); // f2
        rig.Page.PressCell(45); // f3
        rig.Answer(ChessMoveResult.ToEmpty);
        rig.Opponent(4, 6, 4, 4); // e7-e5
        rig.Page.PressCell(54); // g2
        rig.Page.PressCell(38); // g4
        rig.Answer(ChessMoveResult.ToEmpty);
        rig.Opponent(3, 7, 7, 3); // Qd8-h4 mate
        Assert.Equal("You have been checkmated!", rig.Page.Lines[^1]);
        Assert.Single(rig.Login.Log.Lines, static l => l.Contains("a move mated; the page waits for the GameOver", StringComparison.Ordinal));

        // What the server mod's ChessEndGuard sends: the game to Black, then GameOver(0, -2) after its delay.
        rig.Over(Board, 1);
        Assert.Equal(MiniGameText.GameOver(1, 0), rig.Page.Lines[^1]);
        Assert.Equal(MiniGameStep.Idle, rig.Page.GameStep);
        rig.Login.Run(ChessEndWatch.ServerExitDelaySeconds);
        rig.Over(0, -2);
        Assert.Equal(GameMiniGamePage.IndicatorGhosted, rig.Page.Indicator!.State);
        rig.Login.Run(ChessEndWatch.EndOfGameModeWaitSeconds + 1.0);
        Assert.DoesNotContain(rig.Login.Log.Lines, static l => l.Contains("TODO(chess-checkmate-no-gameover)", StringComparison.Ordinal) || l.Contains("TODO(chess-exit-game-mode)", StringComparison.Ordinal));
    }

    [RequiresLocalDatsFact]
    public void Without_the_server_mod_a_mate_with_no_game_over_and_a_result_with_no_end_of_the_game_mode_are_logged_once_by_name()
    {
        using var rig = Enter();
        rig.Playing();
        rig.Page.PressCell(53); // f2-f3
        rig.Page.PressCell(45);
        rig.Answer(ChessMoveResult.ToEmpty);
        rig.Opponent(4, 6, 4, 4); // e7-e5
        rig.Page.PressCell(54); // g2-g4
        rig.Page.PressCell(38);
        rig.Answer(ChessMoveResult.ToEmpty);
        rig.Opponent(3, 7, 7, 3); // Qd8-h4 mate, and ACE alone sends no GameOver

        rig.Login.Run(ChessEndWatch.MateGameOverWaitSeconds - 1.0);
        Assert.DoesNotContain(rig.Login.Log.Lines, static l => l.Contains("TODO(chess-checkmate-no-gameover)", StringComparison.Ordinal));
        rig.Login.Run(2.0);
        Assert.Single(rig.Login.Log.Lines, static l => l.Contains("TODO(chess-checkmate-no-gameover)", StringComparison.Ordinal));

        rig.Page.TryToQuitGame(true); // the player resigns: the page leaves the game mode itself
        rig.Login.Frame();
        Assert.Equal(GameMiniGamePage.IndicatorGhosted, rig.Page.Indicator!.State);

        rig.Playing(); // a second game, which the opponent resigns: ACE alone sends no GameOver(0, -2) after it
        rig.Over(Board, 0);
        rig.Login.Run(ChessEndWatch.EndOfGameModeWaitSeconds - 1.0);
        Assert.DoesNotContain(rig.Login.Log.Lines, static l => l.Contains("TODO(chess-exit-game-mode)", StringComparison.Ordinal));
        rig.Login.Run(2.0);
        Assert.Single(rig.Login.Log.Lines, static l => l.Contains("TODO(chess-exit-game-mode)", StringComparison.Ordinal));
        Assert.Equal(GameMiniGamePage.IndicatorLit, rig.Page.Indicator.State);
        Assert.Single(rig.Login.Log.Lines, static l => l.Contains("TODO(chess-checkmate-no-gameover)", StringComparison.Ordinal));
    }

    [RequiresLocalDatsFact]
    public void A_join_with_no_answer_stays_joining_until_resign_ends_it()
    {
        using var rig = Enter();
        rig.Page.BeginGame(Board); // the stand-in placed no board, so it answers nothing, as ACE does without a Game on the landblock
        rig.Login.Run(1.0);
        Assert.Equal(MiniGameStep.Joining, rig.Page.GameStep);
        rig.Page.BeginGame(Board);
        Assert.Equal(MiniGameText.AlreadyPlayingThis, rig.Page.Lines[^1]);

        rig.Page.TryToQuitGame(true);
        rig.Login.Frame();
        Assert.Equal(MiniGameStep.Idle, rig.Page.GameStep);
        Assert.False(rig.Element.Visible);
    }
}
