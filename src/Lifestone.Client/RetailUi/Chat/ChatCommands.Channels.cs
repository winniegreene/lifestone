using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Chat;

// S05 chat-commands (docs/retail-ui.md section 21.2): the group channels (GameAction 0x0147) and the chat rooms (TurbineChat 0xF7DE), from the commands and the talk focus.
public sealed partial class ChatCommands
{
    private double _spamCount;
    private double _spamLast;
    private bool _spamChecked;

    /// <summary>S05: the last monarch-channel speaker (<c>SetLastAtMonarchUserName</c>, set by a received 0x4000 line), for S06's reply key; null when none spoke.</summary>
    public string? LastAtMonarchName { get; private set; }

    /// <summary>S05: the last patron-channel speaker (<c>SetLastAtPatronUserName</c>, set by a received 0x2000 line), for S06's reply key; null when none spoke.</summary>
    public string? LastAtPatronName { get; private set; }

    /// <summary>S05: notes a received line for the names <c>Handle_Communication__ChannelBroadcast</c> (11.6096 0x00571960) keeps.</summary>
    public void NoteReceived(in ChatLine line)
    {
        if (line.Kind != ChatKind.ChannelBroadcast || line.Sender is null)
        {
            return;
        }

        if (line.ChatType == ChannelIds.Monarch)
        {
            LastAtMonarchName = line.Sender;
        }
        else if (line.ChatType == ChannelIds.Patron)
        {
            LastAtPatronName = line.Sender;
        }
    }

    // DoStupidChannelHack (11.4186 0x0057B130): no text is its own line (and true); else DoChannelCommand, whose false gives the 0x26 line.
    private ChatCommandResult ChannelHack(string[] args, string line)
    {
        if (args.Length == 0)
        {
            return Lines(ChatTextTypes.SpewBox, "You must specify the text you wish to broadcast!");
        }

        var name = line.Split([' ', '\t'], 2, StringSplitOptions.RemoveEmptyEntries)[0][1..].TrimEnd(',');
        var id = ChannelIds.IdOf(name);
        return id == 0 ? new ChatCommandResult { Failed = true } : SendChannel(id, Join(args));
    }

    // DoChannelCommand (11.6096 0x00578270): a known channel other than Help, with text, is Event_ChannelBroadcast; otherwise the whole line goes on as Talk, its first character turned into '@'.
    private ChatCommandResult DoChannelCommand(string name, string[] args, string line)
    {
        var id = ChannelIds.IdOf(name);
        if (id != 0 && id != ChannelIds.Help && args.Length > 0)
        {
            return SendChannel(id, Join(args));
        }

        return Talk("@" + line[1..]);
    }

    private ChatCommandResult SendChannel(uint channel, string text) => new()
    {
        Handle = _actions.ChatChannel(channel, text, ActionSource.Ui),
        FailurePrefix = "your line to the " + ChannelIds.NameOf(channel) + " channel was not sent",
    };

    // DoAllegianceBroadcast (11.6096 0x00576FC0): the allegiance broadcast channel with the text.
    private ChatCommandResult AllegianceBroadcast(string[] args) =>
        args.Length == 0 ? new ChatCommandResult { Failed = true } : SendChannel(ChannelIds.AllegianceBroadcast, Join(args));

    // DoTurbineChat_* (11.6096 0x0057F8B0 to 0x0057FC30): no text prints HandleFailureEvent(0x26) and returns false, so DoCommand prints it a second time (G3: Lifestone prints it
    // once); the allegiance room 0 is HandleFailureEvent(0x414) and false (the 0x26 line follows under G3); else SendTurbineChat.
    private ChatCommandResult TurbineCommand(uint chatType, string[] args)
    {
        if (args.Length == 0)
        {
            if (!RetailQuirks)
            {
                return new ChatCommandResult { Failed = true };
            }

            WeenieErrorText.TryFormat(0x0026, null, out var invalidType, out var invalid);
            return new ChatCommandResult { Lines = [new ChatCommandLine(invalidType, invalid)], Failed = true };
        }

        if (chatType == ChatRooms.ChatTypes.Allegiance && State?.Invoke() is { } state && state.ChatRooms.IsKnown && state.ChatRooms.AllegianceRoom == 0)
        {
            WeenieErrorText.TryFormat(0x0414, null, out var type, out var text);
            return new ChatCommandResult { Lines = [new ChatCommandLine(type, text)], Failed = true };
        }

        return SendTurbineChat(chatType, Join(args), chatType, viaCommand: true);
    }

    // The talk focus (OnChatCommand's switch): 3-6 a group channel, 7-12 a room, 13 the Olthoi room. Retail's 7-12 share one tail that passes the allegiance chat type and listen option (G1).
    private ChatCommandResult SayOnFocusChannel(TalkFocus focus, string text)
    {
        switch (focus)
        {
            case TalkFocus.Fellows:
                return SendChannel(ChannelIds.Fellow, text);
            case TalkFocus.Patron:
                return SendChannel(ChannelIds.Patron, text);
            case TalkFocus.Monarch:
                return SendChannel(ChannelIds.Monarch, text);
            case TalkFocus.Vassals:
                return SendChannel(ChannelIds.Vassals, text);
            case TalkFocus.Olthoi:
                return SendTurbineChat(ChatRooms.ChatTypes.Olthoi, text, ChatRooms.ChatTypes.Olthoi, viaCommand: false);
            default:
                var roomType = focus switch
                {
                    TalkFocus.Allegiance => ChatRooms.ChatTypes.Allegiance,
                    TalkFocus.General => ChatRooms.ChatTypes.General,
                    TalkFocus.Trade => ChatRooms.ChatTypes.Trade,
                    TalkFocus.Lfg => ChatRooms.ChatTypes.Lfg,
                    TalkFocus.Roleplay => ChatRooms.ChatTypes.Roleplay,
                    _ => ChatRooms.ChatTypes.Society,
                };
                return SendTurbineChat(roomType, text, RetailQuirks ? ChatRooms.ChatTypes.Allegiance : roomType, viaCommand: false);
        }
    }

    /// <summary>
    /// <c>ClientCommunicationSystem::SendTurbineChat</c> (11.6096 0x0057E820): TurbineChat off or the room 0 is "Turbine chat is not available." (false); not listening is
    /// <c>HandleFailureEvent(0x551)</c> naming the passed chat type's channel (true); an empty or unsafe text is false with no line; a line inside the spam wait is the wait line (false; retail says 0 seconds,
    /// G2); else the request goes.
    /// </summary>
    private ChatCommandResult SendTurbineChat(uint roomType, string text, uint chatType, bool viaCommand)
    {
        if (State?.Invoke() is not { } state)
        {
            return Lines(ChatTextTypes.System, "Lifestone: the chat rooms need a session; nothing was sent.");
        }

        var room = state.ChatRooms.RoomFor(roomType);
        if (!state.Characters.UseTurbineChat || room == 0)
        {
            return new ChatCommandResult { Lines = [new ChatCommandLine(0, "Turbine chat is not available.")], Failed = viaCommand };
        }

        if (!IsListening(state, chatType))
        {
            WeenieErrorText.TryFormat(0x0551, ChatRooms.GlobalName(chatType), out var type, out var notListening);
            return Lines(type, notListening);
        }

        if (text.Length == 0 || !ChannelLineText.IsMessageSafe(text))
        {
            return new ChatCommandResult { Failed = viaCommand };
        }

        if (IsSpam(out var wait))
        {
            var seconds = RetailQuirks ? 0 : (int)Math.Ceiling(wait);
            return new ChatCommandResult { Lines = [new ChatCommandLine(0, "You must wait " + seconds + "s before communicating again!")], Failed = viaCommand }; // AddTextToScroll type 0
        }

        return new ChatCommandResult
        {
            Handle = _actions.TurbineChat(room, chatType, text, ActionSource.Ui),
            FailurePrefix = "your line to the " + ChatRooms.GlobalName(roomType) + " channel was not sent",
        };
    }

    // The listen test: the chat type's Hear option; the Olthoi room's is CPlayerSystem::IsOlthoi (DoTurbineChat_Olthoi 11.6096 0x0057FBA0 and OnChatCommand's focus 13 pass it to SendTurbineChat).
    private static bool IsListening(GameState state, uint chatType)
    {
        if (chatType == ChatRooms.ChatTypes.Olthoi)
        {
            return ChatOlthoi.IsOlthoi(state.Self.Qualities);
        }

        return PlayerOptionTable.HearOptionOf(chatType)?.IsOn(state.Self.Qualities) == true;
    }

    /// <summary>
    /// <c>ClientCommunicationSystem::IsMessageSpam</c> (11.4186 0x0056F330): the first call of a session only stores the time and is never spam; each later call adds 1 less the whole seconds
    /// since the last call, floored at 0, and the line is spam while the count is above 0. A refused line still counts.
    /// </summary>
    internal bool IsSpam(out double wait)
    {
        var now = Math.Floor(RealTime());
        var last = _spamLast;
        _spamLast = now;
        if (!_spamChecked)
        {
            _spamChecked = true;
            wait = 0;
            return false;
        }

        _spamCount = Math.Max(0, _spamCount + 1 - (now - last));
        wait = _spamCount;
        return _spamCount > 0;
    }

    // DoJoinChat (11.4186 0x0056F510) and DoLeaveChat (11.6096 0x005705C0): the first word names the room (case-blind); an unknown or missing name is false. PlayerModule::SetHear*Chat
    // (for example 0x005D45C0) sends only when the bit changes, so joining a room already heard sends nothing and says nothing.
    private ChatCommandResult JoinOrLeave(string[] args, bool join)
    {
        var option = args.Length == 0 ? null : args[0].ToLowerInvariant() switch
        {
            "allegiance" => PlayerOptionTable.HearAllegianceChat,
            "general" => PlayerOptionTable.HearGeneralChat,
            "trade" => PlayerOptionTable.HearTradeChat,
            "lfg" => PlayerOptionTable.HearLFGChat,
            "roleplay" => PlayerOptionTable.HearRoleplayChat,
            "society" or "soc" => PlayerOptionTable.HearSocietyChat,
            _ => null,
        };
        if (option is null)
        {
            return new ChatCommandResult { Failed = true };
        }

        return SetOptionIfChanged(option, join, (join ? "joining" : "leaving") + " the channel did not happen");
    }

    // PlayerModule's option setters: the option goes to the server (SetSingleCharacterOption 0x0005) only when its bit changes; an unchanged one is no message and no line.
    private ChatCommandResult SetOptionIfChanged(PlayerOptionDef option, bool on, string failurePrefix)
    {
        if (State?.Invoke() is { } state && option.IsOn(state.Self.Qualities) == on)
        {
            return new ChatCommandResult { ClientHandled = true };
        }

        return new ChatCommandResult { Handle = _actions.SetCharacterOption(option.Id, on, ActionSource.Ui), FailurePrefix = failurePrefix };
    }

    // DoChatToggle (11.6096 0x005708A0): exactly one word; on unsquelches the speech type (2), off squelches it (ModifyGlobalSquelch).
    private ChatCommandResult ChatToggle(string[] args)
    {
        if (args.Length != 1)
        {
            return Lines(ChatTextTypes.SpewBox, "Please specify if you want chat text on or off.");
        }

        return args[0].ToLowerInvariant() switch
        {
            "on" => GlobalSquelch(false, 2),
            "off" => GlobalSquelch(true, 2),
            _ => Lines(ChatTextTypes.SpewBox, "Please specify on or off."),
        };
    }

    // DoNoTell (11.4186 0x0056FBD0): exactly one word; on squelches tells (3), off unsquelches; retail squelches for any other word too (G6).
    private ChatCommandResult NoTell(string[] args)
    {
        const string Usage = "Please specify if you want tells on or off.";
        if (args.Length != 1)
        {
            return Lines(ChatTextTypes.SpewBox, Usage);
        }

        return args[0].ToLowerInvariant() switch
        {
            "off" => GlobalSquelch(false, 3),
            "on" => GlobalSquelch(true, 3),
            _ => RetailQuirks ? GlobalSquelch(true, 3) : Lines(ChatTextTypes.SpewBox, Usage),
        };
    }

    private ChatCommandResult GlobalSquelch(bool add, uint type) =>
        Send(CommandMessage.Of(CommandOpcodes.ModifyGlobalSquelch, CommandField.Flag(add), CommandField.U32(type)));

    // DoChannelList (11.4186 0x0057A9B0) / DoChannelOn / DoChannelOff: exactly one channel name, else retail's line; an unknown one is HandleFailureEvent(0x422). ACE answers these for admins only.
    private ChatCommandResult ChannelSwitch(uint opcode, string[] args)
    {
        if (args.Length != 1)
        {
            return Lines(ChatTextTypes.SpewBox, "Please specify the channel name.");
        }

        var id = ChannelIds.IdOf(args[0]);
        if (id == 0)
        {
            WeenieErrorText.TryFormat(0x0422, null, out var type, out var text);
            return Lines(type, text);
        }

        return Send(CommandMessage.Of(opcode, CommandField.U32(id)));
    }
}
