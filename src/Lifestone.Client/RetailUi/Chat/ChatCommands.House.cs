using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.World;

namespace Lifestone.Client.RetailUi.Chat;

// S05 chat-commands (docs/retail-ui.md section 21.2): the house family, DoHouse (11.6096 0x005816E0) and its subcommands, /hslist, /hor and /hom. Closes TODO(villa-house-subcommands).
public sealed partial class ChatCommands
{
    private const string HouseHelp = "Please see @help House for more information on how to use this command";

    private ChatCommandResult House(string[] args)
    {
        if (args.Length == 0)
        {
            return Lines(ChatTextTypes.SpewBox, HouseHelp);
        }

        var rest = args[1..];
        switch (args[0].ToLowerInvariant())
        {
            case "open":
                return Send(CommandMessage.Of(0x0247, CommandField.U32(1)));
            case "close":
                return Send(CommandMessage.Of(0x0247, CommandField.U32(0)));
            case "recall" or "re":
                return HouseRecall(rest);
            case "mansion_recall" or "ma" or "alleg_recall":
                return MansionRecall(rest);
            case "storage":
                return HouseStorage(rest);
            case "guest":
                return HouseGuests(rest);
            case "boot" or "remove":
                return HouseBoot(rest);
            case "boot_all" or "remove_all":
                return Send(CommandMessage.Of(0x025F));
            case "abandon":
                // DoHouse's abandon: two yes/no questions (HouseAbandonDialogCallback_First 0x00580F50, _Second 0x0057CC60), then AbandonHouse.
                return new ChatCommandResult
                {
                    Dialog = new ChatCommandDialog(
                        "Do you really want to abandon your house? Any items in the house (on hooks or in storage) will stay with the house, and you will lose access to them.",
                        () => new ChatCommandResult
                        {
                            Dialog = new ChatCommandDialog("Are you absolutely certain you wish to abandon your house? Click yes only if you are sure!", () => Send(CommandMessage.Of(0x021F), "the abandon was not sent")),
                        }),
                };
            case "available":
                return HouseAvailable(rest);
            case "hooks" when rest.Length == 1 && rest[0].Equals("on", StringComparison.OrdinalIgnoreCase):
                return Send(CommandMessage.Of(0x0266, CommandField.U32(1)));
            case "hooks" when rest.Length == 1 && rest[0].Equals("off", StringComparison.OrdinalIgnoreCase):
                return Send(CommandMessage.Of(0x0266, CommandField.U32(0)));
            default:
                return Lines(ChatTextTypes.SpewBox, HouseHelp);
        }
    }

    // DoHouseRecall (11.6096 0x00571220): TeleToHouse (the typed action).
    private ChatCommandResult HouseRecall(string[] args) =>
        args.Length > 0 ? Lines(ChatTextTypes.SpewBox, HouseHelp) : Recall(_actions.RecallHouse(ActionSource.Ui), "the house recall did not happen", "Lifestone: you are at your house.");

    // DoMansionRecall (11.6096 0x00571280): TeleToMansion.
    private ChatCommandResult MansionRecall(string[] args) =>
        args.Length > 0 ? Lines(ChatTextTypes.SpewBox, HouseHelp) : Send(CommandMessage.Of(0x0278), "the mansion recall was not sent");

    // DoHouseAvailableList (11.6096 0x005712E0): the type by name (ACE's HouseType: cottage 1, villa 2, mansion 3, apartment 4).
    private ChatCommandResult HouseAvailable(string[] args)
    {
        uint type = args.Length != 1 ? 0u : args[0].ToLowerInvariant() switch { "cottage" => 1u, "villa" => 2u, "mansion" => 3u, "apartment" => 4u, _ => 0u };
        return type == 0 ? Lines(ChatTextTypes.SpewBox, "Please see @help hslist for more information on how to use this command") : Send(CommandMessage.Of(0x0270, CommandField.U32(type)));
    }

    // DoHouseStorage (11.6096 0x0057A330).
    private ChatCommandResult HouseStorage(string[] args)
    {
        var sub = args.Length == 0 ? string.Empty : args[0].ToLowerInvariant();
        var name = args.Length > 1 ? JoinArgsAsName(args[1..]) : string.Empty;
        return sub switch
        {
            "add" or "remove" when name.Length == 0 => Lines(ChatTextTypes.SpewBox, ActualName),
            "add" when name.Equals("-all", StringComparison.OrdinalIgnoreCase) => Send(CommandMessage.Of(0x025C)),
            "remove" when name.Equals("-all", StringComparison.OrdinalIgnoreCase) => Send(CommandMessage.Of(0x024C)),
            "add" => Send(CommandMessage.Of(0x0249, CommandField.Str(name), CommandField.U32(1))),
            "remove" => Send(CommandMessage.Of(0x0249, CommandField.Str(name), CommandField.U32(0))),
            "remove_all" => Send(CommandMessage.Of(0x024C)),
            "list" or "show" => Send(CommandMessage.Of(0x024D)),
            "add_allegiance" => Send(CommandMessage.Of(0x0268, CommandField.U32(1))),
            "remove_allegiance" => Send(CommandMessage.Of(0x0268, CommandField.U32(0))),
            _ => Lines(ChatTextTypes.SpewBox, HouseHelp),
        };
    }

    // DoHouseGuests (11.6096 0x00579F70).
    private ChatCommandResult HouseGuests(string[] args)
    {
        var sub = args.Length == 0 ? string.Empty : args[0].ToLowerInvariant();
        var name = args.Length > 1 ? JoinArgsAsName(args[1..]) : string.Empty;
        return sub switch
        {
            "add" or "remove" when name.Length == 0 => Lines(ChatTextTypes.SpewBox, "Please specify the guest's name."),
            "add" => Send(CommandMessage.Of(0x0245, CommandField.Str(name))),
            "remove" => Send(CommandMessage.Of(0x0246, CommandField.Str(name))),
            "remove_all" => Send(CommandMessage.Of(0x025E)),
            "list" or "show" => Send(CommandMessage.Of(0x024D)),
            "add_allegiance" => Send(CommandMessage.Of(0x0267, CommandField.U32(1))),
            "remove_allegiance" => Send(CommandMessage.Of(0x0267, CommandField.U32(0))),
            _ => Lines(ChatTextTypes.SpewBox, HouseHelp),
        };
    }

    // DoHouseBoot (11.6096 0x0057A740): NAME (JoinArgsAsName) or -all.
    private ChatCommandResult HouseBoot(string[] args)
    {
        var name = JoinArgsAsName(args);
        if (name.Length == 0)
        {
            return Lines(ChatTextTypes.SpewBox, HouseHelp);
        }

        return name.Equals("-all", StringComparison.OrdinalIgnoreCase) ? Send(CommandMessage.Of(0x025F)) : Send(CommandMessage.Of(0x024A, CommandField.Str(name)));
    }

    /// <summary>
    /// S05: GameEvent 0x0271 AvailableHouses as <c>ClientHousingSystem::Handle_House__Recv_AvailableHouses</c> (11.6096 0x00586BD0) prints it: "There are N KIND available." with the total the
    /// server sent, then every location received (<c>DisplayListOfCoords</c>; apartments get none), then a note when the total is above 400 (the server sends at most 400 locations).
    /// </summary>
    public static IReadOnlyList<ChatCommandLine> AvailableHousesLines(uint type, IReadOnlyList<uint> locations, int total)
    {
        ArgumentNullException.ThrowIfNull(locations);
        var kind = type switch { 1 => "cottages", 2 => "villas", 3 => "mansions", 4 => "apartments", _ => string.Empty }; // retail prints an empty kind for another type
        var lines = new List<ChatCommandLine> { new(0, "There are " + total.ToString(CultureInfo.InvariantCulture) + " " + kind + " available.") };
        if (type != 4)
        {
            foreach (var cell in locations)
            {
                lines.Add(new ChatCommandLine(0, HouseCoordinateLine(cell)));
            }

            if (total > 400)
            {
                lines.Add(new ChatCommandLine(0, "There were too many houses to display all the locations. Only the first 400 locations are displayed here."));
            }
        }

        return lines;
    }

    /// <summary>
    /// One line of <c>ClientHousingSystem::DisplayListOfCoords</c> (11.6096 0x00586AA0): five spaces, then for each axis of <c>LandDefs::gid_to_lcoord</c> the absolute value
    /// of (lcoord - 1024) x 0.1 + 0.5 with one decimal, N/E at 1024 and above and S/W below; the north-south value comes first. A cell gid_to_lcoord cannot place (retail prints whatever its
    /// variables held) is shown as its id, a Lifestone choice.
    /// </summary>
    internal static string HouseCoordinateLine(uint cell)
    {
        if (!AcCoordinates.TryGetLandCoord(cell, out var x, out var y))
        {
            return "     0x" + cell.ToString("X8", CultureInfo.InvariantCulture);
        }

        static string Axis(int lcoord) => Math.Abs(((lcoord - 1024) * 0.1) + 0.5).ToString("F1", CultureInfo.InvariantCulture);
        return "     " + Axis(y) + (y < 1024 ? "S" : "N") + ", " + Axis(x) + (x < 1024 ? "W" : "E");
    }
}
