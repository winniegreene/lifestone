using Lifestone.Client.Options;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Net.Messages;
using Xunit;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// <see cref="GateScrollRule"/> (<c>m6-gate-scrolls-first</c>, docs/session.md sections 149 and 194). The replay's facts are Qwinnie's sprint, <c>cache/m6/sprint/run-fresh-m6r5/one-window.log</c> (2026-12-06 UTC):
/// 05:22:04 at the Holtburg lifestone the burrow gate held her for "Impenetrability III learned: NOT MET" and she left without asking the counters (lines 13455, 13458, 13505); 05:25:06 the counters found the gate's scroll due
/// from the whole purse and the bot's hour held the trip 50.0 min (14074); 05:53:56 at home after the buys the next rung read <c>gate-held:burrow</c> with Impenetrability up at level 0 of 3 (25153, 25154); her pass cast it
/// at 05:54:04 (25329); the way back walked into the Redoubt (26176 to 26405) and the cycle's check there read <c>gate-open:burrow</c> at 05:58:44 (26449). Nothing here draws a number.
/// </summary>
public sealed class GateScrollRuleTests
{
    private static Ladder L => LadderLoader.WarMage;

    private static readonly string[] Own = ["Impenetrability", "Bludgeon Bane"];

    private const double TripUnder = BuffBotRule.TripUnderSeconds;

    /// <summary>Item Enchantment trained at <paramref name="itemRanks"/> ranks (current (100 + 100) / 4 + ranks), War Magic specialised at 194.</summary>
    private static PlayerQualities Climber(int level, int itemRanks)
    {
        var q = new PlayerQualities { IsKnown = true };
        q.Ints[PlayerQualities.LevelProperty] = level;
        q.Skills[MageTemplate.ItemEnchantment] = new SkillDesc(MageTemplate.ItemEnchantment, (ushort)itemRanks, 1, 2u, 0, 0u, 0, 0);
        q.Attributes[MageTemplate.Focus] = new AttributeDesc(MageTemplate.Focus, 0, 100, 0);
        q.Attributes[MageTemplate.Self] = new AttributeDesc(MageTemplate.Self, 0, 100, 0);
        q.Skills[MageTemplate.WarMagic] = new SkillDesc(MageTemplate.WarMagic, 134, 1, 3u, 0, 10u, 0, 0); // War Magic 194 at 05:50:32 (log line 23581)
        return q;
    }

    /// <summary>The spell plan's burrow-tagged Impenetrability need at level 12 with Item Enchantment 169 (the 05:25:06 line), as the counters carry it on a learn trip.</summary>
    private static LogisticsVerdict GateLearn()
    {
        var ground = GroundCatalog.Get("holtburg-redoubt");
        var rung = ScrivenerLearnPlan.RungOf(L, ground.Key, 12)!;
        var need = ScrivenerLearnPlan.Needs(ground, rung, L.PlanCastChance, Climber(12, itemRanks: 119), new Spellbook { IsKnown = true }, ScrivenerCatalog.Default, L).Single(n => n.Line.Name == "Impenetrability");
        Assert.Equal("burrow", need.Gate);
        return new LogisticsVerdict(LogisticsKind.Trip, LogisticsCause.Learn, null, 0, 0, 0, 0) { Learn = need };
    }

    private static LogisticsVerdict Taper => new(LogisticsKind.Trip, LogisticsCause.StockLow, new StockLine(20631, "Prismatic Taper", 50, 15, 3), 14, 15, 0, 0);

    [Fact]
    public void The_gate_of_a_trip_is_its_own_learn_or_the_learn_due_behind_another_cause()
    {
        var learn = GateLearn();
        Assert.Equal("burrow", GateScrollRule.GateOf(learn, null));
        Assert.Equal("burrow", GateScrollRule.GateOf(Taper, learn.Learn)); // a taper trip with the gate's scroll due behind it
        Assert.Null(GateScrollRule.GateOf(Taper, null));
        Assert.Null(GateScrollRule.GateOf(LogisticsVerdict.AllWell, learn.Learn)); // no trip, no gate
        Assert.Null(GateScrollRule.GateOf(learn with { Learn = learn.Learn! with { Gate = null } }, null)); // a plan's scroll no gate wants
    }

    [Theory]
    [InlineData(true, "burrow", true)]
    [InlineData(false, "burrow", false)]
    [InlineData(true, null, false)]
    [InlineData(false, null, false)]
    public void A_gates_scroll_goes_before_the_stint_and_the_bots_hour_while_the_option_is_on(bool on, string? gate, bool goes)
    {
        Assert.Equal(goes, GateScrollRule.Unholds(on, gate, out var why));
        Assert.Contains(goes ? GateScrollRule.Token : gate is null ? "no gate" : "=off", why, StringComparison.Ordinal);
    }

    /// <summary>
    /// Whether the way out asks the counters. The held-for-coin rows are m6r7 (2026-12-08 UTC): after a move-on's restart, the audit at 03:59:01 held Prismatic Taper 25&lt;130 for the purse; the sale at home at
    /// 04:07:53 earned 61,829, and the way out at 04:10:01 asked nothing (no fight since the restart, no gate due), so the counters called the taper trip on her arrival at Tusker Lodge (04:12:20): 902 s.
    /// </summary>
    [Theory]
    [InlineData(true, null, true, false, false, true)] // a fight since the last trip: the way out asks
    [InlineData(false, null, true, false, false, true)]
    [InlineData(true, null, false, false, false, false)] // no fight, nothing held for coin, no gate: nothing is asked
    [InlineData(true, null, false, true, false, true)] // the audit held a line for the purse: asked again, a sale may have paid it
    [InlineData(false, null, false, true, false, true)] // the gate option has no say in it
    [InlineData(true, "burrow", false, true, true, true)] // held for coin outranks the gate's once-a-level
    [InlineData(true, "burrow", false, false, false, true)] // no fight, a gate's scroll due: bought before she leaves
    [InlineData(true, "burrow", false, false, true, false)] // the way out made that trip at this level already: once
    [InlineData(false, "burrow", false, false, false, false)] // the option off
    public void The_way_out_asks_the_counters_after_a_fight_a_line_held_for_coin_or_a_gates_scroll(bool on, string? gate, bool fightSince, bool heldForCoin, bool asked, bool trip)
    {
        Assert.Equal(trip, GateScrollRule.AtWayOut(on, gate, fightSince, heldForCoin, asked, out var why));
        if (heldForCoin && !fightSince)
        {
            Assert.Contains("held a line for the purse", why, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(true, "gate-held:burrow", true)]
    [InlineData(false, "gate-held:burrow", false)]
    [InlineData(true, "band", false)] // the band holds her: nothing at home changes it
    [InlineData(true, "vitae-held:burrow", false)]
    [InlineData(true, null, false)] // the first read moved her, or none was made
    public void The_trip_reads_the_rung_again_after_the_pass_only_when_a_gate_held_the_first_read(bool on, string? first, bool again) =>
        Assert.Equal(again, GateScrollRule.ReadAgainAfterPass(on, first, out _));

    /// <summary>
    /// The rung read at level 14 on the Redoubt, with the book holding both armour lines at IV and every other burrow line up at VII; her two armour lines up at <paramref name="ownUp"/>. No plan War Magic is given, so no rung
    /// is taken ahead of its band (<see cref="RungOwner.Ahead"/>): the burrow gate alone decides, as it did in both live reads.
    /// </summary>
    private static RungChoice ReadAtHome(int ownUp) =>
        RungOwner.Decide(L, new RungAsk(14, null, Climber(14, itemRanks: 121), static (line, level) => Own.Contains(line) ? level <= 4 : level <= 7, new RungBuffRead(line => Own.Contains(line) ? ownUp : 7, _ => 7))
        {
            RunGround = "holtburg-redoubt",
        });

    /// <summary>
    /// The 05:22 to 05:59 sequence's decisions, with the option off (the live run) and on. Off reproduces the log: no trip from the way out, the learn trip held by the bot's hour, one read at home, the way back walked.
    /// On: the trip from home before the way out, no hold in the field, and the read after the pass sends her to Tusker Retreat from town.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_redoubt_sequence_buys_the_gates_scrolls_at_the_first_stop_and_moves_her_from_town(bool on)
    {
        var learn = GateLearn();
        var gate = GateScrollRule.GateOf(learn, null);

        // 05:22:04, at the lifestone after a quest: no fight since the last trip.
        var wayOutTrip = GateScrollRule.AtWayOut(on, gate, fightSinceTrip: false, heldForCoin: false, askedAtThisLevel: false, out _);

        // 05:25:06, in the Redoubt: the bot's trip 50.0 min away holds a learn trip; the gate's rule lets it go.
        var botHourHolds = TripHourRule.Holds(LogisticsCause.Learn, TripUnder + (50.0 * 60), TripUnder, 0, 0, 0, 0, out var hourWhy);
        Assert.True(botHourHolds); // the hold the log names (14074)
        Assert.Contains("50.0 min", hourWhy, StringComparison.Ordinal);
        var held = botHourHolds && !GateScrollRule.Unholds(on, gate, out _);

        // 05:53:56, home after the buys: the gate's armour lines learned and not yet cast.
        var first = ReadAtHome(ownUp: 0);
        Assert.Equal("gate-held:burrow", first.Reason);
        Assert.Contains(first.Gates, g => g.Gate.Rung == "burrow" && g.Conditions.Any(c => c is { Name: "Impenetrability up", Met: false }));

        // 05:54:04 to 05:55:46, her pass beside the bot cast both at IV; the read after it, when made.
        var again = GateScrollRule.ReadAgainAfterPass(on, first.Reason, out _);
        var afterPass = ReadAtHome(ownUp: 4);
        Assert.Equal("gate-open:burrow", afterPass.Reason); // what the cycle's check read in the Redoubt at 05:58:44 (26449)
        Assert.Equal((LadderStepKind.Moved, "burrow", "tusker-retreat"), (afterPass.Decision.Kind, afterPass.Decision.Rung?.Key, afterPass.Decision.Rung?.GroundKey));
        var movesFromTown = again && afterPass.Decision.Kind == LadderStepKind.Moved;

        Assert.Equal((on, !on, on, on), (wayOutTrip, held, again, movesFromTown));
    }

    [Fact]
    public void The_option_is_on_by_default_and_off_by_its_word()
    {
        static AutopilotOptions Parse(params string[] args) => AutopilotOptions.FromArguments(CommandLineArgument.ParseAll(args));

        Assert.True(new AutopilotOptions().GateScrollsFirst);
        Assert.True(Parse().GateScrollsFirst);
        Assert.False(Parse(GateScrollRule.Option + "=off").GateScrollsFirst);
        Assert.Contains(" gate_scrolls_first=off", Parse(GateScrollRule.Option + "=off").ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("gate_scrolls_first", Parse().ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Each_new_move_has_its_player_sentence_and_no_jargon()
    {
        string[] lines =
        [
            AutopilotPlain.GateSpellsNow("Tusker Retreat"),
            AutopilotPlain.GateSpellsBeforeLeaving("Tusker Retreat"),
            AutopilotPlain.OpenedInTown("Tusker Retreat"),
        ];

        foreach (var line in lines)
        {
            Assert.Contains("Tusker Retreat", line, StringComparison.Ordinal);
            Assert.True(AutopilotPlain.Jargon(line) is null, $"jargon '{AutopilotPlain.Jargon(line)}' in: {line}");
        }
    }
}
