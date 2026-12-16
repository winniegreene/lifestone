using DatReaderWriter.Enums;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Magic;
using Lifestone.Data.Tests;
using Lifestone.ServerTools;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.BuffBot;

/// <summary>
/// The bot's portal spells against the retail dats: the ties and summon lines are Item Enchantment spells of the right kind, the kit trains Item Enchantment with credits the creation leaves, and the summon it picks is the
/// highest its Item Enchantment casts at the success bar. It prints each spell's power, mana and lifetime and the chances, the numbers the docs cite.
/// </summary>
public sealed class BotPortalDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    [RequiresDatsFact]
    public void The_ties_and_summons_are_item_enchantment_portal_spells_and_the_kit_casts_the_highest_it_lands()
    {
        var spells = SpellTableData.Load(fixture.Dats).Spells;
        var skills = SkillTableData.Load(fixture.Dats);
        var xp = XpTableData.Load(fixture.Dats);
        Assert.Equal(("Primary Portal Tie", SpellType.PortalLink), (spells[BotPortals.PrimaryTie].Name, spells[BotPortals.PrimaryTie].MetaSpellType));
        Assert.Equal(("Secondary Portal Tie", SpellType.PortalLink), (spells[BotPortals.SecondaryTie].Name, spells[BotPortals.SecondaryTie].MetaSpellType));

        var skill = BotKit.PortalSkill(skills, xp);
        output.WriteLine($"Item Enchantment, counted low at the cap: {skill}");
        foreach (var side in new[] { BuffBotPortalSide.Left, BuffBotPortalSide.Right })
        {
            foreach (var id in BotPortals.SummonLine(side).Append(BotPortals.TieSpell(side)))
            {
                var s = spells[id];
                Assert.Equal(MagicSchool.ItemEnchantment, s.School);
                output.WriteLine($"{id} {s.Name}: power {s.Power}, mana {s.BaseMana}, lifetime {s.PortalLifetime} s, chance {BuffBotSelf.Chance(skill, s.Power):P3}");
            }

            var line = BotPortals.SummonLine(side).Select(id => spells[id]).ToArray();
            Assert.All(line, s => Assert.Equal(SpellType.PortalSummon, s.MetaSpellType));
            Assert.All(line, s => Assert.Contains(side == BuffBotPortalSide.Left ? "Summon Primary Portal" : "Summon Secondary Portal", s.Name, StringComparison.Ordinal));
            var pick = BotPortals.Summon(spells, side, skill);
            Assert.Equal(line.Where(s => BuffBotSelf.Chance(skill, s.Power) >= BuffBotSelf.MinCastChance).MaxBy(s => s.Power), pick);
            Assert.True(pick.PortalLifetime > 0);
        }
    }

    [RequiresDatsFact]
    public void The_kit_trains_item_enchantment_learns_the_portal_spells_and_holds_their_foci_and_scarabs()
    {
        var spells = SpellTableData.Load(fixture.Dats).Spells;
        var plan = BotKit.Plan(CharGenData.Load(fixture.Dats), SkillTableData.Load(fixture.Dats), HeadlessCharacter.RetailSkillClasses(fixture.Dats, BotKit.ShoHeritage), XpTableData.Load(fixture.Dats), spells);
        output.WriteLine(plan.Describe());
        var train = Assert.Single(plan.Trains);
        Assert.Equal(MageTemplate.ItemEnchantment, train.Skill);
        Assert.InRange(train.Cost, 1, plan.CreditsLeft);
        Assert.Contains(plan.Raises, r => r.Kind == BotRaiseKind.Skill && r.Id == MageTemplate.ItemEnchantment && !r.Specialized);
        Assert.Contains(BotPortals.PrimaryTie, plan.Spells);
        Assert.Contains(BotPortals.SecondaryTie, plan.Spells);
        Assert.All(plan.Summons.Values, s => Assert.Contains(s.Id, plan.Spells));
        Assert.Contains(plan.Items, i => i.Wcid == 15269 && i.Own); // the Foci of Artifice: Item Enchantment (ACE HasFoci)
        foreach (var id in plan.Summons.Values.Select(s => s.Id).Append(BotPortals.PrimaryTie))
        {
            foreach (var (component, _) in GearKit.FociFormulaCounts(spells[id].Formula))
            {
                Assert.True(ComponentWeenies.TryGetByComponent(component, out var w));
                Assert.Contains(plan.Items, i => i.Wcid == w.Wcid && i.Own && i.Count >= 1);
            }
        }

        Assert.Empty(plan.Ties); // none until his settings name them
    }
}
