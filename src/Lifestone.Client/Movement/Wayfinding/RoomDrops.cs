using System.Numerics;
using Lifestone.Client.Movement.Routes;
using Lifestone.Data.Animation;
using Lifestone.Data.Motion;
using Lifestone.Data.Physics.Objects;
using Lifestone.Data.World;

namespace Lifestone.Client.Movement.Wayfinding;

/// <summary>A one-way drop: a body steps through a doorway the room graph does not walk and comes to rest on a lower floor.</summary>
/// <param name="FromCell">The room stepped out of.</param>
/// <param name="ToCell">The room the body lands in.</param>
/// <param name="Start">Where the step starts, just inside the doorway.</param>
/// <param name="Landing">Where the body comes to rest.</param>
/// <param name="DropMetres">How far it fell.</param>
public sealed record RoomDrop(uint FromCell, uint ToCell, Vector3 Start, Vector3 Landing, float DropMetres);

/// <summary>
/// The drops out of a room (M7 head start, docs/dungeon-maps.md), by the client's own physics: for each doorway the room graph does not walk (<see cref="RoomGraph.ClosedCause"/>, one with a doorway shape), a body placed just inside
/// it steps out past the sill (<see cref="PhysicsObj.TryTransitionTo"/>, as a body off the ground: a walking one the edge slide holds at the brink) and, when it is then off the ground, falls under the physics' own gravity (<see cref="OfflineWalker.Tick"/>) until it rests. A rest on a floor of another room of
/// the landblock, lower than the start by more than a step, is a drop: a way one way only. A body that never rests within <see cref="FallSeconds"/>, or rests where it started, is none.
/// The drop's height is recorded; the damage ACE does on landing (Player_Move.cs:247-276 @95ef426d) is judged by the spot ranking (<c>SpotRanking.FallDamage</c>).
/// </summary>
public static class RoomDrops
{
    /// <summary>How far inside the doorway the step starts, as the rooms verb tries a closed doorway (<c>CrossingTryMetres</c>). The converter's own setting.</summary>
    public const float InsideMetres = 0.7f;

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
        if (graph.Cells.GetCell(cellId) is not { } cell || graph.Cells.GetStructure(cell).Floors.Count == 0)
        {
            return [];
        }

        var drops = new List<RoomDrop>();
        foreach (var portal in cell.Portals)
        {
            if (graph.ClosedCause(cell, portal) is null || graph.Planner.DoorwayOf(cell, portal) is not { } door)
            {
                continue;
            }

            var outward = new Vector3(door.Outward.X, door.Outward.Y, 0f);
            var start = new CellFrame(cell.Id, new AcFrame(door.Centre with { Z = door.Sill + 0.05f } - (outward * InsideMetres), Quaternion.Identity));
            if (!walker.Place(start) || walker.Position.CellId != cell.Id)
            {
                continue;
            }

            var from = walker.Position;
            var landedIn = new HashSet<uint>();
            foreach (var past in PastMetresTried)
            {
                // A body walking off the brink carries on over the drop at its walk while it falls: a landing this far out counts when the fall lasts long enough for that walk to carry it there.
                if (!walker.Place(from))
                {
                    break;
                }

                walker.Physics.SetVelocity(Vector3.Zero); // each try starts at rest: the last fall's speed is not carried into the next
                var outAt = new CellFrame(from.CellId, new AcFrame(from.Frame.Origin + (outward * (InsideMetres + past)), from.Frame.Orientation));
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
                if (past <= carried && walker.OnGround && rest.CellId != cell.Id && fell > CellRoutePlanner.StepUpMetres && graph.Cells.GetCell(rest.CellId) is not null && landedIn.Add(rest.CellId))
                {
                    drops.Add(new RoomDrop(cell.Id, rest.CellId, from.Frame.Origin, rest.Frame.Origin, fell));
                }
            }
        }

        return drops;
    }
}
