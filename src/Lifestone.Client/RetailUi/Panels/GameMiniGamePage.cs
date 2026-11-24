using Lifestone.Client.Chess;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Dialogs;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.RetailUi.Indicators;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>Where the mini-game page is in a game (retail's <c>gmMiniGameUI::m_state</c>).</summary>
public enum MiniGameStep
{
    /// <summary>0: no game.</summary>
    Idle = 0,

    /// <summary>1: the join is sent.</summary>
    Joining = 1,

    /// <summary>2: joined, waiting for the game to start.</summary>
    Joined = 2,

    /// <summary>3: the player's turn.</summary>
    YourTurn = 3,

    /// <summary>4: the player's move is sent.</summary>
    MoveSent = 4,

    /// <summary>5: the opponent's turn.</summary>
    OpponentTurn = 5,
}

/// <summary>
/// The mini-game page (panel 9, "Game Center"; <c>gmMiniGameUI</c>, class 0x1000001E, element 0x10000188; 11.6096 0x004A7F40 to 0x004AB050; docs/retail-ui.md section 23.24): a game of chess at
/// a board the player used, with the Resign and Stalemate buttons, the board (<see cref="ChessBoardGrid"/>), its lines in the chat and the mini-game indicator (class 0x10000004, element 0x100000F3).
/// </summary>
/// <remarks>
/// <para><b>The game.</b> <see cref="BeginGame"/> is retail's BeginGame notice (<c>CPlayerSystem::UsingItem</c>, 11.6096 0x00563D10, sends it for a stuck game board): the page shows, the indicator lights
/// and the join is sent. The server's six chess events drive the steps of <see cref="MiniGameStep"/>; each event is read only for the current game, and most only in one step. The game's end puts the
/// page back in its default state; the game mode ends (the page hides, the indicator ghosts) on a GameOver with winner -2 or a resignation.</para>
/// <para><b>The use of a board.</b> The shell's item use (<see cref="GameItemUse.BeginGame"/>, set by <c>GamePanels.S24.cs</c>) calls <see cref="BeginGame"/> for <c>UsingItem</c>'s result 7 and sends no Use.</para>
/// <para><b>Glitch fixes</b> (<c>--retail-chess-page</c> restores retail): a refused join ghosts the indicator, and a resign question closed without an answer is forgotten.</para>
/// </remarks>
public sealed class GameMiniGamePage : IGamePanel, IUiElementListener, IDisposable, IUiTickTarget
{
    /// <summary>The page's panel id.</summary>
    public const uint Page = 9;

    /// <summary>gmMiniGameUI's class.</summary>
    public const uint ClassId = 0x1000001E;

    /// <summary>The mini-game indicator's class (<c>gmUIElement_MiniGameIndicator</c>).</summary>
    public const uint IndicatorClassId = 0x10000004;

    /// <summary>The page's element.</summary>
    public const uint PageElementId = 0x10000188;

    /// <summary>The Resign button.</summary>
    public const uint ResignId = 0x10000175;

    /// <summary>The Pass button (hidden by <c>PostInit</c>).</summary>
    public const uint PassId = 0x10000176;

    /// <summary>The Stalemate button.</summary>
    public const uint StalemateId = 0x10000177;

    /// <summary>The board's list box.</summary>
    public const uint BoardId = 0x10000174;

    /// <summary>The page's close button.</summary>
    public const uint CloseId = 0x1000016B;

    /// <summary>The mini-game indicator in the indicators window.</summary>
    public const uint IndicatorId = 0x100000F3;

    /// <summary>The indicator's lit state (<c>RecvNotice_BeginGame</c>, 11.6096 0x004E70E0).</summary>
    public const uint IndicatorLit = 1;

    /// <summary>The indicator's ghosted state (<c>RecvNotice_EndGame</c>, 0x004E7100, and the layout's default).</summary>
    public const uint IndicatorGhosted = 13;

    private readonly UiLoginContext _context;
    private readonly GamePanelHost _host;
    private readonly UiElement _page;
    private readonly UiElement? _resign;
    private readonly UiElement? _stalemate;
    private readonly List<IDisposable> _subscriptions = new(6);
    private readonly bool _retailPage;
    private readonly ChessEndWatch _endWatch = new();
    private bool _mateSent;
    private bool _ticking;
    private bool _disposed;

    private GameMiniGamePage(UiLoginContext context, GamePanelHost host, UiElement page, UiListBox board, UiStateIndicator? indicator)
    {
        _context = context;
        _host = host;
        _page = page;
        Indicator = indicator;
        var manager = context.Manager;
        _retailPage = (manager.Services.RetailGlitches & UiRetailGlitches.ChessPage) != 0;

        // PostInit (0x004A94A0): Resign shown, Pass hidden, Stalemate shown, the board made, the nine notices registered.
        _resign = page.GetChildRecursive(ResignId);
        page.GetChildRecursive(PassId)?.SetVisible(false);
        _stalemate = page.GetChildRecursive(StalemateId);
        _resign?.SetVisible(true);
        _stalemate?.SetVisible(true);
        Board = new ChessBoardGrid(manager, board);
        var events = context.Session.Events;
        _subscriptions.Add(events.Subscribe<ChessJoinAnswered>(OnJoinAnswered));
        _subscriptions.Add(events.Subscribe<ChessGameStarted>(OnStarted));
        _subscriptions.Add(events.Subscribe<ChessMoveAnswered>(OnMoveAnswered));
        _subscriptions.Add(events.Subscribe<ChessOpponentMoved>(OnOpponentMoved));
        _subscriptions.Add(events.Subscribe<ChessOpponentStalemate>(OnOpponentStalemate));
        _subscriptions.Add(events.Subscribe<ChessGameOver>(OnGameOver));
        page.RegisterForElementMessages(this);
    }

    /// <summary>Makes the page's controller (the factory <c>GamePanels.S24.cs</c> queues); null, with the reason logged, when the page or its board is missing from the layout.</summary>
    public static GameMiniGamePage? Create(GamePanels panels)
    {
        ArgumentNullException.ThrowIfNull(panels);
        var manager = panels.Context.Manager;
        if (panels.Host.ElementFor(Page) is not { } page)
        {
            manager.Services.Log.Error(UiElementManager.Category, $"gmMiniGameUI: the mini-game page (panel {Page}) is missing from the layout; it is not built (TODO(g4-panel-page))");
            return null;
        }

        if (page.GetChildRecursive(BoardId) is not UiListBox board)
        {
            manager.Services.Log.Error(UiElementManager.Category, $"gmMiniGameUI: the mini-game page lacks its board list box 0x{BoardId:X8}; it is not built (TODO(chess-layout))");
            return null;
        }

        var indicator = panels.Screen.Indicators?.GetChildRecursive(IndicatorId) as UiStateIndicator;
        if (indicator is null)
        {
            manager.LogOnce("chess:indicator", LogSeverity.Error, $"gmUIElement_MiniGameIndicator: the mini-game indicator 0x{IndicatorId:X8} is missing from the indicators window or is not an indicator; it is not lit (TODO(chess-indicator))");
        }

        return new GameMiniGamePage(panels.Context, panels.Host, page, board, indicator);
    }

    /// <inheritdoc/>
    public uint PanelId => Page;

    /// <summary>The board.</summary>
    public ChessBoardGrid Board { get; }

    /// <summary>The mini-game indicator, or null when the layout lacks it.</summary>
    public UiStateIndicator? Indicator { get; }

    /// <summary>The board of the current game (0 for none; <c>m_idCurrentGame</c>).</summary>
    public uint CurrentGame { get; private set; }

    /// <summary>Where the page is in the game.</summary>
    public MiniGameStep GameStep { get; private set; }

    /// <summary>The player's team (-1 before a join).</summary>
    public int Team { get; private set; } = -1;

    /// <summary>True while the player offers a stalemate (<c>m_fStalemate</c>).</summary>
    public bool StalemateOffered { get; private set; }

    /// <summary>The open resign question's dialog id (0 when none).</summary>
    public uint ResignDialog { get; private set; }

    /// <summary>The last join, move, quit or stalemate the page sent (checks read their outcome).</summary>
    public ActionHandle? LastAction { get; private set; }

    /// <summary>The chat and spew lines the page wrote, in order (checks and tests read them).</summary>
    public IReadOnlyList<string> Lines => _lines;

    private readonly List<string> _lines = new(16);

    /// <inheritdoc/>
    public void OnShown()
    {
    }

    /// <inheritdoc/>
    public void OnHidden()
    {
    }

    /// <summary>
    /// <c>gmMiniGameUI::RecvNotice_BeginGame</c> (11.6096 0x004AAC10) and the indicator's (0x004E70E0): the page shows, the indicator lights, and <see cref="TryToJoinGame"/>. The item-use rule's hook calls it
    /// for a board the player used. True.
    /// </summary>
    public bool BeginGame(uint board)
    {
        _host.SetPanelVisibility(Page, true);
        Indicator?.SetState(IndicatorLit);
        StopWatch();
        TryToJoinGame(board);
        return true;
    }

    /// <summary>
    /// <c>gmMiniGameUI::TryToJoinGame</c> (0x004AA4A0): the same board as the current game, or another one, answer with a spew line; else the game becomes current, the join is sent, Resign takes state 1
    /// and the chat says the join is under way.
    /// </summary>
    public void TryToJoinGame(uint board)
    {
        if (CurrentGame != 0)
        {
            Spew(CurrentGame == board ? MiniGameText.AlreadyPlayingThis : MiniGameText.AlreadyPlayingAnother);
            return;
        }

        CurrentGame = board;
        GameStep = MiniGameStep.Joining;
        LastAction = _context.Session.Actions.ChessJoin(board, ActionSource.Ui);
        _resign?.SetState(1);
        Info(MiniGameText.Joining);
    }

    /// <inheritdoc/>
    public UiListenResult ListenToElementMessage(in UiElementMessage message)
    {
        if (message.MessageId == UiMessageIds.ButtonClick)
        {
            switch (message.ElementId)
            {
                case ResignId:
                    Resign();
                    return UiListenResult.Handled;
                case PassId:
                    Pass();
                    return UiListenResult.Handled;
                case StalemateId:
                    ToggleStalemate();
                    return UiListenResult.Handled;
            }
        }
        else if (message.MessageId == UiMessageIds.MouseDown && message.Param1 == UiMouseActions.Left && IsOnBoard(message.Element))
        {
            // GameBoardGrid::HandleMousePresses (0x004AA9A0) hears the list box's mouse down; Lifestone's hit test may name a cell or its mark, so the list box is asked for the row under the mouse.
            if (Board.List.GetItemUnderMouse() is { } row)
            {
                PressCell(Board.IndexOfCell(row));
            }

            return UiListenResult.Handled;
        }

        return UiListenResult.Default;
    }

    /// <summary>A left press on board cell <paramref name="cell"/> (the board's mouse handler; tests call it): only on the player's turn.</summary>
    public void PressCell(int cell)
    {
        if (GameStep != MiniGameStep.YourTurn)
        {
            return;
        }

        var press = Board.Press(cell);
        switch (press.Kind)
        {
            case ChessPressKind.Refused:
                Info(MiniGameText.MoveResult(press.Result));
                break;
            case ChessPressKind.Moved:
                DoMove(press.From, press.To);
                Info(MiniGameText.MoveResult(press.Result));
                _mateSent = (press.Result & ChessMoveResult.Checkmate) != 0;
                break;
        }
    }

    /// <summary>The Resign button (<c>ListenToElementMessage</c>, 0x004AADB0): when no resign question is open, one is asked (a confirmation, queue 1: shown at once).</summary>
    public void Resign()
    {
        if (ResignDialog != 0)
        {
            return;
        }

        var data = UiDialogData.Of(UiDialogType.Confirmation, UiStringRef.FromLiteral(MiniGameText.ResignQuestion)).WithQueue(1);
        ResignDialog = _context.Manager.Dialogs.MakeCallbackDialog(data, OnResignAnswered);
    }

    /// <summary>
    /// <c>gmMiniGameUI::RecvNotice_TryToQuitGame</c> (0x004AB050): the question is forgotten; on Yes the quit is sent (even with no game, as retail sends it), and a current game ends: the default state and
    /// the end of the game mode.
    /// </summary>
    public void TryToQuitGame(bool yes)
    {
        ResignDialog = 0;
        if (!yes)
        {
            return;
        }

        LastAction = _context.Session.Actions.ChessQuit(ActionSource.Ui);
        if (CurrentGame != 0)
        {
            GotoDefaultState(MiniGameText.JoinHint);
            EndGame();
            StopWatch();
        }
    }

    /// <summary>The Pass button (hidden by the layout's PostInit): with a game the pass is sent, else a spew line.</summary>
    public void Pass()
    {
        if (CurrentGame == 0)
        {
            Spew(MiniGameText.NotPlaying);
            return;
        }

        LastAction = _context.Session.Actions.ChessMovePass(ActionSource.Ui);
    }

    /// <summary>The Stalemate button: with a game the offer flips and is sent, else a spew line.</summary>
    public void ToggleStalemate()
    {
        if (CurrentGame == 0)
        {
            Spew(MiniGameText.NotPlaying);
            return;
        }

        StalemateOffered = !StalemateOffered;
        LastAction = _context.Session.Actions.ChessStalemate(StalemateOffered, ActionSource.Ui);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (var subscription in _subscriptions)
        {
            subscription.Dispose();
        }

        _subscriptions.Clear();
        _page.UnregisterForElementMessages(this);
        StopWatch();
    }

    /// <summary><c>gmMiniGameUI::DoMove</c> (0x004A8090): the move is sent and the page waits for its answer.</summary>
    private void DoMove(ChessSquare from, ChessSquare to)
    {
        LastAction = _context.Session.Actions.ChessMove(from.X, from.Y, to.X, to.Y, ActionSource.Ui);
        GameStep = MiniGameStep.MoveSent;
    }

    /// <summary><c>RecvNotice_JoinGameResponse</c> (0x004AA3E0), while joining: refused, the game is forgotten; joined, the board is set up from the player's side.</summary>
    private void OnJoinAnswered(in ChessJoinAnswered e)
    {
        if (e.Board != CurrentGame || GameStep != MiniGameStep.Joining)
        {
            return;
        }

        if (e.Team == -1)
        {
            Info(MiniGameText.CouldNotJoin);
            GameStep = MiniGameStep.Idle;
            CurrentGame = 0;
            if (!_retailPage)
            {
                // Retail leaves the indicator lit here (no EndGame); the default ghosts it, since no game is on (--retail-chess-page).
                Indicator?.SetState(IndicatorGhosted);
            }

            return;
        }

        Info(MiniGameText.Joined);
        GameStep = MiniGameStep.Joined;
        Team = e.Team;
        Board.Team = e.Team;
        Board.Reset();
        StalemateOffered = false;
    }

    /// <summary><c>RecvNotice_StartGame</c> (0x004AA450), while joined: the player's turn or the opponent's.</summary>
    private void OnStarted(in ChessGameStarted e)
    {
        if (e.Board != CurrentGame || GameStep != MiniGameStep.Joined)
        {
            return;
        }

        if (e.FirstTeam == Team)
        {
            GameStep = MiniGameStep.YourTurn;
            Info(MiniGameText.BegunYourTurn);
        }
        else
        {
            GameStep = MiniGameStep.OpponentTurn;
            Info(MiniGameText.BegunWaiting);
        }
    }

    /// <summary><c>RecvNotice_MoveResponse</c> (0x004AAC40), while a move is sent: refused, the board is undone and the player moves again; accepted, it stands and the opponent moves.</summary>
    private void OnMoveAnswered(in ChessMoveAnswered e)
    {
        if (e.Board != CurrentGame || GameStep != MiniGameStep.MoveSent)
        {
            return;
        }

        var mated = _mateSent || (e.Result & ChessMoveResult.Checkmate) != 0;
        _mateSent = false;
        if (e.Result <= 0)
        {
            Board.Undo();
            GameStep = MiniGameStep.YourTurn;
            Info(MiniGameText.MoveResult(e.Result));
        }
        else
        {
            Board.Commit();
            GameStep = MiniGameStep.OpponentTurn;
            Info(MiniGameText.WaitingForOpponent);
            if (mated)
            {
                NoteCheckmate();
            }
        }
    }

    /// <summary><c>RecvNotice_OpponentTurn</c> (0x004AACA0), on the opponent's turn: the board takes the move and it is the player's turn (the team is not read).</summary>
    private void OnOpponentMoved(in ChessOpponentMoved e)
    {
        if (e.Board != CurrentGame || GameStep != MiniGameStep.OpponentTurn)
        {
            return;
        }

        if (e.Move.Kind != ChessMoveKind.FromTo)
        {
            _context.Manager.LogOnce("chess:move-kind", LogSeverity.Warning, $"gmMiniGameUI: an opponent move of kind {e.Move.Kind} is applied by its from and to squares, as retail's GameBoardGrid::OpponentMove reads them; ACE sends only from-to moves (TODO(chess-move-kind))");
        }

        var result = Board.OpponentMove(new ChessSquare(e.Move.X0, e.Move.Y0), new ChessSquare(e.Move.X1, e.Move.Y1));
        if (result > 0)
        {
            Info(MiniGameText.OpponentMoveResult(result));
            if ((result & ChessMoveResult.Checkmate) != 0)
            {
                NoteCheckmate();
            }
        }

        GameStep = MiniGameStep.YourTurn;
    }

    /// <summary><c>RecvNotice_OpponentOffersStalemate</c> (0x004AA000): the offer or its withdrawal, in any step.</summary>
    private void OnOpponentStalemate(in ChessOpponentStalemate e)
    {
        if (e.Board != CurrentGame)
        {
            return;
        }

        Info(e.On ? MiniGameText.OpponentOffersStalemate : MiniGameText.OpponentWithdrawsStalemate);
    }

    /// <summary>
    /// <c>RecvNotice_GameOver</c> (0x004AACD0): winner -2 first ends the game mode; any other winner says the outcome; then the default state with the join hint, which every winner writes. The current
    /// game is 0 afterwards, so a later GameOver for board 0 (the legacy server's end of the game mode) matches.
    /// </summary>
    private void OnGameOver(in ChessGameOver e)
    {
        if (e.Board != CurrentGame)
        {
            return;
        }

        if (e.Winner == -2)
        {
            EndGame();
            StopWatch();
        }
        else
        {
            _endWatch.Result(_context.Manager.Now);
            StartWatch();
        }

        GotoDefaultState(MiniGameText.GameOver(e.Winner, Team));
    }

    /// <summary><c>gmMiniGameUI::GotoDefaultState</c> (0x004AA920): no game, idle, no team, no offer, the line (when there is one), Stalemate to state 1 and the board logic at its start values.</summary>
    private void GotoDefaultState(string? text)
    {
        CurrentGame = 0;
        GameStep = MiniGameStep.Idle;
        Team = -1;
        StalemateOffered = false;
        if (text is not null)
        {
            Info(text);
        }

        _stalemate?.SetState(1);
        Board.ResetLogic(redraw: !_retailPage);
    }

    /// <summary>The EndGame notice: the page hides (<c>gmMiniGameUI::RecvNotice_EndGame</c>, 0x004A8070) and the indicator ghosts (0x004E7100).</summary>
    private void EndGame()
    {
        _host.SetPanelVisibility(Page, false);
        Indicator?.SetState(IndicatorGhosted);
    }

    /// <summary><c>MiniGameQuitDialogCallback</c> (0x004A9EF0): the answer goes to <see cref="TryToQuitGame"/>; a close with no answer is forgotten by default (retail keeps the question's id: --retail-chess-page).</summary>
    private void OnResignAnswered(UiDialogData answer)
    {
        if (answer.ConfirmationResponse is { } yes)
        {
            TryToQuitGame(yes);
        }
        else if (!_retailPage)
        {
            ResignDialog = 0;
        }
    }

    /// <inheritdoc/>
    void IUiTickTarget.Tick(double now)
    {
        switch (_endWatch.Step(now))
        {
            case ChessEndOverdue.GameOver:
                _context.Manager.LogOnce(
                    "chess:no-gameover",
                    LogSeverity.Warning,
                    $"TODO(chess-checkmate-no-gameover): a move mated and no GameOver came within {ChessEndWatch.MateGameOverWaitSeconds} s; ACE's ChessMatch.FinishTurn never ends a game on a mate and the server mod's ChessEndGuard, which does, is not running (not installed, or LIFESTONE_ACE_CHESS_END=ace), so both players wait until one resigns");
                break;
            case ChessEndOverdue.EndOfGameMode:
                _context.Manager.LogOnce(
                    "chess:no-end-of-game-mode",
                    LogSeverity.Warning,
                    $"TODO(chess-exit-game-mode): a chess game ended with a result and no GameOver with winner -2 came within {ChessEndWatch.EndOfGameModeWaitSeconds} s; retail's page leaves the game mode only on that -2, which ACE's ChessMatch.Finish never sends and the server mod's ChessEndGuard does (not installed, or LIFESTONE_ACE_CHESS_END=ace), so the mini-game indicator stays lit");
                break;
        }

        if (!_endWatch.Waiting)
        {
            StopWatch();
        }
    }

    // ACE's ChessMatch.FinishTurn ends no game on a mate; the server mod's ChessEndGuard does (docs/retail-ui.md section 23.24). The page waits for its GameOver, bounded by ChessEndWatch.
    private void NoteCheckmate()
    {
        _context.Manager.Services.Log.Info(UiElementManager.Category, "gmMiniGameUI: a move mated; the page waits for the GameOver the server mod sends");
        _endWatch.Mated(_context.Manager.Now);
        StartWatch();
    }

    private void StartWatch()
    {
        if (!_ticking && !_disposed)
        {
            _ticking = true;
            _context.Manager.RegisterTick(this);
        }
    }

    private void StopWatch()
    {
        _endWatch.Clear();
        _mateSent = false;
        if (_ticking)
        {
            _ticking = false;
            _context.Manager.UnregisterTick(this);
        }
    }

    private bool IsOnBoard(UiElement element)
    {
        for (var e = element; e is not null; e = e.Parent)
        {
            if (ReferenceEquals(e, Board.List))
            {
                return true;
            }

            if (ReferenceEquals(e, _page))
            {
                return false;
            }
        }

        return false;
    }

    /// <summary><c>gmMiniGameUI::SetInfoText</c> (0x004AA040): a chat line (<c>AddTextToScroll</c>, type 0).</summary>
    private void Info(string text)
    {
        _lines.Add(text);
        _context.Notices?.DisplayStringInfo(0, UiStringRef.FromLiteral(text));
    }

    /// <summary>A spew-box line (<c>ECM_UI::SendNotice_DisplayStringInfo</c> type 0x1A).</summary>
    private void Spew(string text)
    {
        _lines.Add(text);
        _context.Notices?.DisplayStringInfo(UiNoticeRouter.SpewBoxTextType, UiStringRef.FromLiteral(text));
    }
}
