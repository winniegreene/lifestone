using Lifestone.Client.Session.Quartermaster;

namespace Lifestone.Client.Tests.Session.Quartermaster;

/// <summary>
/// The chunks of a buy her packs can carry (<see cref="BuyChunks"/>): ACE pays a buy from coin alone, a trade note changed for it pays out coin stacks of 25,000 that must fit her free slots, and the ware's own stacks must
/// fit too. The prices are Archmage Sammam al-Ashiz's Platinum Scarab, 15,500 a piece (ceil(1.55 x 10,000 - 0.1)), with the ware's MaxStackSize 100 as his row carries it.
/// </summary>
public sealed class BuyChunksTests
{
    private const long Price = 15_500;

    private static long Cost(uint n) => n * Price;

    [Fact]
    public void A_note_s_payout_is_its_coin_stacks_and_a_ware_takes_one_stack_a_hundred()
    {
        Assert.Equal((10, 6, 1, 1), (BuyChunks.PayoutStacks(250_000), BuyChunks.PayoutStacks(150_000), BuyChunks.PayoutStacks(10_000), BuyChunks.PayoutStacks(25_000)));
        Assert.Equal((1, 1, 3, 250), (BuyChunks.WareStacks(1, 100), BuyChunks.WareStacks(100, 100), BuyChunks.WareStacks(250, 100), BuyChunks.WareStacks(250, 1)));
        Assert.Equal(155, BuyChunks.PayoutStacks(250 * Price)); // the whole keep of 250 at once: 155 coin stacks, past any pack
    }

    [Fact]
    public void With_the_coin_short_the_largest_note_whose_payout_and_one_stack_fit_pays_the_next_chunk()
    {
        // 12 free: a 250,000 note's 10 stacks, its split and one stack of the ware fit, so it pays 16 (248,000 of 250,000 and the 2,000 held).
        var big = BuyChunks.Next(250, Cost, 2_000, [250_000, 150_000, 10_000], 12, 100);
        Assert.Equal((16, 250_000L, "note"), (big.Count, big.Face, big.Token));

        // 11 free: only the 150,000 note (6 stacks) fits: 9 at 15,500 from 152,000.
        var mid = BuyChunks.Next(250, Cost, 2_000, [250_000, 150_000, 10_000], 11, 100);
        Assert.Equal((9, 150_000L, "note"), (mid.Count, mid.Face, mid.Token));
    }

    [Fact]
    public void With_the_coin_held_the_chunk_is_what_it_pays_and_the_free_slots_carry()
    {
        var paid = BuyChunks.Next(250, Cost, 100_000, [250_000], 1, 100);
        Assert.Equal((6, 0L, "coin"), (paid.Count, paid.Face, paid.Token)); // 93,000 of 100,000, one stack

        var slots = BuyChunks.Next(250, Cost, 10_000_000, [], 2, 100);
        Assert.Equal(200, slots.Count); // two free slots carry two stacks of 100, whatever the coin
    }

    [Fact]
    public void A_pack_that_cannot_carry_the_smallest_note_s_payout_or_any_ware_is_pack_full_by_name()
    {
        var notes = BuyChunks.Next(250, Cost, 2_000, [250_000], 11, 100);
        Assert.Equal((0, "pack-full"), (notes.Count, notes.Token));
        Assert.Contains("the smallest note held, 250000, pays out 10 coin stack(s) of 25000: with its split and one stack of the ware it needs 12 free slots, and 11 are free", notes.Why, StringComparison.Ordinal);

        var none = BuyChunks.Next(250, Cost, 1_000_000, [], 0, 100);
        Assert.Equal((0, "pack-full"), (none.Count, none.Token));
    }

    [Fact]
    public void A_coin_short_of_one_with_no_note_is_purse_short_and_nothing_left_is_done()
    {
        Assert.Equal((0, "purse-short"), Tok(BuyChunks.Next(4, Cost, 15_499, [], 50, 100)));
        Assert.Equal((0, "done"), Tok(BuyChunks.Next(0, Cost, 1_000_000, [250_000], 50, 100)));
    }

    private static (int, string) Tok(BuyChunk c) => (c.Count, c.Token);
}
