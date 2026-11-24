using System.Globalization;
using System.Numerics;
using Lifestone.Client.Chess;
using Lifestone.Client.Play;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Dialogs;
using Lifestone.Client.RetailUi.Input;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.StandIn;

namespace Lifestone.Game.Sessions;

// Retail-gap slice S24 (chess): the mini-game page (page 9, gmMiniGameUI 0x1000001E) and its indicator, docs/retail-ui.md section 23.24. This file is the slice's alone: its play checks on the stand-in,
// run by PlayChecks.Panels.cs after the built pages' checks; the page's frame (9-mini-games) is taken afterwards with the other pages'.
public sealed partial class PlayChecks
{
    /// <summary>The stand-in chess board the checks place (a world object id no other check uses).</summary>
    public const uint ChessBoardGuid = 0x80000B40;

    /// <summary>
    /// The mini-game page on the stand-in: a board is placed, the shell's item use of it (UsingItem's result 7, BeginGame) opens the page, lights the indicator and joins with no Use of the board; the stand-in's answer draws the board and its placeholder second player starts
    /// the game; two clicks through the input router send a move and the opponent's answer comes back; a move the server refuses leaves the player to move again; Stalemate sends its offer; the
    /// review frame <see cref="PanelFramesPlan.ChessGameFrame"/>; Resign asks, Yes quits and the game mode ends.
    /// </summary>
    private async Task PanelS24ChecksAsync(GamePlayScreen shell)
    {
        const string beginName = "chess-begin-game-opens-the-page-and-asks-to-join-with-no-use";
        const string joinName = "chess-join-answer-draws-the-board-and-the-game-begins";
        const string moveName = "chess-a-click-pair-sends-the-move-and-the-opponent-answers";
        const string refusedName = "chess-a-refused-move-leaves-the-player-to-move-again";
        const string stalemateName = "chess-stalemate-offer-is-sent";
        const string resignName = "chess-resign-asks-then-quits-and-ends-the-game-mode";
        ReadOnlySpan<string> names = [beginName, joinName, moveName, refusedName, stalemateName, resignName];
        var page = shell.PanelControllers?.ControllersOf(GameMiniGamePage.Page).OfType<GameMiniGamePage>().FirstOrDefault();
        if (page is null || _host.StandIn is not { } server || _ui?.Manager is not { } manager || shell.PanelHost is not { } host)
        {
            foreach (var name in names)
            {
                Check(name, false, "the mini-game page has no controller, or the run has no stand-in server or UI");
            }

            return;
        }

        var session = _host.Session ?? throw new InvalidOperationException("the checks need the stand-in session");
        var placed = server.PlaceChessBoard(ChessBoardGuid, new Vector3(0f, 3f, 0f));
        var present = placed is not null && await WaitFor(() => session.State.Objects.Contains(ChessBoardGuid), 10.0);

        // 1. The use's entry: the shell's item use, which a double click on the board calls; CPlayerSystem::UsingItem's result 7 (11.6096 0x00563D10) is the BeginGame notice.
        // Retail's use of a board sends no Use (0x0036): the action log must hold no new Use of the board.
        var joinsBefore = server.ChessSends.Count(static s => s.Type == StandInServer.ChessJoinSend);
        var usesBefore = BoardUses(session.ActionLog);
        var useResult = manager.ItemUse is GameItemUse use ? use.UseObject(ChessBoardGuid).UseResult : -1;
        await Frames(2);
        var joins = await WaitFor(() => server.ChessSends.Count(static s => s.Type == StandInServer.ChessJoinSend) == joinsBefore + 1, 2.0);
        var usesAfter = BoardUses(session.ActionLog);
        Check(
            beginName,
            present && useResult == 7 && host.CurrentPanel == GameMiniGamePage.Page && page.Indicator?.State == GameMiniGamePage.IndicatorLit && joins && usesAfter == usesBefore
                && page.GameStep is MiniGameStep.Joining or MiniGameStep.Joined or MiniGameStep.YourTurn,
            string.Create(CultureInfo.InvariantCulture, $"present={present} use_result={useResult} panel={host.CurrentPanel} indicator={page.Indicator?.State} joins={joins} board_uses={usesBefore}->{usesAfter} step={page.GameStep}"));

        // 2. The stand-in answers White, and its placeholder second player starts the game.
        var begun = await WaitFor(() => page.GameStep == MiniGameStep.YourTurn, 2.0);
        var shownCells = page.Board.Cells.Count(static c => c.Visible);
        Check(joinName, begun && shownCells == 32 && page.Team == 0, $"begun={begun} step={page.GameStep} team={page.Team} shown_cells={shownCells}");

        // 3. e2-e4 by two clicks through the input router (the destination cell is hidden, so the press lands on the list box), then the opponent's move.
        ClickCell(manager, page, 52);
        await Frames(1);
        ClickCell(manager, page, 36);
        await Frames(1);
        var sent = await WaitFor(() => server.ChessSends.Any(static s => s.Type == StandInServer.ChessMoveSend && s.First == 12 && s.Second == 28), 2.0);
        var answered = await WaitFor(() => page.GameStep == MiniGameStep.YourTurn && session.State.MiniGame.LastOpponentMove is not null, 4.0);
        Check(
            moveName,
            sent && answered && page.Board.PictureOf(36) == page.Board.IconFor(ChessPieceType.Pawn, 0),
            string.Create(CultureInfo.InvariantCulture, $"sent={sent} answered={answered} step={page.GameStep} opponent={session.State.MiniGame.LastOpponentMove} last_line='{(page.Lines.Count > 0 ? page.Lines[^1] : string.Empty)}'"));

        // 4. The server refuses the next move (ACE's -1): the board comes back and the player moves again.
        server.RefuseNextChessMove(ChessMoveResult.Invalid);
        page.PressCell(51); // d2
        page.PressCell(35); // d4
        var refused = await WaitFor(() => session.State.MiniGame.LastMoveResult == ChessMoveResult.Invalid && page.GameStep == MiniGameStep.YourTurn, 4.0);
        var restored = page.Board.PictureOf(51) == page.Board.IconFor(ChessPieceType.Pawn, 0);
        page.PressCell(51);
        page.PressCell(43); // d3
        var again = page.GameStep == MiniGameStep.MoveSent;
        await WaitFor(() => page.GameStep == MiniGameStep.YourTurn, 4.0);
        Check(refusedName, refused && restored && again, $"refused={refused} restored={restored} sent_again={again} last_line='{(page.Lines.Count > 0 ? page.Lines[^1] : string.Empty)}'");

        // 5. The Stalemate button sends its offer.
        var offersBefore = server.ChessSends.Count(static s => s.Type == StandInServer.ChessStalemateSend && s.First == 1);
        var stalemateButton = host.ElementFor(GameMiniGamePage.Page)?.GetChildRecursive(GameMiniGamePage.StalemateId);
        var clicked = stalemateButton is not null && ClickVendorElement(manager, stalemateButton);
        var offered = await WaitFor(() => server.ChessSends.Count(static s => s.Type == StandInServer.ChessStalemateSend && s.First == 1) == offersBefore + 1, 2.0);
        Check(stalemateName, clicked && offered && page.StalemateOffered, $"clicked={clicked} offered={offered} flag={page.StalemateOffered}");

        // 6. The review frame of a game in progress. Placeholder content: the stand-in's second player (TODO(chess-standin-opponent)).
        if (_framesDirectory is not null)
        {
            await Frames(2);
            SaveExtraFrame(PanelFramesPlan.ChessGameFrame);
        }

        // 7. Resign asks first; Yes quits, the page hides and the indicator ghosts.
        var resignButton = host.ElementFor(GameMiniGamePage.Page)?.GetChildRecursive(GameMiniGamePage.ResignId);
        var asked = resignButton is not null && ClickVendorElement(manager, resignButton);
        await Frames(2);
        var question = page.ResignDialog;
        var yes = manager.Dialogs.Find(question)?.GetChildRecursive(UiConfirmationDialog.YesButton);
        var answeredYes = yes is not null && ClickVendorElement(manager, yes);
        var quit = await WaitFor(() => server.ChessSends.Any(static s => s.Type == StandInServer.ChessQuitSend), 2.0);
        await Frames(2);
        Check(
            resignName,
            asked && question != 0 && answeredYes && quit && host.ElementFor(GameMiniGamePage.Page)?.Visible != true && page.Indicator?.State == GameMiniGamePage.IndicatorGhosted && page.CurrentGame == 0,
            string.Create(CultureInfo.InvariantCulture, $"asked={asked} question={question} yes={answeredYes} quit={quit} page_visible={host.ElementFor(GameMiniGamePage.Page)?.Visible} indicator={page.Indicator?.State} game=0x{page.CurrentGame:X8}"));

        server.Remove(ChessBoardGuid);
        await Frames(2);
    }

    /// <summary>The completed Use actions of the chess board in the action log's ring.</summary>
    private static int BoardUses(ActionLog log)
    {
        var board = string.Create(CultureInfo.InvariantCulture, $"guid=0x{ChessBoardGuid:X8}");
        var count = 0;
        for (var i = 0; i < log.Count; i++)
        {
            if (log[i].Kind == ActionKind.Use && log[i].Summary.Contains(board, StringComparison.Ordinal))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>A left click on board cell <paramref name="cell"/> through the input router (a hidden cell's box is still where its square is drawn).</summary>
    private static void ClickCell(UiElementManager manager, GameMiniGamePage page, int cell)
    {
        var box = page.Board.Cells[cell].ScreenBox;
        manager.Input.MouseMove((box.X0 + box.X1) / 2, (box.Y0 + box.Y1) / 2);
        manager.Input.MouseButton(UiMouseButton.Left, down: true);
        manager.Input.MouseButton(UiMouseButton.Left, down: false);
    }
}
