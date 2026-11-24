using Lifestone.Client.Session.BuffBot;
using Lifestone.ServerTools;

namespace Lifestone.Client.Tests.Session.BuffBot;

/// <summary>
/// M6 item 17: a tell to the real bot read as the stand-in's hook (<see cref="BotTells.TryHook"/>): a bank word first, then the credit word, then a profile's word, each whole and ignoring case and the spaces at its ends;
/// a give-back it cannot read is the bank's usage; anything else, the help word among them, asks nothing and is answered with the help and the bank's line.
/// </summary>
public sealed class BotTellsTests
{
    [Theory]
    [InlineData("held", BuffBotBankAsk.Held, 0)]
    [InlineData("  GiveBack 3 ", BuffBotBankAsk.GiveBack, 3)]
    [InlineData("giveback all", BuffBotBankAsk.GiveBackAll, 0)]
    public void A_bank_word_is_a_bank_hook(string text, BuffBotBankAsk ask, int number)
    {
        Assert.True(BotTells.TryHook(text, out var hook, out var answer));
        Assert.Null(answer);
        Assert.Equal(BuffBotHookKind.Bank, hook.Kind);
        Assert.Equal(new BuffBotBankCommand(ask, number), hook.Bank);
    }

    [Fact]
    public void A_give_back_it_cannot_read_is_the_bank_usage()
    {
        Assert.True(BotTells.TryHook("giveback x", out var hook, out _));
        Assert.Equal((BuffBotHookKind.Bank, BuffBotBankWire.Usage), (hook.Kind, hook.Usage));
        Assert.Null(hook.Bank);
    }

    [Fact]
    public void The_credit_word_and_a_profile_word_are_their_hooks()
    {
        Assert.True(BotTells.TryHook(" Credits ", out var credits, out _));
        Assert.Equal(BuffBotHookKind.Credits, credits.Kind);

        var word = BuffBotWire.Tusker.Words[0];
        Assert.True(BotTells.TryHook(word.ToUpperInvariant(), out var round, out _));
        Assert.Equal((BuffBotHookKind.Word, BuffBotWire.Tusker), (round.Kind, round.Profile));
    }

    [Theory]
    [InlineData("help")]
    [InlineData("buff me please")]
    [InlineData("")]
    [InlineData(null)]
    public void Anything_else_asks_nothing_and_gets_the_help_and_the_bank_line(string? text)
    {
        Assert.False(BotTells.TryHook(text, out _, out var answer));
        Assert.Equal(BotTells.Help, answer);
        Assert.StartsWith(BuffBotWire.HelpStart, answer, StringComparison.Ordinal);
        Assert.Contains(BuffBotBankWire.Help, answer, StringComparison.Ordinal);
    }
}
