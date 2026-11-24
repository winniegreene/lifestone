namespace Lifestone.Client.Chess;

/// <summary>A square of the board: x is the file (0 to 7, a to h), y the rank (0 to 7); White starts on ranks 0 and 1. Retail's <c>TCoord</c>.</summary>
/// <param name="X">The file.</param>
/// <param name="Y">The rank.</param>
public readonly record struct ChessSquare(int X, int Y)
{
    /// <summary>Where a captured piece goes (retail's <c>HEAVEN</c>, (-10, -20)).</summary>
    public static ChessSquare Heaven { get; } = new(-10, -20);

    /// <summary>No square ((-1, -1): the en-passant squares before any double step).</summary>
    public static ChessSquare None { get; } = new(-1, -1);

    /// <summary>True when the square is on the board (<c>TCoord::IsValid</c>, 11.6096 0x004A7EC0).</summary>
    public bool IsOnBoard => X >= 0 && Y >= 0 && X < ChessLogic.Size && Y < ChessLogic.Size;

    /// <inheritdoc/>
    public override string ToString() => IsOnBoard ? $"{(char)('a' + X)}{Y + 1}" : $"({X},{Y})";
}

/// <summary>A piece's kind, as retail's piece classes number it (<c>GameBoardGrid::CreatePiece</c>, 11.6096 0x004A9180) and ACE's <c>ChessPieceType</c>.</summary>
public enum ChessPieceType
{
    /// <summary>No piece.</summary>
    None = 0,

    /// <summary>A pawn.</summary>
    Pawn = 1,

    /// <summary>A rook.</summary>
    Rook = 2,

    /// <summary>A knight.</summary>
    Knight = 3,

    /// <summary>A bishop.</summary>
    Bishop = 4,

    /// <summary>A queen.</summary>
    Queen = 5,

    /// <summary>A king.</summary>
    King = 6,
}

/// <summary>One piece (retail's <c>TChessPiece</c>): its kind, side, whether it has moved, the square it stands on now and the last square a committed move left it on.</summary>
public sealed class ChessPiece
{
    internal ChessPiece(ChessPieceType type, int side, ChessSquare at)
    {
        Type = type;
        Side = side;
        Square = at;
        LastGoodSquare = at;
    }

    /// <summary>The piece's kind.</summary>
    public ChessPieceType Type { get; }

    /// <summary>0 White, 1 Black.</summary>
    public int Side { get; }

    /// <summary>True once a committed move moved it (a pawn's double step and castling need it false).</summary>
    public bool Moved { get; internal set; }

    /// <summary>Where it stands now (a trial position while a move is being tested).</summary>
    public ChessSquare Square { get; internal set; }

    /// <summary>Where the last committed move left it (the trials go back to it).</summary>
    public ChessSquare LastGoodSquare { get; internal set; }

    internal ChessPiece Copy() => new(Type, Side, Square) { Moved = Moved, LastGoodSquare = LastGoodSquare };

    /// <summary>Whether a piece of this kind may move by (<paramref name="dx"/>, <paramref name="dy"/>), dy counted forward for its side (each piece class's <c>bCanGoTo</c>, 11.6096 0x004A8720 to 0x004A89D0).</summary>
    internal bool CanGoTo(int dx, int dy) => Type switch
    {
        ChessPieceType.Pawn => dx == 0 && (dy == 1 || (dy == 2 && !Moved)),
        ChessPieceType.Rook => (dx != 0) ^ (dy != 0),
        ChessPieceType.Knight => (Math.Abs(dx) == 1 && Math.Abs(dy) == 2) || (Math.Abs(dx) == 2 && Math.Abs(dy) == 1),
        ChessPieceType.Bishop => Math.Abs(dx) == Math.Abs(dy),
        ChessPieceType.Queen => dx == 0 || dy == 0 || Math.Abs(dx) == Math.Abs(dy),
        ChessPieceType.King => Math.Abs(dx) < 2 && Math.Abs(dy) < 2,
        _ => false,
    };

    /// <summary>Whether it may capture by (dx, dy): a pawn one file aside and one forward (<c>TPawnPiece::bCanAttack</c> 0x004A8750); every other piece as it moves (<c>TChessPiece::bCanAttack</c> 0x004A81C0).</summary>
    internal bool CanAttack(int dx, int dy) => Type == ChessPieceType.Pawn ? Math.Abs(dx) == 1 && dy == 1 : CanGoTo(dx, dy);
}

/// <summary>The move results, as retail's <c>CChessLogic</c> and ACE's <c>ChessMoveResult</c> share them: above 0 accepted (with bits), 0 or below refused.</summary>
public static class ChessMoveResult
{
    /// <summary>A move to an empty square.</summary>
    public const int ToEmpty = 1;

    /// <summary>A capture.</summary>
    public const int ToOccupied = 2;

    /// <summary>An en-passant capture.</summary>
    public const int EnPassant = 3;

    /// <summary>The low bits that say what kind of move it was.</summary>
    public const int KindMask = 0x3FF;

    /// <summary>The move puts the other side in check.</summary>
    public const int Check = 0x400;

    /// <summary>The move mates the other side.</summary>
    public const int Checkmate = 0x800;

    /// <summary>A pawn reached the last rank.</summary>
    public const int Promotion = 0x1000;

    /// <summary>ACE: any move outside its legal list.</summary>
    public const int Invalid = -1;

    /// <summary>ACE: the player is not in a game.</summary>
    public const int NotPlaying = -2;

    /// <summary>ACE: not the player's turn.</summary>
    public const int NotYourTurn = -3;

    /// <summary>The piece cannot move in that direction.</summary>
    public const int BadDirection = -100;

    /// <summary>The piece cannot move that far (a text only: neither retail's logic nor ACE's returns it).</summary>
    public const int BadDistance = -101;

    /// <summary>No piece on the square moved from.</summary>
    public const int NoPiece = -102;

    /// <summary>The piece is not the side's to move.</summary>
    public const int NotYours = -103;

    /// <summary>A square off the board.</summary>
    public const int OffBoard = -104;

    /// <summary>The target holds a piece of the mover's own side.</summary>
    public const int OwnPiece = -105;

    /// <summary>The move would leave the mover's king in check.</summary>
    public const int SelfCheck = -106;

    /// <summary>A piece stands in the way.</summary>
    public const int Blocked = -107;

    /// <summary>Castling while in check.</summary>
    public const int CastleOutOfCheck = -108;

    /// <summary>Castling through an attacked square.</summary>
    public const int CastleThroughCheck = -109;

    /// <summary>Castling after the king or the rook moved.</summary>
    public const int CastleAfterMoving = -110;

    /// <summary>A side without its king first in its list.</summary>
    public const int BadBoard = -111;
}

/// <summary>
/// The client's own copy of a chess game: retail's <c>CChessLogic&lt;CBasePiece&gt;</c> (11.6096 0x004A85D0 to 0x004AA1C0) re-expressed, engine-agnostic. It answers whether a move is
/// legal, applies it and says what it did (the <see cref="ChessMoveResult"/> codes and bits). docs/retail-ui.md section 23.24, says what each rule is.
/// </summary>
/// <remarks>
/// <para><b>Glitch fixes</b> (both behind <c>--retail-chess-rules</c>): <see cref="RetailCheckmate"/> false (the default) makes mate "in check with no legal move", where retail's
/// <c>IsPlayerInCheckMate</c> (0x004A9BA0) never tries capturing a checking pawn en passant; <see cref="Snapshot"/> and <see cref="Restore"/> undo a refused move whole, where retail's
/// <c>GameBoardGrid::UndoMoves</c> (0x004A8410) copies back only the board (<see cref="UndoMovesRetail"/>).</para>
/// </remarks>
public sealed class ChessLogic
{
    /// <summary>The board's width and height.</summary>
    public const int Size = 8;

    private static readonly (int Dx, int Dy)[] Steps = [(0, 1), (1, 1), (1, 0), (1, -1), (0, -1), (-1, -1), (-1, 0), (-1, 1)];

    private static readonly ChessPieceType[] BackRank =
        [ChessPieceType.Rook, ChessPieceType.Knight, ChessPieceType.Bishop, ChessPieceType.Queen, ChessPieceType.King, ChessPieceType.Bishop, ChessPieceType.Knight, ChessPieceType.Rook];

    private readonly ChessPiece?[] _board = new ChessPiece?[Size * Size];
    private readonly ChessPiece?[] _previous = new ChessPiece?[Size * Size];
    private readonly List<ChessPiece>[] _sides = [new List<ChessPiece>(16), new List<ChessPiece>(16)];

    /// <summary>True for retail's checkmate search (<c>--retail-chess-rules</c>); false (the default): in check with no legal move.</summary>
    public bool RetailCheckmate { get; set; }

    /// <summary>The side to move: 0 White, 1 Black (retail's <c>m_CurPlayer</c>).</summary>
    public int SideToMove { get; private set; }

    /// <summary>True when the last move put the side now to move in check (retail's <c>m_bLastMoveWasCheck</c>, which castling reads).</summary>
    public bool LastMoveWasCheck { get; private set; }

    /// <summary>The square a pawn's double step passed over, where an en-passant capture lands; <see cref="ChessSquare.Heaven"/> or <see cref="ChessSquare.None"/> when none.</summary>
    public ChessSquare EnPassantAttackSite { get; private set; } = ChessSquare.None;

    /// <summary>The pawn that made the last double step (its square), the one an en-passant capture takes.</summary>
    public ChessSquare EnPassantVictim { get; private set; } = ChessSquare.None;

    /// <summary>The pieces of <paramref name="side"/> still in its list, the king first.</summary>
    public IReadOnlyList<ChessPiece> PiecesOf(int side) => _sides[side];

    /// <summary>The piece on (<paramref name="x"/>, <paramref name="y"/>), or null (and null for a square off the board).</summary>
    public ChessPiece? PieceAt(int x, int y) => x >= 0 && y >= 0 && x < Size && y < Size ? _board[Index(x, y)] : null;

    /// <summary>The piece on <paramref name="square"/>, or null.</summary>
    public ChessPiece? PieceAt(ChessSquare square) => PieceAt(square.X, square.Y);

    /// <summary>
    /// The start of a game (<c>GameBoardGrid::Reset</c>, 0x004A9630): the 32 pieces, rook, knight, bishop, queen, king, bishop, knight, rook on files 0 to 7, the pawns on ranks 1 and 6. Retail's
    /// Reset leaves the side to move, the check flag and the en-passant squares as the constructor or <c>GotoDefaultState</c> left them; this sets them to those start values itself.
    /// </summary>
    public void Reset()
    {
        Clear();
        for (var side = 0; side < 2; side++)
        {
            var back = side == 0 ? 0 : 7;
            var pawns = side == 0 ? 1 : 6;
            for (var x = 0; x < Size; x++)
            {
                Add(new ChessPiece(BackRank[x], side, new ChessSquare(x, back)));
                Add(new ChessPiece(ChessPieceType.Pawn, side, new ChessSquare(x, pawns)));
            }
        }

        ResetTurn();
    }

    /// <summary>No pieces at all (<c>GameBoardGrid::ClearAllPieces</c>, 0x004A8EC0), and the turn state back to its start.</summary>
    public void Clear()
    {
        Array.Clear(_board);
        Array.Clear(_previous);
        _sides[0].Clear();
        _sides[1].Clear();
        ResetTurn();
    }

    /// <summary>The turn state back to its start (the constructor, 0x004A85D0, and <c>gmMiniGameUI::GotoDefaultState</c>, 0x004AA920): White to move, no check, no en-passant squares. The pieces stay.</summary>
    public void ResetTurn()
    {
        SideToMove = 0;
        LastMoveWasCheck = false;
        EnPassantAttackSite = ChessSquare.None;
        EnPassantVictim = ChessSquare.None;
    }

    /// <summary>Puts a piece on the board for a position (tests and the stand-in). A king goes first in its side's list, as <c>CreatePiece</c> inserts it.</summary>
    public ChessPiece Place(ChessPieceType type, int side, int x, int y)
    {
        var piece = new ChessPiece(type, side, new ChessSquare(x, y));
        Add(piece);
        return piece;
    }

    /// <summary>Sets the side to move (tests and positions).</summary>
    public void SetSideToMove(int side) => SideToMove = side;

    /// <summary>
    /// Tries to move the piece on <paramref name="from"/> to <paramref name="to"/> for the side to move (<c>CChessLogic::Move</c>, 0x004AA1C0). Accepted: the move is committed, the captured piece goes to
    /// <see cref="ChessSquare.Heaven"/> (still in its list until <see cref="CommitMoves"/>), the en-passant squares follow, the side to move flips and the result carries the check and promotion bits.
    /// Refused: one of the negative <see cref="ChessMoveResult"/> codes, and nothing changed.
    /// </summary>
    public int Move(ChessSquare from, ChessSquare to) => MoveCore(from, to, computeCheck: true);

    /// <summary>
    /// Applies the server's move whatever this copy's rules say (Lifestone's fix of retail's silently dropped opponent move, glitch G5): the piece on <paramref name="from"/> goes to
    /// <paramref name="to"/> and captures what stands there, a pawn's diagonal step onto the empty en-passant square takes the victim, a king's two-file step brings its rook, the side to move
    /// becomes the other side of the mover and the check bits are recomputed. -102 when <paramref name="from"/> holds no piece, -104 for a square off the board.
    /// </summary>
    public int ForceMove(ChessSquare from, ChessSquare to)
    {
        if (!from.IsOnBoard || !to.IsOnBoard)
        {
            return ChessMoveResult.OffBoard;
        }

        if (PieceAt(from) is not { } mover)
        {
            return ChessMoveResult.NoPiece;
        }

        var captured = PieceAt(to);
        var result = captured is null ? ChessMoveResult.ToEmpty : ChessMoveResult.ToOccupied;
        if (mover.Type == ChessPieceType.Pawn && captured is null && from.X != to.X && to == EnPassantAttackSite && PieceAt(EnPassantVictim) is { Type: ChessPieceType.Pawn } victim && victim.Side != mover.Side)
        {
            captured = victim;
            result = ChessMoveResult.EnPassant;
        }

        if (mover.Type == ChessPieceType.King && from.Y == to.Y && Math.Abs(to.X - from.X) == 2)
        {
            var step = to.X > from.X ? 1 : -1;
            for (var x = from.X + step; x >= 0 && x < Size; x += step)
            {
                if (PieceAt(x, from.Y) is { Type: ChessPieceType.Rook } rook && rook.Side == mover.Side)
                {
                    Commit(rook, new ChessSquare(from.X + step, from.Y));
                    break;
                }
            }
        }

        if (captured is not null && !ReferenceEquals(captured, mover))
        {
            Commit(captured, ChessSquare.Heaven);
        }

        Commit(mover, to);
        return FinishMove(mover, from, to, result, computeCheck: true);
    }

    /// <summary>
    /// The pawn on <paramref name="square"/> becomes a queen of its side (<c>GameBoardGrid::DoPromotion</c>, 0x004AA090, without the picture), appended to its side's list, unmoved; the result gains the
    /// check bits for the other side. Nothing happens without a piece there.
    /// </summary>
    public int Promote(ChessSquare square, int result)
    {
        if (PieceAt(square) is not { } pawn)
        {
            return result;
        }

        var side = pawn.Side;
        _board[Index(square.X, square.Y)] = null;
        _sides[side].Remove(pawn);
        Add(new ChessPiece(ChessPieceType.Queen, side, square));
        return result | ComputeCheckResult(side == 0 ? 1 : 0);
    }

    /// <summary>True when a piece of the other side could reach <paramref name="side"/>'s king (<c>CChessLogic::IsPlayerInCheck</c>, 0x004A93B0; no en passant).</summary>
    public bool InCheck(int side)
    {
        if (_sides[side].Count == 0 || _sides[side][0] is not { Type: ChessPieceType.King } king)
        {
            return false;
        }

        var opponents = _sides[side == 0 ? 1 : 0];
        for (var i = 0; i < opponents.Count; i++)
        {
            if (TestCanGetThere(opponents[i], king.Square, enPassant: false) > 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// True when <paramref name="side"/> is mated: by default in check with no legal move (<see cref="LegalMoves"/>); with <see cref="RetailCheckmate"/>, retail's <c>IsPlayerInCheckMate</c> (0x004A9BA0):
    /// a legal king step or no check is no mate; else every own piece is tried on the first checker's square and the squares between it and the king.
    /// </summary>
    public bool InCheckmate(int side) => RetailCheckmate ? RetailInCheckmate(side) : InCheck(side) && !HasLegalMove(side);

    /// <summary>
    /// The legal moves of <paramref name="side"/> (Lifestone's own: the stand-in's placeholder opponent and the default mate test): each own piece in board order, file then rank, each target in the
    /// same order, kept when this copy's <see cref="Move"/> would accept it with <paramref name="side"/> to move.
    /// </summary>
    public IEnumerable<(ChessSquare From, ChessSquare To)> LegalMoves(int side)
    {
        var moves = new List<(ChessSquare, ChessSquare)>();
        CollectLegalMoves(side, moves, firstOnly: false);
        return moves;
    }

    /// <summary>A whole copy of this game (the Lifestone undo's snapshot: every piece's squares and moved flag, the lists, the side to move, the en-passant squares and the check flag).</summary>
    public ChessLogic Snapshot()
    {
        var copy = new ChessLogic { RetailCheckmate = RetailCheckmate };
        copy.CopyFrom(this);
        return copy;
    }

    /// <summary>Puts this game back as <paramref name="snapshot"/> held it (the default undo of a refused move, glitch G1's fix).</summary>
    public void Restore(ChessLogic snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        CopyFrom(snapshot);
    }

    /// <summary>Copies the board aside before a move (<c>GameBoardGrid::PrepareNewMove</c>, 0x004A7EE0).</summary>
    public void PrepareNewMove() => Array.Copy(_board, _previous, _board.Length);

    /// <summary>
    /// The move stands (<c>GameBoardGrid::CommitMoves</c>, 0x004A8E10): a piece the move replaced on a square leaves its side's list, and the copy is cleared. Retail never takes an en-passant victim out
    /// of its list (its square was emptied, not replaced); this does, which changes no result (a piece in heaven reaches no square).
    /// </summary>
    public void CommitMoves()
    {
        for (var i = 0; i < _board.Length; i++)
        {
            if (_previous[i] is { } before && _board[i] is { } now && !ReferenceEquals(before, now))
            {
                _sides[before.Side].Remove(before);
            }
        }

        for (var side = 0; side < 2; side++)
        {
            _sides[side].RemoveAll(static p => p.Square == ChessSquare.Heaven);
        }

        Array.Clear(_previous);
    }

    /// <summary>Retail's undo of a refused move (<c>GameBoardGrid::UndoMoves</c>, 0x004A8410): only the board array comes back; the pieces' squares, moved flags, the side to move and the en-passant squares stay as the move left them (glitch G1, <c>--retail-chess-rules</c>).</summary>
    public void UndoMovesRetail() => Array.Copy(_previous, _board, _board.Length);

    private int MoveCore(ChessSquare from, ChessSquare to, bool computeCheck)
    {
        if (!from.IsOnBoard || !to.IsOnBoard)
        {
            return ChessMoveResult.OffBoard;
        }

        if (!SanityCheckBoard())
        {
            return ChessMoveResult.BadBoard;
        }

        var mover = PieceAt(from);
        var captured = PieceAt(to);
        if (mover is null)
        {
            return ChessMoveResult.NoPiece;
        }

        if (mover.Side != SideToMove)
        {
            return ChessMoveResult.NotYours;
        }

        int result;
        if (mover.Type == ChessPieceType.King && Math.Abs(to.X - from.X) == 2 && to.Y == from.Y)
        {
            result = HandleCastling(mover, to);
        }
        else
        {
            result = TestMoveAndSelfCheck(mover, to);
            if (result <= 0)
            {
                return result;
            }

            if ((result & ChessMoveResult.KindMask) == ChessMoveResult.EnPassant)
            {
                captured = PieceAt(EnPassantVictim);
            }
        }

        if (result <= 0)
        {
            return result;
        }

        Commit(mover, to);
        if (captured is not null && !ReferenceEquals(captured, mover))
        {
            Commit(captured, ChessSquare.Heaven);
        }

        return FinishMove(mover, from, to, result, computeCheck);
    }

    private int FinishMove(ChessPiece mover, ChessSquare from, ChessSquare to, int result, bool computeCheck)
    {
        // Move (0x004AA1C0): the attack site resets to heaven; a pawn's double step records the square it passed and itself; a pawn on the last rank adds the promotion bit.
        EnPassantAttackSite = ChessSquare.Heaven;
        if (mover.Type == ChessPieceType.Pawn)
        {
            if (Math.Abs(to.Y - from.Y) == 2)
            {
                EnPassantAttackSite = new ChessSquare(from.X, (to.Y + from.Y) / 2);
                EnPassantVictim = to;
            }

            if (to.Y == 0 || to.Y == Size - 1)
            {
                result |= ChessMoveResult.Promotion;
            }
        }

        SideToMove = mover.Side == 0 ? 1 : 0;
        if (computeCheck)
        {
            result |= ComputeCheckResult(SideToMove);
        }

        return result;
    }

    /// <summary><c>CChessLogic::ComputeCheckResult</c> (0x004A9FB0): 0x400 when <paramref name="side"/> is in check, 0x800 when also mated; sets the last-move-was-check flag.</summary>
    private int ComputeCheckResult(int side)
    {
        var result = 0;
        if (InCheck(side))
        {
            result = InCheckmate(side) ? ChessMoveResult.Checkmate : ChessMoveResult.Check;
        }

        LastMoveWasCheck = result >= ChessMoveResult.Check;
        return result;
    }

    /// <summary><c>CChessLogic::SanityCheckBoard</c> (0x004A8290): each side has pieces and its first is its king.</summary>
    private bool SanityCheckBoard() =>
        _sides[0].Count > 0 && _sides[1].Count > 0 && _sides[0][0].Type == ChessPieceType.King && _sides[1][0].Type == ChessPieceType.King;

    /// <summary><c>CChessLogic::TestMoveAndSelfCheck</c> (0x004A9B60).</summary>
    private int TestMoveAndSelfCheck(ChessPiece mover, ChessSquare to)
    {
        var result = TestCanGetThere(mover, to, enPassant: true);
        if (result > 0 && DoesMoveSelfCheck(mover, to))
        {
            return ChessMoveResult.SelfCheck;
        }

        return result;
    }

    /// <summary>
    /// <c>CChessLogic::TestCanGetThere</c> (0x004A8C20). For an en-passant try the victim is set on the attack site (a trial position), so the self-check test that follows sees the capture; that test's
    /// undo puts it back, as in retail.
    /// </summary>
    private int TestCanGetThere(ChessPiece mover, ChessSquare to, bool enPassant)
    {
        if (!to.IsOnBoard)
        {
            return ChessMoveResult.OffBoard;
        }

        var dx = to.X - mover.Square.X;
        var dy = mover.Side == 0 ? to.Y - mover.Square.Y : mover.Square.Y - to.Y;
        var attack = false;
        var passant = false;
        ChessPiece? target;
        if (enPassant && to == EnPassantAttackSite && mover.Type == ChessPieceType.Pawn && mover.CanAttack(dx, dy))
        {
            var victim = PieceAt(EnPassantVictim);
            if (victim is not { Type: ChessPieceType.Pawn })
            {
                // Not a pawn on the victim's square: the attack site is tried as an empty square.
                return mover.CanGoTo(dx, dy) ? WalkPath(mover, to, dx, dy, attack: false, passant: false) : ChessMoveResult.BadDirection;
            }

            TryPosition(victim, EnPassantAttackSite);
            target = victim;
            passant = true;
        }
        else
        {
            target = PieceAt(to);
        }

        if (target is not null)
        {
            if (target.Side == mover.Side)
            {
                return ChessMoveResult.OwnPiece;
            }

            attack = true;
            if (!mover.CanAttack(dx, dy))
            {
                return ChessMoveResult.BadDirection;
            }
        }
        else if (!mover.CanGoTo(dx, dy))
        {
            return ChessMoveResult.BadDirection;
        }

        return WalkPath(mover, to, dx, dy, attack, passant);
    }

    private int WalkPath(ChessPiece mover, ChessSquare to, int dx, int dy, bool attack, bool passant)
    {
        var ok = attack ? (passant ? ChessMoveResult.EnPassant : ChessMoveResult.ToOccupied) : ChessMoveResult.ToEmpty;
        if (Math.Abs(dx) <= 1 && Math.Abs(dy) <= 1)
        {
            return ok;
        }

        if (!ConvertMoveToVector(mover.Square, to, out var step, out var distance) || distance <= 1)
        {
            return ok;
        }

        var at = mover.Square;
        for (var i = 1; i < distance; i++)
        {
            at = new ChessSquare(at.X + step.Dx, at.Y + step.Dy);
            if (PieceAt(at) is not null)
            {
                return ChessMoveResult.Blocked;
            }
        }

        return ok;
    }

    /// <summary>
    /// <c>CChessLogic::ConvertMoveToVector</c> (0x004A82E0): the unit step and the number of steps of a straight move; false for a move that is not a whole number of one step. A knight's move gives a
    /// distance of 1 (so it never walks a path).
    /// </summary>
    private static bool ConvertMoveToVector(ChessSquare from, ChessSquare to, out (int Dx, int Dy) step, out int distance)
    {
        var dx = to.X - from.X;
        var dy = to.Y - from.Y;
        step = default;
        if (dx == 0 && dy == 0)
        {
            distance = 0;
            return false;
        }

        if (dx == 0 || dy == 0 || dx == dy)
        {
            distance = Math.Abs(dx == 0 ? dy : dx);
        }
        else
        {
            distance = Math.Min(Math.Abs(dx), Math.Abs(dy));
            if (dx % distance != 0 || dy % distance != 0)
            {
                return false;
            }
        }

        step = (dx / distance, dy / distance);
        return true;
    }

    /// <summary><c>CChessLogic::DoesMoveSelfCheck</c> (0x004A9430): the move tried, the target to heaven, the king tested, both undone.</summary>
    private bool DoesMoveSelfCheck(ChessPiece mover, ChessSquare to)
    {
        var target = PieceAt(to);
        TryPosition(mover, to);
        if (target is not null && !ReferenceEquals(target, mover))
        {
            TryPosition(target, ChessSquare.Heaven);
        }

        var check = InCheck(mover.Side);
        UndoTryPosition(mover);
        if (target is not null && !ReferenceEquals(target, mover))
        {
            UndoTryPosition(target);
        }

        return check;
    }

    /// <summary>
    /// <c>CChessLogic::HandleCastling</c> (0x004A99F0): refused out of check (the last-move flag), after the king moved, with no piece toward the side, with a piece that is not an own rook first, after
    /// that rook moved, through check (the passing square) and into check (the destination); else the rook to the passing square and the king two files.
    /// </summary>
    private int HandleCastling(ChessPiece king, ChessSquare to)
    {
        if (LastMoveWasCheck)
        {
            return ChessMoveResult.CastleOutOfCheck;
        }

        if (king.Moved)
        {
            return ChessMoveResult.CastleAfterMoving;
        }

        var step = to.X < king.Square.X ? -1 : 1;
        for (var x = king.Square.X + step; x >= 0 && x < Size; x += step)
        {
            if (PieceAt(x, king.Square.Y) is not { } piece)
            {
                continue;
            }

            if (piece.Type != ChessPieceType.Rook || piece.Side != king.Side)
            {
                return ChessMoveResult.Blocked;
            }

            if (piece.Moved)
            {
                return ChessMoveResult.CastleAfterMoving;
            }

            var passing = new ChessSquare(king.Square.X + step, king.Square.Y);
            var destination = new ChessSquare(king.Square.X + (2 * step), king.Square.Y);
            if (DoesMoveSelfCheck(king, passing))
            {
                return ChessMoveResult.CastleThroughCheck;
            }

            if (DoesMoveSelfCheck(king, destination))
            {
                return ChessMoveResult.SelfCheck;
            }

            Commit(piece, passing);
            Commit(king, destination);
            return ChessMoveResult.ToEmpty;
        }

        return ChessMoveResult.NoPiece;
    }

    private bool RetailInCheckmate(int side)
    {
        if (_sides[side].Count == 0)
        {
            return false;
        }

        var king = _sides[side][0];
        var kingAt = king.Square;
        foreach (var (sx, sy) in Steps)
        {
            var step = new ChessSquare(kingAt.X + sx, kingAt.Y + sy);
            if (TestCanGetThere(king, step, enPassant: true) > 0 && !DoesMoveSelfCheck(king, step))
            {
                return false;
            }
        }

        if (!InCheck(side))
        {
            return false;
        }

        ChessPiece? checker = null;
        foreach (var piece in _sides[side == 0 ? 1 : 0])
        {
            if (TestCanGetThere(piece, kingAt, enPassant: false) > 0)
            {
                checker = piece;
                break;
            }
        }

        if (checker is null)
        {
            return false;
        }

        var at = checker.Square;
        ConvertMoveToVector(at, kingAt, out var dir, out var distance);
        for (var i = 0; i < distance; i++)
        {
            var own = _sides[side];
            for (var p = 0; p < own.Count; p++)
            {
                var defender = own[p];
                if (TestCanGetThere(defender, at, enPassant: true) <= 0)
                {
                    continue;
                }

                var target = PieceAt(at);
                TryPosition(defender, at);
                if (target is not null && !ReferenceEquals(target, defender))
                {
                    TryPosition(target, ChessSquare.Heaven);
                }

                var check = InCheck(defender.Side);
                UndoTryPosition(defender);
                if (target is not null && !ReferenceEquals(target, defender))
                {
                    UndoTryPosition(target);
                }

                if (!check)
                {
                    return false;
                }
            }

            at = new ChessSquare(at.X + dir.Dx, at.Y + dir.Dy);
        }

        return true;
    }

    private bool HasLegalMove(int side)
    {
        var none = new List<(ChessSquare, ChessSquare)>(1);
        CollectLegalMoves(side, none, firstOnly: true);
        return none.Count > 0;
    }

    /// <summary>Tries every move of <paramref name="side"/> on one scratch copy. A refused move changes nothing (<see cref="Move"/>), so the copy is made again only after an accepted trial.</summary>
    private void CollectLegalMoves(int side, List<(ChessSquare, ChessSquare)> moves, bool firstOnly)
    {
        ChessLogic? trial = null;
        for (var x = 0; x < Size; x++)
        {
            for (var y = 0; y < Size; y++)
            {
                if (PieceAt(x, y) is not { } piece || piece.Side != side)
                {
                    continue;
                }

                var from = new ChessSquare(x, y);
                for (var tx = 0; tx < Size; tx++)
                {
                    for (var ty = 0; ty < Size; ty++)
                    {
                        var to = new ChessSquare(tx, ty);
                        if (to == from)
                        {
                            continue;
                        }

                        if (trial is null)
                        {
                            trial = Snapshot();
                            trial.SideToMove = side;
                            trial.LastMoveWasCheck = trial.InCheck(side); // the flag castling reads: true for the side to move exactly when it is in check, on every path a game reaches
                        }

                        if (trial.MoveCore(from, to, computeCheck: false) > 0)
                        {
                            trial = null;
                            moves.Add((from, to));
                            if (firstOnly)
                            {
                                return;
                            }
                        }
                    }
                }
            }
        }
    }

    private void CopyFrom(ChessLogic other)
    {
        Array.Clear(_board);
        Array.Clear(_previous);
        _sides[0].Clear();
        _sides[1].Clear();
        var map = new Dictionary<ChessPiece, ChessPiece>(32, ReferenceEqualityComparer.Instance);
        for (var side = 0; side < 2; side++)
        {
            foreach (var piece in other._sides[side])
            {
                var copy = piece.Copy();
                map[piece] = copy;
                _sides[side].Add(copy);
            }
        }

        for (var i = 0; i < _board.Length; i++)
        {
            _board[i] = other._board[i] is { } b ? Mapped(b) : null;
            _previous[i] = other._previous[i] is { } p ? Mapped(p) : null;
        }

        SideToMove = other.SideToMove;
        LastMoveWasCheck = other.LastMoveWasCheck;
        EnPassantAttackSite = other.EnPassantAttackSite;
        EnPassantVictim = other.EnPassantVictim;

        ChessPiece Mapped(ChessPiece piece)
        {
            if (!map.TryGetValue(piece, out var copy))
            {
                // A piece the board array holds but no list does (retail's board copy can bring one back): copied alone.
                copy = piece.Copy();
                map[piece] = copy;
            }

            return copy;
        }
    }

    private void Add(ChessPiece piece)
    {
        if (piece.Type == ChessPieceType.King)
        {
            _sides[piece.Side].Insert(0, piece);
        }
        else
        {
            _sides[piece.Side].Add(piece);
        }

        if (piece.Square.IsOnBoard)
        {
            _board[Index(piece.Square.X, piece.Square.Y)] = piece;
        }
    }

    /// <summary><c>CChessLogic::TryPiecePos</c> (0x004A8A00): the piece leaves its square (when it still holds it) for <paramref name="at"/>.</summary>
    private void TryPosition(ChessPiece piece, ChessSquare at)
    {
        if (piece.Square.IsOnBoard && ReferenceEquals(_board[Index(piece.Square.X, piece.Square.Y)], piece))
        {
            _board[Index(piece.Square.X, piece.Square.Y)] = null;
        }

        piece.Square = at;
        if (at.IsOnBoard)
        {
            _board[Index(at.X, at.Y)] = piece;
        }
    }

    /// <summary><c>CChessLogic::UndoTryPiecePos</c> (0x004A8A70): back to the last good square.</summary>
    private void UndoTryPosition(ChessPiece piece) => TryPosition(piece, piece.LastGoodSquare);

    /// <summary><c>CChessLogic::CommitPiecePos</c> (0x004A8BF0): the trial made the piece's new last good square, and it has moved.</summary>
    private void Commit(ChessPiece piece, ChessSquare at)
    {
        TryPosition(piece, at);
        piece.Moved = true;
        piece.LastGoodSquare = at;
    }

    private static int Index(int x, int y) => x + (Size * y);
}
