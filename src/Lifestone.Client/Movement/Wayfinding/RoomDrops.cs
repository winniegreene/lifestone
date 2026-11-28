using System.Numerics;
using Lifestone.Client.Movement.Routes;
using Lifestone.Data.Animation;
using Lifestone.Data.Motion;
using Lifestone.Data.Physics.Objects;
using Lifestone.Data.World;
using Lifestone.Data.World.Cells;

namespace Lifestone.Client.Movement.Wayfinding;

/// <summary>A one-way drop: a body steps through a doorway the room graph does not walk and comes to rest on a lower floor.</summary>
/// <param name="FromCell">The room stepped out of.</param>
/// <param name="ToCell">The room the body lands in.</param>
/// <param name="Start">Where the step starts, just inside the doorway.</param>
/// <param name="Landing">Where the body comes to rest.</param>
/// <param name="DropMetres">How far it fell.</param>
/// <param name="Level">A step through the doorway onto ground at the sill's height (no fall more than a step): a way the room graph does not walk because the next cell's floor is not its own (a walkway's static, the cell below's polygons).</param>
public sealed record RoomDrop(uint FromCell, uint ToCell, Vector3 Start, Vector3 Landing, float DropMetres, bool Level = false);

/// <summary>
/// The drops out of a room (M7 head start, docs/dungeon-maps.md), by the client's own physics: for each doorway the room graph does not walk (<see cref="RoomGraph.ClosedCause"/>, one with a doorway shape), a body placed just inside
/// it steps out past the sill (<see cref="PhysicsObj.TryTransitionTo"/>, as a body off the ground: a walking one the edge slide holds at the brink) and, when it is then off the ground, falls under the physics' own gravity (<see cref="OfflineWalker.Tick"/>) until it rests. A rest on a floor of another room of
/// the landblock, lower than the start by more than a step, is a drop: a way one way only. A rest in the doorway's next cell within a step of the start is a level step (<see cref="RoomDrop.Level"/>). A body that never rests within <see cref="FallSeconds"/>, or rests where it started, is none.
/// A cell with no floor polygons of its own is tried when a body placed at the doorway stands on ground there; a cell thinner than <see cref="InsideMetres"/> is tried from <see cref="ThinInsideMetres"/> inside.
/// The drop's height is recorded; the damage ACE does on landing (Player_Move.cs:247-276 @95ef426d) is judged by the spot ranking (<c>SpotRanking.FallDamage</c>).
/// </summary>
public static class RoomDrops
{
    /// <summary>How far inside the doorway the step starts, as the rooms verb tries a closed doorway (<c>CrossingTryMetres</c>). The converter's own setting.</summary>
    public const float InsideMetres = 0.7f;

    /// <summary>How far inside the doorway the step starts when <see cref="InsideMetres"/> lies past the cell (a doorway cell 0.5 m deep: the Aerlinthe Reservoir's 0x02EE0103). The converter's own setting.</summary>
    public const float ThinInsideMetres = 0.25f;

    /// <summary>How far past the sill the step goes. The converter's own setting: past the doorway's depth and the body's radius.</summary>
    public const float PastMetres = 1.2f;

    /// <summary>The longest fall followed, in simulated seconds (under the physics' gravity a body falls about 78 m in 4 s). The converter's own setting.</summary>
    public const double FallSeconds = 4.0;

    /// <summary>
    /// How far past the sill a step-off is tried, nearest first: the plain step, then landings farther out that a body walking off the brink at its walk (<see cref="MotionInterpreter.WalkAnimSpeed"/>) reaches only on a fall long
    /// enough (a bridge across a shaft below the brink: the Tusker Abode's 0x5C45010C). The converter's own settings.
    /// </summary>
    public static readonly float[] PastMetresTried = [PastMetres, 2.5f, 4f, 5.5f, 7f];

    private const double Frame = 1.0 / 30.0;

    /// <summary>The drops out of <paramref name="cellId"/>, one a doorway and landing room at most.</summary>
    /// <param name="walker">A walker in <paramref name="graph"/>'s landblock's physics world.</param>
    /// <param name="graph">The landblock's room graph.</param>
    /// <param name="cellId">The room.</param>
    /// <param name="clock">The walker's simulated clock, advanced by the falls.</param>
    public static IReadOnlyList<RoomDrop> From(OfflineWalker walker, RoomGraph graph, uint cellId, ref double clock)
    {
        ArgumentNullException.ThrowIfNull(walker);
        ArgumentNullException.ThrowIfNull(graph);
        if (graph.Cells.GetCell(cellId) is not { } cell)
        {
            return [];
        }

        var floorless = graph.Cells.GetStructure(cell).Floors.Count == 0;
        var drops = new List<RoomDrop>();
        foreach (var portal in cell.Portals)
        {
            if (graph.ClosedCause(cell, portal) is null || graph.Planner.DoorwayOf(cell, portal) is not { } door)
            {
                continue;
            }

            var outward = new Vector3(door.Outward.X, door.Outward.Y, 0f);
            var across = new Vector3(-outward.Y, outward.X, 0f);
            var reach = graph.Planner.OpeningWidth(cell, portal) is { } width ? MathF.Max(0f, (width / 2f) - RoomWayCheck.EdgeMetres) : 0f;
            var landedIn = new HashSet<uint>();

            // The middle of the opening is stepped off at every distance; across the opening (as RoomWayCheck tries a doorway) only the plain step, for a level floor the middle line misses (a ledge along a wall).
            foreach (var offset in reach > 0.05f ? [0f, reach / 2f, -reach / 2f, reach, -reach] : (ReadOnlySpan<float>)[0f])
            {
                if (Start(walker, cell, door, outward, across * offset, floorless, ref clock) is not { } start)
                {
                    continue;
                }

                var (from, inside) = start;
                foreach (var past in offset == 0f ? PastMetresTried : [PastMetres])
                {
                    // A body walking off the brink carries on over the drop at its walk while it falls: a landing this far out counts when the fall lasts long enough for that walk to carry it there.
                    if (!walker.Place(from))
                    {
                        break;
                    }

                    walker.Physics.SetVelocity(Vector3.Zero); // each try starts at rest: the last fall's speed is not carried into the next
                    var outAt = new CellFrame(from.CellId, new AcFrame(from.Frame.Origin + (outward * (inside + past)), from.Frame.Orientation));
                    walker.Physics.TryTransitionTo(outAt, carriedContact: false); // as a body already off the ground: retail's edge slide holds a walking body at the brink (CTransition::edge_slide), and a drop is stepping past it
                    var falling = 0.0;
                    for (; falling < FallSeconds && !walker.OnGround; falling += Frame)
                    {
                        clock += Frame;
                        walker.Tick(clock);
                    }

                    var rest = walker.Position;
                    var fell = from.Frame.Origin.Z - rest.Frame.Origin.Z;
                    var carried = PastMetres + (MotionInterpreter.WalkAnimSpeed * falling);
                    // The body stands where the physics says it does: a cell of this landblock, with or without floor polygons of its own (a bridge's cell stands the body on the bridge's floor).
                    if (offset == 0f && past <= carried && walker.OnGround && rest.CellId != cell.Id && fell > CellRoutePlanner.StepUpMetres && graph.Cells.GetCell(rest.CellId) is not null && landedIn.Add(rest.CellId))
                    {
                        drops.Add(new RoomDrop(cell.Id, rest.CellId, from.Frame.Origin, rest.Frame.Origin, fell));
                    }
                    else if (past == PastMetres && walker.OnGround && rest.CellId == portal.OtherCellId && MathF.Abs(fell) <= CellRoutePlanner.StepUpMetres && landedIn.Add(rest.CellId))
                    {
                        // The plain step stood the body on ground in the next cell at the sill's height: a doorway the graph does not walk because that floor is not the cell's own.
                        drops.Add(new RoomDrop(cell.Id, rest.CellId, from.Frame.Origin, rest.Frame.Origin, fell, Level: true));
                    }
                }
            }
        }

        return drops;
    }
    /// <summary>
    /// Where a step through <paramref name="door"/> starts: a body placed <see cref="InsideMetres"/> inside the doorway, shifted by <paramref name="aside"/> across it, then <see cref="ThinInsideMetres"/> inside; in a cell
    /// with no floor of its own, farther back too (<see cref="FloorlessInsideMetres"/>) where the body settles on ground at the sill's height. Null when no body stands in the cell there.
    /// </summary>
    private static (CellFrame From, float Inside)? Start(OfflineWalker walker, EnvCellData cell, Doorway door, Vector3 outward, Vector3 aside, bool floorless, ref double clock)
    {
        foreach (var inside in floorless ? FloorlessInsideMetres : [InsideMetres, ThinInsideMetres])
        {
            walker.Physics.SetVelocity(Vector3.Zero);
            if (walker.Place(new CellFrame(cell.Id, new AcFrame((door.Centre with { Z = door.Sill + 0.05f }) + aside - (outward * inside), Quaternion.Identity))) && walker.Position.CellId == cell.Id && (!floorless || Settles(walker, cell.Id, door.Sill, ref clock)))
            {
                return (walker.Position, inside);
            }
        }

        return null;
    }

    /// <summary>How far inside a doorway of a cell with no floor of its own a step is tried from, nearest first: the plain distances, then back to where the floor a walkway's static gives it starts (Tenkarrdun Foundry's
    /// trap corridor 0x0116018E stands a body 5.7 m back from its south doorway). The converter's own settings.</summary>
    private static readonly float[] FloorlessInsideMetres = [InsideMetres, ThinInsideMetres, 2f, 4f, 6f];

    /// <summary>Whether a body just placed in a cell with no floor of its own comes to rest on ground there within a step of <paramref name="sill"/> (a walkway's static, the cell below's polygons): the floor a doorway's step starts from.</summary>
    private static bool Settles(OfflineWalker walker, uint cellId, float sill, ref double clock)
    {
        for (var falling = 0.0; falling < SettleSeconds && !walker.OnGround; falling += Frame)
        {
            clock += Frame;
            walker.Tick(clock);
        }

        return walker.OnGround && walker.Position.CellId == cellId && MathF.Abs(walker.Position.Frame.Origin.Z - sill) <= CellRoutePlanner.StepUpMetres;
    }

    /// <summary>How long a body placed in a floorless cell is let settle before its ground is judged, in simulated seconds. The converter's own setting.</summary>
    private const double SettleSeconds = 0.5;

    /// <summary>
    /// Where a portal's arrival puts a body: placed at <paramref name="at"/> by the client's sliding placement (<see cref="OfflineWalker.Place"/>), then let fall until it rests. The portal's row names a cell, and the
    /// physics stands the body in the cell the point lies in (Tenkarrdun Foundry's 0x0116042F holds the point of no floor; the body stands in 0x01160433), or drops it through a floorless chute (the Aerlinthe Lower
    /// Reservoir's 0x02ED01B5 drops it 12 m into 0x02ED01B0). Null when the body is not placed, does not rest within <see cref="FallSeconds"/>, or rests in the named cell.
    /// </summary>
    /// <param name="walker">A walker in <paramref name="graph"/>'s landblock's physics world.</param>
    /// <param name="graph">The landblock's room graph.</param>
    /// <param name="at">The portal's destination: its cell and point.</param>
    /// <param name="clock">The walker's simulated clock, advanced by the fall.</param>
    public static RoomDrop? Arrival(OfflineWalker walker, RoomGraph graph, in CellFrame at, ref double clock)
    {
        ArgumentNullException.ThrowIfNull(walker);
        ArgumentNullException.ThrowIfNull(graph);
        walker.Physics.SetVelocity(Vector3.Zero);
        if (!walker.Place(at))
        {
            return null;
        }

        for (var falling = 0.0; falling < FallSeconds && !walker.OnGround; falling += Frame)
        {
            clock += Frame;
            walker.Tick(clock);
        }

        var rest = walker.Position;
        var fell = at.Frame.Origin.Z - rest.Frame.Origin.Z;
        return walker.OnGround && rest.CellId != at.CellId && graph.Cells.GetCell(rest.CellId) is not null
            ? new RoomDrop(at.CellId, rest.CellId, at.Frame.Origin, rest.Frame.Origin, fell, Level: fell <= CellRoutePlanner.StepUpMetres)
            : null;
    }
}
