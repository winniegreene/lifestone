using Lifestone.Client.Options;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Net.Messages;
using Lifestone.Net.Session;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The errand order's arms (docs/instructions.md section 3, "Compiled errands"; checklist item B23), over the scripted ACE with the compiled quest's station, the row halves and the compiler scripted (the real ones are proved in
/// <c>ErrandKindsTests</c> and <c>ErrandCompilerTests</c>). Proved: at the home known state the order is taken, compiled and run from home, its plan and step map kept; asked in a fight it is taken at the lull, goes home and is taken
/// there (an equip-only errand runs where she stands instead); it ends <c>errand-done:&lt;key&gt;</c> only when every item's result is done, else <c>failed:errand:&lt;key&gt;:&lt;the first failed item's token&gt;</c>, a passed station with an unproved item included; a death and a sale's
/// drop leave no results; the running step is shown in the order's detail. The quest order's gate is the order's warning (owner ruling 5): the order is taken and its warning names the shut gate's lines. Every wcid and count is the
/// test's own record.
/// </summary>
public sealed class OrderErrandArmTests(ITestOutputHelper output)
{
    private const string Key = "order.g1.1";
    private const uint Ware = 6353; // the test's own ware (the scripted kind plans with it)

    private static readonly ErrandItem Buy1 = new("g1.1", "buy", ["6353", "1"], "buy 6353 1");
    private static readonly ErrandItem Wear2 = new("g1.2", "equip", ["6353"], "equip 6353");

    /// <summary>A scripted errand kind: nothing is already true, nothing is refused; an id in <see cref="Unproved"/> is never shown done.</summary>
    private sealed class Kind : IErrandKind
    {
        public HashSet<string> Unproved { get; } = new(StringComparer.Ordinal);

        public ErrandRefusal? Before(OrderTurn turn, ErrandItem item) => null;

        public ErrandEvidence? Already(OrderTurn turn, ErrandItem item) => null;

        public IReadOnlyList<ErrandStepPlan> Plan(OrderTurn turn, ErrandItem item) => item.Do == "equip"
            ? [new ErrandStepPlan(QuestStepKind.Wear, "wear it", null, null, new QuestThing(Ware, "the ware"), null, new QuestExpect(null, null, null), "the test's own plan", ItemGuid: 0x80001234)]
            : [new ErrandStepPlan(QuestStepKind.Buy, "buy it", null, new QuestThing(Ware + 1, "a vendor"), new QuestThing(Ware, "the ware"), 1, new QuestExpect(null, null, null), "the test's own plan")];

        public ErrandEvidence? Proof(OrderTurn turn, ErrandItem item, bool stepsPassed) => stepsPassed && !Unproved.Contains(item.Id) ? new ErrandEvidence("done", "scripted: " + item.Id + " is shown done") : null;
    }

    /// <summary>The test's compiler: one quest step a plan, each item's steps mapped, marked compiled.</summary>
    private static CompiledErrand Compile(string key, string name, QuestPlace start, IReadOnlyList<(ErrandItem Item, IReadOnlyList<ErrandStepPlan> Steps)> items, DateTimeOffset at)
    {
        var steps = new List<QuestStep>();
        var map = new List<(string, int, int)>();
        foreach (var (item, plans) in items)
        {
            var first = steps.Count;
            foreach (var p in plans)
            {
                steps.Add(TrophyQuestTests.Step(steps.Count, p.Kind, p.What) with { Target = p.Target, Item = p.Item, Count = p.Count, Expect = p.Expect, Source = $"order {item.Id} step {steps.Count}: {p.Fact}", ItemGuid = p.ItemGuid });
            }

            map.Add((item.Id, first, steps.Count - 1));
        }

        var quest = new Quest { Key = key, Name = name, Giver = null, Start = start, Steps = steps, Done = new QuestDone(null, ErrandCompiler.DoneSentinel, null), TimerSeconds = null, Sources = ["the test's own compile"], Compiled = true };
        return new CompiledErrand(quest, map);
    }

    /// <summary>The compiled quest's station: it ends with <paramref name="fields"/> (well when <paramref name="ok"/>).</summary>
    private static ScriptedRun Ends(StationSpec spec, bool ok, string fields) => new(spec.Name, _ => ok ? ScenarioStatus.Succeeded : ScenarioStatus.Failed, () => $"key={spec.Arguments[JourneyPlans.QuestArgument]} from={spec.Arguments[JourneyPlans.FromArgument]} {fields}") { Failure = ok ? null : "scripted failure" };

    /// <summary>The den world, its compiled errand's station scripted by <paramref name="errand"/> (the tusk's own file for any other quest); the scenario's row halves and compiler are the test's.</summary>
    private (ApWorld World, AutopilotScenario Autopilot, Kind Kind, Func<JourneyContext> Context) Den(Func<StationSpec, ApWorld, IStationRun?>? errand = null, Func<StationSpec, JourneyContext, IStationRun?>? logistics = null)
    {
        var w = new ApWorld(AutopilotRig.Den, output);
        JourneyContext? context = null;
        w.Prime = c => context = c;
        w.Factory.Script = spec => spec.Kind switch
        {
            StationKinds.Quest when spec.Arguments[JourneyPlans.QuestArgument] == Key => errand?.Invoke(spec, w),
            StationKinds.Logistics => logistics?.Invoke(spec, context!),
            _ => null,
        };
        var autopilot = w.Autopilot(new AutopilotOptions());
        autopilot.TrophyQuests = [TrophyQuestTests.TuskFemale()];
        var kind = new Kind();
        autopilot.ErrandKindsForTest = _ => kind;
        autopilot.ErrandCompileForTest = Compile;
        return (w, autopilot, kind, () => context!);
    }

    private static ScenarioOrder Errand(params ErrandItem[] items) => new("o-1", ScenarioOrderKind.Errand, Key) { Errand = new ErrandAsk(Key, items) };

    private static string[] Names(IReadOnlyList<ErrandItemResult>? results) => [.. (results ?? []).Select(r => r.Name)];

    // ------------------------------------------------------------------------------------------------ the arms

    [Fact]
    public void An_errand_order_is_taken_at_the_home_known_state_compiled_and_run_from_home_and_ends_errand_done_with_each_items_result()
    {
        var (w, autopilot, _, _) = Den((spec, _) => Ends(spec, ok: true, "steps=2/2 done=yes xp=+0 reward_line=0 timer=none ok=yes fail=none"));
        var order = Errand(Buy1, Wear2);
        Assert.Null(autopilot.AskOrder(order)); // asked before the run's first step: the known state at home is its first safe point

        w.Run(autopilot, a => order.Ended || a.StopName is not null, 20000);

        Assert.Equal((ScenarioOrderState.Done, "errand-done:" + Key, "known-state", false), (order.State, order.Outcome, order.TakenAt, order.WentHome));
        Assert.Equal(["done", "done"], Names(order.Results));
        Assert.True(order.Plan is { Compiled: true });
        Assert.Equal(Key, order.Plan!.Key);
        Assert.Equal([("g1.1", 0, 0), ("g1.2", 1, 1)], order.Map);
        Assert.Equal("errand:" + Key, order.KindToken);
        var spec = Assert.Single(w.Factory.Made, s => s.Kind == StationKinds.Quest && s.Arguments[JourneyPlans.QuestArgument] == Key);
        Assert.Equal(JourneyPlans.FromHome, spec.Arguments[JourneyPlans.FromArgument]);
        Assert.Empty(order.Warnings);
        Assert.Null(autopilot.StopName);
    }

    [Fact]
    public void An_errand_order_asked_in_a_fight_is_taken_at_its_lull_goes_home_first_and_is_taken_at_the_home_known_state()
    {
        var (w, autopilot, _, _) = Den((spec, _) => Ends(spec, ok: true, "steps=1/1 done=yes xp=+0 reward_line=0 timer=none ok=yes fail=none"));
        w.Run(autopilot, a => a.State == AutopilotState.Fight && w.Factory.Fights.Count > 0, 20000);
        var fight = w.Factory.Fights[^1];
        var order = Errand(Buy1);
        Assert.Null(autopilot.AskOrder(order));

        w.Run(autopilot, a => order.Ended || a.StopName is not null, 40000);

        Assert.Equal(AutopilotScenario.OrderStop, fight.StopReason); // the lull's arm asked the fight to stop by name
        Assert.True(order.WentHome); // the fight's end sent her home first (never failed:no-arm)
        Assert.Equal((ScenarioOrderState.Done, "errand-done:" + Key, "known-state"), (order.State, order.Outcome, order.TakenAt));
        Assert.Contains(w.Lines, l => l.StartsWith($"autopilot order: o-1 errand {Key} (1 item(s)): at the lull away from home: the way home first", StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.Contains("no-arm", StringComparison.Ordinal));
    }

    [Fact]
    public void An_equip_order_asked_in_a_fight_is_run_where_she_stands_at_its_lull_and_never_goes_home()
    {
        var (w, autopilot, _, _) = Den((spec, _) => Ends(spec, ok: true, "steps=1/1 done=yes xp=+0 reward_line=0 timer=none ok=yes fail=none"));
        w.Run(autopilot, a => a.State == AutopilotState.Fight && w.Factory.Fights.Count > 0, 20000);
        var fights = w.Factory.Fights.Count;
        var order = Errand(Wear2);
        Assert.Null(autopilot.AskOrder(order));

        w.Run(autopilot, a => order.Ended || a.StopName is not null, 40000);

        Assert.Equal(AutopilotScenario.OrderStop, w.Factory.Fights[fights - 1].StopReason); // the lull's arm stopped the fight by name
        Assert.False(order.WentHome);
        Assert.Equal((ScenarioOrderState.Done, "errand-done:" + Key, "known-state"), (order.State, order.Outcome, order.TakenAt));
        var spec = Assert.Single(w.Factory.Made, s => s.Kind == StationKinds.Quest && s.Arguments[JourneyPlans.QuestArgument] == Key);
        Assert.Equal(JourneyPlans.FromGround, spec.Arguments[JourneyPlans.FromArgument]);
        Assert.DoesNotContain(w.Lines, l => l.Contains("the way home first", StringComparison.Ordinal));
        w.Run(autopilot, a => w.Factory.Fights.Count > fights || a.StopName is not null, 20000);
        Assert.True(w.Factory.Fights.Count > fights); // back to the fight from where she stands
    }

    [Fact]
    public void A_failed_compiled_errand_ends_failed_by_its_first_failed_items_token_and_is_no_cut()
    {
        var (w, autopilot, _, _) = Den((spec, _) => Ends(spec, ok: false, "steps=0/2 done=no xp=+0 reward_line=0 timer=none ok=no fail=buy:purse-short"));
        var order = Errand(Buy1, Wear2);
        Assert.Null(autopilot.AskOrder(order));

        w.Run(autopilot, a => order.Ended || a.StopName is not null, 20000);

        Assert.Equal((ScenarioOrderState.Failed, $"failed:errand:{Key}:buy:purse-short", false), (order.State, order.Outcome, order.Cut));
        Assert.Equal(["buy:purse-short", AutopilotScenario.NotReachedName], Names(order.Results));
        Assert.Null(autopilot.StopName);
    }

    [Fact]
    public void A_station_that_ends_done_with_an_item_its_proof_does_not_show_ends_failed_by_that_items_proof_token()
    {
        var (w, autopilot, kind, _) = Den((spec, _) => Ends(spec, ok: true, "steps=2/2 done=yes xp=+0 reward_line=0 timer=none ok=yes fail=none"));
        kind.Unproved.Add(Wear2.Id);
        var order = Errand(Buy1, Wear2);
        Assert.Null(autopilot.AskOrder(order));

        w.Run(autopilot, a => order.Ended || a.StopName is not null, 20000);

        Assert.Equal((ScenarioOrderState.Failed, $"failed:errand:{Key}:equip:proof"), (order.State, order.Outcome)); // errand-done only when every result is done
        Assert.Equal(["done", "equip:proof"], Names(order.Results));
    }

    [Fact]
    public void A_death_mid_errand_is_a_cut_named_by_the_death_and_leaves_no_results()
    {
        var (w, autopilot, _, _) = Den((spec, world) => new ScriptedRun(spec.Name, step =>
        {
            if (step == 0)
            {
                world.Trip.Vendor.H.R.Bus.Publish(new PlayerDied("You have been slain on the errand!", 0, DeathNoticeSource.VictimNotification));
            }

            return null; // the station never ends by itself: the death drops it
        }, () => $"key={Key} from=home steps=0/2 done=no ok=no fail=none"));
        var order = Errand(Buy1, Wear2);
        Assert.Null(autopilot.AskOrder(order));

        w.Run(autopilot, a => order.Ended || a.StopName is not null, 20000);

        Assert.Equal((ScenarioOrderState.Failed, $"failed:errand:{Key}:death", true), (order.State, order.Outcome, order.Cut));
        Assert.Null(order.Results);
    }

    [Fact]
    public void A_running_errand_shows_its_step_in_the_orders_detail()
    {
        JourneyContext? made = null;
        var seen = new List<string>();
        var (w, autopilot, _, context) = Den((spec, _) => new QuestRun(made!, made!.OrderQuests.Find(Key)!, JourneyPlans.FromHome, null));
        var order = Errand(Buy1, Wear2);
        Assert.Null(autopilot.AskOrder(order));

        w.Run(autopilot, a => order.Ended || a.StopName is not null, 20000, perFrame: a =>
        {
            made ??= context();
            if (order.State == ScenarioOrderState.Taken && a.ErrandStep is not null && !seen.Contains(order.Detail))
            {
                seen.Add(order.Detail);
            }
        });

        Assert.Contains("step 1 of 2", seen); // the quest run's step 0, shown from 1, of the compiled quest's two
    }

    [Fact]
    public void An_errand_order_without_its_items_is_refused_by_name()
    {
        var (_, autopilot, _, _) = Den();

        Assert.Equal("no-errand", autopilot.AskOrder(new ScenarioOrder("o-1", ScenarioOrderKind.Errand, Key)));
        Assert.Equal("no-errand", autopilot.AskOrder(new ScenarioOrder("o-2", ScenarioOrderKind.Errand, "order.other.1") { Errand = new ErrandAsk(Key, [Buy1]) }));
        Assert.Null(autopilot.Order);
    }

    // ------------------------------------------------------------------------------------------------ the owner's ruling 5: the quest order's gate is a warning

    [Fact]
    public void A_quest_order_whose_step_gate_reads_shut_is_taken_and_its_warning_names_the_gates_lines()
    {
        var tusk = TrophyQuestTests.TuskFemale();
        var (index, step) = tusk.Steps.Select((s, i) => (i, s)).First(p => p.s.Ground is not null);
        var rung = OrderGate.Of(LadderLoader.WarMage, step.Ground!, out _)!.Rung; // read from the ladder and the profile
        var w = new ApWorld(AutopilotRig.Den, output);
        w.Factory.Script = spec => spec.Kind == StationKinds.Quest ? new ScriptedRun(spec.Name, _ => ScenarioStatus.Succeeded, () => $"key={tusk.Key} from=home steps=3/3 done=yes xp=+0 reward_line=0 timer=saved ok=yes fail=none") : null;
        var autopilot = w.Autopilot(new AutopilotOptions());
        autopilot.TrophyQuests = [tusk];
        var order = new ScenarioOrder("o-tusk", ScenarioOrderKind.Quest, tusk.Key);

        Assert.Null(autopilot.AskOrder(order)); // never refused for the gate
        w.Run(autopilot, a => order.Ended || a.StopName is not null, 20000);

        Assert.Equal((ScenarioOrderState.Done, "task-done:quest:" + tusk.Key), (order.State, order.Outcome)); // the order ran
        var warning = Assert.Single(order.Warnings);
        Assert.StartsWith($"gate-shut:{rung}: step {index} ({QuestStepKinds.Word(step.Kind)}) on {step.Ground}: the {rung} gate reads shut live: ", warning, StringComparison.Ordinal);
        Assert.Contains(w.Lines, l => l.StartsWith($"autopilot order: o-tusk quest {tusk.Key}: check before: warning gate-shut:{rung}: ", StringComparison.Ordinal) && l.Contains("the order runs past it", StringComparison.Ordinal));
    }

    // ------------------------------------------------------------------------------------------------ the town stop first (docs/autopilot-rules.md, "Errands do not wait for a sale")

    /// <summary>At home with the kit held and five gems only Monyra the Jeweler of Holtburg buys in her pack; the quest station of the tusk is scripted and counts the gems she still holds when it begins.</summary>
    private (ApWorld World, AutopilotScenario Autopilot, List<uint> Gems, Func<int> Held) SaleWorld(uint firstGem)
    {
        var w = new ApWorld(AutopilotRig.Den, output)
        {
            Prime = c =>
            {
                c.Facts.LifestoneTied = true;
                c.Facts.SetPortalTie(AutopilotRig.Den, PortalTie.Tied);
            },
        };
        w.OwnKit();
        var gems = AutopilotTownSaleTests.SaleGems(w, firstGem);
        var held = -1;
        w.Factory.Script = spec => spec.Kind switch
        {
            StationKinds.Quest => new ScriptedRun(spec.Name, step =>
            {
                held = step == 0 ? gems.Count(g => w.Trip.Vendor.State.Self.Inventory.Contains(g)) : held;
                return ScenarioStatus.Succeeded;
            }, () => $"key={spec.Arguments[JourneyPlans.QuestArgument]} from=home steps=3/3 done=yes xp=+0 reward_line=0 timer=saved ok=yes fail=none"),
            StationKinds.Logistics => new ScriptedRun(spec.Name, _ => ScenarioStatus.Succeeded, () => "sold=0 bought=0"),
            _ => null,
        };
        var autopilot = w.Autopilot(AutopilotOptions.FromArguments(CommandLineArgument.ParseAll([AutopilotOptions.TownSaleOption + "=on"])));
        autopilot.TrophyQuests = [TrophyQuestTests.TuskFemale()];
        return (w, autopilot, gems, () => held);
    }

    [Fact]
    public void A_quest_order_taken_at_home_before_the_town_stop_says_it_waits_for_it_and_starts_at_her_way_out_with_the_loot_sold()
    {
        var tusk = TrophyQuestTests.TuskFemale();
        var (w, autopilot, gems, held) = SaleWorld(0x8F7F9000);
        var order = new ScenarioOrder("o-tusk", ScenarioOrderKind.Quest, tusk.Key);
        Assert.Null(autopilot.AskOrder(order));
        var waited = new List<string>();
        var said = new List<string>();

        w.Run(autopilot, a => order.Ended || a.StopName is not null, 20000, perFrame: _ =>
        {
            if (order.State == ScenarioOrderState.Taken && (said.Count == 0 || said[^1] != order.Detail))
            {
                said.Add(order.Detail);
            }

            if (order.State == ScenarioOrderState.Taken && order.Detail == AutopilotScenario.TownStopWaitDetail)
            {
                waited.Add(AutopilotRig.Kinds(w).LastOrDefault() ?? "none"); // the run that last began when the order said it waits
            }
        });

        var kinds = AutopilotRig.Kinds(w);
        var errand = Array.IndexOf(kinds, "quest");
        var sale = Array.IndexOf(kinds, "town-sale");
        Assert.Equal((ScenarioOrderState.Done, "task-done:quest:" + tusk.Key), (order.State, order.Outcome));
        Assert.True(waited.Count > 0 && waited.All(k => k != "quest"), string.Join(",", waited)); // a plain state of the taken order, said before the errand began
        Assert.True(sale >= 0 && sale < errand, string.Join(",", kinds)); // the stop's sale, then the order's errand
        Assert.Single(kinds, k => k == "town-sale"); // once a stay
        Assert.Equal(0, held()); // no gem was in her pack when the quest began
        Assert.Equal(0, gems.Count(g => w.Trip.Vendor.State.Self.Inventory.Contains(g)));
        Assert.Contains(w.Lines, l => l.StartsWith($"autopilot order: o-tusk quest {tusk.Key}: check before: it waits for the town stop", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.StartsWith($"autopilot quest: key={tusk.Key}: errand home: check before: it starts from home and she stands at home before the town stop has run", StringComparison.Ordinal));
        Assert.Equal(AutopilotScenario.TownStopWaitDetail, said[0]); // taken first, and it said why it waits
        Assert.Contains(said, d => d.Contains("errand runs", StringComparison.Ordinal)); // the call began: the detail no longer says it waits
    }

    [Fact]
    public void A_quest_order_taken_after_a_trips_visit_starts_at_once_and_the_stop_is_not_asked_again()
    {
        var tusk = TrophyQuestTests.TuskFemale();
        var (w, autopilot, _, _) = SaleWorld(0x8F7FA000);
        var trip = new ScenarioOrder("o-trip", ScenarioOrderKind.Trip);
        Assert.Null(autopilot.AskOrder(trip));
        w.Run(autopilot, a => trip.Ended || a.StopName is not null, 20000);
        Assert.Equal((ScenarioOrderState.Done, "trip-done"), (trip.State, trip.Outcome));
        var made = w.Factory.Made.Count;
        var order = new ScenarioOrder("o-tusk", ScenarioOrderKind.Quest, tusk.Key);
        Assert.Null(autopilot.AskOrder(order));

        w.Run(autopilot, a => order.Ended || a.StopName is not null, 20000);

        var after = AutopilotRig.Kinds(w, made);
        Assert.Equal((ScenarioOrderState.Done, "task-done:quest:" + tusk.Key), (order.State, order.Outcome));
        Assert.Equal("quest", after[0]); // the trip was her visit: the order's errand is the next thing she did
        Assert.DoesNotContain("town-sale", after);
        Assert.DoesNotContain(w.Lines, l => l.Contains("before the town stop has run", StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.Contains("it waits for the town stop", StringComparison.Ordinal));
    }
}
