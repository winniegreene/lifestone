using System.Text.Json.Nodes;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Tests.Session.Quests;

/// <summary>
/// The quest hold's cash condition (<see cref="QuestHoldCashRule"/>, <see cref="GateCashRead"/>; docs/session.md section 80): the read of the next rung's focus and gate scrolls against the purse and the loot's payout, the hold's
/// decision (experience short, cash short, both met, option off, pack full) through two quests with a hold, and the HUD's sentences. Pure: no state, no server, no dats.
/// </summary>
public sealed class QuestHoldCashTests
{
    private static readonly IReadOnlyList<ulong> Table = [0, 0, 1000, 3000, 6000, 10000, 15000, 21000, 28000, 36000, 45000];

    private static HuntingGround Home => GroundCatalog.Get("holtburg-redoubt");

    private static Quest Worcer() => QuestCatalog.Get("worcer-heirlooms") with { Experience = new QuestExperience(5000, QuestExperienceKind.Fixed, null, null, "test") };

    private static Quest Pathwarden()
    {
        var file = JsonNode.Parse(QuestCatalog.ResourceText("pathwarden.json")!)!.AsObject();
        file["ladder"] = new JsonObject { ["from_level"] = 5, ["before_level"] = 10, ["once"] = true };
        file["experience"] = new JsonObject { ["amount"] = 5000, ["kind"] = "fixed", ["max"] = null, ["percent"] = null, ["source"] = "test" };
        file["hunt"] = new JsonObject { ["landblock"] = "0x0163", ["hold_before_step"] = 2, ["idle_seconds"] = 300, ["source"] = "test" };
        return QuestCatalog.Parse("pathwarden.json", file.ToJsonString());
    }

    private static GateCashRead? Cash(long purse, long payout, Func<uint, bool>? knows = null, Func<uint, int?>? priceOf = null, bool focus = true) =>
        GateCashRead.Of(LadderLoader.WarMage, 10, ScrivenerCatalog.Default, knows ?? (_ => false), null, priceOf ?? (w => Home.PriceOf(w)), focus ? ("Foci of Artifice", 25_000) : null, purse, payout, out _);

    [Fact]
    public void The_read_names_the_rung_that_holds_the_quests_before_level_and_prices_its_gate_from_the_home_vendors()
    {
        var read = Cash(1000, 0)!.Value;
        Assert.Equal("burrow", read.Rung);
        Assert.Equal("Tusker Retreat", read.RungName);
        Assert.NotEmpty(read.Lines); // a fresh book lacks the gate's scrolls
        Assert.True(read.Scrolls > 0);
        Assert.Equal(25_000 + read.Scrolls, read.Wanted);
        Assert.Equal(read.Wanted - 1000, read.Short);
        Assert.Equal("the Foci of Artifice and the Tusker Retreat's spells", read.For);

        var held = Cash(1000, 0, knows: _ => true)!.Value; // every spell held: no scroll is asked
        Assert.Equal((0L, 25_000L, "the Foci of Artifice"), (held.Scrolls, held.Wanted, held.For));
        Assert.Equal(0, Cash(1000, 0, knows: _ => true, focus: false)!.Value.Wanted);
    }

    [Fact]
    public void The_purse_and_the_loots_payout_pay_the_way_in_together()
    {
        var wanted = Cash(0, 0)!.Value.Wanted;
        Assert.True(Cash(wanted - 1, 0)!.Value.Holds);
        Assert.False(Cash(wanted, 0)!.Value.Holds);
        Assert.False(Cash(wanted - 700, 700)!.Value.Holds);
        Assert.Equal(1, Cash(wanted - 700, 699)!.Value.Short);
    }

    /// <summary>A number in the settings file is read against the purse and the payout alone (<see cref="GateCashRead.Fixed"/>): the gate's own sums do not enter.</summary>
    [Theory]
    [InlineData(35_000, 0, 0, 35_000, true)]
    [InlineData(35_000, 30_000, 4_999, 1, true)]
    [InlineData(35_000, 30_000, 5_000, 0, false)]
    [InlineData(35_000, 40_000, 0, 0, false)]
    public void A_sum_of_pyreals_holds_until_the_purse_and_the_payout_reach_it(long sum, long purse, long payout, long shortBy, bool holds)
    {
        var read = GateCashRead.Fixed(sum, purse, payout);
        Assert.Equal((shortBy, holds, sum), (read.Short, read.Holds, read.Wanted));
        Assert.Equal($"the {sum:N0} she saves before leaving", read.For);
        Assert.Equal(holds ? QuestHoldReason.Cash : QuestHoldReason.None, QuestHoldCashRule.Reason(true, new QuestHoldRead(100, 0, 10, 100), read, false));
        Assert.Equal(new QuestCashWant(sum), OwnerFigures.Of(AutopilotSettingsFile.Parse($"[QuestCash]\nworcer-heirlooms = {sum}").Settings).CashOf("worcer-heirlooms"));
        Assert.True(AutopilotPlain.Jargon(AutopilotPlain.QuestHoldWhy(new QuestHoldNow("Holtburg Redoubt", "Worcer's Missing Heirlooms", 10, 0, Math.Max(1, shortBy), read.For))) is null);
        Assert.Contains($"short of the {sum:N0} she saves before leaving.", AutopilotPlain.QuestHoldWhy(new QuestHoldNow("Holtburg Redoubt", "Worcer's Missing Heirlooms", 10, 0, 6500, read.For)), StringComparison.Ordinal);
    }

    [Fact]
    public void The_quote_counts_a_travel_scroll_once_and_reserves_the_missing_tapers()
    {
        var catalog = ScrivenerCatalog.Default;
        var tie = Assert.Single(catalog.LineSpells("Lifestone Tie"));
        var gate = Cash(28740, 0)!.Value;
        var quote = GateCashRead.Of(LadderLoader.WarMage, 10, catalog, _ => false, null, w => Home.PriceOf(w),
            ("Foci of Artifice", gate.FocusPrice), 28740, 0, out _, [tie, tie])!.Value;
        Assert.Equal(gate.Scrolls + 1000, quote.Scrolls);

        var line = Home.Supplies.StockOf(GearKit.PrismaticTaperWcid)!;
        var buy = new ResupplyBuy(line, Home.VendorSelling(line.Wcid)!, 100, 152);
        var funded = quote with { Supplies = ResupplyPlanner.Price([buy]) };
        Assert.Equal(4560, funded.Supplies);
        Assert.Equal(quote.Wanted + 4560, funded.Wanted);
        Assert.True((funded with { Purse = funded.Wanted - 1 }).Holds);
        Assert.False((funded with { Purse = funded.Wanted - 1, Payout = 1 }).Holds);
    }

    [Fact]
    public void A_scroll_no_vendor_prices_is_no_read_and_says_so_by_name()
    {
        var read = GateCashRead.Of(LadderLoader.WarMage, 10, ScrivenerCatalog.Default, _ => false, null, _ => null, null, 0, 0, out var why);
        Assert.Null(read);
        Assert.StartsWith("TODO(quest-hold-cash-price)", why, StringComparison.Ordinal);
        Assert.Null(GateCashRead.Of(LadderLoader.WarMage, 500, ScrivenerCatalog.Default, _ => false, null, _ => 1, null, 0, 0, out why)); // no rung holds level 500
        Assert.StartsWith("TODO(quest-hold-cash-rung)", why, StringComparison.Ordinal);
    }

    public static TheoryData<string, bool, long, long, bool, QuestHoldReason> Decisions => new()
    {
        // quest, option on, experience short, cash short, pack full, reason
        { "worcer-heirlooms", true, 500, 700, false, QuestHoldReason.Experience },
        { "worcer-heirlooms", true, 0, 700, false, QuestHoldReason.Cash },
        { "worcer-heirlooms", true, 0, 0, false, QuestHoldReason.None },
        { "worcer-heirlooms", false, 0, 700, false, QuestHoldReason.None },
        { "worcer-heirlooms", true, 0, 700, true, QuestHoldReason.None },
        { "worcer-heirlooms", true, 500, 700, true, QuestHoldReason.Experience },
        { "pathwarden-hold", true, 500, 700, false, QuestHoldReason.Experience },
        { "pathwarden-hold", true, 0, 700, false, QuestHoldReason.Cash },
        { "pathwarden-hold", true, 0, 0, false, QuestHoldReason.None },
        { "pathwarden-hold", false, 0, 700, false, QuestHoldReason.None },
        { "pathwarden-hold", true, 0, 700, true, QuestHoldReason.None },
    };

    [Theory]
    [MemberData(nameof(Decisions))]
    public void The_hold_lasts_while_experience_or_cash_is_short_through_any_quest_with_a_hold(string key, bool on, long xpShort, long cashShort, bool packFull, QuestHoldReason expected)
    {
        var quest = key == "worcer-heirlooms" ? Worcer() : Pathwarden();
        var experience = (long)Table[10] - 5000 - xpShort; // the hand-in awards 5,000
        var xp = QuestHoldRead.Of(quest, Table, experience, 9, out var why)!.Value;
        Assert.Equal(string.Empty, why);
        Assert.Equal(xpShort, xp.Short);
        var wanted = Cash(0, 0)!.Value.Wanted;
        var cash = Cash(wanted - cashShort, 0);
        Assert.Equal(cashShort, cash!.Value.Short);
        Assert.Equal(expected, QuestHoldCashRule.Reason(on, xp, cash, packFull));
        Assert.Equal(xpShort > 0 ? QuestHoldReason.Experience : QuestHoldReason.None, QuestHoldCashRule.Reason(on, xp, null, packFull)); // no cash read: the experience alone
    }

    [Fact]
    public void The_hud_says_the_cash_reason_in_a_players_words_with_the_live_numbers()
    {
        var hold = new QuestHoldNow("Holtburg Redoubt", "Worcer's Missing Heirlooms", 10, 0, 6500, "the Foci of Artifice and the Tusker Retreat's spells");
        Assert.Equal("Hunting Holtburg Redoubt for loot: 6,500 pyreals short of the Foci of Artifice and the Tusker Retreat's spells.", AutopilotPlain.QuestHoldWhy(hold));
        Assert.Equal("Stayed to hunt Holtburg Redoubt for loot: 6,500 pyreals short of the Foci of Artifice and the Tusker Retreat's spells.", AutopilotPlain.QuestHoldStory(hold));
        Assert.Contains("experience", AutopilotPlain.QuestHoldWhy(hold with { Short = 100 }), StringComparison.Ordinal); // the experience comes first
        var over = AutopilotPlain.QuestHoldOver("Holtburg Redoubt", "Worcer's Missing Heirlooms", 10, 0, 1200, "the Foci of Artifice");
        Assert.Equal("Left Holtburg Redoubt to hand in Worcer's Missing Heirlooms: nothing more to hunt there, 1,200 pyreals still short of the Foci of Artifice.", over);
        foreach (var text in new[] { AutopilotPlain.QuestHoldWhy(hold), AutopilotPlain.QuestHoldStory(hold), over })
        {
            Assert.True(AutopilotPlain.Jargon(text) is null, $"jargon '{AutopilotPlain.Jargon(text)}' in: {text}");
        }
    }
}
