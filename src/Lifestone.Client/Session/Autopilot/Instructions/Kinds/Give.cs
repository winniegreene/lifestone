using System.Globalization;
using System.Text.Json;
using Lifestone.Client.Session.Quests;

namespace Lifestone.Client.Session.Autopilot.Instructions.Kinds;

/// <summary>
/// M7 S5 (section C4 of the S5 plan, the give row; decision E6): gives a held item to an NPC a catalog quest step names (<c>give &lt;target&gt; &lt;wcid&gt;</c>; the item is needed).
/// <list type="bullet">
/// <item>The catalog check: <c>unknown-target</c>, <c>no-route:&lt;target&gt;</c> (<see cref="PlaceStands.TargetRefusal"/>); the item.</item>
/// <item>Before, at the take: the go's town trip rule to the NPC's place (<see cref="Go.Reach"/>), then <c>not-held</c>, read last so the take can leave it alone to the step when an earlier item brings the item
/// (<see cref="Buy.BroughtBy"/>).</item>
/// <item>Already: never (its resume is uncertain). The proof: its steps passed (the item left her and the server's give line, the quest station's give step).</item>
/// <item>The plan: the go to the NPC's stand, then the give, its check from a catalog give step that pairs the NPC and the item, else none, named <c>TODO(m7-instr-give-unpaired)</c>.</item>
/// </list>
/// </summary>
public sealed class Give : IErrandKind
{
    /// <summary>The one instance.</summary>
    public static Give Instance { get; } = new();

    /// <summary>The give row's binder: <c>{"do":"give","target":"&lt;key&gt;","item":W}</c> to <c>give &lt;key&gt; W</c>, then the line's check; a give with no item is refused.</summary>
    /// <param name="item">The item, its declared arguments checked.</param>
    public static InstructionBind Bind(JsonElement item)
    {
        if (!item.TryGetProperty("item", out var given) || given.ValueKind == JsonValueKind.Null)
        {
            return InstructionKinds.Bad("give needs item (the held item to give)");
        }

        string[] args = [InstructionKinds.Text(item, "target")!, Buy.Word(item, "item")];
        return LineRefusal(args) ?? InstructionKinds.Line("give " + string.Join(' ', args));
    }

    /// <summary>The give row's catalog check over a chat line's arguments (<c>&lt;target&gt; &lt;wcid&gt;</c>), or null.</summary>
    /// <param name="args">The words after the command.</param>
    public static InstructionBind? LineRefusal(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (args.Count != 2 || InstructionKinds.WcidArg(args[1]) is null)
        {
            return InstructionKinds.Bad("give takes <npc> and the held item's weenie class id");
        }

        return PlaceStands.TargetRefusal(args[0]);
    }

    /// <summary>The first catalog give step of NPC <paramref name="target"/> and item <paramref name="item"/>, or null.</summary>
    internal static (Quest Quest, QuestStep Step)? Paired(uint target, uint item)
    {
        foreach (var quest in QuestCatalog.AllCited)
        {
            foreach (var step in quest.Steps)
            {
                if (step.Kind == QuestStepKind.Give && step.Target?.Wcid == target && step.Item?.Wcid == item)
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

        var wcid = InstructionKinds.WcidArg(item.Args[1])!.Value;
        return turn.Held(wcid) == 0 ? new ErrandRefusal("not-held", $"she holds no {Buy.NameOf(wcid)} to give (GearInventory.CountOf)") : null; // read last: an earlier buy or get of the errand may bring it (Buy.BroughtBy)
    }

    /// <inheritdoc />
    public ErrandEvidence? Already(OrderTurn turn, ErrandItem item) => null; // ResumeKind.Uncertain: a give leaves no mark the world shows

    /// <inheritdoc />
    public IReadOnlyList<ErrandStepPlan> Plan(OrderTurn turn, ErrandItem item)
    {
        ArgumentNullException.ThrowIfNull(turn);
        ArgumentNullException.ThrowIfNull(item);
        if (LineRefusal(item.Args) is not null || PlaceStands.Target(item.Args[0]) is not { } stand)
        {
            return [];
        }

        var c = CultureInfo.InvariantCulture;
        var wcid = InstructionKinds.WcidArg(item.Args[1])!.Value;
        var given = new QuestThing(wcid, ItemSources.NameOf(wcid) ?? string.Create(c, $"weenie {wcid}"));
        var give = Paired(stand.Wcid, wcid) is ({ } quest, { } step)
            ? new ErrandStepPlan(QuestStepKind.Give, $"give {step.Item!.Name} to {stand.Name}", null, step.Target, step.Item, null, step.Expect, string.Create(c, $"{step.Source} (quests/{quest.Key}.json $.steps[{step.Index}], the paired give: its check)"), step.Todo)
            : new ErrandStepPlan(
                QuestStepKind.Give,
                $"give {given.Name} to {stand.Name}",
                null,
                new QuestThing(stand.Wcid, stand.Name),
                given,
                null,
                Go.Nothing,
                string.Create(c, $"the order's give of {given} to {stand.Name} ({stand.Source})"),
                $"TODO(m7-instr-give-unpaired): no catalog give step pairs {stand.Name} with {given}: the check is the item leaving her and the server's give line, no reply or item is expected");
        return [Go.ToStand(stand, $"to {stand.Name} for the give"), give];
    }

    /// <inheritdoc />
    public ErrandEvidence? Proof(OrderTurn turn, ErrandItem item, bool stepsPassed) => stepsPassed ? new ErrandEvidence("done", "its give step passed: the item left her") : null;
}
