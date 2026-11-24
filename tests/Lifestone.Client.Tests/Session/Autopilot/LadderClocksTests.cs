using System.Globalization;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// docs/session.md section 153.3 (<c>m6-ladder-clocks</c>): a hand-back's fresh scenario goes on counting the <c>[ladder]</c> lines' clocks where the one it replaced stopped. Run 9 (2026-11-21, the person's <c>/stop</c> at
/// 04:51:34 UTC and <c>/auto</c> at 04:52:09) wrote cycle 13 as <c>kills=126 s=628 kills_per_h=722</c> and the done line's <c>walk_s=1131</c> against 5,454 over its cycle lines. Over the scripted ACE: a level-3 run stops at the
/// cycle's start (<c>rung-quest:academy-and-chest</c>) and writes both lines.
/// </summary>
public sealed class LadderClocksTests(ITestOutputHelper output)
{
    private static string? Field(string line, string name) =>
        line.Split(' ').FirstOrDefault(t => t.StartsWith(name + "=", StringComparison.Ordinal))?[(name.Length + 1)..];

    private static double Number(string line, string name) => double.Parse(Field(line, name)!, CultureInfo.InvariantCulture);

    [Fact]
    public void A_hand_back_keeps_the_open_cycles_seconds_the_runs_walking_and_its_counters_on_the_ladder_lines()
    {
        var w = new ApWorld(Den, output, atHome: false);
        w.Level(3);
        var wielded = w.Trip.Own("Wand", 31336, 0x8000, 100); // two casters held, one wielded (the gear floor), so the run stops at the cycle's start
        w.Trip.Vendor.R.Server((p, s) => Lifestone.Tests.Shared.Net.AceM3Writers.WieldObject(p, s, wielded, 0x01000000));
        w.Trip.Vendor.R.Tick();
        w.Trip.Own("Spare Wand", 31336, 0x8000, 100);

        // What the scenario before the hand-back had counted: run 9's cycle 13 had run 2,939 s (04:02:35 to 04:51:34 UTC) before the /stop; the cycles before walked 4,322 s.
        var before = new LadderClocks(
            CycleSeconds: 2939, WalkCycleSeconds: 300, WalkTotalSeconds: 4322, CastsCycle: 340, CastsCycleKills: 100, CastsTotal: 4000, CastsTotalKills: 1250, TurnInsCycle: 1, TurnInsRun: 2, ErrandsCycle: 0, ErrandsRun: 3,
            SurvivalHoldsCycle: 0, SurvivalHoldsRun: 4, SurvivalLeavesCycle: 0, SurvivalLeavesRun: 5, LifestoneRecallsCycle: 0, LifestoneRecallsRun: 6, RungXp: 0, RungSeconds: 0, TrainedCycle: [], TrainedRun: [], TrialRun: null, WalkWindowSeconds: 20_000, WalkRatedCycle: 570, WalkRatedTotal: 8_212);
        var autopilot = w.Autopilot(new AutopilotOptions { Job = AutopilotJob.LevelUp, LadderQuests = false }, seed: new AutopilotSeed(13, 12, Ladder: before));
        w.Run(autopilot);

        Assert.Equal("rung-quest:academy-and-chest", autopilot.StopName);
        var ladder = autopilot.Lines.Where(l => l.StartsWith(LadderLine.Prefix, StringComparison.Ordinal)).ToArray();
        Assert.Equal(["cycle", "done"], ladder.Select(l => Field(l, "at")));
        var (cycle, done) = (ladder[0], ladder[1]);
        Assert.InRange(Number(cycle, "s"), 2939, 2939 + 600); // the cycle's seconds before the hand-back and after it
        Assert.InRange(Number(cycle, "walk_s"), 300, 300 + 600);
        Assert.Equal("3.4", Field(cycle, "casts_a_kill"));
        Assert.Equal("1", Field(cycle, "turn_ins"));
        Assert.InRange(Number(done, "walk_s"), 4622, 4622 + 600); // the run's walking over every scenario, not the last one's
        Assert.InRange(Number(done, "s"), 2939, 2939 + 600);
        Assert.Equal("3.2", Field(done, "casts_a_kill"));
        Assert.Equal(("2", "3", "4", "5", "6"), (Field(done, "turn_ins"), Field(done, "errands"), Field(done, "survival_holds"), Field(done, "survival_leaves"), Field(done, "lifestone_recalls")));
        Assert.Contains(w.Lines, l => l.Contains("ladder: the hand-back keeps the run's clocks", StringComparison.Ordinal) && l.Contains("m6-ladder-clocks", StringComparison.Ordinal));

        // And the scenario's own seed carries them on to the next hand-back.
        Assert.True(autopilot.Seed.Ladder is { } next && next.WalkTotalSeconds >= 4622 && next.TurnInsRun == 2);
        Assert.InRange(autopilot.Seed.Ladder!.WalkWindowSeconds, 20_000 + 2939, 20_000 + 2939 + 600); // the run-speed rule's walking share keeps the seconds its walking was measured in, the cycle closed since among them
        Assert.True(autopilot.Seed.Ladder!.WalkRatedTotal >= 8_212 + 570, "the walking at the rate walked: the run's, with the open cycle's folded in when it closed");
    }

    /// <summary>
    /// A move-on's restart (<c>stop=rung-moved:&lt;rung&gt;</c>) starts a fresh scenario whose checkpoint is the stop's finished file, which is not resumed: the hand-over's record carries the walking and the minutes used instead.
    /// Live sprint 18 (2026-11-23 19:17:30 UTC): after <c>rung-moved:armory</c> the next run read <c>her record holds 0 s of closed cycles</c>, so a climber who changes rungs often never reached the run-speed rule's hour.
    /// </summary>
    [Fact]
    public void A_move_ons_restart_keeps_the_walking_record_closed_and_open_and_the_minutes_used()
    {
        var w = new ApWorld(Den, output, atHome: false);
        w.Level(3);
        var wielded = w.Trip.Own("Wand", 31336, 0x8000, 100); // two casters held, one wielded (the gear floor), so each run stops at the cycle's start
        w.Trip.Vendor.R.Server((p, s) => Lifestone.Tests.Shared.Net.AceM3Writers.WieldObject(p, s, wielded, 0x01000000));
        w.Trip.Vendor.R.Tick();
        w.Trip.Own("Spare Wand", 31336, 0x8000, 100);
        var options = new AutopilotOptions { Job = AutopilotJob.LevelUp, LadderQuests = false, Minutes = 600 };

        // Each half of the record alone is under the hour a walking share is read from (RunSpend.MinWindowSeconds); together they are over it.
        var before = new LadderClocks(
            CycleSeconds: 1700, WalkCycleSeconds: 400, WalkTotalSeconds: 900, CastsCycle: null, CastsCycleKills: 0, CastsTotal: null, CastsTotalKills: 0, TurnInsCycle: 0, TurnInsRun: 0, ErrandsCycle: 0, ErrandsRun: 0,
            SurvivalHoldsCycle: 0, SurvivalHoldsRun: 0, SurvivalLeavesCycle: 0, SurvivalLeavesRun: 0, LifestoneRecallsCycle: 0, LifestoneRecallsRun: 0, RungXp: 0, RungSeconds: 0, TrainedCycle: [], TrainedRun: [], TrialRun: null,
            WalkWindowSeconds: 2000, WalkRatedCycle: 800, WalkRatedTotal: 1800);
        var first = w.Autopilot(options, seed: new AutopilotSeed(2, 1, SecondsUsed: 4000, Ladder: before));

        // Before it runs, the open cycle is closed into the record the hand-over takes, as a cycle's end closes it.
        Assert.Equal(new RunRecordCarry(4000, 1300, 2600, 3700), first.HandOver.Record);

        w.Run(first);
        Assert.Equal("rung-quest:academy-and-chest", first.StopName);
        var closed = first.WalkRecordClosed; // the stop closed the open cycle: the record is all closed now, and none of it is counted twice
        Assert.InRange(closed.Window, 3700, 3700 + 600);
        Assert.InRange(closed.Walk, 1300, 1300 + 600);
        var record = first.HandOver.Record!;
        Assert.Equal((closed.Walk, closed.Rated, closed.Window, first.SecondsUsed), (record.WalkSeconds, record.WalkRatedSeconds, record.WalkWindowSeconds, record.SecondsUsed));

        var second = new AutopilotScenario(options, w.Factory, w.Context(), handOver: first.HandOver) { MinStintSeconds = w.MinStintSeconds, MinSaleSeconds = w.MinSaleSeconds };
        w.Run(second);

        Assert.Equal("rung-quest:academy-and-chest", second.StopName);
        Assert.Contains(w.Lines, l => l.StartsWith("ladder: the move-on's restart keeps the run's record: ", StringComparison.Ordinal));
        var after = second.WalkRecordClosed;
        Assert.True(after.Window >= closed.Window && after.Walk >= closed.Walk && after.Rated >= closed.Rated, $"the window keeps growing across the restart: {closed} then {after}");
        Assert.True(second.SecondsUsed >= first.SecondsUsed, $"the minutes rule counts the run over its rungs: {first.SecondsUsed} then {second.SecondsUsed}");
        Assert.InRange(second.SecondsThisRun, 0, 600); // the move-on loop's own clock is the run's, not the carried one
        Assert.True(RunSpend.MeasuredWalk(after.Walk, after.Rated, after.Window, 0, 0, 0, out var why) is not null, why); // the hour is reached: the rule reads a share
    }

    [Fact]
    public void The_checkpoint_carries_the_walking_and_its_window_and_an_older_file_carries_neither()
    {
        var saved = new AutopilotCheckpoint { Character = "Qwinnie", WalkSeconds = 6_549, WalkWindowSeconds = 25_594, WalkRatedSeconds = 12_552 }.ToJson();
        var read = AutopilotCheckpoint.Parse(saved, "Qwinnie", out var why);
        Assert.Null(why);
        Assert.Equal((6_549.0, 25_594.0, 12_552.0), (read!.WalkSeconds, read.WalkWindowSeconds, read.WalkRatedSeconds));

        var root = System.Text.Json.Nodes.JsonNode.Parse(saved)!.AsObject();
        root.Remove("walkSeconds");
        root.Remove("walkWindowSeconds");
        root.Remove("walkRatedSeconds");
        var older = AutopilotCheckpoint.Parse(root.ToJsonString(), "Qwinnie", out why);
        Assert.Null(why);
        Assert.Equal(((double?)null, (double?)null, (double?)null), (older!.WalkSeconds, older.WalkWindowSeconds, older.WalkRatedSeconds)); // its totals' seconds then stay out of the share's window
    }
}
