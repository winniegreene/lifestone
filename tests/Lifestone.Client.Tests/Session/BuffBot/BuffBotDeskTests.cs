using Lifestone.Client.Session.BuffBot;

namespace Lifestone.Client.Tests.Session.BuffBot;

/// <summary>The buff bot's day (<see cref="BuffBotDesk"/>): credits and the fee, rounds, the trip for tapers, and the ledger's text (<see cref="BuffBotLedger"/>).</summary>
public sealed class BuffBotDeskTests
{
    private const uint Qwinnie = 0x50000A01;
    private const uint Other = 0x50000A02;

    private static BuffBotCaller At(int level, uint guid = Qwinnie) => new(guid, guid == Qwinnie ? "Qwinnie" : "Other", level);

    private static BuffBotProfile QwinnieAll => BuffBotWire.ForRecipient(BuffBotWire.All, "Qwinnie");

    private static BuffBotHook Word(BuffBotProfile? profile = null) => new(BuffBotHookKind.Word, profile ?? BuffBotWire.All);

    private static string[] Tells(IEnumerable<BuffBotAct> acts) => [.. acts.Where(a => a.Kind == BuffBotActKind.Tell).Select(a => a.Text!)];

    // ------------------------------------------------------------------------------------------------ credits and the fee

    [Theory]
    [InlineData("sword")]
    [InlineData(" Melee ")]
    public void A_sword_request_covers_the_fighter_without_changing_the_default(string word)
    {
        var desk = new BuffBotDesk(BuffBotLedger.Outfit());
        var profile = BuffBotWire.ProfileOf(word);
        Assert.Same(BuffBotWire.Sword, profile);
        var acts = desk.Hear(At(20, Other), Word(profile), 0);
        var round = Assert.Single(acts, a => a.Kind == BuffBotActKind.Round).Profile;
        Assert.NotNull(round);
        Assert.Same(BuffBotWire.Sword, round);
        Assert.Same(BuffBotWire.All, BuffBotWire.Default);
        var ids = round.Lines.Select(l => l.SpellId).ToHashSet();
        Assert.Equal(round.Lines.Count, ids.Count);
        foreach (var id in new uint[] { 2308, 2240, 5849, 5801, 5777, 5825, 5873, 5996, 6013, 6030, 6005, 2244, 2242, 2280, 2052, 2184, 2186 })
        {
            Assert.Contains(id, ids);
        }
        Assert.DoesNotContain(2322u, ids); // War Magic Mastery
        Assert.DoesNotContain(3512u, ids); // Qwinnie's extra Salvaging
        Assert.Equal([BuffBotWire.Done(round)], Tells(desk.RoundEnded(BuffBotRoundEnd.Completed, null, 120)));
    }

    [Fact]
    public void A_zero_balance_leaves_time_to_pay_before_the_next_self_cast_and_never_delays_service()
    {
        var desk = new BuffBotDesk(BuffBotLedger.Outfit());
        var ask = new BuffBotHook(BuffBotHookKind.Credits);
        Assert.True(desk.CanStartUpkeep(12));
        desk.Hear(At(66), ask, 12);
        Assert.False(desk.CanStartUpkeep(13.25));
        Assert.False(desk.CanStartUpkeep(19));
        Assert.True(desk.CanStartUpkeep(20));

        desk.Hear(At(66), new BuffBotHook(BuffBotHookKind.Give), 21);
        desk.Hear(At(66), ask, 22);
        Assert.True(desk.CanStartUpkeep(22));
        desk.Hear(At(66, Other), ask, 23);
        desk.Hear(At(66, Other), new BuffBotHook(BuffBotHookKind.Give), 24);
        desk.Hear(At(66, Other), Word(), 25);
        Assert.Equal(BuffBotPhase.Round, desk.Phase);
        Assert.Equal(0, desk.Ledger.CreditsOf(Other));
    }

    [Fact]
    public void A_scarab_given_is_one_credit_and_one_scarab_in_the_pack_and_the_bot_tells_the_count_which_the_wire_reads_back()
    {
        var desk = new BuffBotDesk(BuffBotLedger.Outfit());
        var acts = desk.Hear(At(64), new BuffBotHook(BuffBotHookKind.Give), 0);
        Assert.Equal(["You have 1 credit."], Tells(acts));
        Assert.Contains(acts, a => a.Kind == BuffBotActKind.Save); // the state file is written at once
        Assert.Equal((1, BuffBotLedger.OutfitScarabs + 1), (desk.Ledger.CreditsOf(Qwinnie), desk.Ledger.Scarabs)); // the scarab feeds the bot's own casting

        Assert.Equal(["You have 2 credits."], Tells(desk.Hear(At(64), new BuffBotHook(BuffBotHookKind.Give), 1)));
        Assert.Equal(["You have 2 credits."], Tells(desk.Hear(At(64), new BuffBotHook(BuffBotHookKind.Credits), 2))); // the credit word: the count, nothing spent
        Assert.Equal(["You have 0 credits."], Tells(desk.Hear(At(64, Other), new BuffBotHook(BuffBotHookKind.Credits), 3)));
        Assert.Equal(2, desk.Ledger.CreditsOf(Qwinnie));

        foreach (var n in new[] { 0, 1, 2, 17 })
        {
            Assert.True(BuffBotWire.TryReadCredits(BuffBotWire.Credits(n), out var read));
            Assert.Equal(n, read);
        }

        Assert.False(BuffBotWire.TryReadCredits("You have 1 credits.", out _)); // only the bot's own line
        Assert.False(BuffBotWire.TryReadCredits(BuffBotWire.Spent(1), out _));
        Assert.False(BuffBotWire.TryReadCredits("You have killed 3 Tuskers!", out _));
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(59, false)]
    [InlineData(60, true)]
    [InlineData(64, true)]
    public void A_round_is_free_under_level_60_and_from_60_takes_one_credit_and_says_how_many_are_left(int level, bool paid)
    {
        var desk = new BuffBotDesk(BuffBotLedger.Outfit());
        desk.Hear(At(level), new BuffBotHook(BuffBotHookKind.Give), 0);
        desk.Hear(At(level), new BuffBotHook(BuffBotHookKind.Give), 0);
        var acts = desk.Hear(At(level), Word(), 1);

        Assert.Equal(BuffBotPhase.Round, desk.Phase);
        Assert.Equal(paid, desk.Round!.Charged);
        Assert.Equal(paid ? 1 : 2, desk.Ledger.CreditsOf(Qwinnie)); // one credit a round, from the fee's level
        Assert.Equal(paid ? ["One credit spent, 1 left.", BuffBotWire.Begins(QwinnieAll)] : [BuffBotWire.Begins(QwinnieAll)], Tells(acts));
        Assert.Equal(BuffBotActKind.Turn, acts[0].Kind);
        Assert.Equal(BuffBotActKind.Round, acts[^1].Kind);
        Assert.Same(QwinnieAll, acts[^1].Profile);
        Assert.Equal(2232u, Assert.Single(acts[^1].Profile!.Lines, l => l.Line == "Fealty Self").SpellId);
        Assert.Equal(60, BuffBotWire.FeeLevel);
    }

    [Fact]
    public void With_no_credit_from_the_fee_level_the_bot_says_by_name_what_is_missing_and_casts_nothing()
    {
        var desk = new BuffBotDesk(BuffBotLedger.Outfit());
        var acts = desk.Hear(At(64), Word(), 0);
        Assert.Equal(["You need a credit: hand me a Platinum Scarab."], Tells(acts));
        Assert.DoesNotContain(acts, a => a.Kind == BuffBotActKind.Round);
        Assert.Equal(BuffBotPhase.Idle, desk.Phase);
        Assert.Contains(acts, a => a.Kind == BuffBotActKind.Log && a.Text!.Contains("no credit: Qwinnie (level 64, the fee from 60)", StringComparison.Ordinal));
    }

    [Fact]
    public void Each_round_takes_its_own_credit_and_a_round_stopped_short_gives_its_credit_back()
    {
        var desk = new BuffBotDesk(BuffBotLedger.Outfit());
        desk.Hear(At(64), new BuffBotHook(BuffBotHookKind.Give), 0);
        desk.Hear(At(64), new BuffBotHook(BuffBotHookKind.Give), 0);
        desk.Hear(At(64), Word(), 1);
        var done = desk.RoundEnded(BuffBotRoundEnd.Completed, null, 40);
        Assert.Equal([BuffBotWire.Done(QwinnieAll)], Tells(done));
        Assert.Equal(1, desk.Ledger.CreditsOf(Qwinnie)); // a whole round keeps its credit

        desk.Hear(At(64), Word(BuffBotWire.Tusker), 50);
        Assert.Equal(0, desk.Ledger.CreditsOf(Qwinnie));
        var stopped = desk.RoundEnded(BuffBotRoundEnd.OutOfComponents, BuffBotWire.TaperName, 60);
        Assert.Equal(["I have no more Prismatic Tapers: I stop here and your credit is returned."], Tells(stopped));
        Assert.Equal(1, desk.Ledger.CreditsOf(Qwinnie)); // given back

        desk.Hear(At(64), Word(), 70);
        Assert.Equal([BuffBotWire.OutOfReach], Tells(desk.RoundEnded(BuffBotRoundEnd.OutOfReach, "40 m", 71)));
        Assert.Equal(1, desk.Ledger.CreditsOf(Qwinnie));
    }

    [Fact]
    public void A_word_while_a_round_runs_is_answered_busy_and_another_tellers_is_kept_for_after_it()
    {
        var desk = new BuffBotDesk(BuffBotLedger.Outfit());
        desk.Hear(At(30), Word(), 0);
        Assert.Equal([BuffBotWire.Busy], Tells(desk.Hear(At(30), Word(), 5))); // her own second tell: nothing queued, nothing charged
        Assert.Equal([BuffBotWire.Busy], Tells(desk.Hear(At(30, Other), Word(BuffBotWire.Tusker), 6)));
        Assert.Single(desk.Waiting);

        var after = desk.RoundEnded(BuffBotRoundEnd.Completed, null, 40);
        Assert.Equal([BuffBotWire.Done(QwinnieAll), BuffBotWire.Begins(BuffBotWire.Tusker)], Tells(after)); // the next teller's round at once
        Assert.Equal(Other, desk.Round!.Caller.Guid);
        Assert.Empty(desk.Waiting);
    }

    // ------------------------------------------------------------------------------------------------ the restock trip, in its order

    [Fact]
    public void After_a_round_under_the_restock_line_it_waits_for_the_quiet_then_says_it_is_away_then_leaves()
    {
        var desk = new BuffBotDesk(new BuffBotLedger { Tapers = 270, Scarabs = 10, Pyreals = 50_000 });
        desk.Hear(At(30), Word(), 0);
        desk.Ledger.Tapers = 249; // the round's burns took it under the line

        // 1. The round finishes: its done line, and no leaving yet.
        var ended = desk.RoundEnded(BuffBotRoundEnd.Completed, null, 100);
        Assert.Equal([BuffBotWire.Done(QwinnieAll)], Tells(ended));
        Assert.DoesNotContain(ended, a => a.Kind is BuffBotActKind.Say or BuffBotActKind.Leave);
        Assert.Equal((BuffBotPhase.Leaving, 135.0), (desk.Phase, desk.LeaveAt));

        // 2. The quiet seconds: nothing said, nothing walked.
        Assert.DoesNotContain(desk.Tick(100.5), a => a.Kind is BuffBotActKind.Say or BuffBotActKind.Leave);
        Assert.Empty(desk.Tick(134.9));

        // 3. Then the announcement in local chat, 4. then the walk, in that order.
        var leaving = desk.Tick(135);
        Assert.Equal([BuffBotActKind.Say, BuffBotActKind.Leave], leaving.Select(a => a.Kind));
        Assert.Equal("I am out of tapers. Back shortly.", leaving[0].Text);
        Assert.Equal(BuffBotPhase.Away, desk.Phase);
        Assert.Empty(desk.Tick(136)); // said once
        Assert.Equal(35.0, BuffBotWire.LeaveDelaySeconds);
        Assert.Equal(250, BuffBotWire.RestockUnder);
    }

    [Fact]
    public void It_never_leaves_in_the_middle_of_a_round_and_holds_its_post_over_the_line()
    {
        var desk = new BuffBotDesk(new BuffBotLedger { Tapers = 40, Scarabs = 10 });
        desk.Hear(At(30), Word(), 0);
        for (var t = 1.0; t < 600; t += 1)
        {
            Assert.Empty(desk.Tick(t)); // under the line all the while: the round in hand finishes first
            Assert.Equal(BuffBotPhase.Round, desk.Phase);
        }

        desk.RoundEnded(BuffBotRoundEnd.Completed, null, 600);
        Assert.Equal(BuffBotPhase.Leaving, desk.Phase);

        var full = new BuffBotDesk(new BuffBotLedger { Tapers = 250 });
        Assert.Empty(full.Tick(0)); // 250 is not under the line
        Assert.Equal(BuffBotPhase.Idle, full.Phase);
    }

    [Fact]
    public void A_customer_while_it_waits_to_leave_is_served_and_the_quiet_starts_again()
    {
        var desk = new BuffBotDesk(new BuffBotLedger { Tapers = 249, Scarabs = 10 });
        desk.Tick(0);
        Assert.Equal((BuffBotPhase.Leaving, 35.0), (desk.Phase, desk.LeaveAt));

        // A credit ask is answered, not put off, and the quiet is counted again from the next tick.
        Assert.Equal([BuffBotWire.Credits(0)], Tells(desk.Hear(At(20), new BuffBotHook(BuffBotHookKind.Credits), 20)));
        desk.Tick(21);
        Assert.Equal((BuffBotPhase.Leaving, 56.0), (desk.Phase, desk.LeaveAt));

        // A word is a round, and the quiet starts after it.
        desk.Hear(At(20), Word(), 50);
        Assert.Equal(BuffBotPhase.Round, desk.Phase);
        Assert.Empty(desk.Tick(60));
        desk.RoundEnded(BuffBotRoundEnd.Completed, null, 90);
        Assert.Equal((BuffBotPhase.Leaving, 125.0), (desk.Phase, desk.LeaveAt));
    }

    [Fact]
    public void A_word_or_a_credit_ask_while_it_is_away_is_answered_away_and_served_when_it_is_back()
    {
        var desk = new BuffBotDesk(new BuffBotLedger { Tapers = 50, Scarabs = 10 });
        desk.Hear(At(64), new BuffBotHook(BuffBotHookKind.Give), 0);
        desk.Tick(1);
        desk.Tick(36);
        Assert.Equal(BuffBotPhase.Away, desk.Phase);
        Assert.Equal([BuffBotWire.AwayTell], Tells(desk.Hear(At(64), new BuffBotHook(BuffBotHookKind.Credits), 37)));
        Assert.Equal([BuffBotWire.AwayTell], Tells(desk.Hear(At(64), Word(), 38)));
        Assert.Equal([BuffBotWire.AwayTell], Tells(desk.Hear(At(64), Word(), 39))); // told again: one ask of each kind is kept
        Assert.Equal(2, desk.Waiting.Count);
        Assert.Equal(1, desk.Ledger.CreditsOf(Qwinnie)); // nothing charged while away
        Assert.Equal(["You have 2 credits."], Tells(desk.Hear(At(64), new BuffBotHook(BuffBotHookKind.Give), 40))); // a give is taken at once (ACE has the scarab)

        desk.Ledger.Tapers = 950;
        var back = desk.TripEnded(true, "bought 900", 90);
        var said = back.FindIndex(a => a.Kind == BuffBotActKind.Say);
        Assert.Equal("I am back. Tell me your word.", back[said].Text);
        Assert.True(said < back.FindIndex(a => a.Kind == BuffBotActKind.Tell)); // the back line first, then the kept asks
        Assert.Equal(["You have 2 credits.", "One credit spent, 1 left.", BuffBotWire.Begins(QwinnieAll)], Tells(back)); // in the order asked
        Assert.Equal(BuffBotPhase.Round, desk.Phase);
        Assert.Empty(desk.Waiting);
    }

    [Fact]
    public void A_trip_that_failed_is_not_tried_again_for_ten_minutes_and_a_bot_placed_again_forgets_its_trip()
    {
        var desk = new BuffBotDesk(new BuffBotLedger { Tapers = 50 });
        desk.Tick(0);
        desk.Tick(35);
        Assert.Equal(BuffBotPhase.Away, desk.Phase);
        desk.TripEnded(false, "stuck", 100);
        Assert.Equal(BuffBotPhase.Idle, desk.Phase);
        Assert.Empty(desk.Tick(699));
        Assert.Equal(BuffBotPhase.Idle, desk.Phase);
        desk.Tick(700);
        Assert.Equal(BuffBotPhase.Leaving, desk.Phase);

        desk.Reset();
        Assert.Equal((BuffBotPhase.Idle, (BuffBotRound?)null, 0), (desk.Phase, desk.Round, desk.Waiting.Count));
        Assert.Equal(600.0, BuffBotWire.RetryTripSeconds);
    }

    // ------------------------------------------------------------------------------------------------ the ledger's text

    [Fact]
    public void The_ledgers_text_keeps_the_pack_the_purse_and_every_payers_credits()
    {
        var first = BuffBotLedger.Outfit();
        Assert.Equal((500, 10, 50_000L, 0), (first.Tapers, first.Scarabs, first.Pyreals, first.Payers.Count));

        var desk = new BuffBotDesk(first);
        desk.Hear(At(64), new BuffBotHook(BuffBotHookKind.Give), 0);
        desk.Hear(At(64), new BuffBotHook(BuffBotHookKind.Give), 0);
        desk.Hear(new BuffBotCaller(Other, "Lifestone \"Smoke\"", 70), new BuffBotHook(BuffBotHookKind.Give), 0);
        desk.Hear(At(64), Word(), 1);
        first.Tapers = 487;
        var text = first.ToJson(new DateTime(2026, 11, 14, 18, 0, 0, DateTimeKind.Utc));

        var again = BuffBotLedger.FromJson(text);
        Assert.Equal((487, 13, 50_000L), (again.Tapers, again.Scarabs, again.Pyreals));
        Assert.Equal((1, 1), (again.CreditsOf(Qwinnie), again.CreditsOf(Other)));
        Assert.Equal("Lifestone \"Smoke\"", again.Payers.Single(p => p.Guid == Other).Name);
        Assert.Contains("\"written_utc\": \"2026-11-14T18:00:00Z\"", text, StringComparison.Ordinal);
        Assert.Contains("\"guid\": \"0x50000A01\"", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("not json", "not JSON")]
    [InlineData("{\"version\":2,\"tapers\":1,\"scarabs\":1,\"pyreals\":1,\"credits\":[]}", "version 2, not 1")]
    [InlineData("{\"version\":1,\"tapers\":-1,\"scarabs\":1,\"pyreals\":1,\"credits\":[]}", "tapers is not a whole number")]
    [InlineData("{\"version\":1,\"tapers\":1,\"scarabs\":1,\"pyreals\":1,\"credits\":[{\"guid\":\"50000A01\",\"name\":\"Q\",\"credits\":1}]}", "is not 0x and eight hex digits")]
    [InlineData("{\"version\":1,\"tapers\":1,\"scarabs\":1,\"pyreals\":1,\"credits\":[{\"guid\":\"0x1\",\"name\":\"Q\",\"credits\":1},{\"guid\":\"0x1\",\"name\":\"Q\",\"credits\":2}]}", "listed twice")]
    public void A_state_file_it_cannot_read_is_named_by_its_fault_and_never_taken_for_an_empty_ledger(string json, string fault)
    {
        var e = Assert.Throws<FormatException>(() => BuffBotLedger.FromJson(json));
        Assert.Contains(fault, e.Message, StringComparison.Ordinal);
    }
}
