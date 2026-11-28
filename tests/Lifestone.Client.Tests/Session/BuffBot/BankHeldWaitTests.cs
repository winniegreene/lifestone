using Lifestone.Client.Session.Scenarios.Journey;
using Xunit;

namespace Lifestone.Client.Tests.Session.BuffBot;

/// <summary>The wait for the bot's held list (<see cref="BankHeldWait"/>): a list still coming earns another wait, and a silent or ended one does not.</summary>
public sealed class BankHeldWaitTests
{
    [Theory]
    // The live case: 42 pieces, the first wait ran out with lines still coming and no end line yet.
    [InlineData(false, 0, 40, 1, 44, true)]
    [InlineData(true, 0, 42, 1, 44, false)] // ended: no wait again
    [InlineData(false, 40, 40, 2, 44, false)] // a wait with no new line: the bot went quiet
    [InlineData(false, 0, 0, 1, 2, false)] // nothing said at all: the old one wait
    [InlineData(false, 40, 41, 44, 44, false)] // at the most: the bound holds against a bot that keeps talking
    public void A_list_still_coming_earns_another_wait(bool ended, int before, int now, int waits, int most, bool again) =>
        Assert.Equal(again, BankHeldWait.WaitAgain(ended, before, now, waits, most));

    [Theory]
    [InlineData(42, 44)]
    [InlineData(0, 2)]
    [InlineData(-1, 2)]
    public void The_most_waits_are_one_a_booked_piece_plus_two(int pieces, int most) =>
        Assert.Equal(most, BankHeldWait.MostWaits(pieces));
}
