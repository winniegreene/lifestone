using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Lifestone.Client.Movement.Routes;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;
using Lifestone.Data.Dat;
using Lifestone.Data.Tests;
using Lifestone.Data.World;
using Lifestone.Tests.Shared;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// Check the portal hubs' background preparation against cold plans on the same game data.
/// </summary>
public sealed class HubWarmUpDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private static TravelRoutes Routes => TravelRoutes.Default;

    private DatSet Dats => fixture.Dats;

    private static int DropCount(string hub) =>
        Routes.Edges.Where(e => e.To == hub && !e.Walk).Select(e => (e.DestCell, e.DestOrigin)).Distinct().Count();

    [RequiresDatsTheory]
    [InlineData("town-network")]
    [InlineData("facility-hub")]
    public void The_hub_warm_up_walks_from_each_drop_to_each_portals_front(string hub)
    {
        Assert.Contains(hub, JourneyLegPlanner.PortalHubs);
        var drops = DropCount(hub);
        var portals = Routes.Edges.Count(e => e.From == hub && !e.Walk);
        var planner = new JourneyLegPlanner(Dats);

        var warm = planner.HubWarmUp(Routes, hub);

        Assert.NotNull(warm);
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{drops} drops x {portals} portals: {warm.Value.Walks} walks"));
        Assert.Equal(drops * portals, warm.Value.Walks); // asked: a walk from each drop to each portal's front (the work leaves out a front the hub's rooms cannot hold)
        Assert.Null(planner.HubWarmUp(Routes, "no-such-hub"));
    }

    [RequiresDatsTheory]
    [Trait("Tier", "Exhaustive")]
    [InlineData("holtburg-to-network", "network-to-uziz")]
    [InlineData("network-to-facility-hub", "hub-burrow")]
    public async Task A_walk_on_the_warmed_memo_is_the_cold_memos_walk_in_a_fraction_of_its_time(string entry, string exit)
    {
        var from = Routes.Edge(entry);
        var to = Routes.Edge(exit);
        var cache = new JourneyHubCache();
        var warmed = new JourneyLegPlanner(Dats, hub: cache);
        var work = warmed.HubWarmUp(Routes, from.To)!.Value;
        var ahead = Stopwatch.StartNew();
        var planned = await Task.Run(work.Work); // on a thread of its own, as the host runs it: it loads the cells and makes the memo there
        ahead.Stop();
        Assert.InRange(planned, work.Walks - DropCount(from.To), work.Walks);

        var cold = new JourneyLegPlanner(Dats);
        var (coldRoute, coldMs) = Walk(cold, from.DestCell, from.DestOrigin, to);
        var next = new JourneyLegPlanner(Dats, hub: cache);
        Assert.Same(warmed.RoomsMemoOf(from.DestCell), next.RoomsMemoOf(from.DestCell));
        Assert.NotSame(cold.RoomsMemoOf(from.DestCell), next.RoomsMemoOf(from.DestCell));
        var (warmRoute, warmMs) = Walk(next, from.DestCell, from.DestOrigin, to);

        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"ahead {ahead.Elapsed.TotalMilliseconds:0} ms for {planned} of {work.Walks} walks, {exit} cold {coldMs:0} ms, on the warmed memo {warmMs:0} ms"));
        Assert.NotNull(coldRoute);
        Assert.NotNull(warmRoute);
        Assert.Equal(coldRoute!.Cells, warmRoute!.Cells);
        Assert.Equal(coldRoute.Waypoints.Count, warmRoute.Waypoints.Count);
        for (var i = 0; i < coldRoute.Waypoints.Count; i++)
        {
            Assert.Equal(coldRoute.Waypoints[i].CellId, warmRoute.Waypoints[i].CellId);
            Assert.True(Vector3.Distance(coldRoute.Waypoints[i].Origin, warmRoute.Waypoints[i].Origin) <= 1e-3f, $"waypoint {i}");
        }

        Assert.True(warmMs < coldMs / 5, $"the walk on the warmed memo took {warmMs:0} ms, cold {coldMs:0} ms");
    }

    /// <summary>The hop's walk from a drop to <paramref name="portal"/>'s front on <paramref name="planner"/>'s memo, bare: its route and its time.</summary>
    private static (CellRoute? Route, double Ms) Walk(JourneyLegPlanner planner, uint fromCell, Vector3 from, TravelEdge portal)
    {
        var rung = RungPortal.Of(portal, Routes);
        var at = new CellFrame(fromCell, new Lifestone.Data.Animation.AcFrame(from, Quaternion.Identity));
        var (cell, front, _, _) = TravelLeg.HopFront(rung, rung.Cell, at, rung.KeepOffForFront(), (c, a) => LandDefs.IsOutdoorCell(c) || TravelLeg.FrontRoomIn(planner.CellsOf(c), c, a) is { Moved: 0f });
        var (toCell, to) = TravelLeg.FrontRoomIn(planner.CellsOf(cell), cell, front) is { } room ? (room.Cell, room.At) : (cell, front);
        var memo = planner.RoomsMemoOf(fromCell);
        var graph = new RoomGraph(memo.Cells, memo.MaxLean, memo.HeadSlack, memo);
        var clock = Stopwatch.StartNew();
        var route = graph.Plan(fromCell, from, toCell, to);
        return (route, clock.Elapsed.TotalMilliseconds);
    }
}
