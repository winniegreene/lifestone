using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quartermaster;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>The town stop's sale (<c>--autopilot-town-sale</c>; docs/session.md section 149, "The town stop's sale").</summary>
public enum TownSaleMode
{
    /// <summary>No sale at a town stop: only a logistics trip sells.</summary>
    Off,

    /// <summary>At each stop where she would sell, one <see cref="TownSale.ShadowPrefix"/> line; nothing is sold.</summary>
    Report,

    /// <summary>She sells at the stop, by the trip's own sale.</summary>
    On,
}

/// <summary>One buyer of a town stop's sale: the vendor, what it takes and the walk to it from where she stands.</summary>
/// <param name="Vendor">The home vendor.</param>
/// <param name="Items">The items it takes.</param>
/// <param name="Burden">Their burden.</param>
/// <param name="Metres">The straight distance from where she stands to its counter, in metres.</param>
public readonly record struct TownSaleBuyer(GroundVendor Vendor, int Items, long Burden, double Metres);

/// <summary>What a town stop would sell, read from the live state (<see cref="TownSale.Read"/>).</summary>
/// <param name="Stop">The stop, in the log's words.</param>
/// <param name="Town">The ground's home town.</param>
/// <param name="Buyers">The vendors of the town that buy something she would sell, in the sale's order of choice; empty when nothing sells.</param>
/// <param name="Burden">Her burden now (the <c>EncumbranceVal</c> quality).</param>
/// <param name="Capacity">Her capacity at her buffed Strength (<see cref="LootContext.CapacityOf"/>).</param>
/// <param name="NoSale">Why the stop sells nothing, or null when it sells.</param>
public sealed record TownSalePlan(string Stop, string Town, IReadOnlyList<TownSaleBuyer> Buyers, long Burden, long Capacity, string? NoSale)
{
    /// <summary>True when a vendor of the town buys something she would sell.</summary>
    public bool Sells => NoSale is null && Buyers.Count > 0;

    /// <summary>The items the stop sells.</summary>
    public int Items => Buyers.Sum(b => b.Items);

    /// <summary>The burden the stop sells.</summary>
    public long SoldBurden => Buyers.Sum(b => b.Burden);

    /// <summary>Her load now, in whole percent of the capacity (0 when the capacity is not read).</summary>
    public int LoadPercent => Percent(Burden);

    /// <summary>Her load once the stop has sold, in percent of the capacity.</summary>
    public int LoadAfterPercent => Percent(Burden - SoldBurden);

    /// <summary>The countable report line (<see cref="TownSale.ShadowPrefix"/>): the stop, each vendor and its distance, the items and their burden, the load before and after.</summary>
    public string ShadowLine => string.Create(
        CultureInfo.InvariantCulture,
        $"{TownSale.ShadowPrefix} stop={Stop} town={Town} items={Items} burden={SoldBurden} load={LoadPercent}%->{LoadAfterPercent}% ({Burden} of {Capacity} -> {Burden - SoldBurden}) vendors={string.Join(", ", Buyers.Select(b => string.Create(CultureInfo.InvariantCulture, $"{b.Vendor.Name} ({b.Items} items, burden {b.Burden}, {b.Metres:0} m)")))}: report only, nothing is sold ({TownSale.Rule})");

    /// <summary>The log line of the stop's decision: what it sells and where, or why it sells nothing.</summary>
    public string Line => Sells
        ? string.Create(CultureInfo.InvariantCulture, $"town sale: {Stop}: sells {Items} item(s), burden {SoldBurden}, load {LoadPercent}% -> {LoadAfterPercent}% at {string.Join(", ", Buyers.Select(b => string.Create(CultureInfo.InvariantCulture, $"{b.Vendor.Name} ({b.Metres:0} m)")))} in {Town}, before she heads out; no trip or recall is added ({TownSale.Rule}, {TownSale.InTownRule})")
        : $"town sale: {Stop}: nothing to sell: {NoSale} ({TownSale.Rule})";

    private int Percent(long burden) => Capacity <= 0 ? 0 : (int)Math.Round(burden * 100.0 / Capacity, MidpointRounding.AwayFromZero); // rounded as the audit's load line rounds
}

/// <summary>
/// The sale at every town visit (docs/autopilot-rules.md, "She sells at every town visit"): she sells at every stop that already stands her in her home town, with no trip, recall or hop added for it. This type owns the stop's
/// question, what would sell there and to whom (<see cref="Read"/>); the sale itself is the trip's own (<see cref="ResupplyOptions.Stop"/>).
/// </summary>
public static class TownSale
{
    /// <summary>The prefix of the countable report line.</summary>
    public const string ShadowPrefix = "town-sale-shadow:";

    /// <summary>The rule's name in the log.</summary>
    public const string Rule = "m6-town-sale";

    /// <summary>
    /// The rule for the walk: a vendor of the ground's home town (<see cref="HuntingGround.Vendors"/>, the vendors the trip's own visit walks to) is part of the stop at any distance, and its distance is logged; a vendor of another town
    /// never is (<c>TODO(m6-town-sale-other-town)</c>: no profile names what another town's vendors buy).
    /// </summary>
    public const string InTownRule = "m6-town-sale-in-town";

    /// <summary>The option's value as a mode, or null with the error added.</summary>
    /// <param name="value">The value given.</param>
    public static TownSaleMode? ModeOf(string? value) => value switch
    {
        "off" => TownSaleMode.Off,
        "report" => TownSaleMode.Report,
        "on" or "" or null => TownSaleMode.On,
        _ => null,
    };

    /// <summary>
    /// What the stop would sell: every item the rule book's verdict sells that a vendor of the home town buys (<see cref="SaleVerdict.WillSell"/>, the trip trigger's own question), assigned to the buyers as the trip's sale assigns them
    /// (<see cref="ResupplyPlanner.LootBuyers"/>), each buyer with its distance. Nothing sells where she does not stand in the home town (<see cref="ResupplyPlanner.InHomeTown"/>, the trip's own test).
    /// </summary>
    /// <param name="state">The session's read model.</param>
    /// <param name="ground">The ground (its home town's vendors and their masks).</param>
    /// <param name="stop">The stop, in the log's words.</param>
    public static TownSalePlan Read(GameState state, HuntingGround ground, string stop)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(ground);
        var load = LootContext.Of(state);
        if (state.Self.Position is not { } here)
        {
            return new(stop, ground.Home.Town, [], load.Burden, load.Capacity, "where she stands is not read");
        }

        if (!ResupplyPlanner.InHomeTown(ground, here.CellId))
        {
            return new(stop, ground.Home.Town, [], load.Burden, load.Capacity, string.Create(CultureInfo.InvariantCulture, $"she stands in 0x{here.CellId:X8}, not in {ground.Home.Town}: no vendor of another town is asked ({InTownRule})"));
        }

        var book = SaleDesk.For(state).BookOn(ground);
        var sold = new List<(uint ItemType, long Burden)>();
        foreach (var (guid, item, inSidePack) in SaleVerdict.Read(state))
        {
            if (SaleVerdict.WillSell(guid, item, inSidePack, book))
            {
                sold.Add((item.ItemType, item.Weenie.Burden ?? 0));
            }
        }

        if (sold.Count == 0)
        {
            return new(stop, ground.Home.Town, [], load.Burden, load.Capacity, $"the verdict sells nothing a vendor of {ground.Home.Town} buys");
        }

        var at = ResupplyPlanner.WorldMetres(here.CellId, here.Origin);
        var buyers = new List<TownSaleBuyer>();
        var left = new List<(uint ItemType, long Burden)>(sold);
        foreach (var (vendor, _) in ResupplyPlanner.LootBuyers(ground, [.. sold.Select(s => s.ItemType)]))
        {
            var taken = left.Where(s => vendor.Buys(s.ItemType)).ToList();
            left.RemoveAll(s => vendor.Buys(s.ItemType)); // the first buyer chosen that buys a type takes it, as LootBuyers counts
            buyers.Add(new(vendor, taken.Count, taken.Sum(s => s.Burden), System.Numerics.Vector2.Distance(at, ResupplyPlanner.WorldMetres(vendor.Cell, vendor.Point))));
        }

        return new(stop, ground.Home.Town, buyers, load.Burden, load.Capacity, null);
    }
}
