using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Session.State;

// S05 chat-commands (docs/retail-ui.md section 21.2): the chat rooms, the group channel lines, the age answer and the squelch database.
internal sealed partial class GameStateReducer
{
    private bool _turbineBlobNoted;

    /// <summary>
    /// 0xF7DE TurbineChat: an event is a room's line (<see cref="ChatKind.TurbineChat"/>, the room in <see cref="ChatLine.ChatType"/>); a response answers the player's own request
    /// (<see cref="TurbineChatAnswered"/>; published for a reader to come: the TurbineChat tracker is confirmed by the player's own room line instead).
    /// </summary>
    public void OnTurbineChat(in InboundContext context, TurbineChatMsg message)
    {
        ArgumentNullException.ThrowIfNull(message);
        switch (message.BlobType)
        {
            case TurbineChatBlobTypes.Event:
                AddChat(new ChatLine(_clock.Now, ChatKind.TurbineChat, message.Room, message.SenderName, message.SenderGuid, message.Text));
                break;
            case TurbineChatBlobTypes.Response:
                Publish(new TurbineChatAnswered(message.ContextId, message.HResult));
                break;
            default:
                if (!_turbineBlobNoted)
                {
                    _turbineBlobNoted = true;
                    _log.Warn(SessionLog.Category, "TurbineChat: a blob type the client does not read (dropped)", new LogField("blob", message.BlobType));
                }

                break;
        }
    }

    /// <summary>GameEvent 0x0147 ChannelBroadcast: a <see cref="ChatKind.ChannelBroadcast"/> line, the channel in <see cref="ChatLine.ChatType"/>; an empty sender (the player's own echo) is kept as null.</summary>
    public void OnChannelBroadcast(in InboundContext context, in GameEventHeader header, ChannelBroadcastEvent message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var sender = string.IsNullOrEmpty(message.Sender) ? null : message.Sender;
        AddChat(new ChatLine(_clock.Now, ChatKind.ChannelBroadcast, message.Channel, sender, 0, message.Text));
    }

    /// <summary>
    /// GameEvent 0x01C3 QueryAgeResponse, printed as <c>ClientCommunicationSystem::Handle_Character__QueryAgeResponse</c> (11.6096 0x00571FA0) prints it, in text type 0: "You have played for AGE."
    /// for the player (an empty target), "NAME has played for AGE." for another.
    /// </summary>
    public void OnQueryAgeResponse(in InboundContext context, in GameEventHeader header, QueryAgeResponseEvent message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var text = string.IsNullOrEmpty(message.Target) ? "You have played for " + message.Age + "." : message.Target + " has played for " + message.Age + ".";
        AddChat(new ChatLine(_clock.Now, ChatKind.System, 0, null, 0, text));
    }

    /// <summary>GameEvent 0x01F4 SetSquelchDB: replaces <see cref="GameState.Squelches"/> (<c>gmCCommunicationSystem::SetSquelchDB</c>, 11.6096 0x0058A050) and posts <see cref="SquelchesChanged"/>.</summary>
    public void OnSetSquelchDb(in InboundContext context, in GameEventHeader header, SquelchDbEvent message)
    {
        ArgumentNullException.ThrowIfNull(message);
        _state.Squelches = SquelchState.From(message);
        Changed();
        Publish(new SquelchesChanged(_state.Squelches.Characters.Length));
    }

    // GameEvent 0x0295: the ids are kept (ChatRoomTracker::UnPack).
    private void KeepChatRooms(TurbineChatChannelsEvent message)
    {
        _state.ChatRooms = ChatRooms.From(message);
        Changed();
        Publish(new ChatRoomsChanged(true));
    }

    // At each world entry: the squelch DB is cleared (CPlayerSystem::LogOnCharacter, ClearSquelchDB), and the rooms wait for the new entry's 0x0295.
    private void ResetChatChannels()
    {
        var hadSquelches = _state.Squelches.Characters.Length > 0 || _state.Squelches.Globals.Length > 0;
        var hadRooms = _state.ChatRooms.IsKnown;
        _state.Squelches = SquelchState.Empty;
        _state.ChatRooms = ChatRooms.Unknown;
        if (hadSquelches)
        {
            Publish(new SquelchesChanged(0));
        }

        if (hadRooms)
        {
            Publish(new ChatRoomsChanged(false));
        }
    }
}
