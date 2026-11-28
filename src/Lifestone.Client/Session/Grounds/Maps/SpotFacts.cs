using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Data.Animation;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Grounds.Maps;

/// <summary>What the spot facts ask of the world: the host's physics and dats (the world walk's maps verb, or a test's).</summary>
public interface ISpotWorld : IReachWorld
{
    /// <summary>The floor point a body stands on at <paramref name="at"/> in <paramref name="cell"/> (a placement that holds, on ground the route check's probe finds), or null.</summary>
    /// <param name="cell">The room.</param>
    /// <param name="at">The point, landblock-local, on its floor.</param>
    Vector3? Stands(uint cell, Vector3 at);

    /// <summary>The body of a creature kind (its Setup times its scale), or null when it does not load.</summary>
    /// <param name="wcid">The kind.</param>
    ShotBody? BodyOf(uint wcid);

    /// <summary>The cells the dats list as visible from <paramref name="cell"/>; empty for an unknown cell.</summary>
    /// <param name="cell">The cell.</param>
    IReadOnlyCollection<uint> Visible(uint cell);

    /// <summary>How far an object's collision shape reaches from its origin, seen from above (its Setup's spheres' offsets and radii times its scale), or null when its Setup does not load.</summary>
    /// <param name="setup">The Setup.</param>
    /// <param name="scale">The object's scale.</param>
    float? FootprintOf(uint setup, float scale);
}

/// <summary>The spot facts' own settings: none is a game fact (each is how finely the converter looks).</summary>
public sealed record SpotFactOptions
{
    /// <summary>The spacing of the grid of points tried on a room's floor, in metres.</summary>
    public float GridMetres { get; init; } = 1f;

    /// <summary>How many points of a room the bolt lines are swept from (the best by the cheap facts, <see cref="SpotFacts"/>' first thinning).</summary>
    public int SweptPerRoom { get; init; } = 12;

    /// <summary>How many candidates a room keeps after the sweeps.</summary>
    public int KeptPerRoom { get; init; } = 4;

    /// <summary>How far the cover is measured along each direction, in metres.</summary>
    public float CoverCapMetres { get; init; } = 20f;

    /// <summary>The step of the cover's march, in metres.</summary>
    public float CoverStepMetres { get; init; } = 0.25f;
}

/// <summary>
/// The places a fight could be stood at in a dungeon, with the facts a ranking reads (M7 head start, docs/dungeon-maps.md; the rules in cache/m7/maps/s0-facts.md, each at ACE @95ef426d):
/// <list type="bullet">
/// <item><b>Lines.</b> A slot she can hit: within the cast range's cap (<see cref="FightScenario.MaxRange"/>, ACE's <c>MaxRadarRange_Outdoors</c>, which <c>Player.VerifySpellRange</c> applies indoors too, Player_Magic.cs:481-506) in the plane,
/// in a cell visible from hers or hers from its (the dats' lists: no line runs between cells neither lists), and a bolt swept from ACE's launch point flies clear to it (<see cref="IReachWorld.Clear"/>). Only clear lines are kept.</item>
/// <item><b>Wakes.</b> A slot whose creature notices her standing there: ACE's <c>Player.CheckMonsters</c> on her every move (Player_Monster.cs:17-31): a creature in a cell visible either way, within its VisualAwarenessRange (its own,
/// else ACE's 18 m) times the server's <c>mob_awareness_range</c>, as the bestiary answers it (<see cref="Bestiary.Alerting"/>), by ACE's cylinder distance (<see cref="BoltLaunch.CylinderDistance"/>), and
/// no Tolerance bit that keeps it idle (<see cref="WakeBlockingTolerance"/>).</item>
/// <item><b>Alerts</b> (on each slot). The slots its creature wakes when it wakes (ACE's <c>AlertFriendly</c>, Monster_Awareness.cs:441-495, one hop): in a cell visible from its cell, of its CreatureType or of its FriendType, within the
/// other's AuralAwarenessRange (else its visual range) times the server's scale, with no Tolerance bit that keeps the other out (<see cref="AlertBlockingTolerance"/>).</item>
/// <item><b>Doorways, cover, the walk.</b> The widths of the ways into the room; how far the room's floor runs in eight directions; the metres walked over the map's ways from the arrival and to the nearest way out.</item>
/// </list>
/// A room's points are a grid on its floors (<see cref="SpotFactOptions.GridMetres"/>) where a body stands; the points no other beats on lines in reach and wakes are swept, and of those, the points no other beats on clear lines and
/// wakes are kept. ACE also asks that a creature be Attackable or have a TargetingTactic (<c>Creature.AlertMonster</c>, Creature_Combat.cs:1129-1132); the bestiary holds neither, so every slot's creature is counted here and the
/// ranking sorts them by the simulator's numbers (<see cref="SpotKill.Attackable"/>, <see cref="SpotKill.FightsUnharmed"/>). The walk in's packs are read where it enters each room on the way (<see cref="MapCandidate.ApproachPacks"/>).
/// </summary>
public static class SpotFacts
{
    /// <summary>The Tolerance bits that keep a creature from noticing a player (NoAttack 1, Appraise 2, Provoke 8, Retaliate 64, Monster 128: Monster_Awareness.cs:330-371, Player_Monster.cs:17-31; cache/m7/maps/s0-facts.md).</summary>
    public const int WakeBlockingTolerance = 1 | 2 | 8 | 64 | 128;

    /// <summary>The Tolerance bits that keep a creature from answering a friend's alert (NoAttack 1, Provoke 8: Monster_Awareness.cs:441-495).</summary>
    public const int AlertBlockingTolerance = 1 | 8;

    private static readonly Vector2[] Directions = [.. Enumerable.Range(0, 8).Select(k => new Vector2(MathF.Cos(k * MathF.PI / 4f), MathF.Sin(k * MathF.PI / 4f)))];

    /// <summary>The map with its slots' alerts and its candidates.</summary>
    /// <param name="map">A map with rooms, ways and slots (<see cref="DungeonMapBuilder.Build"/>).</param>
    /// <param name="world">The host's physics and dats.</param>
    /// <param name="options">The settings, or null for the defaults.</param>
    public static DungeonMap With(DungeonMap map, ISpotWorld world, SpotFactOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(world);
        options ??= new SpotFactOptions();
        if (map.Slots.Count == 0)
        {
            return map with { Candidates = [] };
        }

        var kinds = map.Slots.Select(s => s.Wcid).Distinct().ToDictionary(w => w, w => Kind.Of(w, world));
        var notes = new List<string>(map.Notes);
        foreach (var (wcid, kind) in kinds.Where(k => k.Value.Body is null).OrderBy(k => k.Key))
        {
            notes.Add($"TODO(maps-no-body): creature {wcid}'s Setup does not load: it is counted as noticing no one and alerting no one");
        }

        bool Sees(uint a, uint b) => a == b || world.Visible(a).Contains(b) || world.Visible(b).Contains(a);
        bool SeesFrom(uint from, uint to) => from == to || world.Visible(from).Contains(to); // AlertFriendly reads the waker's own cell's set
        var slots = map.Slots.Select(s => s with { Alerts = Alerts(map.Slots, s, kinds, SeesFrom) }).ToArray();
        var byId = slots.DistinctBy(s => s.Id).ToDictionary(s => s.Id);

        var reach = FightScenario.MaxRange;

        // What a spot keeps clear of: a portal by the walks' own clearance (PortalKeepOff: its touch and a running body's stray), a pressure plate or a hot spot by its shape's footprint and her body's radius (PlateKeepOff).
        var keepOff = new List<(uint Cell, Vector3 Point, float Metres)>();
        foreach (var portal in map.Exits.Concat(map.Inner))
        {
            keepOff.Add((portal.Cell, portal.Point, PortalKeepOff.ClearanceMetres));
        }

        foreach (var hazard in (map.Objects ?? []).Where(o => o.Kind is "plate" or "hotspot"))
        {
            if (world.FootprintOf(hazard.Setup, hazard.Scale) is { } shape)
            {
                keepOff.Add((hazard.Cell, hazard.Point, shape + PlateKeepOff.BodyRadiusMetres));
            }
            else
            {
                notes.Add($"TODO(maps-object-setup): {hazard.Kind} {hazard.Name} 0x{hazard.Guid:X8}'s Setup does not load: spots keep clear of it by her body's radius alone");
                keepOff.Add((hazard.Cell, hazard.Point, PlateKeepOff.BodyRadiusMetres));
            }
        }

        bool Kept(uint cell, Vector3 at) => keepOff.Any(k => k.Cell >> 16 == cell >> 16 && MathF.Abs(k.Point.Z - at.Z) <= RoomPatches.StoreyMetres && Planar(k.Point, at) <= k.Metres);
        var approachMemo = new Dictionary<uint, IReadOnlyList<IReadOnlyList<int>>>();
        var wakeReach = Math.Max(reach, kinds.Values.Select(k => k.Sight).DefaultIfEmpty(0f).Max() + kinds.Values.Select(k => k.Body?.Radius ?? 0f).DefaultIfEmpty(0f).Max() + world.Player.Radius);
        var fromArrival = Distances(map, [(map.Header.Arrival, map.Header.ArrivalPoint)], reverse: false);
        var toExit = Distances(map, [(map.Header.Arrival, map.Header.ArrivalPoint), .. map.Exits.Select(e => (e.Cell, e.Point))], reverse: true);
        var candidates = new List<MapCandidate>();
        foreach (var room in map.Rooms.Where(r => !r.Ledge))
        {
            var (low, high) = Bounds(room);
            var near = slots.Where(s => s.Cell >> 16 == room.Cell >> 16 && Planar(Clamp(s.Point, low, high), s.Point) <= wakeReach && Sees(room.Cell, s.Cell)).ToArray();
            if (!near.Any(s => Planar(Clamp(s.Point, low, high), s.Point) <= reach))
            {
                continue;
            }

            // The grid: every point on the room's floors where a body stands, with the cheap facts.
            var points = new List<(Vector3 At, MapSlot[] InReach, int[] Wakes)>();
            for (var x = Snap(low.X, options.GridMetres); x <= high.X; x += options.GridMetres)
            {
                for (var y = Snap(low.Y, options.GridMetres); y <= high.Y; y += options.GridMetres)
                {
                    if (FloorZ(room, x, y) is not { } z || world.Stands(room.Cell, new Vector3(x, y, z)) is not { } at || Kept(room.Cell, at))
                    {
                        continue;
                    }

                    var me = new CellFrame(room.Cell, new AcFrame(at, Quaternion.Identity));
                    var inReach = near.Where(s => Planar(at, s.Point) <= reach).ToArray();
                    var wakes = near.Where(s => Wakes(me, world.Player, s, kinds[s.Wcid])).Select(s => s.Id).ToArray();
                    points.Add((at, inReach, wakes));
                }
            }

            var swept = Front(points, p => p.InReach.Length, p => p.Wakes.Length, options.SweptPerRoom)
                .Select(p =>
                {
                    var me = new CellFrame(room.Cell, new AcFrame(p.At, Quaternion.Identity));
                    var lines = p.InReach.Where(s => world.Clear(me, new CellFrame(s.Cell, new AcFrame(s.Point, Quaternion.Identity)), s.Wcid))
                        .Select(s => new MapLine(s.Id, MathF.Round(Planar(p.At, s.Point), 2), Clear: true)).ToArray();
                    return (p.At, Lines: lines, p.Wakes);
                })
                .Where(p => p.Lines.Length > 0)
                .ToList();
            foreach (var (at, lines, wakes) in Front(swept, p => p.Lines.Length, p => p.Wakes.Length, options.KeptPerRoom))
            {
                var reaches = ReachingAt(room.Cell, at, [.. wakes, .. lines.Select(l => l.Slot)]);
                var doorways = map.Ways.Where(w => w.To == room.Cell && w.Width is not null).Select(w => MathF.Round(w.Width!.Value, 2)).ToArray();
                var cover = Directions.Select(d => MathF.Round(Cover(room, at, d, options), 2)).ToArray();
                candidates.Add(new MapCandidate(candidates.Count, room.Cell, at, lines, wakes, doorways, cover, Walked(fromArrival, room.Cell, at), Walked(toExit, room.Cell, at), fromArrival.TryGetValue(room.Cell, out var walk) && walk.Need > 0 ? walk.Need : null,
                    Approach(room.Cell), walk.Drop > 0 ? walk.Drop : null) { Reaches = reaches });
            }
        }

        // The owner, 2026-11-20: the walk in is routed by the spawns, not by a hand list. Every way, every portal within the dungeon and the arrival carry the slots that notice her where they put her, so a ranking walks
        // only through the packs its character fights (SpotRanking's walk in).
        IReadOnlyList<int> NoticedAt(uint cell, Vector3 at)
        {
            var me = new CellFrame(cell, new AcFrame(at, Quaternion.Identity));
            return [.. slots.Where(s => s.Cell >> 16 == cell >> 16 && Sees(cell, s.Cell) && Wakes(me, world.Player, s, kinds[s.Wcid])).Select(s => s.Id)];
        }

        var ways = map.Ways.Select(w => NoticedAt(w.To, w.Push) is var noticed ? w with { Wakes = noticed, Reaches = ReachingAt(w.To, w.Push, noticed) } : w).ToArray();
        var inner = map.Inner.Select(p => NoticedAt(p.Destination, p.DestinationPoint) is var noticed ? p with { Wakes = noticed, Reaches = ReachingAt(p.Destination, p.DestinationPoint, noticed) } : p).ToArray();
        var arrivalWakes = NoticedAt(map.Header.Arrival, map.Header.ArrivalPoint);
        return map with
        {
            Slots = slots, Candidates = candidates, Notes = notes, Ways = ways, Inner = inner, ArrivalWakes = arrivalWakes, ArrivalReaches = ReachingAt(map.Header.Arrival, map.Header.ArrivalPoint, arrivalWakes),
        };

        // Of the slots she could meet at a point (those given and the friends they alert, one hop), the ones whose creature reaches her there (the reach rule, PackReach.Reaches).
        IReadOnlyList<int> ReachingAt(uint cell, Vector3 at, IEnumerable<int> met)
        {
            var me = new CellFrame(cell, new AcFrame(at, Quaternion.Identity));
            var all = new SortedSet<int>();
            foreach (var id in met)
            {
                all.Add(id);
                all.UnionWith(byId[id].Alerts ?? []);
            }

            return [.. all.Where(id => byId[id] is var s && new CellFrame(s.StandsIn ?? s.Cell, new AcFrame(s.Point, Quaternion.Identity)) is var from
                && PackReach.Reaches(world, in from, in me, s.Wcid, kinds[s.Wcid].Ranged))];
        }

        // The packs the walk from the arrival meets: at each room's entry on the way (the walks' tree, fromArrival), the slots that notice her there; one list a room, the arrival's first.
        IReadOnlyList<IReadOnlyList<int>> Approach(uint cell)
        {
            if (approachMemo.TryGetValue(cell, out var known))
            {
                return known;
            }

            approachMemo[cell] = []; // a guard while it is worked out
            if (!fromArrival.TryGetValue(cell, out var here))
            {
                return [];
            }

            var me = new CellFrame(cell, new AcFrame(here.Entry, Quaternion.Identity));
            var noticed = slots.Where(s => s.Cell >> 16 == cell >> 16 && Sees(cell, s.Cell) && Wakes(me, world.Player, s, kinds[s.Wcid])).Select(s => s.Id).ToArray();
            IReadOnlyList<IReadOnlyList<int>> before = here.From is { } from && from != cell ? Approach(from) : [];
            IReadOnlyList<IReadOnlyList<int>> packs = noticed.Length > 0 ? [.. before, noticed] : before;
            approachMemo[cell] = packs;
            return packs;
        }
    }

    /// <summary>
    /// The awareness facts of a creature kind the wake and alert rules read (the bestiary's <see cref="Bestiary.Alerting"/>), its body, and whether it attacks from where it stands: it throws its weapon, wields a launcher or has a spell
    /// book (the world database's table, <see cref="CreatureTimingFacts"/>), or a ground profile records a ranged attack. ACE turns such a monster to its target and attacks from range (<c>Monster_Navigation.StartTurn</c>, the
    /// <c>IsRanged</c> or in-range magic branch, Monster_Navigation.cs:87-91 @95ef426d), so it reaches her where its line to her is clear, chase or none.
    /// </summary>
    private sealed record Kind(ShotBody? Body, float Sight, float Hearing, int? Type, int? Friend, int Tolerance, bool Ranged)
    {
        public static Kind Of(uint wcid, ISpotWorld world)
        {
            var facts = Bestiary.Alerting(wcid);
            return new Kind(world.BodyOf(wcid), facts.SightMetres, facts.HearingMetres, facts.Kind, facts.FriendKind, facts.ToleranceBits, PackReach.IsRanged(wcid));
        }
    }

    private static bool Wakes(in CellFrame me, in ShotBody player, MapSlot slot, Kind kind) =>
        kind.Body is { } body
        && (kind.Tolerance & WakeBlockingTolerance) == 0
        && BoltLaunch.CylinderDistance(me, player, new CellFrame(slot.Cell, new AcFrame(slot.Point, Quaternion.Identity)), body) <= kind.Sight;

    private static int[] Alerts(IReadOnlyList<MapSlot> all, MapSlot waker, Dictionary<uint, Kind> kinds, Func<uint, uint, bool> sees)
    {
        var w = kinds[waker.Wcid];
        if (w.Body is not { } wakerBody)
        {
            return [];
        }

        var at = new CellFrame(waker.Cell, new AcFrame(waker.Point, Quaternion.Identity));
        return [.. all.Where(other =>
        {
            if (other.Id == waker.Id || other.Cell >> 16 != waker.Cell >> 16 || kinds[other.Wcid] is not { Body: { } body } o || (o.Tolerance & AlertBlockingTolerance) != 0)
            {
                return false;
            }

            var kin = (o.Type is not null && o.Type == w.Type) || (w.Friend is not null && w.Friend == o.Type);
            return kin && sees(waker.Cell, other.Cell) && BoltLaunch.CylinderDistance(at, wakerBody, new CellFrame(other.Cell, new AcFrame(other.Point, Quaternion.Identity)), body) <= o.Hearing;
        }).Select(s => s.Id)];
    }

    /// <summary>The points no other point beats on both facts (more of <paramref name="up"/>, fewer of <paramref name="down"/>), at most <paramref name="most"/> spread evenly along the front.</summary>
    private static List<T> Front<T>(IReadOnlyList<T> points, Func<T, int> up, Func<T, int> down, int most)
    {
        var front = points.Where(p => !points.Any(q => (up(q) >= up(p) && down(q) <= down(p)) && (up(q) > up(p) || down(q) < down(p))))
            .GroupBy(p => (up(p), down(p))).Select(g => g.First()) // one point of each pair of facts: the first in grid order
            .OrderByDescending(up).ToList();
        if (front.Count <= most || most <= 1)
        {
            return most <= 1 ? [.. front.Take(Math.Max(most, 0))] : front;
        }

        return [.. Enumerable.Range(0, most).Select(i => front[(int)Math.Round(i * (front.Count - 1) / (double)(most - 1))]).Distinct()];
    }

    /// <summary>The floor's height under (<paramref name="x"/>, <paramref name="y"/>) on the first of the room's floors that holds the point, or null.</summary>
    private static float? FloorZ(MapRoom room, float x, float y)
    {
        foreach (var floor in room.Floors)
        {
            if (floor.Count >= 3 && Inside(floor, x, y))
            {
                var a = floor[0];
                var normal = Vector3.Cross(floor[1] - a, floor[2] - a);
                if (MathF.Abs(normal.Z) > 1e-4f)
                {
                    return a.Z - (((normal.X * (x - a.X)) + (normal.Y * (y - a.Y))) / normal.Z);
                }
            }
        }

        return null;
    }

    private static bool Inside(IReadOnlyList<Vector3> ring, float x, float y)
    {
        var inside = false;
        for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
        {
            if ((ring[i].Y > y) != (ring[j].Y > y) && x < ((ring[j].X - ring[i].X) * (y - ring[i].Y) / (ring[j].Y - ring[i].Y)) + ring[i].X)
            {
                inside = !inside;
            }
        }

        return inside;
    }

    /// <summary>How far the room's floor runs from <paramref name="at"/> along <paramref name="direction"/>, to <see cref="SpotFactOptions.CoverCapMetres"/>.</summary>
    private static float Cover(MapRoom room, Vector3 at, Vector2 direction, SpotFactOptions options)
    {
        for (var d = options.CoverStepMetres; d <= options.CoverCapMetres; d += options.CoverStepMetres)
        {
            var x = at.X + (direction.X * d);
            var y = at.Y + (direction.Y * d);
            if (!room.Floors.Any(f => f.Count >= 3 && Inside(f, x, y)))
            {
                return d - options.CoverStepMetres;
            }
        }

        return options.CoverCapMetres;
    }

    /// <summary>
    /// The metres walked to each room from <paramref name="sources"/> over the map's ways (straight from where a room was entered to each way's approach, then along the way), and the point it was entered at; a portal within
    /// the dungeon joins its cell to its destination at no cost.
    /// The plates are the plan's walls (<c>DungeonMapBuilder</c>: a doorway every crossing of which meets a plate's wall is closed, the standing jumps over them are ways, a leg in a room across one is the plan's).
    /// <c>TODO(maps-portal-walls)</c>: no walk keeps clear of the dungeon's portals, as the runner's does with the walk's own destination left out.
    /// </summary>
    /// <param name="map">The map.</param>
    /// <param name="sources">Where the walks start (or, with <paramref name="reverse"/>, end).</param>
    /// <param name="reverse">True to measure each room's walk to the sources over the ways run backwards (a drop or a one-way portal counts the way it is walked).</param>
    /// <param name="opens">Whether the walk may take a way (a ranking's walk in: <c>SpotRanking</c>), or null for every way.</param>
    /// <param name="portalOpens">Whether the walk may take a portal within the dungeon, or null for every one.</param>
    /// <param name="overPlates">True to walk a leg no way round a plate's wall meets straight, over the plate (a route's walk with her limits aside, naming the plates it crosses).</param>
    /// <param name="overPlatesIn">The rooms whose legs are walked straight over their plates' walls whatever <paramref name="overPlates"/> says: a route's rooms whose only plates open a door, which she steps on on purpose; null for none.</param>
    /// <param name="overLegs">The legs (<see cref="MapLeg.In"/>, <see cref="MapLeg.Out"/>) walked straight whatever the others say: a route's legs whose walls are only plates she steps on (a plate in the next room whose wall reaches this one); null for none.</param>
    /// <remarks>A leg in a room the map lists (<see cref="DungeonMap.Legs"/>: one a straight step would take through a plate's wall) is walked as the plan walks it, round, or not at all; the
    /// way each room was entered by is kept for that. The step to a source (the way out's exit) and the step into a portal the walk takes are straight.</remarks>
    internal static Dictionary<uint, (float Metres, Vector3 Entry, float Need, float Drop, uint? From)> Distances(DungeonMap map, IEnumerable<(uint Cell, Vector3 Point)> sources, bool reverse, Func<MapWay, bool>? opens = null, Func<MapPortal, bool>? portalOpens = null, bool overPlates = false, IReadOnlySet<uint>? overPlatesIn = null, IReadOnlySet<(int In, int Out)>? overLegs = null)
    {
        var legs = (map.Legs ?? []).ToDictionary(l => (l.In, l.Out), l => l.Metres);
        var index = new Dictionary<MapWay, int>(ReferenceEqualityComparer.Instance);
        for (var i = 0; i < map.Ways.Count; i++)
        {
            index[map.Ways[i]] = i;
        }

        var innerIndex = new Dictionary<MapPortal, int>(ReferenceEqualityComparer.Instance);
        for (var k = 0; k < map.Inner.Count; k++)
        {
            innerIndex[map.Inner[k]] = k;
        }

        var via = new Dictionary<uint, int>();
        var best = new Dictionary<uint, (float Metres, Vector3 Entry, float Need, float Drop, uint? From)>();
        var queue = new PriorityQueue<(uint Cell, Vector3 At), float>();
        foreach (var (cell, point) in sources)
        {
            if (!best.TryGetValue(cell, out var known) || known.Metres > 0f)
            {
                best[cell] = (0f, point, 0f, 0f, null);
                via[cell] = -1;
                queue.Enqueue((cell, point), 0f);
            }
        }

        var ways = reverse ? map.Ways.ToLookup(w => w.To) : map.Ways.ToLookup(w => w.From);
        var portals = reverse ? map.Inner.ToLookup(p => p.Destination) : map.Inner.ToLookup(p => p.Cell);
        while (queue.TryDequeue(out var node, out var metres))
        {
            if (best[node.Cell].Metres < metres - 1e-3f)
            {
                continue;
            }

            var need = best[node.Cell].Need;
            var drop = best[node.Cell].Drop;
            var here = via[node.Cell];
            void Relax(uint to, Vector3 entry, float cost, int by, float? jump = null, float? fall = null)
            {
                if (!best.TryGetValue(to, out var seen) || seen.Metres > cost + 1e-3f)
                {
                    best[to] = (cost, entry, MathF.Max(need, jump ?? 0f), MathF.Max(drop, fall ?? 0f), node.Cell); // the longest jump and the highest drop on the walk taken, and the room it came from
                    via[to] = by;
                    queue.Enqueue((to, entry), cost);
                }
            }

            foreach (var way in ways[node.Cell])
            {
                if (opens is not null && !opens(way))
                {
                    continue;
                }

                // The leg in the room, walked forward: from where the walk came in to this way's start (backward, from this way's end to where the walk goes on); as the plan walks it when a wall stands across it.
                var w = index[way];
                var key = reverse ? (w, here) : (here, w);
                var start = way.Approach ?? way.Push;
                var straight = Vector3.Distance(node.At, reverse ? way.Push : start);
                var leg = legs.TryGetValue(key, out var round) ? round ?? (overPlates || overPlatesIn?.Contains(node.Cell) == true || overLegs?.Contains(key) == true ? straight : null) : straight;
                if (leg is not { } walked)
                {
                    continue; // a wall meets every way round inside the room
                }

                if (reverse)
                {
                    Relax(way.From, start, metres + walked + way.Length, w, way.NeedMetres, way.DropMetres);
                }
                else
                {
                    Relax(way.To, way.Push, metres + walked + way.Length, w, way.NeedMetres, way.DropMetres);
                }
            }

            foreach (var portal in portals[node.Cell])
            {
                if (portalOpens is not null && !portalOpens(portal))
                {
                    continue;
                }

                if (reverse)
                {
                    Relax(portal.Cell, portal.Point, metres + Vector3.Distance(node.At, portal.DestinationPoint), -1);
                }
                else
                {
                    Relax(portal.Destination, portal.DestinationPoint, metres + Vector3.Distance(node.At, portal.Point), -2 - innerIndex[portal]);
                }
            }
        }

        return best;
    }

    /// <summary>The metres from a room's entry to a point in it, added to the room's distance; -1 for a room no source reaches.</summary>
    internal static float Walked(Dictionary<uint, (float Metres, Vector3 Entry, float Need, float Drop, uint? From)> distances, uint cell, Vector3 at) =>
        distances.TryGetValue(cell, out var d) ? MathF.Round(d.Metres + Vector3.Distance(d.Entry, at), 1) : -1f;

    private static (Vector2 Low, Vector2 High) Bounds(MapRoom room)
    {
        var all = room.Floors.SelectMany(f => f).ToArray();
        return (new Vector2(all.Min(v => v.X), all.Min(v => v.Y)), new Vector2(all.Max(v => v.X), all.Max(v => v.Y)));
    }

    private static Vector3 Clamp(Vector3 p, Vector2 low, Vector2 high) => new(Math.Clamp(p.X, low.X, high.X), Math.Clamp(p.Y, low.Y, high.Y), p.Z);

    private static float Planar(Vector3 a, Vector3 b) => new Vector2(a.X - b.X, a.Y - b.Y).Length();

    /// <summary>The first grid line at or past <paramref name="low"/>: the grid's points sit at half steps of the landblock's own metres.</summary>
    private static float Snap(float low, float step) => (MathF.Floor(low / step) * step) + (step / 2f);
}
