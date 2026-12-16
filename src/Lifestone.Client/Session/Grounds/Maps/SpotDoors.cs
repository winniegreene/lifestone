using System.Globalization;
using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;

namespace Lifestone.Client.Session.Grounds.Maps;

/// <summary>A door that shuts part of a map to her, and why.</summary>
/// <param name="Door">The door.</param>
/// <param name="How">Why it stays shut to her from the side she meets it on.</param>
public sealed record DoorGate(RouteDoor Door, string How);

/// <summary>
/// What the doors of a map shut to her (<see cref="SpotRanking.ShutDoors"/>): the ways her walk cannot take, and the slots, candidates and cells that only a door she cannot open leads to. The ranking leaves those
/// slots and candidates out (docs/dungeon-fit.md, "Doors").
/// </summary>
/// <param name="Doors">The doors her walk meets and cannot open.</param>
/// <param name="Ways">The ways shut to her, by index in the map's ways.</param>
/// <param name="Slots">The slots behind those doors, by id.</param>
/// <param name="Candidates">The candidates behind those doors, by id.</param>
/// <param name="Cells">The cells behind those doors: every walk to them passes one.</param>
public sealed record DoorShut(IReadOnlyList<DoorGate> Doors, IReadOnlySet<int> Ways, IReadOnlySet<int> Slots, IReadOnlySet<int> Candidates, IReadOnlySet<uint> Cells)
{
    /// <summary>No door shuts anything.</summary>
    public static DoorShut None { get; } = new([], new HashSet<int>(), new HashSet<int>(), new HashSet<int>(), new HashSet<uint>());
}

public static partial class SpotRanking
{
    /// <summary>The key code that opens every lock (ACE Lock.Unlock: the one such key in the world data); a key with PropertyBool OpensAnyLock 62 counts as it.</summary>
    public const string AnyLockKey = "_bohemund's_magic_key_";

    /// <summary>
    /// The parts of <paramref name="map"/> a door shuts to her. Her walk from the arrival goes from each room's entry over the map's ways and inner portals; a straight step that crosses a door's plane within
    /// <see cref="DoorReachMetres"/> of it passes the door, which must open to her from the side she comes from (<see cref="DoorOpens"/>). A lever or plate linked to a door opens it once her walk reaches it,
    /// and the walk is redone until no new one is reached. What the walk with every door open reaches and this one does not is behind a door. Her other limits (jumps, falls, packs) are the ranking's.
    /// </summary>
    /// <param name="map">The dungeon map.</param>
    /// <param name="doors">The map's doors with their locks and links.</param>
    /// <param name="pick">Her lockpicking.</param>
    /// <param name="keys">The key codes she holds (PropertyString KeyCode 13 of her items), <see cref="AnyLockKey"/> for a key that opens any lock.</param>
    public static DoorShut ShutDoors(DungeonMap map, IReadOnlyList<RouteDoor> doors, RouteLockpick pick, IReadOnlySet<string> keys)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(doors);
        ArgumentNullException.ThrowIfNull(pick);
        ArgumentNullException.ThrowIfNull(keys);
        if (doors.Count == 0)
        {
            return DoorShut.None;
        }

        var open = new DoorWalk(map, doors, (_, _) => true);
        var pulled = new HashSet<uint>();
        DoorWalk shut;
        while (true)
        {
            shut = new DoorWalk(map, doors, (d, behind) => DoorOpens(d, behind, pick, keys, d.Links.Any(l => pulled.Contains(l.Guid))).Open);
            var more = doors.SelectMany(d => d.Links).Where(l => l.Kind is "lever" or "plate" && !pulled.Contains(l.Guid) && shut.Reaches(l.WalkCell, l.Point)).Select(l => l.Guid).ToArray();
            if (more.Length == 0)
            {
                break;
            }

            pulled.UnionWith(more);
        }

        bool Behind(uint cell, Vector3 point) => open.Reaches(cell, point) && !shut.Reaches(cell, point);
        var slots = map.Slots.Where(s => Behind(s.StandsIn ?? s.Cell, s.Point)).Select(s => s.Id).ToHashSet();
        var candidates = map.Candidates.Where(c => Behind(c.Cell, c.Point)).Select(c => c.Id).ToHashSet();
        var ways = open.Taken.Where(i => !shut.Taken.Contains(i)).ToHashSet();
        var cells = open.Cells.Where(c => !shut.Cells.Contains(c)).ToHashSet();
        var gates = doors.Where(d => shut.Refused.Contains(d.Guid))
            .Select(d => new DoorGate(d, DoorOpens(d, false, pick, keys, d.Links.Any(l => pulled.Contains(l.Guid))).How)).ToArray();
        return new DoorShut(gates, ways, slots, candidates, cells);
    }

    /// <summary>
    /// Whether <paramref name="door"/> opens to her, and how or why not. ACE places a door locked when its weenie has PropertyBool Locked 3 or DefaultLocked 35, and open when it has DefaultOpen 34 (Door.cs
    /// SetEphemeralValues). A use opens an unlocked door, or a locked one to a player behind it (Door.ActOnUse). Her key unlocks it when its KeyCode is the door's LockCode and that is not empty (Lock.Unlock with a
    /// key); her Lockpick unlocks it when she is trained, its ResistLockpick is under 9999 (Lock.IsPickable) and her tries open it within the bar (<see cref="RouteLockpick"/>; Lock.Unlock with a skill,
    /// SkillCheck.GetSkillChance). A door she may not use (ItemUseable No) opens only when a lever or plate linked to it fires: the activation calls its ActOnUse with her as the user
    /// (WorldObject_Use.cs OnActivate), so it must be unlocked or she behind it.
    /// </summary>
    /// <param name="door">The door.</param>
    /// <param name="behind">True when she comes from behind it.</param>
    /// <param name="pick">Her lockpicking.</param>
    /// <param name="keys">The key codes she holds.</param>
    /// <param name="openerReached">True when her walk reaches a lever or plate linked to it.</param>
    public static (bool Open, string How) DoorOpens(RouteDoor door, bool behind, RouteLockpick pick, IReadOnlySet<string> keys, bool openerReached)
    {
        ArgumentNullException.ThrowIfNull(door);
        ArgumentNullException.ThrowIfNull(pick);
        ArgumentNullException.ThrowIfNull(keys);
        var name = string.Create(CultureInfo.InvariantCulture, $"{door.Name} ({door.Wcid}, 0x{door.Guid:X8} in 0x{door.Cell:X8})");
        if (door.StandsOpen)
        {
            return (true, $"{name} stands open (DefaultOpen)");
        }

        string? unlocked = null;
        if (!door.Locked)
        {
            unlocked = "unlocked";
        }
        else if (behind)
        {
            unlocked = "locked, but she comes from behind it (ACE Door.ActOnUse)";
        }
        else if (!string.IsNullOrEmpty(door.LockCode) && (keys.Contains(door.LockCode) || keys.Contains(AnyLockKey)))
        {
            unlocked = $"locked, and she holds its key {door.LockCode}";
        }
        else if (door.ResistLockpick is { } resist and < 9999 && pick.Opens(resist))
        {
            unlocked = string.Create(CultureInfo.InvariantCulture, $"locked (ResistLockpick {resist}), and her Lockpick {pick.Skill} picks it within {pick.Tries} tries");
        }

        if (unlocked is null)
        {
            var key = string.IsNullOrEmpty(door.LockCode) ? "no key opens it" : $"its key {door.LockCode}, which she does not hold";
            var picking = door.ResistLockpick is not { } r || r >= 9999
                ? string.Create(CultureInfo.InvariantCulture, $"it cannot be picked (ResistLockpick {(door.ResistLockpick is { } rr ? rr.ToString(CultureInfo.InvariantCulture) : "none")})")
                : string.Create(CultureInfo.InvariantCulture, $"ResistLockpick {r} needs Lockpick {pick.Needs(r)} for {pick.Tries} tries, and hers is {(pick.Skill is { } s ? s.ToString(CultureInfo.InvariantCulture) : "untrained")}");
            return (false, $"{name} is locked: {picking}; {key}");
        }

        if (door.Usable)
        {
            return (true, $"{name} is {unlocked} and opens on use");
        }

        var openers = door.Links.Where(l => l.Kind is "lever" or "plate").ToArray();
        if (openerReached)
        {
            return (true, $"{name} is {unlocked} and opens by its {(openers.Any(o => o.Kind == "plate") ? "plate" : "lever")}");
        }

        return (false, openers.Length > 0
            ? $"{name} opens only by {string.Join(", ", openers.Select(l => $"its {l.Kind} 0x{l.Guid:X8} in 0x{l.Cell:X8}"))}, which her walk does not reach"
            : $"{name} cannot be used and nothing is linked to it");
    }

    /// <summary>Her walk from the arrival with each door crossing judged by a rule: the rooms' entries it reaches, the ways it takes and the doors it is refused at.</summary>
    private sealed class DoorWalk
    {
        private readonly IReadOnlyList<RouteDoor> _doors;
        private readonly Func<RouteDoor, bool, bool> _opens;
        private readonly Dictionary<uint, List<Vector3>> _entries = [];

        public DoorWalk(DungeonMap map, IReadOnlyList<RouteDoor> doors, Func<RouteDoor, bool, bool> opens)
        {
            _doors = doors;
            _opens = opens;
            var ways = Enumerable.Range(0, map.Ways.Count).ToLookup(i => map.Ways[i].From);
            var portals = map.Inner.ToLookup(p => p.Cell);
            var queue = new Queue<(uint Cell, Vector3 At)>();
            void Add(uint cell, Vector3 at)
            {
                if (!_entries.TryGetValue(cell, out var list))
                {
                    _entries[cell] = list = [];
                }

                if (!list.Exists(p => Vector3.DistanceSquared(p, at) < 1e-4f))
                {
                    list.Add(at);
                    queue.Enqueue((cell, at));
                }
            }

            Add(map.Header.Arrival, map.Header.ArrivalPoint);
            while (queue.TryDequeue(out var node))
            {
                foreach (var i in ways[node.Cell])
                {
                    var way = map.Ways[i];
                    var line = new List<Vector3> { node.At };
                    if (way.Approach is { } a)
                    {
                        line.Add(a);
                    }

                    line.AddRange(way.Climb);
                    line.Add(way.Push);
                    if (Enumerable.Range(0, line.Count - 1).All(k => Passes(line[k], line[k + 1])))
                    {
                        Taken.Add(i);
                        Add(way.To, way.Push);
                    }
                }

                foreach (var portal in portals[node.Cell])
                {
                    if (Passes(node.At, portal.Point))
                    {
                        Add(portal.Destination, portal.DestinationPoint);
                    }
                }
            }
        }

        /// <summary>The ways taken, by index.</summary>
        public HashSet<int> Taken { get; } = [];

        /// <summary>The doors a step of the walk was refused at, by guid.</summary>
        public HashSet<uint> Refused { get; } = [];

        /// <summary>The cells the walk enters.</summary>
        public IEnumerable<uint> Cells => _entries.Keys;

        /// <summary>Whether the walk reaches <paramref name="point"/> in <paramref name="cell"/>: a straight step from one of the cell's entries that passes every door it crosses.</summary>
        public bool Reaches(uint cell, Vector3 point) => _entries.TryGetValue(cell, out var list) && list.Exists(e => Passes(e, point, refuse: false));

        private bool Passes(Vector3 from, Vector3 to, bool refuse = true)
        {
            foreach (var door in _doors)
            {
                if (Crosses(door, from, to) is { } behind && !_opens(door, behind))
                {
                    if (refuse)
                    {
                        Refused.Add(door.Guid);
                    }

                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Whether the step crosses <paramref name="door"/>: its plane (through the door, square to its heading) between the ends, within <see cref="DoorReachMetres"/> of the door and a storey of its height.
        /// The value is true when the step comes from behind it (ACE's Quadrant.Back of the door's facing), null when it does not cross. A door whose heading is not known stands in a step that comes within
        /// <see cref="DoorReachMetres"/> of it, met from the front.
        /// </summary>
        private static bool? Crosses(RouteDoor door, Vector3 from, Vector3 to)
        {
            if (door.Heading == Vector3.Zero)
            {
                return ToSegment(door.Point, from, to) <= DoorReachMetres ? false : null;
            }

            var n = new Vector2(door.Heading.X, door.Heading.Y);
            var d = new Vector2(door.Point.X, door.Point.Y);
            var sFrom = Vector2.Dot(new Vector2(from.X, from.Y) - d, n);
            var sTo = Vector2.Dot(new Vector2(to.X, to.Y) - d, n);
            if (sFrom > 0f == sTo > 0f)
            {
                return null;
            }

            var at = Vector3.Lerp(from, to, sFrom / (sFrom - sTo));
            return Vector2.Distance(new Vector2(at.X, at.Y), d) <= DoorReachMetres && MathF.Abs(at.Z - door.Point.Z) <= PlateKeepOff.StoreyMetres ? sFrom < sTo : null;
        }
    }
}
