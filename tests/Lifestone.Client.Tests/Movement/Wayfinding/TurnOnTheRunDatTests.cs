using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement;
using Lifestone.Client.Movement.Routes;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session;
using Lifestone.Client.Tests.Session;
using Lifestone.Data.Animation;
using Lifestone.Data.Physics;
using Lifestone.Data.Physics.Geometry;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;
using Lifestone.Data.Tests;
using Lifestone.Data.World;
using Lifestone.Data.World.Cells;
using Lifestone.Data.World.Data;
using Lifestone.Tests.Shared;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Movement.Wayfinding;

/// <summary>
/// Session 128, turning on the run, on the retail dats with the physics confirming (the walk bench's hub legs, <see cref="WalkBenchDatTests"/>: the explore-mode walker at 60 steps a second, the ordinary steering), with the
/// arcs on (<see cref="NavRunnerOptions.TurnOnTheRun"/> and the opt-in <see cref="NavRunnerOptions.CornerArcs"/>). The Town Network's arrival 0x00070143 to its room 0x0126 turns a D134 corner the old rule stood and turned at:
/// on its arc it is run round, forward held the whole way. To its room 0x0176 the turns' arcs at a run meet the walls, and the body still stands and turns there, logged. Exhaustive tier: it reads the dats and skips without them.
/// </summary>
[Trait("Tier", "Exhaustive")]
public sealed class TurnOnTheRunDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private const double Fps = 60.0;

    [RequiresDatsFact]
    public void An_open_corner_is_run_round_on_its_arc_where_the_old_rule_stood_and_turned()
    {
        var (on, onLine, _) = Walk(0x0143, 0x0126, arcs: true);
        var (off, offLine, _) = Walk(0x0143, 0x0126, arcs: false);
        output.WriteLine("on:  " + onLine);
        output.WriteLine("off: " + offLine);

        Assert.True(on.State == NavRunState.Arrived, on.FailureReason);
        Assert.Equal(0, on.Rungs);
        Assert.True(on.ArcCorners >= 1, onLine);
        Assert.Equal(0, on.RunStops); // forward held from the start to the stop
        Assert.True(off.State == NavRunState.Arrived, off.FailureReason);
        Assert.True(off.RunStops >= 1, offLine); // the same leg under the stand and turn of before
        Assert.True(on.RunStopSeconds < off.RunStopSeconds, $"{onLine} | {offLine}");
    }

    /// <summary>
    /// Section 193: an arc begins where a turn begun then lands on the next leg's line (<c>NavRunner.ArcLanding</c>, from the body's own place, heading and speed between its physics moves), so it ends on that line:
    /// session 128's trigger, from the snapped leg and the per-frame speed, ended the Facility Hub's arcs up to 0.76 m inside it and the Tusker Abode's 1.15 m outside, and the turn back onto it was a reversal. Every
    /// arc of the Facility Hub's leg 0x8A020121 to its arrival and of the Network's 0x0143 to 0x0126 ends within the straight run's track release (<see cref="NavRunner.TrackReleaseMetres"/>) of the line, logged.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(0x00, 0x07, 0x0143, 0x0126)]
    [InlineData(0x8A, 0x02, 0x0121, 0x0212)]
    public void An_arc_ends_on_the_next_legs_line(byte x, byte y, ushort fromLow, ushort toLow)
    {
        var (runner, line, log) = Walk(fromLow, toLow, arcs: true, new LandblockCoord(x, y));
        output.WriteLine(line);
        var ends = log.Lines.Where(l => l.Contains("a corner's arc ended", StringComparison.Ordinal)).ToList();
        foreach (var end in ends)
        {
            output.WriteLine(end);
        }

        Assert.True(runner.State == NavRunState.Arrived, runner.FailureReason);
        Assert.NotEmpty(ends);
        Assert.Equal(runner.ArcCorners, ends.Count);
        Assert.All(ends, l => Assert.InRange(float.Parse(Regex.Match(l, @"off_line_m=(-?[\d.]+)").Groups[1].Value, CultureInfo.InvariantCulture), -NavRunner.TrackReleaseMetres, NavRunner.TrackReleaseMetres));
    }

    [RequiresDatsFact]
    public void A_turn_whose_arc_meets_a_wall_still_stands_and_turns()
    {
        var (runner, line, log) = Walk(0x0143, 0x0176, arcs: true);
        output.WriteLine(line);

        Assert.True(runner.State == NavRunState.Arrived, runner.FailureReason);
        Assert.Equal(0, runner.Rungs);
        Assert.True(runner.RunStops >= 1, line);
        Assert.Contains(log.Lines, l => l.Contains("its arc on the run is blocked", StringComparison.Ordinal) || l.Contains("the arc a turn on the run would sweep is blocked", StringComparison.Ordinal));
    }

    /// <summary>
    /// Section 193: a building's door is run through only where the body would have run up to its top speed before the next place it walks anyway (<c>NavRunner.DoorRunSettleMetres</c>). Thelnoth's cellar 0xA9B40111
    /// from Holtburg's lifestone: session 128 ran through the inner door in 0xA9B40115 and reached the cellar's door, which it walks near, still at a run, and climbed two rungs on its jamb. Now that door is walked
    /// near, logged with the doorway it walks again at, and the walk arrives without a rung, as with the option off.
    /// </summary>
    [RequiresDatsFact]
    public void A_door_with_a_walk_close_after_it_is_walked_not_run_through()
    {
        var dats = fixture.Dats;
        var builder = new LandblockCollisionBuilder(dats);
        var world = new PhysicsWorld();
        var map = new NavMap();
        for (var dx = -1; dx <= 1; dx++)
        {
            for (var dy = -1; dy <= 1; dy++)
            {
                var block = builder.Build(LandblockCoord.Holtburg.Offset(dx, dy)!.Value);
                world.Attach(block);
                if (dx == 0 && dy == 0)
                {
                    map.Attach(NavTileBuilder.Build(block));
                }
            }
        }

        const uint cellar = 0xA9B40111;
        var source = new IndoorOutdoorPathSource(new PathPlanner(map), LandblockCellSet.Load(new CellStructureLibrary(dats), LandblockCoord.Holtburg));
        var goal = NavGoal.ToPoint(new NavPoint(cellar & 0xFFFF0000u, source.Rooms.RoomFrame(cellar)!.Value.Origin), cellar);
        var poi = AcePointsOfInterest.All.Single(p => p.DisplayName == "Holtburg");
        var h = new ActionHarness(offline: true);
        var now = 0.0;
        using var audit = new MovementAudit(new RecordingMovementSink(), h.R.Bus, () => now, "door-run");
        var walker = OfflineWalker.Create(dats, world, NullLogSink.Instance, new OfflinePlayerWeenie(230), sink: audit);
        h.Api.Move.Bind(walker.Controller, walker.Controller.Options.RunByDefault);
        world.UseTime(0.0);
        Assert.True(walker.Place(new CellFrame(poi.CellId, new AcFrame(poi.Origin, Quaternion.Identity))));
        using var confirmer = new RouteConfirmer(world, walker.Physics.Setup!);
        var log = new RecordingLogSink(LogSeverity.Info);
        using var runner = new NavRunner(h.Api.Move, new ControllerNavBody(walker.Controller), source, confirmer, audit, new NavRunnerOptions { Name = "door-run", RunThroughDoors = true }, log);
        runner.Start(goal, now);
        while (!runner.IsDone && now < 120)
        {
            now += 1.0 / Fps;
            walker.Controller.Tick(now);
            runner.Step(now);
            h.Tick(1.0 / Fps);
        }

        var doors = log.Lines.Where(l => l.Contains("a building's door", StringComparison.Ordinal)).ToList();
        foreach (var door in doors)
        {
            output.WriteLine(door);
        }

        output.WriteLine($"{runner.State} rungs={runner.Rungs} {runner.SteeringFields()}");
        Assert.True(runner.State == NavRunState.Arrived, runner.FailureReason);
        Assert.Equal(0, runner.Rungs);
        Assert.Contains(doors, l => l.Contains("walks again too soon", StringComparison.Ordinal) && l.Contains("0xA9B40115", StringComparison.Ordinal));
        Assert.DoesNotContain(doors, l => l.Contains("on a straight confirmed line: run through", StringComparison.Ordinal));
    }

    private (NavRunner Runner, string Line, RecordingLogSink Log) Walk(ushort fromLow, ushort toLow, bool arcs, LandblockCoord? at = null)
    {
        var coord = at ?? new LandblockCoord(0x00, 0x07);
        var lb = ((uint)coord.X << 24) | ((uint)coord.Y << 16);
        var dats = fixture.Dats;
        var geometry = new PhysicsGeometryLibrary(dats);
        var structures = new CellStructureLibrary(dats);
        var world = new PhysicsWorld();
        world.Attach(new LandblockCollisionBuilder(dats, geometry, structures).Build(coord));
        var graph = new RoomGraph(LandblockCellSet.Load(structures, coord), RoomGraph.BuildingDoorwayLean);
        var time = new SimulatedTime();
        using var session = GameSession.Offline(_ => { }, time, NullLogSink.Instance);
        var now = 0.0;
        using var audit = new MovementAudit(new NullMovementSink(), session.Events, () => now, "turn-on-the-run");
        var walker = OfflineWalker.Create(dats, world, NullLogSink.Instance, new OfflinePlayerWeenie(OfflinePlayerWeenie.PlaceholderRunSkill), geometry, new DatAnimationSource(dats), sink: audit);
        session.Actions.Move.Bind(walker.Controller, walker.Controller.Options.RunByDefault);
        world.UseTime(0.0);
        var from = lb | fromLow;
        var to = lb | toLow;
        Assert.True(walker.Place(new CellFrame(from, new AcFrame(graph.RoomFrame(from)!.Value.Origin + new Vector3(0f, 0f, 0.05f), Quaternion.Identity))));
        using var check = new RouteConfirmer(world, walker.Physics.Setup!);
        var log = new RecordingLogSink(LogSeverity.Info);
        var runner = new NavRunner(session.Actions.Move, new ControllerNavBody(walker.Controller), new RoomPathSource(graph), check, audit, new NavRunnerOptions { Name = arcs ? "arcs" : "stand", ScarClock = time, TurnOnTheRun = arcs, CornerArcs = arcs }, log);
        runner.Start(NavGoal.ToPoint(new NavPoint(lb, graph.RoomFrame(to)!.Value.Origin), to), now);
        while (!runner.IsDone && now < 120)
        {
            now += 1.0 / Fps;
            time.Advance(1.0 / Fps);
            walker.Controller.Tick(now);
            runner.Step(now);
            session.Tick(now);
        }

        runner.Dispose();
        var line = string.Create(CultureInfo.InvariantCulture, $"0x{from:X8} to 0x{to:X8}: {runner.State} rungs={runner.Rungs} keys={runner.KeyChanges} {runner.SteeringFields()} run_s={runner.RunSeconds:0.0}");
        return (runner, line, log);
    }
}
