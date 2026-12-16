using System.Numerics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The hunt's stock before a ladder errand (the owner's ruling of 2026-11-26: enough Prismatic Tapers to all but guarantee the whole count in one hunt; <see cref="HuntStockRule"/>), over the scripted ACE: an errand from home
/// whose hunt names its carriers and whose stock is short makes the stock trip (<c>trigger=errand-stock</c>) first and then runs, with a check before and after and never a second trip; with enough it goes straight; at the
/// fight's trip that trip buys first. Her burn a corpse is her own measure here (seeded), so no draw and no model is in it. Not proved: the live buy (the scripted trip buys nothing; <c>ResupplyStationTests</c> proves the
/// visit's side).
/// </summary>
public sealed partial class LadderErrandTests
{
    private const uint Nubilous = 23082;

    /// <summary><see cref="HuntErrand"/> with the Atlan wand's carrier: the Nubilous Golem at 0.04 a corpse.</summary>
    private static Quest StockErrand()
    {
        var quest = HuntErrand();
        return quest with { Steps = [.. quest.Steps.Select(s => s.Kind == QuestStepKind.HuntUntil ? s with { Carriers = [new QuestCarrier(Nubilous, "Nubilous Golem", 0.04, 46840)] } : s)] };
    }

    /// <summary>Her measure on the Crater Caves: <paramref name="burned"/> tapers over 25 looted Nubilous Golem corpses (the fewest a measure holds at 0.04).</summary>
    private static void Measured(ApWorld w, int burned)
    {
        var memory = HuntStockMemory.For(w.Trip.Vendor.State);
        memory.Begin("crater-caves", GearKit.PrismaticTaperWcid, 10_000);
        for (var i = 1; i <= 25; i++)
        {
            memory.Looted(Nubilous, 10_000 - (i == 25 ? burned : 0));
        }
    }

    private static StationSpec[] StockTrips(ApWorld w) => [.. w.Factory.Made.Where(s => ReferenceEquals(s, AutopilotScenario.ErrandStockTripSpec))];

    [Fact]
    public void A_ladder_errand_from_home_short_of_its_hunts_stock_buys_first_then_runs_and_makes_no_second_trip()
    {
        var quest = StockErrand();
        ApWorld? world = null;
        QuestTimers? timers = null;
        var (w, autopilot, t) = Climber(quest, (spec, _) => Completes(spec, quest, timers!, () => world!.Trip.Vendor.StandAt(world.Ground.Home.LifestoneCell, world.Ground.Home.LifestonePoint)));
        (world, timers) = (w, t);
        Measured(w, burned: 50); // 2 tapers a corpse: 663 corpses burn 1326, over the Lodge's trip line 130 a target of 1456; she holds its keep, 400
        w.Trip.Vendor.StandAt(Shoushi, new Vector3(100, 100, 0));
        w.Run(autopilot, a => a.LadderErrands > 0 && a.State != AutopilotState.Trip, 20000);

        var made = w.Factory.Made.ToList();
        var at = made.FindIndex(s => s.Kind == StationKinds.Quest);
        Assert.True(at > 0, string.Join(",", Kinds(w)));
        Assert.Same(AutopilotScenario.ErrandStockTripSpec, made[at - 1]); // the stock trip right before the quest
        Assert.Single(StockTrips(w));
        var before = Assert.Single(w.Lines, l => l.StartsWith($"autopilot quest: key={Key}: errand stock: check before: ", StringComparison.Ordinal));
        foreach (var part in new[]
                 {
                     "the hunt wants 16 Pyreal Mote (6353), 0 held in its equivalents, 16 missing", "Nubilous Golem 23082 at 0.04 a looted corpse (create-list row 46840", "663 corpses is the fewest with a chance of 0.99 or more of 16",
                     "Prismatic Taper a corpse 2 (her own measure on crater-caves this session: 50 burned over 25 looted Nubilous Golem corpses", "so the hunt burns 1326; room kept under the load line for what the errand gains: 0 burden, none for ", "; over its trip line 130 the target is 1456; held 400: 135 corpses before the trip line",
                     "1056 under the target: act: the logistics station first (trigger=errand-stock), then the errand from home (m6-hunt-stock)",
                 })
        {
            Assert.Contains(part, before, StringComparison.Ordinal);
        }

        Assert.Contains(w.Lines, l => l.StartsWith($"autopilot quest: key={Key}: errand stock: the trip that begins buys for the errand that comes next: ", StringComparison.Ordinal));
        var after = Assert.Single(w.Lines, l => l.StartsWith($"autopilot quest: key={Key}: errand stock: check after the trip (no kill since it ended): ", StringComparison.Ordinal));
        Assert.Contains("the errand goes with what she has, no second trip for it", after, StringComparison.Ordinal); // the scripted trip bought nothing: named, never a loop
        Assert.Contains(w.Lines, l => l.Contains("after the stock trip (errand-stock): ", StringComparison.Ordinal) && l.Contains($"the ladder errand {Key} is due", StringComparison.Ordinal));
        Assert.Single(Quests(w));
        Assert.Equal(1, autopilot.LadderErrands);
        Assert.Equal(Key, HuntStockMemory.For(w.Trip.Vendor.State).Stated?.Quest);
    }

    [Fact]
    public void A_ladder_errand_with_its_hunts_stock_held_goes_straight()
    {
        var quest = StockErrand();
        ApWorld? world = null;
        QuestTimers? timers = null;
        var (w, autopilot, t) = Climber(quest, (spec, _) => Completes(spec, quest, timers!, () => world!.Trip.Vendor.StandAt(world.Ground.Home.LifestoneCell, world.Ground.Home.LifestonePoint)));
        (world, timers) = (w, t);
        Measured(w, burned: 5); // 0.2 a corpse: 663 corpses burn 133, a target of 263 under the 400 she holds
        w.Trip.Vendor.StandAt(Shoushi, new Vector3(100, 100, 0));
        w.Run(autopilot, a => a.LadderErrands > 0 && a.State != AutopilotState.Trip, 20000);

        Assert.Empty(StockTrips(w));
        Assert.Single(Quests(w));
        var line = Assert.Single(w.Lines, l => l.StartsWith($"autopilot quest: key={Key}: errand stock: check", StringComparison.Ordinal));
        Assert.Contains("so the hunt burns 133; ", line, StringComparison.Ordinal);
        Assert.Contains("; over its trip line 130 the target is 263; held 400: 1350 corpses before the trip line, a chance of 1 of the 16 missing in one hunt: enough: the errand goes", line, StringComparison.Ordinal);
    }

    [Fact]
    public void A_hunt_that_names_no_carriers_has_no_stock_check()
    {
        var quest = HuntErrand();
        ApWorld? world = null;
        QuestTimers? timers = null;
        var (w, autopilot, t) = Climber(quest, (spec, _) => Completes(spec, quest, timers!, () => world!.Trip.Vendor.StandAt(world.Ground.Home.LifestoneCell, world.Ground.Home.LifestonePoint)));
        (world, timers) = (w, t);
        Measured(w, burned: 50);
        w.Trip.Vendor.StandAt(Shoushi, new Vector3(100, 100, 0));
        w.Run(autopilot, a => a.LadderErrands > 0 && a.State != AutopilotState.Trip, 20000);

        Assert.Empty(StockTrips(w));
        Assert.DoesNotContain(w.Lines, l => l.Contains("errand stock", StringComparison.Ordinal));
        Assert.Single(Quests(w));
    }

    [Fact]
    public void A_ladder_errand_at_the_fights_trip_short_of_its_stock_waits_for_that_trips_buys()
    {
        var quest = StockErrand();
        QuestTimers? timers = null;
        var (w, autopilot, t) = Climber(quest, (spec, _) => Completes(spec, quest, timers!));
        timers = t;
        Measured(w, burned: 50);
        NoLearnTrip(w);
        autopilot.TrophyQuests = [];
        w.Run(autopilot, a => a.State == AutopilotState.Fight && a.CurrentRun is IStoppableFight, 20000);
        Assert.Empty(Quests(w));
        autopilot.TrophyQuests = [quest];
        TripSellsAndEndsAtHome(w, []);
        w.Run(autopilot, a => a.LadderErrands > 0 && a.State == AutopilotState.KnownState, 20000);
        autopilot.RequestStop("test");
        w.Run(autopilot, null, 20000);

        AssertTripThenErrand(w); // the trip the fight stopped for buys first, then the errand
        Assert.Empty(StockTrips(w)); // that trip is the stock's: no second one
        Assert.Contains(w.Lines, l => l.StartsWith($"autopilot quest: key={Key}: errand stock: check before: ", StringComparison.Ordinal) && l.Contains("the trip the fight stopped for buys first; the errand from where it ends", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.StartsWith($"autopilot quest: key={Key}: errand stock: check after the trip (no kill since it ended): ", StringComparison.Ordinal));
        Assert.Single(Quests(w));
        Assert.Equal(1, autopilot.LadderErrands);
    }

    [Fact]
    public void A_stock_trip_that_makes_no_visit_drops_the_errands_call_by_name_and_starts_no_errand_by_it()
    {
        var quest = StockErrand();
        ApWorld? world = null;
        QuestTimers? timers = null;
        var (w, autopilot, t) = Climber(quest, (spec, _) => Completes(spec, quest, timers!, () => world!.Trip.Vendor.StandAt(world.Ground.Home.LifestoneCell, world.Ground.Home.LifestonePoint)));
        (world, timers) = (w, t);
        Measured(w, burned: 50);
        var prior = w.Factory.Script!;
        w.Factory.Script = spec => ReferenceEquals(spec, AutopilotScenario.ErrandStockTripSpec)
            ? new ScriptedRun(spec.Name, _ => ScenarioStatus.Succeeded, () => "skipped=no-trip-due sold=0 bought=0") // the counters found nothing due
            : prior(spec);
        w.Trip.Vendor.StandAt(Shoushi, new Vector3(100, 100, 0));
        w.Run(autopilot, a => w.Lines.Any(l => l.Contains(": errand stock: the stock trip made no visit (skipped=no-trip-due): the errand is not started by it", StringComparison.Ordinal)) || a.StopName is not null, 20000);
        autopilot.RequestStop("test");
        w.Run(autopilot, null, 20000);

        var kinds = Kinds(w);
        var trip = w.Factory.Made.FindIndex(s => ReferenceEquals(s, AutopilotScenario.ErrandStockTripSpec));
        Assert.True(trip >= 0, string.Join(",", kinds));
        Assert.NotEqual("quest", kinds[trip + 1]); // the call was dropped: the trip's end started no errand
        Assert.Contains(w.Lines, l => l.StartsWith($"autopilot quest: key={Key}: errand stock: the stock trip made no visit (skipped=no-trip-due): the errand is not started by it; the ordinary ways home ask it again", StringComparison.Ordinal));
    }
}
