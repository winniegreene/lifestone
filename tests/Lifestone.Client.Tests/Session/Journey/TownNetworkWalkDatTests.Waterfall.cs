using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Animation;
using Lifestone.Data.World;
using Lifestone.Data.Tests;

namespace Lifestone.Client.Tests.Session.Journey;

public sealed partial class TownNetworkWalkDatTests
{
    [RequiresDatsFact]
    public void Food_Storage_Waterfall_from_the_Barracks_crosses_the_shelf()
    {
        var edge = Routes.Edge("island-to-waterfall");
        var points = edge.WalkIn!;
        var path = points.Select(p => new NavWaypoint(new CellFrame(p.Cell, new AcFrame(p.Origin, Quaternion.Identity)), false)).ToArray();
        using var rig = Rig(path[0].At);
        rig.Streamer.EnsureNow(path[0].At.CellId);
        Assert.Equal(RouteConfirmStatus.Confirmed, rig.Confirmer.ConfirmAll(path));
        Assert.True(Vector3.Distance(path[^1].At.Origin, edge.Origin) < TravelLeg.HopNearMetres);
    }
}
