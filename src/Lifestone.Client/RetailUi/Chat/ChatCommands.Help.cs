namespace Lifestone.Client.RetailUi.Chat;

// S05 chat-commands (docs/retail-ui.md section 21.2): /help and /?. Retail's DoHelp (11.6096 0x005806F0) prints long paragraphs from its exe (the Help* functions); those are not copied
// (TODO(g4-chat-help)). Lifestone answers with its own short usage lines, marked as Lifestone's on screen.
public sealed partial class ChatCommands
{
    private static readonly (string[] Names, string Usage)[] Usages =
    [
        (["tell", "t", "send", "whisper", "w"], "/tell NAME, TEXT: a private message."),
        (["reply", "r", "rp"], "/reply TEXT: answers the last tell. /retell TEXT: tells the last person you told."),
        (["say", "s"], "/say TEXT: speaks aloud. :TEXT and ;TEXT are /emote TEXT."),
        (["emote", "e", "em", "me"], "/emote TEXT: an emote line."),
        (["afk"], "/afk [on | off | msg TEXT]."),
        (["channels", "chatting", "a", "f", "fellowship", "general", "trade", "lfg", "roleplay", "society", "olthoi", "join", "leave"],
            "/f TEXT (fellowship), /p, /m, /v, /c (patron, monarch, vassals, co-vassals), /ab TEXT (allegiance broadcast); /general, /trade, /lfg, /roleplay, /society, /olthoi, /a TEXT (the rooms); /join NAME and /leave NAME (Allegiance, General, Trade, LFG, Roleplay, Society)."),
        (["squelch", "unsquelch", "filter", "unfilter", "messagetypes"],
            "/squelch [-reply | -account | -CATEGORY] NAME, /unsquelch the same, /squelch alone lists; /filter -CATEGORY and /unfilter -CATEGORY (global); /messagetypes lists the categories; /chat on|off; /notell on|off."),
        (["allegiance", "allegiances", "all"],
            "/allegiance info NAME | chat on|off|kick|gag|ungag NAME | broadcast TEXT | ban list|add|remove NAME | officer list|clear|remove NAME|set NAME 1-3 | title list|clear|set 1-3 TITLE | hometown | motd [set TEXT | clear] | name [set NAME | clear] | lock off|on|toggle|check|bypass [NAME]|clear | house guest|storage open|close | boot NAME [-account]."),
        (["house", "hou", "hslist", "hor", "hom"],
            "/house open|close | recall | mansion_recall | guest add|remove NAME|remove_all|list|add_allegiance|remove_allegiance | storage add|remove NAME|-all|remove_all|list|add_allegiance|remove_allegiance | boot NAME|-all | abandon | available cottage|villa|mansion|apartment | hooks on|off."),
        (["consent", "permit", "death", "corpse", "die"], "/consent on|off|who|clear|remove NAME; /permit add|remove NAME; /corpse; /die."),
        (["status", "age", "birth", "loc", "version", "pkarena", "pklarena", "pklite"], "/age, /birth, /loc, /version, /pkarena, /pklarena, /pklite."),
        (["text", "clear", "title"], "/clear [all]: clears this chat window (or every one); /title TEXT names a floating chat."),
    ];

    // DoHelp: no argument lists the groups; a command or group prints its usage; else "Unknown command".
    private ChatCommandResult Help(string[] args)
    {
        TodoLog?.Invoke("chat:help", "TODO(g4-chat-help): retail's help paragraphs (DoHelp, 11.6096 0x005806F0, and the Help* functions) are not copied; Lifestone's usage lines are shown");
        if (args.Length == 0)
        {
            return new ChatCommandResult
            {
                Lines =
                [
                    new ChatCommandLine(ChatTextTypes.System, "Lifestone's help (retail's own text is not copied yet): /help NAME for one of: tell, reply, say, emote, afk, channels, squelch, allegiance, house, consent, status, text."),
                    new ChatCommandLine(ChatTextTypes.System, "Lifestone: '/' may stand for '@' in every command."),
                ],
                ClientHandled = true,
            };
        }

        var name = args[0].TrimStart('@', '/').ToLowerInvariant();
        foreach (var (names, usage) in Usages)
        {
            if (names.Contains(name))
            {
                return new ChatCommandResult { Lines = [new ChatCommandLine(ChatTextTypes.System, "Lifestone: " + usage)], ClientHandled = true };
            }
        }

        return new ChatCommandResult { Lines = [new ChatCommandLine(ChatTextTypes.SpewBox, "Unknown command")], ClientHandled = true };
    }
}
