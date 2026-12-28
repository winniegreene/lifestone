using System.Globalization;
using System.Text.RegularExpressions;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;

namespace Lifestone.Client.Session.Mage;

/// <summary>Everything the coin rule reads.</summary>
/// <param name="Rule">The ladder's values.</param>
/// <param name="Coin">The coin ACE's line says she lost, or null when the line names none.</param>
/// <param name="Cell">The corpse's cell.</param>
/// <param name="Ground">The ground that holds the corpse, or null.</param>
/// <param name="Gate">The rung owner's answer for that ground.</param>
public readonly record struct CorpseCoinAsk(LadderCorpseCoin Rule, long? Coin, uint Cell, HuntingGround? Ground, CorpseRunAnswer Gate);

/// <summary>The rule's answer.</summary>
/// <param name="Fetch">True when she walks to the corpse for its coin.</param>
/// <param name="Reason">The name: <c>met</c>, <c>coin-destroyed</c>, <c>coin-unread</c>, <c>coin-short</c>, <c>cell-unsafe</c> or <c>gate-held:&lt;rung&gt;</c>.</param>
public readonly record struct CorpseCoinAnswer(bool Fetch, string Reason);

/// <summary>
/// M6 7 AY (the owner's decision of 2026-11-06): she fetches her corpse for coin when it is safe to reach: the corpse holds at least <see cref="LadderCorpseCoin.MinCoin"/>, its cell is on the ground's <see cref="GroundCorpseFetch"/> list and outside every keep-out, and the
/// rung owner lets her go (<see cref="RungOwner.CorpseRun"/>). The conditions are read in that order after the first: the server's own fact, <see cref="LadderCorpseCoin.OnCorpse"/>: with <c>corpse_destroy_pyreals</c> on (ACE's default, @95ef426d <c>WorldObjects/Player_Death.cs:569-578</c>; the server mod turns it off, retail's rule) a dead player's coin
/// is destroyed and the corpse holds none, so the rule answers <c>coin-destroyed</c> and no walk is made for nothing. Pure. Only the handler calls it, once a death, for a death that owes no item; a corpse that owes an item goes by the gate alone.
/// </summary>
public static partial class CorpseCoinRule
{
    /// <summary>The coin of ACE's <c>You've lost 4,640 Pyreals, and your ...!</c> (<c>Player_Death.cs:700-725</c> @95ef426d: the stack in <c>N0</c>, then the plural), or null when the line names none.</summary>
    /// <param name="lostLine">The line, or null.</param>
    public static long? CoinLost(string? lostLine)
    {
        if (lostLine is null || CoinText().Match(lostLine) is not { Success: true } match)
        {
            return null;
        }

        return long.TryParse(match.Groups[1].Value, NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out var coin) ? coin : null;
    }

    /// <summary>True when the corpse's cell is safe to reach: on the ground's list and outside the keep-outs, whatever the level.</summary>
    /// <param name="ground">The ground that holds the corpse, or null.</param>
    /// <param name="cell">The corpse's cell.</param>
    public static bool Safe(HuntingGround? ground, uint cell)
    {
        if (ground?.CorpseFetch is not { } list || !ground.InLandblocks(cell))
        {
            return false;
        }

        return list.Holds(cell) && (ground.Hunt is null || (!ground.Hunt.KeepOut.Contains(cell) && !ground.Hunt.DropBack.Contains(cell)));
    }

    /// <summary>True when the ground has no <c>corpse_fetch</c> section and the cell is one she hunts: in the ground's landblocks, outside its keep-out and drop-back cells. The answer for a ground that does not say.</summary>
    /// <param name="ground">The ground that holds the corpse, or null.</param>
    /// <param name="cell">The corpse's cell.</param>
    public static bool SafeOnHuntCell(HuntingGround? ground, uint cell)
        => ground is { CorpseFetch: null } && ground.InLandblocks(cell) && (ground.Hunt is null || (!ground.Hunt.KeepOut.Contains(cell) && !ground.Hunt.DropBack.Contains(cell)));

    /// <summary>
    /// Whether a trip for what the corpse holds may walk to its cell: a cell on the ground's list (<see cref="Safe"/>), a hunted one on a ground without a list (<see cref="SafeOnHuntCell"/>), or, for a ladder with
    /// <see cref="LadderCorpseCoin.HuntedCells"/>, any cell of the ground outside its keep-out. The lists were measured for the war mage's fights; a fighter dies where his own rating sent him to hunt. A drop-back cell counts for
    /// him: it is held out only after deaths to big packs, and his body still lies there.
    /// </summary>
    /// <param name="rule">The ladder's values.</param>
    /// <param name="ground">The ground that holds the corpse, or null.</param>
    /// <param name="cell">The corpse's cell.</param>
    public static bool SafeForTrip(LadderCorpseCoin rule, HuntingGround? ground, uint cell)
        => Safe(ground, cell) || SafeOnHuntCell(ground, cell) || (rule.HuntedCells && ground is not null && ground.InLandblocks(cell) && (ground.Hunt is null || !ground.Hunt.KeepOut.Contains(cell)));

    /// <summary>The answer (see the class).</summary>
    /// <param name="ask">What is known.</param>
    public static CorpseCoinAnswer Decide(in CorpseCoinAsk ask)
    {
        if (!ask.Rule.OnCorpse)
        {
            return new(false, "coin-destroyed");
        }

        if (ask.Coin is not { } coin)
        {
            return new(false, "coin-unread");
        }

        if (coin < ask.Rule.MinCoin)
        {
            return new(false, "coin-short");
        }

        if (!Safe(ask.Ground, ask.Cell))
        {
            return new(false, "cell-unsafe");
        }

        return ask.Gate.Open ? new(true, "met") : new(false, ask.Gate.Reason);
    }

    /// <summary>The decision on one log line, met or not, with every input.</summary>
    /// <param name="ask">What was read.</param>
    /// <param name="answer">The answer.</param>
    public static string Line(in CorpseCoinAsk ask, CorpseCoinAnswer answer)
    {
        var c = CultureInfo.InvariantCulture;
        return string.Create(c, $"corpse fetch: coin={ask.Coin?.ToString(c) ?? "unread"} min={ask.Rule.MinCoin} on_corpse={(ask.Rule.OnCorpse ? "yes" : "no")} cell=0x{ask.Cell:X8} ground={ask.Ground?.Key ?? "none"} safe={(Safe(ask.Ground, ask.Cell) ? "yes" : "no")} gate={(ask.Gate.Open ? "open" : "shut")} ({ask.Gate.Reason}) -> {(answer.Fetch ? "fetch" : "no-fetch")}:{answer.Reason}");
    }

    /// <summary>M6 7 BB: whether a corpse that owes something she needs is worth the walk, and why not (see <see cref="CorpseTripAsk"/>). The need first, then the cell, then the gate: a corpse she does not need, or whose cell is not safe, is left by name.</summary>
    /// <param name="ask">What is known.</param>
    public static CorpseCoinAnswer DecideTrip(in CorpseTripAsk ask)
    {
        var need = ask.WornMissing > 0 ? "worn-gear"
            : !ask.CasterKept ? "caster"
            : ask.KitLost ? "kit"
            : ask.QuestItemLost ? "quest-item"
            : ask.ItemValue is { } value && value >= ask.Rule.MinItemValue ? "value"
            : ask.Rule.OnCorpse && ask.Coin is { } coin && coin >= ask.Rule.MinCoin ? "coin"
            : ask.Unread ? "unread"
            : null;
        if (need is null)
        {
            return new(false, "nothing-needed");
        }

        if (!ask.Gate.Open)
        {
            return new(false, ask.Gate.Reason); // a shut gate speaks first (AY: a shut gate means no fetch, whatever the cell)
        }

        if (ask.Quest is { } walk)
        {
            return walk.RoundLeft >= walk.RoundSeconds ? new(true, need) : new(false, DeathLegVerdict.TripAbortRoundShort); // no ground holds a quest's own place: what the quest asks of its walk there is asked of this one
        }

        return SafeForTrip(ask.Rule, ask.Ground, ask.Cell) ? new(true, need) : new(false, "cell-unsafe");
    }

    /// <summary>The trip decision on one log line, with every input.</summary>
    /// <param name="ask">What was read.</param>
    /// <param name="answer">The answer.</param>
    public static string TripLine(in CorpseTripAsk ask, CorpseCoinAnswer answer)
    {
        var c = CultureInfo.InvariantCulture;
        return string.Create(c, $"corpse trip: worn_missing={ask.WornMissing} caster_kept={(ask.CasterKept ? "yes" : "no")} kit_lost={(ask.KitLost ? "yes" : "no")} quest_item_lost={(ask.QuestItemLost ? "yes" : "no")} item_value={ask.ItemValue?.ToString(c) ?? "unread"} min_value={ask.Rule.MinItemValue} coin={ask.Coin?.ToString(c) ?? "unread"} min_coin={ask.Rule.MinCoin} on_corpse={(ask.Rule.OnCorpse ? "yes" : "no")} diff_unread={(ask.Unread ? "yes" : "no")} cell=0x{ask.Cell:X8} ground={ask.Ground?.Key ?? "none"} safe={(SafeForTrip(ask.Rule, ask.Ground, ask.Cell) ? "yes" : "no")} gate={(ask.Gate.Open ? "open" : "shut")} ({ask.Gate.Reason}){(ask.Quest is { } walk ? string.Create(c, $" quest_round={walk.RoundLeft:0}/{walk.RoundSeconds}") : string.Empty)} -> {(answer.Fetch ? "walk" : "leave-corpse")}:{answer.Reason}");
    }

    /// <summary>
    /// The quests whose items make a corpse worth its trip for a character of <paramref name="role"/>: the item any quest ends with, and the items the steps of one still to run hand over or fetch. The Academy's full route is left out:
    /// its armour (Leather Gauntlets, Leather Leggings, Leather Cap) is ordinary loot by those names too, and nothing drops on a corpse at the levels it is run at (ACE's <c>Player_Death.cs</c> GetNumItemsDropped: none at 10 and under).
    /// </summary>
    /// <param name="role">The role whose quests count.</param>
    /// <param name="timers">The character's quest timers, or null when not known: then every quest of the role counts as still to run.</param>
    public static IEnumerable<Quest> QuestsWanted(CharacterRole role, QuestTimers? timers)
    {
        var open = QuestCatalog.For(role).Where(q => timers is null || QuestMaterials.StillToRun(q, timers)).Select(q => q.Key).ToHashSet(StringComparer.Ordinal);
        return QuestCatalog.All.Where(q => q.Key != Scenarios.Journey.AcademyStation.FullRouteKey).Select(q => open.Contains(q.Key) ? q : q with { Steps = [] });
    }

    /// <summary>
    /// True when ACE's drop line (<c>CalculateDeathItems</c>, Player_Death.cs) names an item of one of the <paramref name="quests"/>: its done item, or the item of a give, pick-up, combine, apply or hunt-until step. The line names items
    /// by name only, so the catalog's item names are the one quest-item list there is. An item is named by its whole name ("your Long Leather Gauntlets" is no Leather Gauntlets); a stack by its count and ACE's plural, which the
    /// catalog does not hold, so in a stack the name is looked for inside.
    /// </summary>
    /// <param name="lostLine">The drop line's text, or null.</param>
    /// <param name="quests">The quests whose items count.</param>
    public static bool QuestItemNamed(string? lostLine, IEnumerable<Quest> quests)
    {
        if (string.IsNullOrEmpty(lostLine))
        {
            return false;
        }

        var lost = LostItems(lostLine);
        return quests.SelectMany(quest => quest.Steps
                .Where(st => st.Kind is QuestStepKind.Give or QuestStepKind.PickUp or QuestStepKind.Combine or QuestStepKind.Apply or QuestStepKind.HuntUntil)
                .Select(st => st.Item?.Name)
                .Append(quest.Done.Item?.Name))
            .Any(n => !string.IsNullOrEmpty(n) && (n.Contains(LostSeparator, StringComparison.Ordinal)
                ? lostLine.Contains(n, StringComparison.OrdinalIgnoreCase)
                : lost.Any(i => i.Stack ? i.Name.Contains(n, StringComparison.OrdinalIgnoreCase) : string.Equals(i.Name, n, StringComparison.OrdinalIgnoreCase))));
    }

    private const string LostSeparator = ", "; // DropMessage joins with it, the last item after ", and " and each but coin after "your "; a name that holds it is looked for whole

    /// <summary>The items of the line as its message names them (Player_Death.cs DropMessage): a stack with its count, a single item by its name alone.</summary>
    private static List<(string Name, bool Stack)> LostItems(string line)
    {
        var text = line.StartsWith(LostPrefix, StringComparison.OrdinalIgnoreCase) ? line[LostPrefix.Length..] : line;
        var items = new List<(string, bool)>();
        foreach (var part in text.TrimEnd('!', ' ').Split(LostSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var item = part.StartsWith("and ", StringComparison.Ordinal) ? part[4..] : part;
            item = item.StartsWith("your ", StringComparison.Ordinal) ? item[5..] : item;
            var count = StackCount().Match(item);
            items.Add(count.Success ? (item[count.Length..], true) : (item, false));
        }

        return items;
    }

    private const string LostPrefix = "You've lost ";

    [GeneratedRegex(@"^\d[\d,]* ")]
    private static partial Regex StackCount();

    [GeneratedRegex(@"\b(\d[\d,]*) Pyreals?\b")]
    private static partial Regex CoinText();
}

/// <summary>What the trip rule reads (M6 7 BB; the coin, M6 7 finish): the trip is for what she needs: worn gear, the kit, a caster, a quest item, an item worth <see cref="LadderCorpseCoin.MinItemValue"/> or more, or at least <see cref="LadderCorpseCoin.MinCoin"/> coin where the server leaves it on the corpse.</summary>
/// <param name="Rule">The ladder's values.</param>
/// <param name="WornMissing">Pieces worn before the death that she does not hold now.</param>
/// <param name="CasterKept">False when the wielded caster left her hands.</param>
/// <param name="KitLost">True when ACE's drop line names a healing kit.</param>
/// <param name="QuestItemLost">True when ACE's drop line names a quest item (<see cref="CorpseCoinRule.QuestItemNamed"/>).</param>
/// <param name="ItemValue">The Value of the dearest item the line names, or null: the corpse is unopened and the line carries no Value (TODO(corpse-item-value)).</param>
/// <param name="Unread">True when ACE's drop lines could not be tied to the death, so the diff is unread and the corpse might hold anything.</param>
/// <param name="Cell">The corpse's cell.</param>
/// <param name="Ground">The ground that holds the corpse, or null.</param>
/// <param name="Gate">The rung owner's answer for that ground.</param>
/// <param name="Coin">The coin ACE's line says she lost, or null when the line names none.</param>
/// <param name="Quest">For a corpse in a place only a quest's own travel reaches, the quest's walk there; else null.</param>
public readonly record struct CorpseTripAsk(LadderCorpseCoin Rule, int WornMissing, bool CasterKept, bool KitLost, bool QuestItemLost, long? ItemValue, bool Unread, uint Cell, HuntingGround? Ground, CorpseRunAnswer Gate, long? Coin = null, CorpseQuestWalk? Quest = null);

/// <summary>A quest's walk to a place only its own travel reaches (<see cref="Travel.TravelRoutes.OfQuests"/>).</summary>
/// <param name="RoundSeconds">The most of the buff bot's round any step of the quest asks for there (<see cref="QuestStep.RoundSeconds"/>); 0 when none asks.</param>
/// <param name="RoundLeft">The seconds every line of the round still stands.</param>
public readonly record struct CorpseQuestWalk(int RoundSeconds, double RoundLeft);
