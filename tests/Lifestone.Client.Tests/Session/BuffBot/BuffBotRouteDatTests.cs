using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Navigation;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.World;
using Lifestone.Data.Animation;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;
using Lifestone.Data.Tests;
using Lifestone.Data.World;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.BuffBot;

/// <summary>
/// The bot's walk to Archmage Cindrue (<c>BotShopTrip</c>) on the retail dats: the journeys' leg planner finds a whole path from its post to her shop floor and back (Exhaustive tier, as the journeys' other
/// dat tests). What this does not show: the walk itself, which is proved by the bot's own trip.
/// </summary>
[Trait("Tier", "Exhaustive")]
public sealed class BuffBotRouteDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    [RequiresDatsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_planner_finds_the_walk_to_the_shop_and_back(bool wren)
    {
        var planner = new JourneyLegPlanner(fixture.Dats);
        var builder = new LandblockCollisionBuilder(fixture.Dats);
        var map = new NavMap();
        for (var x = 0xA8; x <= 0xAA; x++)
        {
            for (var y = 0xB3; y <= 0xB5; y++)
            {
                map.Attach(NavTileBuilder.Build(builder.Build(new LandblockCoord((byte)x, (byte)y))));
            }
        }

        var post = wren ? WrenScenario.Post : new CellFrame(BuffBotWire.Cell, new AcFrame(new Vector3(BuffBotWire.X, BuffBotWire.Y, BuffBotWire.Z), Quaternion.Identity));
        var shop = Assert.IsType<CellFrame>(BotShopTrip.ShopStand(fixture.Dats, post, wren ? WrenStorage.Shop : null));
        if (wren)
        {
            var seller = WrenStorage.Shop;
            var at = new CellFrame(seller.Cell, new AcFrame(seller.Point, Quaternion.Identity));
            Assert.True(shop.IsOutdoor);
            Assert.True(ShopWindow.For(fixture.Dats)!.Visible(shop, at));
        }
        else Assert.NotEqual(BuffBotWire.ShopCell, shop.CellId);
        var there = planner.SourceFor(post.CellId, shop.CellId, map).Plan(post, NavGoal.ToPoint(new NavPoint(shop.CellId & 0xFFFF0000u, shop.Frame.Origin), shop.CellId), new NavScars());
        output.WriteLine($"post -> shop: {there.Status} {there.Reason}, {there.Waypoints.Count} waypoints");
        Assert.Equal(NavPathStatus.Found, there.Status);
        Assert.Equal(shop.CellId, there.Waypoints[^1].At.CellId);

        var home = planner.SourceFor(shop.CellId, post.CellId, map).Plan(shop, NavGoal.ToPoint(new NavPoint(BuffBotWire.Cell & 0xFFFF0000u, post.Frame.Origin), BuffBotWire.Cell & 0xFFFF0000u), new NavScars());
        output.WriteLine($"shop -> post: {home.Status} {home.Reason}, {home.Waypoints.Count} waypoints");
        Assert.Equal(NavPathStatus.Found, home.Status);

        if (wren) return;

        // Measured position after closing the shop, upstairs beside the stairs.
        var start = new CellFrame(0xA9B4011B, new AcFrame(new Vector3(147.83f, 133.76f, 69.01f), Quaternion.Identity));
        var source = planner.SourceFor(start.CellId, post.CellId, map);
        var rooms = Assert.IsAssignableFrom<INavRoomSource>(source).Rooms;
        var centre = NavPoint.BlockOrigin(0xA9B40000) + new Vector2(152.35f, 132.55f);
        var vendor = new RoomBody(0x7A9B4033, "Archmage Cindrue", centre, 69.01f, 1.16f);
        var goal = NavGoal.ToPoint(new NavPoint(BuffBotWire.Cell & 0xFFFF0000u, post.Frame.Origin), BuffBotWire.Cell & 0xFFFF0000u);
        var origin = NavPoint.BlockOrigin(rooms.LandblockId);
        bool CrossesVendor(NavPath path)
        {
            var previous = start.Frame.Origin;
            foreach (var waypoint in path.Waypoints.TakeWhile(w => w.At.CellId == start.CellId))
            {
                var at = waypoint.At.Frame.Origin;
                if (RoomBody.Meets(vendor, origin + new Vector2(previous.X, previous.Y), previous.Z, origin + new Vector2(at.X, at.Y), at.Z))
                {
                    return true;
                }

                previous = at;
            }

            return false;
        }

        Assert.True(CrossesVendor(source.Plan(start, goal, new NavScars())));
        rooms.Bodies = [vendor];
        var exit = source.Plan(start, goal, new NavScars());
        Assert.Equal(NavPathStatus.Found, exit.Status);
        Assert.False(CrossesVendor(exit));
    }
}
