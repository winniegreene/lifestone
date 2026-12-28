using System.Globalization;
using System.Text.Json.Nodes;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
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
        Assert.Equal("atlan-wand", Assert.Single(QuestCatalog.For(CharacterRole.WarMage), q => q.Ladder?.Wield is not null).Key); // her one wield goal
    }

    [Fact]
    public void No_ladder_errand_is_a_rung_quest()
    {
        var stationQuests = new[] { "academy", "academy-skip", "pathwarden" }; // the quests whose stations mark JourneyFacts.QuestDone
        var rungQuests = LadderLoader.WarMage.Rungs.Where(r => r.Kind == LadderRungKind.Quest).SelectMany(r => r.QuestKeys).ToHashSet(StringComparer.Ordinal);
        var errands = QuestCatalog.For(CharacterRole.WarMage).Where(q => q.Ladder is not null).Select(q => q.Key).Order(StringComparer.Ordinal).ToList();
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

    /// <summary>A quest as a file dropped into the catalog would be read: one walk, an errand from <paramref name="from"/> with a wield rule.</summary>
    private static Quest Dropped(string key, string wield, int from = 60, string? forWhom = null)
    {
        var file = JsonNode.Parse(ErrandCompiler.Json(QuestCatalog.Get("tusk-female")))!.AsObject();
        file["key"] = key;
        file["ladder"] = JsonNode.Parse($$"""{ "from_level": {{from}}, "before_level": 126, "once": true, "wield": {{wield}} }""");
        if (forWhom is not null)
        {
            file["for"] = JsonNode.Parse(forWhom);
        }

        return QuestCatalog.Parse(key + ".json", file.ToJsonString());
    }

    /// <summary>The sword a swordsman makes: 325 raw Heavy Weapons (46091, SELECT weenie_properties_int types 158 to 160).</summary>
    private static readonly Quest Sword = Dropped("a-sword", """{ "wcid": 46091, "skill": 44, "base": 325 }""", forWhom: """{ "attack": "swing", "source": "a test" }""");

    /// <summary>The quests of a role once files are dropped in beside the catalog's. The dropped sword stands for the catalog's own, which is left out.</summary>
    private static List<Quest> Given(CharacterRole role, params Quest[] dropped) => [.. dropped.Concat(QuestCatalog.All.Where(q => q.Key != "atlan-sword")).Where(q => QuestOffer.WhyNot(q, role) is null)];

    /// <summary>
    /// One code for each role: from the path's first level the plan is never under the path, and it holds the item's base at the errand's level. By 60 the swordsman's projected shares carry the sword's path alone; asked by 55, the
    /// rest is bought. The sword's file changes nothing of the war mage's goal, nor hers of his.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(true, MageTemplate.WarMagic, 290u, 60, "Focus, Self, War Magic")]
    [InlineData(false, FighterTemplate.HeavyWeapons, 325u, 60, null)]
    [InlineData(false, FighterTemplate.HeavyWeapons, 325u, 55, "Strength, Coordination, Heavy Weapons")]
    public void A_wield_rule_is_a_goal_of_whoever_runs_the_errand_whatever_the_skill(bool mage, uint skill, uint asked, int by, string? made)
    {
        var table = XpTableData.Load(fixture.Dats);
        var role = mage ? CharacterRole.WarMage : CharacterRole.Fighter;
        var ladder = LadderLoader.For(role);
        var sword = Sword with { Ladder = Sword.Ladder! with { FromLevel = by } };
        var goal = WieldSpend.Goal(table, ladder, role: role, quests: Given(role, sword))!;
        Assert.Null(goal.Next);
        Assert.Equal((mage ? "atlan-wand" : "a-sword", skill, asked, by), (goal.Quest, goal.Skill, goal.Base, goal.ByLevel));
        Assert.Equal(WieldSpend.Goal(table, LadderLoader.WarMage), WieldSpend.Goal(table, LadderLoader.WarMage, quests: Given(CharacterRole.WarMage, sword)));

        var bought = new HashSet<string>();
        for (var level = goal.FromLevel - 1; level <= goal.ByLevel + 5; level++)
        {
            var shares = WieldSpend.SharesBase(table, ladder, role, skill, goal.Formula, level);
            var decision = WieldSpend.Decide(goal, level, table, ladder.StatCap, table.XpForLevel(level), first => WieldSpend.PlanAt(table, ladder, role, level, first), p => WieldSpend.SheetOf(p, role, goal.Skill, goal.Formula));
            output.WriteLine($"level {level}: shares {shares}, path {WieldSpend.PathAt(goal, level)}, reached {decision.Reached} | {decision.Line}");
            Assert.True(decision.Reached >= WieldSpend.PathAt(goal, level));
            Assert.Equal(shares < decision.Want, decision.Targets is not null);
            if (decision.Targets is { } targets)
            {
                bought.Add(string.Join(", ", targets.Select(t => t.Name)));
            }
        }

        Assert.Equal(made is null ? [] : [made], bought);
        Assert.Equal(asked, WieldSpend.PathAt(goal, goal.ByLevel));
    }

    /// <summary>
    /// His own spend from the creation up, over the scripted ACE: with the errand's goal the sword's skill stands at the errand's level, where his shares alone are still short of it, and each rank bought for it says so.
    /// </summary>
    [RequiresDatsFact]
    public void The_swordsmans_spend_has_the_swords_skill_by_the_errands_level()
    {
        const int Level = 60;
        var bot = BuffBotWire.Sword;
        var skills = SkillTableData.Load(fixture.Dats);
        Assert.True(skills.TryGetSkill(FighterTemplate.HeavyWeapons, out var heavy));
        uint Raw(SpendClimb climb) => SkillRules.TryBase(climb.Qualities, FighterTemplate.HeavyWeapons, heavy!.Formula, heavy.MinLevel, out var value) ? value : 0;
        Assert.Equal(heavy!.Formula, WieldSpend.FormulaOf(FighterTemplate.HeavyWeapons, null));

        var table = XpTableData.Load(fixture.Dats);
        var goal = WieldSpend.Goal(table, LadderLoader.For(CharacterRole.Fighter), role: CharacterRole.Fighter, quests: [Sword])!;
        var (alone, toward) = (new SpendClimb(fixture.Dats, Policies.Swordsman(), bot), new SpendClimb(fixture.Dats, Policies.Swordsman(), bot) { Wield = () => goal });
        alone.To(Level);
        toward.To(Level);
        output.WriteLine($"raw Heavy Weapons at {Level}: {Raw(alone)} by the shares alone, {Raw(toward)} with the goal; the path starts from {goal.StartBase} at {goal.FromLevel}");
        Assert.True(Raw(alone) < goal.Base && Raw(toward) >= goal.Base);
        Assert.Contains(toward.H.Log.Lines, l => l.Contains("xp: raise", StringComparison.Ordinal) && l.Contains("(a-sword's wield to base 325 by level 60, before the shares)", StringComparison.Ordinal));
        Assert.DoesNotContain(alone.H.Log.Lines, l => l.Contains("xp: wield:", StringComparison.Ordinal));
        Assert.Equal(alone.Qualities.TotalExperience, toward.Qualities.TotalExperience);
    }

    /// <summary>
    /// A file dropped in with a skill nobody trains is nobody's quest, so no plan reads it. Handed to the rule all the same, the goals of the others stand behind it, whether its skill's formula is known or not, and nothing throws.
    /// </summary>
    [RequiresDatsFact]
    public void A_dropped_in_file_with_a_skill_nobody_trains_stops_nobodys_plan()
    {
        const uint VoidMagic = 43;
        var table = XpTableData.Load(fixture.Dats);
        var skills = SkillTableData.Load(fixture.Dats);
        var orb = Dropped("an-orb", """{ "wcid": 46091, "skill": 43, "base": 300 }""", from: 20);
        foreach (var role in new[] { CharacterRole.WarMage, CharacterRole.Fighter })
        {
            var ladder = LadderLoader.For(role);
            Assert.Equal("it asks for Void Magic, a skill that is never trained", QuestOffer.WhyNot(orb, role));
            var goal = WieldSpend.Goal(table, ladder, role: role, quests: Given(role, Sword));
            Assert.Equal(goal, WieldSpend.Goal(table, ladder, role: role, quests: Given(role, orb, Sword)));

            var unread = new List<string>();
            Assert.Equal(goal, WieldSpend.Goal(table, ladder, role: role, quests: [orb, .. Given(role, Sword)], unread: unread.Add));
            Assert.Equal("TODO(wield-skill-formula): the SkillTable is not read, so what Void Magic is made of is not known: nothing is bought for an-orb's wield", Assert.Single(unread));

            var first = WieldSpend.Goal(table, ladder, role: role, skills: skills, quests: [orb, .. Given(role, Sword)])!;
            Assert.Equal((VoidMagic, goal), (first.Skill, first.Next));
        }
    }

    /// <summary>A rule that asks a level alone is no goal of the spending. One that asks both has the base by the later of the two levels. Of several goals the one due first comes first, and each is bought before the shares.</summary>
    [RequiresDatsFact]
    public void A_level_moves_the_goal_and_several_goals_are_bought_one_after_the_other()
    {
        var table = XpTableData.Load(fixture.Dats);
        var (role, ladder) = (CharacterRole.Fighter, LadderLoader.For(CharacterRole.Fighter));
        Assert.Null(WieldSpend.Goal(table, ladder, role: role, quests: [Dropped("a-ring", """{ "wcid": 46091, "level": 70 }""")]));
        var both = WieldSpend.Goal(table, ladder, role: role, quests: [Dropped("a-ring", """{ "wcid": 46091, "skill": 44, "base": 340, "level": 70 }"""), Sword])!;
        Assert.Equal(("a-sword", 60, "a-ring", 70), (both.Quest, both.ByLevel, both.Next!.Quest, both.Next.ByLevel));
        Assert.Null(both.Next.Next);

        var shield = new WieldSpendFacts("a-shield", 1457, FighterTemplate.Shield, 275, ByLevel: 41, FromLevel: 41, StartBase: 0) { Formula = WieldSpend.FormulaOf(FighterTemplate.Shield, null)!.Value };
        var sword = new WieldSpendFacts("a-sword", 46091, FighterTemplate.HeavyWeapons, 290, ByLevel: 41, FromLevel: 41, StartBase: 0) { Formula = WieldSpend.FormulaOf(FighterTemplate.HeavyWeapons, null)!.Value, Next = shield };
        var climb = new SpendClimb(fixture.Dats, Policies.Swordsman(), BuffBotWire.Sword) { Wield = () => sword };
        climb.To(44);
        foreach (var goal in new[] { sword, shield })
        {
            Assert.True(WieldSpend.LiveSheet(climb.Qualities, new SpendingPlan([], 0, 0, 0), goal.Skill, goal.Formula).Base >= goal.Base, goal.Quest);
            Assert.Contains(climb.H.Log.Lines, l => l.Contains("xp: raise", StringComparison.Ordinal) && l.Contains($"({goal.Quest}'s wield to base {goal.Base} by level 41, before the shares)", StringComparison.Ordinal));
        }
    }

    /// <summary>What two goals ask of one stat, and what a floor already gives of it, is paid once: the plan is that of the greater ask, and the shares lose nothing to the smaller.</summary>
    [RequiresDatsFact]
    public void What_goals_and_floors_share_is_paid_once()
    {
        var table = XpTableData.Load(fixture.Dats);
        static StatTarget Heavy(int ranks) => new(S, FighterTemplate.HeavyWeapons, "Heavy Weapons", false, ranks);
        static StatTarget Of(uint attribute, int ranks) => new(MageStatKind.Attribute, attribute, attribute == MageTemplate.Strength ? "Strength" : "Endurance", false, ranks);
        SpendingPlan Plan(int strengthFloor, HealthBuy? health, params StatTarget[] first) => MageSpendingPlanner.Compute(
            table, table.XpForLevel(60), [], strengthFloorRanks: strengthFloor, healthFloor: health, beforeShares: first, split: SpendSplit.At(CharacterRole.Fighter, 60, capped: true, MageBuild.Traditional));
        static string Read(SpendingPlan plan) => string.Join(", ", plan.Targets.GroupBy(t => t.Name).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key} {g.Max(t => t.Ranks)}").Append($"spent {plan.Spent} of {plan.TotalXp}"));

        var health = HealthBuy.None with { EnduranceRanks = 40 };
        Assert.Equal(Read(Plan(0, null, Heavy(120))), Read(Plan(0, null, Heavy(100), Heavy(120))));
        Assert.Equal(Read(Plan(0, null, Heavy(120))), Read(Plan(0, null, Heavy(120), Heavy(100))));
        Assert.Equal(Read(Plan(0, null, Of(MageTemplate.Strength, 60))), Read(Plan(30, null, Of(MageTemplate.Strength, 60))));
        Assert.Equal(Read(Plan(60, null)), Read(Plan(60, null, Of(MageTemplate.Strength, 30))));
        Assert.Equal(Read(Plan(0, null, Of(MageTemplate.Endurance, 50))), Read(Plan(0, health, Of(MageTemplate.Endurance, 50))));
    }

    /// <summary>
    /// An errand's roll is a goal of the swordsman's spend too, by the rule that buys the wand's: Alchemy is trained when the errand asks the credits for it, and its ranks bring the roll against 150 (recipe 789's difficulty, SELECT
    /// recipe) to the floor.
    /// </summary>
    [RequiresDatsFact]
    public void The_swordsmans_spend_buys_toward_an_errands_roll()
    {
        const uint Difficulty = 150;
        var skills = SkillTableData.Load(fixture.Dats);
        Assert.True(skills.TryGetSkill(MageTemplate.Alchemy, out var alchemy));
        SpendClimb? climb = null;
        uint Now() => SkillRules.TryCurrent(climb!.Qualities, MageTemplate.Alchemy, alchemy!.Formula, alchemy.MinLevel, out var value) ? value : 0;
        climb = new SpendClimb(fixture.Dats, Policies.Swordsman(), BuffBotWire.Sword)
        {
            Needed = skill => skill == MageTemplate.Alchemy && climb!.Qualities.Level >= 60,
            Recipe = () => climb!.Qualities.Level >= 60 ? new RecipeSpendFacts(MageTemplate.Alchemy, Now(), Difficulty, "a-sword") : null,
        };
        climb.To(59);
        Assert.False(climb.TrainedAt.ContainsKey(MageTemplate.Alchemy));
        climb.To(62);
        output.WriteLine($"Alchemy trained at {climb.TrainedAt[MageTemplate.Alchemy]}, {Now()} at 62: a chance of {RecipeChance.Of(Now(), Difficulty):0.000}");
        Assert.Equal(60, climb.TrainedAt[MageTemplate.Alchemy]);
        Assert.True(RecipeChance.Of(Now(), Difficulty) >= RecipeChance.RollFloor);
        Assert.Contains(climb.H.Log.Lines, l => l.Contains("xp: raise", StringComparison.Ordinal) && l.Contains("(a-sword's roll to 0.80, before the shares)", StringComparison.Ordinal));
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
