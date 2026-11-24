using System.Globalization;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.World;

namespace Lifestone.Client.RetailUi.Chat;

// The character commands and the ones that post to other windows (docs/retail-ui.md section 21.2).
public sealed partial class ChatCommands
{
    /// <summary>ACE's PropertyInt.PlayerKillerStatus (134): NPK 0x02, PK 0x04, PKLite 0x40 (<c>ACE.Entity/Enum/PlayerKillerStatus.cs</c>).</summary>
    private const uint PlayerKillerStatusProperty = 134;

    /// <summary>The corpse position type (<c>DoCorpse</c> asks <c>CBaseQualities::InqPosition(0xE)</c>, ACE's PositionType.LastOutsideDeath).</summary>
    private const uint LastOutsideDeathPosition = 14;

    // DoAge (11.6096 0x0057D370) and DoBirth (0x0056F3A0): QueryAge / QueryBirth with the target 0 (a player); any words are not read.
    private ChatCommandResult Query(uint opcode) => Send(CommandMessage.Of(opcode, CommandField.U32(0)));

    // DoConsent (11.6096 0x0057EAB0): on/off the AcceptLootPermits option (its line always; SetAcceptLootPermits sends only a change), who, clear, remove NAME.
    private ChatCommandResult Consent(string[] args)
    {
        var sub = args.Length == 0 ? string.Empty : args[0].ToLowerInvariant();
        switch (sub)
        {
            case "on" or "off":
                var on = sub == "on";
                var set = SetOptionIfChanged(PlayerOptionTable.AcceptLootPermits, on, "the consent option did not change");
                return new ChatCommandResult
                {
                    Handle = set.Handle,
                    FailurePrefix = set.FailurePrefix,
                    Lines = [new ChatCommandLine(0, on ? "You can now accept corpse looting permissions from other players." : "You are no longer accepting corpse looting permissions from other players.")],
                };
            case "who":
                return Send(CommandMessage.Of(0x0217));
            case "clear":
                return Send(CommandMessage.Of(0x0216));
            case "remove":
                return args.Length < 2 || JoinArgsAsName(args[1..]).Length == 0
                    ? Lines(ChatTextTypes.SpewBox, "Please specify a person to remove from your consent list.")
                    : Send(CommandMessage.Of(0x0218, CommandField.Str(JoinArgsAsName(args[1..]))));
            default:
                return Lines(ChatTextTypes.SpewBox, "Please specify a valid consent command.");
        }
    }

    // DoPermit (11.6096 0x00579370): add NAME, remove NAME.
    private ChatCommandResult Permit(string[] args)
    {
        var sub = args.Length == 0 ? string.Empty : args[0].ToLowerInvariant();
        if (sub is not ("add" or "remove"))
        {
            return Lines(ChatTextTypes.SpewBox, "Please specify a valid permit command.");
        }

        var name = args.Length < 2 ? string.Empty : JoinArgsAsName(args[1..]);
        if (name.Length == 0)
        {
            return Lines(ChatTextTypes.SpewBox, "Please specify a person for the permit command.");
        }

        return Send(CommandMessage.Of(sub == "add" ? 0x0219u : 0x021Au, CommandField.Str(name)));
    }

    // DoPKArena (11.4186 0x005788D0) and DoPKLArena (11.6096 0x005797A0): no arguments; a player who is not PK (not PK lite) gets HandleFailureEvent(0x55F) (0x560); else the teleport.
    private ChatCommandResult PkArena(string[] args, bool lite)
    {
        if (args.Length > 0)
        {
            return Lines(ChatTextTypes.SpewBox, "Please see @help " + (lite ? "pklarena" : "pkarena") + " for more information on how to use this command.");
        }

        if (PkStatus() is { } status && (status & (lite ? 0x40 : 0x04)) == 0)
        {
            WeenieErrorText.TryFormat(lite ? 0x0560u : 0x055Fu, null, out var type, out var text);
            return Lines(type, text);
        }

        return Send(CommandMessage.Of(lite ? 0x0026u : 0x0027u), "the arena teleport was not sent");
    }

    // DoPKLite (11.4186 0x0057A490): no arguments; a player who is not NPK gets HandleFailureEvent(0x507); else EnterPkLite.
    private ChatCommandResult PkLite(string[] args)
    {
        if (args.Length > 0)
        {
            return Lines(ChatTextTypes.SpewBox, "Please see @help pklite for more information on how to use this command.");
        }

        if (PkStatus() is { } status && (status & 0x02) == 0)
        {
            WeenieErrorText.TryFormat(0x0507, null, out var type, out var text);
            return Lines(type, text);
        }

        return Send(CommandMessage.Of(0x028F));
    }

    // The player's PK status from the description (null when the description did not carry it: then ACE checks alone).
    private int? PkStatus() => State?.Invoke() is { } state && state.Self.Qualities.TryGetInt(PlayerKillerStatusProperty, out var status) ? status : null;

    // DoDie (11.6096 0x00580D60): no arguments; a yes/no question, then Suicide (DieDialogCallback 0x0057C840).
    private ChatCommandResult Die(string[] args)
    {
        if (args.Length > 0)
        {
            return Lines(ChatTextTypes.SpewBox, "Please see @help die for more information on how to use this command.");
        }

        return new ChatCommandResult
        {
            Dialog = new ChatCommandDialog(
                "Do you really want to kill your character? You may drop items and accrue a vitae penalty.",
                () => new ChatCommandResult { Handle = _actions.Suicide(ActionSource.Ui), FailurePrefix = "the suicide did not happen" }),
        };
    }

    // DoLoc (11.6096 0x0057B020): "Your location is: POSITION" in type 0, or "Not in valid cell!"; arguments are retail's line. POSITION is Position::ToString (0x005AA3E0): the cell as
    // 0x%08X, the origin's three floats in brackets, then the rotation W, X, Y, Z, each %f (six decimals). Its 100-byte buffer never cuts a real position (an origin inside a landblock and a
    // unit rotation stay under 100 characters).
    private ChatCommandResult Loc(string[] args)
    {
        if (args.Length > 0)
        {
            return Lines(ChatTextTypes.SpewBox, "Unexpected arguments to @loc");
        }

        if (State?.Invoke().Self.Position is not { } position || position.CellId == 0)
        {
            return Lines(ChatTextTypes.SpewBox, "Not in valid cell!");
        }

        var o = position.Frame.Origin;
        var q = position.Frame.Orientation;
        var text = string.Create(CultureInfo.InvariantCulture, $"0x{position.CellId:X8} [{o.X:F6} {o.Y:F6} {o.Z:F6}] {q.W:F6} {q.X:F6} {q.Y:F6} {q.Z:F6}");
        return Lines(0, "Your location is: " + text);
    }

    // DoCorpse (11.6096 0x00578FF0): the last outside death's place from the description (position 14), as LandDefs::CellidToCoordinateString writes it.
    private ChatCommandResult Corpse(string[] args)
    {
        if (State?.Invoke() is { } state && ChatStateReads.TryGetPositionCell(state.Self.Qualities, LastOutsideDeathPosition, out var corpseCell) && AcCoordinates.TryGetMapCoordinates(corpseCell, out var coordinates))
        {
            return Lines(0, "The last time you died outside, your corpse was located at (" + AcCoordinates.FormatMapCoordinates(coordinates) + ").");
        }

        return Lines(0, "We're sorry, but we have no record of your last outside corpse location.");
    }

    // DoVersion (11.6096 0x0057EEC0): any argument is retail's line alone; else "Using Turbine Chat." first when TurbineChat is on, then the client's version (Lifestone's).
    private ChatCommandResult Version(string[] args)
    {
        if (args.Length > 0)
        {
            return Lines(ChatTextTypes.SpewBox, "Unexpected arguments to @version");
        }

        var lines = new List<ChatCommandLine>();
        if (TurbineChatOn)
        {
            lines.Add(new ChatCommandLine(0, "Using Turbine Chat."));
        }

        var version = typeof(ChatCommands).Assembly.GetName().Version?.ToString() ?? "unknown";
        lines.Add(new ChatCommandLine(0, "Client version " + version + " (Lifestone's build; retail printed its own)"));
        return new ChatCommandResult { Lines = lines };
    }

    // DoClear (11.4186 0x0056E600): clears the window it was typed in, or every window with "all" (CM_UI::SendNotice_ClearChatBuffer, 11.6096 0x00479E90).
    private ChatCommandResult Clear(string[] args, uint windowId)
    {
        var all = args.Length > 0 && args[0].Equals("all", StringComparison.OrdinalIgnoreCase);
        if (Windows is not { } windows)
        {
            return Hook("s05-chat-windows-s06", "the chat windows (S06)");
        }

        windows.Clear(windowId, all);
        return new ChatCommandResult { ClientHandled = true };
    }

    // DoTitle (11.6096 0x0057B410): a floating chat's title; every line is type 0. Its test is the length with the terminator below 100, so a title holds at most 98 characters
    // although the line says 100 (kept: it is retail's limit, not a glitch of the window).
    private ChatCommandResult Title(string[] args, uint windowId)
    {
        const int MaxTitle = 98;
        var title = Join(args);
        if (windowId is 1 or 8)
        {
            return Lines(0, "This command must be issued from a popup chat window.");
        }

        if (title.Length == 0)
        {
            return Lines(0, "You must provide a new title for the window.");
        }

        if (title.Length > MaxTitle)
        {
            return Lines(0, "Window title length cannot exceed 100 characters.");
        }

        if (Windows is not { } windows)
        {
            return Hook("s05-chat-title-s06", "the floating chat's title (S06)");
        }

        return windows.SetTitle(windowId, title) ? new ChatCommandResult { ClientHandled = true } : Lines(0, "This command must be issued from a popup chat window.");
    }

    // DoLockUI (11.6096 0x00571180): any argument is the usage line in type 0x1A; else the lock flips (SetLockUI, then global message 13) and nothing is printed. A refused send is logged by the options.
    // Retail reaches a null player system here; Lifestone's shell without the lock logged TODO(s18-window-lock-layout) when it was built.
    private ChatCommandResult LockUi(string[] args)
    {
        if (args.Length > 0)
        {
            return Lines(ChatTextTypes.SpewBox, "Please use @help lockui for proper usage.");
        }

        if (UiLock is not { } locker)
        {
            return Hook("s18-window-lock-layout", "the window lock");
        }

        locker.ToggleLock();
        return new ChatCommandResult { ClientHandled = true };
    }

    /// <summary>
    /// The component categories <c>/fillcomps</c> names (<c>MagicEnumMapper::SpellComponentCategoryFromString</c>, 11.6096 0x0056F040; case-blind, singular or plural): scarab 0, herb 1, powdered gem or
    /// powder 2, alchemical substance or potion 3, talisman 4, taper 5, pea 6.
    /// </summary>
    internal static bool TryComponentCategory(string word, out int category)
    {
        category = word.ToLowerInvariant() switch
        {
            "scarab" or "scarabs" => 0,
            "herb" or "herbs" => 1,
            "powderedgem" or "powderedgems" or "powder" or "powders" => 2,
            "alchemicalsubstance" or "alchemicalsubstances" or "potion" or "potions" => 3,
            "talisman" or "talismans" => 4,
            "taper" or "tapers" => 5,
            "pea" or "peas" => 6,
            _ => -1,
        };
        return category >= 0;
    }

    // PSUtils::is_int32 (11.6096 0x0056F7F0): strtol with base 0 reads the whole word without C's range error; PStringBase::to_int32 (0x00429A50) is the same strtol.
    private static bool IsInt32(string word, out int value)
    {
        var read = Strtol(word, out var end, out var overflow);
        value = (int)Math.Clamp(read, int.MinValue, int.MaxValue);
        return end == word.Length && !overflow;
    }

    // DoFillComponents (11.6096 0x00570B20): more than two words is the usage line; none fills the buy list with every category and no price limit; "clear" (case-blind) sends retail's clear,
    // empties the book and says so; else a category word and then a number, or a number alone. A number at or below 0 is refused; a word that is neither is "Invalid component type specified."
    // A category followed by a word that is not a number fills that category with no limit. Every line is type 0x1A. The fill is the vendor window's (FillComponentList).
    private ChatCommandResult FillComps(string[] args)
    {
        if (args.Length > 2)
        {
            return Lines(ChatTextTypes.SpewBox, "Please use @help fillcomps for proper usage.");
        }

        if (args.Length == 0)
        {
            return ToVendor(IComponentChatCommands.AnyCategory, 0);
        }

        if (args[0].Equals("clear", StringComparison.OrdinalIgnoreCase))
        {
            // CM_Character::Event_SetDesiredComponentLevel(0, -1), PlayerModule::ClearDesiredCompList and CM_Magic::SendNotice_UpdateSpellComponents(2): the components page follows the book's change.
            // ACE's HandleSetDesiredComponentLevel drops wcid 0 as not a spell component, so its stored list would come back with the next login: Lifestone then sends {wcid, 0} for each row the book
            // listed, which ACE removes (an ACE-gap fill, not retail's behaviour).
            var book = State?.Invoke().Self.Spellbook;
            var listed = new uint[book?.DesiredComponentCount() ?? 0];
            for (var i = 0; i < listed.Length; i++)
            {
                listed[i] = book!.DesiredComponentAt(i).Wcid;
            }

            var clear = _actions.SetDesiredComponentLevel(0, Spellbook.ClearDesiredComponentsAmount, ActionSource.Ui);
            foreach (var wcid in listed)
            {
                _actions.SetDesiredComponentLevel(wcid, 0, ActionSource.Ui);
            }

            return new ChatCommandResult
            {
                Handle = clear,
                FailurePrefix = "the component list was not cleared",
                Lines = [new ChatCommandLine(ChatTextTypes.SpewBox, "Component list cleared.")],
            };
        }

        var named = TryComponentCategory(args[0], out var category);
        var word = named && args.Length > 1 ? args[1] : args[0];
        if (IsInt32(word, out var max))
        {
            return max <= 0 ? Lines(ChatTextTypes.SpewBox, "Please specify a value greater than 0.") : ToVendor(named ? category : IComponentChatCommands.AnyCategory, max);
        }

        return named ? ToVendor(category, 0) : Lines(ChatTextTypes.SpewBox, "Invalid component type specified.");
    }

    // CM_UI::SendNotice_FillComponentBuyList (11.6096 0x00479F90) to the vendor window, which writes its own lines; without the window (its layout lacked it, TODO(m4-vendor-window-missing)) the line says so.
    private ChatCommandResult ToVendor(int category, int maxToSpend)
    {
        if (Components is not { } vendor)
        {
            return Hook("m4-vendor-window-missing", "the vendor window");
        }

        vendor.FillComponentBuyList(category, maxToSpend);
        return new ChatCommandResult { ClientHandled = true };
    }

    // DoFriends (11.6096 0x0057C9D0): the first word, case-blind: "add" and "remove" run DoFriendsAdd and DoFriendsRemove with the rest, "online" lists the online friends, no word lists them all,
    // "old" is Proto_UI::SendFriendsCommand(0, "") (message 0xF7CD; ACE's answer is its own chat line), any other word is retail's line in type 0x1A. The words after "online" and "old" are not read.
    // The tab writes the lists' lines itself.
    private ChatCommandResult FriendsCommand(string[] args)
    {
        var sub = args.Length == 0 ? string.Empty : args[0].ToLowerInvariant();
        switch (sub)
        {
            case "add":
                return FriendsAdd(args[1..]);
            case "remove":
                return FriendsRemove(args[1..]);
            case "old":
                return new ChatCommandResult { Handle = _actions.FriendsOld(ActionSource.Ui), FailurePrefix = "the old friends command was not sent" };
            case "online" or "":
                return ToFriends(friends => friends.Display(onlineOnly: sub == "online"));
            default:
                return Lines(ChatTextTypes.SpewBox, "Invalid friends command specified.");
        }
    }

    // DoFriendsAdd (11.6096 0x00579D80): JoinArgsAsName; no name is retail's line in type 0x1A, else the AddFriend notice.
    private ChatCommandResult FriendsAdd(string[] args)
    {
        var name = JoinArgsAsName(args);
        return name.Length == 0
            ? Lines(ChatTextTypes.SpewBox, "You must specify the name of the friend you wish to add.")
            : ToFriends(friends => friends.Add(name));
    }

    // DoFriendsRemove (11.6096 0x00579E50): JoinArgsAsName; no name is retail's line in type 0x1A, "-all" (case-blind) the RemoveAllFriends notice, else the RemoveFriend notice.
    private ChatCommandResult FriendsRemove(string[] args)
    {
        var name = JoinArgsAsName(args);
        if (name.Length == 0)
        {
            return Lines(ChatTextTypes.SpewBox, "You must specify the name of the friend you wish to remove.");
        }

        return name.Equals("-all", StringComparison.OrdinalIgnoreCase) ? ToFriends(static friends => friends.RemoveAll()) : ToFriends(friends => friends.Remove(name));
    }

    // The notice reaches the friends tab, which writes its own lines; without the tab (its layout lacked the page, TODO(social-layout) logged when it was built) nothing is done and the line says so.
    private ChatCommandResult ToFriends(Action<IFriendsChatCommands> notice)
    {
        if (Friends is not { } friends)
        {
            return Hook("social-layout", "the friends tab");
        }

        notice(friends);
        return new ChatCommandResult { ClientHandled = true };
    }

    // DoEmoteList (11.6096 0x0057C900): retail prints its list of the chat poses; the text is the exe's and is not copied (TODO(g4-chat-help)).
    private static ChatCommandResult EmoteList() => new()
    {
        Lines = [new ChatCommandLine(ChatTextTypes.System, "Lifestone: retail's list of emotes (*wave*, *bow* and the rest, typed between asterisks) is not copied yet (TODO(g4-chat-help)).")],
        TodoKey = "chat:emotes",
        TodoMessage = "TODO(g4-chat-help): /emotes prints retail's emote list (DoEmoteList, 11.6096 0x0057C900); the exe's text is not copied",
    };

    private static ChatCommandResult Hook(string todo, string what) => new()
    {
        Lines = [new ChatCommandLine(ChatTextTypes.System, "Lifestone: this command needs " + what + ", which is not wired on this build (TODO(" + todo + ")); nothing was done.")],
        TodoKey = "chat:hook:" + todo,
        TodoMessage = "TODO(" + todo + "): the command's hook (" + what + ") is not wired",
    };
}
