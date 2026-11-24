using System.Globalization;
using System.Text.Json;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Quests;

namespace Lifestone.Client.Session.Autopilot.Instructions.Kinds;

/// <summary>
/// M7 S5 (section C4 of the S5 plan, the buy row): buys an item at a catalog vendor until she holds the count (<c>buy &lt;wcid&gt; &lt;have&gt; [vendor]</c>), as one compiled errand from home.
/// <list type="bullet">
/// <item>The catalog check: the vendor named, or any that sells it (<see cref="PlaceStands.VendorsSelling"/>): <c>no-vendor:&lt;wcid&gt;</c> when no catalog vendor lists it, or the named one does not
/// (<c>TODO(m7-vendor-facts)</c>: the vendor facts are the profiles' and the scrivener catalog's alone, decision E8); a ware no seller she can reach lists is refused by its first lister's own refusal (<c>no-route:&lt;vendor&gt;</c>, <c>lever-door:&lt;door&gt;</c>); <c>have</c> from 1.</item>
/// <item>Before, at the take: <c>purse-unread</c> (<see cref="PurseView.Coin"/> unread), <c>pack-unread</c> and <c>pack-full</c> (<see cref="PackView.AllPacksLessFociFree"/>, the buy tracker's rule), then the go's town trip rule to
/// the vendor's place (<see cref="Go.Reach"/>). Stock and price are the counter's (the quest station's checked buy), never this row's.</item>
/// <item>Already and the proof: she holds the count (<see cref="OrderTurn.Held"/>). <c>have</c> is absolute; the compiled count is what is still to buy at the take.</item>
/// <item>The plan: the go to the vendor's stand (the one named, else the first seller in her ground's home, then where she stands: <see cref="Go.SellerOrder"/>), then the buy of <c>have - held</c>, carrying the order's reserve (<see cref="OrderTurn.Reserve"/>, decision E9). A buy that dips into it is paid and warned
/// <c>purse-reserve</c> at its step (the owner's ruling 5: a risk, not a refusal); a purse that cannot pay is the counter's <c>purse-short</c>.</item>
/// </list>
/// </summary>
public sealed class Buy : IErrandKind
{
    /// <summary>The one instance.</summary>
    public static Buy Instance { get; } = new();

    /// <summary>The buy row's binder: <c>{"do":"buy","wcid":W,"have":n,"vendor":"&lt;key&gt;"}</c> to <c>buy W n [&lt;key&gt;]</c>, then the line's check.</summary>
    /// <param name="item">The item, its declared arguments checked.</param>
    public static InstructionBind Bind(JsonElement item)
    {
        var vendor = InstructionKinds.Text(item, "vendor");
        string[] args = [Word(item, "wcid"), Word(item, "have"), .. vendor is null ? Array.Empty<string>() : [vendor]];
        return LineRefusal(args) ?? InstructionKinds.Line("buy " + string.Join(' ', args));
    }

    /// <summary>The buy row's catalog check over a chat line's arguments (<c>&lt;wcid&gt; &lt;have&gt; [vendor]</c>), or null.</summary>
    /// <param name="args">The words after the command.</param>
    public static InstructionBind? LineRefusal(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (Counted("buy", args, 3, out var wcid, out _) is { } bad)
        {
            return bad;
        }

        var c = CultureInfo.InvariantCulture;
        var item = NameOf(wcid);
        if (args.Count == 3)
        {
            if (PlaceStands.FindVendor(args[2]) is not { } vendor)
            {
                return new InstructionBind(null, string.Create(c, $"no-vendor:{wcid}"), $"'{args[2]}' is no catalog vendor (catalog kind=vendors lists them)");
            }

            if (vendor.Sells.All(w => w.Wcid != wcid))
            {
                return new InstructionBind(null, string.Create(c, $"no-vendor:{wcid}"), $"the catalogs list no {item} among {vendor.Name}'s wares (TODO(m7-vendor-facts): the vendor facts are the profiles' vendors and town stock and the scrivener catalog)");
            }

            return PlaceStands.VendorRefusal(vendor.Key);
        }

        if (PlaceStands.VendorsSelling(wcid).Any())
        {
            return null;
        }

        if (PlaceStands.ListedBy(wcid).FirstOrDefault() is not { } unrouted)
        {
            return new InstructionBind(null, string.Create(c, $"no-vendor:{wcid}"), $"no catalog vendor sells {item} (TODO(m7-vendor-facts): the vendor facts are the profiles' vendors and town stock and the scrivener catalog)");
        }

        // every lister is unrouted or behind a lever door (no seller she can reach): the first one's own refusal, no-route or lever-door
        var why = PlaceStands.VendorRefusal(unrouted.Key) ?? throw new InvalidOperationException($"{unrouted.Key} lists {item} and has no refusal, yet is no seller of it");
        return new InstructionBind(null, why.Refusal, $"{item} is sold only by vendors she cannot reach; the first: {why.Detail}");
    }

    /// <summary>The vendor's stand a buy line names, or the first seller's by the catalogs alone (the travel file's start first: the place the go rule reads, <see cref="Go.PlaceOfLine"/>), or null.</summary>
    /// <param name="args">The words after the command.</param>
    internal static Stand? StandOf(IReadOnlyList<string> args) =>
        args.Count >= 2 && InstructionKinds.WcidArg(args[0]) is { } wcid ? args.Count >= 3 ? PlaceStands.Vendor(args[2]) : PlaceStands.VendorsSelling(wcid).FirstOrDefault() : null;

    /// <summary>The vendor's stand a buy line names, or at the take the first seller in her ground's home, then where she stands (<see cref="Go.SellerOrder"/>), then the rest; or null.</summary>
    /// <param name="turn">The take's read view.</param>
    /// <param name="args">The words after the command.</param>
    internal static Stand? StandOf(OrderTurn turn, IReadOnlyList<string> args) =>
        args.Count >= 2 && InstructionKinds.WcidArg(args[0]) is { } wcid ? args.Count >= 3 ? PlaceStands.Vendor(args[2]) : PlaceStands.VendorsSelling(wcid, Go.SellerOrder(turn)).FirstOrDefault() : null;

    /// <inheritdoc />
    public ErrandRefusal? Before(OrderTurn turn, ErrandItem item)
    {
        ArgumentNullException.ThrowIfNull(turn);
        ArgumentNullException.ThrowIfNull(item);
        if (Counted("buy", item.Args, 3, out _, out _) is { } bad)
        {
            return new ErrandRefusal(bad.Refusal!, bad.Detail);
        }

        if (Already(turn, item) is not null)
        {
            return null;
        }

        return StandOf(turn, item.Args) is { } stand ? Counter(turn, stand) : AsRefusal(LineRefusal(item.Args)) ?? new ErrandRefusal("no-vendor", $"the buy line '{item.Line}' names no routed vendor");
    }

    /// <inheritdoc />
    public ErrandEvidence? Already(OrderTurn turn, ErrandItem item) => Holds(turn, item.Args, "already");

    /// <inheritdoc />
    public IReadOnlyList<ErrandStepPlan> Plan(OrderTurn turn, ErrandItem item)
    {
        ArgumentNullException.ThrowIfNull(turn);
        ArgumentNullException.ThrowIfNull(item);
        return StandOf(turn, item.Args) is { } stand && Counted("buy", item.Args, 3, out var wcid, out var have) is null
            ? Steps(turn, stand, wcid, have, $"{PlaceStands.WareSource(stand.Key, wcid)} lists {NameOf(wcid)} among {stand.Name}'s wares")
            : [];
    }

    /// <inheritdoc />
    public ErrandEvidence? Proof(OrderTurn turn, ErrandItem item, bool stepsPassed) => Holds(turn, item.Args, "done");

    /// <summary>
    /// The counter's checks before, shared with the get row: the coin read, the packs' room (the buy tracker's read), then the town trip to the stand's place.
    /// </summary>
    /// <param name="turn">The take's read view.</param>
    /// <param name="stand">The vendor's stand.</param>
    internal static ErrandRefusal? Counter(OrderTurn turn, Stand stand)
    {
        if (turn.Coin < 0)
        {
            return new ErrandRefusal("purse-unread", "the coin is unread (PurseView.Coin): a buy is never planned on an unread purse");
        }

        var free = PackView.AllPacksLessFociFree(turn.State);
        if (free is null)
        {
            return new ErrandRefusal("pack-unread", "the packs' room is unread (PackView.AllPacksLessFociFree: the inventory, or a side pack's capacity, is not known)");
        }

        if (free <= 0)
        {
            return new ErrandRefusal("pack-full", string.Create(CultureInfo.InvariantCulture, $"no free slot in the packs ({free}, PackView.AllPacksLessFociFree): a bought item would not fit"));
        }

        return PlaceStands.Place(stand.PlaceKey) is { } place ? Go.Reach(turn, place, stand).Refusal : new ErrandRefusal("no-route:" + stand.PlaceKey, $"{stand.PlaceKey} is no travel place");
    }

    /// <summary>The steps of a buy at <paramref name="stand"/> up to <paramref name="have"/>: the go to the stand and the buy of the rest, the reserve kept; none when she holds the count.</summary>
    internal static IReadOnlyList<ErrandStepPlan> Steps(OrderTurn turn, Stand stand, uint wcid, int have, string listed)
    {
        var held = turn.Held(wcid);
        if (held >= have)
        {
            return [];
        }

        var c = CultureInfo.InvariantCulture;
        var item = new QuestThing(wcid, ItemSources.NameOf(wcid) ?? string.Create(c, $"weenie {wcid}"));
        var fact = string.Create(c, $"{listed}; count = have {have} - held {held} at the take; the counter keeps {turn.Reserve} pyreals (OrderTurn.Reserve, the trip's reserve: decision E9)");
        return
        [
            Go.ToStand(stand, $"to {stand.Name} for the buy"),
            new ErrandStepPlan(QuestStepKind.Buy, string.Create(c, $"buy {have - held} {item.Name} from {stand.Name} (to hold {have})"), null, new QuestThing(stand.Wcid, stand.Name), item, have - held, Go.Nothing, fact, KeepCoin: turn.Reserve),
        ];
    }

    /// <summary>The evidence that she holds a counted line's count (<paramref name="name"/>: <c>already</c> or <c>done</c>), or null.</summary>
    internal static ErrandEvidence? Holds(OrderTurn turn, IReadOnlyList<string> args, string name)
    {
        ArgumentNullException.ThrowIfNull(turn);
        ArgumentNullException.ThrowIfNull(args);
        if (Counted("held", args, 3, out var wcid, out var have) is not null)
        {
            return null;
        }

        var held = turn.Held(wcid);
        return held >= have ? new ErrandEvidence(name, string.Create(CultureInfo.InvariantCulture, $"she holds {held} of {NameOf(wcid)}, the order asks {have} (GearInventory.CountOf)")) : null;
    }

    /// <summary>
    /// The earlier item of the order's segment that brings the weenie a later item must hold (a buy or a get of it), or null. The held item is an <c>equip &lt;wcid&gt;</c>'s weenie, a give's item or a use's item; an equip by guid
    /// names one held copy and a use of the target alone holds nothing (null). The take leaves such an item's <c>not-held</c> to its step, which acts on the first held copy and stops <c>&lt;kind&gt;:not-held</c> when none came.
    /// </summary>
    /// <param name="item">The later item.</param>
    /// <param name="earlier">The items before it in its segment, in order.</param>
    public static string? BroughtBy(ErrandItem item, IEnumerable<ErrandItem> earlier)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(earlier);
        var word = item switch
        {
            { Do: "equip", Args: [var w] } when InstructionKinds.GuidArg(w) is null => w,
            { Do: "give" or "use", Args: [_, var w] } => w,
            _ => null,
        };
        if (word is null || InstructionKinds.WcidArg(word) is not { } wcid)
        {
            return null;
        }

        return earlier.FirstOrDefault(e => e.Do is "buy" or "get" && e.Args.Count >= 1 && InstructionKinds.WcidArg(e.Args[0]) == wcid)?.Id;
    }

    /// <summary>A counted line's weenie and count (<c>&lt;wcid&gt; &lt;have&gt; [...]</c>, at most <paramref name="most"/> words), or its <c>bad-args</c>.</summary>
    internal static InstructionBind? Counted(string kind, IReadOnlyList<string> args, int most, out uint wcid, out int have)
    {
        wcid = 0;
        have = 0;
        if (args.Count < 2 || args.Count > most)
        {
            return InstructionKinds.Bad($"{kind} takes <wcid> <have> and at most one more word");
        }

        if (InstructionKinds.WcidArg(args[0]) is not { } w)
        {
            return InstructionKinds.Bad($"{kind}'s wcid must be a weenie class id (a whole number from 1), not '{args[0]}'");
        }

        if (InstructionKinds.HaveArg(args[1]) is not { } n)
        {
            return InstructionKinds.Bad($"{kind}'s have must be how many she should hold, 1 or more, not '{args[1]}'");
        }

        (wcid, have) = (w, n);
        return null;
    }

    /// <summary>The item's name from the catalogs with its weenie: <c>Mana Potion (379)</c>.</summary>
    internal static string NameOf(uint wcid) => string.Create(CultureInfo.InvariantCulture, $"{ItemSources.NameOf(wcid) ?? "weenie"} ({wcid})");

    /// <summary>A whole-number argument as the line's word (its type already checked by the row).</summary>
    internal static string Word(JsonElement item, string name) => item.GetProperty(name).GetRawText();

    /// <summary>A catalog refusal as a take's refusal.</summary>
    internal static ErrandRefusal? AsRefusal(InstructionBind? bind) => bind?.Refusal is { } token ? new ErrandRefusal(token, bind.Detail) : null;
}
