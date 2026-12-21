using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;
using Lifestone.Data.Animation;
using Lifestone.Data.Physics.Geometry;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Tests;
using Lifestone.Data.World;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Journey;

[Trait("Tier", "Exhaustive")]
public sealed class DenAccessDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    [RequiresDatsFact]
    public void The_Fort_Tethana_drop_reaches_the_Aluvian_tie_point_and_entry()
    {
        var dats = fixture.Dats;
        var geometry = new PhysicsGeometryLibrary(dats);
        var rig = new OfflineWalkRig(dats, geometry, new DatAnimationSource(dats), new LandblockCollisionBuilder(dats, geometry).Build, NullLogSink.Instance);
        var den = GroundCatalog.Get("black-spawn-den-aluvian");
        var input = new RungRouteInput(den, RungDirection.Out, RungWhere.Home, "holtburg", 71, true, true, true, PortalTie.Untied, false);
        var routes = TravelRoutes.Default;
        var plan = RungRoute.Decide(input, routes);
        Assert.Null(plan.Stop);
        var hop = routes.Edge(plan.Legs.Last(l => l.Kind == RungLegKind.Hop).Label);
        var start = new CellFrame(hop.DestCell, new AcFrame(hop.DestOrigin, Quaternion.Identity));
        var entry = den.Entry!;
        foreach (var leg in plan.Legs.Where(l => l.Kind == RungLegKind.Run))
        {
            var point = new NavPoint(leg.Cell & 0xFFFF0000u, leg.At);
            var run = rig.Walk(new OfflineWalkRequest(leg.Label, start, NavGoal.ToPoint(point, leg.Cell), 1200)
            {
                RunSkill = 230,
                PathSource = map => new JourneyLegPlanner(dats).SourceFor(start.CellId, leg.Cell, map),
                JourneyKeepOff = true,
            });
            output.WriteLine($"{run.State} {run.Reason} {run.SimSeconds:F1}s {run.WalkedMetres:F1} m at {run.End}");
            Assert.Equal(NavRunState.Arrived, run.State);
            start = run.End;
        }

        Assert.Equal(entry.FrontCell, start.CellId);
        var portal = new NavPoint(entry.Cell & 0xFFFF0000u, entry.Origin);
        var goal = NavGoal.ToObject(entry.Guid, portal, (float)DenTravelStation.PortalRangeMetres, needSight: false, null);
        var seek = rig.Walk(new OfflineWalkRequest("entry-seek", start, goal, 30)
        {
            RunSkill = 230,
            PathSource = map => new JourneyLegPlanner(dats).SourceFor(start.CellId, JourneyLegPlanner.GoalCellOf(goal), map),
        });
        Assert.True(seek.State is NavRunState.Arrived or NavRunState.ArrivedWithoutSight, seek.Reason);
        Assert.True(seek.LeftMetres <= DenTravelStation.PortalRangeMetres);
    }
}
