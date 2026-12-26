using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Animation;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;
using Lifestone.Data.Tests;
using Lifestone.Data.World;
using static Lifestone.Client.Session.Quests.ChasingOswald;

namespace Lifestone.Client.Tests.Session.Journey;

public sealed class ChasingOswaldWalkDatTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    [RequiresDatsFact]
    public void The_three_access_dungeons_have_walks_from_their_portal_drops()
    {
        Walk(LugianPortal, new(0, -64, 0.005f), At(LugianCorpse));
        Walk(RuschkPortal, new(170, -18, 0.005f), At(RuschkCorpse));
        Walk(PrisonPortal, new(20, 0, 0.005f), At(Chest));
    }

    [RequiresDatsFact]
    public void The_optional_jaw_run_uses_the_dungeon_legs_for_its_descent()
    {
        AssertWalk(Drop(AbhorrentVault), new(70, -20, 0.005f), At(AbhorrentEater), new NavMap(), withLegs: true);
    }

    [RequiresDatsFact]
    public void The_Silyun_drop_connects_to_the_Huntsman()
    {
        var builder = new LandblockCollisionBuilder(fixture.Dats);
        var map = new NavMap();
        foreach (var block in new[] { new LandblockCoord(0x26, 0xEC), new LandblockCoord(0x27, 0xEC) })
            map.Attach(NavTileBuilder.Build(builder.Build(block)));
        AssertWalk(BladePlaces.Drop(42998), new(175.927f, 110.334f, 80.005f), At(Huntsman), map);
    }

    [Fact]
    public void The_shared_door_table_has_the_linked_prison_opener()
    {
        var door = DoorLevers.Default.Of(0x7001E052);
        Assert.NotNull(door);
        var lever = Assert.Single(door.Levers);
        Assert.Equal(0x7001E058u, lever.Guid);
        Assert.Equal(2694, lever.Link);
    }

    private void Walk(uint portal, Vector3 origin, QuestPlace target) =>
        AssertWalk(Drop(portal), origin, target, new NavMap());

    private void AssertWalk(uint cell, Vector3 origin, QuestPlace target, NavMap map, bool withLegs = false)
    {
        var planner = new JourneyLegPlanner(fixture.Dats);
        var start = new CellFrame(cell, new AcFrame(origin, Quaternion.Identity));
        var goal = NavGoal.ToPoint(new NavPoint(target.Cell & 0xFFFF0000u, target.Point!.Value), target.Cell);
        var source = planner.SourceFor(cell, target.Cell, map);
        if (withLegs)
            Assert.NotNull(planner.GiveDungeonLegs(source, cell, target.Cell, () => (200, 200), NullLogSink.Instance, "oswald-test"));
        var path = source.Plan(start, goal, new NavScars());
        Assert.True(path.Status == NavPathStatus.Found, $"Walk to {target.Name}: {path.Status} {path.Reason}");
        Assert.InRange(Vector3.Distance(path.Waypoints[^1].At.Origin, target.Point!.Value), 0, 4);
    }
}
