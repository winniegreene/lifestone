using System.Globalization;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Magic;
using Lifestone.Data.Tests;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The scrolls the swordsman learns (docs/hazzard.md, "How he spends experience"): the lines his own profile casts, read on the skill the buff bot's round leaves him, each level due when its ranks are bought, and one plan for the counters
/// that call a trip and the visit that buys. Beside it the war mage's list, which a second role leaves as it was.
/// </summary>
public sealed class SwordsmanLearnPlanTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const string WeaponMastery = "Heavy Weapon Mastery Self";

    /// <summary>The points of the Focus Self II and the Willpower Self II the Pathwarden Helm casts on him.</summary>
    private const int Helm = 15;

    /// <summary>The self buffs and the caster auras of the catalog that only the war mage casts.</summary>
    private static readonly string[] HersAlone = ["War Magic Mastery Self", "Mana Conversion Mastery Self", "Spirit Drinker", "Hermetic Link", "Defender"];

    private static CharacterRole His => CharacterRole.Fighter;

    private static CharacterRole Hers => CharacterRole.WarMage;

    private static ScrivenerCatalog C => ScrivenerCatalog.Default;

    private static BuffBotProfile? Round(string key) => key == "off" ? null : BuffBotWire.Profiles.Single(p => p.Key == key);

    [Fact]
    public void Each_role_learns_the_buff_lines_its_own_profile_casts_and_the_recalls_it_can_cast()
    {
        foreach (var rung in LadderLoader.For(His).Rungs)
        {
            var names = ScrivenerLearnPlan.LinesFor(rung, C, orderLines: ScrivenerLearnPlan.TravelLines, role: His).Select(l => l.Name).ToList();
            Assert.Contains(WeaponMastery, names);
            Assert.Empty(names.Intersect(HersAlone));
            Assert.Empty(names.Intersect(ScrivenerLearnPlan.TravelLines));
        }

        foreach (var rung in LadderLoader.For(Hers).Rungs)
        {
            var lines = ScrivenerLearnPlan.LinesFor(rung, C, role: Hers);
            Assert.Equal(ScrivenerLearnPlan.LinesFor(rung, C), lines);
            Assert.Empty(HersAlone.Concat(ScrivenerLearnPlan.TravelLines).Except(lines.Select(l => l.Name)));
            Assert.Empty(lines.Intersect(C.RoleLines));
        }
    }

    /// <summary>
    /// The level VII lines a round casts stand in the skills the plans read, and no other does. By hand, from Focus 100 and Self 10: round(110 / 4) = 28, and 48 under Focus and Willpower; a mastery adds 40, the innate points 5. A round
    /// that casts every mastery reads as the bot's own always did.
    /// </summary>
    [Fact]
    public void The_skills_a_plan_reads_hold_the_lines_of_the_round_and_no_other()
    {
        const double Bar = 0.75;
        static bool None(string line, int level) => false;
        var q = new PlayerQualities { IsKnown = true };
        q.Ints[SkillRules.JackOfAllTradesProperty] = 1;
        q.Attributes[MageTemplate.Focus] = new AttributeDesc(MageTemplate.Focus, 0, 100, 0);
        q.Attributes[MageTemplate.Self] = new AttributeDesc(MageTemplate.Self, 0, 10, 0);
        foreach (var (skill, ranks) in new[] { (MageTemplate.CreatureEnchantment, 3), (MageTemplate.LifeMagic, 7), (MageTemplate.ItemEnchantment, 13) })
        {
            q.Skills[skill] = new SkillDesc(skill, (ushort)ranks, 1, SkillRules.TrainedClass, 0, 0, 0, 0);
        }

        (uint Creature, uint Life, uint Item) Read(BuffBotProfile? round, bool innate) => BuffReach.WalkUnder(q, Bar, None, round, innate) is { } r ? (r.Creature, r.Life, r.Item) : default;
        Assert.Equal((31u, 35u, 41u), Read(null, innate: false));
        Assert.Equal((51u, 55u, 61u), Read(BuffBotWire.Sword, innate: false));
        Assert.Equal((56u, 60u, 66u), Read(BuffBotWire.Sword, innate: true));
        Assert.Equal((91u, 95u, 101u), Read(BuffBotWire.All, innate: false));
        foreach (var round in BuffBotWire.Profiles.Where(p => !ReferenceEquals(p, BuffBotWire.Sword)))
        {
            Assert.Equivalent(BuffReach.Walk(q, Bar, None, bot: true), BuffReach.WalkUnder(q, Bar, None, round), strict: true);
        }

        Assert.True(His.PlansCountInnate);
        Assert.False(Hers.PlansCountInnate);
        var book = new Spellbook { IsKnown = true };
        Assert.Equal(66u, ScrivenerLearnPlan.Standing(q, book, C, LadderLoader.For(His), BuffBotWire.Sword, His)!.Item);
        Assert.Equal(101u, ScrivenerLearnPlan.Standing(q, book, C, LadderLoader.For(Hers), BuffBotWire.All)!.Item);
    }

    /// <summary>
    /// The level each scroll of the three lines that speak for his schools falls due at, with every trip made: the level its ranks are bought (<see cref="SwordsmanSpendTests"/>), none before it lands. Before 26 no mastery of his own
    /// stands, so the chance is counted here by hand as ACE rolls it. In the helm he starts with, which casts on him while he wears it, each is due sooner: the levels the ranks come at.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData("sword", false, "Impenetrability II at 5; Impenetrability III at 18; Impenetrability IV at 30")]
    [InlineData("sword", true, "Impenetrability II at 5; Impenetrability III at 18; Impenetrability IV at 30")]
    [InlineData("all", false, "Impenetrability II at 5; Impenetrability III at 10; Impenetrability IV at 20; Heavy Weapon Mastery Self IV at 26")]
    [InlineData("off", false, "Impenetrability I at 5; Armor Self I at 9; Armor Self II at 17; Impenetrability II at 17; Armor Self III at 22; Heavy Weapon Mastery Self III at 26; Impenetrability III at 26; Heavy Weapon Mastery Self IV at 33; Armor Self IV at 34; Impenetrability IV at 35")]
    [InlineData("off", true, "Impenetrability I at 5; Armor Self I at 9; Armor Self II at 10; Impenetrability II at 14; Armor Self III at 21; Impenetrability III at 22; Heavy Weapon Mastery Self III at 26; Heavy Weapon Mastery Self IV at 33; Armor Self IV at 34; Impenetrability IV at 35")]
    public void Each_scroll_of_his_own_buffs_falls_due_when_he_lands_it(string round, bool helm, string expected)
    {
        var bot = Round(round);
        var climb = new SpendClimb(fixture.Dats, Policies.Swordsman(), bot, helm: helm);
        int Bot(string line) => bot is not null && BuffBotCover.Covers(bot, line) ? BuffBotCover.Boost : 0;
        int Stands(string line) => Math.Max(Bot(line), helm ? Helm : 0);
        uint Raw(uint attribute) => climb.Qualities.Attributes[attribute].Start + climb.Qualities.Attributes[attribute].Ranks;
        var due = new List<string>();
        for (var level = 2; level <= 60; level++)
        {
            climb.To(level);
            foreach (var need in Plan(climb, level).Where(n => n.Kind == LearnNeedKind.Due))
            {
                var spell = need.Spell!;
                climb.H.State.Self.Spellbook.Learn(spell.SpellId);
                if (!His.Split.OwnBuffs!.Lines.Contains(need.Line.Name))
                {
                    continue;
                }

                due.Add(string.Create(CultureInfo.InvariantCulture, $"{spell.Name} at {level}"));
                if (level < 26)
                {
                    var skill = GearCasts.SkillOf(need.Line.School);
                    var formula = Math.Round((Raw(MageTemplate.Focus) + Stands("Focus Self") + Raw(MageTemplate.Self) + Stands("Willpower Self")) / 4.0, MidpointRounding.AwayFromZero);
                    var current = formula + climb.Qualities.Skills[skill].Ranks + Bot(MageTemplate.SkillName(skill) + " Mastery Self") + 5; // an Aluvian's innate points (CreatureSkill.GetAugBonus_Current @95ef426d)
                    Assert.True(SpellPlan.Chance((uint)current, spell.Power) >= LadderLoader.For(His).PlanBuffChance, $"{due[^1]}: {current} against {spell.Power}");
                }
            }
        }

        Assert.Equal(expected, string.Join("; ", due));
    }

    /// <summary>
    /// What he learns up to the levels he plays, with every trip made: the lines he casts on himself and the two that give him stamina and health, from the level Life Magic is trained. No spell for a creature, no recall, no mana line and
    /// no line that serves only his casts is planned at any level, by the plan or by the rule that files every spell of the shops.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData("sword", false, "Health to Stamina Self I at 9; Heal Self I at 9; Health to Stamina Self II at 10; Heal Self II at 10; Health to Stamina Self III at 24; Heal Self III at 24; Health to Stamina Self IV at 38; Heal Self IV at 38")]
    [InlineData("off", false, "Health to Stamina Self I at 9; Heal Self I at 9; Health to Stamina Self II at 17; Heal Self II at 17; Health to Stamina Self III at 22; Heal Self III at 22; Health to Stamina Self IV at 34; Heal Self IV at 34")]
    [InlineData("off", true, "Health to Stamina Self I at 9; Heal Self I at 9; Health to Stamina Self II at 10; Heal Self II at 10; Health to Stamina Self III at 21; Heal Self III at 21; Health to Stamina Self IV at 34; Heal Self IV at 34")]
    public void He_learns_his_own_buffs_and_his_two_life_lines_and_nothing_else(string round, bool helm, string expected)
    {
        string[] life = ["Health to Stamina Self", "Heal Self"];
        var climb = new SpendClimb(fixture.Dats, Policies.Swordsman(), Round(round), helm: helm);
        var due = new List<string>();
        for (var level = 2; level <= 60; level++)
        {
            climb.To(level);
            var plan = Plan(climb, level);
            Assert.All(plan, n => Assert.True(His.Casts(C.LineSpells(n.Line.Name).Select(s => s.SpellId)), $"{n.Line.Name} at {level}"));
            foreach (var need in plan.Where(n => n.Kind == LearnNeedKind.Due))
            {
                climb.H.State.Self.Spellbook.Learn(need.Spell!.SpellId);
                if (life.Contains(need.Line.Name))
                {
                    due.Add(string.Create(CultureInfo.InvariantCulture, $"{need.Spell.Name} at {level}"));
                }
            }
        }

        Assert.Equal(expected, string.Join("; ", due));
    }

    /// <summary>A trip goes for a scroll the visit buys: at each level the counters name one of the plan's own due scrolls while the plan has any, and none after it.</summary>
    [RequiresDatsTheory]
    [InlineData(false, "sword")]
    [InlineData(false, "off")]
    [InlineData(true, "all")]
    [InlineData(true, "off")]
    public void The_counters_call_a_trip_for_a_scroll_the_visit_buys(bool mage, string round)
    {
        var climb = new SpendClimb(fixture.Dats, mage ? Policies.Climber() : Policies.Swordsman(), Round(round));
        var state = climb.H.State;
        var trips = 0;
        for (var level = 2; level <= 60; level++)
        {
            climb.To(level);
            climb.H.R.Reducer.OnPrivateUpdate(climb.H.R.Context, new PrivateUpdateMsg(PrivateUpdateKind.PropertyInt, 1, PlayerQualities.CoinValueProperty, 10_000_000, default, default, default));
            Assert.True(state.Self.Spellbook.IsKnown);
            if (GroundOf(state.Policy.Role, level) is not var (rung, ground))
            {
                continue;
            }

            while (true)
            {
                var plan = EverySpellKeep.PlanNeeds(state, ground, rung, []).Where(n => n.Kind == LearnNeedKind.Due).Select(n => n.Spell!.SpellId).ToList();
                var due = new LogisticsCounters(ground, learnHolds: new LearnHolds()).LearnDue(state)?.Spell;
                Assert.Equal(plan.Count > 0, due is not null);
                if (due is null)
                {
                    break;
                }

                Assert.True(plan.Contains(due.SpellId), $"level {level}: the counters call for {due.Name} and the visit buys {string.Join(", ", plan.Select(id => C.Spell(id)!.Name))}");
                Assert.True(mage || His.Casts([due.SpellId]), due.Name);
                state.Self.Spellbook.Learn(due.SpellId);
                trips++;
            }
        }

        Assert.True(trips >= 20, $"{trips} scrolls");
    }

    /// <summary>A ground no rung of a ladder names (an alternate, a job's) is planned for as the rung of the character's level, by the counters and the visit alike, whichever ladder it climbs.</summary>
    [RequiresDatsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void On_a_ground_no_rung_names_the_rung_of_the_level_is_planned(bool mage)
    {
        const int Level = 20;
        var climb = new SpendClimb(fixture.Dats, mage ? Policies.Climber() : Policies.Swordsman(), bot: null);
        climb.To(Level);
        var state = climb.H.State;
        climb.H.R.Reducer.OnPrivateUpdate(climb.H.R.Context, new PrivateUpdateMsg(PrivateUpdateKind.PropertyInt, 1, PlayerQualities.CoinValueProperty, 10_000_000, default, default, default));
        var ladder = LadderLoader.For(state);
        var ground = Unnamed(ladder);
        var rung = ScrivenerLearnPlan.RungOf(ladder, ground.Key, state);
        Assert.Same(ladder.RungFor(Level), rung);
        var due = new LogisticsCounters(ground, learnHolds: new LearnHolds()).LearnDue(state);
        Assert.Contains(due!.Spell!.SpellId, EverySpellKeep.PlanNeeds(state, ground, rung!, []).Where(n => n.Kind == LearnNeedKind.Due).Select(n => n.Spell!.SpellId));
    }

    /// <summary>
    /// The scroll rule plans such a ground the same way, for the sale and for the loot of a fight: what it keeps on a rung's ground it keeps there. A level VII has no other keeper, since no scrivener sells it
    /// (<see cref="CarriedScrolls"/>). A character that climbs no ladder keeps none there.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void On_a_ground_no_rung_names_a_looted_level_VII_is_kept_to_be_read(bool mage)
    {
        const int Level = 32;
        var climb = new SpendClimb(fixture.Dats, mage ? Policies.Climber() : Policies.Swordsman(), bot: null);
        climb.To(Level);
        var state = climb.H.State;
        var spells = SpellTableData.Load(fixture.Dats).Spells;
        var seventh = state.Policy.Role.Buffs.LineNamed("Armor Self")!.Spells[6];
        var scroll = ScrollKeepRuleTests.Scroll(1, seventh.Name, seventh.Id);
        Assert.Null(CarriedScrolls.KeepReason(scroll, state.Self.Spellbook, state.Self.Qualities, spells));
        var (rungs, unnamed) = (GroundOf(state.Policy.Role, Level)!.Value.Ground, Unnamed(LadderLoader.For(state)));

        string? Sale(HuntingGround ground) => SaleContext.For(state, ground, null, spells).ScrollKeep(scroll);
        string? Loot(HuntingGround ground) => ScrollKeepRule.HookFor(() => state, ground.Key, spells)(scroll);
        Assert.NotNull(Sale(rungs));
        Assert.Equal((Sale(rungs), Sale(rungs), Sale(rungs)), (Sale(unnamed), Loot(rungs), Loot(unnamed)));

        state.Policy = CharacterPolicy.Other;
        Assert.Equal((null, null), (Sale(unnamed), Loot(unnamed)));
    }

    /// <summary>A level over the shops' last that he read from loot and lands is no reason to buy a lower one: the line is his own profile's, which hers does not hold.</summary>
    [RequiresDatsFact]
    public void A_looted_level_of_his_weapon_mastery_rules_out_a_lower_one()
    {
        const int Level = 60;
        var climb = new SpendClimb(fixture.Dats, Policies.Swordsman(), bot: null);
        climb.To(Level);
        climb.H.R.Reducer.OnPrivateUpdate(climb.H.R.Context, new PrivateUpdateMsg(PrivateUpdateKind.Skill, 1, MageTemplate.CreatureEnchantment, 0, default, default, new SkillDesc(MageTemplate.CreatureEnchantment, 300, 1, SkillRules.TrainedClass, 0, 0, 0, 0.0)));
        LearnNeed Need() => Plan(climb, Level).Single(n => n.Line.Name == WeaponMastery);
        Assert.Equal((LearnNeedKind.OffHome, 6), (Need().Kind, Need().Target)); // VI, sold at the Grand Masters' towns alone

        climb.H.State.Self.Spellbook.Learn(His.Buffs.LineNamed(WeaponMastery)!.Spells[6].Id);
        Assert.Equal(LearnNeedKind.Known, Need().Kind);
    }

    /// <summary>The every-spell rule files a buff line by the role: a line its profile casts is among its buffs, a line only the other role casts is with the rest. Read through the live inputs.</summary>
    [RequiresDatsFact]
    public void The_every_spell_rule_files_a_buff_line_by_the_role()
    {
        var spells = SpellTableData.Load(fixture.Dats).Spells;
        foreach (var policy in new[] { Policies.Swordsman(), Policies.Climber() })
        {
            var climb = new SpendClimb(fixture.Dats, policy, bot: null);
            climb.To(30);
            var state = climb.H.State;
            var input = EverySpellKeep.InputOf(state, GroundOf(policy.Role, 30)!.Value.Ground, spells, new SaleMemory(), [], new HashSet<uint>(), gearNeedsLore: false);
            EverySpellTier Tier(string line) => EverySpellPlan.Judge(input, EverySpellPlan.StockLine(C, line)).Tier;
            var his = policy.Role == His;
            Assert.Equal(his ? EverySpellTier.Buff : EverySpellTier.Rest, Tier(WeaponMastery));
            Assert.All(HersAlone, line => Assert.Equal(his ? EverySpellTier.Rest : line == HersAlone[0] ? EverySpellTier.Bootstrap : EverySpellTier.Buff, Tier(line))); // the mastery of a school she has trained is in her bootstrap
            Assert.Equal(EverySpellTier.Buff, Tier("Invulnerability Self"));
            Assert.Equal(EverySpellTier.Bootstrap, Tier("Focus Self"));
        }
    }

    /// <summary>A ground with scriveners at home that no rung of the ladder names.</summary>
    private static HuntingGround Unnamed(Ladder ladder) => GroundCatalog.All.First(g => g.Scriveners.Count > 0 && ladder.Rungs.All(r => ScrivenerLearnPlan.RungOf(ladder, g.Key, r.Band.From) is null));

    private static (LadderRung Rung, HuntingGround Ground)? GroundOf(CharacterRole role, int level) =>
        LadderLoader.For(role).Rungs.FirstOrDefault(r => r.Band.Holds(level)) is { } rung && ScrivenerLearnPlan.PlayedGround(rung) is { } key && GroundCatalog.TryGet(key) is { } ground ? (rung, ground) : null;

    private static IReadOnlyList<LearnNeed> Plan(SpendClimb climb, int level) =>
        GroundOf(His, level) is var (rung, ground) ? EverySpellKeep.PlanNeeds(climb.H.State, ground, rung, []) : [];
}
