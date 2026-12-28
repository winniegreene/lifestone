using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Autopilot;
using Lifestone.Client.Tests.Session.Journey;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Magic;
using Lifestone.Data.Tests;
using Lifestone.Net.Messages;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The swordsman's experience and skill credits on the retail tables (docs/hazzard.md, "How he spends experience"): the level up job's spend run at every level from his creation (<see cref="SpendClimb"/>), under each round the buff
/// bot casts and under none. Beside it the war mage's spending, which a second role leaves as it was.
/// </summary>
public sealed class SwordsmanSpendTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private const int Top = 126;
    private const MageStatKind A = MageStatKind.Attribute, V = MageStatKind.Vital, S = MageStatKind.Skill;

    /// <summary>The levels the printed table shows.</summary>
    private static readonly int[] Shown = [5, 9, 14, 20, 26, 32, 40, 50, 59, 60, 80, 126];

    private static CharacterRole His => CharacterRole.Fighter;

    private static Ladder HisLadder => LadderLoader.For(His);

    /// <summary>The buff bot's round by its key, or null for <c>off</c>.</summary>
    private static BuffBotProfile? Round(string key) => key == "off" ? null : BuffBotWire.Profiles.Single(p => p.Key == key);

    private static bool Casts(BuffBotProfile? bot, string line) => bot is not null && BuffBotCover.Covers(bot, line);

    private static uint Value(PlayerQualities q, uint attribute) => q.Attributes[attribute].Start + q.Attributes[attribute].Ranks;

    private static long Spent(PlayerQualities q) => q.Attributes.Values.Sum(a => (long)a.Experience) + q.Vitals.Values.Sum(v => (long)v.Experience) + q.Skills.Values.Sum(s => (long)s.Experience);

    private static string Line(FormattableString line) => line.ToString(CultureInfo.InvariantCulture) + "\n";

    private static void AssertRecorded(string sha256, string text)
    {
        var read = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        Assert.True(read == sha256, $"the war mage's spending moved: {read} (recorded {sha256}). The text read now:\n{text}");
    }

    [RequiresDatsTheory]
    [InlineData("sword")]
    [InlineData("off")]
    [InlineData("all")]
    [InlineData("tusker")]
    public void He_spends_inside_the_limits_at_every_level_and_trains_Life_at_9_and_Creature_at_26(string round)
    {
        const uint AtlanSword = 325; // the raw Heavy Weapons a Minor Atlan Sword asks, the least of those that ask any (46091: SELECT weenie_properties_int types 158 to 160)
        var skills = SkillTableData.Load(fixture.Dats);
        uint Raw(PlayerQualities q, uint id) => skills.TryGetSkill(id, out var skill) && SkillRules.TryBase(q, id, skill.Formula, skill.MinLevel, out var value) ? value : throw new InvalidOperationException($"no skill {id}");
        string Shows(PlayerQualities q, uint id) => q.Skills[id].AdvancementClass < SkillRules.TrainedClass ? "-" : Raw(q, id).ToString(CultureInfo.InvariantCulture);
        uint[] columns = [FighterTemplate.HeavyWeapons, FighterTemplate.MeleeDefense, FighterTemplate.Shield, FighterTemplate.Healing, FighterTemplate.ItemEnchantment, FighterTemplate.LifeMagic, FighterTemplate.CreatureEnchantment];

        var climb = new SpendClimb(fixture.Dats, Policies.Swordsman(), Round(round));
        var free = Spent(climb.Qualities); // the server counts the ranks of a skill trained at creation as spent, and they never came off what he earned
        var sword = 0;
        output.WriteLine($"round {round}");
        output.WriteLine("level | earned | Str End Coo Qui Foc Self | Max Health | " + string.Join(", ", columns.Select(MageTemplate.SkillName)) + " | unspent");
        for (var level = 2; level <= Top; level++)
        {
            climb.To(level);
            var q = climb.Qualities;
            var earned = q.TotalExperience;
            Assert.Equal((long)climb.Table.XpForLevel(level), earned);
            Assert.All(q.Attributes, a => Assert.True(a.Value.Experience * 10L <= earned, $"level {level}: attribute {a.Key} cost {a.Value.Experience} of {earned}"));
            Assert.True(q.Vitals[MageTemplate.MaxHealth].Experience * 10L <= earned, $"level {level}: Max Health cost {q.Vitals[MageTemplate.MaxHealth].Experience} of {earned}");
            Assert.InRange(q.AvailableExperience * 10, 0, earned); // never more than there is, and never a tenth of it kept
            Assert.Equal(earned + free, Spent(q) + q.AvailableExperience);
            sword = sword == 0 && Raw(q, FighterTemplate.HeavyWeapons) >= AtlanSword ? level : sword;
            if (Shown.Contains(level))
            {
                var health = ClimberHealthRule.BaseHealth(Value(q, MageTemplate.Endurance), (int)q.Vitals[MageTemplate.MaxHealth].Ranks);
                output.WriteLine(string.Create(
                    CultureInfo.InvariantCulture,
                    $"{level,3} | {earned,13:N0} | {Value(q, MageTemplate.Strength),3} {Value(q, MageTemplate.Endurance),3} {Value(q, MageTemplate.Coordination),3} {Value(q, MageTemplate.Quickness),3} {Value(q, MageTemplate.Focus),3} {Value(q, MageTemplate.Self),3} | {health,3} | {string.Join(' ', columns.Select(id => Shows(q, id).PadLeft(3)))} | {q.AvailableExperience:N0}"));
            }
        }

        output.WriteLine($"raw Heavy Weapons first reaches {AtlanSword} at level {sword}");
        Assert.True(climb.Qualities.Vitals[MageTemplate.MaxHealth].Experience * 20L > climb.Qualities.TotalExperience, "Max Health is held to the mage's twentieth");
        var floors = climb.H.Log.Lines.Where(l => l.Contains("xp: health: now=", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(floors);
        Assert.All(floors, l => Assert.Contains(" pay_limit=10%", l, StringComparison.Ordinal));
        Assert.InRange(sword, 57, 62);
        Assert.Equal(new Dictionary<uint, int> { [FighterTemplate.LifeMagic] = 9, [FighterTemplate.CreatureEnchantment] = 26 }, climb.TrainedAt);
    }

    /// <summary>
    /// Which of his own lines ask for ranks, how many, and the level he has them at, in the helm he starts with. A line the round casts is never asked for. With an empty book nothing of his own stands on him, so the chance is counted here again as ACE rolls it:
    /// <c>CreatureSkill.Current</c> (CreatureSkill.cs:154-195) and <c>SkillCheck.GetMagicSkillChance</c> (SkillCheck.cs:19, @95ef426d) against the spell table's power.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData("sword", false, "Impenetrability II: 13 at 5; Impenetrability III: 53 at 18; Impenetrability IV: 88 at 30")]
    [InlineData("sword", true, "Impenetrability II: 13 at 5; Impenetrability III: 53 at 18; Impenetrability IV: 88 at 30")]
    [InlineData("all", false, "Impenetrability III: 21 at 10; Impenetrability IV: 61 at 20; Heavy Weapon Mastery Self IV: 53 at 26")]
    [InlineData("tusker", false, "Impenetrability III: 21 at 10; Impenetrability IV: 61 at 20; Heavy Weapon Mastery Self IV: 53 at 26")]
    [InlineData("off", false, "Armor Self II: 23 at 10; Impenetrability II: 20 at 14; Armor Self III: 62 at 21; Impenetrability III: 61 at 22; Heavy Weapon Mastery Self III: 56 at 26; Heavy Weapon Mastery Self IV: 96 at 34; Armor Self IV: 96 at 35; Impenetrability IV: 90 at 40")]
    [InlineData("off", true, "Armor Self II: 23 at 10; Impenetrability II: 20 at 14; Armor Self III: 62 at 21; Impenetrability III: 61 at 22; Heavy Weapon Mastery Self III: 56 at 26; Heavy Weapon Mastery Self IV: 94 at 33; Armor Self IV: 92 at 34; Impenetrability IV: 90 at 35")]
    public void The_ranks_his_own_buffs_need_are_bought_before_the_shares(string round, bool book, string expected)
    {
        var spells = SpellTableData.Load(fixture.Dats).Spells;
        var bot = Round(round);
        var climb = new SpendClimb(fixture.Dats, Policies.Swordsman(), bot, book, helm: true);
        double Chance(PlayerQualities q, ProfileLine line, int level, int ranks)
        {
            int Bot(string name) => Casts(bot, name) ? BuffBotCover.Boost : 0;
            const int Innate = 5; // an Aluvian's Jack of All Trades (PlayerFactory.cs:543-548, CreatureSkill.GetAugBonus_Current @95ef426d)
            const int Helm = 15; // Focus Self II and Willpower Self II, where the round casts no stronger
            var formula = Math.Round((Value(q, MageTemplate.Focus) + Math.Max(Helm, Bot("Focus Self")) + Value(q, MageTemplate.Self) + Math.Max(Helm, Bot("Willpower Self"))) / 4.0, MidpointRounding.AwayFromZero);
            var skill = formula + ranks + Bot(MageTemplate.SkillName(GearCasts.SkillOf(line.School)) + " Mastery Self") + Innate;
            return 1 - (1 / (1 + Math.Exp(0.07 * (skill - spells[line.Spells[level - 1].Id].Power))));
        }

        int Ranks(ProfileLine line) => climb.Qualities.Skills[GearCasts.SkillOf(line.School)].Ranks;
        var named = new HashSet<string>();
        var open = new List<(string Name, ProfileLine Line, int Level, int Ranks)>();
        var reached = new List<string>();
        for (var level = 2; level <= Top; level++)
        {
            var before = His.Buffs.Lines.ToDictionary(l => l.Name, Ranks);
            var logged = climb.H.Log.Lines.Count();
            climb.To(level);
            foreach (var said in climb.H.Log.Lines.Skip(logged).Where(l => l.Contains("xp: push: ", StringComparison.Ordinal) && l.Contains(" brings ", StringComparison.Ordinal)))
            {
                var name = said.Split(" brings ")[1].Split(" under the bar")[0];
                var (line, numeral) = (His.Buffs.LineNamed(name[..name.LastIndexOf(' ')])!, name[(name.LastIndexOf(' ') + 1)..]);
                Assert.False(Casts(bot, line.Name), said);
                if (named.Add(name) || open.RemoveAll(a => a.Name == name) > 0) // the last ask holds: Focus and Self bought meanwhile lower it
                {
                    open.Add((name, line, Enumerable.Range(2, BuffReach.PushTop - 1).Single(l => ScrivenerLearnPlan.Numeral(l) == numeral), int.Parse(said.Split("(ranks ")[1].TrimEnd(')'), CultureInfo.InvariantCulture)));
                }
            }

            foreach (var ask in open.Where(a => Ranks(a.Line) >= a.Ranks).ToList())
            {
                open.Remove(ask);
                reached.Add(string.Create(CultureInfo.InvariantCulture, $"{ask.Name}: {ask.Ranks} at {level}"));
                if (!book)
                {
                    Assert.True(Chance(climb.Qualities, ask.Line, ask.Level, ask.Ranks) >= HisLadder.PlanBuffChance, $"{ask.Name} does not land at level {level}");
                    Assert.True(Chance(climb.Qualities, ask.Line, ask.Level, before[ask.Line.Name]) < HisLadder.PlanBuffChance, $"{ask.Name} landed before level {level}");
                }
            }
        }

        output.WriteLine(string.Join("; ", reached));
        Assert.Equal(expected, string.Join("; ", reached));
    }

    /// <summary>The first of them by hand: creation's Focus 100 and Self 10 give round(110 / 4) = 28, and 48 under the bot's level VII Focus and Willpower lines; an Aluvian's innate points are 5; the line's power at II is 50.</summary>
    [RequiresDatsFact]
    public void Thirteen_ranks_of_Item_Enchantment_land_Impenetrability_II_three_times_in_four_and_level_5_pays_them()
    {
        var table = XpTableData.Load(fixture.Dats);
        var own = His.Split.OwnBuffs!;
        Assert.Equal(50u, SpellTableData.Load(fixture.Dats).Spells[His.Buffs.LineNamed("Impenetrability")!.Spells[1].Id].Power);
        Assert.Equal(0.754, SpellPlan.Chance(48 + 13 + 5, 50), 3);
        Assert.True(SpellPlan.Chance(48 + 12 + 5, 50) < HisLadder.PlanBuffChance);
        Assert.Equal(0.430, SpellPlan.Chance(28 + 13 + 5, 50), 3); // with no buff bot
        Assert.Equal(2_693u, table.TrainedSkillXpList[13]);
        Assert.InRange(table.TrainedSkillXpList[13] * 100UL, (table.XpForLevel(4) * (ulong)own.FirstPercent) + 1, table.XpForLevel(5) * (ulong)own.FirstPercent);
    }

    [RequiresDatsFact]
    public void The_line_that_speaks_for_a_school_has_the_power_of_every_buff_line_of_it()
    {
        var spells = SpellTableData.Load(fixture.Dats).Spells;
        uint Power(ProfileLine line, int level) => spells[line.Spells[level - 1].Id].Power;
        var own = His.Split.OwnBuffs!.Lines.Select(name => His.Buffs.LineNamed(name)!).ToList();
        Assert.Equal(His.Buffs.Lines.Where(l => l.IsBuff).Select(l => l.School).Distinct().Order(), own.Select(l => l.School).Order()); // one a school
        foreach (var line in own)
        {
            Assert.All(His.Buffs.Lines.Where(l => l.IsBuff && l.School == line.School), l => Assert.All(Enumerable.Range(2, BuffReach.PushTop - 1), level => Assert.Equal(Power(line, level), Power(l, level))));
        }
    }

    /// <summary>The credit order's rules for each role: a skill the mage never trains may be the swordsman's, and Alchemy comes last and only on a need for both.</summary>
    [RequiresDatsFact]
    public void The_skills_never_trained_are_the_roles_and_Alchemy_is_last_and_on_a_need()
    {
        foreach (var bot in new[] { true, false })
        {
            var creation = ClimberCreateScenario.PlanOf(His, fixture.Dats, bot);
            uint[] order = [FighterTemplate.LifeMagic, FighterTemplate.CreatureEnchantment];
            Assert.Equal(order, SkillCreditPlan.OrderOf(creation, needed: null, His).Select(l => l.Skill));
            Assert.Equal([.. order, MageTemplate.Alchemy], SkillCreditPlan.OrderOf(creation, id => id == MageTemplate.Alchemy, His).Select(l => l.Skill));
        }

        CreditLine[] defence = [new(MageTemplate.MeleeDefense, 1)];
        Assert.Equal(CreditStepKind.Done, SkillCreditPlan.Next(defence, 1, static _ => false, CharacterRole.WarMage).Kind);
        Assert.Equal(CreditStepKind.Train, SkillCreditPlan.Next(defence, 1, static _ => false, His).Kind);
    }

    /// <summary>
    /// The level up job over the scripted ACE, from the file's word to the send: the creation planned for the character's role from the dats, that role's order, and the next skill of it trained for exactly the credits it holds.
    /// The mage at 26 with Life Magic trained goes on to Item Enchantment.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(false, 9, 12, FighterTemplate.LifeMagic, "Life Magic 12, Creature Enchantment 8")]
    [InlineData(false, 26, 8, FighterTemplate.CreatureEnchantment, "Life Magic 12, Creature Enchantment 8")]
    [InlineData(true, 26, 8, FighterTemplate.ItemEnchantment, "Item Enchantment 8, Mana Conversion 6, Creature Enchantment 8")]
    public void The_level_up_job_trains_the_next_skill_of_the_roles_order(bool mage, int level, int credits, uint next, string order)
    {
        var policy = mage ? Policies.Climber() : Policies.Swordsman();
        var (world, job) = LevelUp(policy, level, credits, policy.Role.CreditOrderWithBot.SkipWhile(id => id != next));
        var sends = world.Trip.Vendor.H.Net;
        world.Run(job, until: _ => sends.Of(FakeSendKind.TrainSkill).Any());

        var sent = Assert.Single(sends.Of(FakeSendKind.TrainSkill));
        Assert.Equal((next, credits), (sent.Guid, sent.Index));
        Assert.Contains(world.Lines, l => l.Contains("ladder: credits: the creation left ", StringComparison.Ordinal) && l.EndsWith(": " + order, StringComparison.Ordinal));
    }

    /// <summary>
    /// The last skill of his order is a job's: from 60 the Atlan sword's errand has a roll against Alchemy in it, so 6 of the credits he has banked train it. A level before no job of his asks for it. The gem for his Shield stands before Alchemy in his order, so his file makes no trip for it here. The 28 credits are what the
    /// simulator's build has free at 60 (<see cref="SwordsmanSheet.At"/>).
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(59, false)]
    [InlineData(60, true)]
    public void He_trains_Alchemy_at_60_for_the_swords_roll(int level, bool trains)
    {
        var (world, job) = LevelUp(Policies.Swordsman(), level, credits: 28, [MageTemplate.Alchemy], errands: true);
        world.Trip.Vendor.State.OwnerFigures = OwnerFigures.Of(AutopilotSettingsFile.Parse("[Settings]\nspecialize_trips = 0\n").Settings);
        var sends = world.Trip.Vendor.H.Net;
        world.Run(job, until: a => sends.Of(FakeSendKind.TrainSkill).Any() || a.State == AutopilotState.Fight);

        Assert.Equal(trains ? [(MageTemplate.Alchemy, 6)] : [], sends.Of(FakeSendKind.TrainSkill).Select(s => (s.Guid, s.Index)));
        Assert.Equal(trains, world.Lines.Any(l => l.Contains($"ladder: job needs at level {level}: a roll needs Alchemy trained (jobs: ", StringComparison.Ordinal) && l.Contains("atlan-sword", StringComparison.Ordinal)));
    }

    /// <summary>The level up job on its ground of <paramref name="level"/>, with <paramref name="credits"/> free and <paramref name="untrained"/> not trained yet.</summary>
    private (AutopilotRig.ApWorld World, AutopilotScenario Job) LevelUp(CharacterPolicy policy, int level, int credits, IEnumerable<uint> untrained, bool errands = false)
    {
        var world = new AutopilotRig.ApWorld(LadderLoader.For(policy.Role).RungFor(level).GroundKey!, output, atHome: false);
        var h = world.Trip.Vendor.H;
        void Tell(PrivateUpdateKind kind, uint key, long value, SkillDesc skill = default) => h.R.Reducer.OnPrivateUpdate(h.R.Context, new PrivateUpdateMsg(kind, 1, key, value, default, default, skill));
        world.Level(level);
        Tell(PrivateUpdateKind.PropertyInt, PlayerQualities.AvailableSkillCreditsProperty, credits);
        foreach (var later in untrained)
        {
            Tell(PrivateUpdateKind.Skill, later, 0, new SkillDesc(later, 0, 1, HeadlessCharacter.UntrainedSkill, 0, 0, 0, 0.0));
        }

        var c = world.Context();
        return (world, new AutopilotScenario(
            new AutopilotOptions { Job = AutopilotJob.LevelUp, SelfBuffCutover = SelfBuffCutover.Off, LadderQuests = errands, CharacterPolicy = policy },
            world.Factory,
            new JourneyContext { Character = c.Character, Account = c.Account, Log = c.Log, Travel = c.Travel, Spells = c.Spells, Dungeon = c.Dungeon, Dats = fixture.Dats }));
    }

    /// <summary>Every level's total and odd amounts beside it.</summary>
    private static IEnumerable<(ulong Total, int Level)> Totals(XpTableData table) =>
        from level in Enumerable.Range(1, Top) from more in new ulong[] { 0, 1, 99, 777 } select (table.XpForLevel(level) + more, level);

    [RequiresDatsFact]
    public void His_plan_never_costs_more_than_there_is_and_keeps_less_than_a_rank_of_either_weapon_skill()
    {
        var table = XpTableData.Load(fixture.Dats);
        var cap = HisLadder.StatCap!;
        StatTarget[] buffs = [new(S, FighterTemplate.ItemEnchantment, "Item Enchantment", false, 88), new(S, FighterTemplate.LifeMagic, "Life Magic", false, 31)];
        StatTarget[] trained = [.. new[] { FighterTemplate.Shield, FighterTemplate.Healing, MageTemplate.Run, MageTemplate.Loyalty }.Select(id => new StatTarget(S, id, MageTemplate.SkillName(id), false, 0))];
        var plans = 0;
        foreach (var (total, level) in Totals(table))
        foreach (var untrained in new uint[][] { [], [FighterTemplate.CreatureEnchantment], [FighterTemplate.LifeMagic, FighterTemplate.CreatureEnchantment] })
        foreach (var floors in new[] { false, true })
        {
            var plan = MageSpendingPlanner.Compute(
                table, total, untrained, strengthFloorRanks: floors ? 13 : 0, healthFloor: floors ? BuildGrowth.HealthOnTheWay(table, HisLadder, His.CreationAttributes.Endurance, level) : null, cap: cap, beforeShares: floors ? [.. buffs.Where(b => !untrained.Contains(b.Id))] : null,
                everyAttribute: floors, skillFloor: floors ? trained : null, split: His.Split);
            var bought = plan.Targets.GroupBy(t => (t.Kind, t.Id)).ToDictionary(g => g.Key, g => g.MaxBy(t => t.Ranks)!);
            Assert.Equal(plan.Spent, bought.Values.Aggregate(0UL, (sum, t) => sum + t.XpList(table)[t.Ranks])); // counted again, each stat by its own price list
            Assert.Equal(total, plan.Spent + plan.Remainder);
            Assert.DoesNotContain(bought.Values, t => t.Kind == S && untrained.Contains(t.Id));
            Assert.All(bought.Values.Where(StatCap.Binds), t => Assert.True(t.XpList(table)[t.Ranks] <= Math.Max(total / 10, cap.GraceXp), $"{t} of {total}"));
            Assert.True(plan.Remainder < His.Split.Rest.Min(r => bought[r] is var t ? t.XpList(table)[t.Ranks + 1] - (ulong)t.XpList(table)[t.Ranks] : 0), $"{plan.Remainder} of {total} left");
            plans++;
        }

        output.WriteLine($"{plans} plans");
    }

    /// <summary>A plan prices each skill by the class the character holds it in: the share of one that a gem specialized is not counted by the trained list, whose ranks cost more.</summary>
    [RequiresDatsTheory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void Every_skill_of_a_plan_is_priced_by_the_class_it_is_held_in(bool mage, bool gem)
    {
        var climb = new SpendClimb(fixture.Dats, mage ? Policies.Climber() : Policies.Swordsman(), mage ? BuffBotWire.Default : BuffBotWire.Sword);
        climb.To(32);
        if (gem)
        {
            climb.Server.Specialize(FighterTemplate.Shield, 2);
        }

        var rule = new XpSpendRule(climb.Table, climb.H.R.Log, followLevel: true, everySkill: true);
        rule.Begin(climb.View);
        var skills = rule.Plan!.Targets.Where(t => t.Kind == S).ToList();
        Assert.Equal(!mage, skills.Any(t => t.Id == FighterTemplate.Shield));
        Assert.All(skills, t => Assert.True(t.Specialized == (climb.Qualities.Skills[t.Id].AdvancementClass >= SkillRules.SpecializedClass), t.ToString()));
    }

    /// <summary>
    /// The war mage's plan read from her role is the plan of her shares, for a ladder's character and for one that climbs none. All of them are one SHA-256 of a plain text recorded before a second role existed, so no dat table is
    /// copied here.
    /// </summary>
    [RequiresDatsFact]
    public void The_war_mages_split_gives_the_plans_recorded_from_her_shares()
    {
        const string Recorded = "2649215415b7c01c814c6e0c7315b4129f76db2b6d9ad436665bad3d91813703";
        var table = XpTableData.Load(fixture.Dats);
        var her = CharacterRole.WarMage;
        var text = new StringBuilder();
        foreach (var (total, level) in Totals(table))
        foreach (var untrained in new uint[][] { [], [.. MageTemplate.TrainedLater], [MageTemplate.CreatureEnchantment] })
        foreach (var (ladder, build) in new[] { (LadderLoader.WarMage, MageBuild.Traditional), (null, MageBuild.Gate126), ((Ladder?)null, MageBuild.Traditional) })
        {
            SpendingPlan Plan(MageShares? shares, SpendSplit? split) => MageSpendingPlanner.Compute(
                table, total, untrained, shares, build, healthFloor: ladder is null ? null : ClimberHealthRule.ProjectedBuy(table, ladder, level), cap: ladder?.StatCap, everyAttribute: ladder is not null, split: split);
            var byShares = Plan(MageTemplate.SharesFor(level, ladder is not null), null);
            var plan = Plan(null, ladder is not null ? her.Split : SpendSplit.At(her, level, capped: false, build));
            Assert.Equal(byShares.Targets, plan.Targets);
            text.Append(Line($"{total} {build} [{string.Join(',', untrained)}] {ladder is not null}: {plan.Spent} spent, {plan.Remainder} left: {string.Join("; ", plan.Targets)}"));
        }

        AssertRecorded(Recorded, text.ToString());
    }

    /// <summary>
    /// The war mage's climbs to 126 by the same record: every level's sheet and every raise. The climber's file, and the sprint's, whose creation swaps Endurance and Coordination.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData("climber", "off", "e3ac4c1a3c3beb2f43285f5a10383e4f8c099fa07a8b957a7edf64aa818a4348")]
    [InlineData("climber", "all", "c71c1ebe139eddd115a35451a347b0f14c955e40ce8649574e40c0d58f5dbf23")]
    [InlineData("sprint", "off", "957ed0a0bd550ab8eaea42941683228a22212e2b5c36f3091b9d06d6c05496ce")]
    [InlineData("sprint", "all", "829364ddf3a9fe7fb285a2148b2b5dd7a2e7f60c74c6b4d63ba5d71d5b20a643")]
    public void The_war_mage_spends_as_she_was_recorded(string file, string round, string sha256)
    {
        var climb = new SpendClimb(fixture.Dats, file == "sprint" ? Policies.ModelClimber() : Policies.Climber(), Round(round));
        var text = new StringBuilder();
        for (var level = 2; level <= Top; level++)
        {
            climb.To(level);
            var q = climb.Qualities;
            var attributes = string.Join(' ', q.Attributes.OrderBy(a => a.Key).Select(a => $"a{a.Key}={a.Value.Start + a.Value.Ranks}/{a.Value.Experience}"));
            var vitals = string.Join(' ', q.Vitals.OrderBy(v => v.Key).Select(v => $"v{v.Key}={v.Value.Ranks}/{v.Value.Experience}"));
            var trained = string.Join(' ', q.Skills.Where(s => s.Value.AdvancementClass > 1).OrderBy(s => s.Key).Select(s => $"s{s.Key}={s.Value.AdvancementClass}:{s.Value.Ranks}/{s.Value.Experience}"));
            text.Append(Line($"{level} earned {q.TotalExperience} left {q.AvailableExperience} credits {q.AvailableSkillCredits} | {attributes} | {vitals} | {trained}"));
        }

        foreach (var (kind, id, xp) in climb.Server.Raised)
        {
            text.Append(Line($"raise {kind} {id} {xp}"));
        }

        AssertRecorded(sha256, text.ToString());
    }

    /// <summary>
    /// The points a held caster asks are a mage's alone: the swordsman's spend does not ask that rule. An errand's roll and its wield goal are asked of both, and a goal for a skill he never trained buys nothing. The rules that weigh a
    /// rank against the skills the experience raises have no figure for a sword skill, so for him they say so loudly and buy nothing.
    /// </summary>
    [RequiresDatsFact]
    public void The_casters_rule_is_not_asked_of_him_and_the_weighing_rules_buy_nothing_unknown()
    {
        var terms = new WearTerms(LadderLoader.WarMage.WearScore, new CasterTerms(LadderLoader.WarMage.CasterScore, new CasterBolt("Ilservian's Flame", 35, 300), CasterAuras.None), 275, null, ArmourLines.None);
        var judge = new SelfEquipJudge([], 0x10, id => CantripRows.Of(id)?.Name, null).WithWear(terms);
        foreach (var policy in new[] { Policies.Climber(), Policies.Swordsman() })
        {
            var climb = new SpendClimb(fixture.Dats, policy, BuffBotWire.Sword);
            climb.To(54);
            var (q, mage, asked) = (climb.Qualities, policy.WarLadder, new List<string>());
            var rule = new XpSpendRule(
                climb.Table,
                climb.H.R.Log,
                followLevel: true,
                casterFacts: () => { asked.Add("caster"); return new CasterSpendFacts([], null, "none is measured"); },
                loreFacts: () => new LoreSpendFacts([new LoreWant(0x80000001, "Gold Ring", 250, SelfEquipKind.Wear, 5, 1)], 100, "100", judge.Context(new QualitiesSkills(q)), terms, 1_000_000, "the test's"),
                recipeFacts: () => { asked.Add("recipe"); return null; },
                wieldFacts: () => { asked.Add("wield"); return new WieldSpendFacts("atlan-wand", 46128, MageTemplate.WarMagic, 290, ByLevel: 55, FromLevel: 50, StartBase: 267); });
            rule.Begin(climb.View);

            Assert.Equal(mage ? ["caster", "recipe", "wield"] : ["recipe", "wield"], asked);
            Assert.Equal(mage, climb.H.Log.Lines.Any(l => l.Contains("xp: caster:", StringComparison.Ordinal)));
            Assert.Equal(mage, !climb.H.Log.Lines.Any(l => l.Contains("xp: wield: atlan-wand's wield", StringComparison.Ordinal) && l.EndsWith(", and War Magic is not trained: nothing is bought for it", StringComparison.Ordinal)));
            Assert.True(mage || rule.WieldDecision!.Targets is null);
            Assert.Equal(!mage, rule.LoreDecision!.Loud);
            Assert.Equal(!mage, rule.LoreDecision.Line.Contains("TODO(fighter-spend-worth)", StringComparison.Ordinal));

            var walks = new RunSpendFacts(new WalkRecord(0.25, 0.5), "the test's", 1_000_000, "the test's", judge, BotApplies: false, static _ => false);
            var run = RunSpend.Decide(climb.Table, q, walks, burden: 1_000, capacity: 15_000, pool: 5_000_000, owed: 0, LadderLoader.For(policy.Role).StatCap, allocation: 5_000_000, quicknessHere: 0, policy.Role.Split.Weighed);
            Assert.Equal(!mage, run.Loud);
            Assert.Equal(!mage, run.Line.Contains("TODO(fighter-spend-worth)", StringComparison.Ordinal));
            if (!mage)
            {
                Assert.Null(rule.LoreDecision.Target);
                Assert.Empty(run.Targets);
                Assert.Contains(climb.H.Log.Lines, l => l.StartsWith("WARN", StringComparison.Ordinal) && l.Contains("xp: lore:", StringComparison.Ordinal));
            }
        }
    }

    /// <summary>The town visit's spend and the level up job's are one rule: the same raises from the same pool.</summary>
    [RequiresDatsTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_trips_spend_buys_what_the_level_ups_does(bool mage)
    {
        const int Before = 29;
        SpendClimb Climbed()
        {
            var climb = new SpendClimb(fixture.Dats, mage ? Policies.Climber() : Policies.Swordsman(), BuffBotWire.Sword);
            climb.To(Before);
            return climb;
        }

        var (job, trip) = (Climbed(), Climbed());
        Assert.Equal(job.Server.Raised, trip.Server.Raised);
        var raised = trip.Server.Raised.Count;
        job.To(Before + 1);
        trip.Server.LevelUp(Before + 1, (long)(trip.Table.XpForLevel(Before + 1) - trip.Table.XpForLevel(Before)), SkillCreditPlan.GrantedAt(trip.Table, Before + 1));
        var failed = new List<string>();
        var context = new JourneyContext { Character = "Climber", Account = "test", Log = trip.H.R.Log, Travel = new J3aTravel(), Spells = new Dictionary<uint, SpellInfo>(), Dats = fixture.Dats };
        foreach (var _ in new VisitPreface(trip.View, context, static _ => { }, failed.Add, "trip").Spend())
        {
            trip.H.Tick(0.1);
            trip.Server.Pump();
            trip.H.Tick();
        }

        Assert.Empty(failed);
        Assert.True(trip.Server.Raised.Count > raised, "the trip raised nothing");
        Assert.Equal(job.Server.Raised, trip.Server.Raised);
    }

    /// <summary>What else reads the skills the experience raises: the projection of a mage's War Magic, the plan great cantrips are judged by and the pieces worth a look.</summary>
    [RequiresDatsFact]
    public void The_other_readers_of_the_split_follow_the_role()
    {
        const uint MajorHeavyWeapons = 2531, MajorWarMagic = 2534;
        var table = XpTableData.Load(fixture.Dats);
        var spells = SpellTableData.Load(fixture.Dats).Spells;
        Assert.NotNull(SpellPlan.PlanWarOf(table));
        Assert.Null(SpellPlan.PlanWarOf(table, His));
        Assert.Same(CantripPlan.Mage, CantripPlan.Of(CharacterRole.WarMage));
        foreach (var (policy, ideal, skills) in new (CharacterPolicy, uint, uint[])[]
        {
            (Policies.Climber(), MajorWarMagic, [MageTemplate.ManaConversion, MageTemplate.CreatureEnchantment, MageTemplate.ItemEnchantment, MageTemplate.LifeMagic, MageTemplate.WarMagic]),
            (Policies.Swordsman(), MajorHeavyWeapons, [FighterTemplate.MeleeDefense, FighterTemplate.Healing, FighterTemplate.CreatureEnchantment, FighterTemplate.ItemEnchantment, FighterTemplate.LifeMagic, FighterTemplate.HeavyWeapons, FighterTemplate.Shield]),
        })
        {
            var state = new SpendClimb(fixture.Dats, policy, bot: null).H.State;
            Assert.Equal(skills, CantripJudge.Of(state).Plan.Skills.Order());
            Assert.Equal([ideal], CantripLook.IdealOf(state, KeepAsideRuleTests.Appraised(0x80000001, null, MajorHeavyWeapons, MajorWarMagic), id => spells[id].Name).Select(v => v.SpellId));
        }
    }

    /// <summary>
    /// A build grown offline for his role beside the character that spent at every level with no buff bot: the same skills trained at the same levels, and the same ranks once the last buff level is paid, but for the order the raises
    /// came in.
    /// </summary>
    [RequiresDatsFact]
    public void A_build_of_his_role_grows_as_he_climbs()
    {
        const int LastBuffPaid = 38, Apart = 9;
        var table = XpTableData.Load(fixture.Dats);
        var creation = ClimberCreateScenario.PlanOf(His, fixture.Dats, buffBot: false);
        var climb = new SpendClimb(fixture.Dats, Policies.Swordsman(), bot: null);
        var build = new CharacterBuild("a swordsman", null, climb.Qualities.Attributes.ToDictionary(a => a.Key, a => a.Value.Start)) { Role = His };
        for (var level = 2; level <= Top; level++)
        {
            climb.To(level);
            var q = climb.Qualities;
            var grown = BuildGrowth.Grow(table, HisLadder, build, level, creation, strengthWant: 0, static (_, _) => false, prices: new CastPrices(climb.View.Spell, SpendClimb.Pieces(level)));
            Assert.Equal(climb.TrainedAt.Keys, grown.Trained);
            Assert.Null(grown.Open); // his plan counts the free ranks and both floors
            Assert.Equal(grown.Plan.Targets.Count, grown.Plan.Targets.DistinctBy(t => (t.Kind, t.Id)).Count());
            if (level >= LastBuffPaid)
            {
                Assert.All(q.Attributes, a => Assert.InRange(grown.RanksOf(A, a.Key) - (int)a.Value.Ranks, -Apart, Apart));
                Assert.All(q.Skills.Where(k => k.Value.AdvancementClass >= SkillRules.TrainedClass), k => Assert.InRange(grown.RanksOf(S, k.Key) - k.Value.Ranks, -Apart, Apart));
                Assert.InRange(grown.RanksOf(V, MageTemplate.MaxHealth) - (int)q.Vitals[MageTemplate.MaxHealth].Ranks, -Apart, Apart);
            }
        }
    }
}
