using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Animation;
using Lifestone.Data.World;
using Xunit;

namespace Lifestone.Client.Tests.Movement.Wayfinding;

/// <summary>
/// A named way taken up from where the body stands (<see cref="RoomWayOut.FromBody"/>), through its two callers: a go step's authored way (<see cref="AuthoredWaySource"/>,
/// 1 m) and a building's way out (<see cref="RoomWayOut.OnPointMetres"/>). The way is Nen Ai's stair down, the file's step 18; the live start is the body's after the
/// gives (m6r7 one-window.log 04:05:17.453 UTC, `player in cell 0xD8530100 at (83.30, 185.97, 36.41)`).
/// </summary>
public sealed class WayFromBodyTests
{
    private static readonly CellFrame[] Way =
    [
        At(0xD8530100, 84.2f, 185.6f, 36.5f),
        At(0xD8530101, 84.2f, 182.2f, 33.8f),
        At(0xD8530101, 80.5f, 181.6f, 32.05f),
    ];

    /// <summary>Where the way picks up from a body, for both callers.</summary>
    /// <param name="x">The body's x.</param>
    /// <param name="y">The body's y.</param>
    /// <param name="z">The body's z.</param>
    /// <param name="authored">The first point an authored way keeps (a 1 m pass).</param>
    /// <param name="wayOut">The first point a way out keeps (a 0.1 m pass).</param>
    [Theory]
    [InlineData(83.30f, 185.97f, 36.41f, 0, 0)] // beside the head, 0.98 m off it, not walked: the head is kept (it was dropped, and the line cut the stair's side wall)
    [InlineData(84.251f, 185.878f, 36.41f, 0, 0)] // behind the head, 0.28 m off it, on the stair's line: kept
    [InlineData(84.2f, 185.0f, 36.0f, 1, 0)] // 0.6 m past the head down the stair: passed for the authored way, kept by the way out
    [InlineData(84.22f, 185.62f, 36.5f, 1, 1)] // on the head: passed by both
    [InlineData(80.9f, 181.7f, 32.1f, 2, 2)] // at the foot: the last point stays the goal
    public void A_way_keeps_a_point_the_body_has_not_walked(float x, float y, float z, int authored, int wayOut)
    {
        var body = At(0xD8530100, x, y, z);

        var plan = new AuthoredWaySource(Way).Plan(body, new NavGoal(), new NavScars());
        Assert.Equal(body, plan.Waypoints[0].At);
        Assert.Equal(Way[authored..], plan.Waypoints.Skip(1).Select(w => w.At));

        var outward = RoomWayOut.FromBody(Way, body, RoomWayOut.OnPointMetres);
        Assert.Equal(Way[wayOut..], outward.Skip(1).Select(w => w.At));
    }

    private static CellFrame At(uint cell, float x, float y, float z) => new(cell, new AcFrame(new Vector3(x, y, z), Quaternion.Identity));
}
