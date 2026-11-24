using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// M7 S5 (docs/instructions.md section 3, "Compiled errands"; checklist items B16 and B19 to B22): an errand order's scenario side, over the scripted ACE with the quest station scripted. The take at the home known state
/// (<c>OrderErrandAtHome</c>, which the order's known-state arm calls; these tests call it at a known state at home, as that arm will) reads each item's live halves in order: already (all true: <c>done:already</c>, nothing begun),
/// before (the first refusal: <c>refused:&lt;token&gt;</c>, naming the item), the pack (a trip first), then the plans, one compiled quest in the order quest book, the take and one quest station from home. A key the book lacks never
/// starts a station (<c>failed:errand:&lt;key&gt;:not-in-book</c>; risk G1: a book miss at the station's start faults the host), a loader refusal ends <c>compile:&lt;json path&gt;</c>, and the errand's own check ends <c>failed:held</c>. The
/// book is read wherever the scenario reads a quest by key (B16: the sale before an errand that buys). At the station's end each item's result is read from <c>steps=</c>, <c>fail=</c> and its live proof (B20); a compiled success is
/// no turn-in and a failure sets nothing aside (B21); <see cref="AutopilotScenario.ErrandStep"/> is the running quest run's step (B22). The row halves and the compiler are the test's own (agent A2 builds the
/// real ones): every count and wcid here is the test's own record.
/// </summary>
public sealed class ErrandSceneTests(ITestOutputHelper output)
{
    private const string TuskKey = "tusk-female";
    private const string Key = "order.g1.1";
    private const uint Ware = 6353; // the test's own ware (any weenie class serves: the scripted kind plans with it)

    private static readonly ErrandItem Buy1 = new("g1.1", "buy", ["6353", "1"], "buy 6353 1");
    private static readonly ErrandItem Buy2 = new("g1.2", "buy", ["6353", "2"], "buy 6353 2");
    private static readonly ErrandItem Wear3 = new("g1.3", "equip", ["6353"], "equip 6353");

    /// <summary>A scripted errand kind: each half answers by the item's id; every turn it was given is kept.</summary>
    private sealed class Kind : IErrandKind, Lifestone.Client.Session.Autopilot.Instructions.Kinds.IErrandWarnings
    {
        public Dictionary<string, string[]> Warns { get; } = new(StringComparer.Ordinal);

        public IReadOnlyList<string> Warnings(OrderTurn turn, ErrandItem item) => Warns.GetValueOrDefault(item.Id) ?? [];

        public HashSet<string> AlreadyIds { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, ErrandRefusal> Refusals { get; } = new(StringComparer.Ordinal);

        public HashSet<string> Unproved { get; } = new(StringComparer.Ordinal);

        public List<string> BeforeAsked { get; } = [];

        public List<OrderTurn> Turns { get; } = [];

        public ErrandRefusal? Before(OrderTurn turn, ErrandItem item)
        {
            BeforeAsked.Add(item.Id);
            Turns.Add(turn);
            return Refusals.GetValueOrDefault(item.Id);
        }

        public ErrandEvidence? Already(OrderTurn turn, ErrandItem item)
        {
            Turns.Add(turn);
            return AlreadyIds.Contains(item.Id) ? new ErrandEvidence("already", "scripted: " + item.Id + " is already true") : null;
        }

        public IReadOnlyList<ErrandStepPlan> Plan(OrderTurn turn, ErrandItem item) => item.Do switch
        {
            "equip" => [new ErrandStepPlan(QuestStepKind.Wear, "wear it", null, null, new QuestThing(Ware, "the ware"), null, new QuestExpect(null, null, null), "the test's own plan", ItemGuid: 0x80001234)],
            "give" or "use" => [new ErrandStepPlan(item.Do == "give" ? QuestStepKind.Give : QuestStepKind.Use, item.Do + " it", null, new QuestThing(Ware + 2, "a clerk"), new QuestThing(Ware, "the ware"), null, new QuestExpect(null, null, null), "the test's own plan")],
            _ => [new ErrandStepPlan(QuestStepKind.Buy, "buy it", null, new QuestThing(Ware + 1, "a vendor"), new QuestThing(Ware, "the ware"), 1, new QuestExpect(null, null, null), "the test's own plan", KeepCoin: turn.Reserve)],
        };

        public ErrandEvidence? Proof(OrderTurn turn, ErrandItem item, bool stepsPassed) => stepsPassed && !Unproved.Contains(item.Id) ? new ErrandEvidence("done", "scripted: " + item.Id + " is shown done") : null;
    }

    /// <summary>The test's compiler (agent A2 builds the real one): one quest step a plan, each item's steps mapped, marked compiled; null <paramref name="keyAs"/> keeps the order's key.</summary>
    private static Func<string, string, QuestPlace, IReadOnlyList<(ErrandItem Item, IReadOnlyList<ErrandStepPlan> Steps)>, DateTimeOffset, CompiledErrand> Compiler(string? keyAs = null) => (key, name, start, items, at) =>
    {
        var steps = new List<QuestStep>();
        var map = new List<(string, int, int)>();
        foreach (var (item, plans) in items)
        {
            var first = steps.Count;
            foreach (var p in plans)
            {
                steps.Add(TrophyQuestTests.Step(steps.Count, p.Kind, p.What) with { Place = p.Place, Target = p.Target, Item = p.Item, Count = p.Count, Expect = p.Expect, Source = $"order {item.Id} step {steps.Count}: {p.Fact}", ItemGuid = p.ItemGuid, KeepCoin = p.KeepCoin });
            }

            map.Add((item.Id, first, steps.Count - 1));
        }

        var quest = new Quest
        {
            Key = keyAs ?? key,
            Name = name,
            Giver = null,
            Start = start,
            Steps = steps,
            Done = new QuestDone(null, ErrandCompiler.DoneSentinel, null),
            TimerSeconds = null,
            Sources = ["the test's own compile at " + at.ToString("O", System.Globalization.CultureInfo.InvariantCulture)],
            Compiled = true,
        };
        return new CompiledErrand(quest, map);
    };

    /// <summary>The compiled quest's station: it ends with <paramref name="fields"/> (well when <paramref name="ok"/>).</summary>
    private static ScriptedRun Ends(StationSpec spec, bool ok, string fields) => new(spec.Name, _ => ok ? ScenarioStatus.Succeeded : ScenarioStatus.Failed, () => $"key={spec.Arguments[JourneyPlans.QuestArgument]} from={spec.Arguments[JourneyPlans.FromArgument]} {fields}") { Failure = ok ? null : "scripted failure" };

    private sealed record Scene(ApWorld World, AutopilotScenario Autopilot, JourneyContext Context, Kind Kind, int MadeAtHome);

    /// <summary>
    /// The den world at home, at a known state with the start audit done: a quest order for the tusk (the test's own copy of its file), its station ending well where she stands, ends at home and the next step is the known state's own
    /// decision. The errand order is taken there (as its arm will). <paramref name="errand"/> scripts the compiled quest's station, <paramref name="logistics"/> the logistics station (null: the rig's).
    /// </summary>
    private Scene AtHome(Func<StationSpec, IStationRun?>? errand = null, Func<StationSpec, JourneyContext, IStationRun?>? logistics = null, AutopilotOptions? options = null)
    {
        var w = new ApWorld(Den, output);
        JourneyContext? context = null;
        w.Prime = c => context = c;
        w.Factory.Script = spec => spec.Kind switch
        {
            StationKinds.Quest when spec.Arguments[JourneyPlans.QuestArgument] == TuskKey => new ScriptedRun(spec.Name, _ => ScenarioStatus.Succeeded, () => $"key={TuskKey} from=home steps=3/3 done=yes xp=+0 reward_line=0 timer=saved ok=yes fail=none"),
            StationKinds.Quest => errand?.Invoke(spec),
            StationKinds.Logistics => logistics?.Invoke(spec, context!),
            _ => null,
        };
        var autopilot = w.Autopilot(options ?? new AutopilotOptions());
        autopilot.TrophyQuests = [TrophyQuestTests.TuskFemale()];
        var tusk = new ScenarioOrder("o-tusk", ScenarioOrderKind.Quest, TuskKey);
        Assert.Null(autopilot.AskOrder(tusk));
        w.Run(autopilot, a => (tusk.Ended && a.State == AutopilotState.KnownState) || a.StopName is not null, 20000);
        Assert.Equal((ScenarioOrderState.Done, AutopilotState.KnownState, null), (tusk.State, autopilot.State, autopilot.StopName));
        var kind = new Kind();
        autopilot.ErrandKindsForTest = _ => kind;
        autopilot.ErrandCompileForTest = Compiler();
        return new Scene(w, autopilot, context!, kind, w.Factory.Made.Count);
    }

    /// <summary>The errand order the runner builds (agent A4 adds its kind; its argument is the compiled key, as the contract's <c>Arg == Errand.Key</c>).</summary>
    private static (ScenarioOrder Order, ErrandAsk Ask) Order(params ErrandItem[] items) => (new ScenarioOrder("o-1", ScenarioOrderKind.Quest, Key), new ErrandAsk(Key, items));

    private static StationSpec[] Errands(ApWorld w) => [.. w.Factory.Made.Where(s => s.Kind == StationKinds.Quest && s.Arguments[JourneyPlans.QuestArgument] == Key)];

    private static string[] Names(IReadOnlyList<ErrandItemResult>? results) => [.. (results ?? []).Select(r => r.Name)];

    // ------------------------------------------------------------------------------------------------ B19: the take's checks before

    [Fact]
    public void An_errand_order_whose_items_are_all_already_true_ends_done_already_and_begins_nothing()
    {
        var s = AtHome();
        s.Kind.AlreadyIds.UnionWith([Buy1.Id, Buy2.Id]);
        var (order, ask) = Order(Buy1, Buy2);

        var started = s.Autopilot.OrderErrandAtHome(s.World.Trip.View, order, ask);

        Assert.Null(started);
        Assert.Equal((ScenarioOrderState.Done, "done:already", "known-state"), (order.State, order.Outcome, order.TakenAt));
        Assert.Equal(["already", "already"], Names(s.Autopilot.ErrandResultsOf(Key)));
        Assert.Empty(s.Kind.BeforeAsked); // nothing left to check
        Assert.Equal(s.MadeAtHome, s.World.Factory.Made.Count); // nothing was begun
        Assert.Null(s.Context.OrderQuests.Find(Key)); // and nothing compiled
        Assert.Contains(s.World.Lines, l => l == "autopilot order: o-1 errand order.g1.1: item g1.1: done: already: scripted: g1.1 is already true");
    }

    [Fact]
    public void An_errand_orders_first_refused_item_ends_it_refused_by_that_items_token_naming_the_item()
    {
        var s = AtHome();
        s.Kind.AlreadyIds.Add(Buy1.Id);
        s.Kind.Refusals[Buy2.Id] = new ErrandRefusal("pack-full", "scripted: no slot for it");
        s.Kind.Refusals[Wear3.Id] = new ErrandRefusal("not-held", "scripted: never read, an earlier item is refused first");
        var (order, ask) = Order(Buy1, Buy2, Wear3);

        Assert.Null(s.Autopilot.OrderErrandAtHome(s.World.Trip.View, order, ask));

        Assert.Equal((ScenarioOrderState.Failed, "refused:pack-full"), (order.State, order.Outcome));
        Assert.Contains("item g1.2 (buy 6353 2): pack-full: scripted: no slot for it", order.Detail, StringComparison.Ordinal);
        Assert.Equal([Buy2.Id], s.Kind.BeforeAsked); // the item already true is not asked; the first refusal ends the checks
        Assert.Equal(["already", "pack-full", AutopilotScenario.NotReachedName], Names(s.Autopilot.ErrandResultsOf(Key)));
        Assert.Equal(s.MadeAtHome, s.World.Factory.Made.Count);
    }

    [Fact]
    public void An_errand_order_over_its_pack_line_runs_a_trip_first_and_waits_and_with_its_trip_made_it_is_taken()
    {
        var s = AtHome(spec => Ends(spec, ok: true, "steps=1/1 done=yes xp=+0 reward_line=0 timer=none ok=yes fail=none"));
        var state = s.World.Trip.Vendor.State;
        for (var i = 0; PackView.MainPackFree(state) > 0 && i < 200; i++)
        {
            s.World.Trip.Own("Loot " + i, 1, VendorRig.MiscType, 10); // the pack fills: under the counters' free-slot floor
        }

        var (order, ask) = Order(Buy1);
        Assert.NotNull(s.Autopilot.OrderErrandAtHome(s.World.Trip.View, order, ask));

        Assert.Equal((ScenarioOrderState.Waiting, true), (order.State, order.TripFirst)); // not taken: it waits for its trip
        Assert.Equal(StationKinds.Logistics, s.World.Factory.Made[^1].Kind);
        Assert.Empty(Errands(s.World));
        Assert.Contains(s.World.Lines, l => l.StartsWith("autopilot order: o-1 errand order.g1.1: check before: burden ", StringComparison.Ordinal) && l.Contains("a trip first, then the errand", StringComparison.Ordinal));
        var holds = OrderSaleHolds.For(state);
        Assert.Equal(Key, holds.HolderOf(Ware)); // the trip's sale never offers what the order names

        s.Autopilot.FreeSlotsForTest = 100; // the errand room reads room enough: no sale is asked again for it
        Assert.NotNull(s.Autopilot.OrderErrandAtHome(s.World.Trip.View, order, ask)); // its trip made: the take reads every item again
        Assert.Equal(ScenarioOrderState.Taken, order.State);
        Assert.Null(holds.HolderOf(Ware)); // the take that reads again releases the hold

        var again = AtHome(spec => Ends(spec, ok: true, "steps=1/1 done=yes xp=+0 reward_line=0 timer=none ok=yes fail=none"));
        var (made, second) = Order(Buy1);
        made.TripFirst = true; // its trip was made: the pack is not read again for it
        var againState = again.World.Trip.Vendor.State;
        for (var i = 0; PackView.MainPackFree(againState) > 0 && i < 200; i++)
        {
            again.World.Trip.Own("Loot " + i, 1, VendorRig.MiscType, 10);
        }

        Assert.NotNull(again.Autopilot.OrderErrandAtHome(again.World.Trip.View, made, second));
        Assert.Equal((ScenarioOrderState.Taken, "known-state"), (made.State, made.TakenAt));
    }

    // ------------------------------------------------------------------------------------------------ B19: the act

    [Fact]
    public void An_errand_order_compiles_one_quest_into_the_book_takes_and_runs_it_from_home_with_the_turns_live_reads()
    {
        var s = AtHome(spec => Ends(spec, ok: true, "steps=2/2 done=yes xp=+0 reward_line=0 timer=none ok=yes fail=none"));
        var (order, ask) = Order(Buy1, Wear3);

        Assert.NotNull(s.Autopilot.OrderErrandAtHome(s.World.Trip.View, order, ask));

        Assert.Equal((ScenarioOrderState.Taken, "known-state"), (order.State, order.TakenAt));
        var booked = s.Context.OrderQuests.Find(Key);
        Assert.NotNull(booked);
        Assert.True(booked.Compiled);
        Assert.Equal([QuestStepKind.Buy, QuestStepKind.Wear], booked.Steps.Select(st => st.Kind));
        var turn = s.Kind.Turns[0];
        var state = s.World.Trip.View.State;
        var expected = EverySpellPlan.ReserveOf(s.Autopilot.Ground, turn.Level, s.Context.Facts.BuffBotOn?.Invoke() ?? false, s.Context.Facts.EverySpellVilla, state.HouseStatus, 0, "nothing", DrinkDitch.Now(state, s.Context.Spells, out _)).Total;
        Assert.Equal(expected, turn.Reserve); // decision E9: the trip's own rule, read live at the take
        Assert.Equal(expected, booked.Steps[0].KeepCoin); // carried by the buy's plan
        Assert.Equal(TownNetworkTrip.InputOf(state, s.Context), turn.Town);
        Assert.Same(s.Autopilot.Ground, turn.Ground);

        s.World.Run(s.Autopilot, a => a.State != AutopilotState.Trip || a.StopName is not null, 4000);

        var spec = Assert.Single(Errands(s.World));
        Assert.Equal(JourneyPlans.FromHome, spec.Arguments[JourneyPlans.FromArgument]);
        Assert.Equal(["done", "done"], Names(s.Autopilot.ErrandResultsOf(Key)));
        Assert.Contains(s.World.Lines, l => l == "autopilot order: o-1 errand order.g1.1: item g1.3: done: done: scripted: g1.3 is shown done");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_persons_equip_item_reaches_the_compiled_wear_step_as_a_persons_wear_and_a_models_does_not(bool person)
    {
        var s = AtHome(spec => Ends(spec, ok: true, "steps=1/1 done=yes xp=+0 reward_line=0 timer=none ok=yes fail=none"));
        s.Autopilot.ErrandCompileForTest = null; // the real compiler, over the scripted kind's plan
        var (order, ask) = Order(new ErrandItem("g1.1", "equip", ["0x80001234", "pin"], "equip 0x80001234 pin", person));

        Assert.NotNull(s.Autopilot.OrderErrandAtHome(s.World.Trip.View, order, ask));

        Assert.Equal(ScenarioOrderState.Taken, order.State);
        var wear = Assert.Single(s.Context.OrderQuests.Find(Key)!.Steps);
        Assert.Equal((QuestStepKind.Wear, 0x80001234u, person), (wear.Kind, wear.ItemGuid, wear.PersonWear)); // the station's guard reads it: a person's wear takes a pinned piece off, warned
    }

    [Fact]
    public void A_compiled_success_is_no_turn_in()
    {
        var s = AtHome(spec => Ends(spec, ok: true, "steps=1/1 done=yes xp=+0 reward_line=0 timer=none ok=yes fail=none"));
        var turnIns = s.Autopilot.TurnIns; // the tusk's turn-in that brought her home
        var (order, ask) = Order(Buy1);

        Assert.NotNull(s.Autopilot.OrderErrandAtHome(s.World.Trip.View, order, ask));
        s.World.Run(s.Autopilot, a => a.State != AutopilotState.Trip || a.StopName is not null, 4000);

        Assert.Single(Errands(s.World));
        Assert.Contains(s.World.Lines, l => l.StartsWith("autopilot quest: ended key=order.g1.1 ok=yes done=yes", StringComparison.Ordinal));
        Assert.Equal(turnIns, s.Autopilot.TurnIns);
        Assert.Equal(0, s.Autopilot.LadderErrands);
    }

    [Fact]
    public void A_compiled_failure_is_not_remembered_failed_this_run_and_goes_home_by_the_orders_road_with_no_recovery_spent()
    {
        var s = AtHome(spec => Ends(spec, ok: false, "steps=0/2 done=no xp=+0 reward_line=0 timer=none ok=no fail=buy:purse-short"));
        var (order, ask) = Order(Buy1, Wear3);

        Assert.NotNull(s.Autopilot.OrderErrandAtHome(s.World.Trip.View, order, ask));
        s.World.Run(s.Autopilot, a => a.State != AutopilotState.Trip || a.StopName is not null, 4000);
        s.World.Run(s.Autopilot, a => a.State == AutopilotState.KnownState || a.StopName is not null, 4000);

        Assert.Null(s.Autopilot.StopName);
        Assert.False(s.Autopilot.QuestSetAside(Key));
        Assert.Equal(0, s.Autopilot.SeatCarry.WatchdogRecoveries); // never the station failure's budget
        Assert.Contains(s.World.Lines, l => l.StartsWith("autopilot quest: quest order failed: key=order.g1.1 stop=failed:quest:order.g1.1:buy:purse-short", StringComparison.Ordinal) && l.Contains("a compiled order errand", StringComparison.Ordinal));
        Assert.Equal(["buy:purse-short", AutopilotScenario.NotReachedName], Names(s.Autopilot.ErrandResultsOf(Key)));
    }

    [Fact]
    public void A_survival_leave_out_of_a_compiled_errand_is_not_remembered_failed_this_run()
    {
        var run = new Endless();
        var (w, autopilot) = TrophyQuestTests.MakeClimber(output, tusk: false, spec => spec.Arguments[JourneyPlans.QuestArgument] == Key ? run : null, prepare: ReadVitals);
        var kind = new Kind();
        autopilot.ErrandKindsForTest = _ => kind;
        autopilot.ErrandCompileForTest = Compiler();
        var order = new ScenarioOrder("o-1", ScenarioOrderKind.Errand, Key) { Errand = new ErrandAsk(Key, [Buy1]) };
        Assert.Null(autopilot.AskOrder(order));
        w.Run(autopilot, a => (a.State == AutopilotState.Trip && run.Steps >= 2) || order.Ended || a.StopName is not null, 20000, _ => AnswerWieldsAndModes(w));
        Assert.Equal(ScenarioOrderState.Taken, order.State); // the order's compiled errand runs

        var bars = new Bars(w);
        bars.Health(40);
        bars.Mana(5);
        bars.Hit();
        w.Run(autopilot, a => a.State != AutopilotState.Trip, 3000, _ =>
        {
            AnswerWieldsAndModes(w);
            bars.Hit();
        });

        Assert.Equal(1, autopilot.SurvivalLeaves);
        Assert.Contains(w.Lines, l => l.StartsWith("survival: trip: leave: nomana: ", StringComparison.Ordinal) && l.Contains($"ends by name failed:quest:{Key}:retreat:no-mana", StringComparison.Ordinal));
        Assert.False(autopilot.QuestSetAside(Key)); // decision E14: a compiled errand is never set aside
        Assert.True(order.Cut); // a leave is a cut: the order is taken again under the same key
    }

    /// <summary>A compiled errand's station that works until it is cut (the survival layer's leave ends it).</summary>
    private sealed class Endless : IStationRun
    {
        public int Steps { get; private set; }

        public string Name => "quest";

        public string Stage => "endless";

        public string? Failure => null;

        public double? WhereMaxMetres => null;

        public long Unmatched => 0;

        public bool Ok => false;

        public ScenarioStatus Step(IGameSessionView session, double now)
        {
            Steps++;
            return ScenarioStatus.Running;
        }

        public string VerdictFields() => $"key={Key} from=home steps=0/1 done=no ok=no fail=none";
    }

    /// <summary>Her vitals (health and mana) as the survival layer's own tests set them, and the hit that makes the layer read them.</summary>
    private sealed class Bars(ApWorld w)
    {
        private const uint HealthCurrent = 2, ManaCurrent = 6; // ACE's Vital ids (PropertyAttribute2nd) of the current health and mana

        private byte _sequence;

        public void Mana(uint points) => w.Trip.Vendor.R.Raw(Lifestone.Tests.Shared.Net.AceWireWriters.PrivateUpdateAttribute2ndLevel(++_sequence, ManaCurrent, points));

        public void Health(uint points) => w.Trip.Vendor.R.Raw(Lifestone.Tests.Shared.Net.AceWireWriters.PrivateUpdateAttribute2ndLevel(++_sequence, HealthCurrent, points));

        public void Hit() => w.Trip.Vendor.R.Server((p, seq) => Lifestone.Tests.Shared.Net.AceM3Writers.DefenderNotification(p, seq, "Tusker Guard", 4, 0.1, 1, 4, false, 0));
    }

    /// <summary>Her vitals read (each maximum 100), the book known, Life Magic and Item Enchantment read (as the survival layer's own tests set her).</summary>
    private static void ReadVitals(ApWorld w)
    {
        var r = w.Trip.Vendor.H.R;
        r.Reducer.OnPlayerDescription(
            r.Context,
            new GameEventHeader(WorldActionRig.Player, 90, GameEventTypes.PlayerDescription),
            new PlayerDescriptionMsg { Inventory = [.. w.Trip.View.State.Self.Inventory.Pack.Select(e => new ContentDesc(e.Guid, e.ContainerType))], Vitals = [new VitalDesc(1, 100, 0, 0, 100), new VitalDesc(3, 100, 0, 0, 100), new VitalDesc(5, 100, 0, 0, 100)] });
        w.Trip.Vendor.State.Self.Spellbook.IsKnown = true;
        var skills = w.Trip.Vendor.State.Self.Qualities.Skills;
        skills[MageTemplate.LifeMagic] = new SkillDesc(MageTemplate.LifeMagic, 21, 1, 2u, 0, 0u, 0, 0);
        skills[MageTemplate.ItemEnchantment] = new SkillDesc(MageTemplate.ItemEnchantment, 21, 1, 2u, 0, 0u, 0, 0);
    }

    [Fact]
    public void An_errand_whose_compiled_key_the_book_lacks_ends_failed_not_in_book_and_begins_nothing()
    {
        var s = AtHome();
        s.Autopilot.ErrandCompileForTest = Compiler(keyAs: "order.other.1"); // a compiler's defect: the quest carries another key
        var (order, ask) = Order(Buy1);

        Assert.Null(s.Autopilot.OrderErrandAtHome(s.World.Trip.View, order, ask));

        Assert.Equal((ScenarioOrderState.Failed, "failed:errand:order.g1.1:not-in-book"), (order.State, order.Outcome));
        Assert.Contains("order.other.1", order.Detail, StringComparison.Ordinal);
        Assert.Equal(s.MadeAtHome, s.World.Factory.Made.Count);
    }

    [Fact]
    public void An_errand_whose_compiled_text_the_loader_refuses_ends_failed_compile_with_the_json_path()
    {
        var s = AtHome();
        s.Autopilot.ErrandCompileForTest = (key, _, _, _, _) => throw new QuestFileException(key + ".json", "$.steps[0].item.wcid", "is null with no todo");
        var (order, ask) = Order(Buy1);

        Assert.Null(s.Autopilot.OrderErrandAtHome(s.World.Trip.View, order, ask));

        Assert.Equal((ScenarioOrderState.Failed, "failed:errand:order.g1.1:compile:$.steps[0].item.wcid"), (order.State, order.Outcome));
        Assert.Null(s.Context.OrderQuests.Find(Key));
        Assert.Equal(s.MadeAtHome, s.World.Factory.Made.Count);
    }

    [Fact]
    public void An_errand_its_own_check_holds_ends_failed_held()
    {
        var s = AtHome();
        s.Autopilot.RequestStop("test"); // a stop is due: the errand waits for the stop's own way home
        var (order, ask) = Order(Buy1);

        Assert.Null(s.Autopilot.OrderErrandAtHome(s.World.Trip.View, order, ask));

        Assert.Equal((ScenarioOrderState.Failed, "failed:held"), (order.State, order.Outcome));
        Assert.Contains(s.World.Lines, l => l.StartsWith("autopilot quest: key=order.g1.1: a stop rule is due", StringComparison.Ordinal));
        Assert.Empty(Errands(s.World));
    }

    [Fact]
    public void An_equip_of_a_weenie_an_earlier_buy_brings_is_left_to_its_wear_step_at_the_take()
    {
        var s = AtHome(spec => Ends(spec, ok: true, "steps=2/2 done=yes xp=+0 reward_line=0 timer=none ok=yes fail=none"));
        s.Kind.Refusals[Wear3.Id] = new ErrandRefusal("not-held", "scripted: no copy held before the buy runs");
        var (order, ask) = Order(Buy1, Wear3); // buy 6353, then equip 6353

        Assert.NotNull(s.Autopilot.OrderErrandAtHome(s.World.Trip.View, order, ask));

        Assert.Equal((ScenarioOrderState.Taken, "known-state"), (order.State, order.TakenAt));
        Assert.Equal([QuestStepKind.Buy, QuestStepKind.Wear], s.Context.OrderQuests.Find(Key)!.Steps.Select(st => st.Kind));
        Assert.Contains(s.World.Lines, l => l.StartsWith("autopilot order: o-1 errand order.g1.1: check before: item g1.3 (equip 6353): not-held is left to its wear step: item g1.1 brings weenie 6353", StringComparison.Ordinal));
    }

    [Fact]
    public void A_give_or_a_use_of_a_weenie_an_earlier_buy_brings_is_left_to_its_step_at_the_take()
    {
        var s = AtHome(spec => Ends(spec, ok: true, "steps=3/3 done=yes xp=+0 reward_line=0 timer=none ok=yes fail=none"));
        var give = new ErrandItem("g1.2", "give", ["the-clerk", "6353"], "give the-clerk 6353");
        var use = new ErrandItem("g1.3", "use", ["the-chest", "6353"], "use the-chest 6353");
        s.Kind.Refusals[give.Id] = new ErrandRefusal("not-held", "scripted: no copy held before the buy runs");
        s.Kind.Refusals[use.Id] = new ErrandRefusal("not-held", "scripted: no copy held before the buy runs");
        var (order, ask) = Order(Buy1, give, use);

        Assert.NotNull(s.Autopilot.OrderErrandAtHome(s.World.Trip.View, order, ask));

        Assert.Equal((ScenarioOrderState.Taken, "known-state"), (order.State, order.TakenAt));
        Assert.Equal([QuestStepKind.Buy, QuestStepKind.Give, QuestStepKind.Use], s.Context.OrderQuests.Find(Key)!.Steps.Select(st => st.Kind));
        Assert.Contains(s.World.Lines, l => l.StartsWith("autopilot order: o-1 errand order.g1.1: check before: item g1.2 (give the-clerk 6353): not-held is left to its step: item g1.1 brings weenie 6353", StringComparison.Ordinal));
        Assert.Contains(s.World.Lines, l => l.StartsWith("autopilot order: o-1 errand order.g1.1: check before: item g1.3 (use the-chest 6353): not-held is left to its step: item g1.1 brings weenie 6353", StringComparison.Ordinal));
    }

    [Fact]
    public void A_give_of_a_weenie_nothing_earlier_brings_is_still_refused_not_held()
    {
        var s = AtHome();
        var give = new ErrandItem("g1.2", "give", ["the-clerk", "6354"], "give the-clerk 6354"); // the buy brings 6353, not 6354
        s.Kind.Refusals[give.Id] = new ErrandRefusal("not-held", "scripted: none held");
        var (order, ask) = Order(Buy1, give);

        Assert.Null(s.Autopilot.OrderErrandAtHome(s.World.Trip.View, order, ask));

        Assert.Equal((ScenarioOrderState.Failed, "refused:not-held"), (order.State, order.Outcome));
        Assert.Equal(s.MadeAtHome, s.World.Factory.Made.Count);
    }

    [Fact]
    public void A_go_whose_act_is_already_true_at_the_take_is_already_too_and_walks_nowhere()
    {
        var s = AtHome();
        var go = new ErrandItem("g1.1", "go", ["holtburg"], "go holtburg");
        var buy = new ErrandItem("g1.2", "buy", ["6353", "5"], "buy 6353 5");
        s.Kind.AlreadyIds.Add(buy.Id); // she holds the count: the buy plans no step, so the go before it has no purpose
        var (order, ask) = Order(go, buy);

        Assert.Null(s.Autopilot.OrderErrandAtHome(s.World.Trip.View, order, ask));

        Assert.Equal((ScenarioOrderState.Done, "done:already"), (order.State, order.Outcome));
        var results = s.Autopilot.ErrandResultsOf(Key)!;
        Assert.Equal(["already", "already"], Names(results));
        Assert.Contains("item g1.2", results[0].Detail, StringComparison.Ordinal); // the go names the act whose evidence stands for it
        Assert.Empty(s.Kind.BeforeAsked);
        Assert.Null(s.Context.OrderQuests.Find(Key));
        Assert.Equal(s.MadeAtHome, s.World.Factory.Made.Count);
    }

    [Fact]
    public void A_go_before_an_already_true_act_plans_nothing_while_the_rest_of_the_errand_runs()
    {
        var s = AtHome(spec => Ends(spec, ok: true, "steps=1/1 done=yes xp=+0 reward_line=0 timer=none ok=yes fail=none"));
        var go = new ErrandItem("g1.1", "go", ["holtburg"], "go holtburg");
        var buy = new ErrandItem("g1.2", "buy", ["6353", "5"], "buy 6353 5");
        s.Kind.AlreadyIds.Add(buy.Id);
        var (order, ask) = Order(go, buy, Wear3);

        Assert.NotNull(s.Autopilot.OrderErrandAtHome(s.World.Trip.View, order, ask));

        Assert.Equal([QuestStepKind.Wear], s.Context.OrderQuests.Find(Key)!.Steps.Select(st => st.Kind)); // the go plans no walk
        Assert.Equal([Wear3.Id], s.Kind.BeforeAsked);
    }

    [Fact]
    public void A_get_and_a_buy_of_one_weenie_buy_no_more_than_the_orders_have()
    {
        var vendor = PlaceStands.Vendors.First(v => v.PlaceKey == TravelRoutes.Default.StartPlace && v.Sells.Count > 0); // a routed home vendor and its first ware, by the profiles
        var ware = vendor.Sells[0].Wcid.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var s = AtHome(spec => Ends(spec, ok: true, "steps=4/4 done=yes xp=+0 reward_line=0 timer=none ok=yes fail=none"));
        s.Autopilot.ErrandKindsForTest = kind => new RealPlans(InstructionKinds.Find(kind)!.Errand!); // the real rows' plans, the facts before scripted away
        var (order, ask) = Order(new ErrandItem("g1.1", "get", [ware, "1"], $"get {ware} 1"), new ErrandItem("g1.2", "buy", [ware, "3"], $"buy {ware} 3"));
        Assert.Equal(0, s.Autopilot.TurnOf(s.World.Trip.View).Held(vendor.Sells[0].Wcid));

        Assert.NotNull(s.Autopilot.OrderErrandAtHome(s.World.Trip.View, order, ask));

        var buys = s.Context.OrderQuests.Find(Key)!.Steps.Where(st => st.Kind == QuestStepKind.Buy).ToList();
        Assert.Equal(3, buys.Sum(b => b.Count!.Value)); // have is absolute: the get's one is part of the buy's three
    }

    /// <summary>A row's real plan and proof with its facts before scripted away (nothing refused, nothing already true).</summary>
    private sealed class RealPlans(IErrandKind real) : IErrandKind
    {
        public ErrandRefusal? Before(OrderTurn turn, ErrandItem item) => null;

        public ErrandEvidence? Already(OrderTurn turn, ErrandItem item) => null;

        public IReadOnlyList<ErrandStepPlan> Plan(OrderTurn turn, ErrandItem item) => real.Plan(turn, item);

        public ErrandEvidence? Proof(OrderTurn turn, ErrandItem item, bool stepsPassed) => real.Proof(turn, item, stepsPassed);
    }

    [Fact]
    public void An_equip_by_guid_is_held_at_the_take_or_refused_not_held_even_after_a_buy()
    {
        var s = AtHome();
        var byGuid = new ErrandItem("g1.3", "equip", ["0x80001234"], "equip 0x80001234");
        s.Kind.Refusals[byGuid.Id] = new ErrandRefusal("not-held", "scripted: the guid is not held");
        var (order, ask) = Order(Buy1, byGuid);

        Assert.Null(s.Autopilot.OrderErrandAtHome(s.World.Trip.View, order, ask));

        Assert.Equal((ScenarioOrderState.Failed, "refused:not-held"), (order.State, order.Outcome));
        Assert.Equal(s.MadeAtHome, s.World.Factory.Made.Count);
    }

    [Fact]
    public void The_warnings_read_at_the_take_and_at_the_steps_reach_the_item_that_owns_them_each_a_warn_line()
    {
        const string AtStep = "took-off: 'Keeper Hat' 0x80000601 (cantrips: Major Strength)";
        var s = AtHome(spec => Ends(spec, ok: true, "steps=2/2 done=yes xp=+0 reward_line=0 timer=none ok=yes fail=none " + QuestRun.WarningsFieldOf([(1, AtStep)])));
        s.Kind.Warns[Wear3.Id] = ["keeps-great-cantrip:0x80000601: scripted: the guard's words"];
        var (order, ask) = Order(Buy1, Wear3);

        Assert.NotNull(s.Autopilot.OrderErrandAtHome(s.World.Trip.View, order, ask));
        s.World.Run(s.Autopilot, a => a.State != AutopilotState.Trip || a.StopName is not null, 4000);

        var results = s.Autopilot.ErrandResultsOf(Key)!;
        Assert.Equal(["done", "done"], Names(results));
        Assert.Null(results[0].Warnings); // the buy ran past nothing
        Assert.Equal(["keeps-great-cantrip:0x80000601: scripted: the guard's words", AtStep], results[1].Warnings);
        Assert.Contains(s.World.Lines, l => l == "autopilot order: o-1 errand order.g1.1: item g1.3: step take: warning: keeps-great-cantrip:0x80000601: scripted: the guard's words");
        Assert.Contains(s.World.Lines, l => l == "autopilot order: o-1 errand order.g1.1: item g1.3: step 1: warning: " + AtStep);
    }

    [Fact]
    public void The_per_item_results_put_each_steps_warnings_on_the_item_whose_steps_hold_it()
    {
        ErrandItem[] items = [Buy1, new("g1.2", "go", ["holtburg"], "go holtburg"), new("g1.3", "equip", ["6353"], "equip 6353")];
        (string, int, int)[] map = [("g1.1", 0, 1), ("g1.2", 2, 2), ("g1.3", 3, 3)];
        var take = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal) { ["g1.3"] = ["held-back: at the take"] };
        var fields = "steps=4/4 done=yes ok=yes fail=none " + QuestRun.WarningsFieldOf([(1, "purse-reserve: at step 1"), (3, "took-off: at step 3")]);

        var results = AutopilotScenario.ResultsOf(items, map, new Dictionary<string, ErrandEvidence>(), $"key={Key} from=home {fields}", (_, passed) => passed ? new ErrandEvidence("done", "shown") : null, take);

        Assert.Equal(["done", "done", "done"], Names(results));
        Assert.Equal(["purse-reserve: at step 1"], results[0].Warnings); // step 1 is the buy item's second step
        Assert.Null(results[1].Warnings);
        Assert.Equal(["held-back: at the take", "took-off: at step 3"], results[2].Warnings); // the take's first, then the step's

        var refused = AutopilotScenario.ResultsOf(items, map, new Dictionary<string, ErrandEvidence>(), $"key={Key} from=home steps=0/4 done=no ok=no fail=buy:purse-short", (_, _) => null, take);
        Assert.Equal(["buy:purse-short", AutopilotScenario.NotReachedName, AutopilotScenario.NotReachedName], Names(refused));
        Assert.All(refused, r => Assert.Null(r.Warnings)); // an item never reached ran past nothing
    }

    // ------------------------------------------------------------------------------------------------ B16 and G1: the book wherever a quest is read by key

    [Fact]
    public void A_book_errand_that_buys_sells_first()
    {
        var s = AtHome();
        s.Autopilot.FreeSlotsForTest = 0; // the errand room reads no free slot for what the buy brings
        var (order, ask) = Order(Buy1);

        Assert.NotNull(s.Autopilot.OrderErrandAtHome(s.World.Trip.View, order, ask));

        Assert.Same(AutopilotScenario.ErrandRoomTripSpec, s.World.Factory.Made[^1]); // the sale before the errand
        Assert.Empty(Errands(s.World));
        Assert.Contains(s.World.Lines, l => l.StartsWith("autopilot quest: key=order.g1.1: errand room: check before: ", StringComparison.Ordinal) && l.Contains("trigger=errand-room", StringComparison.Ordinal));
    }

    [Fact]
    public void The_sale_before_a_compiled_errand_holds_every_item_the_order_names_and_the_detail_names_the_sale()
    {
        var s = AtHome(errand: spec => Ends(spec, ok: true, "steps=3/3 done=yes xp=+0 reward_line=0 timer=none ok=yes fail=none"), logistics: (spec, _) => ReferenceEquals(spec, AutopilotScenario.ErrandRoomTripSpec)
            ? new ScriptedRun(spec.Name, _ => ScenarioStatus.Succeeded, () => "sold=1 bought=0")
            : null);
        s.Autopilot.FreeSlotsForTest = 0; // the errand room reads no free slot for what the buy brings: the sale first
        var give = new ErrandItem("g1.2", "give", ["the-clerk", "6354"], "give the-clerk 6354"); // a held loot item the order gives
        var (order, ask) = Order(Buy1, give, Wear3);
        var holds = OrderSaleHolds.For(s.World.Trip.View.State);

        Assert.NotNull(s.Autopilot.OrderErrandAtHome(s.World.Trip.View, order, ask));

        Assert.Same(AutopilotScenario.ErrandRoomTripSpec, s.World.Factory.Made[^1]);
        Assert.Equal((Key, Key), (holds.HolderOf(Ware), holds.HolderOf(6354))); // the ware it buys and wears, and the item it gives
        Assert.Contains("a sale trip first", order.Detail, StringComparison.Ordinal);
        Assert.Contains("trigger=errand-room", order.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("compiled quest runs", order.Detail, StringComparison.Ordinal);

        s.World.Run(s.Autopilot, a => Errands(s.World).Length > 0 || a.StopName is not null, 4000);

        Assert.Single(Errands(s.World)); // the sale ended well: the errand runs
        Assert.Null(holds.HolderOf(Ware)); // and the hold is released with the sale's call
        Assert.Contains("compiled quest runs", order.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void A_book_entry_gone_when_the_sale_first_ends_is_named_not_in_book_and_no_station_begins()
    {
        var s = AtHome(logistics: (spec, context) => ReferenceEquals(spec, AutopilotScenario.ErrandRoomTripSpec)
            ? new ScriptedRun(spec.Name, _ =>
            {
                context.OrderQuests.Remove(Key); // the entry is gone by the time the errand is asked again
                return ScenarioStatus.Succeeded;
            }, () => "sold=1 bought=0")
            : null);
        s.Autopilot.FreeSlotsForTest = 0;
        var (order, ask) = Order(Buy1);

        Assert.NotNull(s.Autopilot.OrderErrandAtHome(s.World.Trip.View, order, ask));
        s.World.Run(s.Autopilot, a => a.State is not (AutopilotState.Trip or AutopilotState.Buff) || a.StopName is not null, 4000); // a line of her pass down at home is cast before the errand is asked (m6-pass-before-errand)

        Assert.Empty(Errands(s.World)); // never the quest station, whose start would fault the host on the miss
        Assert.Contains(s.World.Lines, l => l.StartsWith("autopilot quest: key=order.g1.1: not-in-book: ", StringComparison.Ordinal));

        // A trip begun at home owes no pass by its own read; with lines of her pass down and the errand waiting, the pass runs first (m6-pass-before-errand), then the errand is asked.
        var lines = s.World.Lines.ToList();
        var pass = lines.FindIndex(l => l.StartsWith("ladder: pass: check before: the trip ended at home with ", StringComparison.Ordinal) && l.EndsWith(" waits: the pass runs first, then what waits (m6-pass-before-errand)", StringComparison.Ordinal));
        var asked = lines.FindIndex(l => l.StartsWith("autopilot quest: key=order.g1.1: not-in-book: ", StringComparison.Ordinal));
        Assert.True(pass >= 0 && pass < asked, $"{pass} {asked}");
        Assert.Null(s.Autopilot.StopName);
    }

    // ------------------------------------------------------------------------------------------------ B20: the per-item results

    [Theory]
    [InlineData("steps=3/3 done=yes ok=yes fail=none", "", "already,done,done,done")]
    [InlineData("steps=0/3 done=no ok=no fail=buy:purse-short", "", "already,buy:purse-short,not-reached,not-reached")]
    [InlineData("steps=1/3 done=no ok=no fail=go:hop:edge-x", "", "already,done,go:hop:edge-x,not-reached")]
    [InlineData("steps=2/3 done=no ok=no fail=wear:not-worn", "", "already,done,done,wear:not-worn")]
    [InlineData("steps=3/3 done=yes ok=yes fail=none", "g1.4", "already,done,done,equip:proof")]
    [InlineData("steps=2/3 done=no ok=no fail=none", "", "already,done,done,not-done")]
    [InlineData("done=no ok=no fail=buy:refused", "", "already,buy:refused,not-reached,not-reached")]
    public void The_per_item_results_read_the_stations_steps_and_fail_fields_and_each_items_live_proof(string fields, string unproved, string expected)
    {
        ErrandItem[] items = [Buy1, new("g1.2", "buy", ["6353", "2"], "buy 6353 2"), new("g1.3", "go", ["holtburg"], "go holtburg"), new("g1.4", "equip", ["6353"], "equip 6353")];
        (string, int, int)[] map = [("g1.1", 0, -1), ("g1.2", 0, 0), ("g1.3", 1, 1), ("g1.4", 2, 2)];
        var already = new Dictionary<string, ErrandEvidence>(StringComparer.Ordinal) { ["g1.1"] = new("already", "held at the take") };
        var proved = new List<(string, bool)>();

        var results = AutopilotScenario.ResultsOf(items, map, already, $"key={Key} from=home {fields} xp=+0", (item, passed) =>
        {
            proved.Add((item.Id, passed));
            return passed && item.Id != unproved ? new ErrandEvidence("done", "shown") : null;
        });

        Assert.Equal(expected.Split(','), Names(results));
        Assert.Equal(results.Select(r => r.Name is "done" or "already"), results.Select(r => r.Done));
        Assert.All(proved, p => Assert.True(p.Item2)); // a proof is read only for an item whose steps passed
    }

    // ------------------------------------------------------------------------------------------------ B22: the live step

    [Fact]
    public void The_errand_step_is_the_compiled_quest_runs_current_step_and_null_when_no_compiled_quest_runs()
    {
        QuestRun? running = null;
        JourneyContext? context = null;
        var s = AtHome(spec =>
        {
            var quest = context!.OrderQuests.Find(Key)!;
            running = new QuestRun(context, quest, JourneyPlans.FromHome, null);
            return running;
        });
        context = s.Context;
        Assert.Null(s.Autopilot.ErrandStep); // no errand runs

        var (order, ask) = Order(Buy1);
        Assert.NotNull(s.Autopilot.OrderErrandAtHome(s.World.Trip.View, order, ask));
        s.World.Run(s.Autopilot, a => a.CurrentRun is QuestRun || a.State != AutopilotState.Trip || a.StopName is not null, 4000);

        Assert.Same(running, s.Autopilot.CurrentRun);
        Assert.Equal(running!.CurrentStep, s.Autopilot.ErrandStep); // the quest engine's item B3 sets the run's step; the scenario reads it, never a copy
        s.Autopilot.RequestStop("test");
        s.World.Run(s.Autopilot, a => a.State != AutopilotState.Trip || a.StopName is not null, 4000);
        Assert.Null(s.Autopilot.ErrandStep); // no quest station runs any more
    }
}
