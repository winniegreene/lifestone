using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// <c>--autopilot-gate-first</c>, rule 2 (<see cref="GateFirstRule.ErrandAllowed"/>, docs/session.md section 195.4): a ladder errand runs only while the next rung is shut, asked by the cycle's check, the level-up's ask and the
/// trip's end alike, over the scripted climber on the Lodge. Level 17 is the Lodge's own band (the Cave opens at 21): the errand runs. Level 21 with every gate line up reads the Cave open: the errand is refused by name and the
/// pick waits behind the refusal. With the option off the errand is called at both levels, as before.
/// </summary>
public sealed partial class LadderErrandTests
{
    private (ApWorld World, AutopilotScenario Autopilot) GateFirstClimber(bool on, int level)
    {
        var a = Errand(key: KeyA);
        QuestTimers? timers = null;
        var (w, autopilot) = TrophyQuestTests.MakeClimber(output, false, spec => CompletesOwn(spec, timers!, a), timers = new QuestTimers("Winnie"), options: new AutopilotOptions { Job = AutopilotJob.LevelUp, TripAfterKills = 1, GateFirst = on });
        autopilot.TrophyQuests = [];
        w.Run(autopilot, x => x.State == AutopilotState.Fight && x.CurrentRun is IStoppableFight, 20000);
        autopilot.TrophyQuests = [a];
        w.Level(level);
        return (w, autopilot);
    }

    [Theory]
    [InlineData(false, 17, "Cycle", true)] // the Lodge's own band: the next rung is shut, the errand runs, as before
    [InlineData(true, 17, "Cycle", true)]
    [InlineData(false, 21, "Cycle", true)] // option off: the Cave is open and the errand is called first, as before
    [InlineData(false, 21, "TripEnd", true)]
    [InlineData(false, 21, "LevelUp", true)]
    [InlineData(true, 17, "TripEnd", true)]
    [InlineData(true, 17, "LevelUp", true)]
    [InlineData(true, 21, "Cycle", false)] // option on: the Cave is open, so the errand is refused and she changes rung
    [InlineData(true, 21, "TripEnd", false)]
    [InlineData(true, 21, "LevelUp", false)]
    public void A_ladder_errand_runs_only_while_the_next_rung_is_shut(bool on, int level, string asker, bool runs)
    {
        var (w, autopilot) = GateFirstClimber(on, level);
        autopilot.ErrandCycleFreshForTest();

        var now = autopilot.LadderErrandNowForTest(asker, log: true);

        if (runs)
        {
            Assert.Equal((KeyA, null), (now.Call, now.Refusal));
            return;
        }

        Assert.Equal((null, "next-rung-open"), (now.Call, now.Refusal));
        Assert.Equal(KeyA, now.Waiting); // the errand is due and callable: it is only held while the rung is open, so a later check asks it again
        Assert.Contains(w.Lines, l => l.StartsWith($"autopilot quest: key={KeyA}: skipped at level {level}: ", StringComparison.Ordinal) && l.Contains("m6-gate-first", StringComparison.Ordinal));
        Assert.Equal("Skipped the quest A test errand: Tusker Cave is open, so she heads there first.", autopilot.Story.Back(0).Text);
    }

    /// <summary>
    /// The trip's read of the next rung (<c>m6-trip-next-rung</c>) names the ground she goes to with or without a rung decided: the gate first's trip is called at the cycle's check before the run's first decision, and run m6r11
    /// (2026-12-11 01:38:23 UTC) read nothing there, so the visit shopped for the old ground and a second trip followed at 01:42:38. Level 17 keeps her on the Lodge; level 21 with every gate line up moves her to the Cave.
    /// </summary>
    [Theory]
    [InlineData(17, false, false)]
    [InlineData(17, true, false)]
    [InlineData(21, false, true)]
    [InlineData(21, true, true)]
    public void The_trips_read_of_the_next_rung_needs_no_rung_decided(int level, bool noRungYet, bool moves)
    {
        var (w, autopilot) = GateFirstClimber(true, level);

        var next = autopilot.NextRungAtTripForTest(noRungYet);

        var cave = LadderLoader.WarMage.Rungs.First(r => r.Key == "cave").GroundKey;
        Assert.Equal(moves ? cave : null, next?.Key);
        Assert.Contains(w.Lines, l => l.StartsWith("ladder: next rung: at home on the trip: ", StringComparison.Ordinal));
    }

    /// <summary>
    /// A ladder errand's trip buys for the rung she hunts after the errand (the owner, 2026-12-11; <c>m6-trip-destination</c>): run m6r12 shopped at 05:18:46 UTC for the Burrow's ground on the way to the female tusk and came home at 05:28:23 for
    /// the Cave's. With the tusk errand due at the Lodge (level 17: the rung after it is the Lodge she stands on, so the read is null; level 21: the Cave, with every gate line up), the trip's read is the ground after the errand, never the Burrow.
    /// </summary>
    [Theory]
    [InlineData(17, null)]
    [InlineData(21, "tusker-cave")]
    public void A_due_ladder_errands_trip_reads_the_ground_she_hunts_after_the_errand(int level, string? after)
    {
        var timers = new QuestTimers("Winnie");
        var (w, autopilot) = TrophyQuestTests.MakeClimber(output, false, timers: timers, options: new AutopilotOptions { Job = AutopilotJob.LevelUp, TripAfterKills = 1 });
        w.Run(autopilot, x => x.State == AutopilotState.Fight && x.CurrentRun is IStoppableFight, 20000);
        autopilot.TrophyQuests = [TrophyQuestTests.TuskFemale()]; // its pull is the Burrow's: the errand is due with no tusk held
        w.Level(level);

        var next = autopilot.NextRungAtTripForTest(noRungYet: false);

        Assert.Equal(after, next?.Key);
        var reach = Assert.Single(autopilot.NextRungReachForTest); // the errand's own ground is in the visit's union beside the ground she hunts after it
        Assert.Equal("tusker-burrow", reach.Ground.Key);
        Assert.StartsWith("the ladder errand's ground, on the way to ", reach.Why, StringComparison.Ordinal);
        Assert.Contains(w.Lines, l => l.StartsWith("ladder: next rung: at home on the trip: ", StringComparison.Ordinal) && l.Contains("moves her to tusker-burrow for job:tusk-female", StringComparison.Ordinal) && l.Contains("where she hunts after the errand", StringComparison.Ordinal));
    }
}
