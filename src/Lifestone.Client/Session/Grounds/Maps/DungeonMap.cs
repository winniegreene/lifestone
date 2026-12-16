using System.Numerics;

namespace Lifestone.Client.Session.Grounds.Maps;

/// <summary>
/// One dungeon as the bot reads it (M7 head start, docs/dungeon-maps.md): the rooms a player reaches from an entry portal's arrival, the ways between them, where creatures spawn, the ways in and out, and the
/// best places to fight from, ranked, with the facts behind each rank. Derived from the dats and the pinned world SQL on the machine that runs the converter; kept in <c>cache/dungeons/</c>, never committed.
/// </summary>
/// <param name="Header">What the file is and what made it.</param>
/// <param name="BestSpots">The best places to fight from, best first (<c>SpotRanking</c>); empty until a ranking ran.</param>
/// <param name="Parts">The dungeon's parts: the first is where its entries arrive; each other is reached only through a portal inside the dungeon (<see cref="DungeonSplit"/>).</param>
/// <param name="Storeys">The dungeon's storeys, highest first, part by part.</param>
/// <param name="Rooms">Every room the arrival reaches, in cell-id order.</param>
/// <param name="Ways">Every way between two rooms of <see cref="Rooms"/> the room graph walks, in the order the graph expands them.</param>
/// <param name="Closed">The portals between rooms the room graph does not walk, with the cause.</param>
/// <param name="Entries">The portals that put a player into the dungeon.</param>
/// <param name="Exits">The portals in the dungeon that lead out of it.</param>
/// <param name="Inner">The portals in the dungeon that lead to another place in it (between its parts, or within one).</param>
/// <param name="Generators">The generators placed in the dungeon's rooms.</param>
/// <param name="Slots">The creatures the generators place, one slot each.</param>
/// <param name="Candidates">The places a fight could be stood at, with their facts (<c>SpotFacts</c>); the ranking reads these.</param>
/// <param name="Notes">What the converter could not settle, each a named TODO.</param>
/// <param name="Objects">The doors, levers, pressure plates and hot spots placed in the dungeon's rooms, or null when none were read.</param>
/// <param name="ArrivalWakes">The slots whose creatures notice her where the arrival puts her, or null when not read (<c>SpotFacts</c>).</param>
/// <param name="ArrivalReaches">Of those and the friends they alert, the slots whose creature reaches her there, or null when not read.</param>
/// <param name="Legs">The walks inside a room that a straight step would take through a pressure plate's wall, as the runner's plan walks them (<see cref="MapLeg"/>), or null when not read. Every other leg in a room is straight.</param>
public sealed record DungeonMap(
    DungeonMapHeader Header,
    IReadOnlyList<MapSpot> BestSpots,
    IReadOnlyList<MapPart> Parts,
    IReadOnlyList<MapStorey> Storeys,
    IReadOnlyList<MapRoom> Rooms,
    IReadOnlyList<MapWay> Ways,
    IReadOnlyList<MapClosed> Closed,
    IReadOnlyList<MapPortal> Entries,
    IReadOnlyList<MapPortal> Exits,
    IReadOnlyList<MapPortal> Inner,
    IReadOnlyList<MapGenerator> Generators,
    IReadOnlyList<MapSlot> Slots,
    IReadOnlyList<MapCandidate> Candidates,
    IReadOnlyList<string> Notes,
    IReadOnlyList<MapObject>? Objects = null,
    IReadOnlyList<int>? ArrivalWakes = null,
    IReadOnlyList<MapLeg>? Legs = null,
    IReadOnlyList<int>? ArrivalReaches = null);

/// <summary>A walk inside a room between where a way puts her and where the next way starts, which a straight step would take through a pressure plate's wall (<c>RoomGraph.RoomLegMetres</c>).</summary>
/// <param name="In">The way that put her in the room, by its index in <see cref="DungeonMap.Ways"/>: -1 for the arrival, -2 - k for the k-th portal of <see cref="DungeonMap.Inner"/> (its destination).</param>
/// <param name="Out">The way she leaves the room by, by its index in <see cref="DungeonMap.Ways"/>.</param>
/// <param name="Metres">The metres of the plan's way round inside the room, or null when a wall meets every one (the walk does not take that pair).</param>
public sealed record MapLeg(int In, int Out, float? Metres);

/// <summary>A placed object that acts on a player or a way: a door, a lever (ACE's Switch), a pressure plate or a hot spot (WeenieType 19, 26, 24, 13: ACE.Entity/Enum/WeenieType.cs @95ef426d).</summary>
/// <param name="Kind">door, lever, plate or hotspot.</param>
/// <param name="Guid">The landblock_instance guid.</param>
/// <param name="Wcid">Its weenie class.</param>
/// <param name="Name">Its name.</param>
/// <param name="Cell">Its cell.</param>
/// <param name="Point">Its point.</param>
/// <param name="Links">The guids it is linked to (landblock_instance_link: a lever's door), empty for none.</param>
/// <param name="Setup">Its Setup (PropertyDataId 1), 0 when the data has none.</param>
/// <param name="Scale">Its DefaultScale (PropertyFloat 39), 1 when the data has none.</param>
/// <param name="StandsIn">For a lever whose own cell is no cell of the map: the map's cell a body placed at its point stands in (a floor whose polygons the cell below holds), else null (docs/dungeon-maps.md, "Levers").</param>
public sealed record MapObject(string Kind, uint Guid, uint Wcid, string Name, uint Cell, Vector3 Point, IReadOnlyList<uint> Links, uint Setup = 0, float Scale = 1f, uint? StandsIn = null)
{
    /// <summary>The cell a walk to it ends in: <see cref="StandsIn"/> when it has one, else its own.</summary>
    public uint WalkCell => StandsIn ?? Cell;
}

/// <summary>What a dungeon file is and what made it.</summary>
/// <param name="Key">The file's key: the entry's name as a slug and the arrival's landblock (<c>tusker-burrow-5748</c>).</param>
/// <param name="Name">The dungeon's name: its first entry portal's.</param>
/// <param name="Version">The file format's version (<see cref="DungeonMapJson.Version"/>); a reader refuses another.</param>
/// <param name="Landblock">The arrival's landblock, the high word.</param>
/// <param name="Arrival">The arrival cell.</param>
/// <param name="ArrivalPoint">The arrival point, landblock-local.</param>
/// <param name="DoorwayLean">The room graph's doorway lean the rooms were joined at.</param>
/// <param name="WorldSql">The world SQL the spawns and portals came from (its file name), or null when none was read.</param>
/// <param name="RankedFor">Who <see cref="DungeonMap.BestSpots"/> were ranked for, or null before a ranking.</param>
public sealed record DungeonMapHeader(string Key, string Name, int Version, ushort Landblock, uint Arrival, Vector3 ArrivalPoint, float DoorwayLean, string? WorldSql, MapRankedFor? RankedFor);

/// <summary>The character and level a ranking was made for, and when.</summary>
/// <param name="Character">The character's name.</param>
/// <param name="Level">Her level.</param>
/// <param name="Source">What gave her numbers (the fight simulator's command line).</param>
public sealed record MapRankedFor(string Character, int Level, string Source);

/// <summary>One part of a dungeon: the rooms one arrival reaches in one landblock.</summary>
/// <param name="Landblock">The landblock, the high word.</param>
/// <param name="Arrival">The cell its portals put a player in.</param>
/// <param name="Rooms">How many rooms it holds.</param>
public sealed record MapPart(ushort Landblock, uint Arrival, int Rooms);

/// <summary>A band of rooms whose cells sit at one height (<see cref="GroundDraft.Cells"/>' storeys).</summary>
/// <param name="Name">The storey's name (<c>z -12</c>).</param>
/// <param name="Z">The band's cell origin z.</param>
/// <param name="Rooms">How many rooms it holds.</param>
public sealed record MapStorey(string Name, float Z, int Rooms);

/// <summary>A room: one cell with a floor.</summary>
/// <param name="Cell">The cell id.</param>
/// <param name="Storey">The storey's name.</param>
/// <param name="Area">The floor area in square metres (every floor polygon of the cell).</param>
/// <param name="Middle">The room's middle (<c>RoomGraph.RoomFrame</c>).</param>
/// <param name="Stand">Where a body stands in it and can leave it by every doorway (<c>RoomStanding.Stand</c>), or null when no place was found or none was looked for.</param>
/// <param name="Floors">The floor polygons, landblock-local, each a ring of corners.</param>
/// <param name="Visible">The cells the dats list as visible from this one (its visible-cell list), the room's own excluded.</param>
/// <param name="Ledge">Whether the room is a ledge a body cannot stand on (<c>CellRoutePlanner.IsLedge</c>).</param>
public sealed record MapRoom(uint Cell, string Storey, float Area, Vector3 Middle, Vector3? Stand, IReadOnlyList<IReadOnlyList<Vector3>> Floors, IReadOnlyList<uint> Visible, bool Ledge);

/// <summary>A way from one room to another (<c>RoomEdge</c>).</summary>
/// <param name="Kind">doorway, floor-crossing, stair, paired-door, static-run, jump, plate-jump, drop, step, leap (a hop across a gap, one way), running-jump or standing-jump (a jump up a wall or across a shaft from a room's floor, one way: docs/dungeon-maps.md, "Jumps up and across") or arrival.</param>
/// <param name="From">The room left.</param>
/// <param name="To">The room entered.</param>
/// <param name="Approach">The waypoint before the way, or null.</param>
/// <param name="Push">The waypoint past it.</param>
/// <param name="Climb">The points walked between them.</param>
/// <param name="Length">Metres from the approach to the push.</param>
/// <param name="Width">The opening's narrowest width in metres, or null for a way that is no opening.</param>
/// <param name="NeedMetres">A jump's flight on level ground it needs, or null for a way that is no jump.</param>
/// <param name="DropMetres">A drop's height, or null for a way that is no drop (a drop is one way only).</param>
/// <param name="Wakes">The slots whose creatures notice her where the way puts her (its push, in the room entered), or null when not read (<c>SpotFacts</c>): the pack the walk meets coming in this way.</param>
/// <param name="Reaches">Of those and the friends they alert, the slots whose creature reaches her there by ACE's straight chase (<c>ISpotWorld.Chases</c>), or null when not read.</param>
/// <param name="Ledge">Where a running or standing jump comes to rest on a ledge above the far room's floor (a window's sill), from which a hop off it ends at <paramref name="Push"/>; null for a way that ends where it lands.</param>
public sealed record MapWay(string Kind, uint From, uint To, Vector3? Approach, Vector3 Push, IReadOnlyList<Vector3> Climb, float Length, float? Width, float? NeedMetres = null, float? DropMetres = null, IReadOnlyList<int>? Wakes = null, IReadOnlyList<int>? Reaches = null, Vector3? Ledge = null);

/// <summary>A portal between two rooms the room graph does not walk.</summary>
/// <param name="From">The room.</param>
/// <param name="To">The room beyond.</param>
/// <param name="Cause">Why (<c>RoomGraph.ClosedCause</c>).</param>
/// <param name="Centre">The portal's centre, or null for a portal with no doorway shape.</param>
public sealed record MapClosed(uint From, uint To, string Cause, Vector3? Centre);

/// <summary>A portal object: one that puts a player into the dungeon, or one in it that leads out.</summary>
/// <param name="Guid">The landblock_instance guid.</param>
/// <param name="Wcid">The portal's weenie class.</param>
/// <param name="Name">Its name.</param>
/// <param name="Cell">The cell it stands in.</param>
/// <param name="Point">Where it stands, in its cell's landblock.</param>
/// <param name="Destination">The cell it sends a player to.</param>
/// <param name="DestinationPoint">The point it sends a player to, in that cell's landblock.</param>
/// <param name="MinLevel">The lowest level it lets through, or null for none.</param>
/// <param name="MaxLevel">The highest level it lets through, or null for none.</param>
/// <param name="Quest">The quest flag it needs, or null for none.</param>
/// <param name="Wakes">For a portal within the dungeon, the slots whose creatures notice her where it puts her (its destination point), or null when not read (<c>SpotFacts</c>).</param>
/// <param name="Reaches">Of those and the friends they alert, the slots whose creature reaches her there, or null when not read.</param>
public sealed record MapPortal(uint Guid, uint Wcid, string Name, uint Cell, Vector3 Point, uint Destination, Vector3 DestinationPoint, int? MinLevel, int? MaxLevel, string? Quest, IReadOnlyList<int>? Wakes = null, IReadOnlyList<int>? Reaches = null)
{
    /// <summary>The placed row's facing (angles_W, X, Y, Z), or null when not read. Not written to a map's file: a travel edge reads it from the world SQL.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public Quaternion? Facing { get; init; }

    /// <summary>The weenie's PortalBitmask (PropertyInt 111), or null when it has none (ACE reads Unrestricted, Portal_Properties.cs:10 @95ef426d) or it was not read. Not written to a map's file.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public int? Bitmask { get; init; }

    /// <summary>
    /// For a portal placed nowhere, the weenies that link it as their LinkedPortalOneDID or LinkedPortalTwoDID (PropertyDataId 31, 48): a summon spell of link 1 or 2 they cast opens it (ACE
    /// <c>WorldObject_Magic.SummonPortal</c> @95ef426d); null for a placed portal. Its <see cref="Guid"/>, <see cref="Cell"/> and <see cref="Point"/> are 0: where it opens is the caster's.
    /// </summary>
    public IReadOnlyList<uint>? SummonedBy { get; init; }

    /// <summary>
    /// For a way in an NPC casts on her, the teleport spell (a spell table row with a position, cast by a CastSpell 14 or CastSpellInstant 19 emote action of each of <see cref="SummonedBy"/>), or null for a portal. Its
    /// <see cref="Wcid"/> is 0: no portal weenie is involved. The Temple of Forgetfulness is one: spell 2940 Entering the Temple, cast by its Guardian 22754.
    /// </summary>
    public uint? Spell { get; init; }
}

/// <summary>A generator placed in the dungeon.</summary>
/// <param name="Guid">The landblock_instance guid.</param>
/// <param name="Wcid">The generator's weenie class.</param>
/// <param name="Cell">Its cell.</param>
/// <param name="Point">Its point.</param>
/// <param name="DelaySeconds">Its profile row's delay, or null when the data has none.</param>
/// <param name="TickSeconds">Its RegenerationInterval, or null when the data has none.</param>
/// <param name="MaxCreate">Its MaxGeneratedObjects, the most it keeps standing at once, or null when the data has none.</param>
public sealed record MapGenerator(uint Guid, uint Wcid, uint Cell, Vector3 Point, double? DelaySeconds, double? TickSeconds, int? MaxCreate = null);

/// <summary>One creature a generator places.</summary>
/// <param name="Id">The slot's number in this file (its index in <see cref="DungeonMap.Slots"/>).</param>
/// <param name="Generator">The generator's guid.</param>
/// <param name="Wcid">The creature's weenie class.</param>
/// <param name="Name">The creature's name.</param>
/// <param name="Level">Its level, or null when the data has none.</param>
/// <param name="Cell">The cell it stands in.</param>
/// <param name="Point">Where it stands; for a scattered slot, the middle of its scatter (<see cref="Scattered"/>).</param>
/// <param name="Scattered">Whether ACE scatters this slot's creature round <see cref="Point"/> (<see cref="DraftSlot.ScatterRadius"/>), or the data names no point for it and it took the generator's.</param>
/// <param name="Alerts">The slots this one's creature wakes when it wakes (ACE's <c>AlertFriendly</c>, one hop; <c>SpotFacts</c>), or null before the spot facts ran.</param>
/// <param name="Probability">Its profile row's Probability: -1 (or null) is filled whenever free; any other value is one random pick a tick among such rows.</param>
/// <param name="DelaySeconds">Its own row's delay, or null to take the generator's.</param>
/// <param name="StandsIn">
/// When <see cref="Cell"/> is not a cell the dungeon reaches: the reached cell a body standing at <see cref="Point"/> is in (a walkway whose floor polygons another cell holds, the Holtburg Redoubt's), or the room whose lip it stands on in a pit's
/// cell; null when its own cell is reached or none is.
/// </param>
public sealed record MapSlot(int Id, uint Generator, uint Wcid, string Name, int? Level, uint Cell, Vector3 Point, bool Scattered, IReadOnlyList<int>? Alerts = null, double? Probability = null, double? DelaySeconds = null, uint? StandsIn = null)
{
    /// <summary>Whether the slot is a random pick (a Probability other than -1).</summary>
    public bool Random => Probability is { } p && p >= 0;
}

/// <summary>A place a fight could be stood at, with the facts a ranking reads (<c>SpotFacts</c>).</summary>
/// <param name="Id">The candidate's number in this file.</param>
/// <param name="Cell">The room.</param>
/// <param name="Point">The point, on the floor.</param>
/// <param name="Lines">The slots within reach, each with whether a clear line reaches it.</param>
/// <param name="Wakes">The slots whose creatures notice a player standing here.</param>
/// <param name="Doorways">The widths of the ways into the candidate's room, in metres.</param>
/// <param name="Cover">Metres to the floor's edge in eight directions, east first, counter-clockwise.</param>
/// <param name="FromArrival">Metres walked from the arrival.</param>
/// <param name="ToExit">Metres walked to the nearest exit or the arrival, the way out.</param>
/// <param name="JumpNeedMetres">The longest jump on the walk from the arrival (its flight on level ground), or null for a walk with no jump.</param>
/// <param name="ApproachPacks">The slots that notice her where the walk from the arrival enters each room on its way (one list a room, empty ones left out), or null when not read.</param>
/// <param name="DropMetres">The highest drop on the walk from the arrival, or null for a walk with no drop.</param>
public sealed record MapCandidate(int Id, uint Cell, Vector3 Point, IReadOnlyList<MapLine> Lines, IReadOnlyList<int> Wakes, IReadOnlyList<float> Doorways, IReadOnlyList<float> Cover, float FromArrival, float ToExit, float? JumpNeedMetres = null, IReadOnlyList<IReadOnlyList<int>>? ApproachPacks = null, float? DropMetres = null)
{
    /// <summary>Of the slots she could meet here (those that notice her, those she hits, and the friends either alerts, one hop), the ones whose creature reaches her here by ACE's straight chase (<c>ISpotWorld.Chases</c>), or null when not read.</summary>
    public IReadOnlyList<int>? Reaches { get; init; }
}

/// <summary>A slot seen from a candidate.</summary>
/// <param name="Slot">The slot's id.</param>
/// <param name="Metres">The straight distance.</param>
/// <param name="Clear">Whether a clear line reaches it.</param>
public sealed record MapLine(int Slot, float Metres, bool Clear);

/// <summary>A ranked place to fight from.</summary>
/// <param name="Rank">1 for the best.</param>
/// <param name="Candidate">The candidate's id.</param>
/// <param name="Cell">The room.</param>
/// <param name="Point">The point.</param>
/// <param name="Hits">The slots she can hit from here.</param>
/// <param name="Wakes">The slots that notice her here at once.</param>
/// <param name="Survives">Whether the simulator says she survives those at once.</param>
/// <param name="XpPerHour">The experience an hour standing here.</param>
/// <param name="Reason">One line: why it ranks here.</param>
/// <param name="Route">The rooms of her walk in, the arrival's first (the ranking's: the shortest whose every pack she survives, <c>SpotRanking</c>), or null when not walked.</param>
/// <param name="WalkMetres">The metres of that walk to the point, or null when not walked.</param>
public sealed record MapSpot(int Rank, int Candidate, uint Cell, Vector3 Point, IReadOnlyList<int> Hits, IReadOnlyList<int> Wakes, bool Survives, double XpPerHour, string Reason, IReadOnlyList<uint>? Route = null, float? WalkMetres = null)
{
    /// <summary>The seconds a kill the place leaves her idle, after which its packs were judged (her bars above the pull's lines by her regeneration, <c>SessionStart.AfterIdle</c>); 0: at the pull's lines.</summary>
    public double IdleSeconds { get; init; }
}
