using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Data.Tests;

namespace Lifestone.Client.Tests.Movement.Wayfinding;

/// <summary>
/// A fight walk's cell goal on the real dats, drawing nothing: Dora's hunt at Kryst (<c>massein-walk-r3</c>, 2026-12-10 03:35:43 UTC) failed three legs <c>goal-blocked</c>; the outdoor cells 0xEB1D0038 and 0xEB1D0037 have
/// their spots on buildings, and no creature was on the plan's map. The goal is a place to look for targets (<see cref="NavGoal.OpenWithin"/>), planned by the path source every walk uses (<see cref="OutdoorPathSource"/>).
/// </summary>
public sealed class PlaceGoalDatTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    /// <summary>The Mosswart Townsfolk of the ground (weenie 35389): she beats them (fight-sim, 0.0% deaths with 1 to 6 on her), so their discs are costs, never walls.</summary>
    private const uint Townsfolk = 35389;

    [RequiresDatsTheory]
    [InlineData(156f, 180f)]
    [InlineData(156f, 156f)]
    public void A_cell_goal_on_a_building_in_a_ground_full_of_creatures_she_beats_is_planned_to_the_nearest_open_spot(float x, float y)
    {
        var map = VillaWalkDatTests.MapOf(fixture.Dats, 0xEA, 0xEC, 0x1C, 0x1E);
        var spot = new NavPoint(0xEB1D0000, new Vector3(x, y, 16.5f));
        Assert.True(map.TryGetNode(spot, out var node));
        Assert.True((node.Flags & NavFlags.Blocked) != 0, node.ToString()); // a static covers the cell's spot
        var from = new NavPoint(0xEB1D0000, new Vector3(164.96f, 139.95f, 16f)); // where she stood (03:35:43.419)

        var planner = new PathPlanner(map) { Creatures = new NavCreatures() };
        var disc = NavCreatures.AggroRadius(CreatureAwareness.MetresOf(Townsfolk));
        planner.Creatures.Set(Enumerable.Range(0, 37).Select(i => new NavCreature(
            0x80010000u + (uint)i,
            spot.Global + new Vector2(MathF.Cos(i * 0.7f), MathF.Sin(i * 0.7f)) * (3f + (i * 2.4f)), // 37 of them within 92 m, the nearest 3 m from the spot
            disc)));
        var source = new OutdoorPathSource(planner);
        var scars = new NavScars();

        Assert.Equal("goal-blocked", source.Plan(NavMap.ToCellFrame(from), NavGoal.ToPoint(spot), scars).Reason); // the exact spot: as live
        var path = source.Plan(NavMap.ToCellFrame(from), NavGoal.ToPoint(spot) with { OpenWithin = (float)OutdoorFightWalk.CellOpenWithinMetres }, scars);

        Assert.Equal(NavPathStatus.Found, path.Status);
        var moved = Assert.IsType<NavPoint>(path.MovedGoal);
        Assert.InRange(moved.HorizontalDistance(spot), 0f, (float)OutdoorFightWalk.CellOpenWithinMetres);
        Assert.InRange(Vector2.Distance(path.Waypoints[^1].Point.Global, moved.Global), 0f, 0.01f); // the route ends at the moved goal
        Assert.True(map.TryGetNode(moved, out var open) && (open.Flags & NavFlags.Blocked) == 0, open.ToString());
    }
}
