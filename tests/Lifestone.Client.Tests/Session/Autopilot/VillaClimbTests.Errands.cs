using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.ServerTools;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// M6 sprint (docs/session.md section 148): the villa's run memory. A villa step that failed is not called again in the same process run, across the move-on's restart (<c>m6-villa-run-memory</c>; run 10 2026-11-21 UTC: the
/// writ hand-in failed at 07:22:07, the restart came at 08:48:56 with <c>quests_failed=minor-smoldering-stone</c> and no villa step, and the hand-in ran and failed again at 08:52:05). And only a real failure is remembered
/// (<c>m6-villa-real-failures</c>; run 8 2026-11-20 18:47:03 UTC: the stone fetch's own line said <c>done=yes ... ok=yes fail=none</c>, a failed peace check made the verdict false, and the cave was left for the run).
/// </summary>
public sealed partial class VillaClimbTests
{
    private const string HandInStop = "failed:villa:writ-hand-in:agent-unreached";

    /// <summary>Two minor stones and a Crude Lockpick in the pack: the hand-in is the boundary's first step (the climber is under the villa's level 35, so no purchase).</summary>
    private static void StonesHeld(ApWorld w)
    {
        w.Trip.Own("Crude Lockpick", VillaFacts.LockpickWcid, 0x800, 150);
        w.Trip.Own("Minor Smoldering Stone", 6320, 0x800, 0);
        w.Trip.Own("Minor Sparking Stone", 6318, 0x800, 0);
        w.Trip.Vendor.R.Tick();
    }

    /// <summary>The hand-in station fails as runs 8 to 11 did (<c>reason=agent-unreached</c>); the other villa steps keep their script.</summary>
    private static void HandInFails(ApWorld w, List<string> steps, List<double>? at = null)
    {
        var inner = w.Factory.Script;
        w.Factory.Script = spec => spec.Kind == StationKinds.Villa && spec.Arguments[VillaStations.StepArgument] == WritHandInStation.StationName
            ? new ScriptedRun(
                spec.Name,
                _ =>
                {
                    steps.Add(WritHandInStation.StationName);
                    at?.Add(w.Now);
                    return ScenarioStatus.Failed;
                },
                () => "stones_before=2 stones_after=2 writs_before=0 writs_after=0 gives=0 half_pending=no ok=no reason=agent-unreached") { Failure = "writ:agent-unreached: the Agent of the Arcanum was not met in reach" }
            : inner?.Invoke(spec);
    }

    [Fact]
    public void A_villa_step_that_failed_is_handed_over_with_its_time_left_and_the_chain_calls_it_again_only_after_the_buff_cycle()
    {
        var (w, first, steps) = Climber(houseKnown: true);
        StonesHeld(w);
        var at = new List<double>();
        HandInFails(w, steps, at);
        w.Run(first, a => steps.Contains(WritHandInStation.StationName) && a.State == AutopilotState.Fight, 20000);
        first.RequestStop("test");
        w.Run(first, null, 20000);

        var key = SetAsides.VillaKey(WritHandInStation.StationName);
        Assert.Single(steps, s => s == WritHandInStation.StationName);
        Assert.Contains(w.Lines, l => l.StartsWith($"villa: step failed: {HandInStop}, failure 1 of this run; set aside for one buff cycle and weighed again in 45 min; the climb goes on", StringComparison.Ordinal));
        var handed = Assert.Single(first.HandOver.SetAside!); // the move-on's restart
        Assert.Equal((key, HandInStop, 1), (handed.Key, handed.Stop, handed.Failures));
        Assert.InRange(handed.SecondsLeft, 1, SetAsides.CycleSeconds - 1); // the time left, not a fresh cycle
        Assert.Equal(handed, Assert.Single(first.SeatCarry.SetAside!)); // a re-seat
        Assert.Contains("set_aside=villa:writ-hand-in(", first.HandOver.Line(0), StringComparison.Ordinal);

        var second = new AutopilotScenario(new AutopilotOptions { Job = AutopilotJob.LevelUp, TripAfterKills = 1 }, w.Factory, w.Context(), handOver: first.HandOver)
        {
            MinStintSeconds = w.MinStintSeconds,
            MinSaleSeconds = w.MinSaleSeconds,
            BuffsForTest = first.BuffsForTest,
            TrophyQuests = [],
            VillaNowForTest = first.VillaNowForTest,
            VillaMinLevelForTest = first.VillaMinLevelForTest, // the re-seated run keeps the rig's low villa level
        };
        var trips = w.Factory.Made.Count(s => s.Kind == StationKinds.Logistics);
        w.Run(second, a => w.Factory.Made.Count(s => s.Kind == StationKinds.Logistics) > trips && a.State == AutopilotState.Fight, 20000);

        Assert.True(w.Factory.Made.Count(s => s.Kind == StationKinds.Logistics) > trips); // a town trip's boundary came
        Assert.Single(steps, s => s == WritHandInStation.StationName); // not called again inside the cycle (run 10 called it again at 08:52:05)
        Assert.Contains(w.Lines, l => l.StartsWith($"autopilot set-aside: key={key}: failed earlier in this process run, handed over: {HandInStop}, failure 1 of this run; set aside for one buff cycle and weighed again in ", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.StartsWith("villa: weigh writ-hand-in: set-aside: it failed (" + HandInStop, StringComparison.Ordinal));
        Assert.Equal(key, Assert.Single(second.HandOver.SetAside!).Key); // and on down the chain

        w.Run(second, a => at.Count >= 2 || a.StopName is not null, 80000);

        Assert.Null(second.StopName);
        Assert.Equal(2, at.Count); // weighed again once the cycle had passed, by the run the hand-over went to
        Assert.True(at[1] - at[0] >= SetAsides.CycleSeconds, $"called again {at[1] - at[0]:0.0} s after the failure, inside the buff cycle of {SetAsides.CycleSeconds:0} s");
        Assert.Contains(w.Lines, l => l == $"autopilot set-aside: key={key}: one buff cycle ({SetAsides.CycleSeconds:0} s, BuffOptions.OneBuffCycleSeconds) has passed since {HandInStop} (failure 1 of this run): it is weighed again by its own rules");
        Assert.Equal(2, Assert.Single(second.HandOver.SetAside!).Failures); // the second failure counts on
    }

    /// <summary>A re-seat carries the set-aside as the hand-over does, and the seated run takes it at its first tick: the step is refused inside the time left and called again after it.</summary>
    [Fact]
    public void A_villa_step_that_failed_is_carried_by_a_re_seat_refused_inside_its_time_left_and_called_again_after_it()
    {
        var (w, first, steps) = Climber(houseKnown: true);
        StonesHeld(w);
        var at = new List<double>();
        HandInFails(w, steps, at);
        w.Run(first, a => steps.Contains(WritHandInStation.StationName) && a.State == AutopilotState.Fight, 20000);
        var carry = first.SeatCarry;
        var seated = Assert.Single(carry.SetAside!);
        var key = SetAsides.VillaKey(WritHandInStation.StationName);
        Assert.Equal((key, HandInStop, 1), (seated.Key, seated.Stop, seated.Failures));
        Assert.InRange(seated.SecondsLeft, 1, SetAsides.CycleSeconds - 1);
        var taken = w.Now;

        var second = w.Autopilot(new AutopilotOptions { Job = AutopilotJob.LevelUp, TripAfterKills = 1 }, seed: new AutopilotSeed(1, 0) { Seat = carry });
        second.BuffsForTest = first.BuffsForTest;
        second.TrophyQuests = [];
        second.VillaNowForTest = first.VillaNowForTest;
        second.VillaMinLevelForTest = first.VillaMinLevelForTest;
        var trips = w.Factory.Made.Count(s => s.Kind == StationKinds.Logistics);
        w.Run(second, a => w.Factory.Made.Count(s => s.Kind == StationKinds.Logistics) > trips && a.State == AutopilotState.Fight, 20000);

        Assert.True(w.Factory.Made.Count(s => s.Kind == StationKinds.Logistics) > trips); // a town trip's boundary came
        Assert.Single(steps, s => s == WritHandInStation.StationName); // refused inside the time left
        Assert.Single(w.Lines, l => l.StartsWith($"autopilot set-aside: key={key}: failed earlier in this process run, carried by the re-seat: {HandInStop}, failure 1 of this run; set aside for one buff cycle and weighed again in ", StringComparison.Ordinal));
        Assert.Contains(w.Lines.Skip(w.Lines.ToList().FindIndex(l => l.Contains("carried by the re-seat", StringComparison.Ordinal))), l => l.StartsWith("villa: weigh writ-hand-in: set-aside: it failed (" + HandInStop, StringComparison.Ordinal));

        w.Run(second, a => at.Count >= 2 || a.StopName is not null, 80000);

        Assert.Null(second.StopName);
        Assert.Equal(2, at.Count);
        Assert.True(at[1] - taken >= seated.SecondsLeft, $"called again {at[1] - taken:0.0} s after the seat, inside the {seated.SecondsLeft:0.0} s it carried");
        Assert.True(at[1] - at[0] >= SetAsides.CycleSeconds, $"called again {at[1] - at[0]:0.0} s after the failure, inside the buff cycle");
        Assert.Contains(w.Lines, l => l == $"autopilot set-aside: key={key}: one buff cycle ({SetAsides.CycleSeconds:0} s, BuffOptions.OneBuffCycleSeconds) has passed since {HandInStop} (failure 1 of this run): it is weighed again by its own rules");
        Assert.Equal(2, Assert.Single(second.SeatCarry.SetAside!).Failures);
    }

    [Fact]
    public void A_stone_fetch_that_failed_leaves_its_cave_for_one_buff_cycle_and_is_fetched_again_after_it()
    {
        var (w, autopilot, steps) = Climber(houseKnown: true);
        var inner = w.Factory.Script;
        const string Key = "minor-smoldering-stone";
        var at = new List<double>();
        w.Factory.Script = spec =>
        {
            if (spec.Kind != StationKinds.Quest || spec.Arguments[JourneyPlans.QuestArgument] != Key)
            {
                return inner?.Invoke(spec);
            }

            at.Add(w.Now);
            return at.Count == 1
                ? new ScriptedRun(spec.Name, _ => ScenarioStatus.Failed, () => $"key={Key} from=home steps=1/2 done=no xp=+0 reward_line=0 timer=none ok=no fail=pick-up:none") { Failure = "pick-up:none: the stone was not there" }
                : inner?.Invoke(spec);
        };

        w.Run(autopilot, a => (at.Count >= 1 && a.State == AutopilotState.Fight) || a.StopName is not null, 20000);
        Assert.Contains("Could not finish a stone for the villa's writs. Trying again in 45 minutes.", Enumerable.Range(0, autopilot.Story.Count).Select(i => autopilot.Story.Back(i).Text));
        w.Run(autopilot, a => at.Count >= 2 || a.StopName is not null, 80000);

        Assert.Null(autopilot.StopName);
        Assert.Equal(2, at.Count);
        Assert.True(at[1] - at[0] >= SetAsides.CycleSeconds, $"fetched again {at[1] - at[0]:0.0} s after the failure, inside the buff cycle of {SetAsides.CycleSeconds:0} s");
        Assert.Contains("fetch:minor-sparking-stone", steps); // the other cave was fetched meanwhile: nothing waited idle
        var lines = w.Lines.ToList();
        var failed = lines.FindIndex(l => l.StartsWith($"autopilot quest: ladder errand failed: key={Key} stop=failed:quest:{Key}:pick-up:none", StringComparison.Ordinal) && l.Contains("set aside for one buff cycle and weighed again in 45 min", StringComparison.Ordinal));
        var back = lines.FindIndex(l => l.StartsWith($"autopilot set-aside: key={Key}: one buff cycle (", StringComparison.Ordinal) && l.EndsWith("(failure 1 of this run): it is weighed again by its own rules", StringComparison.Ordinal));
        Assert.True(failed >= 0 && back > failed, $"failed={failed} back={back}");
        var story = Enumerable.Range(0, autopilot.Story.Count).Select(i => autopilot.Story.Back(i).Text).ToList();
        Assert.Contains("Trying a stone for the villa's writs again.", story);
    }

    [Fact]
    public void A_fetch_whose_own_done_check_held_is_done_though_a_check_inside_it_failed()
    {
        var (w, autopilot, steps) = Climber(houseKnown: true);
        var inner = w.Factory.Script;
        const string Key = "minor-stinging-stone";
        w.Factory.Script = spec => spec.Kind == StationKinds.Quest && spec.Arguments[JourneyPlans.QuestArgument] == Key
            ? new ScriptedRun(
                spec.Name,
                _ =>
                {
                    steps.Add("fetch:" + Key);
                    w.Quests!.Complete(QuestCatalog.Get(Key), Monday, QuestTimers.HowItem);
                    return ScenarioStatus.Succeeded;
                },
                () => $"key={Key} from=home steps=2/2 done=yes xp=+79007 reward_line=0 timer=saved ok=yes fail=none") { VerdictFails = true } // run 8 18:47:03: the station's line, its verdict false (the peace check)
            : inner?.Invoke(spec);

        w.Run(autopilot, a => a.VillaFetches >= 4 && a.State == AutopilotState.KnownState, 20000);
        autopilot.RequestStop("test");
        w.Run(autopilot, null, 20000);

        Assert.Equal(["fetch:minor-shivering-stone", "fetch:" + Key, "fetch:minor-smoldering-stone"], steps.Where(s => s.StartsWith("fetch:", StringComparison.Ordinal)).Take(3));
        Assert.Contains(w.Lines, l => l.StartsWith($"autopilot quest: key={Key}: check after: the station's own done check held (done=yes timer=saved) and only a check inside a step failed (why=verdict;", StringComparison.Ordinal) && l.EndsWith("(m6-villa-real-failures)", StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.StartsWith("autopilot quest: ladder errand failed: key=" + Key, StringComparison.Ordinal));
        Assert.Equal(4, autopilot.VillaFetches);
        Assert.Null(autopilot.HandOver.SetAside); // the cave is not set aside
    }

    private const string Stinging = "minor-stinging-stone";

    /// <summary>The Stinging Stone's fetch always ends <paramref name="fail"/>; each call's session clock goes in <paramref name="at"/>.</summary>
    private static void StingingFails(ApWorld w, string fail, List<double> at)
    {
        var inner = w.Factory.Script;
        w.Factory.Script = spec => spec.Kind == StationKinds.Quest && spec.Arguments[JourneyPlans.QuestArgument] == Stinging
            ? new ScriptedRun(
                spec.Name,
                _ =>
                {
                    at.Add(w.Now);
                    return ScenarioStatus.Failed;
                },
                () => $"key={Stinging} from=home steps=0/2 done=no xp=+0 reward_line=0 timer=none ok=no fail={fail}") { Failure = fail + ": the hop failed" }
            : inner?.Invoke(spec);
    }

    /// <summary>
    /// Live sprint m6r5 (2026-12-06): the fetch's walk failed at 18:10:20, 19:28:19 and 20:56:49 UTC, each logged "1 of 3": every rung move began a new run and the walk count with it, so the bound never set the cave aside. Now the
    /// move-on's hand-over carries the count: each run of the chain fails one walk, the count goes on, and the fourth sets the cave aside for one buff cycle.
    /// </summary>
    [Fact]
    public void A_fetchs_failed_walks_are_counted_on_down_the_chain_of_runs_and_the_bound_sets_its_cave_aside()
    {
        const string Walk = "go:hop:hop:facility-hub-to-blackmire:no-teleport"; // the live fail= at 18:10:20
        var (w, run, _) = Climber(houseKnown: true);
        var at = new List<double>();
        StingingFails(w, Walk, at);
        for (var n = 1; n <= AutopilotSettings.DefaultTriesBeforeMovingOn + 1; n++)
        {
            w.Run(run, a => at.Count >= n && a.State == AutopilotState.Fight, 20000);
            run.RequestStop("test");
            w.Run(run, null, 20000);
            Assert.Equal(n, at.Count); // one walk failed in each run of the chain
            var handOver = run.HandOver;
            var walks = Assert.Single(handOver.ErrandWalks!);
            Assert.Equal((Stinging, n, $"failed:quest:{Stinging}:{Walk}"), (walks.Key, walks.Fails, walks.Stop));
            Assert.Contains($"errand_walks={Stinging}({n})", handOver.Line(0), StringComparison.Ordinal);
            if (n <= AutopilotSettings.DefaultTriesBeforeMovingOn)
            {
                Assert.Single(w.Lines, l => l.StartsWith($"autopilot quest: key={Stinging}: failed:quest:{Stinging}:{Walk}: a walk step failed ({n} of {AutopilotSettings.DefaultTriesBeforeMovingOn} this run)", StringComparison.Ordinal)); // before: "1 of 3" in every run
                Assert.True(handOver.SetAside?.Any(a => a.Key == Stinging) != true, $"set aside within its tries at run {n}");
            }
            else
            {
                Assert.Equal(Stinging, Assert.Single(handOver.SetAside!).Key); // past the bound: set aside for one buff cycle
                Assert.Contains(w.Lines, l => l.StartsWith($"autopilot quest: ladder errand failed: key={Stinging} stop=failed:quest:{Stinging}:{Walk}", StringComparison.Ordinal) && l.Contains("set aside for one buff cycle", StringComparison.Ordinal));
                break;
            }

            var previous = run;
            run = new AutopilotScenario(new AutopilotOptions { Job = AutopilotJob.LevelUp, TripAfterKills = 1 }, w.Factory, w.Context(), handOver: handOver)
            {
                MinStintSeconds = w.MinStintSeconds,
                MinSaleSeconds = w.MinSaleSeconds,
                BuffsForTest = previous.BuffsForTest,
                TrophyQuests = [],
                VillaNowForTest = previous.VillaNowForTest,
                VillaMinLevelForTest = previous.VillaMinLevelForTest,
            };
        }

        Assert.Contains(w.Lines, l => l.StartsWith($"autopilot quest: key={Stinging}: {AutopilotSettings.DefaultTriesBeforeMovingOn} of {AutopilotSettings.DefaultTriesBeforeMovingOn} walk tries failed earlier in this process run, handed over, the last by failed:quest:{Stinging}:{Walk}: the count goes on", StringComparison.Ordinal));
    }

    /// <summary>A re-seat carries the walk count as the hand-over does, taken at the seated run's first tick.</summary>
    [Fact]
    public void A_re_seat_carries_a_fetchs_failed_walks()
    {
        const string Walk = "go:hop:retreat:hop:recall";
        var (w, first, _) = Climber(houseKnown: true);
        var at = new List<double>();
        StingingFails(w, Walk, at);
        w.Run(first, a => at.Count >= 1 && a.State == AutopilotState.Fight, 20000);
        var carry = first.SeatCarry;
        Assert.Equal((Stinging, 1), (Assert.Single(carry.ErrandWalks!).Key, carry.ErrandWalks![0].Fails));

        var second = w.Autopilot(new AutopilotOptions { Job = AutopilotJob.LevelUp, TripAfterKills = 1 }, seed: new AutopilotSeed(1, 0) { Seat = carry });
        second.BuffsForTest = first.BuffsForTest;
        second.TrophyQuests = [];
        second.VillaNowForTest = first.VillaNowForTest;
        second.VillaMinLevelForTest = first.VillaMinLevelForTest;
        w.Run(second, a => at.Count >= 2 && a.State == AutopilotState.Fight, 20000);
        second.RequestStop("test");
        w.Run(second, null, 20000);

        Assert.Single(w.Lines, l => l.StartsWith($"autopilot quest: key={Stinging}: 1 of {AutopilotSettings.DefaultTriesBeforeMovingOn} walk tries failed earlier in this process run, carried by the re-seat", StringComparison.Ordinal));
        Assert.Single(w.Lines, l => l.Contains($"a walk step failed (2 of {AutopilotSettings.DefaultTriesBeforeMovingOn} this run)", StringComparison.Ordinal));
        Assert.Equal(2, Assert.Single(second.HandOver.ErrandWalks!).Fails);
    }

    /// <summary>
    /// A fetch that stopped on a portal whose quest she does not hold (<c>go:quest-gate:&lt;edge&gt;</c>, the quest station's check before any walk) is no walk try: its cave is set aside at once by name, with the portal's sentence
    /// (before: counted as a walk, callable at every way home).
    /// </summary>
    [Fact]
    public void A_fetch_stopped_by_a_portal_quest_sets_its_cave_aside_at_once_with_the_portals_sentence()
    {
        const string Gate = "go:quest-gate:facility-hub-to-blackmire";
        var (w, autopilot, _) = Climber(houseKnown: true);
        var at = new List<double>();
        StingingFails(w, Gate, at);
        w.Run(autopilot, a => (at.Count >= 1 && a.State == AutopilotState.Fight) || a.StopName is not null, 20000);
        autopilot.RequestStop("test");
        w.Run(autopilot, null, 20000);

        Assert.Single(at);
        Assert.Equal(Stinging, Assert.Single(autopilot.HandOver.SetAside!).Key);
        Assert.Null(autopilot.HandOver.ErrandWalks); // no walk was counted
        Assert.DoesNotContain(w.Lines, l => l.Contains("a walk step failed (", StringComparison.Ordinal));
        Assert.Single(w.Lines, l => l.StartsWith($"autopilot quest: key={Stinging}: failed:quest:{Stinging}:{Gate}: the portal Facility Hub: Blackmire Temple asks the quest fachubblackmireportal_flag, which she does not hold", StringComparison.Ordinal));
        Assert.Contains("Skipped a stone for the villa's writs: the Blackmire Temple portal in the Facility Hub needs a quest she has not done. Trying again once she has done it.", Enumerable.Range(0, autopilot.Story.Count).Select(i => autopilot.Story.Back(i).Text));
        Assert.DoesNotContain(Enumerable.Range(0, autopilot.Story.Count).Select(i => autopilot.Story.Back(i).Text), s => s.StartsWith("Could not finish a stone", StringComparison.Ordinal)); // the portal's sentence, not the plain set-aside's
    }

    private const string GateFlag = "fachubblackmireportal_flag";
    private const string Gate = "go:quest-gate:facility-hub-to-blackmire";

    /// <summary>Answers each <c>@lifestone quest has</c> the autopilot sent: the gate's flag held when <paramref name="held"/> says so; returns how many were asked.</summary>
    private sealed class QuestAnswers(ApWorld w, Func<bool> held)
    {
        private int _answered;

        public int Asked { get; private set; }

        public void Pump()
        {
            var h = w.Trip.Vendor.H;
            var sent = h.Net.ToolRequests();
            for (; _answered < sent.Count; _answered++)
            {
                var text = sent[_answered]!;
                const string Prefix = "@lifestone quest has " + GateFlag + " #";
                if (!text.StartsWith(Prefix, StringComparison.Ordinal))
                {
                    continue;
                }

                Asked++;
                var yes = held();
                var data = new QuestData("has", GateFlag, yes, yes ? 1 : 0, yes, yes ? 1 : 0);
                h.ServerMessage(ToolsWire.Reply(ToolReply.Success(text[Prefix.Length..], ToolVerbs.Quest, data), data.Describe()));
            }
        }
    }

    /// <summary>
    /// Live m6r7b (2026-12-08 18:53 to 2026-12-09 UTC): every town trip picked the Stinging fetch first, the Blackmire Temple portal asked a quest she lacks (ACE Portal.CheckUseRequirements, Portal.cs:246-257), the cave was set aside
    /// for one buff cycle and the next trip an hour later asked it again, so Smoldering and Sparking were never tried and no writ was held after nine cycles. Now a gated cave stands until its quest is seen held, and the same
    /// trip goes on to the next cave. Fails on the old code: the cave is called again after the buff cycle, and the trip ends in the failure's recovery with the other caves unfetched.
    /// </summary>
    [Fact]
    public void A_cave_whose_portal_asks_a_quest_is_passed_by_across_buff_cycles_and_the_same_trip_fetches_the_next_cave()
    {
        var (w, autopilot, steps) = Climber(houseKnown: true);
        var at = new List<double>();
        StingingFails(w, Gate, at);
        var answers = new QuestAnswers(w, () => false);
        w.Run(autopilot, a => { answers.Pump(); return (at.Count >= 1 && steps.Contains("fetch:minor-sparking-stone")) || a.StopName is not null; }, 40000);
        Assert.Null(autopilot.StopName);
        Assert.Contains("Skipped a stone for the villa's writs: the Blackmire Temple portal in the Facility Hub needs a quest she has not done. Trying again once she has done it.", Enumerable.Range(0, autopilot.Story.Count).Select(i => autopilot.Story.Back(i).Text));
        Assert.Equal([LockpickBuyStation.StationName, "fetch:minor-shivering-stone", "fetch:minor-smoldering-stone", "fetch:minor-sparking-stone"], steps.Take(4)); // around the gated Stinging, the other caves of the same trip
        Assert.DoesNotContain(w.Lines, l => l.Contains("recovery after the ladder errand " + Stinging, StringComparison.Ordinal));
        var first = at[0];
        w.Run(autopilot, a => { answers.Pump(); return w.Now - first > (2 * SetAsides.CycleSeconds) || at.Count >= 2 || a.StopName is not null; }, 200000);
        Assert.Null(autopilot.StopName);
        Assert.Single(at); // two buff cycles on, the gated cave was never called again
        Assert.Contains(w.Lines, l => l.StartsWith("villa: ", StringComparison.Ordinal) && l.Contains($"{Stinging} stays passed by this trip", StringComparison.Ordinal));
    }

    /// <summary>The gated cave's quest, once seen held (the server's own <c>quest has</c> at a town trip's boundary), hands the cave back and the next trip fetches it again.</summary>
    [Fact]
    public void A_gated_cave_is_tried_again_once_its_quest_is_seen_held()
    {
        var (w, autopilot, _) = Climber(houseKnown: true);
        var at = new List<double>();
        StingingFails(w, Gate, at);
        var held = false;
        var answers = new QuestAnswers(w, () => held);
        w.Run(autopilot, a => { answers.Pump(); return w.Lines.Any(l => l.Contains($"key={Stinging}: the quest its portal asks is not held", StringComparison.Ordinal)) || a.StopName is not null; }, 120000);
        Assert.Single(at); // still gated: the quest was asked and not held
        Assert.Contains(w.Lines, l => l.Contains($"key={Stinging}: the quest its portal asks is not held", StringComparison.Ordinal));
        held = true;
        w.Run(autopilot, a => { answers.Pump(); return at.Count >= 2 || a.StopName is not null; }, 200000);
        Assert.Null(autopilot.StopName);
        Assert.Equal(2, at.Count);
        Assert.Contains(w.Lines, l => l.Contains($"key={Stinging}: the quest {GateFlag} its portal asks is held (`quest has`)", StringComparison.Ordinal));
    }

    /// <summary>Every walkable cave gated: each is called once, then the run goes on with no villa fetch and no loop.</summary>
    [Fact]
    public void With_every_cave_gated_the_villa_fetches_stop_by_name_and_the_climb_goes_on()
    {
        var (w, autopilot, steps) = Climber(houseKnown: true);
        var calls = new Dictionary<string, int>();
        var inner = w.Factory.Script;
        w.Factory.Script = spec =>
        {
            if (spec.Kind != StationKinds.Quest || !spec.Arguments[JourneyPlans.QuestArgument].StartsWith("minor-", StringComparison.Ordinal))
            {
                return inner?.Invoke(spec);
            }

            var key = spec.Arguments[JourneyPlans.QuestArgument];
            calls[key] = calls.GetValueOrDefault(key) + 1;
            return new ScriptedRun(spec.Name, _ => ScenarioStatus.Failed, () => $"key={key} from=home steps=0/2 done=no xp=+0 reward_line=0 timer=none ok=no fail={Gate}") { Failure = Gate + ": the portal asks a quest" };
        };
        var answers = new QuestAnswers(w, () => false);
        w.Run(autopilot, a => { answers.Pump(); return calls.Count >= 4 && w.Now > 3 * SetAsides.CycleSeconds || a.StopName is not null; }, 300000);
        Assert.Null(autopilot.StopName);
        Assert.Equal(4, calls.Count);
        Assert.All(calls.Values, n => Assert.Equal(1, n));
        Assert.DoesNotContain("fetch:", string.Join(',', steps));
        Assert.True(w.Lines.Any(l => l.StartsWith("villa: weigh writ-fetch: no-cave:", StringComparison.Ordinal) && l.Contains("every walkable writ cave is set aside", StringComparison.Ordinal)), "no named stop line");
    }
}
