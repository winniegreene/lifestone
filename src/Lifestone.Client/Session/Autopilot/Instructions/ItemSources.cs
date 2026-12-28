using System.Globalization;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Autopilot.Instructions;

/// <summary>
/// M7 S5 (decision E3): where an ordered item can come from, read once per catalog on first use. A catalog vendor she can reach that sells it (<see cref="PlaceStands.VendorsSelling"/>: the given places' first, in the sources' order)
/// or a catalog quest's buy step (with the go step before it as the stand); and its name, from the carriers that name items, in this order: the vendors' wares (the profiles, the town stock, the scrivener catalog), the quests' things
/// (each step's item, expected item and fail item, each quest's done item), the components (<see cref="ComponentWeenies"/>) and the trade notes. A name is data, not a promise the item is obtainable. Everything else is refused by name:
/// <list type="bullet">
/// <item>a weenie no carrier names: <c>unknown-item</c>;</item>
/// <item><c>from=ground</c>, and a hunt-until step's item: <c>not-built</c> with <c>TODO(m7-instr-get-ground)</c> (a hunt until the item is slice S6's lease);</item>
/// <item>a vendor's ware whose every seller stands in no travel place or behind a lever door: the first lister's <c>no-route:&lt;vendor&gt;</c> or <c>lever-door:&lt;door&gt;</c>;</item>
/// <item>a pick-up step's item (the floor, a chest, a corpse): <c>not-built</c> with <c>TODO(m7-instr-get-world-object)</c>;</item>
/// <item>a quest's reward (a done item, an item a step's check expects): <c>no-source:&lt;wcid&gt;</c>, naming <c>quest &lt;key&gt;</c> (the whole quest is the order <c>quest</c>);</item>
/// <item>anything else: <c>no-source:&lt;wcid&gt;</c> with <c>TODO(m7-item-source)</c>.</item>
/// </list>
/// A step copied out of a quest would lose its arming talk and its server timers, so only a buy step is a source (decision E3).
/// </summary>
public static class ItemSources
{
    /// <summary>The sources a <c>get</c> names: <c>vendor</c>, <c>quest</c>, <c>ground</c> (the row's <c>from</c>).</summary>
    public static IReadOnlyList<string> Froms { get; } = ["vendor", "quest", "ground"];

    private static readonly GroundLibrary.Index<Index> Built = new(Build);

    /// <summary>Every weenie a carrier names, in the carriers' order, with its sellers and the quests that yield it (the MCP's <c>items</c> catalog).</summary>
    public static IReadOnlyList<ItemListing> Items => Built.Value.Items;

    /// <summary>The source of weenie <paramref name="wcid"/> by the catalogs alone (a vendor in the travel file's start place first), or null with the refusal by name in <paramref name="refusal"/>.</summary>
    /// <param name="wcid">The item's weenie class.</param>
    /// <param name="from">The source asked for (<c>vendor</c>, <c>quest</c>, <c>ground</c>), or null for any.</param>
    /// <param name="refusal">
    /// The refusal (<c>unknown-item</c>, <c>no-source:&lt;wcid&gt;</c>, <c>no-route:&lt;vendor&gt;</c>, <c>lever-door:&lt;door&gt;</c> when every seller stands behind a lever door, <c>not-built</c>), or null when a source is found.
    /// </param>
    public static ItemSource? Of(uint wcid, string? from, out InstructionBind? refusal) => OfPreferring(wcid, from, null, out refusal);

    /// <summary><see cref="Of"/> with the sellers in the places of <paramref name="first"/> first (at a take, <see cref="Kinds.Go.SellerOrder"/>: her ground's home, then where she stands).</summary>
    /// <param name="wcid">The item's weenie class.</param>
    /// <param name="from">The source asked for, or null for any.</param>
    /// <param name="first">The places whose sellers come first, or null for the catalog-only order (<see cref="PlaceStands.VendorsSelling"/>).</param>
    /// <param name="refusal">The refusal, as <see cref="Of"/>'s.</param>
    public static ItemSource? OfPreferring(uint wcid, string? from, IReadOnlyList<string?>? first, out InstructionBind? refusal)
    {
        var c = CultureInfo.InvariantCulture;
        refusal = null;
        var index = Built.Value;
        if (!index.Names.TryGetValue(wcid, out var name))
        {
            refusal = new InstructionBind(null, "unknown-item", string.Create(c, $"weenie {wcid} is named by no catalog (the vendors' wares, the quest files' steps, the components, the trade notes): catalog kind=items lists them"));
            return null;
        }

        var item = string.Create(c, $"{name} ({wcid})");
        if (from is not (null or "vendor" or "quest"))
        {
            refusal = new InstructionBind(null, "not-built", from == "ground"
                ? $"TODO(m7-instr-get-ground): {item} from a ground is a hunt until the item, slice S6's lease (hunt ... until item); nothing was done"
                : $"'{from}' is no source of a get (vendor, quest or ground)");
            return null;
        }

        if (from is null or "vendor")
        {
            if (PlaceStands.VendorsSelling(wcid, first).FirstOrDefault() is { } stand)
            {
                return new ItemSource("vendor", stand, null, null, $"{PlaceStands.WareSource(stand.Key, wcid)} lists {item}; the stand: {stand.Source}");
            }

            if (from == "vendor")
            {
                refusal = PlaceStands.ListedBy(wcid).FirstOrDefault() is { } unrouted
                    ? Unreached(item, unrouted)
                    : new InstructionBind(null, string.Create(c, $"no-source:{wcid}"), $"no catalog vendor sells {item} (TODO(m7-vendor-facts): the vendor facts are the profiles' vendors and town stock and the scrivener catalog)");
                return null;
            }
        }

        if (index.Buys.TryGetValue(wcid, out var buys))
        {
            if (buys.FirstOrDefault(b => b.Stand.Stand is not null) is { } buy)
            {
                return new ItemSource("quest-buy", buy.Stand.Stand, buy.Quest, buy.Step.Index, string.Create(c, $"quests/{buy.Quest.Key}.json $.steps[{buy.Step.Index}] (buy) {item} from {buy.Step.Target}: {buy.Step.Source}; the stand: {buy.Stand.Source}"));
            }

            refusal = new InstructionBind(null, "no-route:" + buys[0].Stand.Key, $"{item} is bought by the quest {buys[0].Quest.Key}'s step {buys[0].Step.Index + 1}, whose vendor no route reaches ({buys[0].Stand.Source})");
            return null;
        }

        if (from is null && PlaceStands.ListedBy(wcid).FirstOrDefault() is { } seller)
        {
            refusal = Unreached(item, seller);
            return null;
        }

        refusal = index.Yields.TryGetValue(wcid, out var yields) ? Why(wcid, item, yields) : new InstructionBind(null, string.Create(c, $"no-source:{wcid}"), $"no catalog source yields {item} (TODO(m7-item-source))");
        return null;
    }

    /// <summary>The item's name from the catalogs, or null when no carrier names it.</summary>
    /// <param name="wcid">The item's weenie class.</param>
    public static string? NameOf(uint wcid) => Built.Value.Names.GetValueOrDefault(wcid);

    // The refusal for a ware no seller she can reach lists, named by the first lister's own (no-route, or lever-door).
    private static InstructionBind Unreached(string item, VendorListing first)
    {
        var why = PlaceStands.VendorRefusal(first.Key) ?? throw new InvalidOperationException($"{first.Key} lists {item} and has no refusal, yet is no seller of it");
        return new InstructionBind(null, why.Refusal, $"{item} is sold only by vendors she cannot reach; the first: {why.Detail}");
    }

    // The refusal for an item the catalogs know only from a quest: a pick-up first, then a hunt, then a reward.
    private static InstructionBind Why(uint wcid, string item, List<Yield> yields)
    {
        var c = CultureInfo.InvariantCulture;
        if (yields.FirstOrDefault(y => y.Step?.Kind == QuestStepKind.PickUp) is { } pick)
        {
            return new InstructionBind(null, "not-built", string.Create(c, $"TODO(m7-instr-get-world-object): {item} lies in the world (the quest {pick.Quest.Key}'s step {pick.Step!.Index + 1} picks it up); a get from the floor or a chest is not built; nothing was done"));
        }

        if (yields.FirstOrDefault(y => y.Step?.Kind == QuestStepKind.HuntUntil) is { } hunt)
        {
            return new InstructionBind(null, "not-built", string.Create(c, $"TODO(m7-instr-get-ground): {item} drops on the ground {hunt.Step!.Ground} (the quest {hunt.Quest.Key}'s step {hunt.Step.Index + 1} hunts for it); a hunt until the item is slice S6's lease; nothing was done"));
        }

        var reward = yields[0];
        return new InstructionBind(null, string.Create(c, $"no-source:{wcid}"), string.Create(c, $"{item} is a reward of quest {reward.Quest.Key} ({reward.How}): the quest order (do quest) runs the whole quest"));
    }

    private static Index Build(GroundLibrary.Snapshot snapshot)
    {
        var index = new Index();
        foreach (var vendor in PlaceStands.Vendors)
        {
            foreach (var ware in vendor.Sells)
            {
                index.Name(ware.Wcid, ware.Name);
            }
        }

        var routes = snapshot.Routes;
        foreach (var quest in QuestCatalog.AllCited)
        {
            QuestStep? lastGo = null;
            foreach (var step in quest.Steps)
            {
                foreach (var thing in new[] { step.Item, step.Expect.Item, step.FailItem })
                {
                    if (thing?.Wcid is { } w)
                    {
                        index.Name(w, thing.Name);
                    }
                }

                if (step.Kind == QuestStepKind.Buy && step.Item?.Wcid is { } bought && step.Target?.Wcid is { } vendorWcid)
                {
                    var place = lastGo?.Place;
                    var placeKey = place is null ? null : routes.PlaceAt((ushort)(place.Cell >> 16))?.Key;
                    var stand = new TargetListing(
                        (placeKey ?? quest.Key) + "." + PlaceStands.Slug(step.Target.Name, PlaceStands.KeyMax - (placeKey ?? quest.Key).Length - 1),
                        step.Target.Name,
                        vendorWcid,
                        place?.Cell ?? 0,
                        place?.Point,
                        placeKey,
                        lastGo is null ? string.Create(CultureInfo.InvariantCulture, $"quests/{quest.Key}.json: no go step before its buy step $.steps[{step.Index}]") : string.Create(CultureInfo.InvariantCulture, $"quests/{quest.Key}.json $.steps[{lastGo.Index}] (go): the place 0x{place!.Cell:X8} before its buy step $.steps[{step.Index}]"));
                    index.Add(index.Buys, bought, new Buy(quest, step, stand));
                }
                else if (step.Kind is QuestStepKind.PickUp or QuestStepKind.HuntUntil && step.Item?.Wcid is { } taken)
                {
                    index.Add(index.Yields, taken, new Yield(quest, step, QuestStepKinds.Word(step.Kind)));
                }

                if (step.Expect.Item?.Wcid is { } expected && step.Kind != QuestStepKind.Buy)
                {
                    index.Add(index.Yields, expected, new Yield(quest, step, string.Create(CultureInfo.InvariantCulture, $"step {step.Index + 1}'s check expects it")));
                }

                if (step.Kind == QuestStepKind.Go && step.Place is not null)
                {
                    lastGo = step;
                }
            }

            if (quest.Done.Item?.Wcid is { } done)
            {
                index.Name(done, quest.Done.Item.Name);
                index.Add(index.Yields, done, new Yield(quest, null, "its done item"));
            }
        }

        foreach (var component in ComponentWeenies.All)
        {
            index.Name(component.Wcid, component.Name);
        }

        foreach (var note in PurseNotes.All)
        {
            index.Name(note.Wcid, note.Name);
        }

        index.Items = [.. index.Order.Select(w => new ItemListing(
            w,
            index.Names[w],
            [.. PlaceStands.ListedBy(w).Select(v => v.Key)],
            [.. (index.Buys.GetValueOrDefault(w) ?? []).Select(b => b.Quest.Key).Concat((index.Yields.GetValueOrDefault(w) ?? []).Select(y => y.Quest.Key)).Distinct(StringComparer.Ordinal)]))];
        return index;
    }

    private sealed record Buy(Quest Quest, QuestStep Step, TargetListing Stand);

    private sealed record Yield(Quest Quest, QuestStep? Step, string How);

    private sealed class Index
    {
        public Dictionary<uint, string> Names { get; } = [];

        public List<uint> Order { get; } = [];

        public Dictionary<uint, List<Buy>> Buys { get; } = [];

        public Dictionary<uint, List<Yield>> Yields { get; } = [];

        public IReadOnlyList<ItemListing> Items { get; set; } = [];

        public void Name(uint wcid, string name)
        {
            if (Names.TryAdd(wcid, name.Trim()))
            {
                Order.Add(wcid);
            }
        }

        public void Add<T>(Dictionary<uint, List<T>> map, uint wcid, T value)
        {
            if (!map.TryGetValue(wcid, out var list))
            {
                map[wcid] = list = [];
            }

            list.Add(value);
        }
    }
}

/// <summary>M7 S5 B15: one item the catalogs name, for the MCP's <c>items</c> catalog.</summary>
/// <param name="Wcid">Its weenie class.</param>
/// <param name="Name">Its name (the first carrier's).</param>
/// <param name="SoldBy">The catalog vendors that list it (<see cref="PlaceStands.Vendors"/>' keys, routed or not).</param>
/// <param name="Quests">The catalog quests that buy it in a step or yield it (a pick-up, a hunt, a check's item, a done item).</param>
public sealed record ItemListing(uint Wcid, string Name, IReadOnlyList<string> SoldBy, IReadOnlyList<string> Quests);
