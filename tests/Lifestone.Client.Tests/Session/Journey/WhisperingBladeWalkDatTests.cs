using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Animation;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;
using Lifestone.Data.Tests;
using Lifestone.Data.World;

namespace Lifestone.Client.Tests.Session.Journey;

public sealed class WhisperingBladeWalkDatTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    [RequiresDatsFact]
    public void The_Silyun_turn_in_climbs_the_stairs_to_Grand_Mothers_floor()
    {
        var planner = new JourneyLegPlanner(fixture.Dats);
        var builder = new LandblockCollisionBuilder(fixture.Dats);
        var map = new NavMap();
        foreach (var block in new[] { new LandblockCoord(0x26, 0xEC), new LandblockCoord(0x27, 0xEC) })
            map.Attach(NavTileBuilder.Build(builder.Build(block)));

        var drop = new CellFrame(BladePlaces.Drop(42998), new AcFrame(new(175.927f, 110.334f, 80.005f), Quaternion.Identity));
        var stand = BladePlaces.Approach(28699);
        var goal = NavGoal.ToPoint(new NavPoint(stand.Cell & 0xFFFF0000u, stand.Point!.Value), stand.Cell);
        var path = planner.SourceFor(drop.CellId, stand.Cell, map).Plan(drop, goal, new NavScars());
        Assert.Equal(NavPathStatus.Found, path.Status);
        Assert.Contains(path.Waypoints, w => w.At.CellId == 0x27EC0112);
        var end = path.Waypoints[^1].At;
        Assert.Equal(0x27EC010Fu, end.CellId);
        var npc = BladePlaces.At(28699).Point!.Value;
        Assert.InRange(MathF.Abs(end.Origin.Z - npc.Z), 0, 0.1f);
        Assert.InRange(Vector3.Distance(end.Origin, npc), 1, 4);
    }
}
