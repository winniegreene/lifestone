using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Navigation;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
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
    [RequiresDatsFact]
    public void The_planner_finds_the_bots_walk_to_Cindrue_from_its_post_and_back()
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

        var post = new CellFrame(BuffBotWire.Cell, new AcFrame(new Vector3(BuffBotWire.X, BuffBotWire.Y, BuffBotWire.Z), Quaternion.Identity));
        var shop = Assert.IsType<CellFrame>(BotShopTrip.ShopStand(fixture.Dats, post));
        Assert.NotEqual(BuffBotWire.ShopCell, shop.CellId);
        var there = planner.SourceFor(post.CellId, shop.CellId, map).Plan(post, NavGoal.ToPoint(new NavPoint(shop.CellId & 0xFFFF0000u, shop.Frame.Origin), shop.CellId), new NavScars());
        output.WriteLine($"post -> shop: {there.Status} {there.Reason}, {there.Waypoints.Count} waypoints");
        Assert.Equal(NavPathStatus.Found, there.Status);
        Assert.Equal(shop.CellId, there.Waypoints[^1].At.CellId);

        var home = planner.SourceFor(shop.CellId, post.CellId, map).Plan(shop, NavGoal.ToPoint(new NavPoint(BuffBotWire.Cell & 0xFFFF0000u, post.Frame.Origin), BuffBotWire.Cell & 0xFFFF0000u), new NavScars());
        output.WriteLine($"shop -> post: {home.Status} {home.Reason}, {home.Waypoints.Count} waypoints");
        Assert.Equal(NavPathStatus.Found, home.Status);
    }
}
