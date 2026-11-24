using System.Numerics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Net.Messages;
using Lifestone.Net.Session;
using Lifestone.Net.Types;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// M7 slice S3, the review's scenarios #2, #3 and #4: the trip an errand owes and the sale's call an errand waits on, over the scripted climber of <see cref="TrophyQuestTests"/> (the level up job on the Lodge, the cycle's check on).
/// <list type="bullet">
/// <item><b>The ordinary climb (no order in hand).</b> A death in a trophy's turn-in on the fight's trip: the trip the fight stopped for is made before the cycle's ladder errand, which takes the next cycle (before, the cycle's check
/// ran the errand first and its end dropped the owed trip unmade). A drop in that turn-in: the errand is cut at the drop, so the reconnect audit's trip is never read as the errand's end and every trip after the drop counts.</item>
/// <item><b>A quest order whose sale before its errand a death cut.</b> The cut sale is made again and the order's errand runs before the cycle's ladder errand; and where another errand does run first (the way home from
/// elsewhere), the order's sale call is dropped by name where it is lost: <c>sale:lost</c> when that errand's end leaves no trip owed, <c>sale:replaced</c> when that errand's own sale takes the one call.</item>
/// </list>
/// </summary>
public sealed class ErrandOwedTripTests(ITestOutputHelper output)
{
    private const string Lodge = "tusker-lodge";
    private const string TuskKey = "tusk-female";
    private const string ErrandKey = "owed-trip-errand";
    private const string OrderKey = "order-sale-test";
    private const uint Shoushi = 0xDA55001D; // the travel file's place shoushi: neither the ground nor home
    private static readonly DateTimeOffset Now = new(2026, 11, 9, 14, 0, 0, TimeSpan.Zero);

    private static uint Holtburg => GroundCatalog.Get("tusker-burrow").Home.LifestoneCell;

    /// <summary>A ladder errand from Holtburg in the climber's band (10 to before 30), once; with <paramref name="hunt"/> its step hunts an item, so the room check reads her pack for it.</summary>
    private static Quest LadderErrand(bool hunt = false) => new()
    {
        Key = ErrandKey,
        Name = "A ladder errand",
        Giver = null,
        Start = new QuestPlace(Holtburg, Vector3.Zero, "the errand's start"),
        Steps = hunt
            ? [TrophyQuestTests.Step(0, QuestStepKind.HuntUntil, "the motes") with { Item = new QuestThing(6353, "Pyreal Mote"), Count = 16, Ground = Lodge }]
            : [TrophyQuestTests.Step(0, QuestStepKind.Go, "go to the giver") with { Place = new QuestPlace(Holtburg, Vector3.Zero, "the errand's start") }],
        Done = new QuestDone(null, "Thank you.", null),
        TimerSeconds = null,
        Sources = ["the test's own record"],
        Ladder = new QuestLadder(10, 30, true),
    };

    /// <summary>The order's quest: the tusk file's shape on another ground (no trophy of the Lodge's), with no ladder band; its hunt gains an item, so with no free slot its sale goes first.</summary>
    private static Quest OrderQuest() => TrophyQuestTests.TuskFemale() with { Key = OrderKey };

    private static string Fields(string key, bool done, string fail) =>
        $"key={key} from=home steps={(done ? 1 : 0)}/1 done={(done ? "yes" : "no")} xp=+{(done ? 100 : 0)} reward_line={(done ? 100 : 0)} timer={(done ? "saved" : "none")} ok={(done ? "yes" : "no")} fail={fail}";

    /// <summary>The errand ends well and records its completion, as the real station does.</summary>
    private static ScriptedRun Completes(StationSpec spec, Quest quest, QuestTimers timers) => new(spec.Name, _ =>
    {
        timers.Complete(quest, Now, QuestTimers.HowReply);
        return ScenarioStatus.Succeeded;
    }, () => Fields(quest.Key, done: true, "none"));

    private static ScriptedRun Fails(StationSpec spec) => new(spec.Name, _ => ScenarioStatus.Failed, () => Fields(spec.Arguments[JourneyPlans.QuestArgument], done: false, "give:no-answer")) { Failure = "give:no-answer" };

    private static string KeyOf(StationSpec spec) => spec.Arguments[JourneyPlans.QuestArgument];

    private static void Died(ApWorld w, string text) => w.Trip.Vendor.H.R.Bus.Publish(new PlayerDied(text, 0, DeathNoticeSource.VictimNotification));

    private static bool IsRoom(StationSpec spec) => ReferenceEquals(spec, AutopilotScenario.ErrandRoomTripSpec);

    /// <summary>The quest stations' keys made from <paramref name="from"/> on, in order.</summary>
    private static string[] QuestsFrom(ApWorld w, int from) => [.. w.Factory.Made.Skip(from).Where(s => s.Kind == StationKinds.Quest).Select(KeyOf)];

    private static int FirstDeath(ApWorld w) => w.Factory.Made.FindIndex(s => s.Kind == StationKinds.Death);

    // ------------------------------------------------------------------------------------------------ the ordinary climb (no order in hand)

    [Fact]
    public void After_a_death_in_a_turn_in_on_the_fights_trip_the_owed_trip_is_made_before_the_cycles_ladder_errand()
    {
        ApWorld? world = null;
        var timers = new QuestTimers("Winnie");
        var errand = LadderErrand();
        var (w, autopilot) = TrophyQuestTests.MakeClimber(output, tusk: true, spec => KeyOf(spec) == TuskKey
            ? new ScriptedRun(spec.Name, step =>
            {
                if (step == 0)
                {
                    Died(world!, "You have been slain at the turn-in!");
                }

                return null; // the death drops it
            }, () => Fields(TuskKey, done: false, "none"))
            : Completes(spec, errand, timers), timers);
        world = w;
        // M6 sprint (m6-errand-first-check, docs/session.md section 195): the run's first check asks the ladder errands too, so the errand joins the list only once the fight runs (LadderErrandTests.DueInTheFight's shape);
        // the trophy goes first on the fight's trip; the ladder errand, never started, is due at the cycle's check after the death
        autopilot.TrophyQuests = [TrophyQuestTests.TuskFemale(ground: Lodge)];
        w.Run(autopilot, a => a.State == AutopilotState.Fight && a.CurrentRun is IStoppableFight, 20000);
        autopilot.TrophyQuests = [TrophyQuestTests.TuskFemale(ground: Lodge), errand];

        w.Run(autopilot, a => a.LadderErrands > 0 || a.StopName is not null, 30000);

        var death = FirstDeath(w);
        Assert.True(death > 0, string.Join(",", Kinds(w)));
        Assert.Equal(TuskKey, KeyOf(w.Factory.Made[death - 1])); // the death was the turn-in's
        var after = Kinds(w, death + 1);
        var trip = Array.IndexOf(after, "logistics");
        var quest = Array.IndexOf(after, "quest");
        Assert.True(trip >= 0 && quest > trip, string.Join(",", Kinds(w))); // the trip the fight stopped for, then the ladder errand (before: the errand, and the trip never made)
        Assert.Equal([ErrandKey], QuestsFrom(w, death));
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot quest: the errand tusk-female was cut: it is not run again this trip (a death dropped its station; the trip the fight stopped for is still made after the death", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot quest: the cycle's check at level 17 asks no ladder errand in cycle ", StringComparison.Ordinal) && l.Contains(": a trip is owed, and it goes first; the next cycle's check asks again (m7-errand-owed-trip)", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot trip: the trip was cut: the logistics station runs again (by its counters)", StringComparison.Ordinal)); // the counters' trip the fight stopped for, by its own flag
        Assert.Equal(1, autopilot.LadderErrands);
        Assert.Null(autopilot.StopName);
    }

    /// <summary>The host's double (as <c>OrderQuestStrandTests</c>' own): a reconnect leaves the world; the login walks back into it after a few steps, and <paramref name="relogged"/> gives back what a login gives her.</summary>
    private sealed class Host(ApWorld w, Action relogged) : IAutopilotSession
    {
        private int _steps;

        public string? LoginFailure => null;

        public void Reconnect()
        {
            _steps = 0;
            w.LeaveWorld();
        }

        public ScenarioStatus StepLogin(double now)
        {
            if (++_steps < 4)
            {
                return ScenarioStatus.Running;
            }

            w.Trip.Vendor.H.Phase(SessionPhase.Idle, SessionPhase.InWorld);
            w.Relogin();
            relogged();
            return ScenarioStatus.Succeeded;
        }
    }

    /// <summary>What the login gives the climber back that the rig's relogin does not: her level, her wielded caster and her spare, the gate's skill and the gates' lines in her book (as <see cref="TrophyQuestTests.MakeClimber"/> set them).</summary>
    private static void ClimberAgain(ApWorld w)
    {
        w.Level(17);
        var wielded = w.Trip.Own("Wand", 31336, 0x8000, 100);
        w.Trip.Vendor.R.Server((p, s) => Lifestone.Tests.Shared.Net.AceM3Writers.WieldObject(p, s, wielded, 0x01000000));
        w.Trip.Vendor.R.Tick();
        w.Trip.Own("Spare Wand", 31336, 0x8000, 100);
        var self = w.Trip.Vendor.State.Self;
        self.Qualities.Skills[MageTemplate.ItemEnchantment] = new SkillDesc(MageTemplate.ItemEnchantment, 21, 1, 2u, 0, 0u, 0, 0);
        self.Spellbook.IsKnown = true;
        foreach (var line in LadderLoader.WarMage.Gates.SelectMany(g => g.Lines))
        {
            self.Spellbook.Learn(RungGateRule.LineOf(BuffProfiles.Climber, line.Line).Spells[line.Level - 1].Id);
        }
    }

    [Fact]
    public void A_drop_in_a_turn_in_on_the_fights_trip_cuts_the_errand_and_every_trip_after_the_reconnect_counts_as_a_trip()
    {
        var ground = GroundCatalog.Get(Lodge);
        ApWorld? world = null;
        var dropped = false;
        var (w, climber) = TrophyQuestTests.MakeClimber(
            output,
            tusk: true,
            spec => new ScriptedRun(spec.Name, _ =>
            {
                if (!dropped)
                {
                    dropped = true;
                    world!.Drop(); // the session drops with the turn-in in flight
                }

                return null;
            }, () => Fields(TuskKey, done: false, "none")),
            prepare: x => x.HeldAfterRelogin = l => ground.IsCarried(l.Wcid) ? l.Keep : Math.Max(l.StopUnder, l.TripUnder - 1)); // the login after the drop delivers supply lines under their trip line
        world = w;
        var autopilot = w.Autopilot(new AutopilotOptions { Job = AutopilotJob.LevelUp, TripAfterKills = 1 }, null, new Host(w, () => ClimberAgain(w)));
        autopilot.BuffsForTest = climber.BuffsForTest;
        autopilot.TrophyQuests = climber.TrophyQuests;

        w.Run(autopilot, a => dropped || a.StopName is not null, 20000);
        Assert.True(dropped, $"stop {autopilot.StopName}: {string.Join(",", Kinds(w))}");
        var from = w.Factory.Made.Count;
        var linesAt = w.Lines.Count();
        var trips = autopilot.TripsMade;

        w.Run(autopilot, a => (a.State == AutopilotState.Fight && w.Factory.Made.Skip(from).Any(s => s.Kind == StationKinds.Logistics)) || a.StopName is not null, 30000);

        var after = w.Lines.Skip(linesAt).ToList();
        Assert.Contains(after, l => l.StartsWith("reconnect: try 1 of", StringComparison.Ordinal) && l.Contains(" ok: back in the world", StringComparison.Ordinal));
        Assert.DoesNotContain(after, l => l.StartsWith("autopilot quest: ended key=tusk-female", StringComparison.Ordinal)); // no trip is read as the errand's end (before: the audit's supply trip was, then the trip the fight stopped for followed it)
        var made = w.Factory.Made.Skip(from).Count(s => s.Kind == StationKinds.Logistics);
        Assert.True(made >= 1, string.Join(",", Kinds(w, from)));
        Assert.Equal(trips + made, autopilot.TripsMade); // every trip made after the drop is counted as the trip it is
        Assert.Contains(after, l => l.StartsWith("autopilot quest: the errand tusk-female was cut: it is not run again this trip (the session dropped with its station in flight; the trip the fight stopped for is still made after the reconnect", StringComparison.Ordinal));
        Assert.Equal(1, w.Factory.Made.Count(s => s.Kind == StationKinds.Quest));
        Assert.Null(autopilot.StopName);
    }

    // ------------------------------------------------------------------------------------------------ a quest order whose sale a death cut

    /// <summary>
    /// The climber with a quest order taken after a kill (so the room check is not the check after a sale): its errand's sale goes first (no free slot), and that sale dies at its first step. The ladder errand joins the run's quests
    /// once the sale is under way (due, never started). <paramref name="respawn"/>, when given, is where the death station stands her (else the rig's: the Lodge's arrival).
    /// </summary>
    private (ApWorld World, AutopilotScenario Autopilot, ScenarioOrder Order, int DeathAt) SaleCutByDeath(Quest errand, (uint Cell, Vector3 At)? respawn = null)
    {
        ApWorld? world = null;
        var timers = new QuestTimers("Winnie");
        var (w, autopilot) = TrophyQuestTests.MakeClimber(output, tusk: false, spec => KeyOf(spec) == OrderKey ? Fails(spec) : Completes(spec, errand, timers), timers, options: new AutopilotOptions { Job = AutopilotJob.LevelUp }); // no forced trip: after the counters' trip the trip loop's guard holds the next, so a kill comes before the order
        world = w;
        autopilot.TrophyQuests = [OrderQuest()];
        autopilot.FreeSlotsForTest = 0;
        var script = w.Factory.Script!;
        var roomDied = false;
        w.Factory.Script = spec =>
        {
            if (IsRoom(spec) && !roomDied)
            {
                roomDied = true;
                return new ScriptedRun(spec.Name, step =>
                {
                    if (step == 0)
                    {
                        Died(world!, "You have been slain on the way to the vendor!"); // mid-trip: the sale is cut, never ended
                    }

                    return null;
                }, () => "sold=0 bought=0");
            }

            if (spec.Kind == StationKinds.Death && respawn is { } at)
            {
                return new ScriptedRun(spec.Name, _ =>
                {
                    world!.Trip.Vendor.StandAt(at.Cell, at.At);
                    return ScenarioStatus.Succeeded;
                }, () => "deaths=1 corpse_recovered=yes route=recall rebuffed=yes rebuffed_pretrip=no relines=2");
            }

            return script(spec);
        };

        w.Run(autopilot, a => (a.State == AutopilotState.Fight && w.Factory.Fights.Count >= 2 && w.Factory.Fights[^1].Kills >= 1) || a.StopName is not null, 30000); // the counters' trip is made (it stopped the first fight), and a kill since it
        Assert.True(autopilot.StopName is null && w.Factory.Fights.Count >= 2, $"stop {autopilot.StopName}: {string.Join(",", Kinds(w))}");
        var order = new ScenarioOrder("o-1", ScenarioOrderKind.Quest, OrderKey);
        Assert.Null(autopilot.AskOrder(order));

        w.Run(autopilot, a => w.Factory.Made.Any(IsRoom) || order.Ended || a.StopName is not null, 20000);
        Assert.True(w.Factory.Made.Any(IsRoom), $"order {order.State} {order.Outcome}: {string.Join(",", Kinds(w))}");
        Assert.Equal((ScenarioOrderState.Taken, "known-state"), (order.State, order.TakenAt)); // taken at home after the lull's way home; its sale runs
        autopilot.TrophyQuests = [OrderQuest(), errand];

        w.Run(autopilot, a => FirstDeath(w) >= 0 || order.Ended || a.StopName is not null, 20000);
        var death = FirstDeath(w);
        Assert.True(death >= 0, string.Join(",", Kinds(w)));
        return (w, autopilot, order, death);
    }

    [Fact]
    public void A_quest_orders_sale_cut_by_a_death_is_made_again_and_its_errand_runs_before_the_cycles_ladder_errand()
    {
        var (w, autopilot, order, death) = SaleCutByDeath(LadderErrand());
        Assert.Equal(ScenarioOrderState.Taken, order.State);

        w.Run(autopilot, a => order.Ended || a.StopName is not null, 30000);

        Assert.Equal((ScenarioOrderState.Failed, $"failed:quest:{OrderKey}:give:no-answer"), (order.State, order.Outcome)); // the errand's own end, on the order's road
        Assert.Equal(OrderKey, QuestsFrom(w, death).First()); // the order's errand first (before: the cycle's ladder errand, and the cut sale never made again)
        var after = Kinds(w, death + 1);
        Assert.True(Array.IndexOf(after, "logistics") is var trip && trip >= 0 && trip < Array.IndexOf(after, "quest"), string.Join(",", Kinds(w)));
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot quest: the cycle's check at level 17 asks no ladder errand in cycle ", StringComparison.Ordinal) && l.Contains($": a trip is owed for the errand {OrderKey}, and it goes first", StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.Contains($"failed:quest:{OrderKey}:sale:", StringComparison.Ordinal));
        Assert.Null(autopilot.StopName);
    }

    [Theory]
    [InlineData(false, "lost")]
    [InlineData(true, "replaced")]
    public void A_quest_orders_sale_call_that_another_errand_takes_or_leaves_unowed_ends_the_order_by_name_where_it_is_lost(bool errandSells, string token)
    {
        var (w, autopilot, order, death) = SaleCutByDeath(LadderErrand(hunt: errandSells), (Shoushi, new Vector3(100, 100, 0))); // she stands up elsewhere: the way home from there asks the ladder errand first
        Assert.Equal(ScenarioOrderState.Taken, order.State);

        w.Run(autopilot, a => order.Ended || a.StopName is not null, 30000);

        Assert.Equal((ScenarioOrderState.Failed, $"failed:quest:{OrderKey}:sale:{token}"), (order.State, order.Outcome));
        Assert.Contains(w.Lines, l => l.StartsWith($"autopilot quest: key={OrderKey}: errand room: the sale trip {(errandSells ? $"was replaced by the sale before the errand {ErrandKey} (one sale's call at a time)" : $"is lost (the errand {ErrandKey} ended and no trip is owed for the sale any more)")}: the errand is not started by it", StringComparison.Ordinal));
        Assert.DoesNotContain(OrderKey, QuestsFrom(w, death)); // its errand never ran after the sale was lost
        Assert.Null(autopilot.AskOrder(new ScenarioOrder("o-2", ScenarioOrderKind.Rebuff))); // not busy: the order is not left taken
        Assert.Null(autopilot.StopName);
    }
}
