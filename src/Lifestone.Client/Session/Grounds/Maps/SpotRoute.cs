using System.Globalization;
using System.Numerics;
using Lifestone.Client.Movement.Routes;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Casting;

namespace Lifestone.Client.Session.Grounds.Maps;

/// <summary>
/// A door as a route reads it (docs/dungeon-fit.md, "Routes"): its placed row, its weenie's lock and use, and the levers and plates linked to it (landblock_instance_link: the door is the parent).
/// </summary>
/// <param name="Guid">The landblock_instance guid.</param>
/// <param name="Wcid">Its weenie class.</param>
/// <param name="Name">Its name.</param>
/// <param name="Cell">Its cell.</param>
/// <param name="Point">Its point.</param>
/// <param name="Heading">Its heading on the ground plane (the row's facing turning +Y), or zero when not known.</param>
/// <param name="Locked">Whether it starts locked (PropertyBool Locked 3, ACE Door.cs: DefaultLocked).</param>
/// <param name="ResistLockpick">Its PropertyInt ResistLockpick 38, or null for none.</param>
/// <param name="LockCode">Its PropertyString LockCode 12 (the key that opens it), or null.</param>
/// <param name="Usable">False when its PropertyInt ItemUseable 16 is No (1): only what is linked to it opens it.</param>
/// <param name="ResetSeconds">Its PropertyFloat ResetInterval 11, ACE's 30 s when absent (Door.cs), after which it shuts and locks again.</param>
/// <param name="Links">The levers and plates linked to it.</param>
public sealed record RouteDoor(uint Guid, uint Wcid, string Name, uint Cell, Vector3 Point, Vector3 Heading, bool Locked, int? ResistLockpick, string? LockCode, bool Usable, double ResetSeconds, IReadOnlyList<MapObject> Links)
{
    /// <summary>True when ACE places it open (PropertyBool DefaultOpen 34, Door.cs SetEphemeralValues).</summary>
    public bool StandsOpen { get; init; }
}

/// <summary>
/// Her lockpicking for a route: her Lockpick skill (null: untrained, and ACE refuses the try, Lock.cs YouArentTrainedInLockpicking), the pick's LockpickMod, the tries she has (one pick use each, won or lost: ACE ConsumeUnlocker), and the
/// share of doors she may fail to open in those tries (the route's bar).
/// </summary>
/// <param name="Skill">Her Lockpick, as ACE reads it, or null when untrained.</param>
/// <param name="PickBonus">The pick's PropertyInt LockpickMod (ACE Lock.cs GetEffectiveLockpickSkill adds it).</param>
/// <param name="Tries">The tries she has at one door.</param>
/// <param name="Bar">The chance she may fail every try, at most.</param>
public sealed record RouteLockpick(int? Skill, int PickBonus, int Tries, double Bar)
{
    /// <summary>ACE's chance one try opens a lock: its skill check of the effective Lockpick against the door's ResistLockpick (<see cref="ManaConversionModel.SkillChance(int, int, float)"/>; Lock.cs:299 @95ef426d).</summary>
    public static double Chance(int skill, int difficulty) => ManaConversionModel.SkillChance(skill, difficulty);

    /// <summary>The chance one try of hers opens a lock of <paramref name="difficulty"/>, or null when she is untrained.</summary>
    public double? TryChance(int difficulty) => Skill is { } s ? Chance(Math.Max(0, s + PickBonus), difficulty) : null;

    /// <summary>Whether her tries open a lock of <paramref name="difficulty"/> within the bar.</summary>
    public bool Opens(int difficulty) => TryChance(difficulty) is { } p && Math.Pow(1 - p, Tries) <= Bar + 1e-12;

    /// <summary>The lowest Lockpick (before the pick's bonus) whose tries open a lock of <paramref name="difficulty"/> within the bar.</summary>
    public int Needs(int difficulty)
    {
        var p = 1 - Math.Pow(Bar, 1.0 / Math.Max(1, Tries));
        var skill = (int)Math.Ceiling(difficulty + (Math.Log(p / (1 - p)) / 0.03)) - PickBonus;
        while (skill > 0 && Chance(skill - 1 + PickBonus, difficulty) is var c && Math.Pow(1 - c, Tries) <= Bar + 1e-12)
        {
            skill--;
        }

        while (Math.Pow(1 - Chance(skill + PickBonus, difficulty), Tries) > Bar + 1e-12)
        {
            skill++;
        }

        return Math.Max(0, skill);
    }
}

/// <summary>Her body and a lever's, for ACE's use check of a lever that stands in no room of the map (WorldObject_Use.IsWithinUseRadiusOf: the cylinder distance within its UseRadius).</summary>
/// <param name="HerRadius">Her Setup's radius.</param>
/// <param name="HerHeight">Her Setup's height.</param>
/// <param name="Lever">A lever's Setup radius (times its scale) and its PropertyFloat UseRadius 54 (ACE's 0.6 m when absent), or null when its Setup does not load.</param>
/// <param name="PlateWall">A plate's wall on the map, seen from above: its reach in metres as the map's builder kept the walk off it (<c>PlateKeepOff.ReachOf</c> at the plate body's stop), or null when not known.</param>
public sealed record RouteReach(float HerRadius, float HerHeight, Func<MapObject, (float Radius, float UseRadius)?> Lever, Func<MapObject, float?>? PlateWall = null);

/// <summary>Where a route goes in a map: a named cell and point, or every exit portal of the map (<see cref="Exit"/>).</summary>
/// <param name="Name">What she goes there for.</param>
/// <param name="Cell">The cell; 0 with <see cref="Exit"/>.</param>
/// <param name="Point">The point, or null for the room's middle.</param>
/// <param name="Exit">True for the nearest exit portal she reaches.</param>
/// <param name="Absent">The generators, by guid, whose spawns do not stand when she goes there (their events off at that step, <see cref="RouteEvents"/>); null for every one standing.</param>
public sealed record RouteGoal(string Name, uint Cell, Vector3? Point, bool Exit = false, IReadOnlySet<uint>? Absent = null);

/// <summary>One goal of a route, judged.</summary>
/// <param name="Goal">The goal.</param>
/// <param name="Verdict">passes, passes with stops, not known yet, or blocked.</param>
/// <param name="Metres">Her walk's metres to it, or null when not walked.</param>
/// <param name="Rooms">The rooms of her walk, the start's first; for a blocked goal, the shortest walk with her limits aside.</param>
/// <param name="Notes">What the walk meets, in order: doors and how they open, lever stops, jumps, drops, the largest pack, and why a blocked goal is blocked.</param>
/// <param name="Doors">The doors on the walk.</param>
public sealed record RouteVerdict(RouteGoal Goal, string Verdict, float? Metres, IReadOnlyList<uint> Rooms, IReadOnlyList<string> Notes, IReadOnlyList<RouteDoor> Doors);

/// <summary>
/// The route check (docs/dungeon-fit.md, "Routes"): her walk in a dungeon map from a start to each goal and to its exit, over the ranking's own walk (<see cref="SpotFacts.Distances"/> with the ways she can take: a jump her flight clears, a
/// drop that does not kill her, a pack she survives), and the doors on it: a door that starts locked opens to her Lockpick within the bar (<see cref="RouteLockpick"/>) or from its back (ACE Door.ActOnUse lets a player behind it
/// open it), and a door no player may use opens only after a lever or a pressure plate linked to it fires (a stop: the lever's or the plate's room is reached first, and the walk from it to the door fits in the door's reset). A room
/// whose only plates open doors is walked over them; a plate that fires a trap stays a wall. Each goal is judged with the spawns standing at its step (<see cref="RouteGoal.Absent"/>).
/// </summary>
public static partial class SpotRanking
{
    /// <summary>How near a way's line a door stands to stand in it: the route's own setting, about a doorway's half width.</summary>
    public const float DoorReachMetres = 1.5f;

    /// <summary>The verdicts.</summary>
    public const string Passes = "passes", PassesWithStops = "passes with stops", NotKnownYet = "not known yet", Blocked = "blocked";

    /// <summary>Her route in <paramref name="map"/> from <paramref name="start"/> (null: the map's arrival) to each goal.</summary>
    /// <param name="map">The dungeon map.</param>
    /// <param name="her">Her numbers.</param>
    /// <param name="doors">The doors of the map with their locks and links.</param>
    /// <param name="pick">Her lockpicking.</param>
    /// <param name="goals">Where she goes.</param>
    /// <param name="start">Where she starts, or null for the arrival.</param>
    /// <param name="asked">Where to add the mixed packs judged by the share rule (for <c>fight-sim packs</c>), or null.</param>
    /// <param name="legs">Her body's proof of each way that is no walk (<see cref="MapWayLegs.Prove"/>), or null when the dats are not at hand: each such way is then named <c>TODO(route-jumps)</c>.</param>
    /// <param name="traps">What each trap plate fires, by the plate's guid (a plate that opens no door), or null: each is then a wall named <c>TODO(route-trap-plates)</c>.</param>
    /// <param name="me">Her figures a trap's cost reads, or null.</param>
    /// <param name="reach">Her body and the levers', for a lever in no room of the map, or null.</param>
    public static IReadOnlyList<RouteVerdict> Route(DungeonMap map, SpotHer her, IReadOnlyList<RouteDoor> doors, RouteLockpick pick, IReadOnlyList<RouteGoal> goals, (uint Cell, Vector3 Point)? start = null, ICollection<string>? asked = null, Func<MapWay, LegProof?>? legs = null, IReadOnlyDictionary<uint, RouteTrap>? traps = null, TrapHer? me = null, RouteReach? reach = null)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(her);
        ArgumentNullException.ThrowIfNull(doors);
        ArgumentNullException.ThrowIfNull(pick);
        ArgumentNullException.ThrowIfNull(goals);
        var reopened = reach?.PlateWall is { } wall ? DoorPlateDoorways(map, doors, wall) : [];
        var walked = reopened.Count > 0 ? map with { Ways = [.. map.Ways, .. reopened] } : map;
        return new Context(walked, her, asked) { Legs = legs, Traps = traps, Me = me, Reach = reach, WalkInJudged = true }.Route(doors, pick, goals, start ?? (map.Header.Arrival, map.Header.ArrivalPoint));
    }

    /// <summary>
    /// The doorways the map closed for a plate's wall (<see cref="MapClosed.Cause"/> "wall") where every plate whose wall meets the crossing opens a door and no trap plate stands in either room: she steps on such a plate on
    /// purpose, so each is a way again, the map's own way back through it walked the other way (Aerfalle Keep's 0x01F50160 into 0x01F5015F over the plate of Door 0x701F5052). Its pack is the one any way into the room meets.
    /// A closed doorway with no way back through it stays closed: its crossing is not on the map.
    /// </summary>
    /// <param name="map">The dungeon map.</param>
    /// <param name="doors">The map's doors with their links.</param>
    /// <param name="wall">Each plate's wall reach (<see cref="RouteReach.PlateWall"/>).</param>
    public static IReadOnlyList<MapWay> DoorPlateDoorways(DungeonMap map, IReadOnlyList<RouteDoor> doors, Func<MapObject, float?> wall)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(doors);
        ArgumentNullException.ThrowIfNull(wall);
        var objects = map.Objects ?? [];
        var doorPlates = doors.SelectMany(d => d.Links.Where(l => l.Kind == "plate")).Select(p => p.Guid).ToHashSet();
        var plates = objects.Where(o => o.Kind == "plate").ToArray();
        var trapCells = plates.Where(p => !doorPlates.Contains(p.Guid)).Select(p => p.Cell).ToHashSet();
        var found = new List<MapWay>();
        foreach (var closed in map.Closed.Where(c => c.Cause == "wall" && !trapCells.Contains(c.From) && !trapCells.Contains(c.To)))
        {
            if (map.Ways.FirstOrDefault(w => w.Kind == "doorway" && w.From == closed.To && w.To == closed.From) is not { Approach: { } back } way
                || map.Ways.Any(w => w.Kind == "doorway" && w.From == closed.From && w.To == closed.To))
            {
                continue;
            }

            var met = plates.Where(p => PlateMeets(p, wall(p), way.Push, back)).ToArray();
            if (met.Length == 0 || !met.All(p => doorPlates.Contains(p.Guid)))
            {
                continue;
            }

            var into = map.Ways.Where(w => w.To == closed.To).ToArray();
            int[]? Union(Func<MapWay, IReadOnlyList<int>?> of) => into.Any(w => of(w) is null) ? null : [.. into.SelectMany(w => of(w)!).Distinct().Order()];
            found.Add(way with { From = closed.From, To = closed.To, Approach = way.Push, Push = back, Climb = [.. way.Climb.Reverse()], Wakes = Union(w => w.Wakes), Reaches = Union(w => w.Reaches) });
        }

        return found;
    }

    /// <summary>Whether the straight step from <paramref name="a"/> to <paramref name="b"/> comes within <paramref name="reach"/> of <paramref name="plate"/> at its storey past its start (<c>PlateKeepOff.FirstMeeting</c>'s rule); false when the reach is not known.</summary>
    internal static bool PlateMeets(MapObject plate, float? reach, Vector3 a, Vector3 b)
    {
        if (reach is not { } r)
        {
            return false;
        }

        var a2 = new Vector2(a.X, a.Y);
        var ab = new Vector2(b.X, b.Y) - a2;
        var at = new Vector2(plate.Point.X, plate.Point.Y);
        var t = ab.LengthSquared() <= 1e-8f ? 0f : Math.Clamp(Vector2.Dot(at - a2, ab) / ab.LengthSquared(), 0f, 1f);
        return t > 0f && Vector2.DistanceSquared(at, a2 + (ab * t)) < r * r && MathF.Abs(float.Lerp(a.Z, b.Z, t) - plate.Point.Z) <= PlateKeepOff.StoreyMetres;
    }

    /// <summary>The doors standing in <paramref name="way"/>: within <see cref="DoorReachMetres"/> of its line (approach, climb, push).</summary>
    /// <param name="way">The way.</param>
    /// <param name="doors">The map's doors.</param>
    public static IEnumerable<RouteDoor> DoorsIn(MapWay way, IReadOnlyList<RouteDoor> doors)
    {
        ArgumentNullException.ThrowIfNull(way);
        ArgumentNullException.ThrowIfNull(doors);
        var line = new List<Vector3>();
        if (way.Approach is { } a)
        {
            line.Add(a);
        }

        line.AddRange(way.Climb);
        line.Add(way.Push);
        foreach (var door in doors)
        {
            var near = line.Count == 1 ? Vector3.Distance(line[0], door.Point) : Enumerable.Range(0, line.Count - 1).Min(i => ToSegment(door.Point, line[i], line[i + 1]));
            if (near <= DoorReachMetres)
            {
                yield return door;
            }
        }
    }

    /// <summary>
    /// ACE's <c>Position.CylinderDistance</c> (Physics/Common/Position.cs) from her standing on a floor at <paramref name="floorZ"/> right under <paramref name="lever"/>, the nearest she comes to it from that floor: the 3D distance less both
    /// radii, and the height between her top and its origin.
    /// </summary>
    public static float UnderDistance(float floorZ, Vector3 lever, float herRadius, float herHeight, float leverRadius)
    {
        var reach = MathF.Abs(lever.Z - floorZ) - (herRadius + leverRadius);
        var diffZ = lever.Z - (floorZ + herHeight);
        return diffZ > 0 && reach > 0 ? MathF.Sqrt((diffZ * diffZ) + (reach * reach)) : diffZ < 0 && reach < 0 ? -MathF.Sqrt((diffZ * diffZ) + (reach * reach)) : reach;
    }

    private static float ToSegment(Vector3 p, Vector3 a, Vector3 b)
    {
        var ab = b - a;
        var t = ab.LengthSquared() < 1e-9f ? 0f : Math.Clamp(Vector3.Dot(p - a, ab) / ab.LengthSquared(), 0f, 1f);
        return Vector3.Distance(p, a + (t * ab));
    }

    private sealed partial class Context
    {
        /// <summary>What each trap plate fires, by the plate's guid, or null.</summary>
        public IReadOnlyDictionary<uint, RouteTrap>? Traps { get; init; }

        /// <summary>Her figures a trap's cost reads, or null.</summary>
        public TrapHer? Me { get; init; }

        /// <summary>Her body and the levers', or null.</summary>
        public RouteReach? Reach { get; init; }

        /// <summary>A door's answer for a walk through it from <paramref name="from"/>: open or not, and what it costs (a note) or why not.</summary>
        private static (bool Open, bool Stop, string Note) DoorAnswer(RouteDoor door, Vector3 from, RouteLockpick pick, IReadOnlySet<uint> leversPulled, IReadOnlyDictionary<uint, int>? rounds = null)
        {
            var name = string.Create(CultureInfo.InvariantCulture, $"{door.Name} ({door.Wcid}, 0x{door.Guid:X8} in 0x{door.Cell:X8})");
            if (!door.Usable)
            {
                // A lever's or a plate's activation calls the door's ActOnUse with her as the user (WorldObject_Use.cs OnActivate: its ActivationTarget, the door its link set), which opens only an unlocked door or one she is behind.
                var openers = door.Links.Where(l => l.Kind is "lever" or "plate").ToArray();
                if (FirstPulled(openers, leversPulled, rounds) is { } by)
                {
                    if (door.Locked)
                    {
                        return (false, false, string.Create(CultureInfo.InvariantCulture, $"{name} is locked, and its {(by.Kind == "plate" ? "pressure plate" : "lever")} opens only an unlocked door (ACE Door.ActOnUse)"));
                    }

                    return (true, true, by.Kind == "plate"
                        ? string.Create(CultureInfo.InvariantCulture, $"{name} opens by its pressure plate {by.Name} (0x{by.Guid:X8} in 0x{by.Cell:X8}, at ({by.Point.X:0.#}, {by.Point.Y:0.#}, {by.Point.Z:0.#})): a stop, she steps on it (ACE PressurePlate.OnCollideObject fires its ActivationTarget, the door), and it shuts again {door.ResetSeconds:0} s after (its ResetInterval)")
                        : string.Create(CultureInfo.InvariantCulture, $"{name} opens by its lever {by.Name} (0x{by.Guid:X8} in 0x{by.Cell:X8}{(by.StandsIn.HasValue ? $", a floor whose polygons that cell holds: she stands in 0x{by.StandsIn.Value:X8} to pull it" : string.Empty)}): a stop, and it shuts again {door.ResetSeconds:0} s after the pull (its ResetInterval)"));
                }

                return openers.Length > 0
                    ? (false, false, $"{name} opens only by {string.Join(", ", openers.Select(l => $"{(l.Kind == "plate" ? "a pressure plate" : "a lever")} ({l.Name} in 0x{l.Cell:X8})"))} that her walk does not reach before it")
                    : (false, false, $"{name} cannot be used and nothing is linked to it");
            }

            if (!door.Locked)
            {
                return (true, false, $"{name} opens on use");
            }

            if (door.Heading != Vector3.Zero && Vector3.Dot(new Vector3(from.X - door.Point.X, from.Y - door.Point.Y, 0), door.Heading) < 0)
            {
                return (true, false, $"{name} is locked but she comes from behind it, and ACE opens a locked door to a player behind it (Door.ActOnUse)");
            }

            if (door.ResistLockpick is not { } resist || resist >= 9999)
            {
                return (false, false, $"{name} is locked and cannot be picked (ResistLockpick {(door.ResistLockpick is { } r ? r.ToString(CultureInfo.InvariantCulture) : "none")}, ACE Lock.IsPickable); its key: {door.LockCode ?? "none"}");
            }

            var needs = pick.Needs(resist);
            var chance = pick.TryChance(resist);
            var hers = pick.Skill is { } s ? string.Create(CultureInfo.InvariantCulture, $"her Lockpick {s}{(pick.PickBonus != 0 ? $" with a pick of {pick.PickBonus:+0;-0}" : string.Empty)}: {chance:P1} a try") : "her Lockpick is untrained, and ACE refuses the try";
            return pick.Opens(resist)
                ? (true, false, string.Create(CultureInfo.InvariantCulture, $"{name} is locked (ResistLockpick {resist}): {hers}, picked within {pick.Tries} tries {1 - Math.Pow(1 - chance!.Value, pick.Tries):P1} of the time (needs Lockpick {needs})"))
                : (false, false, string.Create(CultureInfo.InvariantCulture, $"{name} is locked (ResistLockpick {resist}, key {door.LockCode ?? "none"}): needs Lockpick {needs} to open within {pick.Tries} tries {1 - pick.Bar:P0} of the time; {hers}"));
        }

        private static string WayName(MapWay way) => way.Kind switch
        {
            "drop" => string.Create(CultureInfo.InvariantCulture, $"a drop of {way.DropMetres ?? 0:0.#} m from 0x{way.From:X8} to 0x{way.To:X8} (one way only)"),
            "leap" => $"a leap across a gap from 0x{way.From:X8} to 0x{way.To:X8} (one way only)",
            MapWayLegs.RunningJumpKind or MapWayLegs.StandingJumpKind => $"a {(way.Kind == MapWayLegs.RunningJumpKind ? "running" : "standing long")} jump from the floor of 0x{way.From:X8} to 0x{way.To:X8}{(way.Ledge is null ? string.Empty : ", onto a ledge and a hop off it")} (one way only)",
            "step" => $"a step from 0x{way.From:X8} to 0x{way.To:X8} through a doorway the room graph does not walk",
            _ => string.Create(CultureInfo.InvariantCulture, $"a {way.Kind} from 0x{way.From:X8} to 0x{way.To:X8}{(way.NeedMetres is { } n and > 0f ? $" (needs a flight of {n:0.##} m)" : string.Empty)}"),
        };

        /// <summary>A leg's line: walked by her body with its numbers, or refused with why; a fall that leaves her less than <see cref="FallHealthShare"/> of her health is refused too.</summary>
        private string LegNote(MapWay way, LegProof proof)
        {
            var fall = proof.FallDamage > 0 || proof.FallMetres > CellRoutePlanner.StepUpMetres
                ? string.Create(CultureInfo.InvariantCulture, $", a fall of {proof.FallMetres:0.#} m landing at {proof.LandingSpeed:0.0} m/s: falling damage {proof.FallDamage:0} of her {(her.MaxHealth is { } h ? h.ToString("0", CultureInfo.InvariantCulture) : "unknown")} health (ACE HandleFallingDamage)")
                : string.Empty;
            var keys = string.Create(CultureInfo.InvariantCulture, $"{proof.Plan.Count} physics steps of keys planned on the ghost of her body and played on it, {proof.Differences} off the plan{(proof.Bar > 0f ? $"; jump bar {proof.Bar:0.00}, {(proof.RunKey ? "running" : "walking")}" : string.Empty)}{(proof.FlightMetres > 0f ? $", a flight of {proof.FlightMetres:0.0} m" : string.Empty)}");
            if (!proof.Walked)
            {
                return $"{WayName(way)}: her body refuses it: {proof.Why} ({keys}{fall})";
            }

            return FallLeaves(proof)
                ? $"{WayName(way)}: walked by her body ({keys}{fall}); {proof.Why}"
                : string.Create(CultureInfo.InvariantCulture, $"{WayName(way)}: refused: the fall leaves her under {FallHealthShare:P0} of her health ({keys}{fall})");
        }

        private static Vector3 StartOf(MapWay way) => way.Approach ?? (way.Climb.Count > 0 ? way.Climb[0] : way.Push);

        public IReadOnlyList<RouteVerdict> Route(IReadOnlyList<RouteDoor> doors, RouteLockpick pick, IReadOnlyList<RouteGoal> goals, (uint Cell, Vector3 Point) start)
        {
            var inWay = new Dictionary<MapWay, RouteDoor[]>(ReferenceEqualityComparer.Instance);
            foreach (var way in map.Ways)
            {
                if (DoorsIn(way, doors).ToArray() is { Length: > 0 } here)
                {
                    inWay[way] = here;
                }
            }

            // The plates that open a door, and the rooms whose every plate is one: she walks over those on purpose. A trap plate (one that opens no door) is a wall unless she can take what it fires.
            var objects = map.Objects ?? [];
            var doorPlates = doors.SelectMany(d => d.Links.Where(l => l.Kind == "plate")).DistinctBy(p => p.Guid).ToArray();
            var doorPlateGuids = doorPlates.Select(p => p.Guid).ToHashSet();
            var trapPlates = objects.Where(o => o.Kind == "plate" && !doorPlateGuids.Contains(o.Guid)).ToArray();
            var trapCells = trapPlates.Select(o => o.Cell).ToHashSet();
            var overIn = doorPlates.Select(p => p.Cell).Where(c => !trapCells.Contains(c)).ToHashSet();
            var openers = objects.Where(o => o.Kind == "lever").Concat(doorPlates).DistinctBy(o => o.Guid).ToArray();

            // Each trap plate's cost to her. In a room with a dispel trap she may meet the others unbuffed: they are judged on her base figures.
            var costs = new Dictionary<uint, TrapCost>();
            foreach (var room in trapPlates.GroupBy(p => p.Cell))
            {
                var dispels = room.Any(p => Traps?.GetValueOrDefault(p.Guid) is { } t && Dispels(t));
                foreach (var p in room)
                {
                    costs[p.Guid] = Traps?.GetValueOrDefault(p.Guid) is { } trap
                        ? RouteTraps.Judge(trap, Me, her, her.DeathBar, unbuffed: dispels && !Dispels(trap), asked)
                        : new TrapCost(false, false, [], $"{p.Name} (0x{p.Guid:X8} in 0x{p.Cell:X8}, at ({p.Point.X.ToString("0.#", CultureInfo.InvariantCulture)}, {p.Point.Y.ToString("0.#", CultureInfo.InvariantCulture)}, {p.Point.Z.ToString("0.#", CultureInfo.InvariantCulture)})) fires {(Fired(p) is { Length: > 0 } f ? string.Join(", ", f) : "nothing linked")}: TODO(route-trap-plates): its trap's facts are not read, so crossing it is not judged");
                }
            }

            // The rooms she walks over their trap plates in, when no way round them reaches: every trap plate there one she takes.
            var overTraps = overIn.Concat(trapPlates.GroupBy(p => p.Cell).Where(g => g.All(p => costs[p.Guid].Takes)).Select(g => g.Key)).ToHashSet();

            // The legs in other rooms that the walls of those rooms' plates meet, and no other plate's (a plate by a doorway walls the room beyond it too): walked straight with them, by the map's plate walls.
            var legsOver = new Dictionary<IReadOnlySet<uint>, IReadOnlySet<(int In, int Out)>>(ReferenceEqualityComparer.Instance);
            IReadOnlySet<(int In, int Out)>? LegsOver(IReadOnlySet<uint> over)
            {
                if (Reach?.PlateWall is not { } wall)
                {
                    return null;
                }

                if (!legsOver.TryGetValue(over, out var found))
                {
                    var plates = objects.Where(o => o.Kind == "plate").Select(p => (Plate: p, Reach: wall(p))).ToArray();
                    var set = new HashSet<(int In, int Out)>();
                    foreach (var leg in (map.Legs ?? []).Where(l => l.Metres is null && l.Out >= 0 && l.Out < map.Ways.Count))
                    {
                        Vector3? from = leg.In >= 0 ? (leg.In < map.Ways.Count ? map.Ways[leg.In].Push : null) : leg.In == -1 ? map.Header.ArrivalPoint : -2 - leg.In < map.Inner.Count ? map.Inner[-2 - leg.In].DestinationPoint : null;
                        if (from is not { } a)
                        {
                            continue;
                        }

                        var b = StartOf(map.Ways[leg.Out]);
                        var met = plates.Where(p => PlateMeets(p.Plate, p.Reach, a, b)).ToArray();
                        if (met.Length > 0 && met.All(p => over.Contains(p.Plate.Cell)))
                        {
                            set.Add((leg.In, leg.Out));
                        }
                    }

                    legsOver[over] = found = set;
                }

                return found;
            }

            string? arrivalWhy = null;
            RouteWalk safe = new([], [], overIn, false), trapped = safe;
            bool DoorsOpen(MapWay w, IReadOnlySet<uint> pulled) => !inWay.TryGetValue(w, out var ds) || ds.All(d => DoorAnswer(d, StartOf(w), pick, pulled).Open);

            // The levers and plates she reaches open their doors: walked again until no new one is reached.
            RouteWalk Fix(IReadOnlySet<uint> over, bool overTrap)
            {
                var pulled = new HashSet<uint>();
                var rounds = new Dictionary<uint, int>();
                Dictionary<uint, (float Metres, Vector3 Entry, float Need, float Drop, uint? From)> walk = [];
                for (var round = 0; round < 16; round++)
                {
                    walk = arrivalWhy is null ? SpotFacts.Distances(map, [start], reverse: false, w => Opens(w) && DoorsOpen(w, pulled), p => Safe(p.Wakes, p.Destination, p.DestinationPoint, p.Reaches), overPlatesIn: over, overLegs: LegsOver(over)) : [];
                    var more = openers.Where(l => !pulled.Contains(l.Guid) && walk.ContainsKey(l.WalkCell)).Select(l => l.Guid).ToArray();
                    if (more.Length == 0)
                    {
                        break;
                    }

                    pulled.UnionWith(more);
                    foreach (var g in more)
                    {
                        rounds[g] = round;
                    }
                }

                return new RouteWalk(walk, pulled, over, overTrap, rounds);
            }

            // The world at a goal's step: the arrival's own pack, as the ranking's walk judges it; then her walk without crossing a trap plate, and the one that crosses those she takes.
            void Prepare(IReadOnlySet<uint>? absent)
            {
                SetAbsent(absent);
                arrivalWhy = null;
                if (start.Cell == map.Header.Arrival && map.ArrivalWakes is { Count: > 0 } here2 && PackOf(here2, map.Header.Arrival, map.Header.ArrivalPoint, map.ArrivalReaches) is { Count: > 0 } met)
                {
                    arrivalWhy = Judge(met.Select(s => _slots[s].Wcid), her, asked);
                }

                safe = Fix(overIn, false);
                trapped = overTraps.SetEquals(overIn) ? safe : Fix(overTraps, true);
            }

            var verdicts = new List<RouteVerdict>();
            IReadOnlySet<uint>? prepared = null;
            for (var g = 0; g < goals.Count; g++)
            {
                var goal = goals[g];
                if (g == 0 || !(goal.Absent ?? new HashSet<uint>()).SetEquals(prepared ?? new HashSet<uint>()))
                {
                    Prepare(goal.Absent);
                    prepared = goal.Absent;
                }

                var verdict = JudgeGoal(goal);
                var gone = goal.Absent is { Count: > 0 } off ? map.Slots.Where(s => off.Contains(s.Generator)).DistinctBy(s => s.Id).GroupBy(s => s.Name, StringComparer.Ordinal).Select(x => $"{x.Count()} {x.Key}").ToArray() : [];
                verdicts.Add(gone.Length > 0 ? verdict with { Notes = [$"not standing at this step (their generators' events are off): {string.Join(", ", gone)}", .. verdict.Notes] } : verdict);
            }

            return verdicts;

            string[] Fired(MapObject plate) => [.. objects.Where(o => o.Guid != plate.Guid && o.Links.Contains(plate.Guid)).Select(o => $"{o.Name} (weenie {o.Wcid}, 0x{o.Guid:X8})")];

            // The trap plates a walk over these rooms steps on: in a room it walks over plates, a leg from where it came in to where it goes on that no way round the room's walls takes (the map's legs).
            List<MapObject> Crossed(IReadOnlyList<uint> rooms, Func<MapWay, bool> allowed, bool overTrap)
            {
                var crossed = new List<MapObject>();
                foreach (var (_, room, walled) in Steps(rooms, allowed))
                {
                    if (walled && overTrap && trapCells.Contains(room))
                    {
                        crossed.AddRange(trapPlates.Where(p => p.Cell == room && !crossed.Contains(p)));
                    }
                }

                return crossed;
            }

            // Each trap plate stepped on, with its cost; true when any asks for a stop.
            bool NoteTraps(IEnumerable<MapObject> plates, List<string> notes, string on)
            {
                var stop = false;
                foreach (var plate in plates)
                {
                    var cost = costs[plate.Guid];
                    notes.Add($"{on}she steps on a trap plate, no way round it on the maps: {cost.Note}");
                    foreach (var s in cost.Stops)
                    {
                        notes.Add($"  a stop after it: {s}");
                        stop = true;
                    }
                }

                return stop;
            }

            // Where a lever stands that her walk does not reach before its door: no room of the map, reached by no walk, behind the door itself, or past her limits.
            string LeverWhere(RouteDoor door, RouteWalk st, IReadOnlySet<uint> seen)
            {
                var parts = new List<string>();
                var free = SpotFacts.Distances(map, [start], reverse: false, overPlates: true);
                foreach (var l in door.Links.Where(l => l.Kind is "lever" or "plate" && !st.Pulled.Contains(l.Guid)))
                {
                    var name = string.Create(CultureInfo.InvariantCulture, $"its {(l.Kind == "plate" ? "plate" : "lever")} 0x{l.Guid:X8} at ({l.Point.X:0.#}, {l.Point.Y:0.#}, {l.Point.Z:0.#}) in 0x{l.Cell:X8}");
                    if (l.StandsIn is null && map.Rooms.Count > 0 && !map.Rooms.Any(r => r.Cell == l.Cell))
                    {
                        var below = map.Rooms.Where(r => r.Cell >> 16 == l.Cell >> 16 && r.Middle.Z <= l.Point.Z + 0.5f).OrderBy(r => new Vector2(r.Middle.X - l.Point.X, r.Middle.Y - l.Point.Y).Length()).FirstOrDefault();
                        var under = below is null ? string.Empty : string.Create(CultureInfo.InvariantCulture, $"; the nearest room under it, 0x{below.Cell:X8}, has its floor {l.Point.Z - below.Middle.Z:0.#} m below and its middle {new Vector2(below.Middle.X - l.Point.X, below.Middle.Y - l.Point.Y).Length():0.#} m across");
                        if (below is not null && Reach is { } body && body.Lever(l) is { } lb && UnderDistance(below.Middle.Z, l.Point, body.HerRadius, body.HerHeight, lb.Radius) is var least && least > lb.UseRadius)
                        {
                            parts.Add(string.Create(CultureInfo.InvariantCulture, $"{name}: a cell that is no room of the map{under}. She cannot pull it from there: standing right under it she is {least:0.0} m from it by ACE's use check (Position.CylinderDistance: her radius {body.HerRadius:0.00} m and height {body.HerHeight:0.00} m, its radius {lb.Radius:0.00} m), more than its UseRadius {lb.UseRadius:0.0} m (WorldObject_Use.IsWithinUseRadiusOf)"));
                        }
                        else
                        {
                            parts.Add(below is null
                                ? $"{name}: a cell that is no room of the map (a maps gap: the lever's room is not joined)"
                                : $"{name}: a cell that is no room of the map{under}. TODO(route-lever-above): whether she pulls it from there is ACE's use check (the cylinder distance within its UseRadius, WorldObject_Use.IsWithinUseRadiusOf), not worked out here: no body numbers, or right under it she is within reach");
                        }
                    }
                    else if (!free.ContainsKey(l.WalkCell))
                    {
                        parts.Add($"{name}: no walk of the map reaches it from 0x{start.Cell:X8}, whatever her limits");
                    }
                    else if (!SpotFacts.Distances(map, [start], reverse: false, w => !(inWay.TryGetValue(w, out var ds) && ds.Contains(door)), overPlates: true).ContainsKey(l.WalkCell))
                    {
                        parts.Add($"{name}: it stands behind this door, and every walk to it passes the door");
                    }
                    else
                    {
                        var on = Explain([(l.WalkCell, l.Point)], new HashSet<uint>(seen) { door.Guid }) is { } way ? string.Join("; ", way.Why) : "no walk";
                        parts.Add($"{name}: a walk reaches it with her limits aside, and on it she meets ({on})");
                    }
                }

                return parts.Count > 0 ? $"; {string.Join("; ", parts)}" : string.Empty;
            }

            // The shortest walk to one of the targets with her limits aside (over the trap plates she takes; failing that, over every plate no way round avoids), and what stops her on it; null when no walk of the map reaches one.
            (List<string> Why, IReadOnlyList<uint> Rooms, List<RouteDoor> Doors, List<string> Traps)? Explain((uint Cell, Vector3? Point)[] targets, IReadOnlySet<uint> seen, Func<MapWay, bool>? round = null)
            {
                var free = SpotFacts.Distances(map, [start], reverse: false, round, overPlatesIn: overTraps, overLegs: LegsOver(overTraps));
                var near = targets.Where(t => free.ContainsKey(t.Cell)).Select(t => (t.Cell, t.Point)).FirstOrDefault();
                var overPlates = false;
                if (near.Cell == 0)
                {
                    free = SpotFacts.Distances(map, [start], reverse: false, round, overPlates: true);
                    near = targets.Where(t => free.ContainsKey(t.Cell)).Select(t => (t.Cell, t.Point)).FirstOrDefault();
                    overPlates = near.Cell != 0;
                }

                if (near.Cell == 0)
                {
                    return null;
                }

                var freeRooms = RoomsTo(free, near.Cell);
                var why = new List<string>();
                var blockedDoors = new List<RouteDoor>();
                foreach (var way in WaysOf(freeRooms, _ => true))
                {
                    if (inWay.TryGetValue(way, out var ds))
                    {
                        foreach (var d in ds.Where(d => !blockedDoors.Contains(d)))
                        {
                            var answer = DoorAnswer(d, StartOf(way), pick, trapped.Pulled, trapped.Rounds);
                            blockedDoors.Add(d);
                            if (!answer.Open)
                            {
                                why.Add(answer.Note + (d.Usable ? string.Empty : seen.Contains(d.Guid) ? " (the door this walk is for)" : LeverWhere(d, trapped, seen)));
                            }
                        }
                    }

                    if (way.NeedMetres is { } need and > 0f && (her.JumpFlightMetres is not { } flight || flight < need))
                    {
                        why.Add(string.Create(CultureInfo.InvariantCulture, $"a jump from 0x{way.From:X8} to 0x{way.To:X8} needing {need:0.##} m, which her flight ({her.JumpFlightMetres:0.##} m) does not clear"));
                    }
                    else if (MapWayLegs.IsLeg(way) && Legs?.Invoke(way) is { } legProof && (!legProof.Walked || !FallLeaves(legProof)))
                    {
                        why.Add(LegNote(way, legProof));
                    }

                    if (way.DropMetres is { } fall && FallDamage(fall) is var hurt and > 0 && (her.MaxHealth is not { } health || hurt >= health))
                    {
                        why.Add(string.Create(CultureInfo.InvariantCulture, $"a drop of {fall:0.#} m from 0x{way.From:X8}: ACE's falling damage {hurt:0} kills her"));
                    }

                    if (way.Wakes is { Count: > 0 } wakes && PackOf(wakes, way.To, way.Push, way.Reaches) is { Count: > 0 } pack && SpotRanking.Judge(pack.Select(s => _slots[s].Wcid), her, asked) is { } packWhy)
                    {
                        why.Add(string.Create(CultureInfo.InvariantCulture, $"the pack coming into 0x{way.To:X8}: {packWhy}"));
                    }
                }

                if (overPlates)
                {
                    foreach (var plate in trapPlates.Where(p => freeRooms.Contains(p.Cell) && !overTraps.Contains(p.Cell) && !costs[p.Guid].Takes))
                    {
                        var cost = costs[plate.Guid];
                        why.Add(cost.Known ? $"a trap plate across the walk with no way round it, which she cannot take: {cost.Note}" : $"a trap plate across the walk with no way round it: {cost.Note}");
                    }
                }

                // The trap plates she takes on that walk, with their costs, after what stops her.
                var takes = new List<string>();
                NoteTraps(Crossed(freeRooms, _ => true, true).Where(p => costs[p.Guid].Takes), takes, string.Empty);
                if (why.Count == 0)
                {
                    why.Add(WhereCut(freeRooms) ?? "no single way on the shortest walk stops her, and her own walk reaches every room of it: TODO(route-cut-unnamed)");
                }

                return ([.. why.Distinct(StringComparer.Ordinal)], freeRooms, blockedDoors, takes);
            }

            // Where her own walk leaves the shortest one: the first of its rooms she does not reach, and why each way into it from the room before is not hers there (a rule of her walk, a door, or the leg inside that room from
            // where she came in, which a plate's wall meets). Her walk keeps one way into each room, the shortest of hers, so a room she reaches by another way than the shortest walk's can leave her no leg on.
            string? WhereCut(IReadOnlyList<uint> rooms)
            {
                var hers = trapped.Rooms;
                var at = Enumerable.Range(1, Math.Max(0, rooms.Count - 1)).FirstOrDefault(i => hers.ContainsKey(rooms[i - 1]) && !hers.ContainsKey(rooms[i]));
                if (at == 0)
                {
                    return null;
                }

                var (prev, cell) = (rooms[at - 1], rooms[at]);
                var reasons = new List<string>();
                foreach (var way in map.Ways.Where(w => w.From == prev && w.To == cell).OrderBy(w => w.Length))
                {
                    var name = $"{way.Kind} 0x{prev:X8} to 0x{cell:X8}";
                    if (Refusal(way) is { } refused)
                    {
                        reasons.Add($"{name}: {refused}");
                    }
                    else if (inWay.TryGetValue(way, out var ds) && ds.Select(d => DoorAnswer(d, StartOf(way), pick, trapped.Pulled, trapped.Rounds)).FirstOrDefault(a => !a.Open) is { Note: { } shut })
                    {
                        reasons.Add($"{name}: {shut}");
                    }
                    else if (!trapped.Over.Contains(prev) && hers[prev].From is { } came)
                    {
                        // The way her walk came into the room by: the one whose landing is where it entered.
                        var entry = hers[prev].Entry;
                        var by = map.Ways.FirstOrDefault(w => w.From == came && w.To == prev && Vector3.Distance(w.Push, entry) < 0.05f);
                        reasons.Add(string.Create(CultureInfo.InvariantCulture, $"{name}: her walk comes into 0x{prev:X8} from 0x{came:X8}{(by is null ? string.Empty : $" by its {by.Kind}")}, and a plate's wall meets every way round inside 0x{prev:X8} from there to it (the map's legs)"));
                    }
                }

                // The shortest walk's own way into the room before, when it is not hers.
                if (at >= 2 && hers[prev].From != rooms[at - 2])
                {
                    foreach (var way in map.Ways.Where(w => w.From == rooms[at - 2] && w.To == prev).OrderBy(w => w.Length))
                    {
                        var name = $"{way.Kind} 0x{rooms[at - 2]:X8} to 0x{prev:X8}";
                        if (Refusal(way) is { } refused)
                        {
                            reasons.Add($"the shortest walk's way into 0x{prev:X8}, {name}: {refused}");
                        }
                        else if (inWay.TryGetValue(way, out var ds) && ds.Select(d => DoorAnswer(d, StartOf(way), pick, trapped.Pulled, trapped.Rounds)).FirstOrDefault(a => !a.Open) is { Note: { } shut })
                        {
                            reasons.Add($"the shortest walk's way into 0x{prev:X8}, {name}: {shut}");
                        }
                    }
                }

                return reasons.Count == 0
                    ? null
                    : string.Create(CultureInfo.InvariantCulture, $"her walk reaches 0x{prev:X8} but not 0x{cell:X8}, the next room of the shortest walk: {string.Join("; ", reasons)}");
            }

            RouteVerdict JudgeGoal(RouteGoal goal)
            {
                var targets = goal.Exit ? map.Exits.Select(e => (Cell: e.Cell, Point: (Vector3?)e.Point)).ToArray() : [(Cell: goal.Cell, Point: goal.Point)];
                if (targets.Length == 0)
                {
                    return new RouteVerdict(goal, NotKnownYet, null, [], ["TODO(route-no-exit): the map lists no exit portal: the way out is a recall or a portal the maps do not hold"], []);
                }

                if (arrivalWhy is not null)
                {
                    return new RouteVerdict(goal, Blocked, null, [], [$"unsafe at the arrival: {arrivalWhy}"], []);
                }

                // A way round the trap plates first; the walk over the ones she takes only when none reaches.
                var st = targets.Any(t => safe.Rooms.ContainsKey(t.Cell)) ? safe : trapped;
                var walk = st.Rooms;
                (uint Cell, Vector3? Point)? best = null;
                var metres = float.MaxValue;
                foreach (var t in targets.Where(t => walk.ContainsKey(t.Cell)))
                {
                    var m = SpotFacts.Walked(walk, t.Cell, t.Point ?? walk[t.Cell].Entry);
                    if (m < metres)
                    {
                        (best, metres) = (t, m);
                    }
                }

                if (best is { } reached)
                {
                    var rooms = RoomsTo(walk, reached.Cell);
                    var notes = new List<string>();
                    var onWay = new List<RouteDoor>();
                    var stops = false;
                    var todo = false;
                    var largest = 0;
                    var stepped = new HashSet<uint>();
                    bool Allowed(MapWay w) => Opens(w) && DoorsOpen(w, st.Pulled);
                    Dictionary<uint, (float Metres, Vector3 Entry, float Need, float Drop, uint? From)> From(MapObject o) =>
                        SpotFacts.Distances(map, [(o.WalkCell, o.Point)], reverse: false, Allowed, p => Safe(p.Wakes, p.Destination, p.DestinationPoint, p.Reaches), overPlatesIn: st.Over, overLegs: LegsOver(st.Over));
                    foreach (var way in WaysOf(rooms, Allowed))
                    {
                        if (inWay.TryGetValue(way, out var ds))
                        {
                            foreach (var d in ds.Where(d => !onWay.Contains(d)))
                            {
                                var answer = DoorAnswer(d, StartOf(way), pick, st.Pulled, st.Rounds);
                                stops |= answer.Stop;
                                onWay.Add(d);
                                notes.Add(answer.Note);
                                if (answer.Stop && FirstPulled(d.Links.Where(l => walk.ContainsKey(l.WalkCell)), st.Pulled, st.Rounds) is { } lever)
                                {
                                    // The pull (or the step on the plate) and the walk from it to the door must fit in the door's reset, at her run.
                                    var what = lever.Kind == "plate" ? "plate" : "lever";
                                    if (lever.Kind == "plate" && objects.Where(o => o.Guid != d.Guid && o.Links.Contains(lever.Guid)).Select(o => $"{o.Name} (weenie {o.Wcid}, 0x{o.Guid:X8})").ToArray() is { Length: > 0 } fired)
                                    {
                                        notes.Add($"  the same plate fires {string.Join(", ", fired)}");
                                    }

                                    // The trip to it: her walk from the start, over the trap plates it steps on.
                                    var trip = RoomsTo(walk, lever.WalkCell);
                                    notes.Add(string.Create(CultureInfo.InvariantCulture, $"  the trip to the {what}: {SpotFacts.Walked(walk, lever.WalkCell, lever.Point):0} m from 0x{start.Cell:X8} over {trip.Count} rooms"));
                                    stops |= NoteTraps(Crossed(trip, Allowed, st.OverTraps).Where(p => stepped.Add(p.Guid)), notes, "  on the trip to it, ");

                                    var fromLever = From(lever);
                                    var back = SpotFacts.Walked(fromLever, way.From, StartOf(way));
                                    notes.Add(back < 0
                                        ? $"  her walk from the {what} back to the door is not found: whether it fits in the reset is not known yet"
                                        : her.RunMetresPerSecond is { } run and > 0
                                        ? string.Create(CultureInfo.InvariantCulture, $"  the walk from the {what} to the door: {back:0} m, {back / run:0} s at her run ({run:0.00} m/s){(back / run > d.ResetSeconds ? $": more than the door's {d.ResetSeconds:0} s reset" : $", within its {d.ResetSeconds:0} s reset")}")
                                        : $"  her run speed is not known: whether the walk from the {what} fits in the reset is not known yet");
                                    todo |= back < 0 || her.RunMetresPerSecond is not { } r2 || r2 <= 0 || back / r2 > d.ResetSeconds;

                                    // A chain: a door that opens only by its own lever, passed again on the way back from this one, must still be open then.
                                    if (back >= 0 && her.RunMetresPerSecond is { } run2 and > 0)
                                    {
                                        foreach (var back2 in WaysOf(RoomsTo(fromLever, way.From), Allowed))
                                        {
                                            foreach (var d2 in inWay.GetValueOrDefault(back2) ?? [])
                                            {
                                                if (d2 == d || d2.Usable || FirstPulled(d2.Links, st.Pulled, st.Rounds) is not { } lever2)
                                                {
                                                    continue;
                                                }

                                                var since = SpotFacts.Walked(From(lever2), lever.WalkCell, lever.Point) + SpotFacts.Walked(fromLever, back2.From, StartOf(back2));
                                                var late = since / run2 > d2.ResetSeconds;
                                                notes.Add(string.Create(CultureInfo.InvariantCulture, $"  a chain: {d2.Name} ({d2.Wcid}, 0x{d2.Guid:X8}), opened by its {(lever2.Kind == "plate" ? "plate" : "lever")} 0x{lever2.Guid:X8} before this {what}, is passed again on the way back: {since:0} m, {since / run2:0} s after its pull{(late ? $": more than its {d2.ResetSeconds:0} s reset, so it has shut" : $", within its {d2.ResetSeconds:0} s reset")}"));
                                                todo |= late;
                                            }
                                        }
                                    }
                                }
                            }
                        }

                        if (way.Kind == "arrival")
                        {
                            notes.Add(string.Create(CultureInfo.InvariantCulture, $"the portal puts her in 0x{way.From:X8} and the physics stands her in 0x{way.To:X8}{(way.DropMetres is { } fall ? $" after a fall of {fall:0.#} m (falling damage {FallDamage(fall):0})" : string.Empty)}: no walk"));
                        }
                        else if (MapWayLegs.IsLeg(way))
                        {
                            if (Legs?.Invoke(way) is { } proof)
                            {
                                notes.Add(LegNote(way, proof));
                            }
                            else
                            {
                                todo = true;
                                notes.Add(string.Create(CultureInfo.InvariantCulture, $"{WayName(way)}: TODO(route-jumps): no dats, so her body's walk of it is not known yet (pass --dat-dir)"));
                            }
                        }

                        if (way.Wakes is { Count: > 0 } wakes)
                        {
                            largest = Math.Max(largest, PackOf(wakes, way.To, way.Push, way.Reaches).Count);
                        }
                    }

                    stops |= NoteTraps(Crossed(rooms, Allowed, st.OverTraps).Where(p => stepped.Add(p.Guid)), notes, string.Empty);
                    notes.Add(string.Create(CultureInfo.InvariantCulture, $"the largest pack her walk meets coming into a room: {largest}, which she survives (the ranking's rule)"));
                    var stand = map.Candidates.Where(c => c.Cell == reached.Cell).OrderBy(c => Vector3.Distance(c.Point, reached.Point ?? c.Point)).FirstOrDefault();
                    if (stand is not null)
                    {
                        var unsafeShots = new List<int>();
                        var spot = Score(stand, unsafeShots);
                        var risky = unsafeShots.Select(id => _slots[id]).Where(s => her.Hunts(s.Wcid) && her.Kills.TryGetValue(s.Wcid, out var k) && IsTarget(k, her.DeathBar)).ToArray();
                        notes.Add(risky.Length > 0
                            ? $"there: a bolt at {risky.Length} creatures in a clear line brings a pack she is not judged to survive ({string.Join(", ", risky.GroupBy(s => s.Name, StringComparer.Ordinal).Select(g => $"{g.Count()} {g.Key}"))}); the fight shoots what is in line"
                            : $"there: {(spot.Survives ? "every shot in line is one she survives" : spot.Reason)}");
                        todo |= risky.Length > 0;
                    }

                    var verdict = todo ? NotKnownYet : stops ? PassesWithStops : Passes;
                    return new RouteVerdict(goal, verdict, MathF.Round(metres, 1), rooms, notes, onWay);
                }

                // Not reached: the shortest walk with her limits aside, and what stops her on it.
                if (Explain(targets, new HashSet<uint>()) is not { } explained)
                {
                    return new RouteVerdict(goal, Blocked, null, [], [string.Create(CultureInfo.InvariantCulture, $"the map has no way from 0x{start.Cell:X8} to {(goal.Exit ? "an exit" : $"0x{goal.Cell:X8}")}, whatever her limits ({(goal.Exit ? "the exits' cells" : map.Rooms.Any(r => r.Cell == goal.Cell) ? "a room of the map" : "a cell that is no room of the map")}): its rooms are not joined there (a gap of the maps: a closed way, a link the maps do not read, or a missing cell)")], []);
                }

                // The doors that shut that walk, and the shortest walk round them: a door her walk does not open may have a way round it that is hers, or that meets another limit.
                var shut = explained.Doors.Where(d => !DoorAnswer(d, d.Point, pick, trapped.Pulled, trapped.Rounds).Open || !d.Usable && FirstPulled(d.Links, trapped.Pulled, trapped.Rounds) is null).ToHashSet();
                var roundShut = shut.Count > 0 ? Explain(targets, new HashSet<uint>(), w => !(inWay.TryGetValue(w, out var ds) && ds.Any(shut.Contains))) : null;
                string[] around = roundShut is { } r
                    ? [.. r.Why.Select(w => $"round {(shut.Count == 1 ? "that door" : "those doors")}, the shortest way meets: {w}"), .. r.Traps.Select(t => "on the way round, " + t)]
                    : shut.Count > 0 ? [$"no way of the map goes round {(shut.Count == 1 ? "that door" : "those doors")}"] : [];
                return new RouteVerdict(goal, Blocked, null, explained.Rooms, [.. explained.Why.Select(w => "the shortest way, her limits aside, meets: " + w), .. explained.Traps.Select(t => "on that way, " + t), .. around], explained.Doors);
            }
        }

        private static bool Dispels(RouteTrap trap) => trap.Fires.Any(f => f.Spell is { DispelNumber: not null, DispelAlign: not 2, Beneficial: false });

        /// <summary>A walk from the start: each room's distance, the levers and plates it pulls, the rooms it walks over their plates in, and whether those take in the trap plates she can take.</summary>
        private sealed record RouteWalk(Dictionary<uint, (float Metres, Vector3 Entry, float Need, float Drop, uint? From)> Rooms, HashSet<uint> Pulled, IReadOnlySet<uint> Over, bool OverTraps, IReadOnlyDictionary<uint, int>? Rounds = null);

        /// <summary>The opener of a door her walk pulled first (the walk's round it was reached in): a lever behind the door is reached only after another opened it, and is not what opens it.</summary>
        private static MapObject? FirstPulled(IEnumerable<MapObject> links, IReadOnlySet<uint> pulled, IReadOnlyDictionary<uint, int>? rounds) =>
            links.Where(l => l.Kind is "lever" or "plate" && pulled.Contains(l.Guid)).OrderBy(l => rounds?.GetValueOrDefault(l.Guid, int.MaxValue) ?? 0).FirstOrDefault();

        /// <summary>The rooms of a walk to <paramref name="cell"/>, the start's first.</summary>
        private static IReadOnlyList<uint> RoomsTo(Dictionary<uint, (float Metres, Vector3 Entry, float Need, float Drop, uint? From)> walk, uint cell)
        {
            var rooms = new List<uint>();
            for (uint? at = cell; at is { } here && walk.ContainsKey(here) && rooms.Count <= walk.Count; at = walk[here].From)
            {
                rooms.Add(here);
            }

            rooms.Reverse();
            return rooms;
        }

        /// <summary>
        /// The way taken between each two rooms of a walk: the shortest one <paramref name="allowed"/> lets through whose leg in the room from the way before is no wall with no way round (the map's legs), else the shortest it lets through;
        /// a portal within the dungeon joins two rooms no way joins.
        /// </summary>
        private IEnumerable<MapWay> WaysOf(IReadOnlyList<uint> rooms, Func<MapWay, bool> allowed)
        {
            foreach (var (way, _, _) in Steps(rooms, allowed))
            {
                if (way is not null)
                {
                    yield return way;
                }
            }
        }

        /// <summary>Each step of a walk over <paramref name="rooms"/>: the way out of each room (null for a portal), the room, and whether the leg across it from the way before is a wall with no way round.</summary>
        private IEnumerable<(MapWay? Way, uint Room, bool Walled)> Steps(IReadOnlyList<uint> rooms, Func<MapWay, bool> allowed)
        {
            if (_wayIndex is null)
            {
                _wayIndex = new Dictionary<MapWay, int>(ReferenceEqualityComparer.Instance);
                for (var i = 0; i < map.Ways.Count; i++)
                {
                    _wayIndex[map.Ways[i]] = i;
                }
            }

            _legMetres ??= (map.Legs ?? []).GroupBy(l => (l.In, l.Out)).ToDictionary(g => g.Key, g => g.First().Metres);
            var into = -1; // the walk's start (the map's arrival entry, or a source)
            bool Walled(MapWay w) => _legMetres.TryGetValue((into, _wayIndex[w]), out var m) && m is null;
            for (var i = 1; i < rooms.Count; i++)
            {
                var (a, b) = (rooms[i - 1], rooms[i]);
                var ways = map.Ways.Where(w => w.From == a && w.To == b && allowed(w)).OrderBy(w => w.Length).ToArray();
                if ((ways.FirstOrDefault(w => !Walled(w)) ?? ways.FirstOrDefault()) is { } way)
                {
                    yield return (way, a, Walled(way));
                    into = _wayIndex[way];
                }
                else if (map.Inner.Select((p, k) => (p, k)).FirstOrDefault(x => x.p.Cell == a && x.p.Destination == b) is { p: not null } portal)
                {
                    yield return (null, a, false);
                    into = -2 - portal.k;
                }
            }
        }

        private Dictionary<MapWay, int>? _wayIndex;

        private Dictionary<(int In, int Out), float?>? _legMetres;
    }
}
