using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using ErrandKinds = Lifestone.Client.Session.Autopilot.Instructions.Kinds;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>The quest the run's Trip state runs now (<see cref="AutopilotScenario.QuestRunning"/>).</summary>
/// <param name="Key">The quest's key: a catalog key, or an order's compiled errand.</param>
/// <param name="Step">The 0-based index of the step its quest run is at, or null between steps.</param>
public readonly record struct QuestRunningNow(string Key, int? Step);

/// <summary>
/// M7 S5 (docs/instructions.md section 3): an errand order's scenario side. The take reads each item live (<see cref="OrderTurn"/>), compiles the rest into one quest, puts it in the journey's order quest book and starts it as an
/// errand from home; the end names each item's result. <see cref="QuestOf"/> is the one key-to-quest read of the scenario: the book first, then the catalog.
/// <list type="number">
/// <item><b>Check before</b>, at the home known state (<see cref="OrderErrandAtHome"/>): each item's <c>Already</c> (an item the world already shows done leaves the plan, and so does a go whose act is already true; all of them:
/// the order ends <c>done:already</c>), then each remaining item's <c>Before</c> (the first refusal ends the order <c>refused:&lt;token&gt;</c>, naming the item; the <c>not-held</c> of an equip by weenie, a give or a use is left to
/// its step when an earlier buy or get of the errand brings the weenie, <see cref="ErrandKinds.Buy.BroughtBy"/>) and the risks it runs past (owner ruling 5: <see cref="ErrandKinds.IErrandWarnings"/>, a Warn line each at the take
/// and a warning on the item's result), then the pack (over the load line or short of slots: a trip first, the order waits for it, and the take after it reads every item again).</item>
/// <item><b>Act</b>: each item's <c>Plan</c>, a buy less what an earlier item of the errand buys of the same weenie first, one compiled quest (<see cref="ErrandCompiler.Compile"/>), the book, the take, and the errand from home
/// (<see cref="StartErrand"/>, <see cref="QuestThen.Home"/>): no known state between the fused steps, and the group ends at home. A key the book lacks never starts (<c>failed:errand:&lt;key&gt;:not-in-book</c>): a miss at the quest
/// station's start would fault the host. A sale before the errand (the pack's trip, or the errand room's) never offers an item the order names (<see cref="OrderSaleHolds"/>), so the take's reads stand across it.</item>
/// <item><b>Check after</b>, in the frame the quest station ended (<see cref="QuestEnded"/>): each item's result from the station's <c>steps=</c>, <c>fail=</c> and <c>warnings=</c> and each item's live <c>Proof</c> (<see cref="ErrandResults"/>),
/// logged by id and handed to the order (<see cref="OnErrandResults"/>). A compiled success counts no turn-in and a failure sets nothing aside (decision E14).</item>
/// </list>
/// </summary>
public sealed partial class AutopilotScenario
{
    /// <summary>The token of an errand whose compiled quest the order quest book lacks (risk G1): <c>failed:errand:&lt;key&gt;:not-in-book</c>.</summary>
    internal const string NotInBookToken = "not-in-book";

    /// <summary>The planned needs an ordered buy's reserve carries (decision E9: the trip's own reserve with nothing planned).</summary>
    private const string OrderBuyPlanned = "nothing planned: an order's buy keeps the trip's own reserve (decision E9)";

    /// <summary>Each compiled errand's take, by key: the order, its items, its step map and what was already true (<see cref="ErrandResults"/> reads it at the end).</summary>
    private readonly Dictionary<string, ErrandTake> _errandTakes = new(StringComparer.Ordinal);

    /// <summary>Each errand's last results, by key: at a take that ended it (done:already, refused) or at its quest station's end.</summary>
    private readonly Dictionary<string, IReadOnlyList<ErrandItemResult>> _errandResults = new(StringComparer.Ordinal);

    /// <summary>One errand's take: its order's id, its items, which steps each owns, the evidence of the items already true at the take, the risks each item ran past at the take (owner ruling 5), and the order itself.</summary>
    private sealed record ErrandTake(string OrderId, ErrandAsk Ask, IReadOnlyList<(string ItemId, int First, int Last)> Map, IReadOnlyDictionary<string, ErrandEvidence> Already, IReadOnlyDictionary<string, IReadOnlyList<string>> Warned, ScenarioOrder? Order = null);

    /// <summary>The live halves a scripted test gives each errand kind (by the item's kind), else null: the registry's rows (<see cref="InstructionKinds.Find"/>, <see cref="InstructionKind.Errand"/>).</summary>
    internal Func<string, IErrandKind?>? ErrandKindsForTest { get; set; }

    /// <summary>The compiler a scripted test gives the take, else null: <see cref="ErrandCompiler.Compile"/>.</summary>
    internal Func<string, string, QuestPlace, IReadOnlyList<(ErrandItem Item, IReadOnlyList<ErrandStepPlan> Steps)>, DateTimeOffset, CompiledErrand>? ErrandCompileForTest { get; set; }

    /// <summary>The quest whose key is <paramref name="key"/>: the order quest book's compiled errand, else the run's quests (<see cref="TrophyQuests"/>, else the catalog's), else null.</summary>
    /// <param name="key">The quest's key.</param>
    internal Quest? QuestOf(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return _context.OrderQuests.Find(key) ?? (TrophyQuests ?? QuestCatalog.All).FirstOrDefault(q => q.Key == key);
    }

    /// <summary>
    /// The running errand's step index while an errand order's compiled quest runs (its quest run's <see cref="QuestRun.CurrentStep"/>: the step running, null between steps), else null: no quest station runs, the one that runs is not an
    /// order's compiled errand (its key does not start <see cref="ErrandCompiler.KeyPrefix"/>), or the run in hand is not its quest run yet (its keeper's pass, its peace). The order's owner shows it as "step n of m".
    /// </summary>
    public int? ErrandStep => _questTripActive && _questKey.StartsWith(ErrandCompiler.KeyPrefix, StringComparison.Ordinal) && _run is QuestRun run ? run.CurrentStep : null;

    /// <summary>
    /// The quest the Trip state runs now, any kind (a ladder errand, a trophy turn-in, a kill task's talk, an order's compiled errand), with the step its quest run is at (<see cref="QuestRun.CurrentStep"/>; null before the first
    /// step, between steps, or while the run in hand is not its quest run yet), else null. The live picture's <c>quests</c> sheet and goals read it (docs/instructions.md section 6).
    /// </summary>
    public QuestRunningNow? QuestRunning => _questTripActive && _questKey.Length > 0 ? new QuestRunningNow(_questKey, _run is QuestRun run ? run.CurrentStep : null) : null;

    /// <summary>The quest materials she keeps, as the villa's storage rule reads them (<see cref="VillaQuestMaterials"/>).</summary>
    public QuestMaterials QuestMaterialsKept => VillaQuestMaterials();

    /// <summary>The results the take or the end last named for the errand <paramref name="key"/>, in item order, or null (never taken, or taken and not ended by name: a cut, a death, a sale's drop).</summary>
    /// <param name="key">The compiled quest's key.</param>
    internal IReadOnlyList<ErrandItemResult>? ErrandResultsOf(string key) => _errandResults.GetValueOrDefault(key);

    /// <summary>
    /// The order's results are named (the take ended it <c>done:already</c> or <c>refused</c>, or its quest station ended): the order's owner keeps them (M7 S5: the scenario order's <c>Results</c>, set here by the part that declares
    /// it). Without that part the call is removed; the results are logged and read by <see cref="ErrandResultsOf"/> either way.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="results">Each item's result, in item order.</param>
    partial void OnErrandResults(ScenarioOrder order, IReadOnlyList<ErrandItemResult> results);

    /// <summary>
    /// An errand order at the home known state, in order: the read view (<see cref="TurnOf"/>); each item's already (all true: <c>done:already</c>); each remaining item's before (the first refusal: <c>refused:&lt;token&gt;</c>); the pack
    /// (over the load line or short of slots: a trip first, the order waits); each item's plan; the compile (<c>failed:errand:&lt;key&gt;:compile:&lt;json path&gt;</c>); the book (<c>failed:errand:&lt;key&gt;:not-in-book</c>); the take;
    /// the errand from home (held by its own check: <c>failed:held</c>). Never a throw: every way out is named.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="order">The order.</param>
    /// <param name="ask">The order's items.</param>
    /// <returns>The errand's or the trip's start, or null when the order ended here (the known state decides as if no order were asked).</returns>
    internal ScenarioStatus? OrderErrandAtHome(IGameSessionView session, ScenarioOrder order, ErrandAsk ask)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(ask);
        var key = ask.Key;
        var here = InPack(ask) && Classify(session.State, _ground) == AutopilotPlace.Ground; // nothing to walk to or buy: it runs where she stands on the ground
        var at = $"autopilot order: {order.Id} errand {key}";
        _errandTakes.Remove(key); // a fresh take: nothing named before it stands
        _errandResults.Remove(key);
        ReleaseSaleHold(key, session.State); // the take reads every item again: a hold for a sale made before it is done
        if (ask.Items.Count == 0)
        {
            return ErrandEnds(order, key, ok: false, Failed(key, "no-items"), "check before at home: the order names no item", null);
        }

        // check before: the read view
        OrderTurn turn;
        EverySpellReserve reserve;
        try
        {
            turn = ReadTurn(session, out reserve);
        }
        catch (InvalidOperationException e)
        {
            return ErrandEnds(order, key, ok: false, Failed(key, "unread"), "check before at home: the take's read view cannot be built: " + e.Message, null);
        }

        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"{at}: check before at home: {ask.Items.Count} item(s) ({string.Join(", ", ask.Items.Select(i => i.Id + " " + i.Do))}); level {turn.Level}, body place {turn.BodyPlace ?? "none"}, {turn.MainPackFree} free main-pack slot(s), coin {turn.Coin}; an ordered buy keeps {turn.Reserve} (EverySpellPlan.ReserveOf: {reserve.Why})"));

        // each item's kind: the registry row's live half
        var kinds = new List<(ErrandItem Item, IErrandKind Kind)>(ask.Items.Count);
        foreach (var item in ask.Items)
        {
            if (ErrandKindOf(item.Do) is not { } kind)
            {
                return ErrandEnds(order, key, ok: false, "refused:not-built", $"check before at home: item {item.Id} ({item.Line}): TODO(m7-instr-{item.Do}): the registry row of {item.Do} has no live half", null);
            }

            kinds.Add((item, kind));
        }

        var already = new Dictionary<string, ErrandEvidence>(StringComparer.Ordinal);
        var warned = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        var plans =new List<(ErrandItem Item, IReadOnlyList<ErrandStepPlan> Steps)>(kinds.Count);
        try
        {
            // check before: each item's already
            foreach (var (item, kind) in kinds)
            {
                if (kind.Already(turn, item) is { } evidence)
                {
                    already[item.Id] = evidence;
                    _log.Info(LogCategory, $"{at}: check before: item {item.Id} ({item.Line}): already: {evidence.Detail}: it leaves the plan");
                }
            }

            // a go serves the act after it (the group rule, Go.GroupRefusal): with that act already true it has no purpose, so it is already too and walks nowhere
            for (var i = 0; i + 1 < kinds.Count; i++)
            {
                var (go, next) = (kinds[i].Item, kinds[i + 1].Item);
                if (go.Do == "go" && !already.ContainsKey(go.Id) && already.TryGetValue(next.Id, out var act))
                {
                    already[go.Id] = new ErrandEvidence("already", $"its act, item {next.Id} ({next.Line}), is already true ({act.Detail}): the go has no purpose and plans no walk");
                    _log.Info(LogCategory, $"{at}: check before: item {go.Id} ({go.Line}): already: {already[go.Id].Detail}: it leaves the plan");
                }
            }

            if (already.Count == kinds.Count)
            {
                var done = kinds.Select(k => new ErrandItemResult(k.Item.Id, true, "already", already[k.Item.Id].Detail)).ToList();
                return ErrandEnds(order, key, ok: true, "done:already", $"check before at home: every item is already true ({string.Join(", ", done.Select(r => r.Id))}); nothing was begun", done);
            }

            // check before: each remaining item's before (its facts), then the risks it runs past (owner ruling 5: warned, never refused)
            for (var i = 0; i < kinds.Count; i++)
            {
                var (item, kind) = kinds[i];
                if (already.ContainsKey(item.Id))
                {
                    continue;
                }

                if (kind.Before(turn, item) is { } refusal)
                {
                    if (refusal.Token == "not-held" && ErrandKinds.Buy.BroughtBy(item, ask.Items.Take(i)) is { } by)
                    {
                        // not-held is the last fact the row reads: the step acts on the first held copy, and stops <kind>:not-held when none came
                        _log.Info(LogCategory, $"{at}: check before: item {item.Id} ({item.Line}): not-held is left to its {(item.Do == "equip" ? "wear step" : "step")}: item {by} brings weenie {(item.Do == "equip" ? item.Args[0] : item.Args[1])} first in this errand ({refusal.Detail})");
                        continue;
                    }

                    var results = kinds.Select(k => k.Item.Id == item.Id
                        ? new ErrandItemResult(item.Id, false, refusal.Token, refusal.Detail)
                        : already.TryGetValue(k.Item.Id, out var e) ? new ErrandItemResult(k.Item.Id, true, "already", e.Detail) : new ErrandItemResult(k.Item.Id, false, NotReachedName, $"item {item.Id} was refused first")).ToList();
                    return ErrandEnds(order, key, ok: false, "refused:" + refusal.Token, $"check before at home: item {item.Id} ({item.Line}): {refusal.Token}: {refusal.Detail}", results);
                }

                if (kind is ErrandKinds.IErrandWarnings risky && risky.Warnings(turn, item) is { Count: > 0 } said)
                {
                    warned[item.Id] = said;
                }
            }
        }
        catch (NotSupportedException e)
        {
            return ErrandEnds(order, key, ok: false, "refused:not-built", "check before at home: " + e.Message, null); // a row's loud stub
        }

        // check before: the pack (the quest order's own line, OrderQuestAtHome's)
        if (!here && !order.TripFirst && TryLoadShares(out var free, out var burden) && (burden > _counters.BurdenTripPercent || free < _counters.MinFreeSlots))
        {
            // TODO(m6-cmd-quest-sellfirst): the sell-first rule of m6/14-sellfirst is not merged; until it is, the order's own check runs the trip before the errand
            _log.Warn(LogCategory, string.Create(CultureInfo.InvariantCulture, $"{at}: check before: burden {burden:0}% (trip line {_counters.BurdenTripPercent}%), {free} free slots (floor {_counters.MinFreeSlots}): a trip first, then the errand (TODO(m6-cmd-quest-sellfirst): the order's own check stands in for the sell-first rule)"));
            order.TripFirst = true;
            order.Detail = "a trip first: the pack is at the load line or short of slots; the items the order names are held out of its sale";
            HoldForSale(key, ask, session.State, () => order is { State: ScenarioOrderState.Waiting, TripFirst: true, Ended: false }); // the take after the trip reads every item again
            return BeginRun(AutopilotState.Trip, TripSpec(forced: true), $"order {order.Id}: the sale before the errand {key}");
        }

        // act: the plans and the compile
        CompiledErrand compiled;
        try
        {
            var planned = new Dictionary<uint, (int Count, string By)>();
            foreach (var (item, kind) in kinds)
            {
                IReadOnlyList<ErrandStepPlan> steps = already.ContainsKey(item.Id) ? [] : item.Do is "buy" or "get" ? LessPlanned(at, item, kind.Plan(turn, item), planned) : kind.Plan(turn, item); // the counted rows: have is absolute
                if (steps.Count == 0 && !already.ContainsKey(item.Id) && item.Do is "buy" or "get" && item.Args.Count >= 1 && InstructionKinds.WcidArg(item.Args[0]) is { } ware && planned.TryGetValue(ware, out var first))
                {
                    already[item.Id] = new ErrandEvidence("already", $"item {first.By} of this errand buys {first.Count} first, the count it asks: its buy is planned there (have is absolute)");
                }

                plans.Add((item, steps));
            }

            var home = _ground.Home;
            var start = new QuestPlace(home.LifestoneCell, home.LifestonePoint, $"home: {home.Town}'s lifestone (the errand starts from home)");
            var name = $"order {order.Id}: items {ask.Items[0].Id} to {ask.Items[^1].Id}";
            compiled = ErrandCompileForTest is { } test ? test(key, name, start, plans, turn.Now) : ErrandCompiler.Compile(key, name, start, plans, turn.Now);
        }
        catch (QuestFileException e)
        {
            return ErrandEnds(order, key, ok: false, Failed(key, "compile:" + e.JsonPath), "check before at home: the compiled quest's text is refused by the quest loader: " + e.Message, null);
        }
        catch (NotSupportedException e)
        {
            return ErrandEnds(order, key, ok: false, Failed(key, "not-built"), "check before at home: " + e.Message, null); // a loud stub on the plan's or the compiler's road
        }

        // act: the book (G1: the key must be found there when the quest station starts, and again after a sale first)
        try
        {
            _context.OrderQuests.Put(compiled.Quest);
        }
        catch (ArgumentException e)
        {
            return ErrandEnds(order, key, ok: false, Failed(key, NotInBookToken), "check before at home: the order quest book refused the compiled quest: " + e.Message, null);
        }

        if (_context.OrderQuests.Find(key) is not { } booked)
        {
            return ErrandEnds(order, key, ok: false, Failed(key, NotInBookToken), $"check before at home: the compiled quest's key is {compiled.Quest.Key}, so the order quest book holds no quest of the order's key {key}; no station is begun", null);
        }

        _errandTakes[key] = new ErrandTake(order.Id, ask, compiled.Map, already, warned, order);
        foreach (var item in ask.Items)
        {
            foreach (var w in warned.GetValueOrDefault(item.Id) ?? [])
            {
                _log.Warn(LogCategory, $"autopilot order: {order.Id} errand {key}: item {item.Id}: step take: warning: {w}"); // owner ruling 5: the order runs past it
            }
        }

        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"{at}: act: compiled {booked.Steps.Count} step(s) ({string.Join(", ", booked.Steps.Select(s => QuestStepKinds.Word(s.Kind)))}) into the order quest book; the items' steps: {string.Join(", ", compiled.Map.Select(m => m.First > m.Last ? m.ItemId + " none (already)" : m.ItemId + " " + m.First.ToString(CultureInfo.InvariantCulture) + "-" + m.Last.ToString(CultureInfo.InvariantCulture)))}"));

        // act: the take, then the errand from home
        OrderTake(order, "known-state");
        var started = here
            ? StartErrand(QuestThen.Here, forced: false, key, JourneyPlans.FromGround, ladder: false, QuestPurpose.Order, $"order {order.Id}: the errand {key} now, where she stands: every item acts on what she holds")
            : StartErrand(QuestThen.Home, forced: false, key, JourneyPlans.FromHome, ladder: false, QuestPurpose.Order, $"order {order.Id}: the errand {key} now, one compiled quest from home");
        if (started is null)
        {
            OrderEnd(order, ok: false, "failed:held", $"the errand's own check holds {key} (the line above names it)");
            return null;
        }

        order.Detail = _errandRoomPending?.Key == key
            ? $"a sale trip first (trigger={ErrandRoomRule.Trigger}: the errand room's check before), then the errand {key}; the items the order names are held out of the sale"
            : ErrandRunsDetail(key, booked, null);
        return started;
    }

    /// <summary>The order's detail while its compiled quest runs.</summary>
    private static string ErrandRunsDetail(string key, Quest booked, string? after) =>
        string.Create(CultureInfo.InvariantCulture, $"the errand {key}'s compiled quest runs ({booked.Steps.Count} step(s)){(after is null ? string.Empty : ", " + after)}");

    /// <summary>
    /// A buy or a get's planned steps less what the earlier buys and gets of the errand already plan to buy of the same weenie: <c>have</c> is absolute and each row counts from the take's holding
    /// (<see cref="ErrandKinds.Buy.Steps"/>), so what an earlier buy brings is part of what she will hold. A buy left with nothing to buy goes, with the go to its stand before it. <paramref name="planned"/> grows by each buy kept, by weenie, with the first item that buys it.
    /// </summary>
    private List<ErrandStepPlan> LessPlanned(string at, ErrandItem item, IReadOnlyList<ErrandStepPlan> steps, Dictionary<uint, (int Count, string By)> planned)
    {
        var kept = new List<ErrandStepPlan>(steps.Count);
        var ware = item.Args.Count >= 1 ? InstructionKinds.WcidArg(item.Args[0]) : null; // the line's weenie: the one its have counts
        foreach (var plan in steps)
        {
            var step = plan;
            if (step is { Kind: QuestStepKind.Buy, Item.Wcid: { } wcid, Count: { } count } && wcid == ware)
            {
                if (planned.TryGetValue(wcid, out var before))
                {
                    var rest = count - before.Count;
                    _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"{at}: act: item {item.Id} ({item.Line}): its buy of {count} {step.Item.Name} less the {before.Count} item {before.By} buys first: {Math.Max(0, rest)} to buy"));
                    if (rest <= 0)
                    {
                        if (kept.Count > 0 && kept[^1].Kind == QuestStepKind.Go)
                        {
                            kept.RemoveAt(kept.Count - 1); // the walk to its stand served only this buy
                        }

                        continue;
                    }

                    step = step with
                    {
                        Count = rest,
                        What = string.Create(CultureInfo.InvariantCulture, $"buy {rest} {step.Item.Name}{(step.Target is null ? string.Empty : " from " + step.Target.Name)} ({before.Count} more bought first by item {before.By})"),
                        Fact = string.Create(CultureInfo.InvariantCulture, $"{step.Fact}; less the {before.Count} item {before.By} of this errand buys first"),
                    };
                }

                planned[wcid] = (planned.GetValueOrDefault(wcid).Count + step.Count!.Value, planned.TryGetValue(wcid, out var by) ? by.By : item.Id);
            }

            kept.Add(step);
        }

        return kept;
    }

    /// <summary>
    /// Holds the items the order names out of every sale and drop through the verdict while <paramref name="live"/> is true (<see cref="OrderSaleHolds"/>, read by <see cref="Quartermaster.SaleContext.OrderKept"/>): a buy's or a
    /// get's ware, a give's or a use's item, an equip's weenie (an equip by guid: its weenie, read from the object table). Set when the run accepts the order (<see cref="AskOrder"/>), and again for a trip first or the errand room's
    /// sale. The hold is logged with what it holds.
    /// </summary>
    private void HoldForSale(string key, ErrandAsk ask, GameState state, Func<bool> live)
    {
        var held = new HashSet<uint>();
        foreach (var item in ask.Items)
        {
            var word = item switch
            {
                { Do: "buy" or "get", Args: [var w, ..] } => w,
                { Do: "give" or "use", Args: [_, var w] } => w,
                { Do: "equip", Args: [var w] } => w,
                _ => null,
            };
            if (word is not null && InstructionKinds.WcidArg(word) is { } wcid)
            {
                held.Add(wcid);
            }
            else if (word is not null && InstructionKinds.GuidArg(word) is { } guid && state.Objects.TryGet(guid, out var piece))
            {
                held.Add(piece.Weenie.WeenieClassId);
            }
        }

        if (held.Count == 0)
        {
            return;
        }

        OrderSaleHolds.For(state).Hold(key, held, live);
        _log.Info(LogCategory, $"autopilot order: errand {key}: every sale before the errand holds the items the order names out of it: weenie(s) {string.Join(", ", held.Order().Select(w => w.ToString(CultureInfo.InvariantCulture)))}");
    }

    /// <summary>The hold of the errand <paramref name="key"/> is released (its sale is made, dropped, or its take reads every item again).</summary>
    private void ReleaseSaleHold(string key, GameState? state = null)
    {
        if ((state ?? _session?.State) is { } read && OrderSaleHolds.For(read).Release(key))
        {
            _log.Info(LogCategory, $"autopilot order: errand {key}: the sale's hold on the items the order names is released");
        }
    }

    /// <summary>The name of an item whose steps the compiled quest never reached (an earlier item failed or was refused first): the order's owner ends it with the rest of the group.</summary>
    internal const string NotReachedName = "not-reached";

    /// <summary>The name of an item the compiled quest's step map does not name (a compiler's defect, named loudly): <c>TODO(m7-s5-errand-unmapped)</c>.</summary>
    internal const string UnmappedName = "unmapped";

    /// <summary>
    /// Each item's result from the compiled quest's end fields (<c>steps=&lt;done&gt;/&lt;count&gt;</c> and <c>fail=</c>) and each item's live proof, re-read in this frame (<see cref="ResultsOf"/>). Empty, with a warning, for a key no
    /// take of this run holds (a restart's new scenario).
    /// </summary>
    /// <param name="key">The compiled quest's key.</param>
    /// <param name="fields">The quest run's end fields.</param>
    internal IReadOnlyList<ErrandItemResult> ErrandResults(string key, string fields)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(fields);
        if (!_errandTakes.TryGetValue(key, out var take))
        {
            _log.Warn(LogCategory, $"autopilot order: errand {key}: check after: no take of this run holds the errand (its items and step map), so no item's result can be read: TODO(m7-s5-errand-results-unread)");
            return [];
        }

        OrderTurn? turn = null;
        try
        {
            turn = _session is { } session ? ReadTurn(session, out _) : null;
        }
        catch (InvalidOperationException e)
        {
            _log.Warn(LogCategory, $"autopilot order: {take.OrderId} errand {key}: check after: the read view cannot be built ({e.Message}): no item's proof is read, so a passed step stands unproved");
        }

        IReadOnlyList<(int Step, string Warning)> atSteps;
        try
        {
            atSteps = QuestRun.WarningsOf(fields);
        }
        catch (FormatException e)
        {
            _log.Warn(LogCategory, $"autopilot order: {take.OrderId} errand {key}: check after: the station's {QuestRun.WarningsField} field cannot be read ({e.Message}): its steps' warnings are lost from the items' results (TODO(m7-s5-errand-warnings-unread))");
            atSteps = [];
        }

        foreach (var (step, warning) in atSteps)
        {
            var owner = take.Map.FirstOrDefault(m => m.First <= step && step <= m.Last).ItemId;
            _log.Warn(LogCategory, owner is null
                ? string.Create(CultureInfo.InvariantCulture, $"autopilot order: {take.OrderId} errand {key}: step {step}: warning: {warning}: no item's steps hold it (TODO(m7-s5-errand-unmapped))")
                : string.Create(CultureInfo.InvariantCulture, $"autopilot order: {take.OrderId} errand {key}: item {owner}: step {step}: warning: {warning}"));
        }

        return ResultsOf(take.Ask.Items, take.Map, take.Already, fields, (item, passed) => turn is not null && ErrandKindOf(item.Do) is { } kind ? kind.Proof(turn, item, passed) : null, take.Warned);
    }

    /// <summary>
    /// Each item's result, in item order (pure): an item with no step (true at the take) is <c>already</c>; an item whose last step's index is under the station's done count passed its steps, and is <c>done</c> when its live proof shows
    /// it, else <c>&lt;kind&gt;:proof</c>; the item that holds the first step not passed is named by the station's <c>fail=</c> (<c>not-done</c> when it names none); the items after it are <see cref="NotReachedName"/>.
    /// </summary>
    /// <param name="items">The order's items.</param>
    /// <param name="map">Each item's first and last step index (<see cref="CompiledErrand.Map"/>).</param>
    /// <param name="already">The evidence of the items true at the take.</param>
    /// <param name="fields">The station's end fields.</param>
    /// <param name="proof">An item's live proof, given whether its steps passed.</param>
    /// <param name="warned">
    /// The risks each item ran past at the take (owner ruling 5), or null: none. An item whose steps were reached (done, failed at its step, or its proof not shown) carries them, then its steps' warnings from the station's
    /// <see cref="QuestRun.WarningsField"/> (each at the item whose step range holds it), each text once: a person's pinned take-off is warned by the take and again by its wear step in the same words. An item already true, never
    /// reached or unmapped ran past nothing.
    /// </param>
    internal static IReadOnlyList<ErrandItemResult> ResultsOf(IReadOnlyList<ErrandItem> items, IReadOnlyList<(string ItemId, int First, int Last)> map, IReadOnlyDictionary<string, ErrandEvidence> already, string fields, Func<ErrandItem, bool, ErrandEvidence?> proof, IReadOnlyDictionary<string, IReadOnlyList<string>>? warned = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(already);
        ArgumentNullException.ThrowIfNull(fields);
        ArgumentNullException.ThrowIfNull(proof);
        var doneSteps = StepsDoneOf(fields);
        var fail = Token(fields, "fail") is { } f && f != "none" ? f : "not-done";
        IReadOnlyList<(int Step, string Warning)> atSteps;
        try
        {
            atSteps = QuestRun.WarningsOf(fields);
        }
        catch (FormatException)
        {
            atSteps = []; // named by ErrandResults: TODO(m7-s5-errand-warnings-unread)
        }

        IReadOnlyList<string>? WarningsOf(string id, int first, int last)
        {
            List<string> all = [.. (warned?.GetValueOrDefault(id) ?? []).Concat(atSteps.Where(w => first <= w.Step && w.Step <= last).Select(w => w.Warning)).Distinct(StringComparer.Ordinal)];
            return all.Count == 0 ? null : all;
        }

        var results = new List<ErrandItemResult>(items.Count);
        string? failedFirst = null;
        foreach (var item in items)
        {
            var entry = map.FirstOrDefault(m => m.ItemId == item.Id);
            if (entry.ItemId is null)
            {
                results.Add(new ErrandItemResult(item.Id, false, UnmappedName, "the compiled quest's step map names no steps for it: TODO(m7-s5-errand-unmapped)"));
                failedFirst ??= item.Id;
                continue;
            }

            var (first, last) = (entry.First, entry.Last);
            if (first > last)
            {
                results.Add(new ErrandItemResult(item.Id, true, "already", already.TryGetValue(item.Id, out var e) ? e.Detail : "no step: true at the take"));
                continue;
            }

            if (failedFirst is not null)
            {
                results.Add(new ErrandItemResult(item.Id, false, NotReachedName, $"its steps {first}-{last} were not reached: item {failedFirst} failed first"));
                continue;
            }

            var warnings = WarningsOf(item.Id, first, last);
            if (doneSteps is { } passed && last < passed)
            {
                results.Add(proof(item, true) is { } shown
                    ? new ErrandItemResult(item.Id, true, "done", shown.Detail, warnings)
                    : new ErrandItemResult(item.Id, false, item.Do + ":proof", string.Create(CultureInfo.InvariantCulture, $"its steps {first}-{last} passed their checks, and the live read does not show it done"), warnings));
                continue;
            }

            failedFirst = item.Id;
            results.Add(new ErrandItemResult(item.Id, false, fail, doneSteps is { } at
                ? string.Create(CultureInfo.InvariantCulture, $"its steps {first}-{last}: the quest stopped at step {at} (fail={fail})")
                : $"its steps {first}-{last}: the station's steps= field cannot be read (fail={fail})", warnings));
        }

        return results;
    }

    /// <summary>The take's read view over the session, the run's ground and the journey's context.</summary>
    /// <param name="session">The session.</param>
    /// <exception cref="InvalidOperationException">The body's position is unknown (the town trip's input cannot be read).</exception>
    internal OrderTurn TurnOf(IGameSessionView session) => ReadTurn(session, out _);

    /// <summary><see cref="TurnOf"/>, with the reserve's reasons (logged at the take).</summary>
    private OrderTurn ReadTurn(IGameSessionView session, out EverySpellReserve reserve)
    {
        ArgumentNullException.ThrowIfNull(session);
        var state = session.State;
        var level = state.Self.Qualities.TryGetInt(PlayerQualities.LevelProperty, out var read) ? read : 0;
        reserve = EverySpellPlan.ReserveOf(_ground, level, _context.Facts.BuffBotOn?.Invoke() ?? false, _context.Facts.EverySpellVilla, state.HouseStatus, 0, OrderBuyPlanned, DrinkDitch.Now(state, _context.Spells, out _), BuffBotFee.LotOf(BuffBotFee.KeepFor(_ground, state, _context.Facts, _context.Spells).Keep, GearInventory.CountOf(state, [], Lifestone.ServerTools.BuffBotWire.FeeWcid))); // decision E9: the trip's own rule, read live as the resupply's is (ResupplyStation.EverySpell.cs)
        return new OrderTurn
        {
            State = state,
            Level = level,
            Now = session.Clock.Time.GetUtcNow(),
            Ground = _ground,
            Context = _context,
            Town = TownNetworkTrip.InputOf(state, _context),
            Reserve = reserve.Total,
        };
    }

    /// <summary>True when <paramref name="key"/> is an order's compiled key (it starts <see cref="ErrandCompiler.KeyPrefix"/>) that the order quest book does not hold: no station may begin for it (risk G1).</summary>
    /// <param name="key">The quest's key.</param>
    private bool OrderBookMiss(string key) => key.StartsWith(ErrandCompiler.KeyPrefix, StringComparison.Ordinal) && _context.OrderQuests.Find(key) is null;

    /// <summary>True when <paramref name="key"/> is a compiled order errand the order quest book holds (<see cref="Quest.Compiled"/>).</summary>
    /// <param name="key">The quest's key.</param>
    private bool IsCompiledErrand(string key) => _context.OrderQuests.Find(key) is { Compiled: true };

    /// <summary>The live half of the errand kind <paramref name="kind"/>: a scripted test's, else the registry row's.</summary>
    private IErrandKind? ErrandKindOf(string kind) => ErrandKindsForTest is { } test ? test(kind) : InstructionKinds.Find(kind)?.Errand;

    private static string Failed(string key, string token) => "failed:errand:" + key + ":" + token;

    /// <summary>The order ends at its take: taken (so its owner reads it), ended by name, its results named (logged by id and handed on).</summary>
    private ScenarioStatus? ErrandEnds(ScenarioOrder order, string key, bool ok, string outcome, string detail, IReadOnlyList<ErrandItemResult>? results)
    {
        OrderTake(order, "known-state");
        if (results is not null)
        {
            NameErrandResults(order, key, results);
        }

        OrderEnd(order, ok, outcome, detail);
        return null;
    }

    /// <summary>The errand's results are named: each logged by id, kept for <see cref="ErrandResultsOf"/>, and handed to the order's owner (<see cref="OnErrandResults"/>).</summary>
    private void NameErrandResults(ScenarioOrder? order, string key, IReadOnlyList<ErrandItemResult> results)
    {
        _errandResults[key] = results;
        var id = order?.Id ?? _errandTakes.GetValueOrDefault(key)?.OrderId ?? "?"; // the take's order id when the order is no longer in hand
        foreach (var r in results)
        {
            _log.Info(LogCategory, $"autopilot order: {id} errand {key}: item {r.Id}: {(r.Done ? "done" : "failed")}: {r.Name}: {r.Detail}");
        }

        if (order is not null)
        {
            OnErrandResults(order, results);
        }
    }

    /// <summary>The done count of a quest station's end fields (<c>steps=&lt;done&gt;/&lt;count&gt;</c>, the first such field; a ranged run's later <c>steps=&lt;from&gt;-&lt;to&gt;</c> is not it), or null when it cannot be read.</summary>
    private static int? StepsDoneOf(string fields)
    {
        foreach (var part in fields.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part.StartsWith("steps=", StringComparison.Ordinal) && part.IndexOf('/', StringComparison.Ordinal) is var slash and > 6)
            {
                return int.TryParse(part.AsSpan(6, slash - 6), NumberStyles.None, CultureInfo.InvariantCulture, out var done) ? done : null;
            }
        }

        return null;
    }
}
