using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Rating;
using Xunit;

namespace Lifestone.Client.Tests.Session.Rating;

/// <summary>
/// Her own switch of ground (<see cref="RatedSwitch"/>; docs/rating.md, "In play"): what it asks of the run and when, what it logs, and how it ends. The run is a stand-in that holds one order, as the scenario does;
/// the lease holder is the real one. The grounds and their experience are placeholders: no number here is a game fact.
/// </summary>
public sealed class RatedSwitchTests
{
    private const string Own = "own-ground", To = "better-ground";
    private static readonly DateTimeOffset Utc = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    private sealed class Log : ILogSink
    {
        public List<string> Lines { get; } = [];

        public bool IsEnabled(LogSeverity severity) => true;

        public void Write(LogSeverity severity, string category, string message, ReadOnlySpan<LogField> fields) => Lines.Add(message);
    }

    /// <summary>The run's side: one order in hand, taken by the test.</summary>
    private sealed class Run(RatingPlayMode mode = RatingPlayMode.On)
    {
        public Log Log { get; } = new();

        public OrderLeases Leases { get; } = new();

        public ScenarioOrder? Order { get; private set; }

        public string? Refuse { get; set; }

        public int RatedAgain { get; private set; }

        public List<string> Cancelled { get; } = [];

        public RatedSwitch Switch => _switch ??= new RatedSwitch(mode, Leases, Log);

        private RatedSwitch? _switch;

        public void Tick(GroundPick? pick, bool atHome, string ground = Own, string? own = null, int level = 60, bool levelUp = true) =>
            Switch.Tick(new RatedSwitchNow(pick, ground, own ?? ground, level, atHome, levelUp, Order, Ask, Cancel, () => RatedAgain++));

        /// <summary>The take as the scenario's ends it: the lease armed, or a refusal by name.</summary>
        public void Take(string? refusal = null)
        {
            var order = Order!;
            if (refusal is null)
            {
                Leases.Arm(new HuntLease(order.Id, order.Hunt!.Ground, order.Hunt.Until, Utc));
            }

            (order.State, order.Outcome, order.Detail) = (refusal is null ? ScenarioOrderState.Done : ScenarioOrderState.Failed, refusal ?? "lease-armed:" + order.Hunt!.Ground, "a test's take");
        }

        private string? Ask(ScenarioOrder order)
        {
            if (Refuse is not null)
            {
                return Refuse;
            }

            Order = order;
            return null;
        }

        private bool Cancel(string why)
        {
            Cancelled.Add(why);
            Order = null;
            return true;
        }
    }

    private static RatedGround Ground(string key, double? xp, bool generated = false) => new(key, "The " + key, xp, 0, true, generated, "a test's reason");

    private static GroundPick Pick(int pass, double to = 128, string today = Own, int level = 60, bool settingOff = false, bool generated = false) =>
        GroundPickRule.Decide(RatingPlayMode.On, today, [Ground(today, 100), Ground(To, to, generated)], settingOff, toldToSwitch: false) with { Cycle = pass, Pass = pass, Level = level };

    [Fact]
    public void Approach_kills_extend_the_trophy_window_by_their_value_at_the_next_hunt_up_to_one_award()
    {
        const double Rate = 7200; // Two XP per second.
        Assert.Equal(0, AutopilotScenario.ApproachCredit(-1, 600, Rate));
        Assert.Equal(90, AutopilotScenario.ApproachCredit(180, 600, Rate));
        Assert.Equal(300, AutopilotScenario.ApproachCredit(600, 600, Rate));
        Assert.Equal(300, AutopilotScenario.ApproachCredit(1200, 600, Rate));
    }

    [Fact]
    public void A_newly_opened_winner_advances_the_visit_but_the_order_still_waits_for_home()
    {
        var run = new Run();
        var pick = Pick(1, level: 30) with { Best = Ground("tusker-quarters", 128) };
        run.Tick(pick, atHome: false, level: 30);
        Assert.Same(pick, run.Switch.EarlierTrip);
        Assert.Null(run.Order);
        Assert.False(RatedSwitch.JustOpened(pick, 31, Own));
        Assert.False(RatedSwitch.JustOpened(pick with { Level = 31 }, 31, Own));
        Assert.False(RatedSwitch.JustOpened(pick with { Gain = 0.19 }, 30, Own));
        Assert.False(RatedSwitch.JustOpened(pick with { Mode = RatingPlayMode.Report }, 30, Own));
        Assert.False(RatedSwitch.JustOpened(pick with { Best = Ground("tusker-quarters", 0) }, 30, Own));
        run.Tick(pick, atHome: false, level: 30, levelUp: false);
        Assert.Null(run.Switch.EarlierTrip);
        run.Tick(pick, atHome: true, level: 30);
        Assert.Null(run.Switch.EarlierTrip);
        Assert.Equal("tusker-quarters", run.Order?.Hunt?.Ground);
    }

    [Fact]
    public void A_failed_survival_read_can_leave_but_a_stale_queued_pick_cannot_launch()
    {
        var run = new Run();
        var pick = GroundPickRule.Decide(RatingPlayMode.On, Own, [Ground(Own, 0), Ground(To, 150)], true, false)
            with { Pass = 1, Level = 60 };
        Assert.True(pick.Wants);
        Assert.Null(pick.Gain);
        run.Tick(pick, atHome: true);
        Assert.Equal(To, run.Order?.Hunt?.Ground);
        run.Tick(null, atHome: true);
        Assert.Single(run.Cancelled);
        Assert.Null(run.Leases.Current);
    }

    [Fact]
    public void In_town_she_asks_the_run_a_hunt_order_for_the_pick_and_the_armed_lease_is_her_switch()
    {
        var run = new Run();
        run.Tick(Pick(1, generated: true), atHome: false);
        Assert.Null(run.Order); // she picks only when setting off from town
        Assert.Contains(run.Log.Lines, l => l.StartsWith("rating-switch: waits: buff_cycle=1 to=" + To, StringComparison.Ordinal) && l.Contains("only when setting off from town", StringComparison.Ordinal));

        run.Tick(Pick(1, generated: true), atHome: true);
        var order = Assert.IsType<ScenarioOrder>(run.Order);
        Assert.True(RatedSwitch.Mine(order));
        Assert.StartsWith(RatedSwitch.OrderPrefix, order.Id, StringComparison.Ordinal);
        Assert.Equal((ScenarioOrderKind.Hunt, To, HuntUntilKind.Rating), (order.Kind, order.Hunt!.Ground, order.Hunt.Until.Kind));
        var facts = order.Hunt.Until.Rated!;
        Assert.Equal((Own, 100.0, To, 128.0, 28, true), (facts.From, facts.FromXpPerHour, facts.To, facts.ToXpPerHour, facts.GainPercent, facts.Generated));
        Assert.Equal($"her own switch to {To} (order {order.Id}) is taken at home", RatedSwitch.HomeJob(order, run.Leases));

        run.Tick(Pick(1, generated: true), atHome: true);
        Assert.Null(run.Switch.Lease); // not taken yet
        run.Take();
        run.Tick(Pick(1, generated: true), atHome: true);
        Assert.Same(run.Leases.Current, run.Switch.Lease);
        Assert.Equal(new OrderedHunt(order.Id, To, Self: true), run.Leases.Steering); // the holds on her own rung bind it
        var line = Assert.Single(run.Log.Lines, l => l.StartsWith("rating-switch: switched: ", StringComparison.Ordinal));
        Assert.Contains($"from={Own} from_xp_h=100 to={To} to_xp_h=128 gain=+28% bar=+20% survives=yes", line, StringComparison.Ordinal);
        Assert.Contains("generated=yes why=a test's reason", line, StringComparison.Ordinal);
        Assert.Null(RatedSwitch.HomeJob(order, run.Leases));
    }

    [Fact]
    public void Report_asks_nothing_and_so_do_another_job_an_order_s_hunt_and_sums_of_another_level()
    {
        var report = new Run(RatingPlayMode.Report);
        report.Tick(Pick(1), atHome: true);
        Assert.Null(report.Order);
        Assert.Empty(report.Log.Lines);

        var other = new Run();
        other.Tick(Pick(1), atHome: true, levelUp: false);
        Assert.Null(other.Order);

        var ordered = new Run();
        ordered.Leases.Arm(new HuntLease("g1.1", "ordered-ground", new HuntUntil(HuntUntilKind.Kills, 10), Utc));
        ordered.Tick(Pick(1), atHome: true);
        Assert.Null(ordered.Order);
        Assert.Contains(ordered.Log.Lines, l => l.Contains("an order outranks her own pick", StringComparison.Ordinal));

        // sums made at another level are not acted on: the grounds are rated again, once
        var stale = new Run();
        stale.Tick(Pick(1, level: 59), atHome: true);
        stale.Tick(Pick(1, level: 59), atHome: true);
        Assert.Null(stale.Order);
        Assert.Equal(1, stale.RatedAgain);
        stale.Tick(Pick(2), atHome: true);
        Assert.NotNull(stale.Order);

        // sums weighed against another ground than the one she sets off for
        var moved = new Run();
        moved.Tick(Pick(1), atHome: true, ground: "a-new-rung-ground");
        Assert.Null(moved.Order);
    }

    [Fact]
    public void An_order_she_leaves_town_with_is_taken_back_and_a_refused_take_sets_the_ground_aside_until_later_sums()
    {
        var run = new Run();
        run.Tick(Pick(1), atHome: true);
        run.Tick(Pick(1), atHome: false);
        Assert.Null(run.Order);
        Assert.Single(run.Cancelled);

        run.Tick(Pick(1), atHome: true); // asked again at her next departure
        var again = run.Order!;
        run.Take("refused:gate-shut:a-rung");
        run.Tick(Pick(1), atHome: true);
        Assert.Null(run.Switch.Lease);
        Assert.Contains(run.Log.Lines, l => l.StartsWith("rating-switch: refused: ", StringComparison.Ordinal) && l.Contains("refused:gate-shut:a-rung", StringComparison.Ordinal));
        run.Tick(Pick(1), atHome: true);
        Assert.Same(again, run.Order); // the same sums ask nothing more

        run.Tick(Pick(2), atHome: true);
        Assert.NotSame(again, run.Order);

        var busy = new Run { Refuse = "busy" };
        busy.Tick(Pick(1), atHome: true);
        busy.Tick(Pick(1), atHome: true);
        Assert.Single(busy.Log.Lines, l => l.Contains("the run takes no order now (busy)", StringComparison.Ordinal));
        busy.Refuse = null;
        busy.Tick(Pick(1), atHome: true);
        Assert.NotNull(busy.Order);
    }

    [Fact]
    public void A_fresh_town_read_supersedes_an_old_field_verdict()
    {
        var run = new Run();
        run.Tick(Pick(1), atHome: true);
        run.Take();
        run.Tick(Pick(1), atHome: true);
        run.Tick(Pick(2, to: 110), atHome: false, ground: To, own: Own);
        run.Tick(null, atHome: true, ground: To, own: Own);
        run.Tick(Pick(3, to: 135), atHome: true, ground: To, own: Own);
        Assert.Null(run.Switch.Lease!.EndAsked);
    }

    [Fact]
    public void Each_later_weighing_keeps_the_switch_or_ends_it_in_town_and_a_ground_that_failed_her_waits_for_later_sums()
    {
        var run = new Run();
        run.Tick(Pick(1), atHome: true);
        run.Take();
        run.Tick(Pick(1), atHome: true);
        var lease = run.Switch.Lease!;

        run.Tick(Pick(2, to: 125), atHome: false, ground: To, own: Own);
        Assert.Null(lease.EndAsked);
        Assert.Contains(run.Log.Lines, l => l.StartsWith("rating-switch: stays: buff_cycle=2", StringComparison.Ordinal) && l.Contains("gain=+25%", StringComparison.Ordinal));

        // the ground she would otherwise set off for moved with her level: the sums are made again against it, and nothing ends on the old ones
        run.Tick(Pick(3, to: 110), atHome: true, ground: To, own: "a-new-rung-ground");
        Assert.Null(lease.EndAsked);
        Assert.Equal(1, run.RatedAgain);

        run.Tick(Pick(4, to: 119, today: "a-new-rung-ground"), atHome: false, ground: To, own: "a-new-rung-ground");
        Assert.Null(lease.EndAsked); // under the margin now, and she is out: it ends only when she next sets off from town
        Assert.Contains(run.Log.Lines, l => l.StartsWith("rating-switch: ends: buff_cycle=4", StringComparison.Ordinal));
        run.Tick(Pick(4, to: 119, today: "a-new-rung-ground"), atHome: true, ground: To, own: "a-new-rung-ground");
        Assert.Equal($"done:hunt:{To}:rating", lease.EndAsked);
        Assert.NotNull(RatedSwitch.HomeJob(null, run.Leases));

        var first = run.Order;
        lease.End(lease.EndAsked!, "a test's end", run.Log);
        run.Tick(Pick(4), atHome: true);
        Assert.Null(run.Switch.Lease);
        Assert.Null(run.Leases.Current);
        run.Tick(Pick(4), atHome: true);
        Assert.Same(first, run.Order); // these sums were acted on: nothing more is asked on them

        // a switch that ends in a failure (a death, a hold at the way out) is not taken again on sums made before it
        run.Tick(Pick(5), atHome: true);
        run.Take();
        run.Tick(Pick(5), atHome: true);
        run.Switch.Lease!.End($"failed:hunt:{To}:death", "a test's death", run.Log);
        run.Tick(Pick(5), atHome: true);
        Assert.Contains(run.Log.Lines, l => l.StartsWith("rating-switch: over: ", StringComparison.Ordinal) && l.Contains("not switched to again", StringComparison.Ordinal));
        var before = run.Order;
        run.Tick(Pick(5), atHome: true);
        Assert.Same(before, run.Order);
        run.Tick(Pick(6), atHome: true);
        Assert.NotSame(before, run.Order);
    }

    [Fact]
    public void An_order_s_hunt_takes_the_place_of_her_own_switch_and_never_the_other_way()
    {
        var log = new Log();
        var leases = new OrderLeases();
        var mine = new HuntLease("rating-1-1", To, new HuntUntil(HuntUntilKind.Rating, 0), Utc);
        leases.Arm(mine);
        Assert.False(mine.Met(60, _ => 0, out _)); // no count ends it
        Assert.False(leases.YieldsTo(new HuntUntil(HuntUntilKind.Rating, 0), log));
        Assert.True(leases.YieldsTo(new HuntUntil(HuntUntilKind.Kills, 10), log));
        Assert.Equal((LeasePhase.Ended, "cancelled:hunt-order"), (mine.Phase, mine.Outcome));
        Assert.Null(leases.Current);

        leases.Arm(new HuntLease("g1.1", To, new HuntUntil(HuntUntilKind.Kills, 10), Utc));
        Assert.False(leases.YieldsTo(new HuntUntil(HuntUntilKind.Minutes, 5), log)); // an order's hunt yields to none
        Assert.Equal(("rating", "rating", "rating||"), (new HuntUntil(HuntUntilKind.Rating, 0).KindWord, new HuntUntil(HuntUntilKind.Rating, 0).Words, new HuntUntil(HuntUntilKind.Rating, 0).Key));
        Assert.Null(HuntUntil.Parse(["rating"], out var refusal)); // no chat word asks it
        Assert.StartsWith("bad-args:", refusal, StringComparison.Ordinal);
    }
}
