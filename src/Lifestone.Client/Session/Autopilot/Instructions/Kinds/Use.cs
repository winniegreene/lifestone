using System.Globalization;
using System.Text.Json;
using Lifestone.Client.Session.Quests;

namespace Lifestone.Client.Session.Autopilot.Instructions.Kinds;

/// <summary>
/// M7 S5 (section C4 of the S5 plan, the use row; decision E6): uses a target a catalog quest step names, or a held item on it (<c>use &lt;target&gt; [wcid]</c>), only where a catalog use step pairs the two with a named check: a use
/// with no check would succeed with no proof (the quest station's use step), which is a guess.
/// <list type="bullet">
/// <item>The catalog check: <c>unknown-target</c>, <c>no-route:&lt;target&gt;</c> (<see cref="PlaceStands.TargetRefusal"/>); <c>use:no-check</c> with <c>TODO(m7-instr-use-check)</c> when no catalog use step pairs the target and
/// the item with a reply, an item or a place to read.</item>
/// <item>Before, at the take: the go's town trip rule to the target's place (<see cref="Go.Reach"/>), then <c>not-held</c> for a named item she does not hold, read last so the take can leave it alone to the step when an
/// earlier item brings the item (<see cref="Buy.BroughtBy"/>).</item>
/// <item>Already: never (its resume is uncertain). The proof: its steps passed (the paired step's own check).</item>
/// <item>The plan: the go to the target's stand, then the use with the paired step's check (its expect and place) and its source copied.</item>
/// </list>
/// </summary>
public sealed class Use : IErrandKind
{
    /// <summary>The one instance.</summary>
    public static Use Instance { get; } = new();

    /// <summary>The use row's binder: <c>{"do":"use","target":"&lt;key&gt;","item":W}</c> to <c>use &lt;key&gt; [W]</c>, then the line's check.</summary>
    /// <param name="item">The item, its declared arguments checked.</param>
    public static InstructionBind Bind(JsonElement item)
    {
        var used = item.TryGetProperty("item", out var i) && i.ValueKind != JsonValueKind.Null;
        string[] args = [InstructionKinds.Text(item, "target")!, .. used ? [Buy.Word(item, "item")] : Array.Empty<string>()];
        return LineRefusal(args) ?? InstructionKinds.Line("use " + string.Join(' ', args));
    }

    /// <summary>The use row's catalog check over a chat line's arguments (<c>&lt;target&gt; [wcid]</c>), or null.</summary>
    /// <param name="args">The words after the command.</param>
    public static InstructionBind? LineRefusal(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (args.Count is < 1 or > 2 || (args.Count == 2 && InstructionKinds.WcidArg(args[1]) is null))
        {
            return InstructionKinds.Bad("use takes <target> and, for an item used on it, its weenie class id");
        }

        if (PlaceStands.TargetRefusal(args[0]) is { } refused)
        {
            return refused;
        }

        var stand = PlaceStands.Target(args[0])!;
        var item = args.Count == 2 ? InstructionKinds.WcidArg(args[1]) : null;
        return Paired(stand.Wcid, item) is null
            ? new InstructionBind(null, "use:no-check", $"TODO(m7-instr-use-check): no catalog use step pairs {stand.Name} with {(item is { } w ? Buy.NameOf(w) : "no item")} and a reply, an item or a place to read: a use with no check would end with no proof; nothing was done")
            : null;
    }

    /// <summary>The first catalog use step of target <paramref name="target"/> with item <paramref name="item"/> (or none) and a check (an expected reply, stamp or item, or a place), or null.</summary>
    /// <param name="target">The target's weenie class.</param>
    /// <param name="item">The item used on it, or null.</param>
    internal static (Quest Quest, QuestStep Step)? Paired(uint target, uint? item)
    {
        foreach (var quest in QuestCatalog.AllCited)
        {
            foreach (var step in quest.Steps)
            {
                if (step.Kind == QuestStepKind.Use && step.Target?.Wcid == target && step.Item?.Wcid == item && (!step.Expect.IsEmpty || step.Place is not null))
                {
                    return (quest, step);
                }
            }
        }

        return null;
    }

    /// <inheritdoc />
    public ErrandRefusal? Before(OrderTurn turn, ErrandItem item)
    {
        ArgumentNullException.ThrowIfNull(turn);
        ArgumentNullException.ThrowIfNull(item);
        if (Buy.AsRefusal(LineRefusal(item.Args)) is { } bad)
        {
            return bad;
        }

        var stand = PlaceStands.Target(item.Args[0])!;
        if (Go.Reach(turn, PlaceStands.Place(stand.PlaceKey)!, stand).Refusal is { } way)
        {
            return way;
        }

        return item.Args.Count == 2 && InstructionKinds.WcidArg(item.Args[1]) is { } wcid && turn.Held(wcid) == 0
            ? new ErrandRefusal("not-held", $"she holds no {Buy.NameOf(wcid)} to use (GearInventory.CountOf)") // read last: an earlier buy or get of the errand may bring it (Buy.BroughtBy)
            : null;
    }

    /// <inheritdoc />
    public ErrandEvidence? Already(OrderTurn turn, ErrandItem item) => null; // ResumeKind.Uncertain: nothing in the world says a use was made

    /// <inheritdoc />
    public IReadOnlyList<ErrandStepPlan> Plan(OrderTurn turn, ErrandItem item)
    {
        ArgumentNullException.ThrowIfNull(turn);
        ArgumentNullException.ThrowIfNull(item);
        if (LineRefusal(item.Args) is not null || PlaceStands.Target(item.Args[0]) is not { } stand || Paired(stand.Wcid, item.Args.Count == 2 ? InstructionKinds.WcidArg(item.Args[1]) : null) is not ({ } quest, { } step))
        {
            return [];
        }

        return
        [
            Go.ToStand(stand, $"to {stand.Name} for the use"),
            new ErrandStepPlan(
                QuestStepKind.Use,
                step.Item is null ? $"use {stand.Name}" : $"use {step.Item.Name} on {stand.Name}",
                step.Place,
                step.Target,
                step.Item,
                null,
                step.Expect,
                string.Create(CultureInfo.InvariantCulture, $"{step.Source} (quests/{quest.Key}.json $.steps[{step.Index}], the paired use: its check)"),
                step.Todo),
        ];
    }

    /// <inheritdoc />
    public ErrandEvidence? Proof(OrderTurn turn, ErrandItem item, bool stepsPassed) => stepsPassed ? new ErrandEvidence("done", "its use step passed the paired step's check") : null;
}
