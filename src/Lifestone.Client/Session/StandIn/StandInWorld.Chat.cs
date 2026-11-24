using System.Collections.Immutable;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.State;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Session;
using Lifestone.Net.Types;

namespace Lifestone.Client.Session.StandIn;

// S05 chat-commands (docs/retail-ui.md section 21.2): the stand-in answers the chat commands as ACE answers them for its character (no allegiance, no fellowship, no house, no society, not an Olthoi),
// so the chat's play checks run offline. Every answer is ACE's (the handler named on each); the names it finds are its one registry's (FindPlayerByName), whose other accounts are placeholders
// (KnownName, and the fellow once it has invited the player).
internal sealed partial class StandInWorld
{
    /// <summary>The one character of another account the stand-in's server knows (a placeholder name and id; ACE would find any character of the shard).</summary>
    internal const string KnownName = "Lifestone Tools";

    /// <summary>The placeholder id of <see cref="KnownName"/> (not <see cref="PlaceholderFellowGuid"/>: they are two characters).</summary>
    internal const uint KnownGuid = 0x50000F02;

    // ACE's ChatMessageType.Broadcast: the type of SquelchManager's and QueryBirth's lines.
    private const int ChatBroadcast = 0;

    private readonly Dictionary<uint, (string Name, uint Mask)> _squelched = [];
    private readonly Dictionary<uint, string> _accountSquelched = [];
    private uint _globalSquelch;

    /// <summary>The ten TurbineChat ids the stand-in sends after the description: ACE's for a character with no allegiance and no society (<c>Player_Networking.SendTurbineChatChannels</c>).</summary>
    internal static TurbineChatChannelsEvent StandInRooms { get; } = new(0, 2, 3, 4, 5, 10, 0, 7, 8, 9);

    /// <summary>The TurbineChat lines the player sent (room, text).</summary>
    internal List<(uint Room, string Text)> TurbineLines { get; } = [];

    /// <summary>Sends GameEvent 0x0295 at the world entry (<see cref="StandInVisit"/> calls it right after the description).</summary>
    internal static void SendRooms(IAcSessionSink sink, uint self) =>
        sink.OnTurbineChatChannels(Context(sink), new GameEventHeader(self, 0, GameEventTypes.SetTurbineChatChannels), StandInRooms);

    /// <summary>One allow-listed chat command message (<see cref="CommandActions.Table"/>), answered as ACE answers it; a row the stand-in has no answer for is refused (the Action API reports it).</summary>
    internal OutboundTicket CommandAction(CommandAction action)
    {
        var args = action.Args;
        switch (action.Opcode)
        {
            case CommandActions.SetSingleCharacterOption:
                SetSingleCharacterOption(args[0].Number, args[1].Number != 0); // the same message as IAcSession.SendSetSingleCharacterOption (StandInWorld.Options.cs)
                break;
            case CommandActions.ChatChannel:
                ChatChannel(args[0].Number);
                break;
            case CommandActions.ModifyCharacterSquelch:
                SquelchCharacter(args[0].Number != 0, args[1].Number, args[2].Text!, args[3].Number);
                break;
            case CommandActions.ModifyAccountSquelch:
                SquelchAccount(args[0].Number != 0, args[1].Text!);
                break;
            case CommandActions.ModifyGlobalSquelch:
                SquelchGlobal(args[0].Number != 0, args[1].Number);
                break;
            case CommandActions.QueryAge:
                // GameActionQueryAge: CalculateAgeMessage(Player.Age); the stand-in's age is the session's time (a placeholder: the stand-in character has no age property).
                var age = AgeText((int)_reducer.Clock.Now);
                Later(sink =>
                {
                    AnswerLog.Add("01C3");
                    sink.OnQueryAgeResponse(Context(sink), Header(GameEventTypes.QueryAgeResponse), new QueryAgeResponseEvent(string.Empty, age));
                });
                break;
            case CommandActions.QueryBirth:
                // GameActionQueryBirth: "You were born on {M/d/yyyy h:mm:ss tt}."; the stand-in's birth is the session's start (a placeholder).
                var born = _reducer.Clock.Time.GetLocalNow().AddSeconds(-_reducer.Clock.Now).ToString("M/d/yyyy h:mm:ss tt", System.Globalization.CultureInfo.InvariantCulture);
                Line("You were born on " + born + ".");
                break;
            case 0x01E1:
                SoulEmote(args[0].Text!);
                break;
            case 0x0217:
                // GameActionDisplayPlayerConsentList with an empty list: Player_Death.HandleActionDisplayPlayerConsentList's line.
                Line("You do not have permission to loot anyone's corpse.");
                break;
            case 0x027B:
                // GameActionAllegianceInfoRequest: HandleActionAllegianceInfoRequest's answers over the scripted allegiance (StandInWorld.Allegiance.cs).
                var target = args[0].Text!;
                Later(sink => AnswerAllegianceInfo(sink, target));
                break;
            case >= 0x0030 and <= 0x0042 or 0x0277 or >= 0x02A0 and <= 0x02AB or 0x0254 or 0x0255 or 0x0256:
                Error(0x0414); // the allegiance rows: WeenieError YouAreNotInAllegiance (Player_Allegiance)
                break;
            case 0x021F or >= 0x0245 and <= 0x025F or 0x0266 or 0x0267 or 0x0268 or 0x0278:
                Error(0x047F); // the house rows: WeenieError YouMustOwnHouseToUseCommand (Player_House)
                break;
            default:
                throw new NotSupportedException("the offline stand-in does not answer " + action.Name);
        }

        return Ticket();
    }

    // Player.HandleActionSoulEmote (Player.cs 834): GameMessageSoulEmote 0x01E2 {guid, name, text} to every player in range, the sender included (EnqueueBroadcast).
    private void SoulEmote(string text)
    {
        var self = _reducer.State.Self;
        Later(sink =>
        {
            AnswerLog.Add("01E2");
            sink.OnEmote(Context(sink), new EmoteMsg(self.Guid, self.Name ?? "You", text, true));
        });
    }

    /// <summary>A character ACE's <c>PlayerManager</c> knows, as the stand-in holds it: its id, its name, whether it is on the player's own account and whether it is online.</summary>
    internal readonly record struct KnownPlayer(uint Guid, string Name, bool OwnAccount, bool Online);

    /// <summary>
    /// <c>PlayerManager.FindByName</c>: the one registry <c>HandleActionAddFriend</c> and <c>SquelchManager</c> both read, matched case-blind after the leading '+' signs. The stand-in's shard is the
    /// player, the character list's other entries (the player's own account, offline; a purged one is gone), <see cref="KnownName"/> (another account, offline) and, from its invitation on,
    /// the placeholder fellow (another account, online: it leads the fellowship it asks the player into). Null when no character has the name.
    /// </summary>
    internal KnownPlayer? FindPlayerByName(string name)
    {
        var key = name.TrimStart('+');
        foreach (var player in KnownPlayers())
        {
            if (string.Equals(player.Name, key, StringComparison.OrdinalIgnoreCase))
            {
                return player;
            }
        }

        return null;
    }

    /// <summary><c>PlayerManager.FindByGuid</c> over the same registry as <see cref="FindPlayerByName"/>.</summary>
    internal KnownPlayer? FindPlayerByGuid(uint guid)
    {
        foreach (var player in KnownPlayers())
        {
            if (player.Guid == guid)
            {
                return player;
            }
        }

        return null;
    }

    private IEnumerable<KnownPlayer> KnownPlayers()
    {
        var self = _reducer.State.Self;
        if (self.Name is { Length: > 0 } own)
        {
            yield return new KnownPlayer(self.Guid, own, true, true);
        }

        foreach (var character in _reducer.State.Characters.Entries)
        {
            if (character.Guid != self.Guid && !_purged.Contains(character.Guid))
            {
                yield return new KnownPlayer(character.Guid, character.Name, true, false);
            }
        }

        yield return new KnownPlayer(KnownGuid, KnownName, false, false);
        if (_fellowInvited)
        {
            yield return new KnownPlayer(PlaceholderFellowGuid, FellowName, false, true);
        }
    }

    /// <summary>The old friends command 0xF7CD: ACE's <c>FriendsOldHandler</c> answers one Broadcast system line and reads nothing of the message.</summary>
    internal OutboundTicket FriendsOld()
    {
        Line("That command is not used in the emulator.");
        return Ticket();
    }

    /// <summary>A TurbineChat request: the room's line back to the player when it listens (ACE sends the event to every listener, the sender included), then the response with the context id.</summary>
    internal OutboundTicket TurbineChat(uint contextId, uint room, string text)
    {
        TurbineLines.Add((room, text));
        var self = _reducer.State.Self;
        var listens = room switch
        {
            2 => Hears(PlayerOptionTable.HearGeneralChat),
            3 => Hears(PlayerOptionTable.HearTradeChat),
            4 => Hears(PlayerOptionTable.HearLFGChat),
            5 => Hears(PlayerOptionTable.HearRoleplayChat),
            _ => false,
        };
        Later(sink =>
        {
            if (listens)
            {
                AnswerLog.Add("F7DE-event");
                sink.OnTurbineChat(Context(sink), new TurbineChatMsg(TurbineChatBlobTypes.Event, room, self.Name ?? "You", text, self.Guid, 0, AceChatType(room), 0));
            }

            AnswerLog.Add("F7DE-response");
            sink.OnTurbineChat(Context(sink), new TurbineChatMsg(TurbineChatBlobTypes.Response, 0, string.Empty, string.Empty, 0, 0, 0, contextId));
        });
        return Ticket();
    }

    // TurbineChatHandler, SENDTOROOMBYID: the event's chat type from the room id.
    private static uint AceChatType(uint room) => room switch
    {
        1 or > 10 => 1,
        10 => 10,
        >= 6 => 6,
        _ => room,
    };

    private bool Hears(PlayerOptionDef option)
    {
        var words = StoredOptions ?? _reducer.LocalResponder?.StoredOptions ?? (_reducer.State.Self.Qualities.ServerOptions1, _reducer.State.Self.Qualities.ServerOptions2);
        return ((option.Word == 1 ? words.One : words.Two) & option.Mask) != 0;
    }

    // GameActionSetSingleCharacterOption's listen options: ACE joins or leaves the room with WeenieErrorWithString 0x051B or 0x051C (Player_Networking.JoinTurbineChatChannel /
    // LeaveTurbineChatChannel), sent even when the option was already so.
    private void AnswerListenOption(uint option, bool value)
    {
        var def = PlayerOptionTable.ById(option);
        var channel = def == PlayerOptionTable.HearGeneralChat ? "General"
            : def == PlayerOptionTable.HearTradeChat ? "Trade"
            : def == PlayerOptionTable.HearLFGChat ? "LFG"
            : def == PlayerOptionTable.HearRoleplayChat ? "Roleplay"
            : null; // allegiance and society: the stand-in has neither, so ACE joins nothing
        if (channel is not null)
        {
            var code = value ? 0x051Bu : 0x051Cu;
            Later(sink =>
            {
                AnswerLog.Add(code.ToString("X4", System.Globalization.CultureInfo.InvariantCulture));
                sink.OnWeenieError(Context(sink), Header(0x028B), new WeenieErrorEvent(code, channel));
            });
        }
    }

    // GameActionChatChannel for a character with no fellowship and no allegiance: the Help channel's server line (case Channel.Help), 0x050F for the fellowship, 0x0414 for
    // the allegiance channels, 0x0423 for the rest.
    private void ChatChannel(uint channel)
    {
        if (channel == Lifestone.Client.RetailUi.Panels.SupportPageRules.HelpChannel)
        {
            Later(HelpChannelAnswer);
            return;
        }

        Error(channel switch
        {
            0x800 => 0x050Fu,
            0x1000 or 0x2000 or 0x4000 or 0x01000000 or 0x02000000 => 0x0414u,
            _ => 0x0423u,
        });
    }

    // SquelchMask.Combined (ACE.Entity/Enum/SquelchMask.cs): every legal channel's bit; Add turns it into AllChannels and Remove starts from it.
    private const uint CombinedMask = 0x4 | 0x8 | 0x40 | 0x80 | 0x1000 | 0x10000 | 0x20000 | 0x40000 | 0x80000 | 0x200000 | 0x400000 | 0x800000 | 0x1000000 | 0x2000000;

    // ChatMessageType's name as ACE prints it in its squelch lines (the enum's names: "OutgoingTell" for 4, "AllChannels" for 1, the categories without their '_' for the rest).
    private static string AceTypeName(uint type) => type switch
    {
        1 => "AllChannels",
        4 => "OutgoingTell",
        _ => SquelchCategories.NameOf(type).Replace("_", string.Empty, StringComparison.Ordinal),
    };

    // SquelchMaskExtensions.ToMask, Add and Remove.
    private static uint ToMask(uint type) => type == 1 ? uint.MaxValue : 1u << (int)Math.Min(type, 31);

    private static uint AddMask(uint a, uint b)
    {
        if (a == uint.MaxValue || b == uint.MaxValue)
        {
            return uint.MaxValue;
        }

        var result = a | b;
        return result == CombinedMask ? uint.MaxValue : result;
    }

    private static uint RemoveMask(uint a, uint b)
    {
        if (b == uint.MaxValue)
        {
            return 0;
        }

        var result = (a == uint.MaxValue ? CombinedMask : a) & ~b;
        return result == CombinedMask ? uint.MaxValue : result;
    }

    // SquelchManager.HandleActionModifyCharacterSquelch: by id, else by name, both through the one registry (FindPlayerByGuid, FindPlayerByName). A found player always gets the DB back, whatever
    // the line said.
    private void SquelchCharacter(bool squelch, uint guid, string name, uint type)
    {
        if (type != 1 && !SquelchState.IsLegalType(type))
        {
            Line(AceTypeName(type) + " is not a legal squelch channel");
            return;
        }

        KnownPlayer target;
        if (guid != 0)
        {
            if (FindPlayerByGuid(guid) is not { } byGuid)
            {
                Line("Couldn't find player to squelch.");
                return;
            }

            target = byGuid;
        }
        else
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return; // ACE ignores a blank name
            }

            if (FindPlayerByName(name) is not { } byName)
            {
                Line(name + " not found.");
                return;
            }

            target = byName;
        }

        if (target.Guid == _reducer.State.Self.Guid)
        {
            Line("You can't squelch yourself!");
            return;
        }

        if (squelch)
        {
            SquelchOne(target, type);
        }
        else
        {
            UnsquelchOne(target, type);
        }

        SendSquelchDb();
    }

    // SquelchManager.SquelchCharacter.
    private void SquelchOne(KnownPlayer target, uint type)
    {
        var channel = type == 1 ? string.Empty : " on the " + AceTypeName(type) + " channel";
        var mask = ToMask(type);
        if (_squelched.TryGetValue(target.Guid, out var existing))
        {
            mask = AddMask(existing.Mask, mask);
            if (mask == existing.Mask)
            {
                Line(target.Name + " is already squelched" + channel + ".");
                return;
            }
        }

        _squelched[target.Guid] = (target.Name, mask);
        Line(target.Name + " has been squelched" + channel + ".");
    }

    // SquelchManager.UnsquelchCharacter.
    private void UnsquelchOne(KnownPlayer target, uint type)
    {
        if (!_squelched.TryGetValue(target.Guid, out var existing))
        {
            Line(target.Name + " is not squelched.");
            return;
        }

        if (type == 1)
        {
            _squelched.Remove(target.Guid);
            Line(target.Name + " has been unsquelched.");
            return;
        }

        var remove = ToMask(type);
        if ((existing.Mask & remove) != remove)
        {
            Line(target.Name + " is not squelched on the " + AceTypeName(type) + " channel.");
            return;
        }

        var left = RemoveMask(existing.Mask, remove);
        if (left == 0)
        {
            _squelched.Remove(target.Guid);
        }
        else
        {
            _squelched[target.Guid] = (existing.Name, left);
        }

        Line(target.Name + " has been unsquelched on the " + AceTypeName(type) + " channel.");
    }

    // SquelchManager.HandleActionModifyAccountSquelch: the name through the one registry; a character of the player's own account is "You can't squelch yourself!".
    private void SquelchAccount(bool squelch, string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return; // ACE ignores a blank name
        }

        if (FindPlayerByName(name) is not { } target)
        {
            Line(name + " not found.");
            return;
        }

        if (target.OwnAccount)
        {
            Line("You can't squelch yourself!");
            return;
        }

        if (squelch == _accountSquelched.ContainsKey(target.Guid))
        {
            Line(target.Name + "'s account is " + (squelch ? "already" : "not") + " squelched.");
            return;
        }

        if (squelch)
        {
            _accountSquelched[target.Guid] = target.Name;
        }
        else
        {
            _accountSquelched.Remove(target.Guid);
        }

        Line(target.Name + "'s account has been " + (squelch ? "squelched." : "unsquelched."));
        SendSquelchDb();
    }

    // SquelchManager.HandleActionModifyGlobalSquelch: "The X channel has been squelched." / "... is already squelched." (ToMask, Add and Remove: type 1 is AllChannels).
    private void SquelchGlobal(bool squelch, uint type)
    {
        var mask = ToMask(type);
        var next = squelch ? AddMask(_globalSquelch, mask) : RemoveMask(_globalSquelch, mask);
        var op = squelch ? "squelch" : "unsquelch";
        var name = AceTypeName(type);
        if (next == _globalSquelch)
        {
            Line("The " + name + " channel is already " + op + "ed.");
            return;
        }

        _globalSquelch = next;
        Line("The " + name + " channel has been " + op + "ed.");
        SendSquelchDb();
    }

    // GameEventSetSquelchDB: the accounts hash empty, the characters (SquelchDB.CharactersPlus: an account squelch flags the character's entry, or adds one of AllChannels), each mask four
    // times (SquelchInfo), and the globals' one word.
    private void SendSquelchDb()
    {
        var entries = _squelched.ToDictionary(static p => p.Key, static p => (p.Value.Name, p.Value.Mask, Account: false));
        foreach (var (guid, name) in _accountSquelched)
        {
            entries[guid] = entries.TryGetValue(guid, out var existing) ? existing with { Account = true } : (name, uint.MaxValue, true);
        }

        var characters = ImmutableArray.CreateBuilder<(uint, SquelchInfoWire)>();
        foreach (var (guid, (name, mask, account)) in entries.OrderBy(static p => p.Key))
        {
            characters.Add((guid, new SquelchInfoWire([mask, mask, mask, mask], name, account)));
        }

        var db = new SquelchDbEvent([], characters.ToImmutable(), new SquelchInfoWire(_globalSquelch == 0 ? [] : [_globalSquelch], string.Empty, false));
        Later(sink =>
        {
            AnswerLog.Add("01F4");
            sink.OnSetSquelchDb(Context(sink), Header(GameEventTypes.SetSquelchDb), db);
        });
    }

    private void Line(string text) => Later(sink =>
    {
        AnswerLog.Add("F7E0");
        sink.OnServerMessage(Context(sink), new ServerMessageMsg(text, ChatBroadcast));
    });

    private void Error(uint code) => Later(sink =>
    {
        AnswerLog.Add("028A-" + code.ToString("X4", System.Globalization.CultureInfo.InvariantCulture));
        sink.OnWeenieError(Context(sink), Header(0x028A), new WeenieErrorEvent(code, null));
    });

    // GameActionQueryAge.CalculateAgeMessage: years, months (30 days), weeks, days, hours, minutes, seconds, each left out when 0.
    internal static string AgeText(int seconds)
    {
        var pieces = new List<string>();
        foreach (var (size, unit) in new (int, string)[] { (31536000, "y"), (2592000, "mo"), (604800, "w"), (86400, "d"), (3600, "h"), (60, "m"), (1, "s") })
        {
            if (seconds >= size)
            {
                pieces.Add((seconds / size).ToString(System.Globalization.CultureInfo.InvariantCulture) + unit);
                seconds %= size;
            }
        }

        return string.Join(' ', pieces);
    }
}
