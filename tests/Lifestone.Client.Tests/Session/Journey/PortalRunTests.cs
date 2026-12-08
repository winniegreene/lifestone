using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Animation;
using Lifestone.Data.World;
using Xunit;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The portal run's one read (<see cref="PortalRun"/>; docs/session.md section 196.6): the metres left on the walk's own route against the limit, the goal kinds, the hold for the plan, and the three modes of
/// <c>--walk-portal-run</c>. The goal stands in landblock 0xF981 at quarter-metre coordinates, so the global metres are exact in single precision and the 50 m row reads exactly 50.
/// </summary>
public sealed class PortalRunTests
{
    private const uint Block = 0xF9810000;
    private const uint Cell = 0xF9810040;
    private static readonly Vector3 GoalLocal = new(176.25f, 183f, 12.5f);
    private static readonly PortalGoal Goal = new("entry:tusker-burrow", "Tusker Burrow entry", AutopilotPlain.PortalWords("Tusker Burrow"), Cell, GoalLocal);
    private static readonly Vector2 GoalAt = Goal.Global;
    private static readonly object Walk = new();

    [Theory]
    [InlineData(49.9f, "Runs", "49.9 m left on the walk's route, under the 50 m")]
    [InlineData(50f, "Stands", "50.0 m left on the walk's route, not under the 50 m")]
    [InlineData(50.5f, "Stands", "50.5 m left on the walk's route, not under the 50 m")]
    [InlineData(12f, "Runs", "12.0 m left on the walk's route, under the 50 m")]
    public void The_metres_left_on_the_walks_route_are_read_against_the_limit(float left, string call, string why)
    {
        var (run, board) = Walking();
        var her = GoalAt - new Vector2(left, 0);
        Publish(board, her, GoalAt);

        var read = run.Read(board, her, 1);

        Assert.Equal(Enum.Parse<PortalRunCall>(call), read.Call);
        Assert.Equal(left, read.Metres!.Value, 0.01);
        Assert.Contains(why, read.Why, StringComparison.Ordinal);
        Assert.Same(Goal, read.Goal);
    }

    [Fact]
    public void The_route_is_read_and_not_the_straight_line()
    {
        // 30 m off by straight line; the walk's route goes 15 m south, 30 m east and 15 m north: 60 m.
        var (run, board) = Walking();
        var her = GoalAt - new Vector2(30, 0);
        Publish(board, her, her - new Vector2(0, 15), GoalAt - new Vector2(0, 15), GoalAt);

        var read = run.Read(board, her, 1);

        Assert.Equal(PortalRunCall.Stands, read.Call);
        Assert.Equal(60, read.Metres!.Value, 0.01);
    }

    [Fact]
    public void Her_distance_off_the_route_is_counted()
    {
        // 48 m along the route, 3 m beside it: 51 m left.
        var (run, board) = Walking();
        Publish(board, GoalAt - new Vector2(60, 0), GoalAt);

        var read = run.Read(board, GoalAt - new Vector2(48, 3), 1);

        Assert.Equal(PortalRunCall.Stands, read.Call);
        Assert.Equal(51, read.Metres!.Value, 0.01);
    }

    [Fact]
    public void A_walk_that_ends_at_no_portal_stands()
    {
        var run = new PortalRun();
        var board = new WalkAwareness();
        run.Begin(null, board, 0);
        Publish(board, GoalAt - new Vector2(10, 0), GoalAt);

        var read = run.Read(board, GoalAt - new Vector2(10, 0), 1);

        Assert.Equal(PortalRunCall.Stands, read.Call);
        Assert.Null(read.Goal);
        Assert.Equal("the walk ends at no portal she uses next", read.Why);
    }

    [Theory]
    [InlineData(17f, true, 0.0, "Waits", "17.0 m off by straight line, under the 50 m, and the walk is not planned yet (0.0 s of at most 2 s)")]
    [InlineData(17f, true, 2.0, "Waits", "the walk is not planned yet (2.0 s of at most 2 s)")]
    [InlineData(17f, true, 2.1, "Stands", "no route of the walk is known (17.0 m off by straight line): it was not planned within 2 s")]
    [InlineData(17f, false, 0.0, "Stands", "no route of the walk is known (17.0 m off by straight line)")]
    [InlineData(60f, true, 0.0, "Stands", "60.0 m off by straight line, not under the 50 m (no route is shorter)")]
    public void Before_the_walks_plan_a_stop_is_held_at_most_the_wait_and_only_within_the_limit_by_straight_line(float straight, bool walks, double after, string call, string why)
    {
        var run = new PortalRun();
        var board = new WalkAwareness();
        run.Begin(Goal, board, 100, walks);

        var read = run.Read(board, GoalAt - new Vector2(straight, 0), 100 + after);

        Assert.Equal(Enum.Parse<PortalRunCall>(call), read.Call);
        Assert.Contains(why, read.Why, StringComparison.Ordinal);
    }

    [Fact]
    public void A_route_that_ends_elsewhere_is_not_the_walks()
    {
        // A step for a line plans to its own point (6 m short of the goal): the read keeps to the straight line and the hold.
        var (run, board) = Walking();
        var her = GoalAt - new Vector2(17, 0);
        Publish(board, her, GoalAt - new Vector2(6, 0));

        var read = run.Read(board, her, 1);

        Assert.Equal(PortalRunCall.Waits, read.Call);
    }

    [Fact]
    public void A_route_published_before_the_walk_began_is_not_the_walks()
    {
        var run = new PortalRun();
        var board = new WalkAwareness();
        var her = GoalAt - new Vector2(17, 0);
        Publish(board, her, GoalAt);
        run.Begin(Goal, board, 0);

        Assert.Equal(PortalRunCall.Waits, run.Read(board, her, 1).Call);
    }

    [Fact]
    public void The_route_is_kept_through_the_walks_end_for_the_same_portal_and_dropped_for_another()
    {
        var (run, board) = Walking();
        var her = GoalAt - new Vector2(20, 0);
        Publish(board, her, GoalAt);
        Assert.Equal(PortalRunCall.Runs, run.Read(board, her, 1).Call);

        board.PublishRoute(Walk, null); // the runner's end clears the board
        run.End();
        Assert.Equal(PortalRunCall.Stands, run.Read(board, her, 2).Call);

        run.Begin(Goal with { At = GoalLocal + new Vector3(0, 3, 0) }, board, 3, walks: false); // the stand at the same portal's door, 3 m past its front
        Assert.Equal(PortalRunCall.Runs, run.Read(board, her, 4).Call);

        run.Begin(Goal with { Key = "hop:another" }, board, 5, walks: false);
        Assert.Equal(PortalRunCall.Stands, run.Read(board, her, 6).Call);
    }

    [Fact]
    public void The_option_is_on_by_default_and_reads_its_three_words()
    {
        Assert.Equal(WalkPortalRunMode.On, SessionOptions.Parse([]).WalkPortalRun);
        Assert.Equal(WalkPortalRunMode.On, new WalkAwareness().WalkPortalRun);
        Assert.Equal(WalkPortalRunMode.Report, SessionOptions.Parse(["--walk-portal-run=report"]).WalkPortalRun);
        Assert.Equal(WalkPortalRunMode.On, SessionOptions.Parse(["--walk-portal-run=on"]).WalkPortalRun);
        Assert.Equal(WalkPortalRunMode.Off, SessionOptions.Parse(["--walk-portal-run=off"]).WalkPortalRun);
        var bad = SessionOptions.Parse(["--walk-portal-run=maybe"]);
        Assert.Single(bad.Errors);
        Assert.Equal(WalkPortalRunMode.On, bad.WalkPortalRun);
    }

    [Theory]
    [InlineData(WalkPortalRunMode.Off, 20f, false, null)]
    [InlineData(WalkPortalRunMode.Report, 20f, false, "walk-portal-run-shadow: would run on into Tusker Burrow entry: 20.0 m left on the walk's route, under the 50 m, instead of: stopping to fight: a tusker; nothing is decided by it (--walk-portal-run=report)")]
    [InlineData(WalkPortalRunMode.On, 20f, true, "walk-portal-run: she runs on into Tusker Burrow entry: 20.0 m left on the walk's route, under the 50 m, instead of: stopping to fight: a tusker (the owner's ruling of 2026-12-07; the safety lines stand)")]
    [InlineData(WalkPortalRunMode.Report, 70f, false, null)]
    [InlineData(WalkPortalRunMode.On, 70f, false, null)]
    public void A_stop_to_fight_asks_the_read_by_the_options_mode(WalkPortalRunMode mode, float left, bool runs, string? line)
    {
        var (run, board) = Walking(mode);
        var her = GoalAt - new Vector2(left, 0);
        Publish(board, her, GoalAt);
        var log = new List<string>();

        Assert.Equal(runs, run.Asks("fight:1", "stopping to fight: a tusker", board, her, 1, log.Add, out _));
        Assert.Equal(runs, run.Asks("fight:1", "stopping to fight: a tusker", board, her, 2, log.Add, out _)); // the same decision again: said once

        Assert.Equal(line is null ? [] : new[] { line }, log);
    }

    [Theory]
    [InlineData(WalkPortalRunMode.Off, false, null)]
    [InlineData(WalkPortalRunMode.Report, false, "walk-portal-run-shadow: would hold this stop for the walk's plan (Tusker Burrow entry: 17.0 m off by straight line, under the 50 m, and the walk is not planned yet (0.0 s of at most 2 s)), instead of: a stand; nothing is decided by it (--walk-portal-run=report)")]
    [InlineData(WalkPortalRunMode.On, true, "walk-portal-run: the stop waits for the walk's plan (Tusker Burrow entry: 17.0 m off by straight line, under the 50 m, and the walk is not planned yet (0.0 s of at most 2 s)), instead of: a stand (the owner's ruling of 2026-12-07; the safety lines stand)")]
    public void A_stop_before_the_plan_is_held_by_the_options_mode(WalkPortalRunMode mode, bool holds, string? line)
    {
        var run = new PortalRun();
        var board = new WalkAwareness { WalkPortalRun = mode };
        run.Begin(Goal, board, 0);
        var log = new List<string>();

        Assert.Equal(holds, run.Asks("stand", "a stand", board, GoalAt - new Vector2(17, 0), 0, log.Add, out _));

        Assert.Equal(line is null ? [] : new[] { line }, log);
    }

    [Fact]
    public void Her_place_unread_stands()
    {
        var (run, board) = Walking(WalkPortalRunMode.On);
        var log = new List<string>();

        Assert.False(run.Asks("stand", "a stand", board, null, 1, log.Add, out var read));
        Assert.Equal("her place is not read", read.Why);
        Assert.Empty(log);
    }

    [Theory]
    [InlineData(WalkPortalRunMode.Off, 20f, null, null)]
    [InlineData(WalkPortalRunMode.Report, 20f, null, "walk-portal-run-shadow: would end fight-back 3 here and run on into Tusker Burrow entry: 20.0 m left on the walk's route, under the 50 m; nothing is decided by it (--walk-portal-run=report)")]
    [InlineData(WalkPortalRunMode.On, 20f, "she runs on into Tusker Burrow entry: 20.0 m left on the walk's route, under the 50 m", "walk-portal-run: fight-back 3 ends: she runs on into Tusker Burrow entry: 20.0 m left on the walk's route, under the 50 m (the owner's ruling of 2026-12-07; the safety lines stand)")]
    [InlineData(WalkPortalRunMode.On, 70f, null, null)]
    public void A_fight_back_under_way_is_ended_only_under_on_and_only_on_the_route(WalkPortalRunMode mode, float left, string? ends, string? line)
    {
        var (run, board) = Walking(mode);
        var her = GoalAt - new Vector2(left, 0);
        Publish(board, her, GoalAt);
        var log = new List<string>();

        Assert.Equal(ends, run.EndsFight(3, board, her, 1, log.Add, out _));
        Assert.Equal(ends, run.EndsFight(3, board, her, 2, log.Add, out _));

        Assert.Equal(line is null ? [] : new[] { line }, log);
    }

    [Fact]
    public void A_walk_not_planned_yet_ends_no_fight_back()
    {
        var run = new PortalRun();
        var board = new WalkAwareness { WalkPortalRun = WalkPortalRunMode.On };
        run.Begin(Goal, board, 0);

        Assert.Null(run.EndsFight(1, board, GoalAt - new Vector2(17, 0), 0, _ => { }, out var read));
        Assert.Equal(PortalRunCall.Waits, read.Call);
    }

    [Fact]
    public void The_hud_is_told_once_a_walk()
    {
        var (run, board) = Walking();
        Assert.True(run.TellsNow());
        Assert.False(run.TellsNow());

        run.Begin(Goal, board, 1);
        Assert.True(run.TellsNow());
    }

    [Theory]
    [InlineData("the Tusker Barracks portal", "Armored Tusker", 1, true, 17.2, "Running into the Tusker Barracks portal: an Armored Tusker after her, 17 m to go.")]
    [InlineData("the Tusker Burrow portal", "Tusker Slave", 3, true, 40.6, "Running into the Tusker Burrow portal: 3 Tusker Slaves after her, 41 m to go.")]
    [InlineData("the Tusker Burrow portal", "Tusker Slave", 2, false, 0.2, "Running into the Tusker Burrow portal: 2 creatures, the nearest a Tusker Slave, after her, 1 m to go.")]
    public void The_hud_says_why_first_with_the_portal_the_creatures_and_the_metres(string portal, string nearest, int count, bool alike, double metres, string said)
    {
        var text = AutopilotPlain.RunsIntoPortal(portal, nearest, count, alike, metres);

        Assert.Equal(said, text);
        Assert.Null(AutopilotPlain.Jargon(text));
    }

    [Theory]
    [InlineData("Tusker Barracks", "the Tusker Barracks portal")]
    [InlineData("Tusker Burrow entry", "the Tusker Burrow entry portal")]
    public void A_portal_is_named_for_a_player(string name, string words) => Assert.Equal(words, AutopilotPlain.PortalWords(name));

    private static (PortalRun Run, WalkAwareness Board) Walking(WalkPortalRunMode mode = WalkPortalRunMode.On)
    {
        var run = new PortalRun();
        var board = new WalkAwareness { WalkPortalRun = mode };
        run.Begin(Goal, board, 0);
        return (run, board);
    }

    /// <summary>The walk's runner publishes a path through <paramref name="globals"/> (planar global metres, all in landblock 0xF981).</summary>
    private static void Publish(WalkAwareness board, params Vector2[] globals)
    {
        var origin = NavPoint.BlockOrigin(Block);
        var waypoints = globals.Select(g => new NavWaypoint(new CellFrame(Cell, new AcFrame(new Vector3(g - origin, GoalLocal.Z), Quaternion.Identity)), false)).ToList();
        board.PublishRoute(Walk, new NavPath(NavPathStatus.Found, waypoints, null, []));
    }
}
