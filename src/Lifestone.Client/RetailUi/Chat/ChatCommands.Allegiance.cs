using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Chat;

// S05 chat-commands (docs/retail-ui.md section 21.2): the allegiance family, DoAllegiance (11.6096 0x0057E2B0) and its subcommands; every message is command-only (the allegiance tab, S07, sends
// swear, break and the update request). ACE answers each with chat lines and WeenieErrors (Player_Allegiance.cs).
public sealed partial class ChatCommands
{
    private const string AllegianceHelp = "Please see @help Allegiance for more information on how to use this command.";
    private const string ActualName = "Please specify an actual name.";

    private ChatCommandResult Allegiance(string[] args)
    {
        if (args.Length == 0)
        {
            return Lines(ChatTextTypes.SpewBox, AllegianceHelp);
        }

        var rest = args[1..];
        return args[0].ToLowerInvariant() switch
        {
            "boot" => AllegianceBoot(rest),
            "info" => rest.Length == 0 ? Lines(ChatTextTypes.SpewBox, ActualName) : Send(CommandMessage.Of(0x027B, CommandField.Str(JoinArgsAsName(rest)))),
            "chat" or "ch" => AllegianceChat(rest),
            "broadcast" or "br" => AllegianceBroadcast(rest),
            "ban" => AllegianceBan(rest),
            "officer" => AllegianceOfficer(rest),
            "title" => AllegianceTitle(rest),
            "hometown" or "ho" => AllegianceHometown(rest),
            "motd" => Motd(rest),
            "name" => AllegianceName(rest),
            "lock" => AllegianceLock(rest),
            "house" => AllegianceHouse(rest),
            _ => Lines(ChatTextTypes.SpewBox, AllegianceHelp),
        };
    }

    // DoAllegianceBoot (11.6096 0x0057BCC0): JoinArgsAsName, then the first "-account" anywhere in it is cut out (FindSubString, case-sensitive) and the rest trimmed; it prints
    // "Attempting to boot NAME..." (with " (Account)") and sends BreakAllegianceBoot. Retail sends an empty name when only "-account" was typed; Lifestone says its name line instead.
    private ChatCommandResult AllegianceBoot(string[] args)
    {
        var name = JoinArgsAsName(args);
        var at = name.IndexOf("-account", StringComparison.Ordinal);
        var account = at >= 0;
        if (account)
        {
            name = name.Remove(at, "-account".Length).Trim();
        }

        if (name.Length == 0)
        {
            return Lines(ChatTextTypes.SpewBox, ActualName);
        }

        var sent = Send(CommandMessage.Of(0x0277, CommandField.Str(name), CommandField.Flag(account)));
        return new ChatCommandResult { Handle = sent.Handle, FailurePrefix = sent.FailurePrefix, Lines = [new ChatCommandLine(0, "Attempting to boot " + name + (account ? " (Account)" : string.Empty) + "...")] };
    }

    // DoAllegianceChat (11.6096 0x00576A80): on/off set the listen option (SetHearAllegianceChat sends only a change); kick NAME[, reason] boots from the chat; gag/ungag NAME.
    private ChatCommandResult AllegianceChat(string[] args)
    {
        if (args.Length == 0)
        {
            return Lines(ChatTextTypes.SpewBox, AllegianceHelp);
        }

        var rest = args[1..];
        switch (args[0].ToLowerInvariant())
        {
            case "on" or "off":
                return SetOptionIfChanged(PlayerOptionTable.HearAllegianceChat, args[0].Equals("on", StringComparison.OrdinalIgnoreCase), "the allegiance chat option did not change");
            case "kick":
                if (rest.Length == 0)
                {
                    return Lines(ChatTextTypes.SpewBox, ActualName);
                }

                // JoinArgs, then a split at the first comma: the name before it and the reason after it, both trimmed; with no comma the whole text is the name and the reason
                // "No reason given.". The name is ASCII by the allow-list (a field follows it); the reason is the last field.
                var joined = Join(rest);
                var comma = joined.IndexOf(',', StringComparison.Ordinal);
                var kicked = comma < 0 ? joined : joined[..comma].Trim();
                var reason = comma < 0 ? "No reason given." : joined[(comma + 1)..].Trim();
                return Send(CommandMessage.Of(0x02A0, CommandField.Str(kicked), CommandField.Str(reason)));
            case "gag" or "ungag":
                return rest.Length == 0
                    ? Lines(ChatTextTypes.SpewBox, ActualName)
                    : Send(CommandMessage.Of(0x0041, CommandField.Str(Join(rest)), CommandField.Flag(args[0].Equals("gag", StringComparison.OrdinalIgnoreCase))));
            default:
                return Lines(ChatTextTypes.SpewBox, AllegianceHelp);
        }
    }

    // DoAllegianceBan (11.6096 0x00577070): list, add NAME, remove NAME.
    private ChatCommandResult AllegianceBan(string[] args)
    {
        var sub = args.Length == 0 ? string.Empty : args[0].ToLowerInvariant();
        var name = args.Length > 1 ? JoinArgsAsName(args[1..]) : string.Empty;
        return sub switch
        {
            "list" => Send(CommandMessage.Of(0x02A3)),
            "add" or "remove" when name.Length == 0 => Lines(ChatTextTypes.SpewBox, ActualName),
            "add" => Send(CommandMessage.Of(0x02A1, CommandField.Str(name))),
            "remove" => Send(CommandMessage.Of(0x02A2, CommandField.Str(name))),
            _ => Lines(ChatTextTypes.SpewBox, AllegianceHelp),
        };
    }

    // DoAllegianceOfficer (11.6096 0x00577420): list, clear, remove NAME, set/add LEVEL NAME (the level the next word read by strtol with base 0, 1 to 3; the name the rest, JoinArgsAsName).
    private ChatCommandResult AllegianceOfficer(string[] args)
    {
        var sub = args.Length == 0 ? "list" : args[0].ToLowerInvariant();
        switch (sub)
        {
            case "list":
                return Send(CommandMessage.Of(0x02A6));
            case "clear":
                return Send(CommandMessage.Of(0x02A7));
            case "remove":
                var removed = args.Length > 1 ? JoinArgsAsName(args[1..]) : string.Empty;
                return removed.Length == 0
                    ? Lines(ChatTextTypes.SpewBox, "Please specify the name of an allegiance member.")
                    : Send(CommandMessage.Of(0x02A5, CommandField.Str(removed)));
            case "set" or "add":
                var level = Strtol(args.Length > 1 ? args[1] : string.Empty);
                if (level is <= 0 or > 3)
                {
                    return Lines(ChatTextTypes.SpewBox, "Please specify a valid officer level as a number between 1 and 3. Check the game help files for more information on officer levels.");
                }

                var officer = args.Length > 2 ? JoinArgsAsName(args[2..]) : string.Empty;
                return officer.Length == 0
                    ? Lines(ChatTextTypes.SpewBox, "Please specify the name of an allegiance member.")
                    : Send(CommandMessage.Of(0x003B, CommandField.Str(officer), CommandField.U32((uint)level)));
            default:
                return Lines(ChatTextTypes.SpewBox, AllegianceHelp);
        }
    }

    // DoAllegianceOfficerTitle (11.6096 0x005777E0): list, clear, set LEVEL TITLE.
    private ChatCommandResult AllegianceTitle(string[] args)
    {
        var sub = args.Length == 0 ? "list" : args[0].ToLowerInvariant();
        switch (sub)
        {
            case "list":
                return Send(CommandMessage.Of(0x003D));
            case "clear":
                return Send(CommandMessage.Of(0x003E));
            case "set":
                if (args.Length < 3 || !uint.TryParse(args[1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var level) || level is < 1 or > 3)
                {
                    return Lines(ChatTextTypes.SpewBox, "Please specify a valid officer level as a number between 1 and 3.");
                }

                return Send(CommandMessage.Of(0x003C, CommandField.U32(level), CommandField.Str(Join(args[2..]))));
            default:
                return Lines(ChatTextTypes.SpewBox, AllegianceHelp);
        }
    }

    // DoAllegianceHometown (11.6096 0x0056FCE0): no arguments.
    private ChatCommandResult AllegianceHometown(string[] args) =>
        args.Length > 0 ? Lines(ChatTextTypes.SpewBox, "This command takes no arguments!") : Send(CommandMessage.Of(0x02AB), "the allegiance hometown recall was not sent");

    // DoMotd (11.6096 0x00577F20): the query, set TEXT, clear.
    private ChatCommandResult Motd(string[] args)
    {
        var sub = args.Length == 0 ? string.Empty : args[0].ToLowerInvariant();
        return sub switch
        {
            "" => Send(CommandMessage.Of(0x0255)),
            "set" when args.Length > 1 => Send(CommandMessage.Of(0x0254, CommandField.Str(Join(args[1..])))),
            "clear" => Send(CommandMessage.Of(0x0256)),
            _ => Lines(ChatTextTypes.SpewBox, AllegianceHelp),
        };
    }

    // DoAllegianceName (11.6096 0x00577A50): the query, set NAME, clear.
    private ChatCommandResult AllegianceName(string[] args)
    {
        var sub = args.Length == 0 ? string.Empty : args[0].ToLowerInvariant();
        return sub switch
        {
            "" => Send(CommandMessage.Of(0x0030)),
            "set" when args.Length > 1 => Send(CommandMessage.Of(0x0033, CommandField.Str(Join(args[1..])))),
            "clear" => Send(CommandMessage.Of(0x0031)),
            _ => Lines(ChatTextTypes.SpewBox, AllegianceHelp),
        };
    }

    // DoAllegianceLock (11.6096 0x00577C40): off/on/toggle/check/bypass/clear are ACE's AllegianceLockAction 1 to 6; bypass NAME sets the approved vassal.
    private ChatCommandResult AllegianceLock(string[] args)
    {
        var sub = args.Length == 0 ? "check" : args[0].ToLowerInvariant();
        if (sub == "bypass" && args.Length > 1)
        {
            return Send(CommandMessage.Of(0x0040, CommandField.Str(JoinArgsAsName(args[1..]))));
        }

        uint action = sub switch { "off" => 1, "on" => 2, "toggle" => 3, "check" => 4, "bypass" => 5, "clear" => 6, _ => 0 };
        return action == 0 ? Lines(ChatTextTypes.SpewBox, AllegianceHelp) : Send(CommandMessage.Of(0x003F, CommandField.U32(action)));
    }

    // DoAllegianceHouse (11.6096 0x0056FD40): guest/storage open/close are ACE's AllegianceHouseAction 2 to 5; no words checks the status (1).
    private ChatCommandResult AllegianceHouse(string[] args)
    {
        if (args.Length == 0)
        {
            return Send(CommandMessage.Of(0x0042, CommandField.U32(1)));
        }

        var open = args.Length > 1 && args[1].Equals("open", StringComparison.OrdinalIgnoreCase);
        var close = args.Length > 1 && args[1].Equals("close", StringComparison.OrdinalIgnoreCase);
        uint action = args[0].ToLowerInvariant() switch
        {
            "guest" when open => 2,
            "guest" when close => 3,
            "storage" when open => 4,
            "storage" when close => 5,
            _ => 0,
        };
        return action == 0 ? Lines(ChatTextTypes.SpewBox, AllegianceHelp) : Send(CommandMessage.Of(0x0042, CommandField.U32(action)));
    }

    /// <summary>C's <c>strtol(text, 0, 0)</c>: leading blanks, a sign, then "0x" for hexadecimal, "0" for octal, else decimal, up to the first other character; 0 when no digit is read.</summary>
    internal static long Strtol(string text) => Strtol(text, out _, out _);

    /// <summary>
    /// <see cref="Strtol(string)"/> with C's end pointer and range error: <paramref name="end"/> is the index after the last digit read, 0 when none is (strtol then points at the start), and
    /// <paramref name="overflow"/> is ERANGE for the 32-bit <c>long</c> of retail's compiler.
    /// </summary>
    internal static long Strtol(string text, out int end, out bool overflow)
    {
        ArgumentNullException.ThrowIfNull(text);
        end = 0;
        overflow = false;
        var i = 0;
        while (i < text.Length && char.IsWhiteSpace(text[i]))
        {
            i++;
        }

        var negative = false;
        if (i < text.Length && text[i] is '+' or '-')
        {
            negative = text[i] == '-';
            i++;
        }

        var radix = 10;
        if (i + 2 < text.Length && text[i] == '0' && text[i + 1] is 'x' or 'X' && Uri.IsHexDigit(text[i + 2]))
        {
            radix = 16;
            i += 2;
        }
        else if (i < text.Length && text[i] == '0')
        {
            radix = 8;
        }

        long value = 0;
        var limit = negative ? int.MaxValue + 1L : int.MaxValue;
        for (; i < text.Length; i++)
        {
            var c = char.ToLowerInvariant(text[i]);
            var digit = c is >= '0' and <= '9' ? c - '0' : c is >= 'a' and <= 'z' ? c - 'a' + 10 : int.MaxValue;
            if (digit >= radix)
            {
                break;
            }

            var next = (value * radix) + digit;
            overflow |= next > limit;
            value = Math.Min(next, int.MaxValue + 1L); // strtol saturates at LONG_MAX; the clamp only keeps the range test right
            end = i + 1;
        }

        return negative ? -value : value;
    }
}
