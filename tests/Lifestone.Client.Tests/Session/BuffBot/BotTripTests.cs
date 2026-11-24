using System.Collections.Immutable;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.ServerTools;

namespace Lifestone.Client.Tests.Session.BuffBot;

/// <summary>
/// M6 item 17 (closes TODO(m6-real-bot-trip)): what the real bot buys at Archmage Cindrue (<see cref="BotBrainScenario.TapersToBuy"/>): tapers up to <see cref="BuffBotWire.RestockTo"/> held, no more than her stock holds, and no more than its
/// purse pays at her price (the client's <see cref="VendorStock.PriceToBuy(VendorStockEntry, uint)"/>, ACE's rule: <c>max(1, ceil(SellPrice x Value - 0.1))</c> a created stack). The taper's Value here is the test's own.
/// </summary>
public sealed class BotTripTests
{
    private const uint Taper = 0x80009001;

    private static (VendorStock Stock, VendorStockEntry Entry) Shop(int stack = VendorEntry.Unlimited, float sellPrice = 1.0f, uint value = 6)
    {
        var desc = new WeenieDesc { Header = WeenieHeaderFlags.None, ItemType = 0x2000, ObjectDescriptionFlags = 0, Name = BuffBotWire.TaperName, WeenieClassId = BuffBotWire.TaperWcid, Value = value, MaxStackSize = 1000, IconId = 0x06000001 };
        var stock = new VendorStock(new VendorApproachMsg(BuffBotWire.CindrueGuid, 0x200000, 0, 1_000_000, true, 0.9f, sellPrice, 0, 0, string.Empty, [new VendorEntry(stack, Taper, desc)]), 1, 0);
        return (stock, stock.Entries.Single());
    }

    [Fact]
    public void It_buys_up_to_its_restock_line_as_far_as_its_purse_pays()
    {
        var (stock, taper) = Shop();
        Assert.Equal((950, 5700u), BotBrainScenario.TapersToBuy(stock, taper, held: 50, purse: 100_000)); // 1,000 held after; 950 x 6 at x1.0
        Assert.Equal((100, 600u), BotBrainScenario.TapersToBuy(stock, taper, held: 50, purse: 600)); // the purse pays for 100
        Assert.Equal((0, 0u), BotBrainScenario.TapersToBuy(stock, taper, held: 50, purse: 0));
        Assert.Equal((0, 0u), BotBrainScenario.TapersToBuy(stock, taper, held: BuffBotWire.RestockTo, purse: 100_000)); // already at its line
    }

    [Fact]
    public void It_buys_no_more_than_her_stock_holds_and_her_price_rounds_by_the_stack()
    {
        var (limited, row) = Shop(stack: 30);
        Assert.Equal((30, 180u), BotBrainScenario.TapersToBuy(limited, row, held: 0, purse: 100_000));

        var (dear, taper) = Shop(sellPrice: 1.35f, value: 5);
        var (count, price) = BotBrainScenario.TapersToBuy(dear, taper, held: 0, purse: 1000);
        Assert.True(price <= 1000, $"{count} for {price}");
        Assert.True(dear.PriceToBuy(taper, (uint)count + 1) > 1000, "one more would not be paid");
        Assert.Equal(dear.PriceToBuy(taper, (uint)count), price);
    }
}
