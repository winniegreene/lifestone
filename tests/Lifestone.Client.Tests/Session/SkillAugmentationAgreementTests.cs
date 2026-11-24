using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Tests.Session;

/// <summary>
/// Retail-gap S15, the row m3-skill-aug-bonus (verify only): the skill bonuses <see cref="SkillRules"/> takes from ACE (<c>CreatureSkill.GetAugBonus_Base</c> and <c>_Current</c>, @95ef426d) give the
/// numbers retail's <c>CACQualities::InqSkill</c> (11.6096 0x00593380) gives at every augmentation level 0 or 1, for every skill retail's groups name. Retail adds 365 on every skill, a flat 10 for
/// 300/301/302 (ACE 10 a level), the level of 390 (Enlightenment) on every skill whose advancement class is not untrained (the block at +0x0E6 of 11.6096's body, which 11.4186's 0x00592660 lacks),
/// a flat 5 for 326 (ACE 5 a level) and 2 x 344 on a specialised skill; its melee group is 41, 44, 45, 46, 49, missile 47, magic 31-34 and 43.
/// The differences that remain (levels above 1, ACE's retired skills) are docs/retail-ui.md section 23.2's.
/// </summary>
public sealed class SkillAugmentationAgreementTests
{
    private static readonly uint[] RetailSkills = [41, 44, 45, 46, 49, 47, 31, 32, 33, 34, 43, 6, 15, 24];

    // CACQualities::InqSkill's bonuses (the value form, raw false), re-expressed for one property set.
    private static uint Retail(PlayerQualities q, uint skill, uint advancementClass)
    {
        int Int(uint id) => q.TryGetInt(id, out var v) ? v : 0;
        uint total = (uint)Math.Max(Int(365), 0);
        if (Int(300) > 0 && skill is 41 or 44 or 45 or 46 or 49)
        {
            total += 10;
        }
        else if (Int(301) > 0 && skill is 47)
        {
            total += 10;
        }
        else if (Int(302) > 0 && skill is 31 or 32 or 33 or 34 or 43)
        {
            total += 10;
        }

        if (Int(390) > 0 && advancementClass != SkillRules.UntrainedClass)
        {
            total += (uint)Int(390);
        }

        if (Int(326) > 0)
        {
            total += 5;
        }

        if (advancementClass == SkillRules.SpecializedClass)
        {
            total += 2 * (uint)Math.Max(Int(344), 0);
        }

        return total;
    }

    [Fact]
    public void ACE_s_bonuses_equal_retail_s_at_every_level_0_or_1_combination()
    {
        uint[] properties = [300, 301, 302, 326, 344, 365, 390];
        for (var mask = 0; mask < 1 << properties.Length; mask++)
        {
            var q = new PlayerQualities();
            for (var b = 0; b < properties.Length; b++)
            {
                if ((mask & (1 << b)) != 0)
                {
                    q.Ints[properties[b]] = 1;
                }
            }

            foreach (var skill in RetailSkills)
            {
                foreach (var advancement in new[] { SkillRules.TrainedClass, SkillRules.SpecializedClass })
                {
                    var ace = SkillRules.AugBonusBase(q, skill, advancement) + SkillRules.AugBonusCurrent(q, advancement);
                    Assert.Equal(Retail(q, skill, advancement), ace);
                }
            }
        }
    }
}
