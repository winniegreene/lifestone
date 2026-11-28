using System.Globalization;

namespace Lifestone.Client.Session.Quests;

/// <summary>One pick-up of a chest run: the step, whether she takes the piece, and why.</summary>
/// <param name="Step">The pick-up step.</param>
/// <param name="Take">True: she takes it, in this run's order.</param>
/// <param name="Why">The decision with its numbers.</param>
public sealed record QuestChestTake(QuestStep Step, bool Take, string Why);

/// <summary>
/// A chest a key opens once (docs/session.md section 218, "The chest"): every pick-up from it is decided before the key is used, and taken in one open, the file's always-taken pieces first. ACE resets the chest
/// <see cref="QuestChest.ResetSeconds"/> after its first open (<c>Chest.Open</c> queues <c>Reset</c>; <c>Reset</c> shuts it, locks it again when it is DefaultLocked and makes its contents anew), and the key is used up by the unlock
/// (<c>UnlockerHelper.ConsumeUnlocker</c>: Structure 1 goes to 0 and the key leaves her pack).
/// </summary>
public static class QuestChestPlan
{
    /// <summary>The pick-ups the key's use step opens: the steps right after it that pick up from the same container.</summary>
    /// <param name="quest">The quest.</param>
    /// <param name="use">The key's use step.</param>
    public static IReadOnlyList<QuestStep> RunAfter(Quest quest, QuestStep use)
    {
        ArgumentNullException.ThrowIfNull(quest);
        ArgumentNullException.ThrowIfNull(use);
        var run = new List<QuestStep>();
        for (var i = use.Index + 1; i < quest.Steps.Count && quest.Steps[i] is { Kind: QuestStepKind.PickUp, Target: { } t } s && t.Wcid == use.Target?.Wcid; i++)
        {
            run.Add(s);
        }

        return run;
    }

    /// <summary>
    /// The run's takes, in the order she takes them: the file's always-taken pieces first, then the rest, each in file order. A piece she holds already is not taken; a piece the file always takes is taken whatever it weighs; any
    /// other is taken when its burden (the file's) fits under the carry line on what she carries now plus what the run takes before it, and left by name when it does not or when the file names no burden (the gate does not guess).
    /// </summary>
    /// <param name="run">The pick-ups (<see cref="RunAfter"/>).</param>
    /// <param name="carry">The quest's burden gate, or null: every piece is taken.</param>
    /// <param name="burden">Her burden now.</param>
    /// <param name="capacity">Her burden capacity.</param>
    /// <param name="held">Whether she holds a piece of the weenie class already.</param>
    public static IReadOnlyList<QuestChestTake> Decide(IReadOnlyList<QuestStep> run, QuestCarry? carry, int burden, int capacity, Func<uint, bool> held)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(held);
        var c = CultureInfo.InvariantCulture;
        var ordered = run.Where(s => carry is null || carry.TakesAlways(s.Item!.Wcid!.Value)).Concat(run.Where(s => carry is not null && !carry.TakesAlways(s.Item!.Wcid!.Value))).ToList();
        var load = burden;
        var takes = new List<QuestChestTake>();
        foreach (var step in ordered)
        {
            var wcid = step.Item!.Wcid!.Value;
            if (held(wcid))
            {
                takes.Add(new QuestChestTake(step, false, $"{step.Item.Name} is held already"));
                continue;
            }

            if (carry is null || carry.TakesAlways(wcid))
            {
                load += step.Burden ?? 0;
                takes.Add(new QuestChestTake(step, true, carry is null ? "no burden gate" : $"{step.Item.Name} is the quest's own: always taken"));
                continue;
            }

            if (step.Burden is not { } own)
            {
                takes.Add(new QuestChestTake(step, false, $"{step.Item.Name}: the file names no burden, and the gate does not guess"));
                continue;
            }

            var fits = carry.Fits(load, capacity, own);
            takes.Add(new QuestChestTake(step, fits, string.Create(c, $"{step.Item.Name}: burden {load} + {own} against {carry.LinePercent}% of {capacity}: {(fits ? "fits" : "too heavy")}")));
            load += fits ? own : 0;
        }

        return takes;
    }
}
