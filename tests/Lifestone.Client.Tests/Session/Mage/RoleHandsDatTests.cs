using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Tests;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>The skill formulas <see cref="RoleHands"/> reads a wield requirement with, against the SkillTable.</summary>
public sealed class RoleHandsDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    [RequiresDatsTheory]
    [InlineData(FighterTemplate.HeavyWeapons)]
    [InlineData(FighterTemplate.Shield)]
    public void The_hands_skills_count_by_the_SkillTables_formula(uint skill)
    {
        var row = SkillTableData.Load(fixture.Dats).Skills.Single(s => s.Id == skill);
        output.WriteLine($"{row.Name}: {row.Formula}, from class {row.MinLevel}");
        Assert.Equal((row.Formula, row.MinLevel), RoleHands.FormulaOf(skill));
    }
}
