using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Chat;

/// <summary>
/// The channel and room lines as retail composes them (S05 chat-commands; docs/retail-ui.md section 21.2). Retail wraps a speaker's name in a <c>&lt;Tell:IIDString:0:NAME&gt;</c> tag; Lifestone writes the
/// plain name, as its speech lines do (the tags are S06's).
/// </summary>
public static class ChannelLineText
{
    /// <summary>
    /// A GameEvent 0x0147 line as <c>ClientCommunicationSystem::Handle_Communication__ChannelBroadcast</c> (11.6096 0x00571960) composes it: the player's own echo (no sender) "You say..." and another's
    /// "NAME says...", each in the channel's text type; the text is closed by a quote.
    /// </summary>
    public static bool TryFormat(in ChatLine line, out int textType, out string text)
    {
        textType = 0;
        text = string.Empty;
        if (line.Kind != ChatKind.ChannelBroadcast)
        {
            return false;
        }

        var own = line.Sender is null;
        var name = line.Sender ?? string.Empty;
        var said = line.Text + "\"";
        switch (line.ChatType)
        {
            case ChannelIds.CoVassals:
                (textType, text) = (10, (own ? "[Co-Vassals] You say, \"" : "[Co-Vassals] " + name + " says, \"") + said);
                break;
            case ChannelIds.AllegianceBroadcast:
                (textType, text) = (10, (own ? "[Allegiance Broadcast] You say, \"" : "[Allegiance Broadcast] " + name + " says, \"") + said);
                break;
            case ChannelIds.FellowBroadcast:
                (textType, text) = (19, line.Text);
                break;
            case ChannelIds.Fellow:
                (textType, text) = (19, (own ? "[Fellowship] You say, \"" : "[Fellowship] " + name + " says, \"") + said);
                break;
            case ChannelIds.Monarch:
                (textType, text) = own ? (11, "You say to your Monarch, \"" + said) : (10, "Your follower " + name + " says to you, \"" + said);
                break;
            case ChannelIds.Patron:
                (textType, text) = own ? (11, "You say to your Patron, \"" + said) : (10, "Your vassal " + name + " says to you, \"" + said);
                break;
            case ChannelIds.Vassals:
                (textType, text) = own ? (11, "You say to your Vassals, \"" + said) : (10, "Your patron " + name + " says to you, \"" + said);
                break;
            default:
                var channel = ChannelIds.NameOf(line.ChatType);
                textType = line.ChatType switch
                {
                    ChannelIds.Help => 15,
                    ChannelIds.Abuse => 14,
                    _ => own ? 9 : 8,
                };
                text = (own ? "You say on the " + channel + " channel, \"" : name + " says on the " + channel + " channel, \"") + said;
                break;
        }

        return true;
    }

    /// <summary>
    /// A TurbineChat room's line as <c>uiChatInterfaceProvider::OnSendToRoom</c> (11.6096 0x0058B3C0) and <c>ChatRoomTracker::GetChatFormat</c> (11.6096 0x005CE730) show it: "[ROOM] NAME says, "TEXT"" in the
    /// room's type; false when the text is not safe (<see cref="IsMessageSafe"/>) or the tracker does not know the room.
    /// </summary>
    public static bool TryFormatRoom(in ChatLine line, ChatRooms rooms, out int textType, out string text)
    {
        ArgumentNullException.ThrowIfNull(rooms);
        textType = 0;
        text = string.Empty;
        if (line.Kind != ChatKind.TurbineChat || !IsMessageSafe(line.Text) || !rooms.TryDescribe(line.ChatType, out var room, out textType))
        {
            return false;
        }

        text = "[" + room + "] " + (line.Sender ?? string.Empty) + " says, \"" + line.Text + "\""; // GetChatFormat uses the display name as sent, even an empty one
        return true;
    }

    /// <summary><c>ClientCommunicationSystem::IsMessageSafe</c> (11.6096 0x0056FB20): no <c>&lt;tell:</c> in any case and no line break.</summary>
    public static bool IsMessageSafe(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return !text.Contains("<tell:", StringComparison.OrdinalIgnoreCase) && text.IndexOfAny(['\n', '\r']) < 0;
    }
}

/// <summary>
/// The client's squelch test on a received line (S05; docs/retail-ui.md section 21.2): speech (2), tells (3), emotes and soul emotes (12) by the speaker, a channel line by its type alone (the globals,
/// <c>gmCCommunicationSystem::IsSquelched(0, "", type)</c>, 11.6096 0x0058A000), and a room's line by the speaker with type 1 (<c>SquelchDB::IsSquelched(speaker, "", 1)</c> in
/// <c>OnSendToRoom</c>). The server filters too (ACE does not send a squelched speaker's lines); this is retail's second filter.
/// </summary>
public static class ChatSquelch
{
    /// <summary>True when the line is not shown.</summary>
    public static bool Hides(in ChatLine line, SquelchState squelches, uint selfGuid)
    {
        ArgumentNullException.ThrowIfNull(squelches);
        if (line.SenderGuid != 0 && line.SenderGuid == selfGuid)
        {
            return false;
        }

        switch (line.Kind)
        {
            case ChatKind.Speech or ChatKind.RangedSpeech:
                return squelches.IsSquelched(line.SenderGuid, string.Empty, 2);
            case ChatKind.Tell:
                return squelches.IsSquelched(line.SenderGuid, string.Empty, 3);
            case ChatKind.Emote or ChatKind.SoulEmote:
                return squelches.IsSquelched(line.SenderGuid, string.Empty, 12);
            case ChatKind.TurbineChat:
                return squelches.IsSquelched(line.SenderGuid, string.Empty, 1);
            case ChatKind.ChannelBroadcast:
                return ChannelLineText.TryFormat(line, out var type, out _) && squelches.IsSquelched(0, string.Empty, (uint)type);
            default:
                return false;
        }
    }
}
