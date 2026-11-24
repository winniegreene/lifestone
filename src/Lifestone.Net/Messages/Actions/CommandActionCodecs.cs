using System.Collections.Frozen;
using System.Collections.Immutable;
using Lifestone.Net.Packets;
using Lifestone.Net.Wire;

namespace Lifestone.Net.Messages;

/// <summary>One field of a <see cref="CommandAction"/>: a u32 or a String16L.</summary>
public readonly record struct CommandArg
{
    private CommandArg(uint number, string? text)
    {
        Number = number;
        Text = text;
    }

    /// <summary>The u32 value (0 for a string field).</summary>
    public uint Number { get; }

    /// <summary>The string value, or null for a u32 field.</summary>
    public string? Text { get; }

    /// <summary>True for a String16L field.</summary>
    public bool IsText => Text is not null;

    /// <summary>A u32 field.</summary>
    public static CommandArg U32(uint value) => new(value, null);

    /// <summary>A u32 field from a flag (1 or 0).</summary>
    public static CommandArg Flag(bool value) => new(value ? 1u : 0u, null);

    /// <summary>A String16L field.</summary>
    public static CommandArg Str(string value) => new(0, value ?? string.Empty);

    /// <inheritdoc/>
    public override string ToString() => IsText ? "s(" + Text!.Length + ")" : "u(" + Number + ")";
}

/// <summary>
/// One of the chat commands' game actions (S05 chat-commands, docs/retail-ui.md section 21.2): an opcode of <see cref="CommandActions.Table"/> and its fields in order. Built only by the chat commands
/// (<c>ClientCommunicationSystem::Do*</c>, 11.6096 0x0056F3A0 to 0x005827F0) and the squelch tab; sent by <c>IAcSession.SendCommandAction</c>.
/// </summary>
/// <param name="Opcode">The GameAction opcode; it must be a row of <see cref="CommandActions.Table"/>.</param>
/// <param name="Args">The fields, in the row's shape.</param>
public sealed record CommandAction(uint Opcode, ImmutableArray<CommandArg> Args)
{
    /// <summary>Makes the action from its fields.</summary>
    public static CommandAction Of(uint opcode, params CommandArg[] args) => new(opcode, [.. args]);

    /// <summary>The row's name, or a hex opcode for one outside the table.</summary>
    public string Name => CommandActions.TryGet(Opcode, out var row) ? row.Name : "0x" + Opcode.ToString("X4", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The fields' shape: "u" per u32 and "s" per string, in order.</summary>
    public string Shape => string.Concat(Args.Select(static a => a.IsText ? "s" : "u"));

    /// <summary>True when the opcode is a row of the table and the fields match its shape.</summary>
    public bool IsAllowed => CommandActions.TryGet(Opcode, out var row) && row.Shape == Shape;
}

/// <summary>One allow-listed command action: its opcode, name, field shape ("u" a u32, "s" a String16L), and where the shape was read.</summary>
/// <param name="Opcode">The GameAction opcode (ACE <c>GameActionType</c>).</param>
/// <param name="Name">ACE's name for it.</param>
/// <param name="Shape">The fields in ACE's reader's order.</param>
/// <param name="Source">The ACE reader (<c>GameAction*.cs</c>) and the retail command that sends it.</param>
public readonly record struct CommandActionRow(uint Opcode, string Name, string Shape, string Source);

/// <summary>
/// The allow-list of the chat commands' game actions (S05 design 3.1). Every row's field order is ACE's reader (<c>vendor-eval/ACE/Source/ACE.Server/Network/GameAction/Actions/GameAction&lt;Name&gt;.cs</c>,
/// read field by field) and matches the retail command named in the row (cache notes, the <c>InitializeCommands</c> table). Nothing outside the table is ever written: <see cref="Write"/> refuses
/// an opcode the table lacks and fields that do not match the row's shape. Messages another window sends (swear, break, friends, fellowship, trade, the component levels) are not rows, so this path
/// never doubles another slice's typed sender.
/// </summary>
/// <remarks>
/// A string that is not the last field goes through <see cref="AsciiGuard"/> (ACE reads a client string by UTF-8 characters, so a CP1252 byte above 0x7F would shift every later field); the last
/// string stays CP1252, as Talk's text does (<c>ChatActionCodecs</c>).
/// </remarks>
public static class CommandActions
{
    /// <summary>ChatChannel {u32 channel, String16L text}: a group channel line (<c>CM_Communication::Event_ChannelBroadcast</c>, 11.6096 0x006A4E50).</summary>
    public const uint ChatChannel = 0x0147;

    /// <summary>SetSingleCharacterOption {u32 option, u32 value} (<c>CM_Character::Event_PlayerOptionChangedEvent</c>, 11.6096 0x006A2330).</summary>
    public const uint SetSingleCharacterOption = 0x0005;

    /// <summary>ModifyCharacterSquelch {u32 add, u32 guid, String16L name, u32 type}.</summary>
    public const uint ModifyCharacterSquelch = 0x0058;

    /// <summary>ModifyAccountSquelch {u32 add, String16L name}.</summary>
    public const uint ModifyAccountSquelch = 0x0059;

    /// <summary>ModifyGlobalSquelch {u32 add, u32 type}.</summary>
    public const uint ModifyGlobalSquelch = 0x005B;

    /// <summary>QueryAge {u32 target}: retail's <c>CM_Character::Event_QueryAge</c> (11.6096 0x006A2440) sends a u32 0 for a player, which is the same four bytes as the empty String16L ACE reads.</summary>
    public const uint QueryAge = 0x01C2;

    /// <summary>QueryBirth {u32 target}: retail's <c>CM_Character::Event_QueryBirth</c> (11.6096 0x006A2510); as <see cref="QueryAge"/>.</summary>
    public const uint QueryBirth = 0x01C4;

    /// <summary>The table, in opcode order.</summary>
    public static ImmutableArray<CommandActionRow> Table { get; } =
    [
        new(0x0005, "SetSingleCharacterOption", "uu", "GameActionSetSingleCharacterOption; /join, /leave, /allegiance chat, /consent on|off"),
        new(0x0026, "TeleToPklArena", "", "GameActionTeleToPklArena; DoPKLArena 0x005797A0"),
        new(0x0027, "TeleToPkArena", "", "GameActionTeleToPkArena; DoPKArena (11.4186 0x005788D0)"),
        new(0x0030, "QueryAllegianceName", "", "GameActionQueryAllegianceName; DoAllegianceName 0x00577A50"),
        new(0x0031, "ClearAllegianceName", "", "GameActionClearAllegianceName; DoAllegianceName"),
        new(0x0033, "SetAllegianceName", "s", "GameActionSetAllegianceName; DoAllegianceName"),
        new(0x003B, "SetAllegianceOfficer", "su", "GameActionSetAllegianceOfficer; DoAllegianceOfficer 0x00577420"),
        new(0x003C, "SetAllegianceOfficerTitle", "us", "GameActionSetAllegianceOfficerTitle; DoAllegianceOfficerTitle 0x005777E0"),
        new(0x003D, "ListAllegianceOfficerTitles", "", "GameActionListAllegianceOfficerTitles; DoAllegianceOfficerTitle"),
        new(0x003E, "ClearAllegianceOfficerTitles", "", "GameActionClearAllegianceOfficerTitles; DoAllegianceOfficerTitle"),
        new(0x003F, "DoAllegianceLockAction", "u", "GameActionDoAllegianceLockAction; DoAllegianceLock 0x00577C40"),
        new(0x0040, "SetAllegianceApprovedVassal", "s", "GameActionSetAllegianceApprovedVassal; DoAllegianceLock bypass"),
        new(0x0041, "AllegianceChatGag", "su", "GameActionAllegianceChatGag; DoAllegianceChat 0x00576A80"),
        new(0x0042, "DoAllegianceHouseAction", "u", "GameActionDoAllegianceHouseAction; DoAllegianceHouse 0x0056FD40"),
        new(0x0058, "ModifyCharacterSquelch", "uusu", "GameActionModifyCharacterSquelch; ProcessSquelchArgs 0x0057AA00, gmSquelchUI"),
        new(0x0059, "ModifyAccountSquelch", "us", "GameActionModifyAccountSquelch; ProcessSquelchArgs, gmSquelchUI"),
        new(0x005B, "ModifyGlobalSquelch", "uu", "GameActionModifyGlobalSquelch; PerformGlobalSquelchMod 0x0057D0A0, DoChatToggle 0x005708A0, DoNoTell (11.4186 0x0056FBD0)"),
        new(0x0145, "AddChannel", "u", "GameActionAddChannel; DoChannelOn 0x0057AA80"),
        new(0x0146, "RemoveChannel", "u", "GameActionRemoveChannel; DoChannelOff 0x0057AB50"),
        new(0x0147, "ChatChannel", "us", "GameActionChatChannel; DoChannelCommand 0x00578270, the talk focus"),
        new(0x0148, "ListChannels", "u", "GameActionChannelList; DoChannelList (11.4186 0x0057A9B0)"),
        new(0x0149, "IndexChannels", "", "GameActionChannelIndex; DoChannelIndex 0x0056F3F0"),
        new(0x01C2, "QueryAge", "u", "GameActionQueryAge (reads a String16L: an empty one is the same 4 bytes); DoAge 0x0057D370"),
        new(0x01C4, "QueryBirth", "u", "GameActionQueryBirth (as QueryAge); DoBirth 0x0056F3A0"),
        new(0x01E1, "SoulEmote", "s", "GameActionSoulEmote; ClientCommunicationSystem::Pose 0x00581190"),
        new(0x0216, "ClearPlayerConsentList", "", "GameActionClearPlayerConsentList; DoConsent 0x0057EAB0"),
        new(0x0217, "DisplayPlayerConsentList", "", "GameActionDisplayPlayerConsentList; DoConsent"),
        new(0x0218, "RemoveFromPlayerConsentList", "s", "GameActionRemoveFromPlayerConsentList; DoConsent"),
        new(0x0219, "AddPlayerPermission", "s", "GameActionAddPlayerPermission; DoPermit 0x00579370"),
        new(0x021A, "RemovePlayerPermission", "s", "GameActionRemovePlayerPermission; DoPermit"),
        new(0x021F, "AbandonHouse", "", "GameActionAbandonHouse; HouseAbandonDialogCallback_Second 0x0057CC60"),
        new(0x0245, "AddPermanentGuest", "s", "GameActionAddPermanentGuest; DoHouseGuests 0x00579F70"),
        new(0x0246, "RemovePermanentGuest", "s", "GameActionRemovePermanentGuest; DoHouseGuests"),
        new(0x0247, "SetOpenHouseStatus", "u", "GameActionSetOpenHouseStatus; DoHouse 0x005816E0"),
        new(0x0249, "ChangeStoragePermission", "su", "GameActionChangeStoragePermission; DoHouseStorage 0x0057A330"),
        new(0x024A, "BootSpecificHouseGuest", "s", "GameActionBootSpecificHouseGuest; DoHouseBoot 0x0057A740"),
        new(0x024C, "RemoveAllStoragePermission", "", "GameActionRemoveAllStoragePermission; DoHouseStorage"),
        new(0x024D, "RequestFullGuestList", "", "GameActionRequestFullGuestList; DoHouseGuests, DoHouseStorage"),
        new(0x0254, "SetMotd", "s", "GameActionSetMotd; DoMotd 0x00577F20"),
        new(0x0255, "QueryMotd", "", "GameActionQueryMotd; DoMotd"),
        new(0x0256, "ClearMotd", "", "GameActionClearMotd; DoMotd"),
        new(0x025C, "AddAllStoragePermission", "", "GameActionAddAllStoragePermission; DoHouseStorage"),
        new(0x025E, "RemoveAllPermanentGuests", "", "GameActionRemoveAllPermanentGuests; DoHouseGuests"),
        new(0x025F, "BootEveryone", "", "GameActionBootEveryone; DoHouseBoot"),
        new(0x0266, "SetHooksVisibility", "u", "GameActionSetHooksVisibility; DoHouse"),
        new(0x0267, "ModifyAllegianceGuestPermission", "u", "GameActionModifyAllegianceGuestPermission; DoHouseGuests"),
        new(0x0268, "ModifyAllegianceStoragePermission", "u", "GameActionModifyAllegianceStoragePermission; DoHouseStorage"),
        new(0x0270, "ListAvailableHouses", "u", "GameActionListAvailableHouses; DoHouseAvailableList 0x005712E0"),
        new(0x0277, "BreakAllegianceBoot", "su", "GameActionBreakAllegianceBoot; DoAllegianceBoot 0x0057BCC0"),
        new(0x0278, "TeleToMansion", "", "GameActionTeleToMansion; DoMansionRecall 0x00571280"),
        new(0x027B, "AllegianceInfoRequest", "s", "GameActionAllegianceInfoRequest; DoAllegianceInfo 0x00577330"),
        new(0x028F, "EnterPkLite", "", "GameActionEnterPkLite; DoPKLite (11.4186 0x0057A490)"),
        new(0x02A0, "AllegianceChatBoot", "ss", "GameActionAllegianceChatBoot; DoAllegianceChat"),
        new(0x02A1, "AddAllegianceBan", "s", "GameActionAddAllegianceBan; DoAllegianceBan 0x00577070"),
        new(0x02A2, "RemoveAllegianceBan", "s", "GameActionRemoveAllegianceBan; DoAllegianceBan"),
        new(0x02A3, "ListAllegianceBans", "", "GameActionListAllegianceBans; DoAllegianceBan"),
        new(0x02A5, "RemoveAllegianceOfficer", "s", "GameActionRemoveAllegianceOfficer; DoAllegianceOfficer"),
        new(0x02A6, "ListAllegianceOfficers", "", "GameActionListAllegianceOfficers; DoAllegianceOfficer"),
        new(0x02A7, "ClearAllegianceOfficers", "", "GameActionClearAllegianceOfficers; DoAllegianceOfficer"),
        new(0x02AB, "RecallAllegianceHometown", "", "GameActionRecallAllegianceHometown; DoAllegianceHometown 0x0056FCE0"),
    ];

    private static readonly FrozenDictionary<uint, CommandActionRow> ByOpcode = Table.ToFrozenDictionary(static r => r.Opcode);

    /// <summary>The row of <paramref name="opcode"/>, if the table has one.</summary>
    public static bool TryGet(uint opcode, out CommandActionRow row) => ByOpcode.TryGetValue(opcode, out row);

    /// <summary>Why <paramref name="action"/> may not be sent, or null when it may (a row of the table, the row's shape, ASCII in every string but the last, each string fits a String16L).</summary>
    public static string? Problem(CommandAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (!TryGet(action.Opcode, out var row))
        {
            return "GameAction 0x" + action.Opcode.ToString("X4", System.Globalization.CultureInfo.InvariantCulture) + " is not a chat command action";
        }

        if (row.Shape != action.Shape)
        {
            return row.Name + " takes fields '" + row.Shape + "', not '" + action.Shape + "'";
        }

        var last = action.Args.Length - 1;
        for (var i = 0; i <= last; i++)
        {
            var arg = action.Args[i];
            if (!arg.IsText)
            {
                continue;
            }

            if (i != last && !AsciiGuard.IsAscii(arg.Text))
            {
                return row.Name + " field " + (i + 1) + " must be ASCII (another field follows it)";
            }

            try
            {
                _ = PacketWriter.String16LSize(arg.Text, row.Name);
            }
            catch (ArgumentException)
            {
                return row.Name + " field " + (i + 1) + " has a character with no CP1252 byte or is too long";
            }
        }

        return null;
    }

    /// <summary>Writes F7B1 {<paramref name="sequence"/>, opcode, fields} for an allowed <paramref name="action"/>.</summary>
    /// <exception cref="ArgumentException"><see cref="Problem"/> named a reason; nothing is written.</exception>
    internal static void Write(PacketWriter writer, uint sequence, CommandAction action)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (Problem(action) is { } problem)
        {
            throw new ArgumentException(problem, nameof(action));
        }

        GameActionEnvelope.WriteHeader(writer, sequence, action.Opcode);
        foreach (var arg in action.Args)
        {
            if (arg.IsText)
            {
                writer.WriteString16L(arg.Text.AsSpan(), "command action text");
            }
            else
            {
                writer.WriteUInt32(arg.Number);
            }
        }
    }
}
