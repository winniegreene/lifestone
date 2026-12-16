using System.Numerics;
using Lifestone.Client.Movement.Routes;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Data.World;
using Lifestone.Data.World.Cells;

namespace Lifestone.Client.Session.Grounds.Maps;

/// <summary>The layout half of a dungeon map: its storeys, rooms, the ways between them and the portals the graph does not walk (<see cref="DungeonMapBuilder.Layout"/>).</summary>
/// <param name="Storeys">The storeys, highest first.</param>
/// <param name="Rooms">The rooms the arrival reaches, in cell-id order.</param>
/// <param name="Ways">The ways between them, room by room in cell-id order, each room's in the graph's order.</param>
/// <param name="Closed">The portals between rooms the graph does not walk, from a reached room.</param>
public sealed record DungeonLayout(IReadOnlyList<MapStorey> Storeys, IReadOnlyList<MapRoom> Rooms, IReadOnlyList<MapWay> Ways, IReadOnlyList<MapClosed> Closed);

/// <summary>
/// Builds the parts of a <see cref="DungeonMap"/> (M7 head start, docs/dungeon-maps.md). The layout comes only from the room graph's own rules (<see cref="RoomGraph.Edges"/>, <see cref="RoomGraph.ClosedCause"/>,
/// <see cref="RoomGraph.RoomFrame"/>): a dungeon map never decides on its own whether a doorway is walked.
/// </summary>
public static class DungeonMapBuilder
{
    /// <summary>
    /// The rooms <paramref name="arrival"/> reaches over every way the room graph walks (<see cref="RoomGraph.Edges"/>: doorways, floor crossings, stairs, paired doors, static runs, the jumps it was given), with
    /// their floors, middles and visible cells, grouped into storeys by cell origin z as <see cref="GroundDraft.Cells"/> groups them. A reached cell with no floor is passed through but is no room.
    /// </summary>
    /// <param name="graph">The landblock's room graph.</param>
    /// <param name="arrival">The arrival cell.</param>
    /// <param name="stand">Where a body stands in a room, from its middle (the host's <see cref="RoomStanding.Stand"/>), or null to look for none.</param>
    /// <exception cref="ArgumentException">The arrival is not a cell of the landblock.</exception>
    /// <param name="cells">The cells of the part (the split's reach, ways merged), or null to reach them from <paramref name="arrival"/>.</param>
    /// <param name="drops">A cell's drops (the host's <c>DatSpotWorld.DropsOf</c>: <see cref="RoomDrops"/>), or null for none.</param>
    /// <param name="walks">How a body fares on a way of the graph (the host's <c>DatSpotWorld.WalksOf</c>: <see cref="RoomWayCheck"/>), or null to walk none. A way the collision blocks, whose way back it blocks too or the
    /// graph does not have, is left out of the ways and listed as closed with the cause <see cref="RoomWayCheck.Cause"/>; the rooms past it stay in the map, and no walk reaches them by it.</param>
    public static DungeonLayout Layout(RoomGraph graph, uint arrival, Func<uint, CellFrame, Vector3?>? stand = null, IReadOnlySet<uint>? cells = null, Func<uint, IReadOnlyList<MapWay>>? drops = null, Func<RoomEdge, RoomWayAnswer>? walks = null)
    {
        ArgumentNullException.ThrowIfNull(graph);
        var all = graph.Cells;
        if (all.GetCell(arrival) is null)
        {
            throw new ArgumentException($"TODO(maps-missing-arrival): the arrival 0x{arrival:X8} is not a cell of landblock 0x{all.Coord.X:X2}{all.Coord.Y:X2} in the dats (a portal names a room that does not exist)", nameof(arrival));
        }

        var reached = cells ?? Reached(graph, arrival, drops);
        var rooms = new List<MapRoom>();
        var storeys = new SortedDictionary<float, int>(Comparer<float>.Create((a, b) => b.CompareTo(a)));
        foreach (var cellId in reached.Order())
        {
            var cell = all.GetCell(cellId)!;
            var structure = all.GetStructure(cell);
            if (structure.Floors.Count == 0 || graph.RoomFrame(cellId) is not { } middle)
            {
                continue;
            }

            var band = GroundDraft.Band(cell.Frame.Origin.Z);
            storeys[band] = storeys.GetValueOrDefault(band) + 1;
            var floors = structure.Floors.Select(f => (IReadOnlyList<Vector3>)[.. f.Vertices.Select(v => cell.Frame.LocalToParent(v))]).ToArray();
            rooms.Add(new MapRoom(
                cellId,
                GroundDraft.StoreyName(band),
                structure.Floors.Sum(f => f.Area),
                middle.Origin,
                stand?.Invoke(cellId, middle),
                floors,
                [.. cell.VisibleCellIds.Where(v => v != cellId)],
                graph.Planner.IsLedge(cell)));
        }

        // The ways run between every reached cell, rooms or not: a floorless cell a way passes through (a static run's start, a ramp's cell) is a node of the map's ways, so what lies past it stays joined.
        var edges = reached.Order().ToDictionary(c => c, c => graph.Edges(c).Where(e => reached.Contains(e.ToCell)).ToArray());

        // The ways a body is stopped on. A wall across an opening stops it from both sides, so a way stopped in one direction only, whose way back walks, is left as the room graph has it.
        var stopped = walks is null ? [] : edges.Values.SelectMany(e => e).Where(e => walks(e) == RoomWayAnswer.Blocked).Select(e => (e.FromCell, e.ToCell)).ToHashSet();
        var joined = edges.Values.SelectMany(e => e).Select(e => (e.FromCell, e.ToCell)).ToHashSet();
        bool Walled(RoomEdge e) => stopped.Contains((e.FromCell, e.ToCell)) && (stopped.Contains((e.ToCell, e.FromCell)) || !joined.Contains((e.ToCell, e.FromCell)));
        var ways = new List<MapWay>();
        var blocked = new List<MapClosed>();
        foreach (var cellId in reached.Order())
        {
            foreach (var edge in edges[cellId])
            {
                if (Walled(edge))
                {
                    blocked.Add(new MapClosed(edge.FromCell, edge.ToCell, RoomWayCheck.Cause, edge.Approach?.Origin ?? edge.Push.Origin));
                }
                else
                {
                    ways.Add(new MapWay(KindName(edge.Kind), edge.FromCell, edge.ToCell, edge.Approach?.Origin, edge.Push.Origin, [.. edge.Climb.Select(c => c.Origin)], edge.Length, edge.Width, edge.NeedMetres));
                }
            }

            ways.AddRange((drops?.Invoke(cellId) ?? []).Where(d => reached.Contains(d.To)));
        }

        var closed = new List<MapClosed>();
        foreach (var room in rooms)
        {
            var cell = all.GetCell(room.Cell)!;
            foreach (var portal in cell.Portals)
            {
                if (graph.ClosedCause(cell, portal) is { } cause)
                {
                    closed.Add(new MapClosed(room.Cell, portal.OtherCellId, cause, graph.Planner.DoorwayOf(cell, portal)?.Centre));
                }
            }
        }

        closed.AddRange(blocked);
        return new DungeonLayout([.. storeys.Select(s => new MapStorey(GroundDraft.StoreyName(s.Key), s.Key, s.Value))], rooms, ways, closed);
    }

    /// <summary>
    /// The map of one dungeon the split found (<see cref="DungeonSplit"/>), without its spots: each part's layout from its arrival (storeys named by landblock when there is more than one part), the generators the
    /// world SQL places in the part's cells with their slots (a slot ACE scatters stands at the middle of its scatter, <see cref="MapSlot.Scattered"/>), the portals in, out and within, and the draft's notes on them.
    /// </summary>
    /// <param name="plan">The dungeon.</param>
    /// <param name="graphOf">The room graph of a landblock, at the lean the split reached its parts at.</param>
    /// <param name="draftOf">The world half of a landblock's draft for an arrival (the host's <c>MapWorld.Draft</c>), or null to place no generators.</param>
    /// <param name="worldSql">The world SQL's file name, for the header, or null.</param>
    /// <param name="standOf">A landblock's standing-place finder (<see cref="Layout"/>), or null to look for none.</param>
    /// <param name="objectsOf">The doors, levers, plates and hot spots placed in a landblock's cells of the dungeon (the host's <c>MapWorld.ObjectsIn</c>), or null to read none.</param>
    /// <param name="dropsOf">A landblock's drops (the host's <c>DatSpotWorld.DropsOf</c>), or null for none.</param>
    /// <param name="bodyCellOf">A landblock's body cells (the host's <c>DatSpotWorld.BodyCellOf</c>: where a body placed at a point stands), or null to place none (<see cref="MapSlot.StandsIn"/>).</param>
    /// <param name="platesOf">The walls of a part's pressure plates among its objects (the host's <c>DatSpotWorld.PlatesOf</c>), or null for none. The part's ways are the plan's with those walls (<see cref="RoomGraph.PlateList"/> at
    /// <see cref="PlateBodyRunSkill"/>'s stop), its standing jumps over them are ways, and its legs in rooms across them are the plan's: see <see cref="WithWalls"/>.</param>
    /// <param name="walksOf">A landblock's body check of the graph's ways (the host's <c>DatSpotWorld.WalksOf</c>), or null to walk none (<see cref="Layout"/>). The ways it closes are named in the map's notes.</param>
    public static DungeonMap Build(DungeonPlan plan, Func<ushort, RoomGraph> graphOf, Func<ushort, uint, DraftWorld>? draftOf, string? worldSql, Func<ushort, Func<uint, CellFrame, Vector3?>?>? standOf = null, Func<ushort, IReadOnlySet<uint>, IReadOnlyList<MapObject>>? objectsOf = null, Func<ushort, Func<uint, IReadOnlyList<MapWay>>>? dropsOf = null, Func<ushort, Func<uint, Vector3, uint?>>? bodyCellOf = null, Func<IReadOnlyList<MapObject>, IReadOnlyList<KeptPlate>>? platesOf = null, Func<ushort, Func<RoomEdge, RoomWayAnswer>>? walksOf = null)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(graphOf);
        var multi = plan.Parts.Count > 1;
        var shared = plan.Parts.GroupBy(p => p.Landblock).Any(g => g.Count() > 1);
        var index = 0;
        var parts = new List<MapPart>();
        var storeys = new List<MapStorey>();
        var rooms = new List<MapRoom>();
        var ways = new List<MapWay>();
        var closed = new List<MapClosed>();
        var generators = new List<MapGenerator>();
        var slots = new List<MapSlot>();
        var notes = new List<string>();
        var objects = new List<MapObject>();
        var legs = new List<MapLeg>();
        var lean = 0f;
        foreach (var part in plan.Parts)
        {
            var graph = graphOf(part.Landblock);
            lean = graph.MaxLean;
            var partObjects = objectsOf?.Invoke(part.Landblock, part.Cells) ?? [];
            if (objectsOf is not null)
            {
                partObjects = [.. partObjects, .. LeversStandingIn(graph, part.Cells, objectsOf(part.Landblock, NextTo(graph, part.Cells)), bodyCellOf?.Invoke(part.Landblock))];
            }

            var plates = platesOf?.Invoke(partObjects) ?? [];
            var inner = plan.Inner.Select((p, k) => (p, k)).Where(x => part.Cells.Contains(x.p.Destination)).Select(x => (Index: -2 - x.k, Cell: x.p.Destination, Point: x.p.DestinationPoint));
            var entries = (part == plan.Parts[0] ? [(-1, part.Arrival, plan.Parts[0].Into.FirstOrDefault(p => p.Destination == part.Arrival)?.DestinationPoint ?? Vector3.Zero)] : Array.Empty<(int, uint, Vector3)>()).Concat(inner).ToArray();
            var walks = walksOf?.Invoke(part.Landblock);
            var layout = plates.Count == 0
                ? Layout(graph, part.Arrival, standOf?.Invoke(part.Landblock), part.Cells, dropsOf?.Invoke(part.Landblock), walks)
                : WithWalls(graph, plates, part.Cells, ways.Count, entries, notes, legs, () => Layout(graph, part.Arrival, standOf?.Invoke(part.Landblock), part.Cells, dropsOf?.Invoke(part.Landblock), walks));
            if (layout.Closed.Where(c => c.Cause == RoomWayCheck.Cause).ToArray() is { Length: > 0 } walled)
            {
                notes.Add($"ways: {walled.Length} the room graph joins are closed by the collision (a body does not walk them, RoomWayCheck): {string.Join(", ", walled.Select(c => $"0x{c.From:X8} to 0x{c.To:X8}"))}");
            }

            if (layout.Rooms.Count == 0)
            {
                notes.Add(EmptyPartNote(graph, part.Arrival, dropsOf?.Invoke(part.Landblock)));
            }

            var label = shared ? $"{part.Landblock:X4}.{++index}" : $"{part.Landblock:X4}";
            string Named(string storey) => multi ? $"{label} {storey}" : storey;
            parts.Add(new MapPart(part.Landblock, part.Arrival, layout.Rooms.Count));
            storeys.AddRange(layout.Storeys.Select(s => s with { Name = Named(s.Name) }));
            rooms.AddRange(layout.Rooms.Select(r => r with { Storey = Named(r.Storey) }));
            ways.AddRange(layout.Ways);
            closed.AddRange(layout.Closed);
            objects.AddRange(partObjects);
            if (draftOf?.Invoke(part.Landblock, part.Arrival) is not { } draft)
            {
                continue;
            }

            // Where a slot whose own cell the part does not reach stands, when its cell opens onto the part (StandsInOf).
            var placedBy = draft.Generators.ToDictionary(g => g.Guid);
            var bodyCell = bodyCellOf?.Invoke(part.Landblock);
            var standsIn = draft.Slots.Select(s => StandsInOf(graph, part.Cells, s.Cell, s.Point ?? placedBy.GetValueOrDefault(s.Generator)?.Point, bodyCell)).ToArray();

            // A generator is the dungeon's when it stands in the part or places a slot there (a generator object on a ledge or behind a closed portal still fills the rooms).
            var mine = draft.Generators.Where(g => part.Cells.Contains(g.Cell) || draft.Slots.Where((s, i) => s.Generator == g.Guid && (part.Cells.Contains(s.Cell) || standsIn[i] is not null)).Any()).ToDictionary(g => g.Guid);
            var creatures = draft.Creatures.ToDictionary(c => c.Wcid);
            generators.AddRange(mine.Values.OrderBy(g => g.Guid).Select(g => new MapGenerator(g.Guid, g.Wcid, g.Cell, g.Point, g.DelaySeconds, g.TickSeconds, g.MaxCreate)));
            var wcids = new HashSet<uint>();
            for (var i = 0; i < draft.Slots.Count; i++) // every slot of the dungeon's generators: one past a pit or a floorless ramp still notices her, alerts and can be shot
            {
                var slot = draft.Slots[i];
                if (!mine.TryGetValue(slot.Generator, out var generator))
                {
                    continue;
                }

                var creature = creatures.GetValueOrDefault(slot.Wcid);
                wcids.Add(slot.Wcid);
                slots.Add(new MapSlot(slots.Count, slot.Generator, slot.Wcid, creature?.Name ?? "(no name)", creature?.Level, slot.Cell, slot.Point ?? generator.Point, slot.Point is null || slot.ScatterRadius is not null, Probability: slot.Probability, DelaySeconds: slot.DelaySeconds, StandsIn: standsIn[i]));
            }

            notes.AddRange(draft.Notes.Where(n => mine.Keys.Any(g => n.Contains($"0x{g:X8}", StringComparison.Ordinal)) || wcids.Any(w => n.Contains($"creature {w} ", StringComparison.Ordinal))));
        }

        var arrival = plan.Parts[0];
        var arrivalPoint = arrival.Into.FirstOrDefault(p => p.Destination == arrival.Arrival)?.DestinationPoint ?? Vector3.Zero;
        var header = new DungeonMapHeader(plan.Key, plan.Name, DungeonMapJson.Version, arrival.Landblock, arrival.Arrival, arrivalPoint, lean, worldSql, RankedFor: null);
        return new DungeonMap(header, [], parts, storeys, rooms, ways, closed, plan.Entries, plan.Exits, plan.Inner, generators, slots, [], notes, objectsOf is null ? null : objects, Legs: legs);
    }

    /// <summary>
    /// Why a part holds no rooms, as the map's note: what its arrival cell is to the room graph. The Empyrean Facility's Upper and Middle Levels (0x890402C4, 0x890401D0) are 10 m boxes in one shaft with no floor
    /// polygons, four walls and only flat portals, under a bridge cell. A body placed at their arrival points falls onto the box's floor and rests in the same cell (docs/dungeon-maps.md, "Empty maps").
    /// </summary>
    /// <param name="graph">The landblock's room graph.</param>
    /// <param name="arrival">The part's arrival cell.</param>
    /// <param name="drops">The landblock's drops, or null for none.</param>
    internal static string EmptyPartNote(RoomGraph graph, uint arrival, Func<uint, IReadOnlyList<MapWay>>? drops)
    {
        ArgumentNullException.ThrowIfNull(graph);
        if (graph.Cells.GetCell(arrival) is not { } cell)
        {
            return $"TODO(maps-empty-dungeon): the arrival 0x{arrival:X8} is no cell of the landblock's room graph";
        }

        var floors = graph.Cells.GetStructure(cell).Floors.Count;
        var portals = cell.Portals.Count == 0 ? "none" : string.Join(", ", cell.Portals.Select(p => $"0x{p.OtherCellId:X8} {(p.LeadsOutside ? "outside" : graph.ClosedCause(cell, p) ?? "walked")}"));
        var landings = (drops?.Invoke(arrival) ?? []).Where(w => w.Kind == "arrival").Select(w => $"0x{w.To:X8}").ToArray();
        var landing = landings.Length > 0
            ? $"the arrival puts a body in {string.Join(", ", landings)}"
            : "no arrival way leaves it: a body placed at the arrival point rests in it, or is not placed";
        return $"TODO(maps-empty-dungeon): the arrival 0x{arrival:X8} reaches no room: {floors} floor polygons of its own; its portals {portals}; {landing}";
    }

    /// <summary>Every cell <paramref name="arrival"/> reaches over <see cref="RoomGraph.Edges"/> (the pits the graph was given among them) and the drops, the arrival included.</summary>
    /// <param name="graph">The room graph.</param>
    /// <param name="arrival">The start.</param>
    /// <param name="drops">A cell's drops, or null for none.</param>
    public static HashSet<uint> Reached(RoomGraph graph, uint arrival, Func<uint, IReadOnlyList<MapWay>>? drops = null)
    {
        ArgumentNullException.ThrowIfNull(graph);
        var reached = new HashSet<uint> { arrival };
        var queue = new Queue<uint>([arrival]);
        while (queue.Count > 0)
        {
            var cell = queue.Dequeue();
            foreach (var to in graph.Edges(cell).Select(e => e.ToCell).Concat((drops?.Invoke(cell) ?? []).Select(d => d.To)))
            {
                if (reached.Add(to))
                {
                    queue.Enqueue(to);
                }
            }
        }

        return reached;
    }

    /// <summary>The cells outside <paramref name="cells"/> with a portal into one of them.</summary>
    private static HashSet<uint> NextTo(RoomGraph graph, IReadOnlySet<uint> cells) =>
        [.. graph.Cells.Cells.Where(c => !cells.Contains(c.Id) && c.Portals.Any(p => !p.LeadsOutside && cells.Contains(p.OtherCellId))).Select(c => c.Id)];

    /// <summary>
    /// The levers among <paramref name="near"/> (objects in cells next to the part) that a body placed at their point stands in the part at (<see cref="StandsInOf"/>), each with <see cref="MapObject.StandsIn"/> set. Tenkarrdun
    /// Foundry's levers 0x701160F4 and 0x701160F5 stand at z -60 in 0x011601E0, the cell that holds the floor's polygons of the walkway above the hall 0x011601E2; a body on that floor is in 0x01160244 (FoundryLeverCellDatTests).
    /// </summary>
    private static IEnumerable<MapObject> LeversStandingIn(RoomGraph graph, IReadOnlySet<uint> cells, IReadOnlyList<MapObject> near, Func<uint, Vector3, uint?>? bodyCell) =>
        near.Where(o => o.Kind == "lever").Select(o => StandsInOf(graph, cells, o.Cell, o.Point, bodyCell) is { } s ? o with { StandsIn = s } : null).OfType<MapObject>();

    /// <summary>
    /// Where a slot stands when the part does not reach its own cell (<see cref="MapSlot.StandsIn"/>): only for a cell with a portal into the part. A body placed at its point (<paramref name="bodyCell"/>, the client's physics) that
    /// stays at its height in a reached cell stands there (a walkway whose floor polygons the cell below holds, while the body is in the cell above); in a pit's cell, the room whose lip it stands on (<see cref="PitJump.LipSideOf"/>).
    /// Null otherwise.
    /// </summary>
    /// <param name="graph">The part's landblock's room graph, with its pits.</param>
    /// <param name="cells">The part's cells.</param>
    /// <param name="cellId">The slot's own cell.</param>
    /// <param name="point">Its point, or null.</param>
    /// <param name="bodyCell">The host's body cells, or null.</param>
    public static uint? StandsInOf(RoomGraph graph, IReadOnlySet<uint> cells, uint cellId, Vector3? point, Func<uint, Vector3, uint?>? bodyCell)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(cells);
        if (cells.Contains(cellId) || point is not { } at || graph.Cells.GetCell(cellId) is not { } cell || !cell.Portals.Any(p => cells.Contains(p.OtherCellId)))
        {
            return null;
        }

        if (bodyCell?.Invoke(cellId, at) is { } body && cells.Contains(body))
        {
            return body;
        }

        foreach (var pit in graph.Jumps.Where(j => j.PitCell == cellId && !j.Standing))
        {
            if (pit.LipSideOf(at) is { } side && cells.Contains(side.Cell))
            {
                return side.Cell;
            }
        }

        return null;
    }

    /// <summary>
    /// The run skill of the body a map's plate walls are worked out for: a wall is a plate's footprint, her radius and her stop at her run (<see cref="PlateKeepOff.StopAt"/>). Run 103, the pits' trial run (<see cref="RoomJumps.TrialRunSkill"/>),
    /// the climber's at level 47 with the buff bot's level VII set. A faster body stops later and keeps further off. Not retail: the reference body is Lifestone's.
    /// </summary>
    public const int PlateBodyRunSkill = RoomJumps.TrialRunSkill;

    /// <summary>
    /// The jump skill of the body a map's standing jumps over plates are derived for (<see cref="PlateJumps.Derive"/>: the arc under the rooms' ceilings): Jump 178, the climber at level 47 with the buff bot's level VII set that the
    /// Tusker Holding's plate jumps were proved with (HoldingPlateJumpDatTests). Each jump keeps its need (<see cref="MapWay.NeedMetres"/>), so a body that flies less does not take it; one that flies further may find more.
    /// </summary>
    public const int PlateBodyJumpSkill = 178;

    /// <summary>
    /// <paramref name="layout"/> on <paramref name="graph"/> with the part's pressure plates as walls, as the runner's plan has them (<see cref="RoomGraph.PlateList"/> at the plate body's stop). A portal is no wall of the map's ways:
    /// the runner's keep-off depends on where its walk goes (its destination portal is left off its list, a body beside a portal may walk away from it), which a way shared by every walk cannot say
    /// (<c>TODO(maps-portal-walls)</c>). The standing jumps over the plates between <paramref name="cells"/> are ways of their own (<c>plate-jump</c>: the
    /// walk to the take-off, the flight to the landing, the jump's need). Each walk inside a room from where a way puts her (or the arrival, or an inner portal's destination: <paramref name="entries"/>) to where a way out starts
    /// that a straight step would take through a wall is added to <paramref name="legs"/> as the plan walks it (<see cref="RoomGraph.RoomLegMetres"/>), the ways numbered from <paramref name="firstWay"/>. The graph's walls, speed
    /// and flight are put back after, as the next part's graph of the same landblock finds them.
    /// </summary>
    private static DungeonLayout WithWalls(RoomGraph graph, IReadOnlyList<KeptPlate> plates, IReadOnlySet<uint> cells, int firstWay, IReadOnlyList<(int Index, uint Cell, Vector3 Point)> entries, List<string> notes, List<MapLeg> legs, Func<DungeonLayout> layout)
    {
        var body = new Lifestone.Client.Movement.OfflinePlayerWeenie(PlateBodyRunSkill, PlateBodyJumpSkill);
        if (!body.TryGetRunRate(out var rate))
        {
            throw new InvalidOperationException($"the plate body (Run {PlateBodyRunSkill}) has no run rate");
        }

        var (oldPlates, oldSpeed, oldReach) = (graph.PlateList, graph.PlateSpeedMetresPerSecond, graph.JumpReachMetres);
        try
        {
            graph.PlateList = plates;
            graph.PlateSpeedMetresPerSecond = Lifestone.Data.Motion.MotionInterpreter.RunAnimSpeed * rate;
            graph.JumpReachMetres = null; // the pits' jumps keep their needs: every one is a way
            var laid = layout();
            graph.JumpReachMetres = JumpReach.FlightMetres(body);
            var jumps = graph.AllPlateJumps().Where(j => cells.Contains(j.From.Cell) && cells.Contains(j.To.Cell)).ToArray();
            MapWay[] jumpWays = [.. jumps.Select(j => new MapWay("plate-jump", j.From.Cell, j.To.Cell, j.TakeOff.Origin, j.Landing.Origin, [], Vector3.Distance(j.TakeOff.Origin, j.Landing.Origin), null, j.NeedMetres))];
            graph.JumpReachMetres = null;
            MapWay[] ways = [.. laid.Ways, .. jumpWays];

            // The walks inside each room a straight step would take through a wall, as the plan walks them (round, or not at all).
            var into = ways.Select((w, i) => (Index: firstWay + i, Cell: w.To, Point: w.Push)).Concat(entries).ToLookup(e => e.Cell);
            var found = 0;
            var refused = 0;
            for (var i = 0; i < ways.Length; i++)
            {
                var start = ways[i].Approach ?? ways[i].Push;
                foreach (var (index, cell, point) in into[ways[i].From])
                {
                    if (Vector3.Distance(point, start) > 0.01f && graph.MeetsWall(point, start))
                    {
                        var metres = graph.RoomLegMetres(cell, point, start);
                        legs.Add(new MapLeg(index, firstWay + i, metres is { } m ? MathF.Round(m, 2) : null));
                        found++;
                        refused += metres is null ? 1 : 0;
                    }
                }
            }

            var closedByWalls = laid.Closed.Count(c => c.Cause == "wall");
            notes.Add(System.FormattableString.Invariant($"plates: {plates.Count} walls at Run {PlateBodyRunSkill}'s stop ({graph.Plates?.StopMetres:0.00} m); {closedByWalls} doorways closed by them; {jumpWays.Length} standing jumps over them at Jump {PlateBodyJumpSkill}'s flight; {found} legs in rooms walked round them, {refused} of them with no way round"));
            return laid with { Ways = ways };
        }
        finally
        {
            graph.PlateList = oldPlates;
            graph.PlateSpeedMetresPerSecond = oldSpeed;
            graph.JumpReachMetres = oldReach;
        }
    }

    /// <summary>The name a way's kind is written under.</summary>
    /// <param name="kind">The kind.</param>
    public static string KindName(RoomEdgeKind kind) => kind switch
    {
        RoomEdgeKind.Doorway => "doorway",
        RoomEdgeKind.FloorCrossing => "floor-crossing",
        RoomEdgeKind.Stair => "stair",
        RoomEdgeKind.PairedDoor => "paired-door",
        RoomEdgeKind.StaticRun => "static-run",
        RoomEdgeKind.Jump => "jump", // a pit's running jump (PitFinder) or a profile's
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "TODO(maps-edge-kind): a way kind the map has no name for"),
    };
}
