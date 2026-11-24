using Lifestone.Client.Session.BuffBot;
using Lifestone.ServerTools;

namespace Lifestone.Client.Tests.Session.BuffBot;

/// <summary>
/// M7 (docs/bot-orders.md section 3): the rules of Koji's orders over a pack and a ledger made here. A credit goes to the character the first place that knows the name decides (his view, the people heard this run, his ledger, his
/// bank), two ids of a name need the order's guid, and he is never credited himself. A drop never takes a worn item, a side pack or a banked piece; a give goes to someone in his view, and a banked piece only to its giver.
/// The check after an act reads the pack: the item gone, or its stack shrunk by the count.
/// </summary>
public sealed class BotOrderClerkTests
{
    private const uint Koji = 0x5000010C;
    private const uint Qwinnie = 0x50000A12;
    private const uint OldQwinnie = 0x50000901;
    private const uint Other = 0x50000B00;
    private const uint Tapers = 0x80001001;
    private const uint Shoes = 0x80002002;
    private const uint Wand = 0x80003003;
    private const uint Pack = 0x80004004;
    private const uint Junk = 0x80005005;
    private const uint Sack = 0x80006006;
    private static readonly DateTime Given = new(2026, 11, 22, 6, 51, 0, DateTimeKind.Utc);

    private static BotOrder Order(string kind, uint item = 0, int? count = null, string? character = null, uint? guid = null, bool dry = false, bool force = false) =>
        new("mcp-1-2", kind, BotOrders.OwnerToken, "a test", new DateTimeOffset(2026, 11, 22, 13, 0, 0, TimeSpan.Zero), 120, Koji, dry, item, count, character, guid, force);

    private static (BotOrderView View, BuffBotLedger Ledger, BotBank Bank) View(Dictionary<uint, string>? heard = null, Dictionary<string, uint>? inView = null, Action<BuffBotLedger, BotBank>? setUp = null)
    {
        var ledger = new BuffBotLedger { Tapers = 300 };
        var bank = new BotBank();
        bank.Deposit(Qwinnie, "Qwinnie", Shoes, 1234, "Reed Shark Hide Shoes", Given);
        setUp?.Invoke(ledger, bank);
        IReadOnlyList<BotCarried> items =
        [
            new(Tapers, BuffBotWire.TaperWcid, BuffBotWire.TaperName, 300, BotCarriedWhere.Side, Pack, false, 300, 1800),
            new(Shoes, 1234, "Reed Shark Hide Shoes", 1, BotCarriedWhere.Main, 0, false, 200, 5000),
            new(Wand, 12748, "Training Wand", 1, BotCarriedWhere.Worn, 0, false, 50, 10),
            new(Pack, 136, "Pack", 1, BotCarriedWhere.Main, 0, true, 100, 50),
            new(Junk, 999, "Rusty Pan", 1, BotCarriedWhere.Main, 0, false, 30, 5),
            new(Sack, 166, "Sack", 1, BotCarriedWhere.Main, 0, true, 50, 20),
        ];
        var seen = inView ?? [];
        return (new BotOrderView(Koji, "Koji the Enchanter", items, bank, ledger, heard ?? [], n => seen.TryGetValue(n, out var g) ? g : null), ledger, bank);
    }

    [Fact]
    public void A_credit_goes_to_the_character_in_his_view_first_and_he_is_told_his_count()
    {
        var (view, ledger, _) = View(inView: new() { ["Qwinnie"] = Qwinnie }, setUp: (l, _) => l.AddCredit(OldQwinnie, "Qwinnie"));
        var answer = BotOrderClerk.Credit(Order(BotOrderKinds.Credit, count: 5, character: "Qwinnie"), view);
        Assert.Null(answer.Refusal);
        Assert.Equal(5, ledger.CreditsOf(Qwinnie));
        Assert.Equal(1, ledger.CreditsOf(OldQwinnie)); // the old character of the name keeps its own
        Assert.Equal(BuffBotWire.Credits(5), answer.Tell);
        Assert.Equal(Qwinnie, answer.TellTo!.Value.Guid);
        var evidence = answer.Evidence.ToDictionary(e => e.Key, e => e.Value);
        Assert.Equal(("in-view", 0, 5, 5), ((string)evidence["found_in"], (int)evidence["credits_before"], (int)evidence["credits_after"], (int)evidence["added"]));
    }

    [Fact]
    public void Offline_a_credit_finds_the_name_heard_this_run_then_in_his_ledger_then_in_his_bank_and_tells_no_one_offline()
    {
        var (heard, heardLedger, _) = View(heard: new() { [Other] = "Holtburg Hunter" });
        Assert.Null(BotOrderClerk.Credit(Order(BotOrderKinds.Credit, count: 2, character: "holtburg hunter"), heard).Refusal); // case-blind
        Assert.Equal(2, heardLedger.CreditsOf(Other));

        var (ledgerView, ledger, _) = View(setUp: (l, _) => l.AddCredit(Other, "Holtburg Hunter"));
        var fromLedger = BotOrderClerk.Credit(Order(BotOrderKinds.Credit, count: 3, character: "Holtburg Hunter"), ledgerView);
        Assert.Null(fromLedger.Refusal);
        Assert.Equal(4, ledger.CreditsOf(Other));
        Assert.Null(fromLedger.Tell); // not online: no tell to someone who is not there

        var (bankView, bankLedger, _) = View();
        var fromBank = BotOrderClerk.Credit(Order(BotOrderKinds.Credit, count: 1, character: "Qwinnie"), bankView);
        Assert.Null(fromBank.Refusal);
        Assert.Equal(1, bankLedger.CreditsOf(Qwinnie));
        Assert.Equal("bank", fromBank.Evidence.Single(e => e.Key == "found_in").Value);
    }

    [Fact]
    public void Two_ids_of_one_name_are_refused_ambiguous_unless_the_guid_picks_one_and_a_name_no_one_knows_is_refused()
    {
        var (view, ledger, _) = View(setUp: (l, _) =>
        {
            l.AddCredit(Qwinnie, "Qwinnie");
            l.AddCredit(OldQwinnie, "Qwinnie");
        });
        var two = BotOrderClerk.Credit(Order(BotOrderKinds.Credit, count: 1, character: "Qwinnie"), view);
        Assert.Equal("ambiguous", two.Refusal);
        Assert.Contains("0x50000901", two.Detail, StringComparison.Ordinal);
        Assert.Equal((1, 1), (ledger.CreditsOf(Qwinnie), ledger.CreditsOf(OldQwinnie)));

        Assert.Null(BotOrderClerk.Credit(Order(BotOrderKinds.Credit, count: 1, character: "Qwinnie", guid: OldQwinnie), view).Refusal);
        Assert.Equal((1, 2), (ledger.CreditsOf(Qwinnie), ledger.CreditsOf(OldQwinnie)));

        Assert.Equal("unknown-character", BotOrderClerk.Credit(Order(BotOrderKinds.Credit, count: 1, character: "Qwinnie", guid: Other), view).Refusal);
        Assert.Equal("unknown-character", BotOrderClerk.Credit(Order(BotOrderKinds.Credit, count: 1, character: "Nobody"), view).Refusal);
        Assert.Equal("self", BotOrderClerk.Credit(Order(BotOrderKinds.Credit, count: 1, character: "koji the enchanter"), view).Refusal);
    }

    [Fact]
    public void A_dry_run_credit_reads_everything_and_adds_nothing()
    {
        var (view, ledger, _) = View(inView: new() { ["Qwinnie"] = Qwinnie });
        var answer = BotOrderClerk.Credit(Order(BotOrderKinds.Credit, count: 7, character: "Qwinnie", dry: true), view);
        Assert.Null(answer.Refusal);
        Assert.StartsWith("checked:", answer.Detail, StringComparison.Ordinal);
        Assert.Equal(0, ledger.CreditsOf(Qwinnie));
        Assert.Null(answer.Tell);
    }

    [Fact]
    public void Without_force_a_drop_refuses_what_he_wears_and_a_banked_piece_and_never_takes_a_pack_with_things_in_it()
    {
        var (view, _, _) = View();
        Assert.Equal("not-carried", BotOrderClerk.Plan(Order(BotOrderKinds.Drop, item: 0x80009999), view).Refusal);
        var worn = BotOrderClerk.Plan(Order(BotOrderKinds.Drop, item: Wand), view);
        Assert.Equal("worn", worn.Refusal);
        Assert.Contains("force", worn.Detail, StringComparison.Ordinal);
        Assert.Equal("a-pack", BotOrderClerk.Plan(Order(BotOrderKinds.Drop, item: Pack, force: true), view).Refusal); // the tapers are in it: force does not take them too
        var banked = BotOrderClerk.Plan(Order(BotOrderKinds.Drop, item: Shoes), view);
        Assert.Equal("banked", banked.Refusal);
        Assert.Contains("held for Qwinnie", banked.Detail, StringComparison.Ordinal);
        Assert.Equal("bad-count", BotOrderClerk.Plan(Order(BotOrderKinds.Drop, item: Tapers, count: 301), view).Refusal);
    }

    [Fact]
    public void With_force_a_drop_takes_any_one_item_a_worn_one_or_a_banked_piece_whole_and_an_empty_pack_needs_no_force()
    {
        var (view, _, _) = View();
        var wand = BotOrderClerk.Plan(Order(BotOrderKinds.Drop, item: Wand, force: true), view);
        Assert.Null(wand.Refusal);
        Assert.Equal((Wand, 1, (BotBankEntry?)null), (wand.Step!.Item, wand.Step.Count, wand.Step.Banked));
        Assert.Contains("ACE takes it off first", wand.Detail, StringComparison.Ordinal);

        var shoes = BotOrderClerk.Plan(Order(BotOrderKinds.Drop, item: Shoes, force: true), view);
        Assert.Null(shoes.Refusal);
        Assert.Equal(1, shoes.Step!.Banked!.Number); // the brain strikes it from the notebook once it has left his pack
        Assert.True((bool)shoes.Evidence.Single(e => e.Key == "forced").Value);

        Assert.Null(BotOrderClerk.Plan(Order(BotOrderKinds.Drop, item: Sack), view).Refusal);
        Assert.Equal("worn", BotOrderClerk.Plan(Order(BotOrderKinds.Give, item: Wand, character: "Qwinnie", force: true), view with { InView = n => n == "Qwinnie" ? Qwinnie : null }).Refusal); // force is a drop's alone
    }

    [Fact]
    public void A_drop_takes_a_whole_item_or_splits_a_stack()
    {
        var (view, _, _) = View();
        var whole = BotOrderClerk.Plan(Order(BotOrderKinds.Drop, item: Junk), view).Step!;
        Assert.Equal((BotOrderKinds.Drop, 1, false, (BotPerson?)null), (whole.Kind, whole.Count, whole.Split, whole.Target));

        var part = BotOrderClerk.Plan(Order(BotOrderKinds.Drop, item: Tapers, count: 50), view).Step!;
        Assert.Equal((50, 300, true), (part.Count, part.StackBefore, part.Split));
        Assert.Equal("material", BotOrderClerk.Plan(Order(BotOrderKinds.Drop, item: Tapers, count: 50), view).Evidence.Single(e => e.Key == "kind").Value);
    }

    [Fact]
    public void A_give_needs_the_receiver_in_his_view_and_a_banked_piece_goes_whole_to_its_giver_only()
    {
        var (away, _, _) = View(heard: new() { [Qwinnie] = "Qwinnie" });
        Assert.Equal("not-in-view", BotOrderClerk.Plan(Order(BotOrderKinds.Give, item: Junk, character: "Qwinnie"), away).Refusal); // heard is not enough: ACE gives to someone it can reach

        var (view, _, _) = View(inView: new() { ["Qwinnie"] = Qwinnie, ["Holtburg Hunter"] = Other });
        Assert.Equal("banked-for-another", BotOrderClerk.Plan(Order(BotOrderKinds.Give, item: Shoes, character: "Holtburg Hunter"), view).Refusal);
        var back = BotOrderClerk.Plan(Order(BotOrderKinds.Give, item: Shoes, character: "Qwinnie"), view);
        Assert.Null(back.Refusal);
        Assert.Equal((Qwinnie, 1), (back.Step!.Target!.Value.Guid, back.Step.Banked!.Number));

        var tapers = BotOrderClerk.Plan(Order(BotOrderKinds.Give, item: Tapers, count: 100, character: "Holtburg Hunter"), view).Step!;
        Assert.Equal((Other, 100, true, (BotBankEntry?)null), (tapers.Target!.Value.Guid, tapers.Count, tapers.Split, tapers.Banked));
        Assert.Equal("worn", BotOrderClerk.Plan(Order(BotOrderKinds.Give, item: Wand, character: "Qwinnie"), view).Refusal);
        Assert.Equal("self", BotOrderClerk.Plan(Order(BotOrderKinds.Give, item: Junk, character: "Koji the Enchanter"), view).Refusal);
    }

    [Fact]
    public void The_check_after_reads_the_pack_the_item_gone_or_the_stack_shrunk_by_the_count()
    {
        var (view, _, _) = View();
        var whole = BotOrderClerk.Plan(Order(BotOrderKinds.Drop, item: Junk), view).Step!;
        Assert.True(BotOrderClerk.Check(whole, [.. view.Items.Where(i => i.Guid != Junk)], "ACE: Succeeded").Done);
        var (stillDone, stillDetail, _) = BotOrderClerk.Check(whole, view.Items, "ACE: Succeeded");
        Assert.False(stillDone);
        Assert.Contains("still in his pack", stillDetail, StringComparison.Ordinal);

        var part = BotOrderClerk.Plan(Order(BotOrderKinds.Drop, item: Tapers, count: 50), view).Step!;
        IReadOnlyList<BotCarried> shrunk = [.. view.Items.Select(i => i.Guid == Tapers ? i with { Stack = 250 } : i)];
        Assert.Equal((true, 250), (BotOrderClerk.Check(part, shrunk, "ok").Done, BotOrderClerk.Check(part, shrunk, "ok").StackAfter));
        Assert.False(BotOrderClerk.Check(part, view.Items, "ok").Done); // 300 is not 250
    }
}
