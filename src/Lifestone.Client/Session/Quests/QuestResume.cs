using System.Globalization;

namespace Lifestone.Client.Session.Quests;

/// <summary>Where a quest's run starts (<see cref="QuestResume.From"/>): the step index and why.</summary>
/// <param name="Step">The first step to run (0: the file's start).</param>
/// <param name="Why">The products held that let the run start there, or why it starts at 0.</param>
/// <param name="WalkFirst">The go steps run before <paramref name="Step"/>, first and last, when the step needs her where they lead and she is not there (<see cref="QuestResume.NeedsItsPlace"/>); null otherwise.</param>
public sealed record QuestResumePoint(int Step, string Why, (int First, int Last)? WalkFirst = null);

/// <summary>
/// M6 14 the Atlan wand (a chain of 26 steps whose first hunt is about 400 kills: a run cut after the combines must not hunt the motes again): where a quest's run starts from what she holds. Pure. A step's product is what it leaves in the
/// pack: a hunt-until's item to its count in its chain's equivalents, a combine's or an apply's result (one a use), a give's expected item, a pick-up's item, a buy's item. The run starts after the latest product step <c>k</c> whose product she holds to its count and
/// whose later steps find every input that the steps up to <c>k</c> make (a recipe's source and target, twice the count when they are one weenie class; a give's item; a wear's item): a stone held from another errand does not skip the forging,
/// because its apply also wants the wand. None: the file's start.
/// </summary>
public static class QuestResume
{
    /// <summary>
    /// The step the run of <paramref name="quest"/> starts at, from <paramref name="held"/>. A hunt-until is made when its chain's equivalents meet its count (<see cref="QuestCombineChain.HuntHeld"/>, the hunt's own until), and a
    /// no-roll link when it has no use left (<see cref="QuestCombineChain.LinkUsesLeft"/>, the station's own "done already"); a later link's input is the pair its uses left take, as the station checks before its first use. A recall at
    /// the start that lands in <paramref name="landblock"/> is passed: she is home already.
    /// </summary>
    /// <param name="quest">The quest.</param>
    /// <param name="held">How many of a weenie class the pack and the worn slots hold.</param>
    /// <param name="landblock">The landblock she stands in (<c>0xLLLL</c>), or null when not known.</param>
    /// <param name="atPlace">Whether she stands at a go step's place, or null when not known: a start at a step that needs her at the place the go steps before it lead to (<see cref="NeedsItsPlace"/>) walks those go steps
    /// first (<see cref="QuestResumePoint.WalkFirst"/>) unless she is there. Unknown walks them.</param>
    public static QuestResumePoint From(Quest quest, Func<uint, int> held, uint? landblock = null, Func<QuestPlace, bool>? atPlace = null)
    {
        ArgumentNullException.ThrowIfNull(quest);
        ArgumentNullException.ThrowIfNull(held);
        var c = CultureInfo.InvariantCulture;
        var steps = quest.Steps;
        for (var k = steps.Count - 1; k >= 0; k--)
        {
            if (ProductOf(steps[k]) is not { } product || MadeCount(quest, steps[k], held) is var made && made < product.Count)
            {
                continue;
            }

            var need = new Dictionary<uint, int>();
            for (var s = k + 1; s < steps.Count; s++)
            {
                foreach (var (wcid, count) in NeedsOf(quest, steps[s], held))
                {
                    if (LastProducer(steps, wcid, s) is { } producer && producer <= k)
                    {
                        need[wcid] = need.GetValueOrDefault(wcid) + count;
                    }
                }
            }

            if (!need.All(n => held(n.Key) >= n.Value))
            {
                continue;
            }

            var start = k + 1;
            var passed = new List<string>();
            while (start < steps.Count && steps[start] is { Kind: QuestStepKind.Recall, Place: { } place } && landblock is { } here && place.Cell >> 16 == here)
            {
                passed.Add(string.Create(c, $"step {start} (recall: {steps[start].What}) passed: she is in its landblock 0x{here:X4} already"));
                start++;
            }

            var walk = start < steps.Count ? WalkBefore(steps, start) : null;
            if (walk is { } w && atPlace is not null && atPlace(steps[w.Last].Place!))
            {
                passed.Add(string.Create(c, $"she stands at the place of step {w.Last} ({QuestStepKinds.Word(steps[w.Last].Kind)}: {steps[w.Last].What}) already: no walk first"));
                walk = null;
            }
            else if (walk is { } first)
            {
                passed.Add(string.Create(c, $"step {start} ({QuestStepKinds.Word(steps[start].Kind)}) needs her where the go steps {first.First}-{first.Last} lead ({steps[first.Last].Place}), and she is not there: they are walked first"));
            }

            var inputs = need.Count == 0 ? string.Empty : "; the later steps' inputs held: " + string.Join(", ", need.Select(n => string.Create(c, $"{n.Key} x{n.Value} ({held(n.Key)})")));
            var counted = made == held(product.Wcid) ? string.Create(c, $"{product.Wcid} x{product.Count} held") : string.Create(c, $"{product.Wcid} x{made} of {product.Count} held in its chain's equivalents");
            return new QuestResumePoint(start, string.Create(c, $"step {k} ({QuestStepKinds.Word(steps[k].Kind)}: {steps[k].What}) is made: {counted}{inputs}{(passed.Count == 0 ? string.Empty : "; " + string.Join("; ", passed))}"), walk);
        }

        return new QuestResumePoint(0, "no step's product is held with the inputs the steps after it need: the file's start");
    }

    /// <summary>
    /// Whether a step acts on something where the go step before it left her, with no place of its own: a talk, a use, a give, a pick-up, a buy or an unlock (the station finds its person or object near her, <c>Approach</c>).
    /// </summary>
    /// <param name="step">The step.</param>
    public static bool NeedsItsPlace(QuestStep step)
    {
        ArgumentNullException.ThrowIfNull(step);
        return step.Place is null && step.Kind is QuestStepKind.Talk or QuestStepKind.Use or QuestStepKind.Give or QuestStepKind.PickUp or QuestStepKind.Buy or QuestStepKind.Unlock;
    }

    /// <summary>
    /// The go steps a start at <paramref name="start"/> walks first: when the step needs its place (<see cref="NeedsItsPlace"/>), the run of go steps with a place that ends at the last go before it, every step between them and the start
    /// having no place of its own (the Atlan wand's give: the go steps 10 to 17 up Silencia's tower, then a buy and an apply in place). Null when the step needs no place, or no such go is before it.
    /// </summary>
    private static (int First, int Last)? WalkBefore(IReadOnlyList<QuestStep> steps, int start)
    {
        if (!NeedsItsPlace(steps[start]))
        {
            return null;
        }

        var last = start - 1;
        while (last >= 0 && steps[last].Kind != QuestStepKind.Go)
        {
            if (steps[last].Place is not null)
            {
                return null; // a step between with a place of its own (a recall) moved her: the go before it is not where the step acts
            }

            last--;
        }

        if (last < 0 || steps[last].Place is null)
        {
            return null;
        }

        var first = last;
        while (first > 0 && steps[first - 1] is { Kind: QuestStepKind.Go, Place: not null })
        {
            first--;
        }

        return (first, last);
    }

    /// <summary>
    /// What a step will take from the pack when it runs on <paramref name="held"/>: a no-roll link the pair for each use it has left (the station's check before its first use, so a link done already takes nothing), any other
    /// step its <see cref="InputsOf"/>.
    /// </summary>
    private static IEnumerable<(uint Wcid, int Count)> NeedsOf(Quest quest, QuestStep step, Func<uint, int> held) =>
        !QuestCombineChain.IsNoRollLink(step) ? InputsOf(step)
        : QuestCombineChain.LinkUsesLeft(quest, step, held) is var left && left > 0 ? [(step.Item!.Wcid!.Value, QuestCombineChain.Pair * left)]
        : [];

    /// <summary>
    /// How much of a step's product is held, in the count the step itself reads: a hunt-until's chain equivalents, a no-roll link's count less its uses left, else the product's own weenie class.
    /// </summary>
    private static int MadeCount(Quest quest, QuestStep step, Func<uint, int> held)
    {
        if (step.Kind == QuestStepKind.HuntUntil && step.Item?.Wcid is not null)
        {
            return QuestCombineChain.HuntHeld(quest, step, held);
        }

        if (QuestCombineChain.IsNoRollLink(step))
        {
            return (step.Count ?? 1) - QuestCombineChain.LinkUsesLeft(quest, step, held);
        }

        return ProductOf(step) is { } product ? held(product.Wcid) : 0;
    }

    /// <summary>
    /// Whether <paramref name="held"/> already covers the run of <paramref name="quest"/> from where it would start (<see cref="From"/>), so that nothing a chest could add shortens it: every hunt-until left to run holds its count
    /// in its chain's equivalents (<see cref="QuestCombineChain.HuntHeld"/>, the fight's own until, so the hunt ends at once), and every input of a step left to run that no step left to run makes is held to its summed count. A buy's or
    /// a pick-up's product is made by the run itself. The why names the start and each count; when short, each shortfall.
    /// </summary>
    /// <param name="quest">The quest.</param>
    /// <param name="held">How many of a weenie class the pack and the worn slots hold.</param>
    public static (bool Covered, string Why) Covers(Quest quest, Func<uint, int> held)
    {
        ArgumentNullException.ThrowIfNull(quest);
        ArgumentNullException.ThrowIfNull(held);
        var c = CultureInfo.InvariantCulture;
        var steps = quest.Steps;
        var start = From(quest, held).Step;
        var have = new List<string>();
        var shortOf = new List<string>();
        var need = new Dictionary<uint, int>();
        for (var s = start; s < steps.Count; s++)
        {
            var step = steps[s];
            if (step.Kind == QuestStepKind.HuntUntil && step.Item?.Wcid is { } hunted)
            {
                var count = step.Count ?? 1;
                var equivalents = QuestCombineChain.HuntHeld(quest, step, held);
                (equivalents >= count ? have : shortOf).Add(string.Create(c, $"the hunt of step {s} holds {equivalents} of {count} {hunted} equivalents"));
            }

            foreach (var (wcid, count) in NeedsOf(quest, step, held))
            {
                if (LastProducer(steps, wcid, s) is not { } producer || producer < start)
                {
                    need[wcid] = need.GetValueOrDefault(wcid) + count;
                }
            }
        }

        foreach (var (wcid, count) in need)
        {
            (held(wcid) >= count ? have : shortOf).Add(string.Create(c, $"{wcid} x{held(wcid)} of {count}"));
        }

        var at = start < steps.Count ? string.Create(c, $"the run starts at step {start} ({QuestStepKinds.Word(steps[start].Kind)}: {steps[start].What})") : "the run has no step left";
        return shortOf.Count == 0
            ? (true, have.Count == 0 ? $"{at}; no step left takes an input the run does not make" : $"{at}; {string.Join("; ", have)}")
            : (false, $"{at}; short: {string.Join("; ", shortOf)}");
    }

    /// <summary>The product a step leaves in the pack (weenie class, count), or null.</summary>
    /// <param name="step">The step.</param>
    public static (uint Wcid, int Count)? ProductOf(QuestStep step)
    {
        ArgumentNullException.ThrowIfNull(step);
        return step.Kind switch
        {
            QuestStepKind.HuntUntil or QuestStepKind.Buy when step.Item?.Wcid is { } w => (w, step.Count ?? 1),
            QuestStepKind.PickUp when step.Item?.Wcid is { } w => (w, 1),
            QuestStepKind.Combine or QuestStepKind.Apply when step.Expect.Item?.Wcid is { } w => (w, step.Count ?? 1),
            QuestStepKind.Give when step.Expect.Item?.Wcid is { } w => (w, 1),
            _ => null,
        };
    }

    /// <summary>The weenie classes a step uses from the pack, with their counts.</summary>
    /// <param name="step">The step.</param>
    public static IEnumerable<(uint Wcid, int Count)> InputsOf(QuestStep step)
    {
        ArgumentNullException.ThrowIfNull(step);
        var times = step.Count ?? 1;
        switch (step.Kind)
        {
            case QuestStepKind.Combine or QuestStepKind.Apply when step.Item?.Wcid is { } source && step.Target?.Wcid is { } target:
                if (source == target)
                {
                    yield return (source, 2 * times);
                }
                else
                {
                    yield return (source, times);
                    yield return (target, times);
                }

                break;
            case QuestStepKind.Give or QuestStepKind.Wear when step.Item?.Wcid is { } item:
                yield return (item, 1);
                break;
        }
    }

    /// <summary>
    /// The weenie classes <paramref name="quest"/> needs kept in her packs for the sale and villa storage rules.
    /// A route that buys its own lockpicks reserves that grade only during the run. An earlier lock still needs a pick from home.
    /// </summary>
    /// <param name="quest">The quest.</param>
    /// <param name="running">Whether she is running this quest now.</param>
    public static IReadOnlySet<uint> Uses(Quest quest, bool running = false)
    {
        ArgumentNullException.ThrowIfNull(quest);
        var uses = new HashSet<uint>();
        var bought = quest.Steps.Where(s => s.Kind == QuestStepKind.Buy && s.Item?.Wcid is not null).Select(s => s.Item!.Wcid!.Value).ToHashSet();
        var picksSupplied = false;
        foreach (var step in quest.Steps)
        {
            foreach (var (wcid, _) in InputsOf(step))
            {
                if (step.Kind == QuestStepKind.Give && bought.Contains(wcid))
                {
                    continue; // given as bought (Garaena's Trade Note): the quest's own buy fetches it, so a held one stays her purse's
                }

                uses.Add(wcid);
            }

            if (ProductOf(step) is { } product)
            {
                if (step.Kind == QuestStepKind.Buy && Lockpicks.Of(product.Wcid) is not null && quest.Steps.Any(s => s.Kind == QuestStepKind.Unlock))
                {
                    picksSupplied = true;
                    if (!running)
                    {
                        continue;
                    }
                }

                uses.Add(product.Wcid);
            }

            if (step.Kind == QuestStepKind.Unlock && !picksSupplied)
            {
                uses.UnionWith(Lockpicks.All.Select(p => p.Wcid)); // any pick she holds opens the lock
            }
        }

        return uses;
    }

    private static int? LastProducer(IReadOnlyList<QuestStep> steps, uint wcid, int before)
    {
        for (var j = before - 1; j >= 0; j--)
        {
            if (ProductOf(steps[j]) is { } p && p.Wcid == wcid)
            {
                return j;
            }
        }

        return null;
    }
}
