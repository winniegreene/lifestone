using Lifestone.Client.Session.BuffBot;
using Lifestone.ServerTools;

namespace Lifestone.Client.Tests.Session.BuffBot;

/// <summary>
/// M6 item 17 (m6-plan.md section 3.3, D141-D144): the real buff bot's notebook. Numbers per giver that are never used again, only the giver's own pieces (D144), the notebook checked against the real main pack (the pack is
/// the truth), the intake of a give, the held answer read back by her side's readers, and the file.
/// </summary>
public sealed class BotBankTests
{
    private const uint Qwinnie = 0x50000001;
    private const uint Winnie = 0x50000002;
    private static readonly DateTime At = new(2026, 11, 21, 20, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Each_givers_pieces_are_numbered_from_one_in_the_order_given()
    {
        var bank = new BotBank();
        Assert.Equal(1, bank.Deposit(Qwinnie, "Qwinnie", 0x80000010, 2367, "Gold Necklace", At).Number);
        Assert.Equal(1, bank.Deposit(Winnie, "Winnie", 0x80000020, 2366, "Orb", At).Number);
        Assert.Equal(2, bank.Deposit(Qwinnie, "Qwinnie", 0x80000011, 2366, "Orb", At).Number);
        Assert.Equal([1, 2], bank.HeldBy(Qwinnie).Select(e => e.Number));
        Assert.Equal(3, bank.Count);
    }

    [Fact]
    public void A_number_is_never_used_again_after_its_piece_went_back()
    {
        var bank = new BotBank();
        bank.Deposit(Qwinnie, "Qwinnie", 0x80000010, 2367, "Gold Necklace", At);
        bank.Deposit(Qwinnie, "Qwinnie", 0x80000011, 2366, "Orb", At);
        Assert.True(bank.Remove(0x80000011, out var gone));
        Assert.Equal(2, gone!.Number);
        Assert.Equal(3, bank.Deposit(Qwinnie, "Qwinnie", 0x80000012, 2366, "Orb", At).Number);
        Assert.Null(bank.Find(Qwinnie, 2));
        Assert.False(bank.Remove(0x80000011, out _));
    }

    [Fact]
    public void The_same_give_seen_twice_keeps_its_one_entry()
    {
        var bank = new BotBank();
        var first = bank.Deposit(Qwinnie, "Qwinnie", 0x80000010, 2367, "Gold Necklace", At);
        Assert.Same(first, bank.Deposit(Qwinnie, "Qwinnie", 0x80000010, 2367, "Gold Necklace", At.AddSeconds(1)));
        Assert.Equal(1, bank.Count);
        Assert.Equal(2, bank.Deposit(Qwinnie, "Qwinnie", 0x80000011, 2366, "Orb", At).Number);
    }

    [Fact]
    public void D144_only_the_giver_finds_or_lists_its_pieces()
    {
        var bank = new BotBank();
        bank.Deposit(Qwinnie, "Qwinnie", 0x80000010, 2367, "Gold Necklace", At);
        Assert.NotNull(bank.Find(Qwinnie, 1));
        Assert.Null(bank.Find(Winnie, 1));
        Assert.Empty(bank.HeldBy(Winnie));
        Assert.Equal([BuffBotBankWire.HeldNone], bank.HeldAnswer(Winnie, 101, 102));
    }

    [Fact]
    public void The_held_answer_is_read_back_whole_by_her_side()
    {
        var bank = new BotBank();
        bank.Deposit(Qwinnie, "Qwinnie", 0x80000010, 2367, "Gold Necklace", At);
        bank.Deposit(Qwinnie, "Qwinnie", 0x80000011, 2366, "Orb", At);
        bank.Deposit(Winnie, "Winnie", 0x80000020, 2366, "Wand", At);
        var lines = bank.HeldAnswer(Qwinnie, 99, 102);
        Assert.Equal(3, lines.Count);
        var read = new List<(int, string)>();
        foreach (var line in lines.Take(2))
        {
            Assert.True(BuffBotBankWire.TryReadHeld(line, out var n, out var name));
            read.Add((n, name));
        }

        Assert.Equal([(1, "Gold Necklace"), (2, "Orb")], read);
        Assert.True(BuffBotBankWire.TryReadHeldEnd(lines[2], out var count));
        Assert.Equal(2, count);
    }

    [Fact]
    public void The_pack_is_the_truth_and_every_difference_is_named()
    {
        var bank = new BotBank();
        bank.Deposit(Qwinnie, "Qwinnie", 0x80000010, 2367, "Gold Necklace", At);
        bank.Deposit(Qwinnie, "Qwinnie", 0x80000011, 2366, "Orb", At);
        Assert.True(bank.Check([0x80000011, 0x80000010]).Clean);

        var check = bank.Check([0x80000011, 0x80000099]);
        Assert.False(check.Clean);
        Assert.Equal([0x80000099u], check.Unclaimed);
        Assert.Equal([0x80000010u], check.Missing.Select(e => e.Item));
    }

    [Theory]
    [InlineData(BuffBotWire.FeeWcid, false, 0, BotBankIntakeKind.Credit)] // a scarab is a credit, even with a full main pack: it goes to a side pack
    [InlineData(2367u, false, 5, BotBankIntakeKind.Bank)]
    [InlineData(2367u, false, 1, BotBankIntakeKind.Bank)]
    [InlineData(2367u, false, 0, BotBankIntakeKind.ReturnFull)]
    [InlineData(136u, true, 50, BotBankIntakeKind.ReturnContainer)]
    public void A_give_is_a_credit_a_deposit_or_handed_back(uint wcid, bool container, int freeBefore, BotBankIntakeKind kind) =>
        Assert.Equal(kind, BotBank.Intake(wcid, container, freeBefore));

    [Fact]
    public void The_file_round_trips_with_the_last_numbers()
    {
        var bank = new BotBank();
        bank.Deposit(Qwinnie, "Qwinnie", 0x80000010, 2367, "Gold Necklace", At);
        bank.Deposit(Qwinnie, "Qwinnie", 0x80000011, 2366, "Orb", At);
        bank.Remove(0x80000011, out _);
        var json = bank.ToJson(At);
        var back = BotBank.FromJson(json);
        Assert.Equal(bank.Entries, back.Entries);
        Assert.Equal(json, back.ToJson(At));
        Assert.Equal(3, back.Deposit(Qwinnie, "Qwinnie", 0x80000012, 2366, "Orb", At).Number); // the last number came back too
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{"version":2,"last_numbers":[],"pieces":[]}""")]
    [InlineData("""{"version":1,"pieces":[]}""")]
    [InlineData("""{"version":1,"last_numbers":[],"pieces":[{"item":"0x80000010","wcid":1,"name":"a","giver":"0x50000001","giver_name":"Q","number":1,"given_utc":"2026-11-21T20:00:00Z"}]}""")]
    [InlineData("""{"version":1,"last_numbers":[{"giver":"0x50000001","last":2}],"pieces":[{"item":"0x80000010","wcid":1,"name":"a","giver":"0x50000001","giver_name":"Q","number":1,"given_utc":"2026-11-21T20:00:00Z"},{"item":"0x80000011","wcid":1,"name":"b","giver":"0x50000001","giver_name":"Q","number":1,"given_utc":"2026-11-21T20:00:00Z"}]}""")]
    [InlineData("""{"version":1,"last_numbers":[{"giver":"0x50000001","last":2}],"pieces":[{"item":"80000010","wcid":1,"name":"a","giver":"0x50000001","giver_name":"Q","number":1,"given_utc":"2026-11-21T20:00:00Z"}]}""")]
    [InlineData("""{"version":1,"last_numbers":[{"giver":"0x50000001","last":2}],"pieces":[{"item":"0x80000010","wcid":1,"name":"a","giver":"0x50000001","giver_name":"Q","number":1,"given_utc":"yesterday"}]}""")]
    public void A_file_it_cannot_read_throws_by_name(string json) => Assert.Throws<FormatException>(() => BotBank.FromJson(json));
}
