using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Xunit;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The wear pick alone (<see cref="ResupplyOptions.Wear"/>), which the bot's stop runs when a piece it gave back is still in her packs: live, the pieces asked back because their activation was met were carried unworn
/// to the next ground, because the trip's gear phase had run before the stop (cache/m6/sprint/run-fresh-m6r6/one-window.log, 2026-12-07 22:16:49 to 22:16:55 UTC; the paper doll at 22:21:34 held none of them).
/// </summary>
public sealed partial class ResupplyStationTests
{
    [Fact]
    public void The_wear_pick_alone_judges_what_she_holds_and_acts_and_walks_to_no_vendor()
    {
        var f = new FloorHome(training: false); // the hands bare and a Wand in her pack, as a piece the bot gave back would be
        var wand = f.OwnSpareWand();
        var run = f.Home.Start(new ResupplyOptions(Wear: true));

        Assert.Equal(ScenarioStatus.Succeeded, f.Run(run));

        Assert.Equal(wand, f.Inventory.EquippedAt(HeldSlot)); // the trip's own judges, acted on with check, act, check
        Assert.True(f.Home.Logged("resupply: wear only: done: equip pass: "), string.Join(" | ", f.Home.Lines));
        Assert.Equal((0, 0, 0), (run.Vendors, run.Bought, run.Sold)); // no walk, no buy, no sale
        Assert.Null(run.FloorPlan); // the gear floor is not planned: nothing is bought
    }

    [Theory]
    [InlineData(2, 7, true, "2 of the 7 item(s) given back this stop are in her packs, unworn")]
    [InlineData(0, 3, false, "none of the 3 item(s) given back this stop is in her packs unworn")]
    [InlineData(0, 0, false, "none of the 0 item(s)")]
    public void The_bot_stop_runs_the_wear_pick_when_a_piece_it_gave_back_is_held_unworn(int held, int given, bool due, string why)
    {
        Assert.Equal(due, BuffBotStation.WearAfterBankDue(held, given, out var reason));
        Assert.StartsWith(why, reason, StringComparison.Ordinal);
    }
}
