using System.Collections;
using System.Numerics;
using System.Reflection;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Quests;

namespace Lifestone.Client.Tests.Session.Autopilot.Instructions;

/// <summary>
/// M7 S5 B11 (docs/instructions.md section 3, "How it is compiled"): the errand compiler writes quest-file text in memory and reads it through the one strict loader. What these prove: the writer is the full quest-file writer (every
/// catalog quest reads back from its written text to an equal quest, compared field by field, since record equality compares lists by reference); a compiled quest is marked compiled, carries its pinned guid and kept coin, its steps
/// say the order item and step they serve, a go the step before already reaches is dropped, and it never joins the catalog; a plan the loader refuses is a named failure, never a throw.
/// The wcids, cells and names of the plans below are placeholders (no game fact is tested here): the loader checks shapes, not data.
/// </summary>
public sealed class ErrandCompilerTests
{
    private static readonly DateTimeOffset At = new(2026, 11, 22, 12, 0, 0, TimeSpan.Zero);

    private static readonly QuestPlace Home = new(0xA9B40019, new Vector3(1.5f, 2.25f, 3f), "home: the lifestone (a placeholder)");

    private static readonly QuestExpect Nothing = new(null, null, null);

    [Fact]
    public void Every_catalog_quest_reads_back_from_its_written_file_to_an_equal_quest_field_by_field()
    {
        Assert.NotEmpty(QuestCatalog.All);
        foreach (var quest in QuestCatalog.All.Where(q => q.Downgrades is null)) // a downgrade quest is the template's, never a file
        {
            var back = QuestCatalog.Parse(quest.Key + ".json", ErrandCompiler.Json(quest));
            var faults = new List<string>();
            Compare("$", quest, back, faults);
            Assert.True(faults.Count == 0, quest.Key + ":\n" + string.Join('\n', faults));
        }
    }

    [Fact]
    public void The_field_by_field_comparer_sees_a_changed_point_and_a_changed_list()
    {
        var quest = QuestCatalog.All.First(q => q.Steps.Any(s => s.Place?.Point is not null));
        var at = quest.Steps.First(s => s.Place?.Point is not null).Index;
        var moved = quest with { Steps = [.. quest.Steps.Select(s => s.Index == at ? s with { Place = s.Place! with { Point = s.Place.Point!.Value + Vector3.UnitX } } : s)] };
        var faults = new List<string>();
        Compare("$", quest, moved, faults);
        Assert.Contains(faults, f => f.Contains($"Steps[{at}].Place.Point", StringComparison.Ordinal));

        faults.Clear();
        Compare("$", quest, quest with { Sources = [.. quest.Sources, "one more"] }, faults);
        Assert.Contains(faults, f => f.Contains("Sources", StringComparison.Ordinal));
    }

    [Fact]
    public void The_compiled_key_is_the_order_prefix_the_group_and_the_lead_item()
    {
        Assert.Equal("order.d1-1764000000000-7.2", ErrandCompiler.KeyOf("d1-1764000000000-7", 2));
        Assert.Equal("order.chat-12.1", ErrandCompiler.KeyOf("chat-12", 1));
        Assert.StartsWith(ErrandCompiler.KeyPrefix, ErrandCompiler.KeyOf("g", 1), StringComparison.Ordinal);
        Assert.Throws<ArgumentOutOfRangeException>(() => ErrandCompiler.KeyOf("g", 0));
    }

    [Fact]
    public void A_compiled_quest_is_marked_compiled_with_its_pinned_guid_and_kept_coin_and_every_step_names_its_order_item_and_step()
    {
        var compiled = ErrandCompiler.Compile("order.g1.1", "order g1: items g1.1 to g1.3", Home, Plan(), At);
        var quest = compiled.Quest;

        Assert.True(quest.Compiled);
        Assert.Equal("order.g1.1", quest.Key);
        Assert.Null(quest.TimerSeconds);
        Assert.Equal(ErrandCompiler.DoneSentinel, quest.Done.Reply);
        Assert.Equal([QuestStepKind.Go, QuestStepKind.Buy, QuestStepKind.Wear], quest.Steps.Select(s => s.Kind));
        Assert.Equal(5000L, quest.Steps[1].KeepCoin);
        Assert.Equal(0x80001234u, quest.Steps[2].ItemGuid);
        Assert.Null(quest.Steps[0].ItemGuid);
        Assert.Equal("order g1.1 step 1: a placeholder go", quest.Steps[0].Source);
        Assert.Equal("order g1.2 step 2: a placeholder buy", quest.Steps[1].Source);
        Assert.Equal("order g1.3 step 3: a placeholder wear", quest.Steps[2].Source);
        Assert.All(quest.Steps, s => Assert.Matches(@"^order g1\.\d step \d: ", s.Source));
        Assert.Equal("order g1.2: buy 3 of a ware", quest.Steps[1].What);
        Assert.Contains("compiled at 2026-11-22T12:00:00", Assert.Single(quest.Sources), StringComparison.Ordinal);
        Assert.Equal([("g1.1", 0, 0), ("g1.2", 1, 1), ("g1.3", 2, 2)], compiled.Map);
    }

    [Fact]
    public void A_persons_equip_compiles_a_wear_step_marked_as_a_persons_wear_and_a_models_does_not()
    {
        // docs/instructions.md section 4, "Pins and keeps": a person's own wear takes a pinned piece off, warned; a model's is refused slot-pinned
        var plan = Plan();
        var persons = plan.Select(p => (p.Item1 with { Person = true }, p.Item2)).ToList();
        var person = ErrandCompiler.Compile("order.g1.1", "order g1: items g1.1 to g1.3", Home, persons, At).Quest;
        Assert.Equal([false, false, true], person.Steps.Select(s => s.PersonWear)); // the wear step alone
        Assert.All(ErrandCompiler.Compile("order.g1.1", "order g1: items g1.1 to g1.3", Home, plan, At).Quest.Steps, s => Assert.False(s.PersonWear));
    }

    [Fact]
    public void A_go_the_step_before_already_reaches_is_dropped_and_its_item_owns_that_step()
    {
        var stand = new QuestPlace(0xA9B40141, new Vector3(10f, 20f, 0f), "a vendor's stand (a placeholder)");
        var vendor = new QuestThing(7, "a vendor");
        var go = new ErrandStepPlan(QuestStepKind.Go, "to the vendor", stand, vendor, null, null, Nothing, "a placeholder go");
        var buy = new ErrandStepPlan(QuestStepKind.Buy, "buy a ware", null, vendor, new QuestThing(9, "a ware"), 1, Nothing, "a placeholder buy");
        var buyOther = buy with { Item = new QuestThing(10, "another ware") };
        IReadOnlyList<(ErrandItem, IReadOnlyList<ErrandStepPlan>)> items =
        [
            (Item("g2.1", "go"), [go]),
            (Item("g2.2", "buy"), [go, buy]),
            (Item("g2.3", "buy"), [go, buyOther]),
            (Item("g2.4", "equip"), []),
        ];

        var compiled = ErrandCompiler.Compile("order.g2.1", "order g2", Home, items, At);

        Assert.Equal([QuestStepKind.Go, QuestStepKind.Buy, QuestStepKind.Buy], compiled.Quest.Steps.Select(s => s.Kind)); // one go: the vendor stays reached across the buys
        Assert.Equal([("g2.1", 0, 0), ("g2.2", 1, 1), ("g2.3", 2, 2), ("g2.4", 3, 2)], compiled.Map); // g2.4 had no step (already true): First > Last
        Assert.Equal("order g2.2 step 2: a placeholder buy", compiled.Quest.Steps[1].Source);
    }

    [Fact]
    public void A_compiled_quest_never_joins_the_catalog()
    {
        var before = QuestCatalog.All.Count;
        var compiled = ErrandCompiler.Compile("order.g3.1", "order g3", Home, Plan(), At);

        Assert.Equal(before, QuestCatalog.All.Count);
        Assert.DoesNotContain(QuestCatalog.All, q => q.Key == compiled.Quest.Key);
        Assert.All(QuestCatalog.All, q => Assert.False(q.Compiled));
        Assert.Throws<KeyNotFoundException>(() => QuestCatalog.Get(compiled.Quest.Key));
    }

    [Fact]
    public void A_key_that_differs_from_the_file_stem_is_refused_by_the_loader()
    {
        var quest = ErrandCompiler.Compile("order.g4.1", "order g4", Home, Plan(), At).Quest;
        var e = Assert.Throws<QuestFileException>(() => QuestCatalog.Parse("order.g4.2.json", ErrandCompiler.Json(quest)));
        Assert.Equal("$.key", e.JsonPath);
        Assert.Throws<ArgumentException>(() => ErrandCompiler.Compile("g4.1", "no prefix", Home, Plan(), At));
    }

    [Fact]
    public void A_plan_the_loader_refuses_is_a_named_failure_and_never_a_throw()
    {
        // A buy with no count: the loader's own rule ($.steps[0].count is missing) names the field.
        var vendor = new QuestThing(7, "a vendor");
        IReadOnlyList<(ErrandItem, IReadOnlyList<ErrandStepPlan>)> items = [(Item("g5.1", "buy"), [new ErrandStepPlan(QuestStepKind.Buy, "buy", null, vendor, new QuestThing(9, "a ware"), null, Nothing, "a placeholder")])];

        Assert.False(ErrandCompiler.TryCompile("order.g5.1", "order g5", Home, items, At, out var compiled, out var failure));
        Assert.Null(compiled);
        Assert.Equal("compile:$.steps[0].count", failure!.Token);
        Assert.Contains("order.g5.1", failure.Detail, StringComparison.Ordinal);
        Assert.Throws<QuestFileException>(() => ErrandCompiler.Compile("order.g5.1", "order g5", Home, items, At));
    }

    [Fact]
    public void Only_go_buy_use_give_and_wear_compile_and_a_segment_with_no_step_is_named()
    {
        IReadOnlyList<(ErrandItem, IReadOnlyList<ErrandStepPlan>)> kill = [(Item("g6.1", "go"), [new ErrandStepPlan(QuestStepKind.Kill, "kill", null, new QuestThing(7, "a creature"), null, 1, Nothing, "a placeholder")])];
        Assert.False(ErrandCompiler.TryCompile("order.g6.1", "order g6", Home, kill, At, out _, out var failure));
        Assert.Equal("compile:$.steps[0].kind", failure!.Token);

        IReadOnlyList<(ErrandItem, IReadOnlyList<ErrandStepPlan>)> none = [(Item("g6.1", "equip"), [])];
        Assert.False(ErrandCompiler.TryCompile("order.g6.1", "order g6", Home, none, At, out _, out var empty));
        Assert.Equal("compile:$.steps", empty!.Token);
    }

    private static ErrandItem Item(string id, string kind) => new(id, kind, [], kind);

    private static IReadOnlyList<(ErrandItem, IReadOnlyList<ErrandStepPlan>)> Plan()
    {
        var place = new QuestPlace(0x2681001D, new Vector3(100.25f, 50.5f, 12f), "a place's arrival (a placeholder)");
        var vendor = new QuestThing(7, "a vendor");
        return
        [
            (Item("g1.1", "go"), [new ErrandStepPlan(QuestStepKind.Go, "to a place", place, null, null, null, Nothing, "a placeholder go")]),
            (Item("g1.2", "buy"), [new ErrandStepPlan(QuestStepKind.Buy, "buy 3 of a ware", null, vendor, new QuestThing(9, "a ware"), 3, Nothing, "a placeholder buy", KeepCoin: 5000)]),
            (Item("g1.3", "equip"), [new ErrandStepPlan(QuestStepKind.Wear, "wear a piece (0x80001234)", null, null, new QuestThing(11, "a piece"), null, Nothing, "a placeholder wear", ItemGuid: 0x80001234)]),
        ];
    }

    // Field by field, recursively: a record's every public property, a list's every element in order, any other value by Equals (record equality compares lists by reference, so it is not used).
    private static void Compare(string path, object? a, object? b, List<string> faults)
    {
        if (a is null || b is null)
        {
            if (a is not null || b is not null)
            {
                faults.Add($"{path}: {a ?? "null"} vs {b ?? "null"}");
            }

            return;
        }

        var type = a.GetType();
        if (a is string || type.IsPrimitive || type.IsEnum || a is Vector3 || type.Namespace?.StartsWith("Lifestone", StringComparison.Ordinal) != true && a is not IEnumerable)
        {
            if (!Equals(a, b))
            {
                faults.Add($"{path}: {a} vs {b}");
            }

            return;
        }

        if (a is IEnumerable list)
        {
            var x = list.Cast<object?>().ToList();
            var y = ((IEnumerable)b).Cast<object?>().ToList();
            if (x.Count != y.Count)
            {
                faults.Add($"{path}: {x.Count} items vs {y.Count}");
                return;
            }

            for (var i = 0; i < x.Count; i++)
            {
                Compare($"{path}[{i}]", x[i], y[i], faults);
            }

            return;
        }

        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.GetIndexParameters().Length == 0 && p.Name != "EqualityContract"))
        {
            Compare($"{path}.{property.Name}", property.GetValue(a), property.GetValue(b), faults);
        }
    }
}
