using Lifestone.Client.Session.BuffBot;
using Lifestone.ServerTools;

namespace Lifestone.Client.Tests.Session.BuffBot;

/// <summary>
/// M6 item 17 R4: the bank's clerk (<see cref="BotBankClerk"/>). A deposit is numbered and told, or handed back with why; <c>held</c> lists only the teller's pieces; a give-back is told, given, and taken out of the notebook only
/// after the check sees it leave the pack (a give that did not happen keeps it banked, told by name); every line it tells is read back by her side's readers.
/// </summary>
public sealed class BotBankClerkTests
{
    private const uint Qwinnie = 0x50000001;
    private const uint Winnie = 0x50000002;
    private static readonly DateTime At = new(2026, 11, 21, 22, 0, 0, DateTimeKind.Utc);

    private static string[] Tells(IEnumerable<BotBankAct> acts) => [.. acts.Where(a => a.Kind == BotBankActKind.Tell).Select(a => a.Text!)];

    private static BotBankAct[] Gives(IEnumerable<BotBankAct> acts) => [.. acts.Where(a => a.Kind == BotBankActKind.Give)];

    [Fact]
    public void A_deposit_is_numbered_told_and_saved()
    {
        var bank = new BotBank();
        var acts = BotBankClerk.Deposit(bank, Qwinnie, "Qwinnie", 0x80000010, 2367, "Gold Necklace", false, 102, 102, At);
        var line = Assert.Single(Tells(acts));
        Assert.True(BuffBotBankWire.TryReadBanked(line, out var number, out var name, out var held));
        Assert.Equal((1, "Gold Necklace", 1), (number, name, held));
        Assert.Contains("101 of 102 slots free", line, StringComparison.Ordinal);
        Assert.Contains(acts, a => a.Kind == BotBankActKind.Save);
        Assert.Empty(Gives(acts));
    }

    [Fact]
    public void A_deposit_with_no_free_slot_or_a_pack_is_handed_straight_back_with_why()
    {
        var bank = new BotBank();
        var full = BotBankClerk.Deposit(bank, Qwinnie, "Qwinnie", 0x80000010, 2367, "Gold Necklace", false, 0, 102, At);
        Assert.True(BuffBotBankWire.TryReadRefused(Assert.Single(Tells(full)), out var name));
        Assert.Equal("Gold Necklace", name);
        Assert.Equal(0x80000010u, Assert.Single(Gives(full)).Item);
        Assert.Equal(0, bank.Count);

        var pack = BotBankClerk.Deposit(bank, Qwinnie, "Qwinnie", 0x80000020, 136, "Pack", true, 50, 102, At);
        Assert.Contains(BuffBotBankWire.ContainerWhy, Assert.Single(Tells(pack)), StringComparison.OrdinalIgnoreCase);
        Assert.Single(Gives(pack));
        Assert.Equal(0, bank.Count);
    }

    [Fact]
    public void Held_lists_the_tellers_own_pieces_only()
    {
        var bank = new BotBank();
        BotBankClerk.Deposit(bank, Qwinnie, "Qwinnie", 0x80000010, 2367, "Gold Necklace", false, 102, 102, At);
        BotBankClerk.Deposit(bank, Winnie, "Winnie", 0x80000020, 2366, "Orb", false, 101, 102, At);
        var lines = Tells(BotBankClerk.Answer(bank, new BuffBotBankCommand(BuffBotBankAsk.Held), Qwinnie, 100, 102));
        Assert.Equal([BuffBotBankWire.Held(1, "Gold Necklace"), BuffBotBankWire.HeldEnd(1, 100, 102)], lines);
        Assert.Equal([BuffBotBankWire.HeldNone], Tells(BotBankClerk.Answer(bank, new BuffBotBankCommand(BuffBotBankAsk.Held), 0x50000099, 100, 102)));
    }

    [Fact]
    public void A_give_back_is_told_given_and_out_of_the_notebook_only_after_it_left_the_pack()
    {
        var bank = new BotBank();
        BotBankClerk.Deposit(bank, Qwinnie, "Qwinnie", 0x80000010, 2367, "Gold Necklace", false, 102, 102, At);
        var acts = BotBankClerk.Answer(bank, new BuffBotBankCommand(BuffBotBankAsk.GiveBack, 1), Qwinnie, 101, 102);
        Assert.Equal([BuffBotBankWire.Giving(1, "Gold Necklace")], Tells(acts));
        Assert.Equal((Qwinnie, 0x80000010u), (Assert.Single(Gives(acts)).Player, Gives(acts)[0].Item));
        Assert.Equal(1, bank.Count); // not yet: the check comes after the give

        var kept = BotBankClerk.Given(bank, Qwinnie, 0x80000010, left: false, BuffBotBankWire.NoRoomWhy);
        Assert.True(BuffBotBankWire.TryReadKept(Assert.Single(Tells(kept)), out var keptNumber, out _));
        Assert.Equal(1, keptNumber);
        Assert.Equal(1, bank.Count);

        var gave = BotBankClerk.Given(bank, Qwinnie, 0x80000010, left: true, null);
        Assert.True(BuffBotBankWire.TryReadGaveBack(Assert.Single(Tells(gave)), out var n, out var name, out var left));
        Assert.Equal((1, "Gold Necklace", 0), (n, name, left));
        Assert.Equal(0, bank.Count);
        Assert.Contains(gave, a => a.Kind == BotBankActKind.Save);
    }

    [Fact]
    public void D144_a_give_back_of_another_givers_number_is_no_such_and_gives_nothing()
    {
        var bank = new BotBank();
        BotBankClerk.Deposit(bank, Winnie, "Winnie", 0x80000020, 2366, "Orb", false, 102, 102, At);
        var acts = BotBankClerk.Answer(bank, new BuffBotBankCommand(BuffBotBankAsk.GiveBack, 1), Qwinnie, 101, 102);
        Assert.Equal([BuffBotBankWire.NoSuch(1)], Tells(acts));
        Assert.Empty(Gives(acts));
    }

    [Fact]
    public void Giveback_all_gives_each_of_the_tellers_pieces_in_number_order()
    {
        var bank = new BotBank();
        BotBankClerk.Deposit(bank, Qwinnie, "Qwinnie", 0x80000011, 2366, "Orb", false, 102, 102, At);
        BotBankClerk.Deposit(bank, Qwinnie, "Qwinnie", 0x80000010, 2367, "Gold Necklace", false, 101, 102, At);
        BotBankClerk.Deposit(bank, Winnie, "Winnie", 0x80000020, 2366, "Wand", false, 100, 102, At);
        var acts = BotBankClerk.Answer(bank, new BuffBotBankCommand(BuffBotBankAsk.GiveBackAll), Qwinnie, 99, 102);
        Assert.Equal([0x80000011u, 0x80000010u], Gives(acts).Select(g => g.Item));
        Assert.All(Gives(acts), g => Assert.Equal(Qwinnie, g.Player));
        Assert.Equal([BuffBotBankWire.HeldNone], Tells(BotBankClerk.Answer(bank, new BuffBotBankCommand(BuffBotBankAsk.GiveBackAll), 0x50000099, 99, 102)));
    }

    [Fact]
    public void The_hand_back_of_a_refused_deposit_is_only_logged()
    {
        var acts = BotBankClerk.Given(new BotBank(), Qwinnie, 0x80000010, left: true, null);
        Assert.Empty(Tells(acts));
        Assert.All(acts, a => Assert.Equal(BotBankActKind.Log, a.Kind));
    }
}
