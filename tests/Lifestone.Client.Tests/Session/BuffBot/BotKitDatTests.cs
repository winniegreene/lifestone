using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Credentials;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Magic;
using Lifestone.Data.Tests;
using Lifestone.ServerTools;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.BuffBot;

/// <summary>
/// M6 item 17 R2 (m6-plan.md section 3.3, D142, D143): the real buff bot's kit against the retail dats. The heritage is the Sho, the creation fits its credits, the raises are each list's top rank and cost its cumulative
/// entry, every spell it learns is in the spell table, and the foci formula of every spell it casts needs only what its outfit holds. The numbers it prints are the dats'; the live check of what ACE makes of them is R6's.
/// </summary>
public sealed class BotKitDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private BotKitPlan Plan()
    {
        var charGen = CharGenData.Load(fixture.Dats);
        return BotKit.Plan(charGen, SkillTableData.Load(fixture.Dats), HeadlessCharacter.RetailSkillClasses(fixture.Dats, BotKit.ShoHeritage), XpTableData.Load(fixture.Dats), SpellTableData.Load(fixture.Dats).Spells);
    }

    [RequiresDatsFact]
    public void Heritage_3_is_the_Sho_and_the_creation_fits_its_credits()
    {
        var charGen = CharGenData.Load(fixture.Dats);
        var heritage = charGen.GetHeritage(BotKit.ShoHeritage);
        Assert.Equal("Sho", heritage.Name);

        var plan = Plan();
        output.WriteLine(plan.Describe());
        Assert.True(plan.Intent.TryValidate(out var problem), problem);
        Assert.Equal(BotKit.ShoHeritage, plan.Intent.Heritage);
        Assert.Equal(heritage.AttributeCredits, plan.Intent.Strength + plan.Intent.Endurance + plan.Intent.Coordination + plan.Intent.Quickness + plan.Intent.Focus + plan.Intent.Self);
        Assert.Equal(BotKit.CreationOrder.Select(o => (o.Skill, o.Class)), plan.Picks.Select(p => (p.Skill, p.Class)));
        Assert.True(plan.CreditsLeft >= 0);
        Assert.Equal(HeadlessCharacter.SpecializedSkill, plan.Intent.SkillAdvancementClasses[(int)MageTemplate.CreatureEnchantment]);
        Assert.Equal(HeadlessCharacter.SpecializedSkill, plan.Intent.SkillAdvancementClasses[(int)MageTemplate.LifeMagic]);
        Assert.Equal(HeadlessCharacter.TrainedSkill, plan.Intent.SkillAdvancementClasses[(int)MageTemplate.ManaConversion]);
        Assert.Equal(TestAccounts.BuffBotCharacter, plan.Intent.Name);
    }

    [RequiresDatsFact]
    public void Each_raise_is_its_lists_top_rank_and_the_kit_fits_one_xp_request()
    {
        var xp = XpTableData.Load(fixture.Dats);
        var plan = Plan();
        foreach (var raise in plan.Raises)
        {
            var list = raise.Kind switch
            {
                BotRaiseKind.Attribute => xp.AttributeXpList,
                BotRaiseKind.Vital => xp.VitalXpList,
                _ => raise.Id is MageTemplate.ManaConversion or MageTemplate.ItemEnchantment ? xp.TrainedSkillXpList : xp.SpecializedSkillXpList,
            };
            Assert.Equal(list.Count - 1, raise.Ranks);
            Assert.Equal((long)list[^1], raise.Xp);
            output.WriteLine($"{raise.Name}: +{raise.Ranks} ranks, {raise.Xp:N0} xp");
        }

        Assert.Contains(plan.Raises, r => r.Kind == BotRaiseKind.Attribute && r.Id == MageTemplate.Strength); // the bank's size (BotKit: 150 burden a point, refused past three times that)
        output.WriteLine($"in all {plan.Xp:N0} xp (the level cap needs {xp.CharacterLevelXpList[^1]:N0} total)");
        Assert.InRange(plan.Xp, 1, 999_999_999_999); // the xp verb's one request (ToolRequestParser.ParseXp)
    }

    [RequiresDatsFact]
    public void At_the_cap_its_magic_skills_formula_part_is_the_dats_over_its_raised_attributes()
    {
        var xp = XpTableData.Load(fixture.Dats);
        var skills = SkillTableData.Load(fixture.Dats);
        var top = (uint)(xp.AttributeXpList.Count - 1);
        var focus = MageTemplate.HighAttribute + top;
        var self = MageTemplate.HighAttribute + top;
        foreach (var id in new[] { MageTemplate.CreatureEnchantment, MageTemplate.LifeMagic, MageTemplate.ManaConversion })
        {
            Assert.True(skills.TryGetSkill(id, out var entry));
            Assert.True(entry.Formula.TryCalculate(focus, self, out var part));
            var ranks = id == MageTemplate.ManaConversion ? xp.TrainedSkillXpList.Count - 1 : xp.SpecializedSkillXpList.Count - 1;
            output.WriteLine($"{entry.Name}: Focus {focus}, Self {self}: formula part {part}, ranks {ranks} (the class's own bonus is ACE's, read live in R6)");
            Assert.True(part > 0);
        }
    }

    [RequiresDatsFact]
    public void Koji_learns_all_player_spells_and_outfits_only_his_rotation()
    {
        var spells = SpellTableData.Load(fixture.Dats).Spells;
        var plan = Plan();
        Assert.All(plan.Spells, id => Assert.True(spells.ContainsKey(id), $"spell {id}"));
        Assert.Equal(plan.Spells.Count, plan.Spells.Distinct().Count());
        Assert.All(ScrollSpells.Default.Ids, id => Assert.Contains(id, plan.Spells));
        Assert.All(BuffBotWire.AllSpells, id => Assert.Contains(id, plan.Spells));
        Assert.Contains(2270u, plan.Spells);
        Assert.Contains(3512u, plan.Spells);
        Assert.Contains(4499u, plan.Spells);
        Assert.Contains(4500u, plan.Spells);
        Assert.Contains(8u, plan.Spells); // Harm Self I is in ACE's player list but has no scroll.
        Assert.True(plan.Spells.Count > PlayerTools.MaxSpellIds);

        var own = plan.Items.Where(i => i.Own).ToDictionary(i => i.Wcid, i => i.Count);
        Assert.Equal(1, own[15268]); // the Foci of Enchantment: Creature Enchantment
        Assert.Equal(1, own[15270]); // the Foci of Verdancy: Life Magic
        Assert.Equal(BuffBotWire.RestockTo, own[BuffBotWire.TaperWcid]);
        Assert.Equal(BuffBotWire.OutfitScarabs, own[BuffBotWire.FeeWcid]);
        Assert.Equal((int)BuffBotWire.OutfitPyreals, own[BotKit.PyrealWcid]);
        Assert.Equal((20630u, 50), (BotKit.NoteWcid, own[BotKit.NoteWcid])); // the MMD notes
        Assert.All(BuffBotWire.Worn, w => Assert.Contains(plan.Items, i => i.Wcid == w && !i.Own));
        Assert.Contains(plan.Items, i => i.Wcid == BotKit.PackWcid && !i.Own);
        Assert.Contains(plan.Items, i => i.Wcid == BotKit.CasterWcid && !i.Own); // worn in the hand: ACE refuses the magic mode without a caster
        output.WriteLine(string.Join("; ", plan.Items.Select(i => $"{i.Wcid} x{i.Count} {i.What}{(i.Own ? " (side pack)" : string.Empty)}")));
    }
}
