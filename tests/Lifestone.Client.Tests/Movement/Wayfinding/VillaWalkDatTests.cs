using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Data.Dat;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;
using Lifestone.Data.Tests;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Movement.Wayfinding;

/// <summary>
/// The villa walks of <c>cache/m6/sprint/run-fresh-m6r7n/step3-levelup.log</c> (2026-12-10 01:38 to 01:42 UTC, F-1172) planned on the real dats, drawing nothing: the outdoor planner over the attached tiles, each built with its
/// neighbours, as the streamer builds them.
/// </summary>
public sealed class VillaWalkDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    /// <summary>The Mosswart Cynic's wake disc in metres, from the live log (01:38:18.566: sight 24 m + its body 0.79 m + hers 0.48 m).</summary>
    private const float CynicDiscMetres = 25.27f;

    /// <summary>The Cynic Event Gen's spawn radius in metres: weenie 87772's GeneratorRadius (weenie_properties_float type 43 = 15; its rows scatter, where_Create 2).</summary>
    private const float CampRadiusMetres = 15f;

    /// <summary>The five "Mosswart Cynic Event Gen" generators (weenie 87772) in 0xC95B, from <c>landblock_instance</c>: their cells 0x15, 0x24, 0x2D, 0x27 and 0x25.</summary>
    private static readonly Vector2[] Camps = [new(67.4005f, 114.066f), new(105.897f, 80.789f), new(139.413f, 116.475f), new(117.254f, 150.587f), new(103.326f, 114.892f)];

    private DatSet Dats => fixture.Dats;

    /// <summary>
    /// The walk from the Sawato landing 0xC95B0001 (14.8, 0.3) to the front of the Mire Hill Portal (weenie 14273 in 0xCA5D; the front 0xCA5D [79.15 63.61], the live goal) with every camp a wall at once: the wake disc round each
    /// generator, and the disc widened by the camp's spawn radius (where any of its Cynics may stand). The route exists either way and keeps out of every wall; its length against the plan with no creatures is in the test log.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(CynicDiscMetres)]
    [InlineData(CynicDiscMetres + CampRadiusMetres)]
    public void The_Mire_Hill_walk_has_a_way_round_every_Cynic_camp(float wallMetres)
    {
        var map = MapOf(0xC8, 0xCB, 0x5A, 0x5E);
        var start = new NavPoint(0xC95B0000, new Vector3(14.8f, 0.3f, 12f));
        var goal = NavGoal.ToPoint(new NavPoint(0xCA5D0000, new Vector3(79.15f, 63.61f, 12.01f)));
        var bare = new PathPlanner(map).Plan(start, goal);
        Assert.Equal(NavStatus.Found, bare.Status);

        var planner = new PathPlanner(map) { Creatures = new NavCreatures() };
        var walls = Camps.Select((g, i) => new NavCreature((uint)i + 1, new NavPoint(0xC95B0000, new Vector3(g, 12f)).Global, wallMetres, Weight: WalkAwareness.AvoidWeight, Wall: wallMetres + WalkAwareness.WallMarginMetres)).ToArray();
        planner.Creatures.Set(walls);
        var round = planner.Plan(start, goal);

        output.WriteLine($"walls {wallMetres:0.0} m: {round.Status} {round.Route?.ArcLength:0.0} m; with no creatures {bare.Route!.ArcLength:0.0} m");
        Assert.Equal(NavStatus.Found, round.Status);
        foreach (var w in walls)
        {
            var nearest = Samples(round.Route!).Min(p => Vector2.Distance(p, w.Centre));
            Assert.True(nearest >= w.Wall - 0.01f, $"the route passes {nearest:0.0} m from camp {w.Guid}, inside its wall of {w.Wall:0.0} m");
        }

        Assert.True(Samples(bare.Route!).Any(p => walls.Any(w => Vector2.Distance(p, w.Centre) < w.Wall)), "the plan with no creatures crosses a camp");
    }

    /// <summary>
    /// The second villa's goal: the guardian 0x79DAF03A's own spot (<c>landblock_instance</c>: 0x9DAF0000, 138.04 24.5413 138.005, weenie 13080) lies on a node the villa's building stamp blocks, an open node 1 m off. As a point goal
    /// with the use range as its stop (the walk to a thing not yet in view) the plan reaches within that range; on master it failed <c>goal-blocked</c>, live at 01:41:59 UTC two landblocks short.
    /// </summary>
    [RequiresDatsFact]
    public void The_villa_guardians_spot_is_reached_within_the_use_range()
    {
        var map = MapOf(0x9C, 0x9E, 0xAE, 0xB0);
        var spot = new NavPoint(0x9DAF0000, new Vector3(138.04f, 24.5413f, 138.005f));
        Assert.True(map.TryGetNode(spot, out var node));
        Assert.True((node.Flags & (NavFlags.Blocked | NavFlags.Building)) == (NavFlags.Blocked | NavFlags.Building), node.ToString());

        var from = new NavPoint(0x9EAF0000, new Vector3(11.2f, 48f, 125f)); // the live walk's last replans were from 0x9EAF
        var planner = new PathPlanner(map);
        Assert.Equal("goal-blocked", planner.Plan(from, NavGoal.ToPoint(spot)).Reason);
        var range = (float)Lifestone.Client.Session.Scenarios.Journey.QuestStepLeg.UseRange;
        var result = planner.Plan(from, NavGoal.ToPoint(spot) with { StopTolerance = range, PassTolerance = range });
        Assert.Equal(NavStatus.Found, result.Status);
        Assert.InRange(Vector2.Distance(result.Route!.End.Global, spot.Global), 0f, range);
    }

    private static IEnumerable<Vector2> Samples(NavRoute route)
    {
        for (var s = 0f; s <= route.ArcLength; s += 0.25f)
        {
            yield return route.PointAt(s).Global;
        }
    }

    private NavMap MapOf(int x0, int x1, int y0, int y1) => MapOf(Dats, x0, x1, y0, y1);

    /// <summary>The tiles of landblocks x0..x1 by y0..y1, each built with its eight neighbours.</summary>
    internal static NavMap MapOf(DatSet dats, int x0, int x1, int y0, int y1)
    {
        var builder = new LandblockCollisionBuilder(dats);
        var blocks = new Dictionary<(int X, int Y), LandblockCollision>();
        for (var x = x0 - 1; x <= x1 + 1; x++)
        {
            for (var y = y0 - 1; y <= y1 + 1; y++)
            {
                blocks[(x, y)] = builder.Build(new LandblockCoord((byte)x, (byte)y));
            }
        }

        var map = new NavMap();
        for (var x = x0; x <= x1; x++)
        {
            for (var y = y0; y <= y1; y++)
            {
                var near = new List<LandblockCollision>();
                for (var dx = -1; dx <= 1; dx++)
                {
                    for (var dy = -1; dy <= 1; dy++)
                    {
                        if (dx != 0 || dy != 0)
                        {
                            near.Add(blocks[(x + dx, y + dy)]);
                        }
                    }
                }

                map.Attach(NavTileBuilder.Build(blocks[(x, y)], NavBuildOptions.Default with { Neighbours = near }));
            }
        }

        return map;
    }
}
