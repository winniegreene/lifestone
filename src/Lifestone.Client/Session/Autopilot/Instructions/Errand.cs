using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Autopilot.Instructions;

/// <summary>M7 S5: one errand item of an order (a go, get, buy, use, give or equip), as the runner builds it from its entry: the id, the kind, the chat line's arguments and the line itself.</summary>
/// <param name="Id">The item's id (the runner's entry id).</param>
/// <param name="Do">The kind (what the item's <c>do</c> names).</param>
/// <param name="Args">The chat line's arguments, the words after the command (docs/instructions.md section 3: the args travel as positional lines).</param>
/// <param name="Line">The chat line the runner took.</param>
/// <param name="Person">True for a person's line, set by the runner from its entry: a person's own wear is never refused for a pin (the take's guard, and the compiled wear step's <see cref="QuestStep.PersonWear"/>).</param>
public sealed record ErrandItem(string Id, string Do, IReadOnlyList<string> Args, string Line, bool Person = false);

/// <summary>M7 S5: an errand order's ask: the compiled quest's key and the fused items in order.</summary>
/// <param name="Key">The compiled quest's key (<see cref="ErrandCompiler.KeyOf"/>).</param>
/// <param name="Items">The fused items, in the group's order.</param>
public sealed record ErrandAsk(string Key, IReadOnlyList<ErrandItem> Items);

/// <summary>M7 S5: why an errand item is refused at its take, by name.</summary>
/// <param name="Token">The refusal's token (<c>not-held</c>, <c>pack-full</c>, <c>portal-level:&lt;edge&gt;</c>).</param>
/// <param name="Detail">The same in words, with what was read.</param>
public sealed record ErrandRefusal(string Token, string Detail);

/// <summary>M7 S5: what the world shows of an errand item, read live.</summary>
/// <param name="Name"><c>done</c> (the proof after its steps) or <c>already</c> (true before any step).</param>
/// <param name="Detail">What was read, in words.</param>
public sealed record ErrandEvidence(string Name, string Detail);

/// <summary>M7 S5: how one errand item ended.</summary>
/// <param name="Id">The item's id.</param>
/// <param name="Done">True when the item ended done (or already true).</param>
/// <param name="Name"><c>done</c>, <c>already</c>, or the failing step's token (<c>buy:purse-short</c>, <c>go:hop:&lt;edge&gt;</c>, <c>&lt;kind&gt;:proof</c>).</param>
/// <param name="Detail">What was read, in words.</param>
/// <param name="Warnings">The risks the order ran anyway (owner ruling 5: a guard that refuses only for risk warns an order), each
/// <c>&lt;token&gt;: &lt;detail&gt;</c>, such as every piece an equip took off with its cantrips. Empty when there were none.</param>
public sealed record ErrandItemResult(string Id, bool Done, string Name, string Detail, IReadOnlyList<string>? Warnings = null);

/// <summary>M7 S5: one step an errand item plans, before the compiler numbers it and writes it into the compiled quest's file text.</summary>
/// <param name="Kind">The step's kind: go, buy, use, give or wear only.</param>
/// <param name="What">What the step is for, in a few words.</param>
/// <param name="Place">The place to reach, or null.</param>
/// <param name="Target">The NPC or object acted on, or null.</param>
/// <param name="Item">The item bought, given, used or worn, or null.</param>
/// <param name="Count">A buy's count (relative: the count still to buy at the take), or null.</param>
/// <param name="Expect">What the client should see after the step.</param>
/// <param name="Fact">Where the step's values come from; the compiled step's source is <c>order &lt;id&gt; step &lt;n&gt;: &lt;Fact&gt;</c>.</param>
/// <param name="Todo">A named <c>TODO(name): ...</c> for what the facts did not establish, or null.</param>
/// <param name="ItemGuid">The held copy a wear, give or use acts on (<see cref="QuestStep.ItemGuid"/>), or null.</param>
/// <param name="KeepCoin">A buy's coin kept at the counter (<see cref="QuestStep.KeepCoin"/>), or 0.</param>
public sealed record ErrandStepPlan(
    QuestStepKind Kind,
    string What,
    QuestPlace? Place,
    QuestThing? Target,
    QuestThing? Item,
    int? Count,
    QuestExpect Expect,
    string Fact,
    string? Todo = null,
    uint? ItemGuid = null,
    long KeepCoin = 0);

/// <summary>M7 S5: a compiled order errand: the quest (<see cref="Quest.Compiled"/>) and which of its steps each item owns.</summary>
/// <param name="Quest">The compiled quest.</param>
/// <param name="Map">Each item's first and last step index, in item order; <c>First &gt; Last</c> when the item has no step (it was already true at the take).</param>
public sealed record CompiledErrand(Quest Quest, IReadOnlyList<(string ItemId, int First, int Last)> Map);

/// <summary>
/// M7 S5 (docs/instructions.md section 3, the registry row's live halves): an errand kind's checks at an order's take, each a read over <see cref="OrderTurn"/>, never an act. In order: <see cref="Before"/> (a refusal by name),
/// <see cref="Already"/> (the world already says done: the item leaves the plan), <see cref="Plan"/> (the steps the compiler writes) and, after the compiled quest ended, <see cref="Proof"/>.
/// </summary>
public interface IErrandKind
{
    /// <summary>Why the item cannot be done now, by name, or null.</summary>
    /// <param name="turn">The take's read view.</param>
    /// <param name="item">The item.</param>
    ErrandRefusal? Before(OrderTurn turn, ErrandItem item);

    /// <summary>The evidence that the item is already true (named <c>already</c>), or null.</summary>
    /// <param name="turn">The take's read view.</param>
    /// <param name="item">The item.</param>
    ErrandEvidence? Already(OrderTurn turn, ErrandItem item);

    /// <summary>The item's steps, in order.</summary>
    /// <param name="turn">The take's read view.</param>
    /// <param name="item">The item.</param>
    IReadOnlyList<ErrandStepPlan> Plan(OrderTurn turn, ErrandItem item);

    /// <summary>The evidence that the item is done after its steps (named <c>done</c>), or null when the world does not show it.</summary>
    /// <param name="turn">The read view at the end.</param>
    /// <param name="item">The item.</param>
    /// <param name="stepsPassed">True when every step the item owns passed its check.</param>
    ErrandEvidence? Proof(OrderTurn turn, ErrandItem item, bool stepsPassed);
}

/// <summary>
/// M7 S5: a game-thread read view, built by the scenario at an errand order's take; it never acts. The counts, the room and the coin come through the quartermaster's views (<see cref="PackView"/>, <see cref="PurseView"/>), so
/// the pack-view ratchet holds.
/// </summary>
public sealed class OrderTurn
{
    private readonly List<uint> _scratch = [];

    /// <summary>The session's read model.</summary>
    public required GameState State { get; init; }

    /// <summary>The character's level (<see cref="PlayerQualities.LevelProperty"/>), 0 when unread.</summary>
    public required int Level { get; init; }

    /// <summary>Now, from the session's time provider.</summary>
    public required DateTimeOffset Now { get; init; }

    /// <summary>The run's ground (what the wardrobe's judge reads).</summary>
    public required HuntingGround Ground { get; init; }

    /// <summary>The journey's context: the spell table, the routes, the ground's home and the order quest book.</summary>
    public required JourneyContext Context { get; init; }

    /// <summary>What the town trip's rule reads of the character now (<see cref="TownNetworkTrip.InputOf(GameState, JourneyContext, bool, uint?)"/>).</summary>
    public required TownTripInput Town { get; init; }

    /// <summary>The coin an ordered buy keeps at the counter: the trip's own reserve (decision E9).</summary>
    public required long Reserve { get; init; }

    /// <summary>The key of the travel place that holds the body's landblock, or null (no position, or a landblock in no place).</summary>
    public string? BodyPlace => State.Self.Position is { } here ? Context.Routes.PlaceAt((ushort)(here.CellId >> 16))?.Key : null;

    /// <summary>The main pack's free slots (<see cref="PackView.MainPackFree"/>).</summary>
    public int MainPackFree => PackView.MainPackFree(State);

    /// <summary>The coin held, or -1 unread (<see cref="PurseView.Coin"/>).</summary>
    public long Coin => PurseView.Coin(State);

    /// <summary>How many items of weenie <paramref name="wcid"/> she holds, stacks summed (the gear kit's one count, with this view's own scratch list).</summary>
    /// <param name="wcid">The weenie class.</param>
    public int Held(uint wcid) => GearInventory.CountOf(State, _scratch, wcid);
}
