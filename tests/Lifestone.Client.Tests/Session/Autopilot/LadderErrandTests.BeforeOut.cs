using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// A job that starts from home, due while a trip is at home, runs from there before any walk back out (docs/session.md section 149, <c>m6-errand-before-out</c>). The fresh sprint on master 8a779a1c2
/// (<c>cache/m6/sprint/run-fresh/one-window.log</c>): she reached level 12 at 20:23:34 UTC, in the band of lubziklan-stolen-goods (from 12 before 18), while a logistics trip was called; the trip walked her back out to Tusker
/// Retreat from 20:28:29 to 20:32:01, and at 20:32:02 the cycle's check recalled her home for the errand. Over the scripted ACE, the trip's station mirrors <see cref="LogisticsStation"/>'s end: home, then
/// <see cref="JourneyFacts.HomeErrandDue"/>, then the way back only when it names nothing. Proved: an errand that comes due during the trip runs from home before any way out; with none due the trip walks back as before; an
/// errand set aside is not named and not run.
/// </summary>
public sealed partial class LadderErrandTests
{
    /// <summary>What the scripted trip saw at its end at home.</summary>
    private sealed class TripEnd
    {
        public List<string?> Answers { get; } = [];

        public bool WalkedBack { get; set; }

        public bool QuestAtHome { get; set; }
    }

    /// <summary>
    /// The climber on the Lodge at level 17, with <paramref name="quest"/> in the rig's list. Her first trip goes home, raises her to <paramref name="levelInTrip"/> there (a level-up in the fight's last seconds, as at
    /// 20:23:34), then asks the autopilot's <see cref="JourneyFacts.HomeErrandDue"/> as the real station does after its buys, and walks back to the ground's arrival only when it names nothing.
    /// </summary>
    private (ApWorld World, AutopilotScenario Autopilot, TripEnd End) TripHomeClimber(Quest quest, int levelInTrip)
    {
        JourneyContext? context = null;
        var end = new TripEnd();
        ApWorld? world = null;
        var timers = new QuestTimers("Winnie");
        var (w, autopilot) = TrophyQuestTests.MakeClimber(
            output,
            tusk: false,
            spec =>
            {
                end.QuestAtHome = AutopilotScenario.Classify(world!.Trip.Vendor.State, world.Ground) == AutopilotPlace.Home;
                return Completes(spec, quest, timers);
            },
            timers,
            prepare: x => x.Prime = c => context = c);
        world = w;
        autopilot.TrophyQuests = [quest];
        NoLearnTrip(w);
        var home = w.Ground.Home;
        var arrival = w.Ground.ArrivalDestination().Location.Position;
        var rig = w.Factory.Script!;
        w.Factory.Script = spec => spec.Kind != StationKinds.Logistics ? rig(spec) : new ScriptedRun(
            spec.Name,
            step =>
            {
                if (step == 0)
                {
                    var fromGround = AutopilotScenario.Classify(w.Trip.Vendor.State, w.Ground) == AutopilotPlace.Ground;
                    w.Trip.Vendor.StandAt(home.LifestoneCell, home.LifestonePoint); // the recall home
                    w.Level(levelInTrip);
                    return fromGround ? null : ScenarioStatus.Succeeded; // a trip begun at home makes no way back and asks nothing
                }

                var answer = context!.Facts.HomeErrandDue?.Invoke(w.Trip.View); // after the buys and the bot, before the way back
                end.Answers.Add(answer);
                if (answer is null)
                {
                    w.Trip.Vendor.StandAt(arrival.CellId, arrival.Local); // the way back
                    end.WalkedBack = true;
                }

                return ScenarioStatus.Succeeded;
            },
            () => "sold=1 bought=1");
        return (w, autopilot, end);
    }

    private static int FirstTrip(ApWorld w) => w.Factory.Made.FindIndex(s => s.Kind == StationKinds.Logistics);

    /// <summary>
    /// <paramref name="from"/> 18: the trip's level-up to 18 brings her into the band. <paramref name="from"/> 19 with the quest's own range 1-40: the band opens at her next level and the range admits her, so it is taken from
    /// home before the walk out (the ruling of 2026-11-25 in docs/autopilot-rules.md; <see cref="AutopilotQuestRule.EarlyTag"/>).
    /// </summary>
    [Theory]
    [InlineData(18, false)]
    [InlineData(19, true)]
    public void An_errand_that_comes_due_while_a_trip_is_home_runs_from_home_before_any_way_out(int from, bool early)
    {
        var quest = Errand(from: from, range: early ? new QuestLevel(1, 40) : null); // she is 17: out of the band until the level-up the trip carries
        var (w, autopilot, end) = TripHomeClimber(quest, levelInTrip: 18);
        w.Run(autopilot, a => a.LadderErrands > 0 && a.State != AutopilotState.Trip, 20000);
        autopilot.RequestStop("test");
        w.Run(autopilot, null, 20000);

        var made = w.Factory.Made.ToList();
        var trip = FirstTrip(w);
        var at = made.FindIndex(s => s.Kind == StationKinds.Quest);
        Assert.True(trip > FirstFight(w) && at > trip, string.Join(",", Kinds(w))); // the fight's trip, then the errand
        Assert.DoesNotContain(made.Skip(trip + 1).Take(at - trip - 1), s => s.Kind is StationKinds.RungChange or StationKinds.DenTravel or StationKinds.RecallHome); // on master: the way back out, then a recall home
        Assert.False(end.WalkedBack);
        Assert.True(end.QuestAtHome, "the errand starts where she stands, at home");
        var named = Assert.Single(end.Answers);
        Assert.Equal($"the ladder errand {Key} is due (from {from} before 30 once) and starts from home: the cycle's check after the trip takes it", named);
        Assert.Contains(w.Lines, l => l.Contains($"the cycle's check at level 18: the ladder errand {Key} is due", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.StartsWith($"autopilot trip: check after the trip's end at home: it named the ladder errand {Key} is due", StringComparison.Ordinal) && l.Contains("the move that begins from home: Trip (", StringComparison.Ordinal) && l.EndsWith("(m6-errand-before-out)", StringComparison.Ordinal));
        Assert.Single(Quests(w));
        Assert.Equal(1, autopilot.LadderErrands);

        // the HUD's story says why she stays in town, in a player's words (docs/session.md section 212)
        var told = Enumerable.Range(0, autopilot.Story.Count).Select(i => autopilot.Story.Back(i).Text).ToList();
        var stays = Assert.Single(told, t => t.StartsWith("Staying in town", StringComparison.Ordinal));
        Assert.Equal($"Staying in town after shopping: the quest {AutopilotPlain.Place(quest.Name)} starts here, so she does it before heading back out.", stays);
        Assert.Null(AutopilotPlain.Jargon(stays));
        var before = told.Where(t => t.StartsWith("Doing ", StringComparison.Ordinal)).ToList();
        if (!early)
        {
            Assert.Empty(before);
            return;
        }

        var said = Assert.Single(before);
        Assert.Equal($"Doing the quest {AutopilotPlain.Place(quest.Name)} before heading out to {AutopilotPlain.Place(w.Ground.Name)}: it opens at level 19, her next, and already lets her in, so one walk out and back is saved.", said);
        Assert.Null(AutopilotPlain.Jargon(said));
        Assert.Contains(w.Lines, l => l.StartsWith($"autopilot quest: key={Key}: check before the walk out to {w.Ground.Key}: level 18, the ladder band from 19 before 30 once, the quest's own range 1-40:", StringComparison.Ordinal) && l.EndsWith($"({AutopilotQuestRule.EarlyTag})", StringComparison.Ordinal));
        var why = AutopilotPlain.QuestWhy(new QuestReason(QuestPurpose.Ladder, BandFrom: 19, BandBefore: 30, Early: true));
        Assert.Equal("To save a walk: it opens at level 19, her next, and she can already take it, so she does it before heading out.", why);
        Assert.Null(AutopilotPlain.Jargon(why));
    }

    [Fact]
    public void With_no_job_due_from_home_the_trip_walks_back_as_before()
    {
        var quest = Errand(from: 19); // the trip's level-up to 18 leaves her out of the band
        var (w, autopilot, end) = TripHomeClimber(quest, levelInTrip: 18);
        w.Run(autopilot, a => a.TripsMade > 0 && a.State == AutopilotState.Fight, 20000);
        autopilot.RequestStop("test");
        w.Run(autopilot, null, 20000);

        Assert.Null(Assert.Single(end.Answers));
        Assert.True(end.WalkedBack);
        Assert.Empty(Quests(w));
        Assert.Contains("den-fight", Kinds(w, FirstTrip(w) + 1)); // back to the fight from the ground
        Assert.DoesNotContain(w.Lines, l => l.Contains("check after the trip's end at home", StringComparison.Ordinal));
        Assert.DoesNotContain(Enumerable.Range(0, autopilot.Story.Count).Select(i => autopilot.Story.Back(i).Text), t => t.StartsWith("Staying in town", StringComparison.Ordinal));
    }

    [Fact]
    public void An_errand_set_aside_is_not_named_at_the_trips_end_and_does_not_run()
    {
        var quest = Errand(from: 18);
        var (w, autopilot, end) = TripHomeClimber(quest, levelInTrip: 18);
        autopilot.QuestFailedForTest(Key, "failed:quest:fetch-test:go:off-place"); // set aside for one buff cycle
        w.Run(autopilot, a => a.TripsMade > 0 && a.State == AutopilotState.Fight, 20000);
        autopilot.RequestStop("test");
        w.Run(autopilot, null, 20000);

        Assert.Null(Assert.Single(end.Answers));
        Assert.True(end.WalkedBack);
        Assert.Empty(Quests(w));
        Assert.Contains(w.Lines, l => l.StartsWith($"autopilot quest: key={Key} due=yes errand=ladder from=none why=set-aside:", StringComparison.Ordinal)); // the cycle's check after the trip reads it set aside
        Assert.Equal(0, autopilot.LadderErrands);
    }
}
