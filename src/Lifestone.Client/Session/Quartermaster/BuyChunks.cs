using System.Globalization;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Quartermaster;

/// <summary>One chunk of a chunked buy (<see cref="BuyChunks.Next"/>): the count to buy now, the face of the note it changes first (0: the coin pays), and a token with the reason.</summary>
/// <param name="Count">The count to buy now; 0 when none can be bought.</param>
/// <param name="Face">The largest note face the chunk may change (0: the coin held pays it).</param>
/// <param name="Token"><c>coin</c>, <c>note</c>, or the refusal: <c>pack-full</c>, <c>purse-short</c>.</param>
/// <param name="Why">The reason in words, with every number.</param>
public readonly record struct BuyChunk(int Count, long Face, string Token, string Why);

/// <summary>
/// The chunks of a buy the free slots can carry (pure). ACE pays a buy from coin alone (<c>FinalizeBuyTransaction</c>, <c>SpendCurrency</c>, <c>Player_Commerce.cs</c> 59-65 @95ef426d), so a short coin is a trade note
/// sold at the counter first. That sale pays out new coin stacks of at most <see cref="ResupplyRun.CoinStackMax"/>, and ACE refuses it when they do not fit her packs (<c>ItemsToReceive</c> over
/// <c>Container.GetFreeInventorySlots</c>, <c>Player_Commerce.cs</c> 176-191). The ware then takes ceil(count / its MaxStackSize) new stacks, which must fit too (<c>Vendor.BuyItems_ValidateTransaction</c>, <c>Vendor.cs</c>
/// 470-503). So a large buy goes in chunks: the coin held pays one, or one note whose payout, its split from its stack and the ware's stacks fit the free slots pays the next.
/// </summary>
public static class BuyChunks
{
    /// <summary>The coin stacks ACE makes of a payout of <paramref name="pyreals"/>.</summary>
    /// <param name="pyreals">The payout.</param>
    public static int PayoutStacks(long pyreals) => (int)((Math.Max(0, pyreals) + ResupplyRun.CoinStackMax - 1) / ResupplyRun.CoinStackMax);

    /// <summary>The stacks <paramref name="count"/> of a ware take when bought (ACE makes each bought stack a new object of at most its MaxStackSize).</summary>
    /// <param name="count">The count.</param>
    /// <param name="maxStack">The ware's MaxStackSize (1 for an item that does not stack).</param>
    public static int WareStacks(int count, uint maxStack) => count <= 0 ? 0 : (int)((count + (long)Math.Max(1u, maxStack) - 1) / Math.Max(1u, maxStack));

    /// <summary>The next chunk (see the class).</summary>
    /// <param name="remaining">The count still to buy.</param>
    /// <param name="costOf">The wire price of a count (by stack, <c>VendorStock.PriceToBuy</c>).</param>
    /// <param name="coin">The coin held.</param>
    /// <param name="faces">The faces of the trade notes held that this counter may change (empty: none).</param>
    /// <param name="freeSlots">Her packs' free slots as ACE counts them.</param>
    /// <param name="maxStack">The ware's MaxStackSize, as the shop's row carries it.</param>
    public static BuyChunk Next(int remaining, Func<uint, long> costOf, long coin, IReadOnlyList<long> faces, int freeSlots, uint maxStack)
    {
        ArgumentNullException.ThrowIfNull(costOf);
        ArgumentNullException.ThrowIfNull(faces);
        var c = CultureInfo.InvariantCulture;
        if (remaining <= 0)
        {
            return new(0, 0, "done", "nothing is left to buy");
        }

        var one = costOf(1);
        if (one <= coin)
        {
            if (freeSlots < 1)
            {
                return new(0, 0, "pack-full", string.Create(c, $"the coin {coin} pays for some, but her packs have no free slot for the ware"));
            }

            var n = Largest(Math.Min(remaining, (long)freeSlots * Math.Max(1u, maxStack)), m => costOf(m) <= coin);
            return new(n, 0, "coin", string.Create(c, $"the coin {coin} pays {n} of the {remaining} left ({costOf((uint)n)}), in {WareStacks(n, maxStack)} stack(s) of {freeSlots} free slot(s)"));
        }

        if (faces.Count == 0)
        {
            return new(0, 0, "purse-short", string.Create(c, $"the coin {coin} pays none at {one} and no trade note is held that this counter takes"));
        }

        long best = -1;
        foreach (var face in faces)
        {
            if (face > best && PayoutStacks(face) + 2 <= freeSlots)
            {
                best = face; // its payout, its split from a stack and one stack of the ware fit
            }
        }

        if (best < 0)
        {
            var smallest = faces.Min();
            return new(0, 0, "pack-full", string.Create(c, $"the coin {coin} pays none at {one}, and the smallest note held, {smallest}, pays out {PayoutStacks(smallest)} coin stack(s) of {ResupplyRun.CoinStackMax}: with its split and one stack of the ware it needs {PayoutStacks(smallest) + 2} free slots, and {freeSlots} are free (ACE refuses the sale, Player_Commerce.cs 176-191)"));
        }

        var wareSlots = freeSlots - PayoutStacks(best) - 1;
        var count = Largest(Math.Min(remaining, (long)wareSlots * Math.Max(1u, maxStack)), m => costOf(m) <= coin + best);
        if (count == 0)
        {
            return new(0, best, "purse-short", string.Create(c, $"the coin {coin} and the largest note that fits, {best}, pay none at {one}"));
        }

        return new(count, best, "note", string.Create(c, $"the coin {coin} and one note of at most {best} ({PayoutStacks(best)} coin stack(s) and its split) pay {count} of the {remaining} left ({costOf((uint)count)}), in {WareStacks(count, maxStack)} stack(s); {freeSlots} free slot(s)"));
    }

    /// <summary>The largest count up to <paramref name="cap"/> that <paramref name="pays"/> (the price is by stack, so it is searched).</summary>
    private static int Largest(long cap, Func<uint, bool> pays)
    {
        int lo = 0, hi = (int)Math.Clamp(cap, 0, int.MaxValue);
        while (lo < hi)
        {
            var mid = (int)(((long)lo + hi + 1) / 2);
            if (pays((uint)mid))
            {
                lo = mid;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return lo;
    }
}
