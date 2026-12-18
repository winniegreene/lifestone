using Lifestone.Client.Session.BuffBot;

namespace Lifestone.Client.Tests.Session.BuffBot;

/// <summary>
/// M6 item 17 (m6-plan.md section 3.3, D141-D144): the real buff bot's bank words and lines. The bot's client says them and hers reads them, so every line is read back by its own reader, and every word the owner named on
/// 2026-11-15 (single words: <c>held</c>, <c>giveback</c>) is the one parsed.
/// </summary>
public sealed class BuffBotBankWireTests
{
    [Theory]
    [InlineData("held", BuffBotBankAsk.Held, 0)]
    [InlineData("  HELD ", BuffBotBankAsk.Held, 0)]
    [InlineData("giveback 3", BuffBotBankAsk.GiveBack, 3)]
    [InlineData("GiveBack #12", BuffBotBankAsk.GiveBack, 12)]
    [InlineData("giveback   7 ", BuffBotBankAsk.GiveBack, 7)]
    [InlineData("giveback all", BuffBotBankAsk.GiveBackAll, 0)]
    [InlineData("giveback ALL", BuffBotBankAsk.GiveBackAll, 0)]
    public void The_bank_words_are_read_whole_ignoring_case(string text, BuffBotBankAsk ask, int number)
    {
        Assert.True(BuffBotBankWire.TryParse(text, out var command, out var usage));
        Assert.Null(usage);
        Assert.Equal(new BuffBotBankCommand(ask, number), command);
    }

    [Theory]
    [InlineData("giveback")]
    [InlineData("giveback 0")]
    [InlineData("giveback -2")]
    [InlineData("giveback three")]
    [InlineData("giveback 3 4")]
    [InlineData("giveback #")]
    public void A_giveback_it_cannot_read_is_answered_with_the_usage(string text)
    {
        Assert.True(BuffBotBankWire.TryParse(text, out _, out var usage));
        Assert.Equal(BuffBotBankWire.Usage, usage);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("all")]
    [InlineData("tusker")]
    [InlineData("credits")]
    [InlineData("help")]
    [InlineData("held 3")]
    [InlineData("holdfor Qwinnie")]
    [InlineData("givebackall")]
    public void Any_other_text_is_not_a_bank_word(string? text)
    {
        Assert.False(BuffBotBankWire.TryParse(text, out _, out var usage));
        Assert.Null(usage);
    }

    [Fact]
    public void No_bank_word_is_a_profile_word_or_the_credit_or_help_word()
    {
        string[] bank = [BuffBotBankWire.HeldWord, BuffBotBankWire.GiveBackWord];
        var others = BuffBotWire.Profiles.SelectMany(p => p.Words).Append(BuffBotWire.CreditWord).Append(BuffBotWire.HelpWord);
        Assert.Empty(bank.Intersect(others, StringComparer.OrdinalIgnoreCase));
        Assert.All(bank, w => Assert.DoesNotContain(' ', w)); // the owner, 2026-11-15: single words
    }

    [Theory]
    [InlineData(BuffBotBankAsk.Held, 0, "held")]
    [InlineData(BuffBotBankAsk.GiveBack, 4, "giveback 4")]
    [InlineData(BuffBotBankAsk.GiveBackAll, 0, "giveback all")]
    public void Her_client_says_each_command_as_the_bot_reads_it(BuffBotBankAsk ask, int number, string said)
    {
        var command = new BuffBotBankCommand(ask, number);
        Assert.Equal(said, BuffBotBankWire.Say(command));
        Assert.True(BuffBotBankWire.TryParse(said, out var read, out _));
        Assert.Equal(command, read);
    }

    [Fact]
    public void A_giveback_of_no_number_cannot_be_said() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => BuffBotBankWire.Say(new BuffBotBankCommand(BuffBotBankAsk.GiveBack, 0)));

    [Theory]
    [InlineData(1, "Gold Necklace", 1, 101, 102, "Banked #1: Gold Necklace. You have 1 piece with me; my main pack has 101 of 102 slots free.")]
    [InlineData(12, "Silver Wand", 3, 0, 102, "Banked #12: Silver Wand. You have 3 pieces with me; my main pack has 0 of 102 slots free.")]
    public void The_banked_line_reads_back(int number, string name, int held, int free, int capacity, string line)
    {
        Assert.Equal(line, BuffBotBankWire.Banked(number, name, held, free, capacity));
        Assert.True(BuffBotBankWire.TryReadBanked(line, out var n, out var nm, out var h));
        Assert.Equal((number, name, held), (n, nm, h));
        Assert.True(BuffBotBankWire.TryReadBanked(line, out n, out nm, out h, out var f, out var cap));
        Assert.Equal((number, name, held, free, capacity), (n, nm, h, f, cap));
    }

    [Fact]
    public void The_held_lines_read_back_and_the_end_line_gives_the_count()
    {
        var line = BuffBotBankWire.Held(5, "Ruby Ring");
        Assert.Equal("Held #5: Ruby Ring", line);
        Assert.True(BuffBotBankWire.TryReadHeld(line, out var n, out var name));
        Assert.Equal((5, "Ruby Ring"), (n, name));

        var end = BuffBotBankWire.HeldEnd(2, 100, 102);
        Assert.Equal("That is all: 2 pieces. My main pack has 100 of 102 slots free.", end);
        Assert.True(BuffBotBankWire.TryReadHeldEnd(end, out var count));
        Assert.Equal(2, count);
        Assert.True(BuffBotBankWire.TryReadHeldEnd(BuffBotBankWire.HeldEnd(1, 101, 102), out var one));
        Assert.Equal(1, one);
        Assert.True(BuffBotBankWire.TryReadHeldEnd(BuffBotBankWire.HeldEnd(102, 0, 102), out var all, out var free, out var capacity));
        Assert.Equal((102, 0, 102), (all, free, capacity));
    }

    [Fact]
    public void The_give_back_lines_read_back()
    {
        Assert.Equal("Here is #3: Gold Necklace.", BuffBotBankWire.Giving(3, "Gold Necklace"));
        var gave = BuffBotBankWire.GaveBack(3, "Gold Necklace", 0);
        Assert.Equal("Given back #3: Gold Necklace. You have 0 pieces with me.", gave);
        Assert.True(BuffBotBankWire.TryReadGaveBack(gave, out var n, out var name, out var left));
        Assert.Equal((3, "Gold Necklace", 0), (n, name, left));

        var kept = BuffBotBankWire.Kept(3, "Gold Necklace", BuffBotBankWire.NoRoomWhy);
        Assert.Equal("I keep #3: Gold Necklace. Your pack has no room for it.", kept);
        Assert.True(BuffBotBankWire.TryReadKept(kept, out var kn, out var kname));
        Assert.Equal((3, "Gold Necklace"), (kn, kname));
        Assert.Equal("I hold no #9 of yours. Tell me held for your list.", BuffBotBankWire.NoSuch(9));
    }

    [Fact]
    public void A_refused_item_is_named_and_given_back()
    {
        var full = BuffBotBankWire.Refused("Gold Necklace", BuffBotBankWire.FullWhy(102));
        Assert.Equal("I cannot bank your Gold Necklace: My main pack is full (102 of 102 slots). I give it back.", full);
        Assert.True(BuffBotBankWire.TryReadRefused(full, out var name));
        Assert.Equal("Gold Necklace", name);
        Assert.True(BuffBotBankWire.TryReadRefused(BuffBotBankWire.Refused("Pack", BuffBotBankWire.ContainerWhy), out var pack));
        Assert.Equal("Pack", pack);
    }

    [Theory]
    [InlineData(102, 102)] // the full pack's own reason: its slots read back
    [InlineData(36, 36)]
    public void A_refusal_for_a_full_pack_is_told_apart_by_its_reason(int capacity, int read)
    {
        Assert.True(BuffBotBankWire.TryReadRefused(BuffBotBankWire.Refused("Loafers", BuffBotBankWire.FullWhy(capacity)), out var name, out var full));
        Assert.Equal(("Loafers", read), (name, full));
    }

    [Theory]
    [InlineData(BuffBotBankWire.ContainerWhy)]
    [InlineData("my main pack is full (102 of 101 slots)")] // not the full pack's sentence for any count
    [InlineData("2 of my packs are busy")]
    public void Another_refusal_is_not_a_full_pack(string why)
    {
        Assert.True(BuffBotBankWire.TryReadRefused(BuffBotBankWire.Refused("Pack", why), out _, out var full));
        Assert.Equal(0, full);
    }

    [Fact]
    public void No_line_is_read_as_another()
    {
        string[] lines =
        [
            BuffBotBankWire.Banked(1, "Gold Necklace", 1, 101, 102),
            BuffBotBankWire.Held(1, "Gold Necklace"),
            BuffBotBankWire.HeldEnd(1, 101, 102),
            BuffBotBankWire.GaveBack(1, "Gold Necklace", 0),
            BuffBotBankWire.Kept(1, "Gold Necklace", BuffBotBankWire.NoRoomWhy),
            BuffBotBankWire.Refused("Gold Necklace", BuffBotBankWire.ContainerWhy),
        ];
        Func<string, bool>[] readers =
        [
            t => BuffBotBankWire.TryReadBanked(t, out _, out _, out _),
            t => BuffBotBankWire.TryReadHeld(t, out _, out _),
            t => BuffBotBankWire.TryReadHeldEnd(t, out _),
            t => BuffBotBankWire.TryReadGaveBack(t, out _, out _, out _),
            t => BuffBotBankWire.TryReadKept(t, out _, out _),
            t => BuffBotBankWire.TryReadRefused(t, out _),
        ];
        for (var i = 0; i < lines.Length; i++)
        {
            for (var j = 0; j < readers.Length; j++)
            {
                Assert.True(readers[j](lines[i]) == (i == j), $"line {i} ('{lines[i]}') read by reader {j}");
            }
        }

        // And none is a stand-in line her station already reads.
        Assert.All(lines, l => Assert.False(BuffBotWire.TryReadCredits(l, out _)));
        Assert.All(lines, l => Assert.False(l.StartsWith(BuffBotWire.HelpStart, StringComparison.Ordinal) || l.StartsWith(BuffBotWire.OutOfStart, StringComparison.Ordinal)));
    }

    [Fact]
    public void A_name_with_a_line_break_is_carried_on_one_line() =>
        Assert.Equal("Held #2: Odd Name", BuffBotBankWire.Held(2, "Odd\nName"));
}
