using Lifestone.ServerTools;

namespace Lifestone.ServerMod.Tests.Core;

/// <summary>
/// M6 item 17 (the owner's ruling of 2026-11-22: the real bot asks for tapers under its restock line, and the climber buys him some): the desk made without trips never leaves for the shop, and while it holds fewer than
/// <see cref="BuffBotWire.RestockUnder"/> tapers each round's payer hears the ask after the round's last line, the count that brings it back to <see cref="BuffBotWire.RestockTo"/>. The stand-in's desk keeps its trip. The ask and the
/// thanks read back by her side's readers.
/// </summary>
public sealed class BuffBotTaperAskTests
{
    private const uint Qwinnie = 0x5000010B;

    private static BuffBotCaller Her => new(Qwinnie, "Qwinnie", 70);

    [Fact]
    public void The_real_bots_desk_never_leaves_and_asks_its_payer_after_the_round()
    {
        var ledger = BuffBotLedger.Outfit();
        ledger.Tapers = BuffBotWire.RestockUnder - 13;
        ledger.AddCredit(Qwinnie, "Qwinnie");
        var desk = new BuffBotDesk(ledger, trips: false);
        Assert.Empty(desk.Tick(0));
        Assert.Empty(desk.Tick(BuffBotWire.LeaveDelaySeconds + 1));
        Assert.Equal(BuffBotPhase.Idle, desk.Phase);

        desk.Hear(Her, new BuffBotHook(BuffBotHookKind.Word, BuffBotWire.All), 1);
        var after = desk.RoundEnded(BuffBotRoundEnd.Completed, null, 60);
        var tells = after.Where(a => a.Kind == BuffBotActKind.Tell).Select(a => a.Text).ToList();
        Assert.Equal([BuffBotWire.Done(BuffBotWire.All), BuffBotWire.TapersWanted(87, BuffBotWire.RestockTo - 87)], tells); // the ask after the done line
        Assert.DoesNotContain(after, a => a.Kind is BuffBotActKind.Leave or BuffBotActKind.Say);
        Assert.Equal(BuffBotPhase.Idle, desk.Phase);
    }

    [Fact]
    public void Over_its_restock_line_it_asks_nothing_and_the_stand_in_still_leaves()
    {
        var full = new BuffBotDesk(BuffBotLedger.Outfit(), trips: false);
        full.Hear(Her with { Level = 20 }, new BuffBotHook(BuffBotHookKind.Word, BuffBotWire.All), 0);
        Assert.DoesNotContain(full.RoundEnded(BuffBotRoundEnd.Completed, null, 30), a => a.Kind == BuffBotActKind.Tell && BuffBotWire.TryReadTapersWanted(a.Text, out _, out _));

        var ledger = BuffBotLedger.Outfit();
        ledger.Tapers = BuffBotWire.RestockUnder - 1;
        var standIn = new BuffBotDesk(ledger);
        standIn.Tick(0);
        Assert.Equal(BuffBotPhase.Leaving, standIn.Phase); // its trip, as before
    }

    [Theory]
    [InlineData(87, 913)]
    [InlineData(0, 1000)]
    public void The_ask_and_the_thanks_read_back(int held, int want)
    {
        Assert.True(BuffBotWire.TryReadTapersWanted(BuffBotWire.TapersWanted(held, want), out var h, out var w));
        Assert.Equal((held, want), (h, w));
        Assert.True(BuffBotWire.TryReadTapersThanks(BuffBotWire.TapersThanks(want, held + want), out var given, out var holds));
        Assert.Equal((want, held + want), (given, holds));
        Assert.False(BuffBotWire.TryReadTapersWanted(BuffBotWire.Done(BuffBotWire.All), out _, out _));
        Assert.False(BuffBotWire.TryReadTapersThanks("Thank you for the scarab.", out _, out _));
    }
}
