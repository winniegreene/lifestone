using Lifestone.Net.Packets;
using Lifestone.Net.Wire;

namespace Lifestone.Net.Messages;

/// <summary>
/// The character title messages of the character titles tab (retail-gap S15, docs/retail-ui.md section 23.2.1), laid out as ACE writes and reads them (@95ef426d): GameEvent 0x002B
/// AddOrSetCharacterTitle (<see cref="AddOrSetCharacterTitleEvent"/>) and GameAction 0x002C SetDisplayCharacterTitle. GameEvent 0x0029 CharacterTitle is read by
/// <see cref="GameEventCodecs.TryParseCharacterTitle"/>. The parser reads the whole F7B0 message, reads every byte and says why it refused.
/// </summary>
internal static class TitleCodecs
{
    /// <summary>0x002B AddOrSetCharacterTitle: exactly two u32, the title and the set-as-display word (<c>CM_Social::DispatchUI_AddOrSetCharacterTitle</c>, 11.6096 0x006A6420).</summary>
    public static bool TryParseAddOrSetCharacterTitle(ReadOnlySpan<byte> message, out AddOrSetCharacterTitleEvent title, out string reason)
    {
        title = default;
        if (message.Length < GameEventEnvelope.HeaderSize)
        {
            reason = "shorter than the GameEvent envelope";
            return false;
        }

        var reader = new WireReader(message, GameEventEnvelope.HeaderSize);
        if (!reader.TryReadU32(out var id))
        {
            reason = $"the title is cut short at offset {reader.Position}";
            return false;
        }

        if (!reader.TryReadU32(out var setAsDisplay))
        {
            reason = $"the set-as-display word is cut short at offset {reader.Position}";
            return false;
        }

        if (!reader.IsAtEnd)
        {
            reason = $"{reader.Remaining} bytes after the two words";
            return false;
        }

        title = new AddOrSetCharacterTitleEvent(id, setAsDisplay);
        reason = string.Empty;
        return true;
    }

    /// <summary>
    /// Writes F7B1 {<paramref name="sequence"/>, 0x002C, <paramref name="title"/>}: retail's <c>CM_Social::Event_SetDisplayCharacterTitle</c> (11.6096 0x006A6680) packs the order header,
    /// the type and the title; ACE's <c>GameActionSetTitle.Handle</c> reads one <c>ReadUInt32</c> and calls <c>Player.HandleActionSetTitle</c>
    /// (<c>Network/GameAction/Actions/GameActionSetTitle.cs</c>, <c>WorldObjects/Player_Character.cs</c> 326-370, @95ef426d).
    /// </summary>
    public static void WriteSetDisplayCharacterTitle(PacketWriter writer, uint sequence, uint title)
    {
        GameActionEnvelope.WriteHeader(writer, sequence, GameActionTypes.SetDisplayCharacterTitle);
        writer.WriteUInt32(title);
    }
}
