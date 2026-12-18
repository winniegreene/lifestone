using Lifestone.Client.Session.BuffBot;

namespace Lifestone.Client.Tests.Session.BuffBot;

/// <summary>
/// M6 item 17 (m6-plan.md section 3.3, D141-D144): the bank in the bot's day (<see cref="BuffBotDesk"/>, shared by the stand-in and the real bot). A deposit is banked at once in any phase (ACE has moved the item); a bank word is
/// answered at once when the bot is free, kept with the busy line through a round and with the away line through a trip, and answered at the round's end or the return, in order; a give-back it could not read gets the usage at
/// once. Nothing here casts, charges or walks: a bank word never takes a credit or starts a round.
/// </summary>
public sealed class BuffBotDeskBankTests
{
    private const uint Qwinnie = 0x50000A01;
    private const uint Other = 0x50000A02;

    private static BuffBotCaller At(int level, uint guid = Qwinnie) => new(guid, guid == Qwinnie ? "Qwinnie" : "Other", level);

    private static BuffBotHook Bank(BuffBotBankAsk ask, int number = 0) => new(BuffBotHookKind.Bank, Bank: new BuffBotBankCommand(ask, number));

    private static BuffBotAct[] Banks(IEnumerable<BuffBotAct> acts) => [.. acts.Where(a => a.Kind == BuffBotActKind.Bank)];

    [Fact]
    public void A_free_bot_answers_a_bank_word_at_once_and_charges_nothing()
    {
        var desk = new BuffBotDesk(BuffBotLedger.Outfit());
        var acts = desk.Hear(At(80), Bank(BuffBotBankAsk.Held), 0);
        var bank = Assert.Single(Banks(acts));
        Assert.Equal((Qwinnie, new BuffBotBankCommand(BuffBotBankAsk.Held)), (bank.Player, bank.Bank!.Value));
        Assert.Contains(acts, a => a.Kind == BuffBotActKind.Turn);
        Assert.DoesNotContain(acts, a => a.Kind is BuffBotActKind.Round or BuffBotActKind.Save);
        Assert.Equal(BuffBotPhase.Idle, desk.Phase);
        Assert.Equal(0, desk.Ledger.CreditsOf(Qwinnie));
    }

    [Fact]
    public void A_deposit_is_banked_at_once_in_any_phase()
    {
        var desk = new BuffBotDesk(BuffBotLedger.Outfit());
        desk.Hear(At(20), new BuffBotHook(BuffBotHookKind.Word, BuffBotWire.All), 0);
        Assert.Equal(BuffBotPhase.Round, desk.Phase);
        var acts = desk.Hear(At(20, Other), new BuffBotHook(BuffBotHookKind.Deposit, Item: 0x80001234), 1);
        var deposit = Assert.Single(acts, a => a.Kind == BuffBotActKind.Deposit);
        Assert.Equal((Other, 0x80001234u), (deposit.Player, deposit.Item));
        Assert.DoesNotContain(acts, a => a.Kind == BuffBotActKind.Tell && a.Text == BuffBotWire.Busy);
        Assert.Empty(desk.Waiting);
    }

    [Fact]
    public void In_a_round_a_bank_word_is_kept_with_the_busy_line_and_answered_at_its_end_in_order()
    {
        var desk = new BuffBotDesk(BuffBotLedger.Outfit());
        desk.Hear(At(20), new BuffBotHook(BuffBotHookKind.Word, BuffBotWire.All), 0);
        var busy = desk.Hear(At(20), Bank(BuffBotBankAsk.GiveBack, 3), 1);
        Assert.Contains(busy, a => a.Kind == BuffBotActKind.Tell && a.Text == BuffBotWire.Busy);
        Assert.Empty(Banks(busy));
        desk.Hear(At(20, Other), Bank(BuffBotBankAsk.Held), 2);
        desk.Hear(At(20), Bank(BuffBotBankAsk.GiveBack, 3), 3); // the same ask again is kept once
        Assert.Equal(2, desk.Waiting.Count);

        var after = Banks(desk.RoundEnded(BuffBotRoundEnd.Completed, null, 40));
        Assert.Equal([(Qwinnie, new BuffBotBankCommand(BuffBotBankAsk.GiveBack, 3)), (Other, new BuffBotBankCommand(BuffBotBankAsk.Held))], after.Select(a => (a.Player, a.Bank!.Value)));
        Assert.Empty(desk.Waiting);
    }

    [Fact]
    public void Away_a_bank_word_is_kept_with_the_away_line_and_answered_on_the_return()
    {
        var ledger = BuffBotLedger.Outfit();
        ledger.Tapers = BuffBotWire.RestockUnder - 1;
        var desk = new BuffBotDesk(ledger);
        desk.Tick(0);
        Assert.Equal(BuffBotPhase.Leaving, desk.Phase);
        Assert.Single(Banks(desk.Hear(At(20), Bank(BuffBotBankAsk.Held), 1))); // still at his post: a bank ask is answered

        desk.Tick(2);
        desk.Tick(2 + BuffBotWire.LeaveDelaySeconds);
        Assert.Equal(BuffBotPhase.Away, desk.Phase);
        var away = desk.Hear(At(20), Bank(BuffBotBankAsk.GiveBackAll), 100);
        Assert.Contains(away, a => a.Kind == BuffBotActKind.Tell && a.Text == BuffBotWire.AwayTell);
        Assert.Empty(Banks(away));

        var back = desk.TripEnded(true, "bought", 200);
        Assert.Equal([(Qwinnie, new BuffBotBankCommand(BuffBotBankAsk.GiveBackAll))], Banks(back).Select(a => (a.Player, a.Bank!.Value)));
    }

    [Fact]
    public void A_give_back_it_could_not_read_gets_the_usage_at_once_in_any_phase()
    {
        var desk = new BuffBotDesk(BuffBotLedger.Outfit());
        desk.Hear(At(20), new BuffBotHook(BuffBotHookKind.Word, BuffBotWire.All), 0);
        var acts = desk.Hear(At(20), new BuffBotHook(BuffBotHookKind.Bank, Usage: BuffBotBankWire.Usage), 1);
        Assert.Equal([BuffBotBankWire.Usage], acts.Where(a => a.Kind == BuffBotActKind.Tell).Select(a => a.Text));
        Assert.Empty(desk.Waiting);
    }
}

/// <summary>A portal ask in the bot's day: served at once when he is free and held in <see cref="BuffBotPhase.Portal"/> until <see cref="BuffBotDesk.PortalEnded"/>; kept with the busy line through a round or another portal, then served in order.</summary>
public sealed class BuffBotDeskPortalTests
{
    private const uint Qwinnie = 0x50000A01;
    private const uint Dora = 0x50000A03;

    private static BuffBotCaller At(uint guid) => new(guid, guid == Qwinnie ? "Qwinnie" : "Dora", 40);

    private static BuffBotHook Portal(string words) => new(BuffBotHookKind.Portal, Portal: words);

    [Fact]
    public void A_free_bot_opens_a_portal_at_once_and_is_busy_until_it_ends()
    {
        var desk = new BuffBotDesk(BuffBotLedger.Outfit());
        var acts = desk.Hear(At(Qwinnie), Portal("left"), 0);
        var open = Assert.Single(acts, a => a.Kind == BuffBotActKind.Portal);
        Assert.Equal((Qwinnie, "left"), (open.Player, open.Text));
        Assert.Equal(BuffBotPhase.Portal, desk.Phase);
        Assert.Equal(0, desk.Ledger.CreditsOf(Qwinnie));

        var busy = desk.Hear(At(Dora), Portal("right"), 1);
        Assert.Contains(busy, a => a.Kind == BuffBotActKind.Tell && a.Player == Dora && a.Text == BuffBotWire.Busy);
        Assert.DoesNotContain(busy, a => a.Kind == BuffBotActKind.Portal);
        desk.Hear(At(Dora), Portal("RIGHT"), 2); // the same ask again is kept once
        Assert.Single(desk.Waiting);

        var next = desk.PortalEnded(5);
        var served = Assert.Single(next, a => a.Kind == BuffBotActKind.Portal);
        Assert.Equal((Dora, "right"), (served.Player, served.Text));
        Assert.Equal(BuffBotPhase.Portal, desk.Phase);
        Assert.DoesNotContain(desk.PortalEnded(9), a => a.Kind == BuffBotActKind.Portal);
        Assert.Equal(BuffBotPhase.Idle, desk.Phase);
    }

    [Fact]
    public void In_a_round_a_portal_ask_waits_and_a_profile_word_waits_behind_a_portal()
    {
        var desk = new BuffBotDesk(BuffBotLedger.Outfit());
        desk.Hear(At(Qwinnie), new BuffBotHook(BuffBotHookKind.Word, BuffBotWire.All), 0);
        var kept = desk.Hear(At(Dora), Portal("left"), 1);
        Assert.Contains(kept, a => a.Kind == BuffBotActKind.Tell && a.Text == BuffBotWire.Busy);
        var after = desk.RoundEnded(BuffBotRoundEnd.Completed, null, 40);
        Assert.Contains(after, a => a.Kind == BuffBotActKind.Portal && a.Player == Dora);
        Assert.Equal(BuffBotPhase.Portal, desk.Phase);

        var word = desk.Hear(At(Qwinnie), new BuffBotHook(BuffBotHookKind.Word, BuffBotWire.All), 41);
        Assert.Contains(word, a => a.Kind == BuffBotActKind.Tell && a.Text == BuffBotWire.Busy);
        Assert.Contains(desk.PortalEnded(45), a => a.Kind == BuffBotActKind.Round);
    }
}
