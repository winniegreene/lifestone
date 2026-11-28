using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The last Sack becomes a Pack once every focus is held (docs/autopilot-rules.md, "The last Sack becomes a Pack"): the plan's checks before, the order of its steps by the container slots free, the check after, the
/// set-aside for one buff cycle and its sentences. Pure: the facts are given, the clock is the test's. The case is the live run's side column of 2026-11-24: the Sack 0x80000C01 (weenie 166) from her creation and two Packs
/// (weenie 136) bought at Shopkeeper Renald the Elder for 88 each. Not proved here: the walk, the buy and the sale, which need the server.
/// </summary>
public sealed class PackSwapTests
{
    private const uint Sack = 0x80000C01, PackA = 0x80000CB1, PackB = 0x80000CB0, NewPack = 0x80001234;
    private const string Renald = "Shopkeeper Renald the Elder", Fispur = "Fispur Ansel the Grocer";

    private static List<SidePack> Live(int inSack = 13) => [new(Sack, "Sack", 24, inSack, 166), new(PackA, "Pack", 24, 8, 136), new(PackB, "Pack", 24, 0, 136)];

    private static PackSwapFacts Facts(bool allFoci = true, int room = 0, int mainFree = 40, string? seller = Renald, int? price = 88, long purse = 5_000, string? buyer = Fispur, List<SidePack>? packs = null) =>
        new(allFoci, packs ?? Live(), room, mainFree, seller, price, purse, buyer);

    public static TheoryData<string, PackSwapFacts, PackSwapKind, PackSwapOrder> Plans() => new()
    {
        { "every focus held, the column full: the Sack is emptied and sold first", Facts(), PackSwapKind.Due, PackSwapOrder.EmptyFirst },
        { "every focus held, a container slot free: the Pack is bought first", Facts(room: 1), PackSwapKind.Due, PackSwapOrder.BuyFirst },
        { "no container buyer: the Sack is dropped, and its items need no slot for the coin", Facts(mainFree: 13, buyer: null), PackSwapKind.Due, PackSwapOrder.EmptyFirst },
        { "not every focus held: not due", Facts(allFoci: false), PackSwapKind.NotDue, PackSwapOrder.BuyFirst },
        { "no Sack: not due", Facts(packs: [new(PackA, "Pack", 24, 8, 136), new(PackB, "Pack", 24, 0, 136), new(NewPack, "Pack", 24, 0, 136)]), PackSwapKind.NotDue, PackSwapOrder.BuyFirst },
        { "no home vendor sells the Pack: set aside", Facts(seller: null, price: null), PackSwapKind.Aside, PackSwapOrder.BuyFirst },
        { "the purse does not pay it: set aside", Facts(purse: 87), PackSwapKind.Aside, PackSwapOrder.BuyFirst },
        { "the main pack cannot take the Sack's items and the sale's coin: set aside", Facts(mainFree: 13), PackSwapKind.Aside, PackSwapOrder.EmptyFirst },
    };

    [Theory]
    [MemberData(nameof(Plans))]
    public void The_plan_reads_the_foci_the_sack_the_seller_the_purse_and_the_room(string why, PackSwapFacts facts, PackSwapKind kind, PackSwapOrder order)
    {
        var plan = PackSwap.Plan(facts);

        Assert.True(plan.Kind == kind, why + ": " + plan.Why);
        if (kind != PackSwapKind.NotDue)
        {
            Assert.Equal(order, plan.Order);
            Assert.Equal(Sack, plan.Sack?.Guid);
        }

        Assert.Equal(kind == PackSwapKind.Aside, plan.Plain.Length > 0); // a set-aside names its reason to the player
    }

    [Fact]
    public void The_lowest_Sack_of_the_column_is_the_one_replaced()
    {
        List<SidePack> two = [new(0x80000001, "Sack", 24, 0, 166), new(PackA, "Pack", 24, 0, 136), new(0x80000002, "Sack", 24, 3, 166)];

        Assert.Equal(0x80000002u, PackSwap.SackOf(two)?.Guid);
        Assert.Null(PackSwap.SackOf([new(PackA, "Pack", 24, 0, 136)]));
    }

    [Fact]
    public void The_check_after_wants_the_Sack_gone_and_one_more_Pack()
    {
        var before = Live();
        List<SidePack> swapped = [new(PackA, "Pack", 24, 8, 136), new(PackB, "Pack", 24, 0, 136), new(NewPack, "Pack", 24, 13, 136)];
        List<SidePack> sackSold = [new(PackA, "Pack", 24, 8, 136), new(PackB, "Pack", 24, 0, 136)];
        List<SidePack> packBought = [.. before, new(NewPack, "Pack", 24, 0, 136)];

        Assert.Null(PackSwap.CheckAfter(before, swapped, Sack));
        Assert.Equal("the Sack is gone, and the Packs went 2 -> 2 (one more wanted)", PackSwap.CheckAfter(before, sackSold, Sack));
        Assert.Equal("the Sack is still in her side column, and the Packs went 2 -> 3 (one more wanted)", PackSwap.CheckAfter(before, packBought, Sack));
    }

    [Fact]
    public void A_swap_set_aside_stands_one_buff_cycle_then_is_handed_back_once_with_its_news()
    {
        var desk = PackSwapDesk.For(new Lifestone.Client.Session.Contracts.GameState());

        desk.SetAside("the purse does not pay it", "she cannot pay the 88 pyreals for a Pack", 100);

        Assert.StartsWith("the purse does not pay it; set aside for one buff cycle", desk.Standing(100), StringComparison.Ordinal);
        Assert.NotNull(desk.Standing(100 + SetAsides.CycleSeconds - 1));
        Assert.Null(desk.TakeBack(100 + SetAsides.CycleSeconds - 1));
        Assert.Null(desk.Standing(100 + SetAsides.CycleSeconds));
        Assert.Equal("the purse does not pay it", desk.TakeBack(100 + SetAsides.CycleSeconds));
        Assert.Null(desk.TakeBack(100 + SetAsides.CycleSeconds + 1)); // once

        var news = desk.TakeNews();
        Assert.Equal([PackNewsKind.Aside, PackNewsKind.Back], news.Select(n => n.Kind));
        Assert.Equal((int)Math.Ceiling(SetAsides.CycleSeconds / 60), news[0].Minutes);
        Assert.Empty(desk.TakeNews());
    }

    [Fact]
    public void The_swap_and_the_order_say_why_first_with_no_jargon()
    {
        string[] sentences =
        [
            AutopilotPlain.SackSwapped(Renald),
            AutopilotPlain.SackSwapAside("she cannot pay the 88 pyreals for a Pack", 45),
            AutopilotPlain.TryingAgain(AutopilotPlain.SackSwapWords),
            AutopilotPlain.PacksReordered(),
        ];

        foreach (var text in sentences)
        {
            Assert.True(AutopilotPlain.Jargon(text) is null, $"jargon in: {text}");
        }

        Assert.Equal("Holds all four foci, so she needs far fewer components: swapped her Sack for a Pack from Shopkeeper Renald the Elder.", sentences[0]);
        Assert.Equal("Could not swap her Sack for a Pack: she cannot pay the 88 pyreals for a Pack. Trying again in 45 minutes.", sentences[1]);
    }
}
