using System.Globalization;
using Lifestone.Client.Session.Fighter;

namespace Lifestone.Client.Session.Autopilot.Instructions;

/// <summary>
/// The way out's start buy as an errand (the owner's ruling of 2026-11-24, docs/autopilot-rules.md, "The way out has no mana reserve"): one compiled buy of the Mana Potion the potion rule keeps for Lifestone Recall
/// (<c>buy 379 N</c>, N the count to hold, at most what her purse pays), asked by the autopilot at home before her first hunt (<c>AutopilotScenario.WayOutPotion.cs</c>). Built here, beside the other errand rows, so that only the runner and the instructions build an order.
/// </summary>
public static class WayOutPotionErrand
{
    /// <summary>The order's id (and its errand's group).</summary>
    public const string OrderId = "way-out-potion";

    /// <summary>The errand's one line: hold <paramref name="count"/> Mana Potions (a buy line's count is absolute).</summary>
    /// <param name="count">The Mana Potions to hold.</param>
    public static string Line(int count) => string.Create(CultureInfo.InvariantCulture, $"buy {FighterKit.ManaPotionWcid} {count}");

    /// <summary>The order: one errand item, the compiled key as its argument (the order contract's <c>Arg == Errand.Key</c>).</summary>
    /// <param name="count">The Mana Potions to hold.</param>
    public static ScenarioOrder Order(int count)
    {
        var key = ErrandCompiler.KeyOf(OrderId, 1);
        var args = new[] { FighterKit.ManaPotionWcid.ToString(CultureInfo.InvariantCulture), count.ToString(CultureInfo.InvariantCulture) };
        return new ScenarioOrder(OrderId, ScenarioOrderKind.Errand, key) { Automatic = true, Errand = new ErrandAsk(key, [new ErrandItem(OrderId + ".1", "buy", args, Line(count))]) };
    }

    /// <summary>
    /// The count to hold after the buy: the kept count, cut to what <paramref name="coin"/> pays at <paramref name="price"/> a potion beyond the <paramref name="held"/>. An unread purse or an unlisted price (below 1)
    /// cuts nothing: the buy's own counter then refuses by name.
    /// </summary>
    /// <param name="kept">The count her settings file keeps.</param>
    /// <param name="held">The Mana Potions held.</param>
    /// <param name="coin">The coin held, or -1 unread.</param>
    /// <param name="price">The catalog price of one potion.</param>
    public static int PaidCount(int kept, int held, long coin, int price)
    {
        if (coin < 0 || price < 1 || held >= kept)
        {
            return kept;
        }

        return held + (int)Math.Min(kept - held, coin / price);
    }

    /// <summary>The catalog price of one Mana Potion at the first seller she can reach, or 0 when no catalog vendor lists it.</summary>
    public static int CatalogPrice()
    {
        var seller = PlaceStands.VendorsSelling(FighterKit.ManaPotionWcid).FirstOrDefault();
        var ware = seller is null ? null : PlaceStands.FindVendor(seller.Key)?.Sells.FirstOrDefault(w => w.Wcid == FighterKit.ManaPotionWcid);
        return ware?.Price ?? 0;
    }
}
