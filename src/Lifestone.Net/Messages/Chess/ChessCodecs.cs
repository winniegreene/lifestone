using Lifestone.Net.Packets;
using Lifestone.Net.Wire;

namespace Lifestone.Net.Messages;

/// <summary>
/// The chess game events and actions (docs/protocol.md section 5.9), laid out as ACE writes and reads them (<c>Network/GameEvent/Events/GameEvent{JoinGameResponse,StartGame,MoveResponse,
/// OpponentTurn,OpponentStalemate,GameOver}.cs</c>, <c>Network/GameAction/Actions/GameActionChess*.cs</c>) and as retail's <c>CM_Game</c> packs and unpacks them (its <c>DispatchUI_Recv_*</c> and
/// <c>Event_*</c> functions, 11.6096 0x006A9850 to 0x006A9DE0). Every parser reads the whole F7B0 message, reads every byte and says why it refused.
/// </summary>
internal static class ChessCodecs
{
    /// <summary>0x0281 JoinGameResponse.</summary>
    public static bool TryParseJoinGameResponse(ReadOnlySpan<byte> message, out ChessJoinResponseEvent response, out string reason)
    {
        response = default;
        if (!TryReadTwo(message, "the board and the team", out var board, out var team, out reason))
        {
            return false;
        }

        response = new ChessJoinResponseEvent(board, team);
        return true;
    }

    /// <summary>0x0282 StartGame.</summary>
    public static bool TryParseStartGame(ReadOnlySpan<byte> message, out ChessStartGameEvent start, out string reason)
    {
        start = default;
        if (!TryReadTwo(message, "the board and the team to move", out var board, out var team, out reason))
        {
            return false;
        }

        start = new ChessStartGameEvent(board, team);
        return true;
    }

    /// <summary>0x0283 MoveResponse.</summary>
    public static bool TryParseMoveResponse(ReadOnlySpan<byte> message, out ChessMoveResponseEvent response, out string reason)
    {
        response = default;
        if (!TryReadTwo(message, "the board and the result", out var board, out var result, out reason))
        {
            return false;
        }

        response = new ChessMoveResponseEvent(board, result);
        return true;
    }

    /// <summary>0x028C GameOver.</summary>
    public static bool TryParseGameOver(ReadOnlySpan<byte> message, out ChessGameOverEvent over, out string reason)
    {
        over = default;
        if (!TryReadTwo(message, "the board and the winner", out var board, out var winner, out reason))
        {
            return false;
        }

        over = new ChessGameOverEvent(board, winner);
        return true;
    }

    /// <summary>0x0285 OpponentStalemateState.</summary>
    public static bool TryParseOpponentStalemate(ReadOnlySpan<byte> message, out ChessOpponentStalemateEvent stalemate, out string reason)
    {
        stalemate = default;
        if (!Begin(message, out var reader, out reason))
        {
            return false;
        }

        if (!reader.TryReadU32(out var board) || !reader.TryReadI32(out var team) || !reader.TryReadI32(out var on))
        {
            reason = $"the board, the team and the offer are cut short at offset {reader.Position}";
            return false;
        }

        if (!reader.IsAtEnd)
        {
            reason = $"{reader.Remaining} unread bytes after the offer (offset {reader.Position})";
            return false;
        }

        stalemate = new ChessOpponentStalemateEvent(board, team, on != 0);
        return true;
    }

    /// <summary>0x0284 OpponentTurn: the board, the team, then GameMoveData (its body by type, <see cref="ChessGameMove.BodySize"/>).</summary>
    public static bool TryParseOpponentTurn(ReadOnlySpan<byte> message, out ChessOpponentTurnEvent turn, out string reason)
    {
        turn = default;
        if (!Begin(message, out var reader, out reason))
        {
            return false;
        }

        if (!reader.TryReadU32(out var board) || !reader.TryReadI32(out var team) || !reader.TryReadU32(out var type) || !reader.TryReadU32(out var player))
        {
            reason = $"the board, the team and the move's type and player are cut short at offset {reader.Position}";
            return false;
        }

        var size = ChessGameMove.BodySize(type);
        if (reader.Remaining < size)
        {
            reason = $"a move of type {type} needs {size} bytes after its header and {reader.Remaining} are left (offset {reader.Position})";
            return false;
        }

        int x0 = 0, y0 = 0, x1 = 0, y1 = 0;
        uint piece = 0;
        switch (type)
        {
            case ChessGameMove.GridType:
                reader.TryReadI32(out x0);
                reader.TryReadI32(out y0);
                break;
            case ChessGameMove.FromToType:
                reader.TryReadI32(out x0);
                reader.TryReadI32(out y0);
                reader.TryReadI32(out x1);
                reader.TryReadI32(out y1);
                break;
            case ChessGameMove.SelectedPieceType:
                reader.TryReadU32(out piece);
                break;
        }

        if (!reader.IsAtEnd)
        {
            reason = $"{reader.Remaining} unread bytes after a move of type {type} (offset {reader.Position})";
            return false;
        }

        turn = new ChessOpponentTurnEvent(board, team, new ChessGameMove(type, player, x0, y0, x1, y1, piece));
        return true;
    }

    /// <summary>Writes F7B1 {<paramref name="sequence"/>, 0x0269, board, 0xFFFFFFFF}: retail's <c>CM_Game::Event_Join</c> (11.6096 0x006A9950) sends team -1; ACE reads it and does not use it.</summary>
    public static void WriteJoin(PacketWriter writer, uint sequence, uint board)
    {
        GameActionEnvelope.WriteHeader(writer, sequence, GameActionTypes.ChessJoin);
        writer.WriteUInt32(board);
        writer.WriteInt32(-1);
    }

    /// <summary>Writes F7B1 {<paramref name="sequence"/>, 0x026A}: <c>CM_Game::Event_Quit</c> (0x006A9C80).</summary>
    public static void WriteQuit(PacketWriter writer, uint sequence) =>
        GameActionEnvelope.WriteHeader(writer, sequence, GameActionTypes.ChessQuit);

    /// <summary>Writes F7B1 {<paramref name="sequence"/>, 0x026B, x0, y0, x1, y1}: <c>CM_Game::Event_Move</c> (0x006A9A60); ACE reads two <c>ChessPieceCoord</c> (i32 x, i32 y each).</summary>
    public static void WriteMove(PacketWriter writer, uint sequence, int x0, int y0, int x1, int y1)
    {
        GameActionEnvelope.WriteHeader(writer, sequence, GameActionTypes.ChessMove);
        writer.WriteInt32(x0);
        writer.WriteInt32(y0);
        writer.WriteInt32(x1);
        writer.WriteInt32(y1);
    }

    /// <summary>Writes F7B1 {<paramref name="sequence"/>, 0x026D}: <c>CM_Game::Event_MovePass</c> (0x006A9BF0).</summary>
    public static void WriteMovePass(PacketWriter writer, uint sequence) =>
        GameActionEnvelope.WriteHeader(writer, sequence, GameActionTypes.ChessMovePass);

    /// <summary>Writes F7B1 {<paramref name="sequence"/>, 0x026E, 1 or 0}: <c>CM_Game::Event_Stalemate</c> (0x006A9D10); ACE reads one i32 as a bool.</summary>
    public static void WriteStalemate(PacketWriter writer, uint sequence, bool on)
    {
        GameActionEnvelope.WriteHeader(writer, sequence, GameActionTypes.ChessStalemate);
        writer.WriteInt32(on ? 1 : 0);
    }

    private static bool TryReadTwo(ReadOnlySpan<byte> message, string what, out uint first, out int second, out string reason)
    {
        first = 0;
        second = 0;
        if (!Begin(message, out var reader, out reason))
        {
            return false;
        }

        if (!reader.TryReadU32(out first) || !reader.TryReadI32(out second))
        {
            reason = $"{what} are cut short at offset {reader.Position}";
            return false;
        }

        if (!reader.IsAtEnd)
        {
            reason = $"{reader.Remaining} unread bytes after {what} (offset {reader.Position})";
            return false;
        }

        return true;
    }

    private static bool Begin(ReadOnlySpan<byte> message, out WireReader reader, out string reason)
    {
        if (message.Length < GameEventEnvelope.HeaderSize)
        {
            reader = default;
            reason = "shorter than the GameEvent envelope";
            return false;
        }

        reader = new WireReader(message, GameEventEnvelope.HeaderSize);
        reason = string.Empty;
        return true;
    }
}
