using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement;
using Lifestone.Client.Movement.Routes;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session;
using Lifestone.Data.Animation;
using Lifestone.Data.Dat;
using Lifestone.Data.Physics.Geometry;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;
using Lifestone.Data.Tests;
using Lifestone.Data.World;
using Lifestone.Tests.Shared;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Movement.Wayfinding;

/// <summary>
/// M6 sprint (<c>m6-holding-walk</c>; live, sprint run 10, cache/m6/sprint/run10/step3-levelup.log, 2026-11-21 UTC): the rung change's run from the Facility Hub's Barracks drop 0xF07E0040 to the front of the Tusker
/// Holding's entry 0xEA7B0001 (18.21, 15.44, 54.58), 1,505 m on foot. Attempts 2, 4 and 6 (09:05:16, 09:18:01 and 09:28:03) failed their first plans <c>no-path</c> in 0.2 to 0.4 s with the goal's landblock 0xEA7B attached
/// beside the ring round the drop (<c>attached=10</c>) and the tiles between missing; the last stopped the run. Attempts 1, 3 and 5, with nothing of 0xEA7B attached, planned a horizon and walked. The goal's tile was the
/// collision streamer's corridor, left by the walk the losing race stopped (its plan at 09:01:49.609 had found the whole 756 m way, so 0xEA7B was attached then) and kept behind (<see cref="HeadlessStreamer.KeepBehind"/>)
/// across the recall and the three hops. On the retail dats, through the headless streamer as the live journey host feeds it: the corridor now ends at a teleport; the planner turns the live map's
/// <c>no-path</c> into a horizon (docs/session.md section 151.3); and from every point a Holding walk began in run 10, with the goal's tile attached alone or not, the walk arrives at the front.
/// </summary>
/// <remarks>
/// The points are the run's own lines: each start is a <c>rung-change: walk check before: ... the player stands at cell ... (x, y)</c> line (the height is the terrain's under it, <see cref="HeadlessBody.TerrainZ"/>, as the
/// leg planner gives a point with none); the drop's height is the Destination row of the Hub's Barracks portal (weenie 42176, <c>weenie_properties_position</c> type 2: 0xF07E0040 (171.613, 188.834, 10.9496)); the goal is
/// the leg's own (<c>goal="0xEA7B0000 [18.21 15.44 54.58]"</c>, <c>tusker-holding.json</c>'s entry front_point 18.205, 15.4439, 54.58). The runner's options are the Godot journey host's
/// (<c>GodotJourneyRunnerHost.NewRunner</c>: the predictive steering on, outdoors too, a 2 ms confirm budget), the corridor is fed every <c>GodotJourneyRunnerHost.CorridorSeconds</c> (0.5 s), the path source is the leg
/// planner's for this leg (<c>JourneyLegPlanner.SourceFor</c>: "indoor-outdoor over the goal's landblock: an outdoor goal (its landblock id) from outdoors, planned outdoors", as each attempt's line says), and the body is
/// the offline walker at the placeholder Run 100 (her live <c>Run 100: rate 1.917</c>, 09:01:52.918). No creature is placed: the live walks met Reapers, which this replay leaves out.
/// </remarks>
[Trait("Tier", "Exhaustive")]
public sealed class HoldingApproachDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private const double Fps = 60.0;

    /// <summary><c>GodotJourneyRunnerHost.CorridorSeconds</c>: how often the live leg feeds the streamer its corridor.</summary>
    private const double CorridorSeconds = 0.5;

    /// <summary><c>WalkRunnerOptions.ConfirmBudgetMilliseconds</c>, the live hosts' figure.</summary>
    private const double ConfirmBudgetMilliseconds = WalkRunnerOptions.ConfirmBudgetMilliseconds;

    private const uint GoalBlock = 0xEA7B0000;

    /// <summary>The Hub's Barracks drop (weenie 42176's Destination row; the run's <c>player in cell 0xF07E0040 at (171.61, 188.83, 10.95)</c>, 09:05:16.707).</summary>
    private static readonly CellFrame Drop = new(0xF07E0040, new AcFrame(new Vector3(171.613f, 188.834f, 10.9496f), Quaternion.Identity));

    /// <summary>The recall's arrival, 09:02:26.007 (<c>the player is teleported cell=0xA9B40019 at="&lt;81.3304, 11.7974, 94.005&gt;"</c>).</summary>
    private const uint RecallCell = 0xA9B40019;

    /// <summary>The hops after it: the Town Network 0x00070143 (09:03:38.387) and the Facility Hub 0x8A020212 (09:03:55.237), each <c>the server teleported the player cell=...</c>.</summary>
    private static readonly uint[] HopCells = [0x00070143, 0x8A020212];

    /// <summary>The goal the leg planned to (each attempt's <c>run started ... goal="0xEA7B0000 [18.21 15.44 54.58]"</c>): a point goal at the profile's entry front, its default tolerances.</summary>
    private static NavGoal Goal => NavGoal.ToPoint(new NavPoint(GoalBlock, new Vector3(18.205f, 15.4439f, 54.58f)));

    /// <summary>Every distinct point a walk to the Holding's front began at in run 10: the attempt (1, 3, 5 began at the drop, as 2, 4, 6 did) and the fight-back it followed, with the line's time.</summary>
    private static readonly (string Name, string Time, uint Cell, float X, float Y)[] Starts =
    [
        ("drop", "08:55:10.547", 0xF07E0040, 171.613f, 188.834f),
        ("a1-fight1", "08:55:34.117", 0xF07E0030, 124.4f, 188.5f),
        ("a1-fight2", "08:56:31.116", 0xF07E0020, 74.9f, 168.3f),
        ("a1-fight3", "08:56:55.451", 0xEF7F0039, 177.3f, 6.3f),
        ("a1-fight4", "08:58:21.066", 0xEF7F0019, 76.9f, 0.8f),
        ("a1-fight5", "08:59:26.180", 0xEE7E0030, 135.5f, 182.8f),
        ("a1-fight6", "09:01:18.995", 0xED7E0034, 166.6f, 75.1f),
        ("a3-fight1", "09:10:57.046", 0xF07E0030, 128.2f, 181.7f),
        ("a3-fight2", "09:12:33.375", 0xF07E0015, 65.2f, 102.7f),
        ("a5-fight1", "09:21:58.221", 0xF07E0027, 117.1f, 148.0f),
        ("a5-fight2", "09:23:08.601", 0xEF7E0033, 163.1f, 63.5f),
    ];

    private DatSet Dats => fixture.Dats;

    public static TheoryData<string, bool> Walks()
    {
        var data = new TheoryData<string, bool>();
        foreach (var s in Starts)
        {
            data.Add(s.Name, false);
            data.Add(s.Name, true);
        }

        return data;
    }

    /// <summary>
    /// The cause, replayed by the streamer's own rules: the walk from attempt 1's last start runs until the goal's tile attaches (it is the corridor's then), the losing race stops it, the recall and the hops
    /// teleport her, and the town walk between names no corridor. Master kept that corridor through every teleport and then kept its last landblock, 0xEA7B, behind, so the drop's map was the ring and the goal's tile
    /// (the live <c>attached=10</c>). A teleport now ends the corridor: the drop's map is its own ring, the goal's tile off it, as at attempt 1, whose first plan was a horizon (08:55:10.611).
    /// </summary>
    [RequiresDatsFact]
    public void The_corridor_a_stopped_walk_left_on_the_island_ends_at_the_recall_so_the_drop_sees_only_its_own_ring()
    {
        var world = new PhysicsWorld();
        var map = new NavMap();
        var log = new RecordingLogSink(LogSeverity.Info);
        using var streamer = new HeadlessStreamer(Dats, null, world, map, log);
        var start = Starts.Single(s => s.Name == "a1-fight6");
        var walk = Walk(streamer, world, map, start.Name, StartFrame(start), stopWhen: () => map.TryGetTile(GoalBlock, out _));
        Assert.True(map.TryGetTile(GoalBlock, out _), $"the goal's tile attached on the walk ({walk.State}, {walk.Reason})");
        Assert.Contains(LandblockCoord.FromId(GoalBlock), streamer.Collision.Corridor); // the stopped walk's corridor names the goal's tile
        output.WriteLine($"the walk stopped after {walk.Seconds:F1} s with the goal's tile attached; its corridor: {string.Join(' ', streamer.Collision.Corridor.Select(c => Hex(c.LandBlockId)))}");

        streamer.EnsureNow(RecallCell); // the recall
        var corridorAtRecall = streamer.Collision.Corridor.Select(c => Hex(c.LandBlockId)).ToArray();
        var goalAtRecall = map.TryGetTile(GoalBlock, out _);
        streamer.Collision.SetCorridor([], HeadlessStreamer.KeepBehind); // the town walk to the Network's portal (09:03:24.963, 77 m): a route inside the ring, so FollowRoute names nothing ahead
        foreach (var hop in HopCells)
        {
            streamer.EnsureNow(hop);
        }

        streamer.EnsureNow(Drop.CellId);
        var attached = map.AttachedLandblocks.OrderBy(id => id).ToArray();
        output.WriteLine($"at the recall: corridor [{string.Join(' ', corridorAtRecall)}], the goal's tile attached={goalAtRecall}");
        output.WriteLine($"at the drop: {attached.Length} attached: " + string.Join(' ', attached.Select(Hex)));
        foreach (var line in log.Lines.Where(l => l.Contains("focus jumped", StringComparison.Ordinal)))
        {
            output.WriteLine("  " + line);
        }

        Assert.Empty(corridorAtRecall); // master: the stopped walk's corridor, the goal's tile in it
        Assert.False(goalAtRecall, "the goal's tile is released at the recall");
        Assert.DoesNotContain(GoalBlock, attached); // master: attached, the live attached=10
        Assert.Equal(9, attached.Length); // the ring round 0xF07E
        var plan = new PathPlanner(map).Plan(NavMap.FromCellFrame(Drop), Goal);
        Assert.Equal(NavStatus.Horizon, plan.Status);
        Assert.Null(plan.HorizonNote); // the goal off the map: the old rule's horizon, as attempt 1's
        Assert.Contains(log.Lines, l => l.Contains("check before: the focus jumped", StringComparison.Ordinal) && l.Contains(Hex(GoalBlock), StringComparison.Ordinal));
    }

    /// <summary>
    /// The planner on the live map (docs/session.md section 151.3, here on the retail dats): the drop's ring with the goal's tile kept alone (09:05:16.597, <c>attached=10</c>), then with the line's next two, the sea
    /// landblocks 0xEE7D and 0xED7D, come (plan 2, 09:05:16.707). Run 10's build failed both <c>no-path</c>; each is now the horizon toward the goal, naming the tiles the live lines named as missing.
    /// </summary>
    [RequiresDatsFact]
    public void From_the_drop_with_the_goals_tile_attached_alone_both_live_plans_are_horizons_naming_the_live_gap()
    {
        var world = new PhysicsWorld();
        var map = new NavMap();
        using var streamer = new HeadlessStreamer(Dats, null, world, map, NullLogSink.Instance);
        streamer.EnsureNow(Drop.CellId);
        KeepAlone(streamer, GoalBlock);
        var from = NavMap.FromCellFrame(Drop);
        Assert.Equal(10, map.AttachedLandblocks.Count);
        Assert.Equal(new uint[] { 0xEE7D0000, 0xED7D0000, 0xED7C0000, 0xEC7C0000, 0xEB7C0000, 0xEB7B0000 }, NavRunner.MissingTiles(map, from.Global, Goal.Point.Global)); // the live list, 09:05:16.597

        var first = new PathPlanner(map).Plan(from, Goal);
        output.WriteLine($"plan 1: {first.Status} {first.Reason} {first.Route?.ArcLength:F0} m; {first.HorizonNote}");
        Assert.Equal(NavStatus.Horizon, first.Status); // run 10: NoPath "no-path"
        Assert.Contains("0xEE7D 0xED7D 0xED7C 0xEC7C 0xEB7C 0xEB7B between are missing", first.HorizonNote, StringComparison.Ordinal);

        streamer.Collision.SetCorridor([0xEE7D0000, 0xED7D0000], HeadlessStreamer.KeepBehind); // the line's next two, as the leg's first FollowRoute names them (AheadBlocks of the straight line)
        Settle(streamer);
        Assert.Equal(12, map.AttachedLandblocks.Count);
        var second = new PathPlanner(map).Plan(from, Goal);
        output.WriteLine($"plan 2: {second.Status} {second.Reason} {second.Route?.ArcLength:F0} m; {second.HorizonNote}");
        Assert.Equal(NavStatus.Horizon, second.Status); // run 10: NoPath "no-path", "the tiles 0xED7C 0xEC7C 0xEB7C 0xEB7B lie beyond the ring ...: no wait", the run's stop
        Assert.Contains("0xED7C 0xEC7C 0xEB7C 0xEB7B between are missing", second.HorizonNote, StringComparison.Ordinal);
    }

    /// <summary>
    /// From every point a Holding walk began at in run 10, through the streamer as the live host feeds it, with the goal's tile attached alone at the start (<paramref name="goalTileKept"/>: the live attempts 2, 4 and 6
    /// at the drop; by another host's attach elsewhere) or not: the walk arrives at the front with no recovery rung and no tile failure. The plans' horizons carry it over the tiles not yet attached.
    /// </summary>
    [RequiresDatsTheory]
    [MemberData(nameof(Walks))]
    public void Every_run_10_start_walks_to_the_Holdings_front(string name, bool goalTileKept)
    {
        var start = Starts.Single(s => s.Name == name);
        var world = new PhysicsWorld();
        var map = new NavMap();
        var log = new RecordingLogSink(LogSeverity.Info);
        using var streamer = new HeadlessStreamer(Dats, null, world, map, NullLogSink.Instance);
        var at = StartFrame(start);
        streamer.EnsureNow(at.CellId);
        if (goalTileKept)
        {
            KeepAlone(streamer, GoalBlock);
            Assert.True(map.TryGetTile(GoalBlock, out _));
        }

        var walk = Walk(streamer, world, map, name, at, log: log);
        var left = Vector2.Distance(NavMap.FromCellFrame(walk.At).Global, Goal.Point.Global);
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{name} (the line at {start.Time}) kept={goalTileKept}: {walk.State} planned={walk.RouteMetres:F0} m replans={walk.Replans} rungs={walk.Rungs} tile_waits={walk.TileWaits} left={left:F2} m sim_s={walk.Seconds:F0}; {walk.Reason}"));
        foreach (var line in log.Lines.Where(l => l.Contains("the plan's map", StringComparison.Ordinal)).Take(3))
        {
            output.WriteLine("  " + line);
        }

        Assert.Equal(0, streamer.TileFailures);
        Assert.True(walk.State == NavRunState.Arrived, $"{walk.State}: {walk.Reason}");
        Assert.Equal(0, walk.Rungs);
        Assert.InRange(left, 0f, NavGoal.DefaultStopTolerance + 0.25f);
    }

    /// <summary>The start's frame: the logged cell and point, at the terrain's height (the drop at its Destination row's).</summary>
    private CellFrame StartFrame((string Name, string Time, uint Cell, float X, float Y) s) =>
        s.Cell == Drop.CellId && s.X == Drop.Origin.X ? Drop : new CellFrame(s.Cell, new AcFrame(new Vector3(s.X, s.Y, HeadlessBody.TerrainZ(Dats, s.Cell, s.X, s.Y)), Quaternion.Identity));

    /// <summary>The goal's tile attached alone beside the focus by the streamer's own keep (a corridor naming it, then a corridor naming nothing, with no teleport between): the live map's shape.</summary>
    private static void KeepAlone(HeadlessStreamer streamer, uint landblock)
    {
        streamer.Collision.SetCorridor([landblock], HeadlessStreamer.KeepBehind);
        Settle(streamer);
        streamer.Collision.SetCorridor([], HeadlessStreamer.KeepBehind);
        Settle(streamer);
    }

    private static void Settle(HeadlessStreamer streamer)
    {
        var wall = Stopwatch.StartNew();
        streamer.Pump();
        while (streamer.Busy && wall.Elapsed.TotalSeconds < 120)
        {
            Thread.Sleep(1);
            streamer.Pump();
        }

        Assert.False(streamer.Busy, "the streamer settled");
    }

    private static string Hex(uint landblock) => "0x" + (landblock >> 16).ToString("X4", CultureInfo.InvariantCulture);

    private (NavRunState State, CellFrame At, int Rungs, int Replans, int TileWaits, float RouteMetres, double Seconds, string? Reason) Walk(HeadlessStreamer streamer, PhysicsWorld world, NavMap map, string name, CellFrame start, Func<bool>? stopWhen = null, ILogSink? log = null)
    {
        streamer.EnsureNow(start.CellId);
        var h = new ActionHarness(offline: true);
        var now = 0.0;
        using var audit = new MovementAudit(new RecordingMovementSink(), h.R.Bus, () => now, "holding-" + name);
        var walker = OfflineWalker.Create(Dats, world, NullLogSink.Instance, sink: audit);
        h.Api.Move.Bind(walker.Controller, walker.Controller.Options.RunByDefault);
        world.UseTime(0.0);
        Assert.True(walker.Place(start), $"placed at 0x{start.CellId:X8} {start.Origin}");
        using var confirmer = new RouteConfirmer(world, walker.Physics.Setup!);
        var source = new JourneyLegPlanner(Dats).SourceFor(start.CellId, JourneyLegPlanner.GoalCellOf(Goal), map);
        using var runner = new NavRunner(h.Api.Move, new ControllerNavBody(walker.Controller), source, confirmer, audit, new NavRunnerOptions { Name = "holding-" + name, ConfirmBudgetMilliseconds = ConfirmBudgetMilliseconds, PredictiveSteering = true, PredictiveOutdoors = true }, log ?? NullLogSink.Instance);
        runner.Start(Goal, now);
        var line = Vector2.Distance(NavMap.FromCellFrame(start).Global, Goal.Point.Global);
        var limit = 200.0 + (line / 2.5);
        var nextFollow = 0.0;
        while (!runner.IsDone && now < limit && !(stopWhen?.Invoke() ?? false))
        {
            now += 1.0 / Fps;
            if (now >= nextFollow)
            {
                nextFollow = now + CorridorSeconds;
                streamer.FollowRoute(runner, walker.Position);
            }

            streamer.Pump();
            walker.Controller.Tick(now);
            runner.Step(now);
            h.Tick(1.0 / Fps);
            if (streamer.Busy)
            {
                Thread.Sleep(1);
            }
        }

        return (runner.State, walker.Position, runner.Rungs, runner.Replans, runner.TileWaits, runner.RouteMetres, now, runner.FailureReason);
    }
}
