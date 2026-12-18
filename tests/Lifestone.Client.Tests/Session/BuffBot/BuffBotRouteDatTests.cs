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
/// The bot's walk to Archmage Cindrue (<c>BotShopTrip</c>) on the retail dats: the journeys' leg planner finds a whole path from its post to her entry hall and back (Exhaustive tier, as the journeys' other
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
        var hall = new CellFrame(BuffBotWire.ShopCell, new AcFrame(new Vector3(BuffBotWire.ShopX, BuffBotWire.ShopY, BuffBotWire.ShopZ), Quaternion.Identity));
        var there = planner.SourceFor(post.CellId, hall.CellId, map).Plan(post, NavGoal.ToPoint(new NavPoint(BuffBotWire.ShopCell & 0xFFFF0000u, hall.Frame.Origin), BuffBotWire.ShopCell), new NavScars());
        output.WriteLine($"post -> hall: {there.Status} {there.Reason}, {there.Waypoints.Count} waypoints");
        Assert.Equal(NavPathStatus.Found, there.Status);
        Assert.Equal(BuffBotWire.ShopCell, there.Waypoints[^1].At.CellId);

        var home = planner.SourceFor(hall.CellId, post.CellId, map).Plan(hall, NavGoal.ToPoint(new NavPoint(BuffBotWire.Cell & 0xFFFF0000u, post.Frame.Origin), BuffBotWire.Cell & 0xFFFF0000u), new NavScars());
        output.WriteLine($"hall -> post: {home.Status} {home.Reason}, {home.Waypoints.Count} waypoints");
        Assert.Equal(NavPathStatus.Found, home.Status);
    }
}
