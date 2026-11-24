using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Chat;

// S05 chat-commands (docs/retail-ui.md section 21.2): /squelch, /unsquelch, /filter, /unfilter, /messagetypes.
public sealed partial class ChatCommands
{
    // DoSquelch (11.6096 0x0057CD20) and DoUnSquelch (0x0057CE40): no words is the query; else ProcessSquelchArgs (0x0057AA00) and the account or character message.
    private ChatCommandResult Squelch(string[] args, bool add)
    {
        if (args.Length == 0)
        {
            return SquelchQuery();
        }

        var account = false;
        var reply = false;
        uint type = 1;
        var i = 0;
        for (; i < args.Length && args[i].StartsWith('-'); i++)
        {
            var word = args[i][1..];
            if (word.Equals("reply", StringComparison.OrdinalIgnoreCase))
            {
                reply = true;
            }
            else if (word.Equals("account", StringComparison.OrdinalIgnoreCase))
            {
                account = true;
            }
            else if (SquelchCategories.TryParse(word, out var category))
            {
                type = category;
            }
            else
            {
                // DoSquelch and DoUnSquelch return true whatever ProcessSquelchArgs says, so no 0x26 line follows (here or below).
                return Lines(ChatTextTypes.SpewBox, "\"" + args[i] + "\" is not a valid squelch category.");
            }
        }

        string name;
        string? noTarget = null;
        if (reply)
        {
            // -reply: the last teller's name; any words after the dashes are not read.
            name = _lastTeller() ?? string.Empty;
            if (name.Length == 0)
            {
                noTarget = "A player must @tell you before you can squelch them with this command.";
            }
        }
        else
        {
            name = JoinArgsAsName(args[i..]);
            if (name.Length == 0)
            {
                noTarget = "You have not specified a squelch target.";
            }
        }

        if (noTarget is not null)
        {
            // ProcessSquelchArgs prints the line and still returns true, so retail sends the message with an empty name (a glitch: --retail-chat-commands G7).
            var refused = Lines(ChatTextTypes.SpewBox, noTarget);
            if (!RetailQuirks)
            {
                return refused;
            }

            var sent = SquelchMessage(add, account, name, type);
            return new ChatCommandResult { Handle = sent.Handle, FailurePrefix = sent.FailurePrefix, Lines = refused.Lines };
        }

        return SquelchMessage(add, account, name, type);
    }

    private ChatCommandResult SquelchMessage(bool add, bool account, string name, uint type)
    {
        return account
            ? Send(CommandMessage.Of(CommandOpcodes.ModifyAccountSquelch, CommandField.Flag(add), CommandField.Str(name)), "the squelch was not sent")
            : Send(CommandMessage.Of(CommandOpcodes.ModifyCharacterSquelch, CommandField.Flag(add), CommandField.U32(0), CommandField.Str(name), CommandField.U32(type)), "the squelch was not sent");
    }

    // gmCCommunicationSystem::DoSquelchQuery (11.6096 0x0058B0F0): the header; with entries a blank line, then "  " and each entry's ConvertSQToPString text; with none "none"; type 0.
    private ChatCommandResult SquelchQuery()
    {
        var squelches = State?.Invoke().Squelches ?? SquelchState.Empty;
        var lines = new List<ChatCommandLine>
        {
            new(0, "(account) denotes a character whose account has also been squelched."),
            new(0, "Format: Name : List of squelched message types."),
            new(0, "--------"),
        };
        if (squelches.Characters.IsDefaultOrEmpty)
        {
            lines.Add(new ChatCommandLine(0, "none"));
        }
        else
        {
            lines.Add(new ChatCommandLine(0, string.Empty));
            foreach (var entry in squelches.Characters)
            {
                lines.Add(new ChatCommandLine(0, "  " + SquelchText(entry.Name, entry.Account, entry.Masks)));
            }
        }

        return new ChatCommandResult { Lines = lines };
    }

    /// <summary>
    /// <c>gmCCommunicationSystem::ConvertSQToPString</c> (11.6096 0x0058A8B0) without force_all: empty for an empty mask; else "Name: NAME" with " (account) " for an account squelch, a space, then
    /// "All message types" for type 1 or the legal types' names joined with ", " (a type whose name is "Unknown" is left out). An empty name leaves out the "Name: " part.
    /// </summary>
    internal static string SquelchText(string name, bool account, System.Collections.Immutable.ImmutableArray<uint> masks)
    {
        if (masks.IsDefaultOrEmpty || masks.All(static m => m == 0))
        {
            return string.Empty;
        }

        var text = name.Length == 0 ? string.Empty : "Name: " + name + (account ? " (account) " : string.Empty) + " ";
        return text + DescribeTypes(masks);
    }

    // ConvertSQToPString's types: "All message types" for type 1, else the legal types' names joined with ", " (unknown names skipped).
    internal static string DescribeTypes(System.Collections.Immutable.ImmutableArray<uint> masks)
    {
        if (SquelchState.HasType(masks, 1))
        {
            return "All message types";
        }

        return string.Join(", ", SquelchState.TypesOf(masks).Select(SquelchCategories.NameOf).Where(static n => n != "Unknown"));
    }

    // PerformGlobalSquelchMod (11.6096 0x0057D0A0): no words is the global query; the first word must be -<category>; a name or -account is retail's usage line.
    private ChatCommandResult Filter(string[] args, bool add)
    {
        if (args.Length == 0)
        {
            return GlobalSquelchQuery();
        }

        if (!args[0].StartsWith('-'))
        {
            return Lines(ChatTextTypes.SpewBox, "You must specify a valid message type prefixed by a dash.");
        }

        var word = args[0][1..];
        if (args.Length > 1 || word.Equals("account", StringComparison.OrdinalIgnoreCase) || word.Equals("reply", StringComparison.OrdinalIgnoreCase))
        {
            return Lines(ChatTextTypes.SpewBox, "Incorrect usage, use @help for proper arguements.");
        }

        if (!SquelchCategories.TryParse(word, out var type))
        {
            // PerformGlobalSquelchMod returns true after ProcessSquelchArgs' line, so no 0x26 line follows.
            return Lines(ChatTextTypes.SpewBox, "\"" + args[0] + "\" is not a valid squelch category.");
        }

        return GlobalSquelch(add, type);
    }

    // gmCCommunicationSystem::DoGlobalSquelchQuery (11.6096 0x0058AED0): "none" for an empty mask, else ConvertSQToPString of the globals (no name, so the types alone).
    private ChatCommandResult GlobalSquelchQuery()
    {
        var globals = State?.Invoke().Squelches.Globals ?? [];
        var text = SquelchText(string.Empty, false, globals);
        return new ChatCommandResult
        {
            Lines =
            [
                new ChatCommandLine(0, "The following types of messages are currently being filtered globally:"),
                new ChatCommandLine(0, text.Length == 0 ? "none" : text),
                new ChatCommandLine(0, "(For a list of filter options, type @help filter)"),
            ],
        };
    }

    // gmCCommunicationSystem::GetListofSquelchChannels (11.6096 0x0058ACE0): the legal categories.
    private static ChatCommandResult MessageTypes() => new()
    {
        Lines =
        [
            new ChatCommandLine(0, "Squelch channels are as follows:"),
            new ChatCommandLine(0, "  " + string.Join(", ", SquelchCategories.All.Where(static c => SquelchState.IsLegalType(c.Type)).Select(static c => c.Name))),
        ],
    };
}
