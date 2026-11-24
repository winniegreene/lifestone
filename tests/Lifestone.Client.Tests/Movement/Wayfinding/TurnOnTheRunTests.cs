using System.Globalization;
using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Movement.Wayfinding;

/// <summary>
/// Session 128, turning on the run (the owner asked on 2026-11-21 for the stops to turn and the stop-start walking to go; docs/wayfinding.md "Turning on the run"). The scripted body over synthetic rooms
/// (<see cref="IndoorRoomKit"/>), at the fighters' run (9.88 m/s): with <see cref="NavRunnerOptions.HoldRunKey"/> the run key does not flicker through a dungeon doorway's walk zone, the walk zone before the stop does
/// not flicker at a slow frame, a runner without the physics turns no arc indoors (the cells alone cannot see a wall between two rooms of the route), and every count is the run's own, whatever runs the runner made
/// before. The arcs themselves are judged on the dats, with the physics (<see cref="TurnOnTheRunDatTests"/>).
/// </summary>
public sealed class TurnOnTheRunTests(ITestOutputHelper output)
{
    [Fact]
    public void The_run_key_is_held_through_a_dungeons_doorway_walk_zone()
    {
        var (on, onReport) = Corner(IndoorRoomKit.SharpTurn(), IndoorRoomKit.SharpStart, new Vector2(96f, 88f), IndoorRoomKit.SharpStart + 2, new Vector3(82f, 94.5f, 0f), arcs: true);
        output.WriteLine(onReport);

        Assert.True(on.Runner.State == NavRunState.Arrived, on.Runner.FailureReason);
        Assert.Equal(0, on.Runner.RunKeyFlips);
    }

    [Fact]
    public void The_stop_zone_once_entered_is_walked_to_the_stop_at_a_slow_frame()
    {
        // A slow frame (the live log's 141 ms, M6 14) widens the walk zone before the stop by her speed (WalkZoneMetres): the zone shrinks as the walk slows her, and she must not run again inside it.
        foreach (var dt in new[] { 0.141, 1.0 / 30 })
        {
            var rig = new IndoorRig(IndoorRoomKit.LongHall(), 0f, IndoorRoomKit.Hall, new Vector2(96f, 60f), heading: 0f);
            rig.Runner.Start(NavGoal.ToPoint(new NavPoint(IndoorRoomKit.Hall & 0xFFFF0000u, new Vector3(96f, 90f, 0f)), IndoorRoomKit.Hall), rig.Body.Now);
            for (var i = 0; i < 400 && !rig.Runner.IsDone; i++)
            {
                rig.Body.Advance(dt);
                rig.Indoor.Sync();
                rig.Runner.Step(rig.Body.Now);
                rig.H.Tick(dt);
            }

            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"dt {dt:0.000}: {rig.Runner.State} {rig.Runner.SteeringFields()}"));
            Assert.True(rig.Runner.State == NavRunState.Arrived, rig.Runner.FailureReason);
            Assert.Equal(0, rig.Runner.RunKeyFlips);
        }
    }

    [Fact]
    public void Every_count_is_the_runs_own_when_one_runner_walks_two_legs()
    {
        // Run 6, 2026-11-19 21:57:23 UTC: the fight's one runner summed every leg before it into the next leg's run ended line (519.8 m and 63 turns for a leg of 55.3 m and 5).
        var log = new RecordingLogSink();
        var rig = new IndoorRig(IndoorRoomKit.LongHall(), 0f, IndoorRoomKit.Hall, new Vector2(96f, 60f), heading: 0f, log: log);
        rig.Body.TurnRate = S5KinematicBody.RunningTurnDegreesPerSecond;
        var first = rig.Run(IndoorRoomKit.Hall, new Vector3(96f, 90f, 0f), 30);
        var firstMetres = rig.Runner.RouteMetres;
        var firstKeys = rig.Runner.KeyChanges;
        var firstPlans = rig.Runner.Plans;
        var from = rig.Track.Count;
        var second = rig.Run(IndoorRoomKit.Hall, new Vector3(96f, 70f, 0f), 30);
        output.WriteLine(first);
        output.WriteLine(second);

        Assert.True(rig.Runner.State == NavRunState.Arrived, rig.Runner.FailureReason);
        Assert.True(firstMetres > 25f, first);
        var walked = 0f;
        for (var i = from; i < rig.Track.Count; i++)
        {
            walked += Vector2.Distance(rig.Track[i - 1], rig.Track[i]);
        }

        Assert.Equal(walked, rig.Runner.RouteMetres, 0.5f); // the second leg's metres alone, not the two legs'
        Assert.True(rig.Runner.RouteMetres < firstMetres, second);
        Assert.Equal(1, rig.Runner.Plans);
        Assert.Equal(1, firstPlans);
        Assert.True(rig.Runner.KeyChanges < firstKeys + rig.Runner.KeyChanges && rig.Runner.KeyChanges > 0, second);
        var ended = log.Lines.Where(l => l.Contains("run ended", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, ended.Count);
        Assert.Contains(string.Create(CultureInfo.InvariantCulture, $"route_m={rig.Runner.RouteMetres:0.0}"), ended[1], StringComparison.Ordinal);
        Assert.Contains("plans=1 ", ended[1], StringComparison.Ordinal);
    }

    [Fact]
    public void Without_the_physics_a_corner_is_stood_and_turned_as_before()
    {
        var log = new RecordingLogSink();
        var (rig, report) = Corner(IndoorRoomKit.SharpTurn(), IndoorRoomKit.SharpStart, new Vector2(96f, 88f), IndoorRoomKit.SharpStart + 2, new Vector3(82f, 94.5f, 0f), arcs: true, log);
        output.WriteLine(report);

        Assert.True(rig.Runner.State == NavRunState.Arrived, rig.Runner.FailureReason);
        Assert.Equal(0, rig.Runner.Rungs);
        Assert.Equal(0, rig.FramesOutside);
        Assert.Equal(0, rig.Runner.ArcCorners + rig.Runner.ArcTurns);
        Assert.Contains(log.Lines, l => l.Contains("no-physics", StringComparison.Ordinal));
    }

    private static (IndoorRig Rig, string Report) Corner(Data.World.Cells.LandblockCellSet cells, uint start, Vector2 at, uint goalCell, Vector3 goal, bool arcs, RecordingLogSink? log = null, float turnRate = S5KinematicBody.RunningTurnDegreesPerSecond)
    {
        var rig = new IndoorRig(cells, 0f, start, at, heading: 0f, options: new NavRunnerOptions { Name = arcs ? "arcs" : "stand", TurnOnTheRun = arcs, CornerArcs = arcs, HoldRunKey = arcs }, log: log);
        rig.Body.TurnRate = turnRate;
        var report = rig.Run(goalCell, goal, 30);
        return (rig, report + " " + rig.Runner.SteeringFields());
    }
}
