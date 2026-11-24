using System.Globalization;
using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Navigation;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;
using Lifestone.Client.World;
using Lifestone.Data.Animation;
using Lifestone.Data.Tests;
using Lifestone.Data.World;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// On the retail dats: every hop front of the travel file stands outside the reach the walk to it keeps its own portal off by (<see cref="TravelLeg.FrontKeepMetres"/>), so the runner's check before a walk
/// (<c>portal-keep-off:&lt;portal&gt;: the goal stands ... from the walk's own portal</c>) never refuses the hop's own front. The fronts are the hop's own choices in its order: <see cref="TravelLeg.HopFront"/>, then the room that
/// holds the point (<see cref="TravelLeg.FrontRoomIn"/>), from every arrival in the portal's landblock and its From place, and the recovery's other side (<see cref="TravelLeg.FrontOf"/>). See docs/session.md, the portal keep-off's own portal.
/// </summary>
public sealed class PortalFrontKeepOffDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private static TravelRoutes Routes => TravelRoutes.Default;

    /// <summary>
    /// Every front clears its own portal's reach; the same fronts with the room search blind to the portal (the rule before) are counted and printed, and the live one is among them: sprint 18 (step3-levelup.log, 19:15:18 UTC), hop
    /// network-to-sawato from the Holtburg drop, its approach front moved 0.5 m to (137.5, -84.9), 2.83 m from the Sawato Portal, inside the 2.84 m reach; it now stands in a room clear of the reach. A front refused before may stand
    /// in no room now (no point within the snap clears the reach: the hop's recovery fails by name before a walk); a front that stood clear never loses its room.
    /// </summary>
    [RequiresDatsFact]
    public void Every_hop_front_stands_outside_its_own_portal_s_reach()
    {
        var planner = new JourneyLegPlanner(fixture.Dats);
        var reach = TravelLeg.FrontKeepMetres;
        Assert.Equal(PortalKeepOff.OwnReach(NavRunner.StopMetres(NavGoal.DefaultStopTolerance)), reach);
        var inside = new List<string>();
        var before = new List<string>();
        var roomless = new List<string>();
        var cleared = new List<string>();
        var lost = new List<string>();
        var distinct = new HashSet<(string, int, int)>();
        var fronts = 0;
        foreach (var edge in Routes.Edges)
        {
            var portal = RungPortal.Of(edge, Routes);
            var portalCell = TravelLeg.CellAt(portal.Cell, portal.Origin);
            var self = portal.Global();
            var keep = portal.KeepOffForFront();
            foreach (var from in FromsOf(edge, portal))
            {
                var (cell, at, basis, _) = TravelLeg.HopFront(portal, portalCell, from, keep, (c, a) => LandDefs.IsOutdoorCell(c) || TravelLeg.FrontRoomIn(planner.CellsOf(c), c, a, portal.Origin) is { Moved: 0f });
                if (basis == TravelLeg.FrontBasisPortal)
                {
                    continue; // the walk goes to the portal itself and keeps off the others alone (TravelLeg.FrontWalkKeep)
                }

                var (other, otherAt, _) = TravelLeg.FrontOf(portal with { Facing = basis == TravelLeg.FrontBasisFacing ? null : portal.Facing }, portalCell, from);
                foreach (var (c, a, side) in new[] { (cell, at, basis), (other, otherAt, "recovery") })
                {
                    fronts++;
                    var now = Placed(planner, c, a, portal.Origin);
                    var old = Placed(planner, c, a, null);
                    var text = string.Create(CultureInfo.InvariantCulture, $"{edge.Key} {side} from 0x{from.CellId:X8} ({from.Origin.X:0.0}, {from.Origin.Y:0.0})");
                    if (Within(now, portal, self, reach) is { } m)
                    {
                        inside.Add(string.Create(CultureInfo.InvariantCulture, $"{text}: {m:0.00} m"));
                    }

                    var wasInside = Within(old, portal, self, reach) is not null;
                    if (!LandDefs.IsOutdoorCell(c) && Roomed(planner, c, a, null) && !Roomed(planner, c, a, portal.Origin))
                    {
                        (wasInside ? roomless : lost).Add(text); // a front refused before stands in no room now (the recovery fails by name, front-in-no-room); one that stood clear must keep its room
                    }
                    else if (wasInside)
                    {
                        cleared.Add(string.Create(CultureInfo.InvariantCulture, $"{text}: ({now.At.X:0.0}, {now.At.Y:0.0}) {Vector2.Distance(new NavPoint(now.Cell & 0xFFFF0000u, now.At).Global, self):0.00} m"));
                    }

                    if (Within(old, portal, self, reach) is { } o)
                    {
                        distinct.Add((edge.Key, (int)MathF.Round(old.At.X * 10f), (int)MathF.Round(old.At.Y * 10f)));
                        before.Add(string.Create(CultureInfo.InvariantCulture, $"{text}: ({old.At.X:0.0}, {old.At.Y:0.0}) {o:0.00} m"));
                    }
                }
            }
        }

        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{fronts} fronts of {Routes.Edges.Count} edges, reach {reach:0.000} m; inside before the fix: {before.Count} ({distinct.Count} points of {distinct.Select(d => d.Item1).Distinct().Count()} portals)"));
        before.ForEach(output.WriteLine);
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"now: {cleared.Count} of them stand in a room clear of the reach; {roomless.Count} stand in no room (front-in-no-room)"));
        cleared.ForEach(output.WriteLine);
        Assert.Contains(before, b => b.StartsWith("network-to-sawato approach from 0x00070143", StringComparison.Ordinal));
        Assert.Contains(cleared, b => b.StartsWith("network-to-sawato approach from 0x00070143", StringComparison.Ordinal)); // the live walk's front now stands clear, in a room
        Assert.True(inside.Count == 0, string.Join("\n", inside));
        Assert.True(lost.Count == 0, "a front that stood clear in a room before stands in no room now:\n" + string.Join("\n", lost));
    }

    /// <summary>Where a hop starts: every arrival of the travel file in the portal's landblock or its From place.</summary>
    private static IEnumerable<CellFrame> FromsOf(TravelEdge edge, RungPortal portal) =>
        Routes.Edges
            .Where(e => e.DestCell >> 16 == edge.Cell >> 16 || portal.FromLandblocks.Contains((ushort)(e.DestCell >> 16)))
            .Select(e => new CellFrame(e.DestCell, new AcFrame(e.DestOrigin, Quaternion.Identity)))
            .Distinct();

    /// <summary>The hop's room for a front (the leg's FrontRoom): an outdoor point as it is; indoors the room's point, or the point itself in no room.</summary>
    private static (uint Cell, Vector3 At) Placed(JourneyLegPlanner planner, uint cell, Vector3 at, Vector3? portal) =>
        LandDefs.IsOutdoorCell(cell) ? (cell, at) : TravelLeg.FrontRoomIn(planner.CellsOf(cell), cell, at, portal) is { } room ? (room.Cell, room.At) : (cell, at);

    private static bool Roomed(JourneyLegPlanner planner, uint cell, Vector3 at, Vector3? portal) => TravelLeg.FrontRoomIn(planner.CellsOf(cell), cell, at, portal) is not null;

    /// <summary>The front's planar metres from its portal when the runner would refuse it (inside the reach at the portal's storey), else null.</summary>
    private static float? Within((uint Cell, Vector3 At) front, RungPortal portal, Vector2 self, float reach)
    {
        var metres = Vector2.Distance(new NavPoint(front.Cell & 0xFFFF0000u, front.At).Global, self);
        return metres < reach && MathF.Abs(front.At.Z - portal.Origin.Z) <= PortalKeepOff.StoreyMetres ? metres : null;
    }
}
