using System.Globalization;
using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement;
using Lifestone.Client.Movement.Routes;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Data.Physics.Primitives;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Mage;
using Lifestone.Data.Animation;
using Lifestone.Data.Dat;
using Lifestone.Data.Physics.Geometry;
using Lifestone.Data.Physics.Objects;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;
using Lifestone.Data.World;
using Lifestone.Data.World.Cells;

namespace Lifestone.Client.Session.Grounds.Maps;

/// <summary>
/// The dats as the dungeon maps read them (M7 head start, docs/dungeon-maps.md), landblock by landblock as a dungeon's parts need them: a room graph at the buildings' doorway lean (the rooms verb's), a physics world with
/// the landblock attached and one walker (where a body stands: <see cref="RoomStanding"/>), the cells' visible lists, the creatures' bodies (the bestiary's Setup and scale) and the bolt sweep (<see cref="PhysicsShotCheck.Sweep"/>).
/// One instance a thread: it caches and is not thread-safe.
/// </summary>
/// <param name="dats">The dats.</param>
/// <param name="geometry">The geometry library over them.</param>
/// <param name="animations">The animation source over them.</param>
/// <param name="structures">The cell structure library over them.</param>
/// <param name="collision">A landblock's collision (the host's store, or a builder).</param>
/// <param name="player">Her body (<see cref="PlayerBody"/>).</param>
/// <param name="bolt">The bolt the lines are swept with (<see cref="WidestBolt"/>).</param>
public sealed partial class DatSpotWorld(DatSet dats, PhysicsGeometryLibrary geometry, DatAnimationSource animations, CellStructureLibrary structures, Func<LandblockCoord, LandblockCollision> collision, ShotBody player, BoltBody bolt) : ISpotWorld
{
    private readonly Dictionary<ushort, Block> _blocks = [];
    private readonly Dictionary<uint, ShotBody?> _bodies = [];
    private readonly Dictionary<uint, HashSet<uint>> _visible = [];
    private readonly Dictionary<uint, IReadOnlyList<MapWay>> _drops = [];
    private double _clock;

    /// <inheritdoc />
    public ShotBody Player => player;

    /// <summary>Her body: the human Setup's sizes at scale 1, or null when it does not load.</summary>
    /// <param name="dats">The dats.</param>
    /// <param name="geometry">The geometry library over them.</param>
    public static ShotBody? PlayerBody(DatSet dats, PhysicsGeometryLibrary geometry) =>
        PhysicsSetup.Load(dats, OfflineWalker.HumanSetupId, geometry) is { } human ? PhysicsShotCheck.BodyOf(human, 1f) : null;

    /// <summary>The widest bolt the fight casts (<see cref="WarSpellData.BoltLineIds"/>, each spell's projectile Setup times its scale): a line clear for it is clear for every bolt; null when none loads.</summary>
    /// <param name="dats">The dats.</param>
    /// <param name="geometry">The geometry library over them.</param>
    public static BoltBody? WidestBolt(DatSet dats, PhysicsGeometryLibrary geometry) =>
        WarSpellData.BoltLineIds.Values.SelectMany(ids => ids).Select(id => PhysicsShotCheck.BoltOf(dats, geometry, id)).OfType<BoltBody>().OrderByDescending(b => b.Sphere.Radius).Cast<BoltBody?>().FirstOrDefault();

    /// <summary>A landblock's room graph.</summary>
    /// <param name="landblock">The landblock's high word.</param>
    public RoomGraph GraphOf(ushort landblock) => Of(landblock).Graph;

    /// <summary>The pit jumps' directions measured by the runner's own jump (<see cref="RoomJumps"/>) in the landblocks read so far.</summary>
    public int PitDirections { get; private set; }

    /// <summary>Of those, the directions no flight up to the trials' reach landed (their pits are no jumps).</summary>
    public int PitDirectionsUnlanded { get; private set; }

    /// <summary>The jumps tried for them.</summary>
    public int PitTrials { get; private set; }

    /// <summary>How the longest jump of each unlanded direction went, counted by outcome.</summary>
    public IReadOnlyDictionary<JumpTrialOutcome, int> PitMisses => _pitMisses;

    private readonly Dictionary<JumpTrialOutcome, int> _pitMisses = [];

    /// <summary>One line a measured direction (tab-separated: pit, from, to, gap, how square it leaves its doorway, outcome, shortest landing, jumps tried), for the run's <c>pits.tsv</c>.</summary>
    public IReadOnlyList<string> PitLines => _pitLines;

    private readonly List<string> _pitLines = [];

    /// <summary>A landblock's standing places (<see cref="RoomStanding.Stand"/>), for <see cref="DungeonMapBuilder.Build"/>.</summary>
    /// <param name="landblock">The landblock's high word.</param>
    public Func<uint, CellFrame, Vector3?> StandOf(ushort landblock)
    {
        var block = Of(landblock);
        return (cellId, middle) => RoomStanding.Stand(block.Walker, block.World, block.Graph, block.Rooms, middle, out _, out _, out _)?.Frame.Origin;
    }

    /// <summary>The portals' destination points by cell (<see cref="ArrivalWay"/>): where a portal puts a player, so a cell's ways include where the body comes to rest from each. Empty for none.</summary>
    public IReadOnlyDictionary<uint, IReadOnlyList<Vector3>> ArrivalPoints { get; init; } = new Dictionary<uint, IReadOnlyList<Vector3>>();

    /// <summary>
    /// A landblock's drops (<see cref="RoomDrops"/>), as ways one way only, found once a cell: each a <c>drop</c>, or a <c>step</c> through a doorway the graph does not walk onto ground at the sill's height
    /// (<see cref="Movement.Wayfinding.RoomDrop.Level"/>); the leaps across a drop's brink (<see cref="LeapsOf"/>); the jumps up and across from the cell's floor (<see cref="JumpsFrom"/>); and from a cell of
    /// <see cref="ArrivalPoints"/>, the <c>arrival</c> way to where the body rests from each of its points.
    /// </summary>
    /// <param name="landblock">The landblock's high word.</param>
    public Func<uint, IReadOnlyList<MapWay>> DropsOf(ushort landblock)
    {
        var block = Of(landblock);
        return cellId => [.. CellDrops(block, cellId), .. JumpsFrom(block, cellId)];
    }

    /// <summary>A cell's drops, steps, leaps and arrivals (<see cref="DropsOf"/> without the jumps), found once.</summary>
    private IReadOnlyList<MapWay> CellDrops(Block block, uint cellId)
    {
        if (!_drops.TryGetValue(cellId, out var ways))
        {
            var arrivals = ArrivalPoints.TryGetValue(cellId, out var points) ? points.Select(p => RoomDrops.Arrival(block.Walker, block.Graph, new CellFrame(cellId, new AcFrame(p, Quaternion.Identity)), ref _clock)).OfType<Movement.Wayfinding.RoomDrop>().Select(ArrivalWay) : [];
            var drops = RoomDrops.From(block.Walker, block.Graph, cellId, ref _clock);
            ways = [.. drops.Select(d => d.Level
                ? new MapWay("step", d.FromCell, d.ToCell, d.Start, d.Landing, [], Vector3.Distance(d.Start, d.Landing), null)
                : new MapWay("drop", d.FromCell, d.ToCell, d.Start, d.Landing, [], Vector3.Distance(d.Start, d.Landing), null, DropMetres: d.DropMetres)), .. LeapsOf(block, drops), .. arrivals];
            _drops[cellId] = ways;
        }

        return ways;
    }

    /// <summary>Leaps tried (<see cref="LeapsOf"/>) in the landblocks read so far.</summary>
    public int LeapsTried { get; private set; }

    /// <summary>Of those, the ones that landed on another room's floor at the brink's height: a <c>leap</c> way each.</summary>
    public int LeapsLanded { get; private set; }

    /// <summary>
    /// The ledges across a brink (docs/dungeon-maps.md, "Leaps"): from each drop's start, toward its landing, the pilot's hop off the brink (<see cref="PilotLegs.Prove"/>, its quick search: a walking hop on the lowest bar, then a
    /// running jump on a full one) by the plate body (<see cref="DungeonMapBuilder.PlateBodyRunSkill"/>, <see cref="DungeonMapBuilder.PlateBodyJumpSkill"/>). One that comes to rest on another room's floor within the step-up of the
    /// brink is a <c>leap</c>, one way: a gap whose far side is a floor the room graph does not join, a cell of no floor polygons where a body stands too (Tenkarrdun Foundry's trap corridor, 0x0116018E to 0x0116018F).
    /// </summary>
    private IEnumerable<MapWay> LeapsOf(Block block, IReadOnlyList<Movement.Wayfinding.RoomDrop> drops)
    {
        var found = new List<MapWay>();
        foreach (var d in drops.Where(d => !d.Level).DistinctBy(d => (d.FromCell, d.Start)))
        {
            LeapsTried++;
            var leg = new PilotLeg(PilotLegKind.Drop, $"leap 0x{d.FromCell:X8}", d.FromCell, d.Start, 0, d.Landing with { Z = d.Start.Z }) { Level = true, Quick = true }; // toward the drop's landing, at the brink's height
            var proof = MapWayLegs.ProveFresh(dats, geometry, animations, block.Collision, new OfflinePlayerWeenie(DungeonMapBuilder.PlateBodyRunSkill, DungeonMapBuilder.PlateBodyJumpSkill), leg);
            if (!proof.Walked || proof.EndCell == d.ToCell || block.Graph.Cells.GetCell(proof.EndCell) is null || found.Any(w => w.To == proof.EndCell))
            {
                continue;
            }

            LeapsLanded++;
            found.Add(new MapWay("leap", d.FromCell, proof.EndCell, d.Start, proof.End, [], Vector3.Distance(d.Start, proof.End), null, NeedMetres: proof.RunKey ? proof.FlightMetres : null));
        }

        return found;
    }

    /// <summary>The map's way for a portal's arrival (<see cref="RoomDrops.Arrival"/>): kind <c>arrival</c>, with the fall's height when it is more than a step (ACE's falling damage applies to it as to any fall).</summary>
    /// <param name="landing">The arrival's landing.</param>
    public static MapWay ArrivalWay(Movement.Wayfinding.RoomDrop landing)
    {
        ArgumentNullException.ThrowIfNull(landing);
        return new MapWay("arrival", landing.FromCell, landing.ToCell, landing.Start, landing.Landing, [], Vector3.Distance(landing.Start, landing.Landing), null, DropMetres: landing.Level ? null : landing.DropMetres);
    }

    /// <summary>The ways a body was placed on in the landblocks read so far (<see cref="WalksOf"/>): walked, stopped, or stopped with the sweep passing.</summary>
    public int WaysTried { get; private set; }

    /// <summary>Of those, the ways both checks stop the body on (<see cref="RoomWayAnswer.Blocked"/>). A map closes one only when its way back is stopped too (<see cref="DungeonMapBuilder.Layout"/>).</summary>
    public int WaysStopped { get; private set; }

    /// <summary>The ways the stepped body was stopped on while a body-wide sweep passes: the two checks disagree, and the way stays as the room graph has it.</summary>
    public int WaysUnsure { get; private set; }

    /// <summary>The ways no body could be placed before, which stay as the room graph has them.</summary>
    public int WaysNotPlaced { get; private set; }

    /// <summary>One line a way the stepped body was stopped on (tab-separated: stopped or unsure, kind, from, to, where the body stopped), for the run's <c>ways-stopped.tsv</c>.</summary>
    public IReadOnlyList<string> WayLines => _wayLines;

    private readonly List<string> _wayLines = [];
    private readonly Dictionary<(uint From, uint To, RoomEdgeKind Kind, Vector3 Start, Vector3 End), RoomWayAnswer> _ways = [];

    /// <summary>A landblock's body check of the room graph's ways (<see cref="RoomWayCheck.Walk"/>), each way walked once.</summary>
    /// <param name="landblock">The landblock's high word.</param>
    public Func<RoomEdge, RoomWayAnswer> WalksOf(ushort landblock)
    {
        var block = Of(landblock);
        return edge =>
        {
            var key = (edge.FromCell, edge.ToCell, edge.Kind, edge.Approach?.Origin ?? edge.Push.Origin, edge.Push.Origin);
            if (_ways.TryGetValue(key, out var known))
            {
                return known;
            }

            var answer = RoomWayCheck.Walk(block.Walker, edge, out var stopped);
            _ways[key] = answer;
            WaysTried += answer is RoomWayAnswer.Walked or RoomWayAnswer.Blocked or RoomWayAnswer.Unsure ? 1 : 0;
            WaysStopped += answer == RoomWayAnswer.Blocked ? 1 : 0;
            WaysUnsure += answer == RoomWayAnswer.Unsure ? 1 : 0;
            WaysNotPlaced += answer == RoomWayAnswer.NotPlaced ? 1 : 0;
            if (answer is RoomWayAnswer.Blocked or RoomWayAnswer.Unsure)
            {
                _wayLines.Add(string.Create(CultureInfo.InvariantCulture, $"{(answer == RoomWayAnswer.Blocked ? "stopped" : "unsure")}\t{DungeonMapBuilder.KindName(edge.Kind)}\t0x{edge.FromCell:X8}\t0x{edge.ToCell:X8}\t{stopped?.X:0.00}\t{stopped?.Y:0.00}\t{stopped?.Z:0.00}"));
            }

            return answer;
        };
    }

    /// <summary>
    /// A landblock's body cells: the cell a body placed at a point of a cell stands in by the client's own physics (<see cref="OfflineWalker.Place"/>, retail's sliding placement), or null where none is placed. One world picture: a
    /// creature's row may name the cell that holds its floor's polygons while a body on that floor is in the cell above.
    /// </summary>
    /// <param name="landblock">The landblock's high word.</param>
    public Func<uint, Vector3, uint?> BodyCellOf(ushort landblock)
    {
        var block = Of(landblock);
        return (cellId, point) =>
        {
            block.Walker.Physics.SetVelocity(Vector3.Zero);
            var placed = block.Walker.Place(new CellFrame(cellId, new AcFrame(point, Quaternion.Identity)));
            return placed && MathF.Abs(block.Walker.Position.Frame.Origin.Z - point.Z) <= CellRoutePlanner.StepUpMetres ? block.Walker.Position.CellId : null; // a body that fell from the point does not stand there
        };
    }

    /// <inheritdoc />
    public Vector3? Stands(uint cell, Vector3 at)
    {
        var block = Of((ushort)(cell >> 16));
        return RoomStanding.StandsAt(block.Walker, block.World, cell, at);
    }

    /// <inheritdoc />
    public bool Clear(in CellFrame caster, in CellFrame target, uint wcid) =>
        BodyOf(wcid) is { } it && PhysicsShotCheck.Sweep(Of((ushort)(caster.CellId >> 16)).World, in caster, in player, in target, in it, in bolt).Answer == ShotAnswer.Clear;

    /// <summary>ACE's <c>MaxChaseRange</c> (<see cref="PackReach.ChaseRangeMetres"/>).</summary>
    public const float ChaseRangeMetres = PackReach.ChaseRangeMetres;

    /// <inheritdoc />
    /// <remarks>The reach rule's own chase (<see cref="PackReach.Sweep"/>) on this landblock's physics world, with the bestiary's body for the kind.</remarks>
    public bool Chases(in CellFrame from, in CellFrame to, uint wcid) => PackReach.Sweep(Of((ushort)(from.CellId >> 16)).World, in from, BodyOf(wcid), in to, in player);

    /// <inheritdoc />
    public ShotBody? BodyOf(uint wcid)
    {
        if (_bodies.TryGetValue(wcid, out var known))
        {
            return known;
        }

        var body = PackReach.BodyOf(dats, geometry, wcid);
        _bodies[wcid] = body;
        return body;
    }

    /// <summary>
    /// The pressure plates among <paramref name="objects"/> as the walls a walk keeps off (<see cref="KeptPlate"/>, the runner's own <see cref="PlateKeepOff"/>): each plate's footprint and top on the shape ACE collides her with, its
    /// Setup's physics BSP when it has one, else its spheres (<see cref="PlateKeepOff.ShapeOf(DatSet, uint)"/>, the live walls' own reader), at the plate's scale (ACE scales the shape by the object's: the footprint by it, the
    /// shape's top over the plate's origin by it). A plate whose shape this cannot read keeps her body's radius alone (a footprint and top of 0), as the spots keep clear of it. A hot spot is no wall (it hurts while she stands in it;
    /// <c>TODO(maps-hotspot-ways)</c>).
    /// </summary>
    /// <param name="objects">The map's objects.</param>
    public IReadOnlyList<KeptPlate> PlatesOf(IEnumerable<MapObject> objects)
    {
        ArgumentNullException.ThrowIfNull(objects);
        var feet = PhysicsSetup.Load(dats, OfflineWalker.HumanSetupId, geometry)?.Spheres.Min(s => s.Center.Z - s.Radius) ?? 0f; // her lowest sphere's bottom over her feet: ShapeOf's top is the shape's over that
        var plates = new List<KeptPlate>();
        foreach (var o in objects.Where(o => o.Kind == "plate"))
        {
            var (shape, top) = (0f, 0f);
            try
            {
                (shape, top) = o.Setup == 0 ? (0f, 0f) : PlateKeepOff.ShapeOf(dats, o.Setup);
                (shape, top) = (shape * o.Scale, MathF.Max(0f, ((top + feet) * o.Scale) - feet));
            }
            catch (Exception e) when (e is NotSupportedException or InvalidDataException)
            {
                (shape, top) = (0f, 0f); // TODO(m6-plate-shape): a shape the walls do not read: her radius alone
            }

            plates.Add(new KeptPlate(o.Name, o.Cell, o.Point, shape, top));
        }

        return plates;
    }

    /// <inheritdoc />
    public float? FootprintOf(uint setup, float scale)
    {
        if (setup == 0 || PhysicsSetup.Load(dats, setup, geometry) is not { } loaded)
        {
            return null;
        }

        // The shape ACE collides a body with (PhysicsObj.FindObjCollisions, PhysicsObj.cs:412-447): the parts' physics BSP when the Setup has one (PlateKeepOff.ShapeOf reads it), else its spheres and cylinders.
        if (loaded.HasPhysicsBsp && PhysicsSetup.Load(dats, OfflineWalker.HumanSetupId, geometry) is { } body)
        {
            try
            {
                return PlateKeepOff.ShapeOf(loaded, body).ShapeMetres * scale;
            }
            catch (NotSupportedException)
            {
                // a BSP with no physics polygon: the spheres below
            }
        }

        var spheres = loaded.Spheres.Concat(loaded.CylSpheres.Select(c => new PhysSphere(c.LowPoint, c.Radius))).ToArray();
        return spheres.Length == 0 ? loaded.Radius * scale : spheres.Max(s => new Vector2(s.Center.X, s.Center.Y).Length() + s.Radius) * scale;
    }

    /// <inheritdoc />
    public IReadOnlyCollection<uint> Visible(uint cell)
    {
        if (!_visible.TryGetValue(cell, out var set))
        {
            set = Of((ushort)(cell >> 16)).Graph.Cells.GetCell(cell) is { } data ? [.. data.VisibleCellIds] : [];
            _visible[cell] = set;
        }

        return set;
    }

    private Block Of(ushort landblock)
    {
        if (_blocks.TryGetValue(landblock, out var block))
        {
            return block;
        }

        var coord = new LandblockCoord((byte)(landblock >> 8), (byte)(landblock & 0xFF));
        var physics = new PhysicsWorld();
        var blocks = collision(coord);
        physics.Attach(blocks);
        var weenie = new JumpTrialWeenie(); // the placeholder skills until a pit's trials set theirs (RoomJumps)
        var walker = OfflineWalker.Create(dats, physics, NullLogSink.Instance, weenie, geometry, animations);
        physics.UseTime(0.0);
        var graph = new RoomGraph(LandblockCellSet.Load(structures, coord), RoomGraph.BuildingDoorwayLean);

        // The pits a running jump crosses, found on the dats, each one's need measured by the runner's own jump both ways (no body's flight set: every pit that lands is an edge, its need recorded).
        graph.Jumps = PitFinder.Find(graph, pit => JumpLineClear(physics, pit), jump =>
        {
            var measured = RoomJumps.Measure(walker, weenie, jump, ref _clock, out var trials, out var miss);
            PitDirections++;
            PitDirectionsUnlanded += measured is null ? 1 : 0;
            PitTrials += trials;
            if (measured is null)
            {
                _pitMisses[miss] = _pitMisses.GetValueOrDefault(miss) + 1;
            }

            // How square the jump leaves its doorway: 1 straight out, lower at a slant (a pit's corner-to-corner pairs).
            var square = graph.Cells.GetCell(jump.From.Cell) is { } from && from.Portals.FirstOrDefault(p => p.OtherCellId == jump.Crossing.PitCell) is { OtherCellId: var pit } portal && pit == jump.Crossing.PitCell
                && graph.Planner.DoorwayOf(from, portal) is { } door ? Vector2.Dot(jump.Direction, Vector2.Normalize(new Vector2(door.Outward.X, door.Outward.Y))) : float.NaN;
            _pitLines.Add(string.Create(CultureInfo.InvariantCulture, $"0x{jump.Crossing.PitCell:X8}\t0x{jump.From.Cell:X8}\t0x{jump.To.Cell:X8}\t{jump.Crossing.GapMetres:0.00}\t{square:0.000}\t{(measured is not { } m ? miss.ToString() : m.FlightMetres == 0f ? "WalkedAcross" : "Landed")}\t{measured?.FlightMetres:0.00}\t{measured?.RunUpMetres:0.0}\t{trials}"));
            return measured;
        });
        weenie.Set(OfflinePlayerWeenie.PlaceholderRunSkill, OfflinePlayerWeenie.PlaceholderJumpSkill);
        walker.StopMotion(MotionCommands.WalkForward);
        var rooms = new Dictionary<uint, CellFrame>();
        foreach (var cellId in graph.Cells.Ids)
        {
            if (graph.RoomFrame(cellId) is { } frame)
            {
                rooms[cellId] = frame;
            }
        }

        return _blocks[landblock] = new Block(graph, physics, walker, weenie, rooms, blocks);
    }

    /// <summary>A landblock as the maps read it; <paramref name="Collision"/> is its collision, which a proof's world of its own attaches too (<see cref="MapWayLegs.ProveFresh"/>).</summary>
    private sealed record Block(RoomGraph Graph, PhysicsWorld World, OfflineWalker Walker, JumpTrialWeenie Weenie, Dictionary<uint, CellFrame> Rooms, LandblockCollision Collision);

    /// <summary>Whether nothing stands across a pit's jump: a body-wide sphere (<see cref="CellRoutePlanner.HumanHalfWidth"/>) swept from just inside one brink to just inside the other at <see cref="PitFinder.LineHeightMetres"/> over the sill.</summary>
    private static bool JumpLineClear(PhysicsWorld world, PitJump pit)
    {
        var flat = new Vector2(pit.B.Brink.X - pit.A.Brink.X, pit.B.Brink.Y - pit.A.Brink.Y);
        if (flat.LengthSquared() < 1e-8f)
        {
            return false;
        }

        var along = Vector2.Normalize(flat);
        var inset = new Vector3(along.X, along.Y, 0f) * PitFinder.LineInsetMetres;
        var up = new Vector3(0f, 0f, PitFinder.LineHeightMetres);
        var start = new CellFrame(pit.A.Cell, new AcFrame(pit.A.Brink - inset + up, Quaternion.Identity));
        var end = new CellFrame(pit.B.Cell, new AcFrame(pit.B.Brink + inset + up, Quaternion.Identity));
        var body = new PhysSphere(Vector3.Zero, CellRoutePlanner.HumanHalfWidth);
        return world.SweepBolt(in start, in end, in body).Line == BoltLine.Clear;
    }
}
