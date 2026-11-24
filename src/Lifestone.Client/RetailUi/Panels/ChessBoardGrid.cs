using Lifestone.Client.Chess;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>What a press on the board did (<see cref="ChessBoardGrid.Press"/>).</summary>
public enum ChessPressKind
{
    /// <summary>Nothing (no cell, not the player's piece).</summary>
    None,

    /// <summary>A piece of the player's became the selection.</summary>
    Selected,

    /// <summary>The selected square was pressed again: no selection.</summary>
    Deselected,

    /// <summary>The client's rules refused the move: <see cref="ChessPress.Result"/> is the code.</summary>
    Refused,

    /// <summary>The move is accepted by the client's rules and is to be sent.</summary>
    Moved,
}

/// <summary>A press's outcome: its kind, the move's squares and the client's result.</summary>
/// <param name="Kind">What happened.</param>
/// <param name="From">The square moved from (a move or a refusal).</param>
/// <param name="To">The square moved to.</param>
/// <param name="Result">The client's move result (promotion and check bits included).</param>
public readonly record struct ChessPress(ChessPressKind Kind, ChessSquare From = default, ChessSquare To = default, int Result = 0);

/// <summary>
/// The chess board of the mini-game page (retail's <c>GameBoardGrid</c>, 11.6096 0x004A8F50 to 0x004AAB90; docs/retail-ui.md section 23.24): the 64 cells of the list box 0x10000174, made
/// from its template 0x10000178, each showing its square's piece picture or hidden, with the selection mark 0x10000179 on the selected square, over the client's own copy of the game (<see cref="ChessLogic"/>).
/// </summary>
/// <remarks>
/// <para><b>The view.</b> The board is drawn from the player's side: with team 0 (White) a square's cell is <c>x + 8 * (7 - y)</c>, otherwise (Black, and before a join) <c>(7 - x) + 8 * y</c>
/// (<c>GameBoardGrid::Draw</c>, 0x004A80C0). The twelve pictures are the list box's data-id array 0x10000021: white pawn, bishop, knight, rook, queen, king, then black's (<c>GetPieceDID</c>, 0x004A84C0).</para>
/// <para><b>Glitch fixes</b> (<c>--retail-chess-rules</c> restores retail): <see cref="Undo"/> restores the whole game and clears the selection, and <see cref="OpponentMove"/> applies a move the client's
/// rules refuse with <see cref="ChessLogic.ForceMove"/>, and mate is "in check with no legal move".</para>
/// </remarks>
public sealed class ChessBoardGrid
{
    /// <summary>The list box's array of the twelve piece pictures.</summary>
    public const uint PieceIconsProperty = 0x10000021;

    /// <summary>The cell template.</summary>
    public const uint CellTemplateId = 0x10000178;

    /// <summary>The selection mark inside a cell.</summary>
    public const uint SelectionId = 0x10000179;

    private readonly UiElementManager _manager;
    private readonly UiListBox _list;
    private readonly bool _retail;
    private readonly uint[] _icons = new uint[12];
    private readonly List<UiElement> _cells = new(64);
    private ChessLogic? _beforeMove;

    /// <summary>The board over <paramref name="list"/> (<c>GameBoardGrid</c>'s constructor, 0x004A8F50): the 64 cells added and the pictures read.</summary>
    public ChessBoardGrid(UiElementManager manager, UiListBox list)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(list);
        _manager = manager;
        _list = list;
        _retail = (manager.Services.RetailGlitches & UiRetailGlitches.ChessRules) != 0;
        Logic = new ChessLogic { RetailCheckmate = _retail };
        for (var i = 0; i < 64; i++)
        {
            if (list.AddItemFromTemplateListById(CellTemplateId) is not { } cell)
            {
                manager.LogOnce("chess:cells", LogSeverity.Error, $"GameBoardGrid: the board's cell template 0x{CellTemplateId:X8} is missing from the list box's template list; the board is drawn with {i} cells (TODO(chess-layout))");
                break;
            }

            _cells.Add(cell);
        }

        ReadIcons();
        Draw();
    }

    /// <summary>The client's copy of the game.</summary>
    public ChessLogic Logic { get; }

    /// <summary>The 64 cells, in the list's order.</summary>
    public IReadOnlyList<UiElement> Cells => _cells;

    /// <summary>The list box the cells are in.</summary>
    public UiListBox List => _list;

    /// <summary>The page's team: the side the board is drawn from (-1 before a join, drawn as Black's).</summary>
    public int Team { get; set; } = -1;

    /// <summary>The selected square, or null.</summary>
    public ChessSquare? Selection { get; private set; }

    /// <summary>How many times <see cref="Draw"/> ran.</summary>
    public int Draws { get; private set; }

    /// <summary>The picture of the piece with <paramref name="type"/> and <paramref name="side"/> (0 when the layout gave none).</summary>
    public uint IconFor(ChessPieceType type, int side)
    {
        var index = type switch
        {
            ChessPieceType.Pawn => 0,
            ChessPieceType.Bishop => 1,
            ChessPieceType.Knight => 2,
            ChessPieceType.Rook => 3,
            ChessPieceType.Queen => 4,
            ChessPieceType.King => 5,
            _ => -1,
        };
        return index < 0 ? 0 : _icons[(side * 6) + index];
    }

    /// <summary>The cell that shows <paramref name="square"/> from the player's side.</summary>
    public int CellOf(ChessSquare square) => Team == 0 ? square.X + (8 * (7 - square.Y)) : 7 - square.X + (8 * square.Y);

    /// <summary>The square cell <paramref name="cell"/> shows (the inverse of <see cref="CellOf"/>).</summary>
    public ChessSquare SquareOf(int cell)
    {
        var column = cell % 8;
        var row = cell / 8;
        return Team == 0 ? new ChessSquare(column, 7 - row) : new ChessSquare(7 - column, row);
    }

    /// <summary><c>GameBoardGrid::Reset</c> (0x004A9630): the 32 pieces of the start, drawn.</summary>
    public void Reset()
    {
        Logic.Reset();
        Selection = null;
        _beforeMove = null;
        Draw();
    }

    /// <summary>
    /// The board logic back to its start values (<c>GotoDefaultState</c>'s part, 0x004AA920): White to move, no check, no en-passant squares, no selection. The pieces stay. Retail draws nothing here, so a
    /// selection mark stays on screen until the next join's <see cref="Reset"/>; <paramref name="redraw"/> false keeps that (--retail-chess-page), true clears the mark at once.
    /// </summary>
    public void ResetLogic(bool redraw)
    {
        Logic.ResetTurn();
        Selection = null;
        _beforeMove = null;
        if (redraw)
        {
            Draw();
        }
    }

    /// <summary>
    /// A left press on cell <paramref name="cell"/> while it is the player's turn (<c>GameBoardGrid::HandleMousePresses</c>, 0x004AA9A0): without a selection, a piece of the player's team is selected;
    /// on the selected square, the selection clears; elsewhere the move is tried: refused, the selection clears; accepted, a promotion is made, the selection moves to the destination and the caller sends it.
    /// </summary>
    public ChessPress Press(int cell)
    {
        if (cell < 0 || cell >= 64)
        {
            return default;
        }

        var square = SquareOf(cell);
        if (Selection is not { } from)
        {
            if (Logic.PieceAt(square) is { } piece && piece.Side == Team)
            {
                Selection = square;
                Draw();
                return new ChessPress(ChessPressKind.Selected, square, square);
            }

            return default;
        }

        if (from == square)
        {
            Selection = null;
            Draw();
            return new ChessPress(ChessPressKind.Deselected, from, square);
        }

        _beforeMove = _retail ? null : Logic.Snapshot();
        Logic.PrepareNewMove();
        var result = Logic.Move(from, square);
        if (result <= 0)
        {
            Selection = null;
            Draw();
            return new ChessPress(ChessPressKind.Refused, from, square, result);
        }

        if ((result & ChessMoveResult.Promotion) != 0)
        {
            result = Logic.Promote(square, result);
        }

        Selection = square;
        Draw();
        return new ChessPress(ChessPressKind.Moved, from, square, result);
    }

    /// <summary><c>GameBoardGrid::CommitMoves</c> (0x004A8E10): the server accepted the move; the replaced pieces leave the game, no selection, drawn.</summary>
    public void Commit()
    {
        Logic.CommitMoves();
        _beforeMove = null;
        Selection = null;
        Draw();
    }

    /// <summary>
    /// The server refused the move (<c>GameBoardGrid::UndoMoves</c>, 0x004A8410). By default the whole game comes back as it was before the press and the selection clears; under
    /// <c>--retail-chess-rules</c> only the board array is copied back and the selection stays on the destination, as retail leaves them.
    /// </summary>
    public void Undo()
    {
        if (_beforeMove is { } before)
        {
            Logic.Restore(before);
            _beforeMove = null;
            Selection = null;
        }
        else
        {
            Logic.UndoMovesRetail();
        }

        Draw();
    }

    /// <summary>
    /// The opponent's move (<c>GameBoardGrid::OpponentMove</c>, 0x004AAB90): tried on the client's rules, committed, and, when accepted, promoted and drawn; returns the result (0 or below when refused and
    /// dropped). A move the rules refuse is applied by force by default (the server is the authority on its own move) and logged; under <c>--retail-chess-rules</c> it is dropped silently.
    /// </summary>
    public int OpponentMove(ChessSquare from, ChessSquare to)
    {
        Logic.PrepareNewMove();
        var result = Logic.Move(from, to);
        if (result <= 0)
        {
            _manager.Services.Log.Warn(
                UiElementManager.Category,
                $"TODO(chess-move-disagreement): the server's opponent move {from}-{to} is refused by the client's chess rules ({result}); the board no longer matches the server's" + (_retail ? " (dropped, as retail does: --retail-chess-rules)" : "; it is applied as the server made it"));
            if (!_retail)
            {
                result = Logic.ForceMove(from, to);
            }
        }

        Logic.CommitMoves();
        _beforeMove = null;
        Selection = null;
        if (result > 0)
        {
            if ((result & ChessMoveResult.Promotion) != 0)
            {
                result = Logic.Promote(to, result);
            }
        }

        Draw();
        return result;
    }

    /// <summary><c>GameBoardGrid::Draw</c> (0x004A80C0): each square's cell shows its piece's picture (alpha-blended) or is hidden; the mark shows on the selected square only.</summary>
    public void Draw()
    {
        Draws++;
        for (var x = 0; x < ChessLogic.Size; x++)
        {
            for (var y = 0; y < ChessLogic.Size; y++)
            {
                var square = new ChessSquare(x, y);
                var index = CellOf(square);
                if (index >= _cells.Count)
                {
                    continue;
                }

                var cell = _cells[index];
                if (Logic.PieceAt(square) is { } piece)
                {
                    if (IconFor(piece.Type, piece.Side) is var icon and not 0)
                    {
                        cell.SetImageByDid(icon, UiDrawMode.AlphaBlend);
                    }

                    cell.SetVisible(true);
                }
                else
                {
                    cell.SetVisible(false);
                }

                cell.GetChildRecursive(SelectionId)?.SetVisible(Selection == square);
            }
        }
    }

    /// <summary>The index of <paramref name="cell"/> among the 64 (<c>UIElement_ListBox::WhatNum</c>), or -1.</summary>
    public int IndexOfCell(UiElement cell) => _cells.IndexOf(cell);

    /// <summary>The picture shown in cell <paramref name="cell"/> now (0 for none; tests and checks).</summary>
    public uint PictureOf(int cell) => cell >= 0 && cell < _cells.Count && _cells[cell].Visible && Logic.PieceAt(SquareOf(cell)) is { } piece ? IconFor(piece.Type, piece.Side) : 0;

    private void ReadIcons()
    {
        if (_list.InqProperty(PieceIconsProperty, out var property) && property is UiArrayProperty { Items.Count: >= 12 } array)
        {
            for (var i = 0; i < _icons.Length; i++)
            {
                _icons[i] = array.Items[i] is UiDataIdProperty did ? did.Value : 0;
            }

            if (Array.IndexOf(_icons, 0u) < 0)
            {
                return;
            }
        }

        _manager.LogOnce("chess:icons", LogSeverity.Error, $"GameBoardGrid: the board's piece pictures (the list box's array 0x{PieceIconsProperty:X8}) are missing or short; the pieces draw without pictures (TODO(chess-piece-icons))");
    }
}
