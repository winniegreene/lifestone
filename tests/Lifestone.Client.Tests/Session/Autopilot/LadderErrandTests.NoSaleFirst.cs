using System.Numerics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Tests.Shared.Net;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// An errand starts straight, and passes the town stop on its way (docs/autopilot-rules.md, "Errands do not wait for a sale"): an errand called with the pack over every line and no free slot is neither held for a sale nor sent to one
/// first, and an errand from home called on a ground goes home by the autopilot's way home first, so the town stop's sale (or the trip's) comes before it heads out. Proved over the scripted ACE through the callers: a ladder errand at
/// the fight's way home and at the cycle's check on the ground, a kill task's talk at the fight's way home, a start quest on the ground and a ladder errand from elsewhere or at home, which her way on does not send home.
/// </summary>
public sealed partial class LadderErrandTests
{
    private const uint Mote = 6353;

    /// <summary>A ladder errand whose steps gain items: a walk, a hunt-until of 16 motes, then 8 combines (the Atlan wand's shape).</summary>
    private static Quest HuntErrand() => Errand() with
    {
        Steps =
        [
            TrophyQuestTests.Step(0, QuestStepKind.Go, "go to the giver") with { Place = new QuestPlace(Holtburg, Vector3.Zero, "the errand's start") },
            TrophyQuestTests.Step(1, QuestStepKind.HuntUntil, "16 motes") with { Item = new QuestThing(Mote, "Pyreal Mote"), Count = 16, Ground = "crater-caves" },
            TrophyQuestTests.Step(2, QuestStepKind.Combine, "16 motes to 8 slivers") with { Item = new QuestThing(Mote, "Pyreal Mote"), Count = 8, Expect = new QuestExpect(null, null, new QuestThing(6355, "Pyreal Sliver")) },
        ],
    };

    /// <summary>Every scrivener's line in her book, so the start audit makes no learn trip.</summary>
    private static void NoLearnTrip(ApWorld w)
    {
        foreach (var spell in ScrivenerCatalog.Default.Spells)
        {
            w.Trip.Vendor.State.Self.Spellbook.Learn(spell.SpellId);
        }
    }

    /// <summary>The pack over every line: Strength 122 (capacity 18,300) under twice that burden, and every main-pack slot taken.</summary>
    private static void Laden(ApWorld w)
    {
        var vendor = w.Trip.Vendor;
        vendor.R.Raw(AceWireWriters.PrivateUpdateAttribute(1, 1, 0, 122, 0));
        vendor.R.PrivateInt(PlayerInventory.EncumbranceProperty, 40_000);
        for (var i = 0; PackView.MainPackFree(vendor.State) > 0 && i < 200; i++)
        {
            w.Trip.Own("Loot " + i, 1, VendorRig.MiscType, 10);
        }

        var load = LootContext.Of(vendor.State);
        Assert.Equal(0, PackView.MainPackFree(vendor.State));
        Assert.True(load.Capacity > 0 && load.Burden > 2 * load.Capacity, $"burden {load.Burden} of {load.Capacity}");
    }

    /// <summary>No sale of its own ran for the errand: no trip right before it, and no line of a room or sale check.</summary>
    private static void AssertStraight(ApWorld w, int at)
    {
        Assert.True(at == 0 || Kinds(w)[at - 1] != "logistics", string.Join(",", Kinds(w)));
        AssertNoSaleCheck(w);
    }

    private static void AssertNoSaleCheck(ApWorld w) =>
        Assert.DoesNotContain(w.Lines, l => l.Contains("errand room", StringComparison.Ordinal) || l.Contains("errand-room", StringComparison.Ordinal) || l.Contains("m6-errand-after-sale", StringComparison.Ordinal) || l.Contains("the sale first", StringComparison.Ordinal));

    /// <summary>The fight's trip first, then the errand from home: nothing between the fight and the trip, and the trip before the errand. Returns the errand's index.</summary>
    internal static int AssertTripThenErrand(ApWorld w)
    {
        var kinds = Kinds(w);
        var at = Array.IndexOf(kinds, "quest");
        var trip = at < 0 ? -1 : Array.LastIndexOf(kinds, "logistics", at);
        Assert.True(trip > 0 && trip < at, string.Join(",", kinds));
        Assert.Equal("den-fight", kinds[trip - 1]); // the trip the fight stopped for is her way home
        return at;
    }

    /// <summary>The fight's trip as the real one ends for an errand that waits for it: it sells the <paramref name="gems"/> she carries and she stands at home.</summary>
    internal static void TripSellsAndEndsAtHome(ApWorld w, List<uint> gems)
    {
        var prior = w.Factory.Script!;
        w.Factory.Script = spec => spec.Kind == StationKinds.Logistics
            ? new ScriptedRun(spec.Name, _ =>
            {
                foreach (var gem in gems)
                {
                    w.Trip.Vendor.Remove(gem);
                }

                w.Trip.Vendor.StandAt(w.Ground.Home.LifestoneCell, w.Ground.Home.LifestonePoint);
                return ScenarioStatus.Succeeded;
            }, () => $"sold={gems.Count} bought=0")
            : prior(spec);
    }

    private static int Held(ApWorld w, List<uint> gems) => gems.Count(g => w.Trip.Vendor.State.Self.Inventory.Contains(g));

    [Fact]
    public void A_ladder_errand_called_at_the_fights_way_home_with_the_pack_over_every_line_waits_for_that_trip_and_starts_from_home_after_it()
    {
        var quest = HuntErrand();
        QuestTimers? timers = null;
        var (w, autopilot, t) = DueInTheFight(quest, (spec, _) => Completes(spec, quest, timers!));
        timers = t;
        Laden(w);
        TripSellsAndEndsAtHome(w, []);
        w.Run(autopilot, a => a.LadderErrands > 0 && a.State == AutopilotState.KnownState, 20000);
        autopilot.RequestStop("test");
        w.Run(autopilot, null, 20000);

        AssertTripThenErrand(w); // the sale is the trip's: no sale of its own before the errand
        AssertNoSaleCheck(w);
        Assert.Single(Quests(w));
        Assert.Equal(1, autopilot.LadderErrands);
        Assert.Equal(1, t.Get(Key)!.Completions);
    }

    [Fact]
    public void A_ladder_errand_from_elsewhere_with_the_pack_over_every_line_starts_at_once()
    {
        var quest = HuntErrand();
        ApWorld? world = null;
        QuestTimers? timers = null;
        var (w, autopilot, t) = Climber(quest, (spec, _) => Completes(spec, quest, timers!, () => world!.Trip.Vendor.StandAt(world.Ground.Home.LifestoneCell, world.Ground.Home.LifestonePoint)));
        (world, timers) = (w, t);
        NoLearnTrip(w);
        Laden(w);
        w.Trip.Vendor.StandAt(Shoushi, new Vector3(100, 100, 0)); // a travel place, neither the ground nor home: the errand from home is asked on the way home
        w.Run(autopilot, a => a.LadderErrands > 0 && a.State != AutopilotState.Trip, 20000);

        var kinds = Kinds(w);
        var at = Array.IndexOf(kinds, "quest");
        Assert.True(at >= 0, string.Join(",", kinds));
        AssertStraight(w, at); // the first thing she did
        Assert.Single(Quests(w));
        Assert.Equal(1, autopilot.LadderErrands);
    }

    [Fact]
    public void A_start_quest_called_on_the_ground_with_the_pack_over_every_line_goes_home_first_and_starts_from_home()
    {
        var quest = HuntErrand();
        var timers = new QuestTimers("Winnie");
        var (w, autopilot) = TrophyQuestTests.MakeClimber(output, tusk: false, spec => Completes(spec, quest, timers), timers, options: new AutopilotOptions { Job = AutopilotJob.LevelUp, StartQuest = Key });
        autopilot.TrophyQuests = [quest];
        NoLearnTrip(w);
        Laden(w);
        w.Run(autopilot, a => a.LadderErrands > 0 && a.State == AutopilotState.Fight, 20000);
        autopilot.RequestStop("test");
        w.Run(autopilot, null, 20000);

        var kinds = Kinds(w);
        var at = Array.IndexOf(kinds, "quest");
        Assert.True(at >= 0, string.Join(",", kinds));
        AssertStraight(w, at);
        Assert.Contains(kinds.Take(at), k => k is "recall-home" or "rung-change"); // the autopilot's way home, not the quest station's own first leg
        Assert.DoesNotContain("den-fight", kinds.Take(at)); // the errand first, then the fight
        Assert.Single(Quests(w));
        Assert.Equal(1, autopilot.LadderErrands);
    }

    /// <summary>The Tusker Guard Kill Task on the Lodge, for any level: the talk that arms it is the errand; its band and its ground are the test's own, so no gate holds the arm.</summary>
    private static LadderKillTask LodgeKillTask()
    {
        var guard = QuestCatalog.Get("tusker-guard-kill-task");
        return new LadderKillTask(guard with { Level = null, Steps = [.. guard.Steps.Select(st => st.Kind == QuestStepKind.Kill ? st with { Ground = Lodge } : st)] });
    }

    [Fact]
    public void A_kill_tasks_talk_called_at_the_fights_way_home_with_the_pack_over_every_line_waits_for_that_trip_and_starts_from_home_after_it()
    {
        const string Start = "If you wish to do the same you must first go out and experience combat with these creatures. Return to me after you have killed 500 Tusker Guards and I will reward you.";
        var task = LodgeKillTask();
        ApWorld? world = null;
        var (w, autopilot) = TrophyQuestTests.MakeClimber(
            output,
            tusk: false,
            spec => new ScriptedRun(spec.Name, step =>
            {
                if (step == 0)
                {
                    world!.Trip.Vendor.R.Raw(AceWireWriters.ServerMessage(Start, 0)); // the giver's start: the server armed the counter
                    world.Trip.Vendor.StandAt(world.Ground.Home.LifestoneCell, world.Ground.Home.LifestonePoint);
                }

                return step >= 3 ? ScenarioStatus.Succeeded : null;
            }, () => $"key={spec.Arguments[JourneyPlans.QuestArgument]} from=home steps=2/5 done=partial xp=+0 reward_line=0 timer=none ok=yes fail=none steps=0-1"),
            options: new AutopilotOptions { Job = AutopilotJob.LevelUp, TripAfterKills = 1, QuestSelection = LadderQuestSelection.Parse(task.Key, QuestCatalog.All, out _), KillTasks = [task] });
        world = w;
        autopilot.TrophyQuests = [];
        NoLearnTrip(w);
        Laden(w);
        w.Run(autopilot, a => task.Phase == KillTaskPhase.Armed && a.State != AutopilotState.Trip, 30000);
        autopilot.RequestStop("test");
        w.Run(autopilot, null, 20000);

        AssertTripThenErrand(w); // the trip the fight stopped for is her way home: the talk starts from home after it
        AssertNoSaleCheck(w);
        Assert.Equal("0-1", Assert.Single(Quests(w)).Arguments[JourneyPlans.StepsArgument]); // the arm
        Assert.Equal(KillTaskPhase.Armed, task.Phase);
    }

    [Fact]
    public void The_town_stops_sale_sells_at_the_errands_pass_through_home_after_the_errand_started_with_the_loot_in_her_pack()
    {
        var quest = Errand();
        ApWorld? world = null;
        QuestTimers? timers = null;
        var (w, autopilot, t) = Climber(quest, (spec, _) => Completes(spec, quest, timers!, () => world!.Trip.Vendor.StandAt(world.Ground.Home.LifestoneCell, world.Ground.Home.LifestonePoint))); // the errand ends in town
        (world, timers) = (w, t);
        NoLearnTrip(w);
        var gems = AutopilotTownSaleTests.SaleGems(w, 0x8F7F1000); // five gems only Monyra the Jeweler of Holtburg buys, at 82% of her capacity
        w.Trip.Vendor.StandAt(Shoushi, new Vector3(100, 100, 0));
        w.Run(autopilot, a => w.Lines.Any(l => l.StartsWith("town sale: check after: ", StringComparison.Ordinal)) || a.StopName is not null, 20000);
        autopilot.RequestStop("test");
        w.Run(autopilot, null, 20000);

        var kinds = Kinds(w);
        var errand = Array.IndexOf(kinds, "quest");
        var sale = Array.IndexOf(kinds, "town-sale");
        Assert.True(errand >= 0 && sale > errand, string.Join(",", kinds)); // the errand started with the gems held; the stop at home sold them after it
        AssertStraight(w, errand);
        Assert.Equal(0, gems.Count(g => w.Trip.Vendor.State.Self.Inventory.Contains(g)));
        Assert.Contains(w.Lines, l => l.StartsWith("town sale: check after: sold=5 ", StringComparison.Ordinal));
        Assert.Equal(1, autopilot.LadderErrands);
    }

    [Fact]
    public void A_ladder_errand_called_by_the_cycles_check_on_the_ground_sells_at_the_town_stop_before_it_heads_out()
    {
        var quest = Errand();
        ApWorld? world = null;
        QuestTimers? timers = null;
        var gems = new List<uint>();
        var held = -1;
        var (w, autopilot, t) = Climber(quest, (spec, _) => Completes(spec, quest, timers!, () => held = Held(world!, gems)));
        (world, timers) = (w, t);
        NoLearnTrip(w);
        gems.AddRange(AutopilotTownSaleTests.SaleGems(w, 0x8F7F2000)); // five gems only Monyra the Jeweler of Holtburg buys, at 82% of her capacity
        w.Run(autopilot, a => a.LadderErrands > 0 || a.StopName is not null, 20000);
        autopilot.RequestStop("test");
        w.Run(autopilot, null, 20000);

        var kinds = Kinds(w);
        var errand = Array.IndexOf(kinds, "quest");
        var sale = Array.IndexOf(kinds, "town-sale");
        var home = kinds.ToList().FindIndex(k => k is "recall-home" or "rung-change");
        Assert.True(home >= 0 && home < sale && sale < errand, string.Join(",", kinds)); // the way home, the town stop's sale, then the errand
        Assert.DoesNotContain("den-fight", kinds.Take(errand));
        Assert.Equal(0, held); // none of the five gems was in her pack when the errand began
        Assert.Contains(w.Lines, l => l.StartsWith("town sale: check after: sold=5 ", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.StartsWith($"autopilot quest: key={Key}: errand home: check before: it starts from home and she stands on {Lodge}: the way home first", StringComparison.Ordinal));
        Assert.Single(Quests(w));
        Assert.Equal(1, autopilot.LadderErrands);
    }

    [Fact]
    public void A_start_quest_called_on_the_ground_sells_at_the_town_stop_before_it_heads_out()
    {
        var quest = Errand();
        ApWorld? world = null;
        var gems = new List<uint>();
        var held = -1;
        var timers = new QuestTimers("Winnie");
        var (w, autopilot) = TrophyQuestTests.MakeClimber(output, tusk: false, spec => Completes(spec, quest, timers, () => held = Held(world!, gems)), timers, options: new AutopilotOptions { Job = AutopilotJob.LevelUp, StartQuest = Key });
        world = w;
        autopilot.TrophyQuests = [quest];
        NoLearnTrip(w);
        gems.AddRange(AutopilotTownSaleTests.SaleGems(w, 0x8F7F3000));
        w.Run(autopilot, a => a.LadderErrands > 0 || a.StopName is not null, 20000);
        autopilot.RequestStop("test");
        w.Run(autopilot, null, 20000);

        var kinds = Kinds(w);
        var errand = Array.IndexOf(kinds, "quest");
        var sale = Array.IndexOf(kinds, "town-sale");
        Assert.True(sale >= 0 && sale < errand, string.Join(",", kinds));
        Assert.Equal(0, held);
        Assert.Contains(w.Lines, l => l.StartsWith("town sale: check after: sold=5 ", StringComparison.Ordinal));
        Assert.Single(Quests(w));
    }

    [Fact]
    public void A_ladder_errand_called_at_the_fights_way_home_starts_after_that_trip_with_the_loot_sold()
    {
        var quest = Errand();
        ApWorld? world = null;
        QuestTimers? timers = null;
        var gems = new List<uint>();
        var held = -1;
        var (w, autopilot, t) = DueInTheFight(quest, (spec, _) => Completes(spec, quest, timers!, () => held = Held(world!, gems)));
        (world, timers) = (w, t);
        gems.AddRange(AutopilotTownSaleTests.SaleGems(w, 0x8F7F4000));
        TripSellsAndEndsAtHome(w, gems);
        w.Run(autopilot, a => a.LadderErrands > 0 || a.StopName is not null, 20000);
        autopilot.RequestStop("test");
        w.Run(autopilot, null, 20000);

        AssertTripThenErrand(w);
        Assert.Equal(0, held); // the trip sold the five gems before the errand began
        Assert.Contains(w.Lines, l => l.StartsWith($"autopilot quest: key={Key}: errand home: check before: it starts from home and she stands on {Lodge}: the trip the fight stopped for is her way home", StringComparison.Ordinal));
        Assert.Single(Quests(w));
        Assert.Equal(1, autopilot.LadderErrands);
    }

    [Fact]
    public void A_kill_tasks_talk_called_at_the_fights_way_home_starts_after_that_trip_with_the_loot_sold()
    {
        const string Start = "If you wish to do the same you must first go out and experience combat with these creatures. Return to me after you have killed 500 Tusker Guards and I will reward you.";
        var task = LodgeKillTask();
        ApWorld? world = null;
        var gems = new List<uint>();
        var held = -1;
        var (w, autopilot) = TrophyQuestTests.MakeClimber(
            output,
            tusk: false,
            spec => new ScriptedRun(spec.Name, step =>
            {
                if (step == 0)
                {
                    held = Held(world!, gems);
                    world!.Trip.Vendor.R.Raw(AceWireWriters.ServerMessage(Start, 0)); // the giver's start: the server armed the counter
                    world.Trip.Vendor.StandAt(world.Ground.Home.LifestoneCell, world.Ground.Home.LifestonePoint);
                }

                return step >= 3 ? ScenarioStatus.Succeeded : null;
            }, () => $"key={spec.Arguments[JourneyPlans.QuestArgument]} from=home steps=2/5 done=partial xp=+0 reward_line=0 timer=none ok=yes fail=none steps=0-1"),
            options: new AutopilotOptions { Job = AutopilotJob.LevelUp, TripAfterKills = 1, QuestSelection = LadderQuestSelection.Parse(task.Key, QuestCatalog.All, out _), KillTasks = [task] });
        world = w;
        autopilot.TrophyQuests = [];
        NoLearnTrip(w);
        gems.AddRange(AutopilotTownSaleTests.SaleGems(w, 0x8F7F5000));
        TripSellsAndEndsAtHome(w, gems);
        w.Run(autopilot, a => task.Phase == KillTaskPhase.Armed && a.State != AutopilotState.Trip, 30000);
        autopilot.RequestStop("test");
        w.Run(autopilot, null, 20000);

        AssertTripThenErrand(w);
        Assert.Equal(0, held); // the trip sold the five gems before the talk began
        Assert.Equal("0-1", Assert.Single(Quests(w)).Arguments[JourneyPlans.StepsArgument]);
        Assert.Equal(KillTaskPhase.Armed, task.Phase);
    }

    private static void StandAtHome(ApWorld w) => w.Trip.Vendor.StandAt(w.Ground.Home.LifestoneCell, w.Ground.Home.LifestonePoint);

    private const string StopFirstLine = "errand home: check before: it starts from home and she stands at home before the town stop has run: the stop's sale and the bot's stop first; the errand from home at her way out";

    [Fact]
    public void A_ladder_errand_called_by_the_cycles_check_at_home_waits_for_the_town_stop_and_starts_at_her_way_out_with_no_way_home()
    {
        var quest = Errand();
        QuestTimers? timers = null;
        var (w, autopilot, t) = Climber(quest, (spec, _) => Completes(spec, quest, timers!));
        timers = t;
        NoLearnTrip(w);
        StandAtHome(w);
        w.Run(autopilot, a => a.LadderErrands > 0 || a.StopName is not null, 20000);
        autopilot.RequestStop("test");
        w.Run(autopilot, null, 20000);

        var kinds = Kinds(w);
        var before = kinds.TakeWhile(k => k != "quest").ToArray();
        Assert.True(before.Length < kinds.Length, string.Join(",", kinds));
        Assert.DoesNotContain(before, k => k is "recall-home" or "rung-change" or "logistics"); // she stands at home: no way home is made for it, and nothing sells for it
        Assert.Contains(w.Lines, l => l.StartsWith($"autopilot quest: key={Key}: {StopFirstLine}", StringComparison.Ordinal));
        Assert.Single(Quests(w));
        Assert.Equal(1, autopilot.LadderErrands);
    }

    [Fact]
    public void A_ladder_errand_called_by_the_cycles_check_at_home_sells_at_the_town_stop_before_it_starts_and_the_stop_runs_once()
    {
        var quest = Errand();
        ApWorld? world = null;
        QuestTimers? timers = null;
        var gems = new List<uint>();
        var held = -1;
        var (w, autopilot, t) = Climber(quest, (spec, _) => Completes(spec, quest, timers!, () => held = Held(world!, gems)));
        (world, timers) = (w, t);
        NoLearnTrip(w);
        gems.AddRange(AutopilotTownSaleTests.SaleGems(w, 0x8F7F6000)); // five gems only Monyra the Jeweler of Holtburg buys, at 82% of her capacity
        StandAtHome(w);
        w.Run(autopilot, a => a.LadderErrands > 0 || a.StopName is not null, 20000);
        autopilot.RequestStop("test");
        w.Run(autopilot, null, 20000);

        var kinds = Kinds(w);
        var errand = Array.IndexOf(kinds, "quest");
        var sale = Array.IndexOf(kinds, "town-sale");
        Assert.True(sale >= 0 && sale < errand, string.Join(",", kinds)); // the stop's sale, then the errand
        Assert.Single(kinds, k => k == "town-sale"); // a stay's stop runs once: the errand's own start asks it no second time
        Assert.DoesNotContain(kinds.Take(errand), k => k is "recall-home" or "rung-change");
        Assert.Equal(0, held); // none of the five gems was in her pack when the errand began
        Assert.Contains(w.Lines, l => l.StartsWith("town sale: check after: sold=5 ", StringComparison.Ordinal));
        Assert.Single(w.Lines, l => l.Contains(StopFirstLine, StringComparison.Ordinal)); // the call was kept once
        Assert.Single(Quests(w));
        Assert.Equal(1, autopilot.LadderErrands);
    }

    [Fact]
    public void A_start_quest_called_at_home_sells_at_the_town_stop_before_it_starts_and_waits_for_nothing_after_the_stop()
    {
        var quest = Errand();
        ApWorld? world = null;
        var gems = new List<uint>();
        var held = -1;
        var timers = new QuestTimers("Winnie");
        var (w, autopilot) = TrophyQuestTests.MakeClimber(output, tusk: false, spec => Completes(spec, quest, timers, () => held = Held(world!, gems)), timers, options: new AutopilotOptions { Job = AutopilotJob.LevelUp, StartQuest = Key });
        world = w;
        autopilot.TrophyQuests = [quest];
        NoLearnTrip(w);
        gems.AddRange(AutopilotTownSaleTests.SaleGems(w, 0x8F7F7000));
        StandAtHome(w);
        w.Run(autopilot, a => a.LadderErrands > 0 || a.StopName is not null, 20000);
        autopilot.RequestStop("test");
        w.Run(autopilot, null, 20000);

        var kinds = Kinds(w);
        var errand = Array.IndexOf(kinds, "quest");
        var sale = Array.IndexOf(kinds, "town-sale");
        Assert.True(sale >= 0 && sale < errand, string.Join(",", kinds));
        Assert.Equal(0, held);
        Assert.DoesNotContain(w.Lines, l => l.Contains(StopFirstLine, StringComparison.Ordinal)); // the start quest is asked at her way out: the stop has run, so nothing keeps it
        Assert.Single(Quests(w));
    }

    [Fact]
    public void A_kill_tasks_arm_called_at_home_sells_at_the_town_stop_before_it_starts()
    {
        const string Start = "If you wish to do the same you must first go out and experience combat with these creatures. Return to me after you have killed 500 Tusker Guards and I will reward you.";
        var task = LodgeKillTask();
        ApWorld? world = null;
        var gems = new List<uint>();
        var held = -1;
        var (w, autopilot) = TrophyQuestTests.MakeClimber(
            output,
            tusk: false,
            spec => new ScriptedRun(spec.Name, step =>
            {
                if (step == 0)
                {
                    held = Held(world!, gems);
                    world!.Trip.Vendor.R.Raw(AceWireWriters.ServerMessage(Start, 0)); // the giver's start: the server armed the counter
                }

                return step >= 3 ? ScenarioStatus.Succeeded : null;
            }, () => $"key={spec.Arguments[JourneyPlans.QuestArgument]} from=home steps=2/5 done=partial xp=+0 reward_line=0 timer=none ok=yes fail=none steps=0-1"),
            options: new AutopilotOptions { Job = AutopilotJob.LevelUp, TripAfterKills = 1, QuestSelection = LadderQuestSelection.Parse(task.Key, QuestCatalog.All, out _), KillTasks = [task] });
        world = w;
        autopilot.TrophyQuests = [];
        NoLearnTrip(w);
        gems.AddRange(AutopilotTownSaleTests.SaleGems(w, 0x8F7F8000));
        StandAtHome(w);
        w.Run(autopilot, a => task.Phase == KillTaskPhase.Armed || a.StopName is not null, 30000);
        autopilot.RequestStop("test");
        w.Run(autopilot, null, 20000);

        var kinds = Kinds(w);
        var errand = Array.IndexOf(kinds, "quest");
        var sale = Array.IndexOf(kinds, "town-sale");
        Assert.True(sale >= 0 && sale < errand, string.Join(",", kinds));
        Assert.Equal(0, held); // the talk began with the gems sold
        Assert.Equal("0-1", Assert.Single(Quests(w)).Arguments[JourneyPlans.StepsArgument]); // the arm
        Assert.Equal(KillTaskPhase.Armed, task.Phase);
    }

    [Fact]
    public void An_errand_called_on_the_ground_whose_way_home_leaves_her_on_the_ground_is_dropped_by_name()
    {
        var quest = Errand();
        var (w, autopilot, _) = Climber(quest, (_, _) => throw new InvalidOperationException("the errand must not start from the ground"));
        NoLearnTrip(w);
        var prior = w.Factory.Script!;
        w.Factory.Script = spec => spec.Kind == StationKinds.RecallHome || (spec.Kind == StationKinds.RungChange && spec.Arguments[RungChangeStation.DirectionArgument] == "home")
            ? new ScriptedRun(spec.Name, _ => ScenarioStatus.Succeeded, () => "recalls=1") // a way home that ends where it began
            : prior(spec);
        w.Run(autopilot, a => a.State == AutopilotState.Fight, 20000);
        autopilot.RequestStop("test");
        w.Run(autopilot, null, 20000);

        Assert.Contains(w.Lines, l => l.StartsWith($"autopilot quest: key={Key}: errand home: her way home was cut: she stands on the ground again: the errand is not started by it; the ordinary ways home ask it again", StringComparison.Ordinal));
        Assert.Empty(Quests(w));
        Assert.Equal(0, autopilot.LadderErrands);
    }
}
