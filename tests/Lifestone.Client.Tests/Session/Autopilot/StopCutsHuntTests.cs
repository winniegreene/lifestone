using System.Numerics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The owner's ruling of 2026-11-23 (docs/autopilot-rules.md, "A stop ends a hunt between kills"): a pending stop request cuts a quest's hunt-until at its next point between kills, keeps what it gathered and goes home; a walk
/// and a non-hunt step still end at their own end. The quest station and its fight are scripted as <c>OrderErrandTripTests</c>' are; the scripted station ends its step by the name the real one gives a cut
/// (<c>hunt-until:cut:&lt;n&gt;/&lt;m&gt;</c>, proved in <c>QuestStationLapseTests</c>).
/// </summary>
public sealed class StopCutsHuntTests(ITestOutputHelper output)
{
    private const string Key = "stop-hunt-test";
    private const uint Mote = 6353;

    private static Quest Hunt() => new()
    {
        Key = Key,
        Name = "A hunt the stop cuts",
        Giver = null,
        Start = new QuestPlace(0xA9B40019, Vector3.Zero, "Holtburg"),
        Steps = [TrophyQuestTests.Step(0, QuestStepKind.HuntUntil, "the motes") with { Item = new QuestThing(Mote, "Pyreal Mote"), Count = 16, Ground = "tusker-lodge" }],
        Done = new QuestDone(null, null, new QuestThing(Mote, "Pyreal Mote")),
        TimerSeconds = null,
        Sources = ["the test's own record"],
        Ladder = new QuestLadder(10, 30, true),
    };

    private sealed class HuntFight(Func<double> now) : IStoppableFight
    {
        public int Kills { get; set; }

        public FightStopReason? StopReason { get; private set; }

        public double AskedAt { get; private set; } = double.NaN;

        public void RequestStop(FightStopReason reason)
        {
            if (StopReason is null)
            {
                (StopReason, AskedAt) = (reason, now());
            }
        }
    }

    /// <summary>
    /// The quest station's run, scripted, on the Lodge (away from home): <paramref name="walkSteps"/> frames of a walk with no fight shown, then the hunt's fight (<paramref name="atFight"/> runs at its first frame). With
    /// <paramref name="hunts"/> false the step is a non-hunt one (a give) that ends well at <paramref name="walkSteps"/>. A fight asked to stop for the hunt cut ends three frames later (its loot in hand), and the step ends
    /// by the cut's name.
    /// </summary>
    private sealed class HuntRun(string name, ApWorld w, HuntFight fight, int walkSteps, bool hunts, Action? atFight) : IStationRun, IStationSubFight, IStationWorking
    {
        private int _cutFrames;
        private bool _cut;

        public int Steps { get; private set; }

        public string Name => name;

        public string Stage => Steps <= walkSteps ? "walk" : "hunt-until";

        public string? Failure => _cut ? "hunt-until:cut:5/16: a stop request cut the fight between kills" : null;

        public double? WhereMaxMetres => null;

        public long Unmatched => 0;

        public bool Ok => !hunts && Steps >= walkSteps;

        public IStoppableFight? SubFight => hunts && Steps > walkSteps && !_cut ? fight : null;

        public double? WorkedAt => w.Now;

        public ScenarioStatus Step(IGameSessionView session, double now)
        {
            var arrival = w.Ground.ArrivalDestination().Location.Position;
            w.Trip.Vendor.StandAt(arrival.CellId, arrival.Local);
            Steps++;
            if (!hunts)
            {
                return Steps >= walkSteps ? ScenarioStatus.Succeeded : ScenarioStatus.Running;
            }

            if (Steps == walkSteps + 1)
            {
                atFight?.Invoke();
            }

            if (fight.StopReason == FightStopReason.HuntCut && ++_cutFrames >= 3)
            {
                _cut = true;
                return ScenarioStatus.Failed;
            }

            return ScenarioStatus.Running;
        }

        public string VerdictFields() => _cut
            ? $"key={Key} from=home steps=0/1 done=no xp=+0 reward_line=0 timer=none ok=no fail=hunt-until:cut:5/16"
            : $"key={Key} from=home steps={(Ok ? "1/1" : "0/1")} done={(Ok ? "yes" : "no")} xp=+0 reward_line=0 timer=none ok={(Ok ? "yes" : "no")} fail=none";
    }

    private static void Hit(ApWorld w) =>
        w.Trip.Vendor.H.R.Bus.Publish(new CombatEvent(CombatEventKind.DefenseHit, "Male Tusker", 4, 5, 0.1, false, 4, false, 0, "Male Tusker grazes your lower arm for 5 points of bludgeoning damage!"));

    private (ApWorld World, AutopilotScenario Autopilot, List<HuntRun> Runs, List<HuntFight> Fights) Climber(int walkSteps, bool hunts, Action<ApWorld>? atFight = null)
    {
        var runs = new List<HuntRun>();
        var fights = new List<HuntFight>();
        ApWorld? world = null;
        var options = new AutopilotOptions { Job = AutopilotJob.LevelUp, StartQuest = Key };
        var (w, _) = TrophyQuestTests.MakeClimber(
            output,
            tusk: false,
            spec =>
            {
                var fight = new HuntFight(() => world!.Now);
                fights.Add(fight);
                var run = new HuntRun(spec.Name, world!, fight, walkSteps, hunts, atFight is null ? null : () => atFight(world!));
                runs.Add(run);
                return run;
            },
            new QuestTimers("Winnie"),
            prepare: x => x.Trip.Own("Pyreal Mote", Mote, 1, 0),
            options: options);
        world = w;
        w.SetHeld(Mote, 5); // the hunt's count so far: five of sixteen
        var autopilot = w.Autopilot(options);
        autopilot.BuffsForTest = new RungBuffRead(static _ => 8, static _ => 4);
        autopilot.TrophyQuests = [Hunt()];
        return (w, autopilot, runs, fights);
    }

    [Fact]
    public void A_stop_request_during_a_hunt_until_lets_the_walk_end_then_cuts_the_hunt_at_the_next_point_between_kills_keeps_what_she_holds_and_goes_home()
    {
        var hitAt = double.NaN;
        var (w, autopilot, runs, fights) = Climber(walkSteps: 10, hunts: true, atFight: x => { hitAt = x.Now; Hit(x); }); // a tusker hits her as the hunt's fight begins
        w.Run(autopilot, a => runs.Count == 1 && a.State == AutopilotState.Trip && runs[0].Steps >= 2, 20000, _ => AnswerWieldsAndModes(w)); // the step's walk to its ground
        autopilot.RequestStop("stop-file");
        var status = w.Run(autopilot, null, 20000, _ => AnswerWieldsAndModes(w));

        Assert.Equal(ScenarioStatus.Succeeded, status);
        Assert.Equal(("request:stop-file", true), (autopilot.StopName, autopilot.Ok));
        Assert.Single(runs); // the hunt was not called again
        Assert.True(runs[0].Steps > 10); // the walk ran to its end: a walk is not cut
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot stop: pending (request:stop-file): the ", StringComparison.Ordinal) && l.Contains("station of the trip state is not cut: she is away from home", StringComparison.Ordinal)); // the walk's hold
        Assert.Equal(FightStopReason.HuntCut, fights[0].StopReason);
        Assert.True(fights[0].AskedAt - hitAt >= HostileWatch.AttackQuietSeconds, $"asked {fights[0].AskedAt - hitAt:0.#} s after the hit"); // not while the attack held her: at the next point between kills
        Assert.Single(w.Lines, l => l.StartsWith("autopilot stop: pending (request:stop-file): check before: the " + Key + " hunt's fight is between kills", StringComparison.Ordinal) && l.Contains("5 of 16 Pyreal Mote held", StringComparison.Ordinal));
        Assert.Single(w.Lines, l => l.StartsWith("autopilot stop: the hunt of Pyreal Mote is cut between kills: 5 of 16 Pyreal Mote held, kept", StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.Contains("failed:quest:" + Key, StringComparison.Ordinal)); // no failure, nothing set aside
        Assert.Contains(w.Lines, l => l.Contains("autopilot: recalling home before the stop (stop=request:stop-file", StringComparison.Ordinal)); // the way home, then the stop
        Assert.Equal(AutopilotPlace.Home, AutopilotScenario.Classify(w.Trip.Vendor.State, w.Ground));
        Assert.Equal(5, GearInventory.CountOf(w.Trip.View.State, [], Mote)); // what the hunt gathered stays in her packs
    }

    [Fact]
    public void A_stop_request_during_a_non_hunt_step_away_from_home_waits_for_its_own_end_then_the_way_home_and_the_stop()
    {
        var (w, autopilot, runs, fights) = Climber(walkSteps: 30, hunts: false);
        w.Run(autopilot, a => runs.Count == 1 && a.State == AutopilotState.Trip && runs[0].Steps >= 2, 20000, _ => AnswerWieldsAndModes(w));
        autopilot.RequestStop("stop-file");
        var status = w.Run(autopilot, null, 20000, _ => AnswerWieldsAndModes(w));

        Assert.Equal(ScenarioStatus.Succeeded, status);
        Assert.Equal("request:stop-file", autopilot.StopName);
        Assert.Equal(30, runs[0].Steps); // the step ended at its own end
        Assert.Single(runs);
        Assert.Null(fights[0].StopReason); // no fight was shown, so none was cut
        Assert.Single(w.Lines, l => l.StartsWith("autopilot stop: pending (request:stop-file): the ", StringComparison.Ordinal) && l.Contains("station of the trip state is not cut: she is away from home", StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.Contains("is cut between kills", StringComparison.Ordinal));
        Assert.Equal(AutopilotPlace.Home, AutopilotScenario.Classify(w.Trip.Vendor.State, w.Ground));
        Assert.Equal(5, GearInventory.CountOf(w.Trip.View.State, [], Mote));
    }
}
