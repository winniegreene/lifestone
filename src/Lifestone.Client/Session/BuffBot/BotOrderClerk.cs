using System.Globalization;
using Lifestone.ServerTools;

namespace Lifestone.Client.Session.BuffBot;

/// <summary>What Koji's clerk reads for an order: what he carries and the people he knows of.</summary>
/// <param name="Self">His object id.</param>
/// <param name="SelfName">His name.</param>
/// <param name="Items">Everything he carries.</param>
/// <param name="Bank">His bank's notebook.</param>
/// <param name="Ledger">His ledger.</param>
/// <param name="Heard">The people heard in this run (told or gave), by object id.</param>
/// <param name="InView">The nearest player in his view of a name (exact, as ACE spells it), or null.</param>
public sealed record BotOrderView(uint Self, string SelfName, IReadOnlyList<BotCarried> Items, BotBank Bank, BuffBotLedger Ledger, IReadOnlyDictionary<uint, string> Heard, Func<string, uint?> InView);

/// <summary>A character an order names, as found.</summary>
/// <param name="Guid">Its object id.</param>
/// <param name="Name">Its name as he knows it.</param>
/// <param name="Source">Where it was found: <c>in-view</c>, <c>heard</c>, <c>ledger</c> or <c>bank</c>.</param>
public readonly record struct BotPerson(uint Guid, string Name, string Source)
{
    /// <summary>True when it is online now (in his view, or heard in this run).</summary>
    public bool Online => Source is "in-view" or "heard";
}

/// <summary>An act an order asks of his pack: a whole item or part of a stack, dropped or given.</summary>
/// <param name="Kind"><see cref="BotOrderKinds.Drop"/> or <see cref="BotOrderKinds.Give"/>.</param>
/// <param name="Item">The item.</param>
/// <param name="Name">Its name.</param>
/// <param name="Count">How many: the whole stack, or less (a split).</param>
/// <param name="StackBefore">Its stack before the act.</param>
/// <param name="Target">The receiver (give), else null.</param>
/// <param name="Banked">The notebook's entry when the item is banked (a give back to its giver), else null.</param>
public sealed record BotOrderStep(string Kind, uint Item, string Name, int Count, int StackBefore, BotPerson? Target, BotBankEntry? Banked)
{
    /// <summary>True when part of the stack goes (ACE's split), false for the whole item.</summary>
    public bool Split => Count < StackBefore;
}

/// <summary>A clerk's answer: a refusal by name, a plan, or an order already done (a credit).</summary>
/// <param name="Refusal">The refusal's name, or null.</param>
/// <param name="Detail">What it means in words.</param>
/// <param name="Step">The act to take (drop, give), or null.</param>
/// <param name="Evidence">What was read, for the report.</param>
/// <param name="Tell">A line to tell <paramref name="TellTo"/>, or null.</param>
/// <param name="TellTo">Who hears <paramref name="Tell"/>.</param>
public sealed record BotOrderAnswer(string? Refusal, string Detail, BotOrderStep? Step, IReadOnlyList<KeyValuePair<string, object>> Evidence, string? Tell = null, BotPerson? TellTo = null)
{
    /// <summary>A refusal.</summary>
    /// <param name="name">Its name.</param>
    /// <param name="detail">Its words.</param>
    public static BotOrderAnswer Refused(string name, string detail) => new(name, detail, null, []);
}

/// <summary>
/// The rules of Koji's orders (docs/bot-orders.md section 3), pure over what he carries and knows. Each order is read against the live pack before it acts, and checked after
/// (<see cref="Check"/>): the item left his pack, or its stack shrank by the count.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><b>Credit.</b> The character is found in his view first, then among the people heard in this run, then in his ledger, then in his bank's notebook; the first place that knows the name decides. Two object ids of one name there (a
/// character deleted and made again keeps its name and gets a new id) are refused <c>ambiguous</c> unless the order's <c>guid</c> picks one. The credits go to that id, as a Platinum Scarab given would add them; he is never
/// credited himself.</item>
/// <item><b>Drop.</b> Any one item he carries or wears. A worn item and a banked piece need the order's <c>force</c> (a banked piece's giver alone has it back, M6 D144, so dropping one is said in so many words; the
/// notebook strikes it once it has left his pack); ACE takes a worn item off first and refuses an attuned one. A side pack goes only empty: what is in it would go with it. A banked piece goes whole.</item>
/// <item><b>Give.</b> What he carries (never what he wears), to a character in his view only (ACE gives to someone it can reach). A banked piece goes only to its giver, and the notebook strikes it once it has left his pack.</item>
/// </list>
/// </remarks>
public static class BotOrderClerk
{
    /// <summary>Adds an order's credits to the ledger, or refuses it by name. A dry run reads everything and adds nothing.</summary>
    /// <param name="order">A <see cref="BotOrderKinds.Credit"/> order.</param>
    /// <param name="view">What he knows.</param>
    public static BotOrderAnswer Credit(BotOrder order, BotOrderView view)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(view);
        if (order.Kind != BotOrderKinds.Credit || order.Count is not { } count || order.Character is not { } name)
        {
            return BotOrderAnswer.Refused("bad-args", "a credit names a character and a count");
        }

        if (Find(name, order.CharacterGuid, view, inViewOnly: false) is not { } found)
        {
            return Unfound(name, order.CharacterGuid, view, inViewOnly: false);
        }

        if (found.Refusal is { } refusal)
        {
            return BotOrderAnswer.Refused(refusal, found.Detail);
        }

        var who = found.Person!.Value;
        var before = view.Ledger.CreditsOf(who.Guid);
        var after = before;
        if (!order.DryRun)
        {
            for (var i = 0; i < count; i++)
            {
                after = view.Ledger.AddCredit(who.Guid, who.Name);
            }
        }

        var c = CultureInfo.InvariantCulture;
        var evidence = Evidence(("character", who.Name), ("guid", who.Guid), ("found_in", who.Source), ("added", order.DryRun ? 0 : count), ("credits_before", before), ("credits_after", after), ("online", who.Online));
        var detail = order.DryRun
            ? string.Create(c, $"checked: {count} credit(s) would go to {who.Name} (0x{who.Guid:X8}, found {Where(who.Source)}), who holds {before}")
            : string.Create(c, $"{count} credit(s) added to {who.Name} (0x{who.Guid:X8}, found {Where(who.Source)}): {before} before, {after} now");
        return new BotOrderAnswer(null, detail, null, evidence, order.DryRun || !who.Online ? null : BuffBotWire.Credits(after), who);
    }

    /// <summary>Reads a drop or a give against the live pack: the act to take, or the refusal by name.</summary>
    /// <param name="order">A <see cref="BotOrderKinds.Drop"/> or <see cref="BotOrderKinds.Give"/> order.</param>
    /// <param name="view">What he carries and knows.</param>
    public static BotOrderAnswer Plan(BotOrder order, BotOrderView view)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(view);
        var c = CultureInfo.InvariantCulture;
        if (!BotOrderKinds.Acts(order.Kind))
        {
            return BotOrderAnswer.Refused("bad-args", $"{order.Kind} is not an act on his pack");
        }

        var item = view.Items.FirstOrDefault(i => i.Guid == order.Item);
        if (item is null)
        {
            return BotOrderAnswer.Refused("not-carried", string.Create(c, $"he carries nothing with the object id 0x{order.Item:X8} (read the inventory again: a stack given or merged gets a new id)"));
        }

        var label = item.Name ?? string.Create(c, $"0x{item.Guid:X8}");
        var drop = order.Kind == BotOrderKinds.Drop;
        if (item.Where == BotCarriedWhere.Worn && !(drop && order.Force))
        {
            return BotOrderAnswer.Refused("worn", drop
                ? $"'{label}' is worn or wielded: add force true to drop it (ACE takes it off first, and refuses an attuned item)"
                : $"'{label}' is worn or wielded: he gives only what he carries");
        }

        var inside = view.Items.Count(i => i.Container == item.Guid);
        if (item.IsPack && inside > 0)
        {
            return BotOrderAnswer.Refused("a-pack", string.Create(c, $"'{label}' is a side pack with {inside} item(s) in it, which would go with it: order them one at a time, then the empty pack"));
        }

        var count = order.Count ?? item.Stack;
        if (count > item.Stack)
        {
            return BotOrderAnswer.Refused("bad-count", string.Create(c, $"count {count} is over the {item.Stack} in the stack of '{label}'"));
        }

        var banked = view.Bank.OfItem(item.Guid);
        if (drop)
        {
            if (banked is not null && !order.Force)
            {
                return BotOrderAnswer.Refused("banked", $"'{label}' is #{banked.Number.ToString(c)} in his bank, held for {banked.GiverName}: only its giver has it back (give it to {banked.GiverName}), or add force true to drop it and strike it from his notebook");
            }

            if (banked is not null && count != item.Stack)
            {
                return BotOrderAnswer.Refused("bad-count", $"'{label}' is banked whole: it is dropped whole, not {count.ToString(c)} of {item.Stack.ToString(c)}");
            }

            var dropEvidence = Evidence(("item", item.Guid), ("name", label), ("count", count), ("stack_before", item.Stack), ("kind", BotPicture.KindOf(item, view.Bank)), ("forced", order.Force));
            var what = item.Where == BotCarriedWhere.Worn ? " (worn: ACE takes it off first)" : banked is not null ? $" (#{banked.Number.ToString(c)} held for {banked.GiverName}: struck from his notebook once it has left his pack)" : string.Empty;
            return new BotOrderAnswer(null, string.Create(c, $"{(order.DryRun ? "checked: would drop" : "drops")} {count} of {item.Stack} '{label}' where he stands{what}"), new BotOrderStep(BotOrderKinds.Drop, item.Guid, label, count, item.Stack, null, banked), dropEvidence);
        }

        if (order.Character is not { } name)
        {
            return BotOrderAnswer.Refused("bad-args", "a give names a character");
        }

        if (Find(name, order.CharacterGuid, view, inViewOnly: true) is not { } found)
        {
            return Unfound(name, order.CharacterGuid, view, inViewOnly: true);
        }

        if (found.Refusal is { } refusal)
        {
            return BotOrderAnswer.Refused(refusal, found.Detail);
        }

        var to = found.Person!.Value;
        if (banked is not null && banked.Giver != to.Guid)
        {
            return BotOrderAnswer.Refused("banked-for-another", $"'{label}' is #{banked.Number.ToString(c)} in his bank, held for {banked.GiverName} (0x{banked.Giver:X8}): only its giver has it back, not {to.Name}");
        }

        if (banked is not null && count != item.Stack)
        {
            return BotOrderAnswer.Refused("bad-count", $"'{label}' is banked whole: it goes back whole, not {count.ToString(c)} of {item.Stack.ToString(c)}");
        }

        var evidence = Evidence(("item", item.Guid), ("name", label), ("count", count), ("stack_before", item.Stack), ("kind", BotPicture.KindOf(item, view.Bank)), ("to", to.Name), ("to_guid", to.Guid));
        return new BotOrderAnswer(null, string.Create(c, $"{(order.DryRun ? "checked: would give" : "gives")} {count} of {item.Stack} '{label}' to {to.Name}{(banked is null ? string.Empty : $" (its giver: #{banked.Number} back from the bank)")}"), new BotOrderStep(BotOrderKinds.Give, item.Guid, label, count, item.Stack, to, banked), evidence);
    }

    /// <summary>The check after an act: done when the item left his pack (the whole of it) or its stack shrank by the count (a split); else failed, with what was read.</summary>
    /// <param name="step">The act taken.</param>
    /// <param name="after">What he carries now.</param>
    /// <param name="outcome">The action's outcome in words (ACE's answer).</param>
    public static (bool Done, string Detail, int StackAfter) Check(BotOrderStep step, IReadOnlyList<BotCarried> after, string outcome)
    {
        ArgumentNullException.ThrowIfNull(step);
        ArgumentNullException.ThrowIfNull(after);
        var c = CultureInfo.InvariantCulture;
        var still = after.FirstOrDefault(i => i.Guid == step.Item);
        var stackAfter = still?.Stack ?? 0;
        var verb = step.Kind == BotOrderKinds.Drop ? "dropped" : "given to " + step.Target?.Name;
        if (!step.Split)
        {
            return still is null
                ? (true, string.Create(c, $"'{step.Name}' {verb}: it left his pack ({outcome})"), 0)
                : (false, string.Create(c, $"'{step.Name}' is still in his pack ({outcome})"), stackAfter);
        }

        var want = step.StackBefore - step.Count;
        return stackAfter == want
            ? (true, string.Create(c, $"{step.Count} '{step.Name}' {verb}: his stack went from {step.StackBefore} to {stackAfter} ({outcome})"), stackAfter)
            : (false, string.Create(c, $"his stack of '{step.Name}' is {stackAfter}, not {want} ({outcome})"), stackAfter);
    }

    private sealed record Found(BotPerson? Person, string? Refusal, string Detail);

    // The first place that knows the name decides; two ids of the name there need the order's guid.
    private static Found? Find(string name, uint? guid, BotOrderView view, bool inViewOnly)
    {
        if (string.Equals(name, view.SelfName, StringComparison.OrdinalIgnoreCase))
        {
            return new Found(null, "self", $"{view.SelfName} is Koji himself");
        }

        var places = new List<(string Source, IReadOnlyList<(uint Guid, string Name)> People)>();
        if (view.InView(name) is { } seen && seen != view.Self)
        {
            places.Add(("in-view", [(seen, name)]));
        }
        else
        {
            // ACE's names are spelled one way; the view's lookup is exact, so a name in another case is tried as the people heard spell it.
            var spelled = view.Heard.Values.Concat(view.Ledger.Payers.Select(p => p.Name)).Concat(view.Bank.Entries.Select(e => e.GiverName))
                .FirstOrDefault(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase) && !string.Equals(n, name, StringComparison.Ordinal));
            if (spelled is not null && view.InView(spelled) is { } seenSpelled && seenSpelled != view.Self)
            {
                places.Add(("in-view", [(seenSpelled, spelled)]));
            }
        }

        if (!inViewOnly)
        {
            places.Add(("heard", [.. view.Heard.Where(h => Same(h.Value, name)).Select(h => (h.Key, h.Value))]));
            places.Add(("ledger", [.. view.Ledger.Payers.Where(p => Same(p.Name, name)).Select(p => (p.Guid, p.Name))]));
            places.Add(("bank", [.. view.Bank.Entries.Where(e => Same(e.GiverName, name)).GroupBy(e => e.Giver).Select(g => (g.Key, g.OrderByDescending(e => e.GivenUtc).First().GiverName))]));
        }

        foreach (var (source, people) in places)
        {
            var ids = people.Where(p => p.Guid != view.Self).DistinctBy(p => p.Guid).ToList();
            if (ids.Count == 0)
            {
                continue;
            }

            if (guid is { } wanted)
            {
                var pick = ids.FirstOrDefault(p => p.Guid == wanted);
                if (pick.Guid != 0)
                {
                    return new Found(new BotPerson(pick.Guid, pick.Name, source), null, string.Empty);
                }

                continue; // this place knows the name under other ids: a later one may know the one asked for
            }

            if (ids.Count > 1)
            {
                return new Found(null, "ambiguous", $"{ids.Count.ToString(CultureInfo.InvariantCulture)} characters named {name} are known {Where(source)} ({string.Join(", ", ids.Select(p => $"0x{p.Guid:X8}"))}): name one by its guid");
            }

            return new Found(new BotPerson(ids[0].Guid, ids[0].Name, source), null, string.Empty);
        }

        return null;
    }

    private static BotOrderAnswer Unfound(string name, uint? guid, BotOrderView view, bool inViewOnly)
    {
        if (inViewOnly)
        {
            return BotOrderAnswer.Refused("not-in-view", $"{name}{(guid is { } g ? $" (0x{g:X8})" : string.Empty)} is not in Koji's view: a give needs the receiver beside him");
        }

        return guid is { } wanted
            ? BotOrderAnswer.Refused("unknown-character", $"no character named {name} with the id 0x{wanted:X8} is in his view, heard in this run, in his ledger or in his bank")
            : BotOrderAnswer.Refused("unknown-character", $"he knows no character named {name}: not in his view, not heard in this run, not in his ledger or his bank (have them stand beside him, or tell him a word, then order again)");
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static string Where(string source) => source switch
    {
        "in-view" => "in his view",
        "heard" => "among the people heard in this run",
        "ledger" => "in his ledger",
        _ => "in his bank",
    };

    private static KeyValuePair<string, object>[] Evidence(params (string Key, object Value)[] pairs) => [.. pairs.Select(p => new KeyValuePair<string, object>(p.Key, p.Value))];
}
