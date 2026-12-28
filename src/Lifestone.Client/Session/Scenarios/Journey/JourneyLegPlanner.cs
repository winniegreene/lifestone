using System.Collections.Concurrent;
using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement.Routes;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Travel;
using Lifestone.Data.Animation;
using Lifestone.Data.Dat;
using Lifestone.Data.Terrain;
using Lifestone.Data.World;
using Lifestone.Data.World.Cells;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// Shared by the successive ground planners over one open set of game data. Only fixed geometry is shared.
/// The game thread starts the warm-up once. A fault lets the next host try again.
/// </summary>
public sealed class JourneyHubCache
{
    internal ConcurrentDictionary<uint, CellRoutePlanner.Memo> Rooms { get; } = new();
    private Task<bool>? _warm;

    /// <summary>Schedule from the game thread. Never wait for work still in progress.</summary>
    public bool TryStart(Func<Task<bool>> schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        if (_warm is { } previous && (!previous.IsCompleted || (previous.IsCompletedSuccessfully && previous.Result)))
        {
            return false;
        }

        _warm = schedule();
        return true;
    }
}

/// <summary>
/// The journey's leg planning, one for both hosts (M4 P5b J5b): the goal a <see cref="TravelRequest"/> names (<see cref="GoalOf"/>: a point with the
/// terrain's height when the request has none, an object's own position, the indoor room an object indoors is reached in), the path source the two ends
/// need (<see cref="SourceFor(uint, uint, NavMap?)"/>: a dungeon ground's room graph (<see cref="GroundRooms"/>), the indoor-outdoor source with its exit route when either end is indoors, else the outdoor planner),
/// what counts as an arrival (<see cref="Arrived"/>) and the named failures (<see cref="FailureOf"/>). The headless host (<see cref="HeadlessJourneyRunnerHost"/>)
/// and the Godot host differ only in the body that walks (an <see cref="Movement.OfflineWalker"/> of their own or the player's controller) and in where the
/// collision and the nav tiles come from (<see cref="IJourneyLegBody"/>); the leg itself is <see cref="JourneyRunLeg"/>.
/// </summary>
public sealed class JourneyLegPlanner
{
    private readonly DatSet? _dats;
    private readonly Func<HuntingGround, RoomGraph?>? _graphSource;
    private readonly HuntingGround? _ground;
    private readonly Dictionary<uint, LandblockCellSet> _cells = [];
    private CellStructureLibrary? _structures;
    private readonly Dictionary<(string Key, bool Descent, int? Depth), RoomGraph> _graphs = [];
    private readonly Dictionary<(string Key, bool Descent, int? Depth), RoomGraph> _legGraphs = []; // M6 7 U: the grounds' graphs with the exit portal's cell in
    private readonly Dictionary<uint, CellRoutePlanner.Memo> _memos = []; // M6 14 hub plan: the indoor-outdoor legs' rooms' work, kept from leg to leg
    private readonly ConcurrentDictionary<uint, CellRoutePlanner.Memo> _ahead; // HubWarmUp's memo, made on its own thread; the game thread takes it up at its next ask for the landblock

    /// <summary>A planner over the dats.</summary>
    /// <param name="dats">The dats (the terrain's heights, the landblocks' cells), or null for a planner that plans only point goals with a height and the host's ground graph (tests).</param>
    /// <param name="structures">The cell structure library to share (null: made here at the first indoor leg).</param>
    /// <param name="graphSource">Where a ground's room graph comes from (the Godot host builds its fight ground's on a worker), or null (or a null answer) to build it here from the dats at the first leg in that ground.</param>
    /// <param name="ground">The journey's dungeon ground (<see cref="JourneyContext.Dungeon"/>): the room graph a leg in its landblocks plans over; null finds the ground by the cell in the catalog (<see cref="JourneyGrounds.DungeonOf(uint)"/>; M5 3 p1, 2-R12).</param>
    /// <param name="hub">Geometry shared across runs over these dats. Omit for a private cache.</param>
    public JourneyLegPlanner(DatSet? dats, CellStructureLibrary? structures = null, Func<HuntingGround, RoomGraph?>? graphSource = null, HuntingGround? ground = null, JourneyHubCache? hub = null)
    {
        _ahead = hub?.Rooms ?? new();
        _ground = ground;
        _dats = dats;
        _structures = structures;
        _graphSource = graphSource;
    }

    /// <summary>
    /// The world's land as a whole, which every outdoor planner of a leg reads for a walk past the attached tiles' reach (<see cref="PathPlanner.WorldRoutes"/>; docs/wayfinding.md, "The land graph"). Default: the host's
    /// (<see cref="LandGraph.Routes"/>, from <c>--autopilot-land-graph</c>); null: the attached tiles alone.
    /// </summary>
    public WorldRoutes? Land { get; init; } = LandGraph.Routes;

    /// <summary>The ground's room graph (its walkable cells at its doorway lean, <see cref="GroundRooms"/>), loaded once per ground.</summary>
    /// <param name="ground">The ground.</param>
    /// <exception cref="InvalidOperationException">The host's graph source has no graph (it was not built), or the planner has no dats.</exception>
    public RoomGraph GroundGraph(HuntingGround ground)
    {
        ArgumentNullException.ThrowIfNull(ground);
        if (!_graphs.TryGetValue(ground.WalkKey, out var graph))
        {
            graph = _graphSource?.Invoke(ground) ?? GroundRooms.GraphOf(CellsOf(GroundRooms.CoordOf(ground).LandBlockId), ground);
            _graphs[ground.WalkKey] = graph;
        }

        return graph;
    }

    /// <summary>The graph of a leg with an end in the ground's exit portal's cell (<see cref="GroundRooms.LegGraphOf"/>), built once per ground from the dats.</summary>
    /// <param name="ground">The ground.</param>
    private RoomGraph LegGraph(HuntingGround ground)
    {
        if (!_legGraphs.TryGetValue(ground.WalkKey, out var graph))
        {
            graph = GroundRooms.LegGraphOf(CellsOf(GroundRooms.CoordOf(ground).LandBlockId), ground);
            _legGraphs[ground.WalkKey] = graph;
        }

        return graph;
    }

    /// <summary>The cells of <paramref name="cellId"/>'s landblock, loaded once.</summary>
    /// <param name="cellId">A cell of the landblock.</param>
    public LandblockCellSet CellsOf(uint cellId)
    {
        var landblock = cellId >> 16;
        if (!_cells.TryGetValue(landblock, out var cells))
        {
            if (_ahead.TryGetValue(landblock, out var ahead))
            {
                _cells[landblock] = cells = ahead.Cells; // HubWarmUp's: the same cells, loaded on its thread
                return cells;
            }

            _structures ??= new CellStructureLibrary(_dats ?? throw new InvalidOperationException("the leg planner has no dats to load the cells of 0x" + landblock.ToString("X4", System.Globalization.CultureInfo.InvariantCulture)));
            _cells[landblock] = cells = LandblockCellSet.Load(_structures, LandblockCoord.FromId(cellId));
        }

        return cells;
    }

    /// <summary>
    /// M6 14 hub plan: the memo of the indoor-outdoor legs' room graphs over <paramref name="cellId"/>'s landblock (<see cref="CellsOf"/>, the buildings' lean <see cref="RoomGraph.BuildingDoorwayLean"/>), made once: each leg makes its own source
    /// and room graph (a graph can leave cells out for its leg alone), and through the memo it starts from what the legs before it in the landblock worked out of the doorways and the physics. Live, every pass through the Town
    /// Network (0x0007) planned its first walk for 10 to 14 s, the game's frames held the while (2026-11-16 16:54:52 to 16:55:04 UTC).
    /// </summary>
    /// <param name="cellId">A cell of the landblock.</param>
    public CellRoutePlanner.Memo RoomsMemoOf(uint cellId)
    {
        var landblock = cellId >> 16;
        if (!_memos.TryGetValue(landblock, out var memo))
        {
            // HubWarmUp's memo, when its cells are the ones this planner holds (CellsOf takes them up first): it may still be filling on its thread, which its concurrent tables allow.
            _memos[landblock] = memo = _ahead.TryGetValue(landblock, out var ahead) && ReferenceEquals(ahead.Cells, CellsOf(cellId))
                ? ahead
                : new CellRoutePlanner.Memo(CellsOf(cellId), RoomGraph.BuildingDoorwayLean, RoomGraph.DefaultHeadSlackMetres);
        }

        return memo;
    }

    /// <summary>The Town Network's place key in the travel file: the hub every Town Network route crosses.</summary>
    public const string TownNetwork = "town-network";

    /// <summary>Prepare the smaller hub first. The gem can take her straight there without a Town Network walk.</summary>
    public static IReadOnlyList<string> PortalHubs { get; } = ["facility-hub", TownNetwork];

    /// <summary>
    /// The thinking thread's change (the owner, 2026-11-22: the route planning while other things happen, ideally while she gets buffed; docs/thinking-thread.md section 5): the work that fills a hub's rooms memo
    /// (<see cref="RoomsMemoOf"/>) ahead with the walks its legs take: from each room a hop into the hub drops her in to the front of each portal out of it (the hop's own front point,
    /// <see cref="TravelLeg.FrontOf"/>), bare and with the hub's portals kept off (the target portal her own). Sprint 15 (cache/m6/sprint/run15/step3-levelup.log): the run's first Town Network leg worked its rooms out
    /// for 6,905 ms with her standing (06:09:30.304Z), the later legs 82 to 157 ms. The memo holds the doorways' and the physics' answers only, so no route changes for it (HubFirstPlanDatTests: routes identical with and
    /// without reuse), and it is safe on several threads, so the work runs on a thread of its own while the autopilot goes on (it holds nothing). The work loads the cells, makes the memo and works the fronts out on its own
    /// thread (sprint 16: done on the game thread, they held the run's first frame of the autopilot 431 ms); the game thread takes the memo up at its next ask for the landblock (<see cref="CellsOf"/>, <see cref="RoomsMemoOf"/>).
    /// Null when the travel file has no portal into or out of <paramref name="hub"/>.
    /// </summary>
    /// <param name="routes">The travel file.</param>
    /// <param name="hub">The hub's place key (<see cref="TownNetwork"/>).</param>
    /// <returns>The work (it returns the walks it planned) and the walks asked (a drop by a portal), or null.</returns>
    public (Func<int> Work, int Walks)? HubWarmUp(TravelRoutes routes, string hub)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var drops = routes.Edges.Where(e => e.To == hub && !e.Walk).Select(e => (Cell: e.DestCell, At: e.DestOrigin)).Distinct().ToList();
        if (drops.Count == 0 || !LandDefs.IsEnvCell(drops[0].Cell))
        {
            return null;
        }

        var landblock = drops[0].Cell >> 16;
        drops.RemoveAll(d => d.Cell >> 16 != landblock || !LandDefs.IsEnvCell(d.Cell));
        var portals = routes.Edges.Where(e => e.From == hub && !e.Walk && e.Cell >> 16 == landblock && LandDefs.IsEnvCell(e.Cell)).Select(e => RungPortal.Of(e, routes)).ToList();
        if (portals.Count == 0)
        {
            return null;
        }

        // On the game thread only what touches this planner's tables: the structure library (thread-safe), the memo the landblock has already. The cells, the fronts and the plans are the work's, on its own thread.
        var structures = _structures ??= new CellStructureLibrary(_dats ?? throw new InvalidOperationException("the leg planner has no dats to warm the rooms of 0x" + landblock.ToString("X4", System.Globalization.CultureInfo.InvariantCulture)));
        var have = _memos.GetValueOrDefault(landblock);
        var hubCell = drops[0].Cell;
        return (() =>
        {
            var memo = have ?? _ahead.GetOrAdd(landblock, _ => new CellRoutePlanner.Memo(LandblockCellSet.Load(structures, LandblockCoord.FromId(hubCell)), RoomGraph.BuildingDoorwayLean, RoomGraph.DefaultHeadSlackMetres));
            var cells = memo.Cells;
            var planned = 0;
            foreach (var drop in drops)
            {
                var from = new CellFrame(drop.Cell, new AcFrame(drop.At, Quaternion.Identity));
                foreach (var portal in portals)
                {
                    // The hop's own choices (PortalHopLeg's walk to the front): its front, turned round the portal when a neighbour's clearance holds it, moved into the room that holds it; its list, with the leg's reach and her stop's own clearance.
                    var keep = portal.KeepOffForFront();
                    var (cell, front, _, _) = TravelLeg.HopFront(portal, portal.Cell, from, keep, (c, a) => LandDefs.IsOutdoorCell(c) || (c >> 16 == landblock && TravelLeg.FrontRoomIn(cells, c, a, portal.Origin) is { Moved: 0f }));
                    if (cell >> 16 != landblock || !LandDefs.IsEnvCell(cell))
                    {
                        continue;
                    }

                    var (toCell, to) = TravelLeg.FrontRoomIn(cells, cell, front, portal.Origin) is { } room ? (room.Cell, room.At) : (cell, front);
                    var goal = NavGoal.ToPoint(new NavPoint(toCell & 0xFFFF0000u, to), toCell);
                    var legKeep = keep.Near(NavMap.FromCellFrame(from).Global, goal.Point.Global, JourneyRunLeg.KeepOffReachMetres).WithOwnClearance(PortalKeepOff.OwnReach(NavRunner.StopMetres(goal.StopTolerance)));

                    // As RoomsWarmUp: a graph of its own a walk on the landblock's memo, bare, then with the walk's kept portals.
                    var graph = new RoomGraph(memo.Cells, memo.MaxLean, memo.HeadSlack, memo);
                    _ = graph.Plan(drop.Cell, drop.At, toCell, to);
                    graph.KeepOff = legKeep;
                    _ = graph.Plan(drop.Cell, drop.At, toCell, to);
                    planned++;
                }
            }

            return planned;
        }, drops.Count * portals.Count);
    }

    /// <summary>
    /// M6 14 hub plan: the work a host may run on a worker before a leg plans (<see cref="IJourneyLegBody.OffThread"/>), so the leg's plans on the game's thread find the rooms already worked out: for a leg from a room to a room
    /// of the same landblock planned over the indoor-outdoor source (the Town Network's and the Facility Hub's walks), the rooms' plan from <paramref name="from"/> to the goal over a graph of its own on the landblock's memo
    /// (<see cref="RoomsMemoOf"/>), bare and with <paramref name="keepOff"/>. It reads the rooms alone (no nav map, no tile) and fills only the memo, which is safe on several threads; the leg's own plans still
    /// decide the route. Null when the leg plans over a dungeon ground's rooms, has an end outdoors, or its ends lie in two landblocks: the work it would do is not this one.
    /// </summary>
    /// <param name="from">The body's position.</param>
    /// <param name="goal">The leg's goal (<see cref="GoalOf"/>).</param>
    /// <param name="keepOff">The portals the leg's runner keeps clear of (its own reach set), or null.</param>
    /// <param name="role">Whose walk it is (<see cref="CrossBesideFurniture"/>), or null.</param>
    public Action? RoomsWarmUp(in CellFrame from, NavGoal goal, PortalKeepOff? keepOff, Mage.CharacterRole? role = null)
    {
        ArgumentNullException.ThrowIfNull(goal);
        var fromCell = from.CellId;
        if (goal.CellId is not { } toCell || !LandDefs.IsEnvCell(fromCell) || !LandDefs.IsEnvCell(toCell) || fromCell >> 16 != toCell >> 16
            || (JourneyGrounds.DungeonOf(toCell, _ground) ?? JourneyGrounds.DungeonOf(fromCell, _ground)) is not null)
        {
            return null;
        }

        var memo = RoomsMemoOf(fromCell); // on the game's thread: the cells are loaded here
        var start = from.Origin;
        var end = goal.Point.Local;
        var ignore = goal.Guid ?? 0;
        return () =>
        {
            var graph = new RoomGraph(memo.Cells, memo.MaxLean, memo.HeadSlack, memo) { CrossesBesideFurniture = role?.CrossesBesideFurniture == true };
            _ = graph.Plan(fromCell, start, toCell, end, ignore);
            if (keepOff is not null)
            {
                graph.KeepOff = keepOff;
                _ = graph.Plan(fromCell, start, toCell, end, ignore);
            }
        };
    }

    /// <summary>
    /// The goal of <paramref name="request"/>: a point (with the terrain's height when the request's location has none) or, for an object, the object's own position
    /// from the object table (the destination is only a hint, lane J2a), within the request's range, with its sight rule. An object indoors is reached in the room the
    /// request names when that is indoors in the same landblock (the station's own choice: Renald's front room 0xA9B4013F, not his room behind the counter,
    /// TODO(room-steps)), else in its own cell; an object outdoors is an outdoor goal whatever room the request names (live round 2: Thelnoth stands outdoors at
    /// 0xA9B4000F; planning into his cellar 0xA9B40111 put the route's end through the cellar's wall) (M4 P5b F1).
    /// </summary>
    /// <param name="session">The session (the object table).</param>
    /// <param name="request">The request.</param>
    public NavGoal GoalOf(IGameSessionView session, TravelRequest request)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(request);
        var location = request.Destination.Location;
        var cell = location.Position.CellId;
        var local = location.Position.Local;
        if (!location.HasHeight && LandDefs.IsOutdoorCell(cell))
        {
            local = local with { Z = HeadlessBody.TerrainZ(_dats ?? throw new InvalidOperationException("the leg planner has no dats for the terrain's height"), cell, local.X, local.Y) };
        }

        var point = new NavPoint(cell & 0xFFFF0000u, local);
        var requestCell = cell;
        if (request.ObjectGuid != 0 && session.State.Objects.TryGet(request.ObjectGuid, out var o) && o.Position is { } it)
        {
            point = NavMap.FromCellFrame(it);
            cell = it.CellId;
        }

        uint? goalCell = LandDefs.IsOutdoorCell(cell) ? null
            : request.ObjectGuid != 0 && LandDefs.IsEnvCell(requestCell) && requestCell >> 16 == cell >> 16 ? requestCell
            : cell;
        if (request.ObjectGuid != 0)
        {
            return NavGoal.ToObject(request.ObjectGuid, point, (float)Math.Max(0, request.Range), request.NeedSight, goalCell);
        }

        var goal = NavGoal.ToPoint(point, goalCell) with { OpenWithin = goalCell is null ? (float)Math.Max(0, request.OpenWithin) : 0f, Beside = request.Beside }; // outdoors only: a room's goal is the room graph's
        return request.Range > 0 ? goal with { StopTolerance = (float)request.Range, PassTolerance = Math.Max((float)request.Range, NavGoal.DefaultPassTolerance) } : goal;
    }

    /// <summary>The cell a goal is planned to: its room, else its landblock.</summary>
    /// <param name="goal">The goal.</param>
    public static uint GoalCellOf(in NavGoal goal) => goal.CellId ?? goal.Point.LandblockId;

    /// <summary>
    /// The path source for a leg from <paramref name="fromCell"/> to <paramref name="toCell"/>: the ground's room graph when either end is in a dungeon ground; the indoor-outdoor
    /// source (its exit route out of a room, M4 P5b F1-2) when either end is indoors; else the outdoor planner over <paramref name="map"/>.
    /// </summary>
    /// <param name="fromCell">The body's cell.</param>
    /// <param name="toCell">The goal's cell (<see cref="GoalCellOf"/>).</param>
    /// <param name="map">The nav map the outdoor planner reads (not read for the den).</param>
    public INavPathSource SourceFor(uint fromCell, uint toCell, NavMap? map) => SourceFor(fromCell, toCell, map, out _);

    /// <summary>
    /// <see cref="SourceFor(uint, uint, NavMap?)"/> with the choice named for the leg's log line (<paramref name="why"/>). The indoor-outdoor source's rooms are the goal's landblock's when
    /// the goal is a room, else the start's when the start is a room: an outdoor goal is planned to its landblock id (<see cref="GoalCellOf"/>, low word 0, neither an outdoor cell nor a room),
    /// and before M5 7 P7k that id took the rooms, so a start in a room of another landblock was "not one of the rooms" (live check 2, 2026-10-30: Cindrue's entry hall 0xA9B40117 to the
    /// Scrivener of Item Magic outdoors in 0xA9B3; <c>indoor-start-unreachable</c>). A room start and a room goal in two landblocks (M6 4 W1, cross-landblock-rooms; live, M6 item 1: Holtburg's healer
    /// 0xA9B40111 to the Apprentice Scrivener of Life Magic in 0xA9B3) take both landblocks' rooms: out through the start room's door, outdoors, then in to the goal's room
    /// (<see cref="IndoorOutdoorPathSource(PathPlanner, LandblockCellSet, LandblockCellSet, float, float)"/>).
    /// </summary>
    /// <param name="fromCell">The body's cell.</param>
    /// <param name="toCell">The goal's cell (<see cref="GoalCellOf"/>).</param>
    /// <param name="map">The nav map the outdoor planner reads (not read for the den).</param>
    /// <param name="why">The source chosen and why, for the leg's log line.</param>
    public INavPathSource SourceFor(uint fromCell, uint toCell, NavMap? map, out string why)
    {
        if ((JourneyGrounds.DungeonOf(toCell, _ground) ?? JourneyGrounds.DungeonOf(fromCell, _ground)) is { } dungeon)
        {
            if (GroundRooms.IsExitCell(dungeon, toCell) || GroundRooms.IsExitCell(dungeon, fromCell))
            {
                why = $"rooms of the ground '{dungeon.Key}' with its exit portal's cell (M6 7 U): an end is in it";
                return new RoomPathSource(LegGraph(dungeon));
            }

            why = $"rooms of the ground '{dungeon.Key}': an end is in it";
            return new RoomPathSource(GroundGraph(dungeon));
        }

        var planner = new PathPlanner(map ?? throw new InvalidOperationException("the leg has no nav map to plan on"));
        if (Land is { } land)
        {
            planner.WorldRoutes = new WorldRouteSearch(land); // its own: a search is not thread-safe, and a plan may run on the thinking thread
        }
        if (!LandDefs.IsOutdoorCell(toCell) || !LandDefs.IsOutdoorCell(fromCell))
        {
            uint indoor;
            if (LandDefs.IsEnvCell(toCell))
            {
                indoor = toCell;
                if (LandDefs.IsEnvCell(fromCell) && fromCell >> 16 != toCell >> 16)
                {
                    why = $"indoor-outdoor over two landblocks' rooms: out of the start's room 0x{fromCell:X8} in landblock 0x{fromCell >> 16:X4}, outdoors, then in to the goal's room in 0x{toCell >> 16:X4} (M6 4 W1, cross-landblock-rooms)";
                    return new IndoorOutdoorPathSource(planner, RoomsMemoOf(toCell), RoomsMemoOf(fromCell)) { WaysOut = TravelRoutes.Default.WaysOut };
                }

                why = !LandDefs.IsEnvCell(fromCell) ? "indoor-outdoor over the goal room's landblock: the goal is a room"
                    : "indoor-outdoor over the landblock of both rooms";
            }
            else if (LandDefs.IsEnvCell(fromCell))
            {
                indoor = fromCell;
                why = fromCell >> 16 == toCell >> 16 ? "indoor-outdoor over the start room's landblock: the goal is outdoors in it"
                    : $"indoor-outdoor over the start room's landblock: the goal is outdoors in landblock 0x{toCell >> 16:X4}, out through a door, then outdoors";
            }
            else
            {
                indoor = toCell; // an outdoor start and a goal planned to its landblock id: the rooms hand a goal with no room to the outdoor planner (J5b, kept)
                why = "indoor-outdoor over the goal's landblock: an outdoor goal (its landblock id) from outdoors, planned outdoors";
            }

            return new IndoorOutdoorPathSource(planner, RoomsMemoOf(indoor)) { WaysOut = TravelRoutes.Default.WaysOut }; // M6 8 M: a room the graph cannot leave walks the file's way out first
        }

        why = "outdoor: both ends are outdoor cells";
        return new OutdoorPathSource(planner);
    }

    /// <summary>
    /// Whether a walk in a dungeon that is no hunting ground (a quest's, a house errand's) takes the dungeon's ways that are no walk (<see cref="GiveDungeonLegs(INavPathSource, uint, uint, IGameSessionView, ILogSink, string, IReadOnlyList{PilotLeg})"/>). Default on with the dats; off: those walks take none, as a
    /// hunting ground's.
    /// </summary>
    public bool GivesDungeonLegs { get; init; } = true;

    private Grounds.Maps.DungeonLegs? _dungeonLegs;
    private Grounds.Maps.DungeonLegs? _dungeonLegsWithSills;
    private Grounds.BuildingCells? _buildings;
    private Lifestone.Data.CharacterCreation.SkillTableData? _skillTable;

    /// <summary>
    /// Gives a walk in a dungeon that is no hunting ground its dungeon's legs (docs/wayfinding.md, "The live walk's legs"): when <paramref name="source"/> is the indoor-outdoor source over one landblock's rooms, both ends are rooms
    /// of that landblock, and neither is a building's (<see cref="Grounds.BuildingCells"/>), its room graph is given a <see cref="RoomGraph.LegSource"/>: at the first plan that finds no walk, the landblock's ways that are no
    /// walk (the maps' search) proved by her body at her Run and Jump now (buffs counted), as <see cref="Grounds.Maps.DungeonLegs"/> works them out. A hunting ground's walk is planned over the ground's own graph
    /// (<see cref="RoomPathSource"/>), which is never given any. The line for the leg's log, or null when the walk takes none.
    /// </summary>
    /// <param name="source">The leg's path source (<see cref="SourceFor(uint, uint, NavMap?, out string)"/>).</param>
    /// <param name="fromCell">The body's cell.</param>
    /// <param name="toCell">The goal's cell.</param>
    /// <param name="session">The session (her skills).</param>
    /// <param name="log">The log, for the legs' line when they are worked out.</param>
    /// <param name="category">The log category.</param>
    /// <param name="supplemental">Offline-checked legs scoped to the current travel request.</param>
    public string? GiveDungeonLegs(INavPathSource source, uint fromCell, uint toCell, IGameSessionView session, ILogSink log, string category, IReadOnlyList<PilotLeg>? supplemental = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        return GiveDungeonLegs(source, fromCell, toCell, () => HerSkills(session, log), log, category, supplemental, session.State.Policy.Role.JumpsSills);
    }

    /// <summary>Her Run and Jump now, buffs counted (the session's <see cref="QualitiesWeenie"/> over the dats' SkillTable rows, as the runner's body reads them); 0 for a skill not read yet.</summary>
    private (int Run, int Jump) HerSkills(IGameSessionView session, ILogSink log)
    {
        _skillTable ??= Lifestone.Data.CharacterCreation.SkillTableData.Load(_dats!);
        var her = QualitiesWeenie.FromSkillTable(session.State.Self.Qualities, _skillTable, log);
        return (her.RunSkill, her.JumpSkill);
    }

    /// <summary><see cref="GiveDungeonLegs(INavPathSource, uint, uint, IGameSessionView, ILogSink, string, IReadOnlyList{PilotLeg})"/> with her Run and Jump read by <paramref name="her"/> (only when the walk is one that takes legs).</summary>
    /// <param name="source">The leg's path source.</param>
    /// <param name="fromCell">The body's cell.</param>
    /// <param name="toCell">The goal's cell.</param>
    /// <param name="her">Her Run and Jump, buffs counted.</param>
    /// <param name="log">The log, for the legs' line when they are worked out.</param>
    /// <param name="category">The log category.</param>
    /// <param name="supplemental">Offline-checked legs scoped to the current travel request.</param>
    /// <param name="sillJumps">Whether the legs hold the jumps from sill to sill (<see cref="Mage.CharacterRole.JumpsSills"/>).</param>
    public string? GiveDungeonLegs(INavPathSource source, uint fromCell, uint toCell, Func<(int Run, int Jump)> her, ILogSink log, string category, IReadOnlyList<PilotLeg>? supplemental = null, bool sillJumps = false)
    {
        ArgumentNullException.ThrowIfNull(her);
        ArgumentNullException.ThrowIfNull(log);
        if (!GivesDungeonLegs || _dats is not { } dats || source is not IndoorOutdoorPathSource { StartRooms: null } indoors || !LandDefs.IsEnvCell(fromCell) || !LandDefs.IsEnvCell(toCell) || fromCell >> 16 != toCell >> 16
            || (JourneyGrounds.DungeonOf(toCell, _ground) ?? JourneyGrounds.DungeonOf(fromCell, _ground)) is not null)
        {
            return null;
        }

        _buildings ??= new Grounds.BuildingCells(dats);
        if (_buildings.Contains(fromCell) || _buildings.Contains(toCell))
        {
            return null; // a building's rooms: no dungeon's
        }

        // The room planner tries every generated jump and drop before its way-out fallback.
        // On a static portal landing that can mean mapping the whole dungeon just to take a
        // short bridge. Leave the ordinary walk and its authored exit available on this leg.
        if (supplemental is not { Count: > 0 } &&
            indoors.WaysOut.FirstOrDefault(w => w.Rooms.Contains(fromCell) && !w.Rooms.Contains(toCell)) is { } exit)
        {
            indoors.Rooms.LegSource = null;
            return $"walk from {exit.Key} without generating dungeon jumps and drops";
        }

        var (run, jump) = her();
        if (run <= 0 || jump <= 0)
        {
            return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"TODO(dungeon-legs-skills): her Run ({run}) and Jump ({jump}) are not read yet, so the dungeon's legs are not given to this walk");
        }

        var legs = sillJumps ? _dungeonLegsWithSills ??= new Grounds.Maps.DungeonLegs(dats, _structures) { SillJumps = true } : _dungeonLegs ??= new Grounds.Maps.DungeonLegs(dats, _structures);
        var landblock = (ushort)(toCell >> 16);
        indoors.Rooms.LegSource = () =>
        {
            try
            {
                var found = legs.For(landblock, run, jump, out var line);
                log.Info(category, "dungeon legs: worked out for a walk no walk reaches", new LogField("legs", found.Count), new LogField("how", line));
                return supplemental is { Count: > 0 }
                    ? [.. found, .. supplemental.Where(leg => leg.FromCell >> 16 == landblock && leg.Last().ToCell >> 16 == landblock)]
                    : found;
            }
            catch (InvalidOperationException e)
            {
                log.Error(category, "dungeon legs: none given", new LogField("why", e.Message));
                return [];
            }
        };
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"the dungeon's legs of 0x{landblock:X4} at her Run {run} and Jump {jump}, taken only when no walk reaches the goal");
    }

    /// <summary>
    /// Has the plans of a journey's walk cross a wide doorway beside the furniture across its middle, for a role whose walks do (<see cref="Mage.CharacterRole.CrossesBesideFurniture"/>; docs/wayfinding.md, "Wide openings"). A hunting
    /// ground's graph is left as it is: every walk of the ground shares it.
    /// </summary>
    /// <param name="source">The leg's path source (<see cref="SourceFor(uint, uint, NavMap?, out string)"/>).</param>
    /// <param name="role">Whose walk it is.</param>
    public static void CrossBesideFurniture(INavPathSource source, Mage.CharacterRole role)
    {
        ArgumentNullException.ThrowIfNull(role);
        if (source is IndoorOutdoorPathSource indoors)
        {
            indoors.Rooms.CrossesBesideFurniture = role.CrossesBesideFurniture;
        }
    }

    /// <summary>
    /// Shuts the ways of a walk's rooms that a quest's locked doors bar to her (docs/wayfinding.md, "Doors she holds the key of"): each door the quests of her role name in the rooms' landblock (<see cref="QuestCatalog.LockedDoors"/>) whose key she
    /// does not hold and that does not stand open or unlocked, as the object table says. The plan then goes round it, or finds no way. A door whose key she holds stays a way: the runner opens it. The line for the leg's log, or null when the
    /// landblock has none.
    /// </summary>
    /// <param name="source">The leg's path source (<see cref="SourceFor(uint, uint, NavMap?, out string)"/>).</param>
    /// <param name="session">The session (her role, her packs, the doors in sight).</param>
    public string? ShutLockedDoors(INavPathSource source, IGameSessionView session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var state = session.State;
        return ShutLockedDoors(source, QuestCatalog.LockedDoors(state.Policy.Role), key => SessionDoorFeed.HeldKey(state, key.Wcid) is not null,
            guid => state.Objects.TryGet(guid, out var o) && (o.Locked == false || (o.State & Lifestone.Net.Types.PhysicsState.Ethereal) != 0));
    }

    /// <summary><see cref="ShutLockedDoors(INavPathSource, IGameSessionView)"/> over a table of doors.</summary>
    /// <param name="source">The leg's path source.</param>
    /// <param name="doors">The locked doors by id.</param>
    /// <param name="holds">Whether she holds a key.</param>
    /// <param name="open">Whether a door is known to stand open or unlocked.</param>
    internal string? ShutLockedDoors(INavPathSource source, IReadOnlyDictionary<uint, LockedDoor> doors, Func<DoorKey, bool> holds, Func<uint, bool> open)
    {
        if (doors.Count == 0 || (source as INavRoomSource)?.Rooms is not { } rooms)
        {
            return null;
        }

        var here = doors.Values.Where(d => d.At.CellId >> 16 == rooms.LandblockId >> 16).ToList();
        if (here.Count == 0)
        {
            return null;
        }

        var barred = here.Where(d => !open(d.Guid) && (d.Key is null || !holds(d.Key))).ToList();
        rooms.Shut = LockedDoors.Shut(rooms, [.. barred.Select(d => new NavDoor(d.Guid, d.At, DoorCrossings.UnknownRadiusMetres, Open: false, Locked: true, LockedFrom: "quest-file", Name: d.Name))]);
        return $"{here.Count} locked doors of the quests' files in 0x{rooms.LandblockId >> 16:X4}: {barred.Count} without their key, {rooms.Shut.Count} passages shut to the plan";
    }

    /// <summary>
    /// Whether a walk is given its goal building's legs (docs/wayfinding.md, "Jump and drop legs"): with <c>--building-legs</c> on, a goal in a building's rooms (<paramref name="goalBuilding"/>, not a hunting ground's), from the land
    /// (any landblock's) or from a room of the same building. With the reason, for the leg's log line.
    /// </summary>
    /// <param name="on">The option (<see cref="WalkAwareness.BuildingLegs"/>).</param>
    /// <param name="fromCell">The body's cell.</param>
    /// <param name="toCell">The goal's cell.</param>
    /// <param name="huntingGround">Either end is in a hunting ground's rooms, which plan over the ground's own graph.</param>
    /// <param name="goalBuilding">The rooms of the building that holds the goal's cell (<see cref="Grounds.BuildingCells.BuildingOf"/>); empty when none does.</param>
    public static (bool Give, string Why) BuildingLegsFor(bool on, uint fromCell, uint toCell, bool huntingGround, IReadOnlySet<uint> goalBuilding)
    {
        ArgumentNullException.ThrowIfNull(goalBuilding);
        return !on ? (false, "the option is off (--building-legs)")
            : huntingGround ? (false, "a hunting ground's walk plans over the ground's own graph")
            : !LandDefs.IsEnvCell(toCell) || !goalBuilding.Contains(toCell) ? (false, "the goal is in no building's rooms")
            : LandDefs.IsOutdoorCell(fromCell) ? (true, "from the land into a building's rooms")
            : goalBuilding.Contains(fromCell) ? (true, "within one building's rooms")
            : (false, "the start is in another building's or a dungeon's rooms");
    }

    /// <summary>
    /// Gives a walk to a building's room its building's legs (<see cref="BuildingLegsFor"/>; docs/wayfinding.md, "Jump and drop legs"): its room graph is given a <see cref="RoomGraph.LegSource"/>, asked at the first plan that finds
    /// no walk, of the ways in from the land through the building's openings and those between its rooms, each proved by her body at her Run and Jump now (buffs counted) in a world of the landblock with the server objects that stand
    /// there now (<see cref="Grounds.Maps.DungeonLegs.ForBuilding"/>). The line for the leg's log, or null when the walk takes none.
    /// </summary>
    /// <param name="source">The leg's path source (<see cref="SourceFor(uint, uint, NavMap?, out string)"/>).</param>
    /// <param name="fromCell">The body's cell.</param>
    /// <param name="toCell">The goal's cell.</param>
    /// <param name="session">The session (the option, her skills, the objects that stand).</param>
    /// <param name="log">The log, for the legs' line when they are worked out.</param>
    /// <param name="category">The log category.</param>
    public string? GiveBuildingLegs(INavPathSource source, uint fromCell, uint toCell, IGameSessionView session, ILogSink log, string category)
    {
        ArgumentNullException.ThrowIfNull(session);
        var objects = session.State.Objects;
        return GiveBuildingLegs(source, fromCell, toCell, objects.WalkAwareness.BuildingLegs, () => HerSkills(session, log), () => StandingObjects(objects, (ushort)(toCell >> 16)), log, category);
    }

    /// <summary><see cref="GiveBuildingLegs(INavPathSource, uint, uint, IGameSessionView, ILogSink, string)"/> with the option, her Run and Jump and the objects that stand given (read only when the walk is one that takes legs).</summary>
    /// <param name="source">The leg's path source.</param>
    /// <param name="fromCell">The body's cell.</param>
    /// <param name="toCell">The goal's cell.</param>
    /// <param name="on">The option (<see cref="WalkAwareness.BuildingLegs"/>).</param>
    /// <param name="her">Her Run and Jump, buffs counted.</param>
    /// <param name="objects">The server objects that stand in the goal's landblock now.</param>
    /// <param name="log">The log, for the legs' line when they are worked out.</param>
    /// <param name="category">The log category.</param>
    public string? GiveBuildingLegs(INavPathSource source, uint fromCell, uint toCell, bool on, Func<(int Run, int Jump)> her, Func<IReadOnlyList<OfflineObject>> objects, ILogSink log, string category)
    {
        ArgumentNullException.ThrowIfNull(her);
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(log);
        if (!on || _dats is not { } dats || source is not IndoorOutdoorPathSource { StartRooms: null } indoors || !LandDefs.IsEnvCell(toCell))
        {
            return null;
        }

        var building = Grounds.BuildingCells.BuildingOf(dats, toCell);
        var hunting = (JourneyGrounds.DungeonOf(toCell, _ground) ?? JourneyGrounds.DungeonOf(fromCell, _ground)) is not null;
        if (!BuildingLegsFor(on, fromCell, toCell, hunting, building).Give)
        {
            return null;
        }

        var (run, jump) = her();
        if (run <= 0 || jump <= 0)
        {
            return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"TODO(dungeon-legs-skills): her Run ({run}) and Jump ({jump}) are not read yet, so the building's legs are not given to this walk");
        }

        var standing = objects(); // the object table is the game thread's: read now, worked out later on the thread that plans
        var legs = _dungeonLegs ??= new Grounds.Maps.DungeonLegs(dats, _structures);
        var landblock = (ushort)(toCell >> 16);
        indoors.Rooms.LegSource = () =>
        {
            try
            {
                var found = legs.ForBuilding(landblock, building, run, jump, standing, out var line);
                log.Info(category, "building legs: worked out for a walk no walk reaches", new LogField("legs", found.Count), new LogField("how", line));
                return found;
            }
            catch (InvalidOperationException e)
            {
                log.Error(category, "building legs: none given", new LogField("why", e.Message));
                return [];
            }
        };
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"the building's legs of 0x{landblock:X4} (its rooms from 0x{building.Min():X8}, {building.Count} of them; {standing.Count} server objects standing) at her Run {run} and Jump {jump}, taken only when no walk reaches the goal");
    }

    /// <summary>
    /// The server objects that stand in <paramref name="landblock"/> as the object table holds them now, for a building's legs' proofs: each placed object with a Setup that is neither a creature (ItemType 0x10) nor a player
    /// (ObjectDescriptionFlags 0x8), which move. The physics host leaves out what has no collision.
    /// </summary>
    /// <param name="objects">The session's object table.</param>
    /// <param name="landblock">The landblock's high word.</param>
    public static IReadOnlyList<OfflineObject> StandingObjects(WorldObjectTable objects, ushort landblock)
    {
        ArgumentNullException.ThrowIfNull(objects);
        var standing = new List<OfflineObject>();
        foreach (var o in objects.All)
        {
            if (o.IsSelf || o.Parent is not null || o.Position is not { CellId: not 0 } at || at.CellId >> 16 != landblock || o.Physics.SetupId is not { } setup
                || (o.ItemType & ItemTypeIds.Creature) != 0 || (o.DescriptionFlags & Physics.ServerObjectPhysicsHost.PlayerFlag) != 0)
            {
                continue;
            }

            standing.Add(new OfflineObject(new Physics.ServerObjectDescription(o.Guid, setup, o.Physics.Scale ?? 1f, (uint)o.State, IsCreature: false, IsSelf: false, o.DescriptionFlags), at.Normalized()));
        }

        standing.Sort((a, b) => a.Description.Guid.CompareTo(b.Description.Guid));
        return standing;
    }

    /// <summary>True when a finished run counts as the leg's arrival: arrived, or arrived without a sight line the request does not need.</summary>
    /// <param name="state">The run's end.</param>
    /// <param name="request">The request.</param>
    public static bool Arrived(NavRunState state, TravelRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return state == NavRunState.Arrived || (state == NavRunState.ArrivedWithoutSight && !request.NeedSight);
    }

    /// <summary>
    /// The named failure of a finished run that did not arrive: <c>travel:run:indoor-start-unreachable:&lt;cell&gt;</c> for a start in a room the room graph
    /// cannot leave (TODO(room-steps): Renald's back room 0xA9B40141; the journey's known-state recovery puts a character standing there back at the lifestone),
    /// else <c>travel:run:&lt;state&gt;: &lt;reason&gt;</c> (interrupted when the player's keys won, R6; blocked; arrivedwithoutsight; failed).
    /// </summary>
    /// <param name="state">The run's end.</param>
    /// <param name="reason">The runner's reason, or null.</param>
    /// <param name="startCell">The cell the leg started in.</param>
    public static string FailureOf(NavRunState state, string? reason, uint startCell)
    {
        reason ??= "no reason given";
        if (!LandDefs.IsOutdoorCell(startCell) && reason.Contains(IndoorOutdoorPathSource.IndoorStartUnreachable, StringComparison.Ordinal))
        {
            return $"travel:run:{IndoorOutdoorPathSource.IndoorStartUnreachable}:0x{startCell:X8}: {reason}";
        }

        return $"travel:run:{state.ToString().ToLowerInvariant()}: {reason}";
    }

    /// <summary>True when the server has the player more than <paramref name="metres"/> from the body (across, or up and down).</summary>
    /// <param name="server">The server's position.</param>
    /// <param name="body">The body's position.</param>
    /// <param name="metres">The distance.</param>
    public static bool Moved(in CellFrame server, in CellFrame body, float metres)
    {
        var a = NavMap.FromCellFrame(server);
        var b = NavMap.FromCellFrame(body);
        return Vector2.Distance(a.Global, b.Global) > metres || MathF.Abs(a.Local.Z - b.Local.Z) > metres;
    }

    /// <summary>The fields of a leg's begin line.</summary>
    /// <param name="name">The leg's name.</param>
    /// <param name="request">The request.</param>
    /// <param name="goal">The goal.</param>
    /// <param name="fromCell">The body's cell.</param>
    public static LogField[] BeginFields(string name, TravelRequest request, in NavGoal goal, uint fromCell)
    {
        ArgumentNullException.ThrowIfNull(request);
        return
        [
            new LogField("leg", name), new LogField("to", request.Destination.Name), new LogField("goal", goal.Point.ToString()),
            new LogField("cell", goal.CellId is { } gc ? $"0x{gc:X8}" : "outdoor"), new LogField("from", $"0x{fromCell:X8}"),
            new LogField("object", request.ObjectGuid == 0 ? null : $"0x{request.ObjectGuid:X8}"),
        ];
    }
}
