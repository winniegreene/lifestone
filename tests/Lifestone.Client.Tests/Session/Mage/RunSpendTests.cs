using System.Collections.Immutable;
using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Tests;
using Lifestone.Net.Messages;
using Xunit.Abstractions;
using LootContext = Lifestone.Client.Session.Fighter.LootContext;
using Server = Lifestone.Client.Tests.Session.Mage.XpSpendRuleTests.Server;
using View = Lifestone.Client.Tests.Session.Mage.XpSpendRuleTests.View;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The run-speed rule (<see cref="RunSpend"/>). What this proves, on the scripted ACE of <see cref="XpSpendRuleTests"/> over <see cref="LoreSpendTests"/>' rising table (a rank costs k x (2i + 1): attributes 20, trained skills 15,
/// specialised 10): a sheet like hers buys Run and Quickness first, each raise named, before the shares; a sheet where the magic skills pay more buys none; Quickness stops at its 10% cap; no rank is bought past the run-rate cap at Run 800;
/// with less than an hour of her record a named TODO is logged as a warning and no share is typed in; a rank's saving is the walking left at the rate before it, so the steps add up and a decision kept over raise-cap calls, then made again
/// at the next spend, stops at one line; the magic side counts a part of a rank pro rata; a worn cantrip stacks on the standing line.
/// <para>The sheet is Qwinnie's of 2026-11-22 in ranks (a read-only SELECT of ace_shard: War and Life Magic 178 specialised, Creature 145, Item 144, Mana Conversion 133, Focus 128, Self 127, Run 5, Quickness 0), with the wear pick's terms of
/// her live log (sprint run 15: Ilservian's Flame, base mana 35, power 300, against Magic Defense 275). The buff bot's stop applies unless a test says otherwise.</para>
/// </summary>
public sealed class RunSpendTests(ITestOutputHelper output)
{
    private const MageStatKind A = MageStatKind.Attribute, V = MageStatKind.Vital, S = MageStatKind.Skill;
    private const uint Fire = 0x10;
    private const long Pool = 100_000;
    private const int Burden = 19_159;
    private const double Rate = 6_291_994; // sprint run 15's [ladder] at=done xp_per_h
    private const string RateWhy = "the test's rate";
    private static readonly XpTableData Table = LoreSpendTests.Table;
    private static Ladder L => LadderLoader.WarMage;

    /// <summary>Her ranks, as the shard holds them (<see cref="RunSpendTests"/>' remarks); every other stat of the plan at 0.</summary>
    private static int HerRanks(StatTarget t) => (t.Kind, t.Id) switch
    {
        (S, MageTemplate.WarMagic) or (S, MageTemplate.LifeMagic) => 178,
        (S, MageTemplate.CreatureEnchantment) => 145,
        (S, MageTemplate.ItemEnchantment) => 144,
        (S, MageTemplate.ManaConversion) => 133,
        (S, MageTemplate.Run) or (S, MageTemplate.Jump) => 5,
        (A, MageTemplate.Focus) => 128,
        (A, MageTemplate.Self) => 127,
        (A, MageTemplate.Strength) => 129,
        (A, MageTemplate.Endurance) => 121,
        (V, MageTemplate.MaxHealth) => 126,
        (V, MageTemplate.MaxStamina) => 125,
        (V, MageTemplate.MaxMana) => 135,
        _ => 0,
    };

    /// <summary>A sheet like hers on the rising table, with <paramref name="ranks"/> over her ranks, <paramref name="pool"/> unassigned and <paramref name="worn"/> lasting on her.</summary>
    internal static (ActionHarness H, Server Server) Sheet(Func<StatTarget, int?>? ranks = null, long pool = Pool, params EnchantmentDesc[] worn)
    {
        var h = new ActionHarness();
        h.Present();
        int Ranks(StatTarget t) => ranks?.Invoke(t) ?? HerRanks(t);
        ulong spent = 0;
        foreach (var t in MageSpendingPlanner.Compute(Table, 1).Targets.Where(t => !(t.Kind == S && t.Id == MageTemplate.MeleeDefense)))
        {
            spent += (t.Kind == S && t.Id is MageTemplate.WarMagic or MageTemplate.LifeMagic ? Table.SpecializedSkillXpList : t.XpList(Table))[Ranks(t)];
        }

        var server = new Server(
            h,
            spent + (ulong)pool,
            pool,
            start: t => (Ranks(t), t.Kind == S && t.Id == MageTemplate.MeleeDefense),
            ints: new Dictionary<uint, int> { [PlayerQualities.LevelProperty] = 74, [PlayerInventory.EncumbranceProperty] = Burden },
            table: Table,
            classOf: t => t.Kind == S && t.Id == MageTemplate.MeleeDefense ? 1u : t.Id is MageTemplate.WarMagic or MageTemplate.LifeMagic ? 3u : 2u,
            attributeStart: MageTemplate.CreationValue);
        h.State.Self.Qualities.Enchantments = [.. worn];
        return (h, server);
    }

    internal static EnchantmentDesc Worn(ushort spell, uint type, uint key, float value) => new(spell, 1, spell, 0, 300, 0, -1, 0, 0, 0, 0, type, key, value, 0, EnchantmentBucket.Additive);

    private static WearTerms Terms() => new(L.WearScore, new CasterTerms(L.CasterScore, new CasterBolt("Ilservian's Flame", 35, 300), CasterAuras.None), 275, null, ArmourLines.None);

    private static SelfEquipJudge Judge() => new SelfEquipJudge([], Fire, id => CantripRows.Of(id)?.Name, null).WithWear(Terms());

    private static double Load(ActionHarness h) => (double)Burden / LootContext.CapacityOf(h.State, buffed: true);

    private static double StandingRate(ActionHarness h, bool bot = true)
    {
        var q = h.State.Self.Qualities;
        return StandingRun.Rate(Load(h), StandingRun.Skill(q, StandingBuffs.Over(q, bot, _ => false, out _), 0, 0)!.Value);
    }

    /// <summary>A record where she walked <paramref name="share"/> of her time at <paramref name="rate"/>.</summary>
    private static WalkRecord Record(double share, double rate) => new(share, share * rate);

    private static RunSpendFacts Facts(WalkRecord? walk, bool bot = true) =>
        new(walk, walk is { } w ? string.Create(CultureInfo.InvariantCulture, $"the test's share {100 * w.Share:0.0}%") : "TODO(m6-run-walk-unmeasured): the test measured none", Rate, RateWhy, Judge(), bot, _ => false);

    private RunSpendDecision Decide(ActionHarness h, RunSpendFacts facts, long pool = Pool, long quicknessHere = 0)
    {
        var decision = RunSpend.Decide(Table, h.State.Self.Qualities, facts, Burden, LootContext.CapacityOf(h.State, buffed: true), pool, 0, L.StatCap, pool, quicknessHere);
        output.WriteLine(decision.Line);
        return decision;
    }

    public static TheoryData<string, double?, int?, int?, int?, int?, string> Rows => new()
    {
        // name, walking share at her standing rate, War ranks, Quickness ranks, Run ranks, what is bought (1 both, 2 Run alone, null none), a fragment of the line
        { "her sheet: a rank saves more of her hour than the magic skills' share of its price", 0.256, null, null, null, 1, "buy first: walking 25.6% of her time" },
        { "she hardly walks: the magic skills pay more", 0.0005, null, null, null, null, ": it does not pay: no rank is bought" },
        { "her War Magic lands seldom: a War rank is worth more of her hour", 0.256, 40, null, null, null, ": it does not pay: no rank is bought" },
        { "Quickness at its 10% cap: Run alone is bought", 0.6, null, 140, null, 2, "Quickness 140 -> 141 is held: its cost would be 397,620, over its 10% of the " },
        { "Run at the run-rate cap: nothing more is bought", 0.256, null, 390, 330, null, "is at the run-rate cap (ACE runs every skill from 800 at 18 / 4)" },
        { "less than an hour of her record: a named TODO, no typed share", null, null, null, null, null, "walking share: TODO(m6-run-walk-unmeasured)" },
    };

    [Theory]
    [MemberData(nameof(Rows))]
    public void The_rule_buys_Run_and_Quickness_only_while_a_rank_saves_more_of_her_hour_than_the_magic_skills_would(string name, double? share, int? war, int? quickness, int? run, int? bought, string fragment)
    {
        output.WriteLine(name);
        var (h, _) = Sheet(t => (t.Kind, t.Id) switch
        {
            (S, MageTemplate.WarMagic) => war,
            (A, MageTemplate.Quickness) => quickness,
            (S, MageTemplate.Run) => run,
            _ => null,
        });
        var decision = Decide(h, Facts(share is { } s ? Record(s, StandingRate(h)) : null));
        Assert.Contains(fragment, decision.Line, StringComparison.Ordinal);
        Assert.Equal(share is null, decision.Loud);
        var runTo = decision.Targets.FirstOrDefault(t => t.Kind == S && t.Id == MageTemplate.Run)?.Ranks;
        var quickTo = decision.Targets.FirstOrDefault(t => t.Kind == A && t.Id == MageTemplate.Quickness)?.Ranks;
        switch (bought)
        {
            case null:
                Assert.Empty(decision.Targets);
                Assert.Equal(0, decision.Cost);
                break;
            case 1:
                Assert.True(runTo > 5 && quickTo > 0, decision.Line); // both: the better point for its price first, rank by rank
                break;
            default:
                Assert.True(runTo > (run ?? 5), decision.Line);
                Assert.Null(quickTo); // held at its cap
                break;
        }

        if (decision.Targets.Count > 0)
        {
            // Every number the owner asked for is on the one line: the share and its source, the rate now and after, the minutes an hour, the experience an hour, the magic skills' figure.
            Assert.Contains(string.Create(CultureInfo.InvariantCulture, $"(the test's share {100 * share!.Value:0.0}%)"), decision.Line, StringComparison.Ordinal);
            Assert.Matches(@"run rate \d\.\d{4}", decision.Line);
            Assert.Matches(@"rate \d\.\d{4} -> \d\.\d{4}, saves \d+\.\d+ min an hour", decision.Line);
            Assert.Matches(@"[\d,]+ an hour", decision.Line);
            Assert.Contains("on her magic skills: ", decision.Line, StringComparison.Ordinal);
            var cost = decision.Targets.Sum(t => (long)t.XpList(Table)[t.Ranks] - (t.Kind == S ? 15L * 25 : 0));
            Assert.Equal(cost, decision.Cost); // the ranks' own prices on the table, from what she has spent (Run 5 ranks: 15 x 25)
            Assert.True(decision.Cost <= Pool);
        }
    }

    [Fact]
    public void The_run_rate_is_aces_with_its_cap_at_800_and_the_standing_skill_stacks_a_worn_cantrip_on_the_strongest_line()
    {
        Assert.Equal(4.5, StandingRun.Rate(0, 800));
        Assert.Equal(4.5, StandingRun.Rate(0, 1_200)); // ACE: from 800 up (MovementSystem.cs:24-25 @95ef426d)
        Assert.Equal((799.0 / 999 * 11 + 4) / 4, StandingRun.Rate(0, 799), 6);
        Assert.Equal((0.5 * (100.0 / 300 * 11) + 4) / 4, StandingRun.Rate(1.5, 100), 6); // at 150% the load modifier halves the skill's part

        int Standing(bool bot, Func<uint, bool> knows, params EnchantmentDesc[] worn)
        {
            var q = Sheet(worn: worn).H.State.Self.Qualities;
            var standing = StandingBuffs.Over(q, bot, knows, out var why);
            output.WriteLine(why);
            return StandingRun.Skill(q, standing, 0, 0)!.Value;
        }

        // Quickness 10 + 40 (Ogfoot over Hastening) over 1, Run 5 ranks, Sprint +40 (Saladur's Boon): 95. With no bot and no line in her book: 15.
        Assert.Equal(95, Standing(true, _ => false));
        Assert.Equal(15, Standing(false, _ => false));
        Assert.Equal(10 + 35 + 5 + 45, Standing(false, id => id is 1402 or 4616)); // her own book: Quickness Self VI 35, the Incantation of Sprint Self 45
        // A worn Major Sprint (2529, +15 Run) and Major Quickness (2575, +15) are cantrips of their own categories: they stack on the bot's lines (ace_world.spell rows).
        Assert.Equal(95 + 15 + 15, Standing(true, _ => false, Worn(2529, 0x9010, MageTemplate.Run, 15), Worn(2575, 0x9001, MageTemplate.Quickness, 15)));
        // A worn Sprint Self VI (987, +35) is the bot's own line: the stronger of the two stands, not both.
        Assert.Equal(95, Standing(true, _ => false, Worn(987, 0x9010, MageTemplate.Run, 35)));
        Assert.Equal(15 + 35, Standing(false, _ => false, Worn(987, 0x9010, MageTemplate.Run, 35)));

        var q = Sheet().H.State.Self.Qualities;
        var set = StandingBuffs.Over(q, true, _ => false, out _);
        Assert.Equal(97, StandingRun.Skill(q, set, 1, 1)); // a rank of each is a point of Run each
    }

    [Fact]
    public void A_ranks_saving_is_the_walking_left_at_the_rate_before_it_and_the_steps_add_up()
    {
        // At 2.0 she walks a rate-weighted 0.25 of her hour in 0.25 / 2.0 = 12.5% of it; from 2.0 to 2.5 that falls to 10%: 2.5% of her hour saved.
        Assert.Equal(2.5, RunSpend.Saved(0.25, 2.0, 2.5), 12);
        var (r0, r1, r2, rated) = (1.9167, 2.2, 2.6609, 0.256 * 1.9167);
        // The second rank shortens the walking the first left (rate0 / rate1 of it), not the walking measured.
        Assert.Equal(100 * (rated / r0) * (r0 / r1) * (1 - (r1 / r2)), RunSpend.Saved(rated, r1, r2), 12);
        Assert.Equal(RunSpend.Saved(rated, r0, r2), RunSpend.Saved(rated, r0, r1) + RunSpend.Saved(rated, r1, r2), 12);
        Assert.Equal(100 * 0.256 * (1 - (r0 / r2)), RunSpend.Saved(rated, r0, r2), 12); // w x (1 - rate0 / rate_final)

        // A decision's total is the same sum.
        var (h, _) = Sheet();
        var decision = Decide(h, Facts(Record(0.256, StandingRate(h))));
        var standing = StandingBuffs.Over(h.State.Self.Qualities, true, _ => false, out _);
        var quick = decision.Targets.Single(t => t.Kind == A).Ranks;
        var run = decision.Targets.Single(t => t.Kind == S).Ranks;
        var after = StandingRun.Rate(Load(h), StandingRun.Skill(h.State.Self.Qualities, standing, quick, run - 5)!.Value);
        var saved = RunSpend.Saved(0.256 * StandingRate(h), StandingRate(h), after);
        Assert.Contains(string.Create(CultureInfo.InvariantCulture, $"saves {0.6 * saved:0.00} min an hour ({saved:0.000}% of her hour"), decision.Line, StringComparison.Ordinal);
    }

    [Fact]
    public void The_walking_share_is_read_from_an_hour_of_her_record_and_the_open_cycle_only_once_it_holds_one()
    {
        Assert.Null(RunSpend.MeasuredWalk(30, 57, 40, 360, 684, 480, out var why)); // 40 s closed and 8 min open would read 75%
        Assert.Contains("under the 3600 s a walking share is read from (RunSpend.MinWindowSeconds)", why, StringComparison.Ordinal);
        Assert.Null(RunSpend.MeasuredWalk(900, 1_710, 3_000, 800, 1_520, 3_599, out _)); // the open cycle short of an hour is left out, and 3,000 s is short too
        var closed = RunSpend.MeasuredWalk(900, 1_710, 3_600, 800, 1_520, 1_000, out why);
        Assert.Equal(new WalkRecord(0.25, 1_710.0 / 3_600), closed);
        Assert.StartsWith("her record: 900 s walked in 3600 s (25.0%), at a mean rate of 1.9000", why, StringComparison.Ordinal);
        Assert.Equal(new WalkRecord(830.0 / 3_640, 1_577.0 / 3_640), RunSpend.MeasuredWalk(30, 57, 40, 800, 1_520, 3_600, out why)); // an open cycle of an hour counts
        Assert.Contains("the open cycle's among them", why, StringComparison.Ordinal);
        Assert.Equal(new WalkRecord(6_549.0 / 25_594, 6_549.0 * 1.9167 / 25_594), RunSpend.MeasuredWalk(6_549, 6_549 * 1.9167, 25_594, 0, 0, 0, out _)); // sprint run 15's done line, at her standing rate
    }

    [Fact]
    public void The_magic_skills_count_a_part_of_a_rank_pro_rata_across_mana_conversions_rounding()
    {
        // War Magic far past the bolt's power and the target's Magic Defense: her bolts land, and Mana Conversion is the magic skill a part of a rank buys most of.
        var (h, _) = Sheet(t => t.Kind == S && t.Id == MageTemplate.WarMagic ? 300 : null);
        var q = h.State.Self.Qualities;
        var context = Judge().Context(new QualitiesSkills(q, StandingBuffs.Over(q, true, _ => false, out _)));
        var mana = Table.TrainedSkillXpList[134] - Table.TrainedSkillXpList[133]; // Mana Conversion 133 -> 134
        Assert.Equal(0, WearScore.SkillPoints(MageTemplate.ManaConversion, 0.4, context, Terms()).Value); // the cost a cast rounds the skill: 0.4 of a point reads nothing
        var (quarter, why) = LoreSpend.MagicSkillsWorth(Table, q, mana / 4, context, Terms(), wholeRanks: false);
        var (half, _) = LoreSpend.MagicSkillsWorth(Table, q, 2 * (mana / 4), context, Terms(), wholeRanks: false);
        output.WriteLine(why);
        Assert.StartsWith(string.Create(CultureInfo.InvariantCulture, $"{(double)(mana / 4) / mana:0.#####} rank(s) of Mana Conversion at 133"), why, StringComparison.Ordinal);
        Assert.True(quarter > 0, why);
        Assert.Equal(2 * quarter, half, 12); // pro rata: half a rank is worth twice a quarter, no cliff at the half point
        Assert.Equal(0, LoreSpend.MagicSkillsWorth(Table, q, mana / 2, context, Terms(), wholeRanks: true).Gain); // the Arcane Lore rule weighs whole ranks, as before
    }

    [Fact]
    public void A_decision_kept_over_raise_cap_calls_and_made_again_at_the_next_spend_stops_at_one_line()
    {
        var (h, server) = Sheet();
        var facts = Facts(Record(0.256, StandingRate(h)));
        var rule = new XpSpendRule(Table, h.R.Log, maxRaises: 5, maxSeconds: 100_000, followLevel: true, healthLadder: L, runFacts: () => facts);
        var decisions = new List<RunSpendDecision>();
        do
        {
            rule.Begin(new View(h));
            decisions.Add(rule.RunDecision!);
            XpSpendRuleTests.Frames(h, server, rule.Tick);
        }
        while (rule.End == XpSpendEnd.RaiseCap && decisions.Count < 200);

        var first = decisions[0];
        output.WriteLine($"{decisions.Count} calls; {first.Line}");
        Assert.True(decisions.Count > 4, "the raise cap split the allocation"); // twenty ranks of the rule at five raises a call
        Assert.All(decisions, d => Assert.Same(first, d));
        Assert.Equal(decisions.Count - 1, h.Log.Lines.Count(l => l.Contains("xp: run: this allocation's decision goes on: buy first:", StringComparison.Ordinal)));
        Assert.All(first.Targets, t => Assert.Equal((uint)t.Ranks, server.RanksOf(t.Kind, t.Id)));

        // The next spend, from where the decision left her (her magic as it was) and the same record, buys nothing and stops at the same line.
        var bought = first.Targets.ToDictionary(t => (t.Kind, t.Id), t => t.Ranks);
        var (next, _) = Sheet(t => bought.TryGetValue((t.Kind, t.Id), out var r) ? r : null, pool: 10_000);
        var again = Decide(next, facts, pool: 10_000);
        Assert.Empty(again.Targets);
        Assert.Equal(first.Stop, again.Stop);
        Assert.EndsWith(": it does not pay", first.Stop, StringComparison.Ordinal);
    }

    [Fact]
    public void The_spend_buys_the_rules_ranks_after_the_floors_and_before_the_shares_each_named_and_says_so_loudly_when_nothing_is_measured()
    {
        var (h, server) = Sheet();
        var facts = Facts(Record(0.256, StandingRate(h)));
        var rule = new XpSpendRule(Table, h.R.Log, maxRaises: 100_000, maxSeconds: 100_000, followLevel: true, healthLadder: L, runFacts: () => facts);
        rule.Begin(new View(h));
        XpSpendRuleTests.Frames(h, server, rule.Tick);
        foreach (var line in h.Log.Lines.Where(l => l.Contains("xp: run:", StringComparison.Ordinal) || l.Contains("xp: raise", StringComparison.Ordinal)).Take(12))
        {
            output.WriteLine(line);
        }

        Assert.Null(rule.Failure);
        var decision = rule.RunDecision!;
        Assert.NotEmpty(decision.Targets);
        Assert.Single(h.Log.Lines, l => l.Contains("xp: run: buy first: walking 25.6% of her time", StringComparison.Ordinal));
        static bool Ours((MageStatKind Kind, uint Id, uint Xp) r) => (r.Kind, r.Id) is (S, MageTemplate.Run) or (A, MageTemplate.Quickness);
        var ours = server.Raised.Where(Ours).ToList();
        Assert.Equal(decision.Targets.Sum(t => t.Ranks - (t.Kind == S ? 5 : 0)), ours.Count);
        Assert.True(server.Raised.FindLastIndex(r => Ours(r)) < server.Raised.FindIndex(r => r.Kind == S && MageTemplate.ClimberSpendSkills.Contains(r.Id))); // every rank of the rule before any share's
        Assert.Equal(decision.Cost, ours.Sum(r => (long)r.Xp));
        Assert.All(decision.Targets, t => Assert.Equal((uint)t.Ranks, server.RanksOf(t.Kind, t.Id)));
        Assert.Equal(ours.Count, h.Log.Lines.Count(l => l.Contains("(the run-speed rule: walking 25.6% of her time, Run 95 -> ", StringComparison.Ordinal)));
        Assert.DoesNotContain(h.Log.Lines, l => l.Contains("xp: not on the list: Run", StringComparison.Ordinal) || l.Contains("xp: not on the list: Quickness", StringComparison.Ordinal));
        Assert.Contains(server.Raised, r => MageTemplate.ClimberSpendSkills.Contains(r.Id) && r.Kind == S); // the shares spend the rest

        // Nothing measured: one warning names the TODO, and neither stat is raised.
        var (h2, server2) = Sheet();
        var unmeasured = new XpSpendRule(Table, h2.R.Log, maxRaises: 100_000, maxSeconds: 100_000, followLevel: true, healthLadder: L, runFacts: () => Facts(null));
        unmeasured.Begin(new View(h2));
        XpSpendRuleTests.Frames(h2, server2, unmeasured.Tick);
        var loud = Assert.Single(h2.Log.Entries, e => e.Message.StartsWith("xp: run: walking share: TODO(m6-run-walk-unmeasured)", StringComparison.Ordinal));
        Assert.Equal(Lifestone.Client.Diagnostics.LogSeverity.Warning, loud.Severity);
        Assert.DoesNotContain(server2.Raised, r => (r.Kind, r.Id) is (S, MageTemplate.Run) or (A, MageTemplate.Quickness));
    }

    [Fact]
    public void What_she_spent_on_a_stat_no_share_splits_comes_off_the_total_the_shares_split()
    {
        var table = Table;
        const ulong Total = 4_000_000;
        var shares = MageTemplate.SharesFor(74, climber: true);
        var plain = MageSpendingPlanner.Compute(table, Total, [], shares, MageBuild.Traditional, cap: L.StatCap);
        var run = (ulong)table.TrainedSkillXpList[124]; // Run 124 ranks bought, and no rule's target this call
        var spent = new Dictionary<(MageStatKind Kind, uint Id), ulong> { [(S, MageTemplate.Run)] = run, [(A, MageTemplate.Quickness)] = 50_000, [(S, MageTemplate.WarMagic)] = 1_000 };
        var counted = MageSpendingPlanner.Compute(table, Total, [], shares, MageBuild.Traditional, cap: L.StatCap, spentByStat: spent);
        ulong Cost(SpendingPlan p) => (ulong)p.Targets.Sum(t => (long)t.XpList(table)[t.Ranks]);
        output.WriteLine($"shares cost {Cost(plain):N0} of {Total:N0} without, {Cost(counted):N0} with {run + 50_000:N0} spent off the shares");
        Assert.True(Cost(counted) <= Total - run - 50_000, "the shares aim within what is left"); // War Magic is a share's: its own spend is not taken off
        Assert.True(Cost(plain) > Total - run - 50_000, "without it they aimed past it");
        Assert.Equal(Total, counted.TotalXp);
    }
}

/// <summary>
/// The run-speed rule on Qwinnie's own sheet and the retail XpTable: what her next allocation buys. Her sheet is the shard's of 2026-11-22 (read-only SELECTs: every rank, init and experience spent; AugmentationJackOfAllTrades 1), her worn
/// cantrips and Strength Self V as ace_world.spell holds them, the bot's Strength line on her (capacity 26,850, as sprint run 17's step3-levelup.log line 525), and the allocation and the experience earned of run 17's trip spend (line 530:
/// <c>allocation=11699151 earned=346134710</c>), burden 19,159 (line 525). Her walking share and rate are sprint run 15's (its <c>[ladder] at=done</c>: <c>walk_s=6549 s=25594 xp_per_h=6291994 buffbot=on</c>); run 15 recorded no walking
/// rate, so its walking is taken at her standing rate at the spend. The wear terms are her live log's (Ilservian's Flame, base mana 35, power 300, against Magic Defense 275). The bot's stop applies.
/// </summary>
public sealed class RunSpendDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private const long Allocation = 11_699_151, Earned = 346_134_710;
    private const int Burden = 19_159;

    private static EnchantmentDesc Line(ushort spell, uint type, uint key, float value, double duration, ushort category = 0) => new(spell, 1, category == 0 ? spell : category, 0, 300, 0, duration, 0, 0, 0, 0, type, key, value, 0, EnchantmentBucket.Additive);

    /// <summary>Her sheet on a harness: the shard's rows, her worn pieces' lasting spells, and the bot's Strength line over her worn Strength Self V.</summary>
    private static ActionHarness Her()
    {
        var h = new ActionHarness();
        h.Present();
        SkillDesc Skill(uint id, ushort ranks, uint cls, uint spent, uint init = 0) => new(id, ranks, 1, cls, spent, init, 0, 0.0);
        h.R.Reducer.OnPlayerDescription(
            h.R.Context,
            new Lifestone.Net.Types.GameEventHeader(ActionHarness.Amy, 1, GameEventTypes.PlayerDescription),
            new PlayerDescriptionMsg
            {
                IntProperties = new Dictionary<uint, int> { [PlayerQualities.LevelProperty] = 74, [PlayerInventory.EncumbranceProperty] = Burden, [SkillRules.JackOfAllTradesProperty] = 1 }.ToImmutableDictionary(),
                Int64Properties = ImmutableDictionary<uint, long>.Empty.Add(PlayerQualities.TotalExperienceProperty, Earned).Add(PlayerQualities.AvailableExperienceProperty, Allocation),
                Attributes =
                [
                    new AttributeDesc(MageTemplate.Strength, 129, 10, 31_046_278), new AttributeDesc(MageTemplate.Endurance, 121, 100, 16_523_738), new AttributeDesc(MageTemplate.Quickness, 0, 10, 0),
                    new AttributeDesc(MageTemplate.Coordination, 0, 10, 0), new AttributeDesc(MageTemplate.Focus, 128, 100, 28_686_361), new AttributeDesc(MageTemplate.Self, 127, 100, 26_507_320),
                ],
                Vitals = [new VitalDesc(MageTemplate.MaxHealth, 126, 0, 16_166_873, 100), new VitalDesc(MageTemplate.MaxStamina, 125, 0, 14_940_657, 100), new VitalDesc(MageTemplate.MaxMana, 135, 0, 32_960_875, 100)],
                Skills =
                [
                    Skill(MageTemplate.ArcaneLore, 91, 2, 673_517), Skill(MageTemplate.MagicDefense, 21, 2, 7_024), Skill(MageTemplate.ManaConversion, 133, 2, 14_452_590), Skill(MageTemplate.Jump, 5, 2, 526), Skill(MageTemplate.Run, 5, 2, 526),
                    Skill(MageTemplate.CreatureEnchantment, 145, 2, 35_656_067), Skill(MageTemplate.ItemEnchantment, 144, 2, 33_067_408), Skill(MageTemplate.LifeMagic, 178, 3, 47_181_638, 10), Skill(MageTemplate.WarMagic, 178, 3, 47_181_720, 10),
                    Skill(MageTemplate.Loyalty, 5, 2, 526), Skill(MageTemplate.Alchemy, 97, 2, 1_025_326), Skill(MageTemplate.Salvaging, 5, 2, 526), Skill(MageTemplate.MeleeDefense, 0, 1, 0),
                ],
            });
        h.Tick();
        h.State.Self.Qualities.Enchantments =
        [
            Line(2534, 0x9010, MageTemplate.WarMagic, 15, -1), Line(2520, 0x9010, MageTemplate.LifeMagic, 15, -1), Line(2525, 0x9010, MageTemplate.ManaConversion, 15, -1), Line(2577, 0x9001, MageTemplate.Self, 15, -1), // her worn Major cantrips
            Line(1331, 0x9001, MageTemplate.Strength, 30, -1, category: 1), Line(2086, 0x9001, MageTemplate.Strength, 40, 3600, category: 1), // her worn Strength Self V (the shard's registry: category 1) and the bot's line over it
        ];
        return h;
    }

    [RequiresDatsFact]
    public void Her_next_allocation_buys_these_ranks_of_Run_and_Quickness_and_the_rest_goes_to_her_magic()
    {
        var table = XpTableData.Load(fixture.Dats);
        var h = Her();
        var q = h.State.Self.Qualities;
        var capacity = Lifestone.Client.Session.Fighter.LootContext.CapacityOf(h.State, buffed: true);
        Assert.Equal(26_850, capacity); // run 17's line 525: capacity=26850
        var standing = StandingBuffs.Over(q, true, _ => false, out var buffs);
        var skills = new QualitiesSkills(q, standing);
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{buffs}; War Magic {skills.Current(MageTemplate.WarMagic)}, Mana Conversion {skills.Current(MageTemplate.ManaConversion)}"));
        var load = (double)Burden / capacity;
        var before = StandingRun.Skill(q, standing, 0, 0)!.Value;
        var rate0 = StandingRun.Rate(load, before);
        var walk = RunSpend.MeasuredWalk(6_549, 6_549 * rate0, 25_594, 0, 0, 0, out var walkWhy);
        var terms = new WearTerms(LadderLoader.WarMage.WearScore, new CasterTerms(LadderLoader.WarMage.CasterScore, new CasterBolt("Ilservian's Flame", 35, 300), CasterAuras.None), 275, null, ArmourLines.None);
        var judge = new SelfEquipJudge([], 0x10, id => CantripRows.Of(id)?.Name, null).WithWear(terms);
        var facts = new RunSpendFacts(walk, "sprint run 15: " + walkWhy, 6_291_994, "sprint run 15's [ladder] at=done xp_per_h", judge, BotApplies: true, _ => false);
        var decision = RunSpend.Decide(table, q, facts, Burden, capacity, Allocation, 0, LadderLoader.WarMage.StatCap, Allocation, 0);
        output.WriteLine(decision.Line);
        var run = decision.Targets.Single(t => t.Kind == MageStatKind.Skill);
        var quick = decision.Targets.Single(t => t.Kind == MageStatKind.Attribute);
        var after = StandingRun.Skill(q, standing, quick.Ranks, run.Ranks - 5)!.Value;
        var rate1 = StandingRun.Rate(load, after);
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Run 5 -> {run.Ranks} ({table.TrainedSkillXpList[run.Ranks] - 526:N0}), Quickness 0 -> {quick.Ranks} ({table.AttributeXpList[quick.Ranks]:N0}), {decision.Cost:N0} in all; Run {before} -> {after}, rate {rate0:0.0000} -> {rate1:0.0000}, {rate0 * Lifestone.Data.Motion.MotionInterpreter.RunAnimSpeed:0.00} -> {rate1 * Lifestone.Data.Motion.MotionInterpreter.RunAnimSpeed:0.00} m/s, {0.6 * RunSpend.Saved(walk!.Value.RateShare, rate0, rate1):0.00} min an hour"));
        output.WriteLine("stop: " + decision.Stop);

        Assert.Equal(100, before); // Quickness 10 + the bot's 40, Run 5 ranks, the bot's Sprint 40, Jack of All Trades 5
        Assert.Equal((114, 86), (run.Ranks, quick.Ranks));
        Assert.Equal(4_677_869, decision.Cost);
        Assert.Equal(table.TrainedSkillXpList[114] - 526 + table.AttributeXpList[86], (uint)decision.Cost); // Run's ranks from the 526 she has spent, Quickness's from none
        Assert.Equal(295, after);
        Assert.Contains("the next rank: Run 114 -> 115 for 268,520: ", decision.Line, StringComparison.Ordinal);
        Assert.Contains("of Mana Conversion at 133", decision.Stop, StringComparison.Ordinal); // where Run stops paying, pro rata against Mana Conversion
        Assert.EndsWith(": it does not pay", decision.Stop.Split("; Quickness", StringSplitOptions.None)[0], StringComparison.Ordinal);
    }
}
