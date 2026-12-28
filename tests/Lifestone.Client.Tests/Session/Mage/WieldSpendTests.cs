using System.Globalization;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Tests;
using Xunit.Abstractions;
using Server = Lifestone.Client.Tests.Session.Mage.XpSpendRuleTests.Server;
using View = Lifestone.Client.Tests.Session.Mage.XpSpendRuleTests.View;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The ruling of 2026-11-26 (docs/autopilot-rules.md, "The Atlan wand from 60"; docs/session.md section 131): the Atlan wand's errand runs from 60, and the level-up spend reaches the wand's wield rule, base War Magic 290
/// (46128's WieldDifficulty; <c>QuestCatalogSqlTests</c> checks the file's <c>ladder.wield</c> against the pinned world SQL), by then. What this proves: the goal is read from the job file and the ladder (the Armory's first level
/// starts the path); the path's levels; the projection under the new spend reaches 290 at 60 and not before, and leaves every level under the path's first unchanged (with the dats); and the walk buys the War Magic ranks the
/// path asks before the shares, each raise named for the wield.
/// </summary>
public sealed class WieldSpendTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private const MageStatKind S = MageStatKind.Skill;

    [Fact]
    public void The_path_runs_by_level_from_the_plans_base_to_the_items_and_holds_there()
    {
        var facts = new WieldSpendFacts("atlan-wand", 46128, MageTemplate.WarMagic, 290, ByLevel: 55, FromLevel: 50, StartBase: 267);
        Assert.Equal(
            [0u, 267u, 272u, 277u, 281u, 286u, 290u, 290u, 290u],
            new[] { 49, 50, 51, 52, 53, 54, 55, 56, 126 }.Select(l => WieldSpend.PathAt(facts, l))); // 23 points over 5 levels, each rounded up
        Assert.Equal(290u, WieldSpend.PathAt(facts with { StartBase = 295 }, 51)); // a plan already past the base: the base
        Assert.Equal(290u, WieldSpend.PathAt(facts with { FromLevel = 55 }, 55)); // a rung that starts at the errand's level: the base at once
        Assert.Equal("atlan-wand's wield to base 290 by level 55", WieldSpend.Note(facts));
    }

    [Fact]
    public void The_job_file_carries_the_wands_wield_rule_and_its_band_starts_at_60()
    {
        var band = QuestCatalog.Get("atlan-wand").Ladder!;
        Assert.Equal(60, band.FromLevel);
        Assert.Equal(new QuestWield(46128, MageTemplate.WarMagic, 290), band.Wield);
        Assert.All(QuestCatalog.All.Where(q => q.Ladder?.Wield is not null), q => Assert.Equal(MageTemplate.WarMagic, q.Ladder!.Wield!.Skill)); // the path projects War Magic only (TODO(m6-wield-skill))
        Assert.Single(QuestCatalog.All, q => q.Ladder?.Wield is not null);
    }

    [Fact]
    public void No_ladder_errand_is_a_rung_quest()
    {
        var stationQuests = new[] { "academy", "academy-skip", "pathwarden" }; // the quests whose stations mark JourneyFacts.QuestDone
        var rungQuests = LadderLoader.WarMage.Rungs.Where(r => r.Kind == LadderRungKind.Quest).SelectMany(r => r.QuestKeys).ToHashSet(StringComparer.Ordinal);
        var errands = QuestCatalog.All.Where(q => q.Ladder is not null).Select(q => q.Key).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(
            ["atlan-wand", "burun-history", "diamond-heart-trade", "lubziklan-stolen-goods", "minor-smoldering-stone", "monroe-stipend", "nen-ai-pet-drudge", "worcer-heirlooms"],
            errands);
        Assert.All(errands, key =>
        {
            Assert.DoesNotContain(key, rungQuests);
            Assert.DoesNotContain(key, stationQuests);
        });
    }

    [RequiresDatsFact]
    public void The_projection_reaches_the_wands_wield_at_60_and_the_levels_under_the_path_stand()
    {
        var table = XpTableData.Load(fixture.Dats);
        var ladder = LadderLoader.WarMage;
        var goal = WieldSpend.Goal(table, ladder)!;
        Assert.Equal(("atlan-wand", 46128u, MageTemplate.WarMagic, 290u, 60, 50), (goal.Quest, goal.Wcid, goal.Skill, goal.Base, goal.ByLevel, goal.FromLevel)); // 50: the Armory rung's first level (war-mage.json), the rung that holds 60
        Assert.Equal(SpellPlan.SharesWarBase(table, 50), goal.StartBase);
        Assert.Null(WieldSpend.Goal(table, ladder, _ => false)); // the run does not take it: no goal

        var first = Enumerable.Range(1, ladder.TopLevel).First(l => SpellPlan.ProjectedWarBase(table, l) >= goal.Base);
        Assert.Equal(goal.ByLevel, first);
        var c = CultureInfo.InvariantCulture;
        output.WriteLine("level | old base (shares) | new base | path | War ranks old -> new | extra xp of the level");
        ulong previousExtra = 0;
        for (var level = 1; level <= ladder.TopLevel; level++)
        {
            var old = Old(table, ladder, level);
            var now = SpellPlan.ProjectedWarBase(table, level);
            var path = WieldSpend.PathAt(goal, level);
            Assert.True(now >= path, $"level {level}: base {now} under the path's {path}");
            if (level < goal.FromLevel)
            {
                Assert.Equal(old, now); // the levels before the path's first are the shares' own
            }

            if (level >= goal.FromLevel - 1 && level <= goal.ByLevel + 12)
            {
                var (oldPlan, newPlan) = Plans(table, ladder, goal, level);
                var extra = WarXp(table, newPlan) - WarXp(table, oldPlan);
                output.WriteLine(string.Create(c, $"{level} | {old} | {now} | {path} | {WieldSpend.Planned(oldPlan, S, MageTemplate.WarMagic)} -> {WieldSpend.Planned(newPlan, S, MageTemplate.WarMagic)} | {extra:N0} ({(long)extra - (long)previousExtra:N0} more than the level before)"));
                previousExtra = extra;
            }
        }
    }

    /// <summary>The projected sheets of levels 30, 40, 50, 53, 55 and 60 under the old spend and the new, as the simulator's <c>--set</c> takes them (the commit's table).</summary>
    [RequiresDatsFact]
    public void The_projected_sheets_for_the_simulator()
    {
        var table = XpTableData.Load(fixture.Dats);
        var skills = SkillTableData.Load(fixture.Dats);
        var ladder = LadderLoader.WarMage;
        var goal = WieldSpend.Goal(table, ladder)!;
        foreach (var level in new[] { 30, 40, 50, 53, 55, 60 })
        {
            var (oldPlan, newPlan) = Plans(table, ladder, goal, level);
            output.WriteLine($"{level} old: {Sheet(skills, oldPlan, level)}");
            output.WriteLine($"{level} new: {Sheet(skills, newPlan, level)}");
        }
    }

    [Fact]
    public void The_walk_buys_the_paths_War_Magic_before_the_shares_each_raise_named()
    {
        // At the base: the shares carry it, and nothing is bought for it.
        var (h0, s0) = LoreSpendTests.Qwinnie62();
        var held = Base(h0);
        var met = Spend(h0, s0, held);
        Assert.Null(met.Failure);
        Assert.Null(met.WieldDecision!.Targets);
        Assert.Contains(h0.Log.Lines, l => l.Contains(string.Create(CultureInfo.InvariantCulture, $"xp: wield: atlan-wand's wield (0xB430: base War Magic {held} by level 62; the path from base {held} at level 50): level 62 wants base {held}; the shares give {held}: nothing is bought for it"), StringComparison.Ordinal));
        Assert.DoesNotContain(h0.Log.Lines, l => l.Contains("wield to base", StringComparison.Ordinal));

        // Three points short: the cheapest three base points (on the rising table a specialised rank, 10 x (2i + 1), costs less than two ranks each of Focus and Self) are bought first, each named for the wield, and the base
        // reaches it; Focus and Self are held at the plan's own ranks.
        var (h, server) = LoreSpendTests.Qwinnie62();
        var (warBefore, focusBefore, selfBefore) = (server.RanksOf(S, MageTemplate.WarMagic), server.RanksOf(MageStatKind.Attribute, MageTemplate.Focus), server.RanksOf(MageStatKind.Attribute, MageTemplate.Self));
        var rule = Spend(h, server, held + 3);
        Assert.Null(rule.Failure);
        Assert.Equal([((int)focusBefore), (int)selfBefore, (int)warBefore + 3], rule.WieldDecision!.Targets!.Select(t => t.Ranks));
        Assert.Equal(Enumerable.Repeat((S, MageTemplate.WarMagic), 3), server.Raised.Take(3).Select(r => (r.Kind, r.Id)));
        Assert.Equal(3, h.Log.Lines.Count(l => l.Contains("xp: raise", StringComparison.Ordinal) && l.Contains(string.Create(CultureInfo.InvariantCulture, $"(atlan-wand's wield to base {held + 3} by level 62, before the shares)"), StringComparison.Ordinal)));
        Assert.True(Base(h) >= held + 3, $"base {Base(h)}");
    }

    private static uint Base(ActionHarness h)
    {
        var q = h.State.Self.Qualities;
        return WieldSpend.LiveSheet(q, new SpendingPlan([], 0, 0, 0)).Base;
    }

    private XpSpendRule Spend(ActionHarness h, Server server, uint wield)
    {
        var facts = new WieldSpendFacts("atlan-wand", 46128, MageTemplate.WarMagic, wield, ByLevel: 62, FromLevel: 50, StartBase: wield);
        var rule = new XpSpendRule(LoreSpendTests.Table, h.R.Log, maxRaises: 100_000, maxSeconds: 100_000, followLevel: true, healthLadder: LoreSpendTests.L, wieldFacts: () => facts);
        rule.Begin(new View(h));
        XpSpendRuleTests.Frames(h, server, rule.Tick);
        foreach (var line in h.Log.Lines.Where(l => l.Contains("xp: wield:", StringComparison.Ordinal) || l.Contains("xp: raise", StringComparison.Ordinal) || l.Contains("xp: ended", StringComparison.Ordinal)))
        {
            output.WriteLine(line);
        }

        return rule;
    }

    /// <summary>The projection before the wield path: the shares' base, held at a rung's last level until the plan passes it (<see cref="SpellPlan.ProjectedWarBase"/>'s rule).</summary>
    private static uint Old(XpTableData table, Ladder ladder, int level)
    {
        var skill = SpellPlan.SharesWarBase(table, level);
        foreach (var rung in ladder.Rungs.Where(r => r.Band.From > 1 && r.Band.From <= level))
        {
            skill = Math.Max(skill, SpellPlan.SharesWarBase(table, rung.Band.From - 1));
        }

        return skill;
    }

    private static SpendingPlan PlanAt(XpTableData table, Ladder ladder, int level, IReadOnlyList<StatTarget> first) =>
        MageSpendingPlanner.Compute(table, table.XpForLevel(level), [], MageTemplate.SharesFor(level, ladder.StatCap is not null), MageBuild.Traditional, healthFloor: ClimberHealthRule.ProjectedBuy(table, ladder, level), cap: ladder.StatCap, beforeShares: first.Count > 0 ? first : null);

    private static (SpendingPlan Old, SpendingPlan New) Plans(XpTableData table, Ladder ladder, WieldSpendFacts goal, int level)
    {
        var old = PlanAt(table, ladder, level, []);
        var now = WieldSpend.Decide(goal, level, table, ladder.StatCap, table.XpForLevel(level), first => PlanAt(table, ladder, level, first), SpellPlan.SheetOf).Plan;
        return (old, now);
    }

    private static uint Attribute(SpendingPlan plan, uint id) => MageTemplate.CreationValue(id) + (uint)WieldSpend.Planned(plan, MageStatKind.Attribute, id);

    private static ulong WarXp(XpTableData table, SpendingPlan plan) => table.SpecializedSkillXpList[WieldSpend.Planned(plan, S, MageTemplate.WarMagic)];

    /// <summary>A plan's sheet in the simulator's <c>--set</c> words: the base figures (the SkillTable's formulas; War and Life Magic specialised at creation, InitLevel 10; Mana Conversion trained later, 0; the vitals by PlayerQualities.TryGetVitalLevels' formulas) and the level.</summary>
    private static string Sheet(SkillTableData skills, SpendingPlan plan, int level)
    {
        uint Skill(uint id, uint init)
        {
            Assert.True(skills.TryGetSkill(id, out var entry));
            uint Of(uint attribute) => attribute == 0 ? 0 : Attribute(plan, attribute);
            Assert.True(entry!.Formula.TryCalculate(Of(entry.Formula.Attribute1), Of(entry.Formula.Attribute2), out var part));
            return part + init + (uint)WieldSpend.Planned(plan, S, id);
        }

        var health = ClimberHealthRule.BaseHealth(Attribute(plan, MageTemplate.Endurance), WieldSpend.Planned(plan, MageStatKind.Vital, MageTemplate.MaxHealth));
        var c = CultureInfo.InvariantCulture;
        return string.Create(c, $"Focus.base={Attribute(plan, MageTemplate.Focus)},Self.base={Attribute(plan, MageTemplate.Self)},Endurance.base={Attribute(plan, MageTemplate.Endurance)},War Magic.base={Skill(MageTemplate.WarMagic, SpellPlan.SpecializedInitLevel)},Life Magic.base={Skill(MageTemplate.LifeMagic, SpellPlan.SpecializedInitLevel)},Mana Conversion.base={Skill(MageTemplate.ManaConversion, 0)},health.base={health},stamina.base={Attribute(plan, MageTemplate.Endurance) + (uint)WieldSpend.Planned(plan, MageStatKind.Vital, MageTemplate.MaxStamina)},mana.base={Attribute(plan, MageTemplate.Self) + (uint)WieldSpend.Planned(plan, MageStatKind.Vital, MageTemplate.MaxMana)},level={level}");
    }
}
