using Lifestone.Client.Session.Mage;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The owner's ruling of 2026-11-22: a piece that needs a defence skill is never picked up (<see cref="MageLootVerdict.DefenceSkill"/>), whatever its value or its great cantrips (live, sprint 15: 23 such pieces rode in her review
/// pack, 12,427 burden, a read-only SELECT). A quest's want is not left by it, and every other item goes by the rules as before.
/// </summary>
public sealed class MageLootDefenceSkillTests
{
    [Fact]
    public void A_piece_that_needs_a_defence_skill_is_left_whatever_its_value_or_cantrips_and_named()
    {
        var items = new[]
        {
            new MageLootItem(1, "Tenassa Leggings", 0x2, 14_370, 1726, KeepAside: "great cantrip", Look: true, GreatCantrip: true, DefenceSkill: "Melee Defense 260 (its magic)"),
            new MageLootItem(2, "Covenant Helm", 0x2, 22_891, 600, DefenceSkill: "Magic Defense 245"),
            new MageLootItem(3, "Gold Necklace", 0x8, 5_000, 30),
            new MageLootItem(4, "Quest Bracers", 0x2, 100, 50, KeepAside: MageLootRules.QuestWantPrefix + "9999", DefenceSkill: "Missile Defense 177 (its magic)"),
        };

        var plan = new MageLootRules().Plan("Corpse of Nubilous Golem", "Qwinnie", items, burden: 0, capacity: 20_000, freeSlots: 50);

        Assert.Equal(MageLootVerdict.DefenceSkill, plan.VerdictOf(1));
        Assert.Equal(MageLootVerdict.DefenceSkill, plan.VerdictOf(2));
        Assert.Equal(MageLootVerdict.Keep, plan.VerdictOf(3));
        Assert.Equal(MageLootVerdict.KeepAside, plan.VerdictOf(4)); // a quest's want is never left by it
        Assert.DoesNotContain(1u, plan.Kept);
        Assert.DoesNotContain(2u, plan.Kept);
        Assert.Contains(plan.DecisionLines(), l => l.Contains("Tenassa Leggings", StringComparison.Ordinal) && l.Contains("it needs Melee Defense 260 (its magic): a piece that needs a defence skill is never picked up", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(6, "Melee Defense 260 (its magic)")] // the live Tenassa Leggings: "its magic asks Melee Defense 260"
    [InlineData(7, "Missile Defense 260 (its magic)")] // the live Koujia Sleeves' kind
    [InlineData(21, null)] // a limit on another skill is not a defence
    public void The_magics_own_limit_on_a_defence_is_a_defence_skill_need(int limitSkill, string? need)
    {
        var appraisal = SelfEquipTests.Appraised(0x8C0E0021, new Dictionary<uint, int> { [SelfEquipJudge.ItemSkillLevelLimitInt] = 260, [SelfEquipJudge.AppraisalItemSkillInt] = limitSkill }, null, 2574);
        Assert.Equal(need, KeepAsideRule.DefenceSkillNeeded(appraisal));
    }

    /// <summary>A defence the role trains at its creation is no reason to leave a piece: the swordsman's Melee Defense. The other two stay one for him, and all three for a mage.</summary>
    [Theory]
    [InlineData(6, null, "Melee Defense 180", null, "Melee Defense 180 (its magic)")]
    [InlineData(7, "Missile Defense 180", "Missile Defense 180", "Missile Defense 180 (its magic)", "Missile Defense 180 (its magic)")]
    [InlineData(15, "Magic Defense 180", "Magic Defense 180", "Magic Defense 180 (its magic)", "Magic Defense 180 (its magic)")]
    public void Only_a_defence_the_role_does_not_train_keeps_a_piece_out(int skill, string? hisWield, string herWield, string? hisMagic, string herMagic)
    {
        var (his, hers) = (CantripPlan.Of(CharacterRole.Fighter), CantripPlan.Of(CharacterRole.WarMage));
        var wield = SelfEquipTests.Appraised(0x8C0E0022, new Dictionary<uint, int> { [158] = 2, [159] = skill, [160] = 180 }, null);
        var magic = SelfEquipTests.Appraised(0x8C0E0023, new Dictionary<uint, int> { [SelfEquipJudge.ItemSkillLevelLimitInt] = 180, [SelfEquipJudge.AppraisalItemSkillInt] = skill }, null, 2574);

        Assert.Equal(new List<string?> { hisWield, herWield, hisMagic, herMagic },
            new List<string?> { KeepAsideRule.DefenceSkillNeeded(wield, his), KeepAsideRule.DefenceSkillNeeded(wield, hers), KeepAsideRule.DefenceSkillNeeded(magic, his), KeepAsideRule.DefenceSkillNeeded(magic, hers) });
        Assert.Equal(herWield, KeepAsideRule.DefenceSkillNeeded(wield));
    }
}
