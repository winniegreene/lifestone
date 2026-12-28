using DatReaderWriter.Enums;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Tests;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>What kind of climber a character is (<see cref="CharacterRole"/>): the war mage's role hands out the objects the engine always used, and <c>plays_as = fighter</c> gives the swordsman his own.</summary>
public sealed class CharacterRoleTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private static readonly Dictionary<uint, int> Trained = new()
    {
        [FighterTemplate.MeleeDefense] = 10, [FighterTemplate.HeavyWeapons] = 6, [FighterTemplate.Shield] = 2, [FighterTemplate.Healing] = 6,
        [FighterTemplate.ItemEnchantment] = 8, [FighterTemplate.LifeMagic] = 12, [FighterTemplate.CreatureEnchantment] = 8, [MageTemplate.Alchemy] = 6,
    };

    private static MageTemplate.ClimberCreationPlan Creation(int credits) => MageTemplate.PlanCreation(CharacterRole.Fighter, credits, id => Trained[id], id => 2 * Trained[id], buffBot: true);

    public static TheoryData<string> Mages() => ["climber", "model", "test", "other"];

    [Theory]
    [MemberData(nameof(Mages))]
    public void A_war_mage_and_a_character_of_no_role_keep_the_objects_the_engine_always_used(string who)
    {
        var policy = who switch { "climber" => Policies.Climber(), "model" => Policies.ModelClimber(), "test" => Policies.TestClimber(), _ => CharacterPolicy.Other };
        var role = policy.Role;
        Assert.Same(CharacterRole.WarMage, role);
        Assert.Same(LadderLoader.WarMage, LadderLoader.For(role));
        Assert.Same(LadderLoader.WarMage, new AutopilotOptions().RoleLadder);
        Assert.Same(BuffProfiles.Climber, role.Buffs);
        Assert.Same(KeepAsideRule.ClimberDefault, role.KeepAside);
        Assert.Same(MageTemplate.ClimberCreationOrder, role.CreditOrderFor(buffBot: false));
        Assert.Same(MageTemplate.ClimberCreationOrderWithBot, role.CreditOrderFor(buffBot: true));
        Assert.Equal((RoleAttack.WarBolt, AccountFormula.Bit(MagicSchool.LifeMagic) | AccountFormula.Bit(MagicSchool.WarMagic)), (role.Attack, role.StarterFociMask));
        Assert.Null(role.CreationRefusal(MageTemplate.PlanCreation(role, 0, _ => 1, _ => 2, buffBot: true))); // her creation is judged by its own check, as before
    }

    [Fact]
    public void A_fighters_file_gives_what_climbing_the_ladder_gives_and_nothing_that_is_the_war_mages_own()
    {
        var policy = Policies.Swordsman();
        Assert.Same(CharacterRole.Fighter, policy.Role);
        Assert.Equal(RoleAttack.Swing, policy.Role.Attack);
        Assert.Equal((true, true, true, true, true), (policy.PlaysLadder, policy.StarterFoci, policy.BuffsByPlay, policy.SuppliesScrolls, policy.CheatFree));
        Assert.Equal((false, false, false, false), (policy.WarLadder, policy.ManaBySum, policy.ScenarioMage, policy.BanksWithBuffBot));
        Assert.Same(KeepAsideRule.FighterDefault, policy.KeepAsideDefault);
        Assert.Same(BuffProfiles.Swordsman, BuffProfiles.For("Someone", policy));
        Assert.Equal("fighter", LadderLoader.For(new GameState { Policy = policy }).Key);
        Assert.False(Policies.Of("plays_as = fighter").BanksWithBuffBot); // the key's default is on: a swordsman's file that leaves it out reads off
    }

    [Theory]
    [InlineData("climber", true)]
    [InlineData("fighter", true)]
    [InlineData("other", false)]
    public void The_level_up_job_plays_every_role_that_climbs_and_refuses_the_rest_by_name(string word, bool plays)
    {
        var refusal = AutopilotHostLogic.PolicyRefusal(new AutopilotOptions { Job = AutopilotJob.LevelUp, Climber = "Someone", CharacterPolicy = Policies.Of("plays_as = " + word) });
        Assert.Equal(plays, refusal is null);
    }

    [Fact]
    public void The_swordsman_casts_the_climbers_lines_in_their_order_with_his_weapon_in_place_of_war_magic()
    {
        var hers = BuffProfiles.Climber.BuffOrder.Select(l => l.Name).ToList();
        var his = BuffProfiles.Swordsman.BuffOrder.Select(l => l.Name).ToList();
        string[] forCasts = ["Creature Enchantment Mastery Self", "Life Magic Mastery Self", "Item Enchantment Mastery Self", "Mana Mastery Self", "Mana Renewal Self"];
        var expected = hers.Where(n => BuffProfiles.Climber.LineNamed(n)!.Role != ProfileRole.ItemBuffWand && n != "Fealty Self" && !forCasts.Contains(n))
            .Select(n => n == "War Magic Mastery Self" ? FighterProfile.HeavyMasteryLineName : n)
            .OrderBy(n => n is "Focus Self" or "Willpower Self" ? 2 : BuffProfiles.SwordsmanFirst.Contains(n) ? 0 : 1); // what serves his rests and his swings first, what serves his casts alone last
        Assert.Equal(expected, his);
        Assert.Contains(FighterProfile.HeavyMasteryLineName, his);
        Assert.Empty(forCasts.Except(hers));
        Assert.DoesNotContain(BuffProfiles.Swordsman.Lines, l => l.Role is ProfileRole.WarBolt or ProfileRole.WarOption or ProfileRole.ItemBuffWand);
        Assert.All(BuffProfiles.Swordsman.BuffOrder, l => Assert.True(l.ByPlay, l.Name)); // he learns them from scrolls: none is taught
        Assert.Empty(BuffProfiles.Swordsman.SpellsToLearn);
    }

    [Fact]
    public void The_buff_bots_sword_round_covers_his_own_lines_by_both_their_names()
    {
        foreach (var line in BuffBotWire.Sword.Lines.Where(l => BuffProfiles.Swordsman.LineNamed(l.Line) is not null))
        {
            Assert.True(BuffBotCover.Covers(BuffBotWire.Sword, line.Line), line.Line);
            Assert.True(BuffBotCover.Covers(BuffBotWire.Sword, BuffProfiles.Swordsman.LineNamed(line.Line)!.DatRoot), line.Line);
        }

        Assert.True(BuffBotCover.Covers(BuffBotWire.Sword, FighterProfile.HeavyMasteryLineName));
        Assert.False(BuffBotCover.Covers(BuffBotWire.Default, FighterProfile.HeavyMasteryLineName)); // the round a mage asks for has none
    }

    [Fact]
    public void Fifty_two_credits_buy_the_swordsmans_creation_and_fewer_refuse_it_by_name()
    {
        var plan = Creation(52);
        Assert.Equal(
            [(FighterTemplate.MeleeDefense, HeadlessCharacter.SpecializedSkill), (FighterTemplate.HeavyWeapons, HeadlessCharacter.SpecializedSkill), (FighterTemplate.Shield, HeadlessCharacter.TrainedSkill), (FighterTemplate.Healing, HeadlessCharacter.TrainedSkill), (FighterTemplate.ItemEnchantment, HeadlessCharacter.TrainedSkill)],
            plan.Paid.Select(p => (p.Skill, p.Class)));
        Assert.Equal((4, null), (plan.Left, CharacterRole.Fighter.CreationRefusal(plan)));
        Assert.Contains("Item Enchantment trained", CharacterRole.Fighter.CreationRefusal(Creation(47)), StringComparison.Ordinal); // no starter pack is given twice: the deletion before a creation waits for this
        Assert.Contains("Heavy Weapons specialised", CharacterRole.Fighter.CreationRefusal(Creation(31)), StringComparison.Ordinal);
    }

    [RequiresDatsFact]
    public void With_the_dats_the_swordsman_is_an_Aluvian_man_with_Strength_Coordination_and_Focus_100_whose_credits_train_Life_at_9_and_Creature_at_26()
    {
        var plan = ClimberCreateScenario.PlanOf(CharacterRole.Fighter, fixture.Dats, buffBot: true);
        Assert.Equal((52, 4, null), (plan.Credits, plan.Left, CharacterRole.Fighter.CreationRefusal(plan)));

        var intent = MageTemplate.ClimberCreationIntent("Someone", HeadlessCharacter.RetailSkillClasses(fixture.Dats), plan, Policies.Swordsman());
        Assert.Equal((1u, 1u), (intent.Heritage, intent.Gender));
        Assert.Equal((100u, 10u, 100u, 10u, 100u, 10u), (intent.Strength, intent.Endurance, intent.Coordination, intent.Quickness, intent.Focus, intent.Self));
        Assert.Equal(HeadlessCharacter.SpecializedSkill, intent.SkillAdvancementClasses[(int)FighterTemplate.MeleeDefense]);
        Assert.Equal(HeadlessCharacter.UntrainedSkill, intent.SkillAdvancementClasses[(int)MageTemplate.WarMagic]);

        var schedule = SkillCreditPlan.Schedule(XpTableData.Load(fixture.Dats), SkillCreditPlan.OrderOf(plan), plan.Left, 126);
        Assert.Equal([(FighterTemplate.LifeMagic, 9), (FighterTemplate.CreatureEnchantment, 26)], schedule.Select(s => (s.Skill, s.Level)));
    }

    /// <summary>What the plan asks with the credits of <paramref name="level"/> (<c>XpTable</c>) less what Life Magic and Creature Enchantment took.</summary>
    [RequiresDatsTheory]
    [InlineData(31, false, false, "wait for 1 credits: Shield specialized costs 2, the character has 1")]
    [InlineData(32, false, false, "specialize Shield by its warden's gem for 2 of 2 credits")]
    [InlineData(33, false, false, "specialize Shield by its warden's gem for 2 of 2 credits")] // the errand has not been run: the credits are kept
    [InlineData(33, true, false, "wait for 6 credits: Alchemy costs 6, the character has 0")] // the gem took its two
    [InlineData(33, false, true, "wait for 4 credits: Alchemy costs 6, the character has 2")] // the errand was given up: the two go to what follows
    public void The_credits_of_32_are_kept_for_the_shields_gem_before_anything_a_job_needs(int level, bool specialized, bool givenUp, string says)
    {
        var plan = ClimberCreateScenario.PlanOf(CharacterRole.Fighter, fixture.Dats, buffBot: true);
        Assert.Equal([new GemLine(FighterTemplate.Shield, 2)], plan.ByGem);

        CreditStep Step(Func<uint, bool>? needed) => SkillCreditPlan.Next(
            SkillCreditPlan.OrderOf(plan, needed, CharacterRole.Fighter, gems: _ => !givenUp),
            SkillCreditPlan.EarnedThrough(XpTableData.Load(fixture.Dats), plan.Left, level) - 12 - 8 - (specialized ? 2 : 0),
            id => id != MageTemplate.Alchemy, CharacterRole.Fighter, specialized: id => specialized && id == FighterTemplate.Shield);
        Assert.Equal(says, Step(static id => id == MageTemplate.Alchemy).ToString());
        Assert.Equal(specialized || givenUp ? CreditStepKind.Done : says.StartsWith("wait", StringComparison.Ordinal) ? CreditStepKind.Wait : CreditStepKind.Specialize, Step(null).Kind); // with no job's need they bank
    }

    [Fact]
    public void Every_gem_a_plan_names_is_for_a_skill_the_role_trains_and_no_plan_of_a_mages_names_one()
    {
        Assert.Empty(CharacterRole.WarMage.SpecializedByGem);
        Assert.Empty(MageTemplate.PlanClimberCreation(52, _ => 8, _ => 16).ByGem);
        Assert.All(CharacterRole.Fighter.SpecializedByGem, s => Assert.Contains(s, CharacterRole.Fighter.TrainedAtCreation.Concat(CharacterRole.Fighter.CreditOrder)));

        // The gem's line stands behind the trained lines, the cost is the gem's own, and it says which of the two a line is.
        var order = SkillCreditPlan.OrderOf(Creation(52), static _ => true, CharacterRole.Fighter, gems: static _ => true);
        Assert.Equal(["Life Magic 12", "Creature Enchantment 8", "Shield specialized 2", "Alchemy 6"], order.Select(l => l.Words()));
        Assert.Contains("Creature Enchantment, Shield specialized by its warden's gem, then the credits bank", MageTemplate.OrderLine(CharacterRole.Fighter, buffBot: true), StringComparison.Ordinal);
        Assert.DoesNotContain("gem", MageTemplate.ClimberOrderLine(buffBot: true), StringComparison.Ordinal);
    }
}
