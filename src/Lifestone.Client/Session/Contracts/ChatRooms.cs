using Lifestone.Net.Messages;

namespace Lifestone.Client.Session.Contracts;

/// <summary>
/// The TurbineChat room ids of GameEvent 0x0295 SetTurbineChatChannels (S05 chat-commands; docs/retail-ui.md section 21.2), kept as retail's <c>ChatRoomTracker</c> keeps them
/// (<c>ChatRoomTracker::UnPack</c>, 11.6096 0x005CE640; <c>Handle_Communication__Recv_ChatRoomTracker</c>, 11.6096 0x0056F2A0). ACE sends the allegiance's id (or 0), General 2, Trade 3, LFG 4,
/// Roleplay 5, Olthoi 10, the society's room (7, 8, 9 or 0), then 7, 8, 9 (<c>Player_Networking.SendTurbineChatChannels</c>, <c>Entity/TurbineChatChannel.cs</c>).
/// </summary>
public sealed class ChatRooms
{
    /// <summary>ACE's <c>ChatType</c> values the rooms carry (the chat type of a request and an event).</summary>
    public static class ChatTypes
    {
        /// <summary>Allegiance.</summary>
        public const uint Allegiance = 1;

        /// <summary>General.</summary>
        public const uint General = 2;

        /// <summary>Trade.</summary>
        public const uint Trade = 3;

        /// <summary>LFG.</summary>
        public const uint Lfg = 4;

        /// <summary>Roleplay.</summary>
        public const uint Roleplay = 5;

        /// <summary>Society.</summary>
        public const uint Society = 6;

        /// <summary>Olthoi.</summary>
        public const uint Olthoi = 10;
    }

    /// <summary>No room ids yet (before 0x0295, or after logoff).</summary>
    public static ChatRooms Unknown { get; } = new(default, known: false);

    private ChatRooms(TurbineChatChannelsEvent ids, bool known)
    {
        Ids = ids;
        IsKnown = known;
    }

    /// <summary>The rooms of a 0x0295.</summary>
    public static ChatRooms From(TurbineChatChannelsEvent ids) => new(ids, known: true);

    /// <summary>The ten ids as sent.</summary>
    public TurbineChatChannelsEvent Ids { get; }

    /// <summary>The allegiance's room id (0 for a character with no allegiance).</summary>
    public uint AllegianceRoom => Ids.Allegiance;

    /// <summary>True once a 0x0295 arrived this world entry.</summary>
    public bool IsKnown { get; }

    /// <summary>The room a chat type sends to (<c>DoTurbineChat_*</c>): 0 for an unknown type or a room the server did not give.</summary>
    public uint RoomFor(uint chatType) => chatType switch
    {
        ChatTypes.Allegiance => Ids.Allegiance,
        ChatTypes.General => Ids.General,
        ChatTypes.Trade => Ids.Trade,
        ChatTypes.Lfg => Ids.Lfg,
        ChatTypes.Roleplay => Ids.Roleplay,
        ChatTypes.Society => Ids.Society,
        ChatTypes.Olthoi => Ids.Olthoi,
        _ => 0,
    };

    /// <summary>
    /// The room's global channel name and its chat text type, as <c>ChatRoomTracker::GetChatFormat</c> (11.6096 0x005CE730) finds them: the allegiance room first, then General, Trade, LFG,
    /// Roleplay, Olthoi, the society room and the three society rooms (the names are <c>ChannelSystem</c>'s <c>*_GlobalChannelName</c> statics). False for a room the tracker does not hold.
    /// </summary>
    public bool TryDescribe(uint room, out string name, out int textType)
    {
        (name, textType) = (string.Empty, 0);
        if (!IsKnown)
        {
            return false;
        }

        var ids = Ids;
        (string, int)? hit = room == ids.Allegiance ? ("Allegiance", 18)
            : room == ids.General ? ("General", 27)
            : room == ids.Trade ? ("Trade", 28)
            : room == ids.Lfg ? ("LFG", 29)
            : room == ids.Roleplay ? ("Roleplay", 30)
            : room == ids.Olthoi ? ("Olthoi", 18)
            : room == ids.Society ? ("Society", 32)
            : room == ids.SocietyCelestialHand ? ("Celestial Hand", 32)
            : room == ids.SocietyEldrytchWeb ? ("Eldrytch Web", 32)
            : room == ids.SocietyRadiantBlood ? ("Radiant Blood", 32)
            : null;
        if (hit is not { } found)
        {
            return false;
        }

        (name, textType) = found;
        return true;
    }

    /// <summary>The global channel name of a chat type (<c>ChannelSystem::GetGlobalChannelName</c>, used by the "not listening" line).</summary>
    public static string GlobalName(uint chatType) => chatType switch
    {
        ChatTypes.Allegiance => "Allegiance",
        ChatTypes.General => "General",
        ChatTypes.Trade => "Trade",
        ChatTypes.Lfg => "LFG",
        ChatTypes.Roleplay => "Roleplay",
        ChatTypes.Society => "Society",
        7 => "Celestial Hand",
        8 => "Eldrytch Web",
        9 => "Radiant Blood",
        ChatTypes.Olthoi => "Olthoi",
        _ => string.Empty,
    };
}

/// <summary>S05: the reads of the session state the chat commands make through the contract (the retail UI names no network type).</summary>
public static class ChatStateReads
{
    /// <summary>The cell of the player's position <paramref name="positionType"/> (14: the last outside death, <c>DoCorpse</c>), or false.</summary>
    public static bool TryGetPositionCell(PlayerQualities qualities, uint positionType, out uint cell)
    {
        ArgumentNullException.ThrowIfNull(qualities);
        cell = qualities.TryGetPosition(positionType, out var position) ? position.CellId : 0;
        return cell != 0;
    }

    /// <summary>The last AvailableHouses list (GameEvent 0x0271) as its type, locations and total, or false.</summary>
    public static bool TryGetAvailableHouses(GameState state, out uint type, out IReadOnlyList<uint> locations, out int total)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.AvailableHouses is { } houses)
        {
            (type, locations, total) = (houses.Type, houses.Locations, houses.Total);
            return true;
        }

        (type, locations, total) = (0, [], 0);
        return false;
    }
}
