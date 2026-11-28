using System.Text.Json.Nodes;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios.Journey;
using static Lifestone.Client.Tests.Movement.Wayfinding.S2TileKit;

namespace Lifestone.Client.Tests.Movement.Wayfinding;

/// <summary>
/// <c>--autopilot-land-graph</c> (docs/wayfinding.md, "The land graph"): the loader's refusals by name, a leg's planner walking round water by a small recorded graph, and a proof walked by the graph refused by a run without it.
/// Never sets <see cref="LandGraph.Supply"/>: the planners here take the graph by <see cref="JourneyLegPlanner.Land"/>, so no other test's planner sees it.
/// </summary>
public sealed class LandGraphTests : IDisposable
{
    private const string Path = "cache/world-walk/x/world-routes.bin";

    private readonly MemoryStream _file = new();

    public void Dispose() => _file.Dispose();

    private MemoryStream Rewound()
    {
        _file.Position = 0;
        return _file;
    }

    /// <summary>
    /// Four landblocks in a square: the start's A (0x1010) and the goal's B (0x1110) east of it, both attached, with water (a blocked strip, as deep water is) along A's east edge, so the attached tiles hold no way across;
    /// C (0x1011) north of A and D (0x1111) north of B, not attached, join them round it. Components 0 A, 1 C, 2 B, 3 D, one a landblock.
    /// </summary>
    private (NavMap Map, WorldRoutes Land, uint A, uint B, uint C) RoundTheWater(int tileVersion = NavMap.TileVersion)
    {
        var (a, b, c, d) = (Block(0x10, 0x10), Block(0x11, 0x10), Block(0x10, 0x11), Block(0x11, 0x11));
        var map = Map(Flat(a).Box(186, 0, 191, 191), Flat(b));
        var (ra, rb) = (map.RegionsOf(a), map.RegionsOf(b));
        byte[] cells = [.. ra.Select(r => (byte)r.Cell), 0, .. rb.Select(r => (byte)r.Cell), 0];
        WorldRoutes.Write(
            _file,
            tileVersion,
            new ushort[] { 0x1010, 0x1011, 0x1110, 0x1111 },
            new[] { 0, ra.Count, ra.Count + 1, ra.Count + 1 + rb.Count, cells.Length },
            new[] { 0, 1, 2, 3, 4 },
            new ushort[cells.Length],
            cells,
            new ushort[] { 0x1010, 0x1011, 0x1110, 0x1111 },
            new[] { 30000, 36864, 36864, 36864 },
            new[] { 3168f, 3168f, 3360f, 3360f },
            new[] { 3168f, 3360f, 3168f, 3360f },
            new[] { 0, 1, 3, 4, 6 },
            new[] { 1, 0, 3, 3, 1, 2 });
        return (map, WorldRoutes.Load(Rewound(), tileVersion), a, b, c);
    }

    [Fact]
    public void A_missing_file_is_refused_by_name()
    {
        var e = Assert.Throws<InvalidDataException>(() => LandGraph.Load(Path, null));
        Assert.StartsWith($"--autopilot-land-graph: no file '{Path}': build it with the world walk's graph verb", e.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_file_of_another_tile_version_or_from_before_versions_is_refused_by_name()
    {
        RoundTheWater(NavMap.TileVersion + 1);
        var e = Assert.Throws<InvalidDataException>(() => LandGraph.Load(Path, Rewound()));
        Assert.Equal($"--autopilot-land-graph: '{Path}': stale world routes: built from tiles of version {NavMap.TileVersion + 1}, and this build's tiles are version {NavMap.TileVersion} (NavMap.TileVersion); rebuild it with the world walk's graph verb", e.Message);

        _file.SetLength(0);
        _file.Write(BitConverter.GetBytes(0x3152574C));
        _file.Write(new byte[32]);
        Assert.Contains("stale world routes: built before the tile version was recorded", Assert.Throws<InvalidDataException>(() => LandGraph.Load(Path, Rewound())).Message, StringComparison.Ordinal);

        _file.SetLength(0);
        _file.Write(BitConverter.GetBytes(WorldRoutes.Magic));
        Assert.Contains($"--autopilot-land-graph: '{Path}': ", Assert.Throws<InvalidDataException>(() => LandGraph.Load(Path, Rewound())).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_file_of_this_tile_version_loads_and_says_its_version()
    {
        RoundTheWater();
        var land = LandGraph.Load(Path, Rewound());
        Assert.Equal(NavMap.TileVersion, land.TileVersion);
        Assert.Equal(4, land.Components);
    }

    /// <summary>The leg's planner with the graph walks to A's north edge for C, the land's way round the water; without it the attached tiles hold no way and the plan is no-path.</summary>
    [Fact]
    public void A_leg_walks_round_water_by_the_land_graph_and_finds_no_way_without_it()
    {
        var (map, land, a, b, c) = RoundTheWater();
        var (from, to) = (P(100.5f, 100.5f, a), NavGoal.ToPoint(NavPoint.At(b, 90.5f, 90.5f)));

        var with = Assert.IsType<OutdoorPathSource>(new JourneyLegPlanner(null) { Land = land }.SourceFor(a | 0x0001u, b | 0x0001u, map)).Planner;
        var result = with.Plan(from, to);
        Assert.Equal(NavStatus.Horizon, result.Status);
        Assert.Equal(c, result.Corridor![0]);
        Assert.Equal(a, result.Route!.End.LandblockId);
        Assert.True(result.Route.End.Local.Y > 185f, $"ended at {result.Route.End.Local}");
        Assert.Equal(1, with.WorldRoutePlans);

        var without = Assert.IsType<OutdoorPathSource>(new JourneyLegPlanner(null) { Land = null }.SourceFor(a | 0x0001u, b | 0x0001u, map)).Planner;
        Assert.Null(without.WorldRoutes);
        Assert.Equal(NavStatus.NoPath, without.Plan(from, to).Status);
    }

    /// <summary>A place whose walks were proved by the land graph stands only in a run with a graph of the same tile version; one proved without it stands in either.</summary>
    [Fact]
    public void A_proof_walked_by_the_land_graph_is_refused_by_a_run_without_it()
    {
        const string travel = """{"places":{},"edges":[]}""";
        var proved = GeneratedGrounds.PlaceProofJson("x", travel, [], true, new Dictionary<string, string> { ["level"] = "80", [GeneratedGrounds.LandGraphKey] = "1" }, []);
        Assert.Equal("its walks were proved by the land graph of tile version 1, and this run has none: pass --autopilot-land-graph", GeneratedGrounds.CheckPlace(travel, proved, null));
        Assert.Null(GeneratedGrounds.CheckPlace(travel, proved, 1));
        Assert.Equal("its walks were proved by the land graph of tile version 1, and this run's is version 2: prove it again", GeneratedGrounds.CheckPlace(travel, proved, 2));
        Assert.Equal("1", JsonNode.Parse(proved)!["cache_key"]![GeneratedGrounds.LandGraphKey]!.GetValue<string>());

        var plain = GeneratedGrounds.PlaceProofJson("x", travel, [], true, new Dictionary<string, string> { ["level"] = "80" }, []);
        Assert.Null(GeneratedGrounds.CheckPlace(travel, plain, null));
        Assert.Null(GeneratedGrounds.CheckPlace(travel, plain, 1));
    }
}
