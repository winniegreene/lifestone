using DatReaderWriter.Enums;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Tests.Session.Mage;

public sealed class ElementPlanTests
{
    // Tabernacle, level 81: bare fire x0.30 with the Atlan beats the unboosted
    // x0.65 line. Only the latter benefits fully from its vulnerability.
    private static readonly CasterWar Atlan = CasterWar.OfWhole(1, "Atlan", e => e == "fire" ? 2.36 : 1,
        false, "fire cleaving", e => e == "fire" ? 2 : 1);

    private static SpellInfo? Spell(uint id)
    {
        if (WarSpellData.TryGet(id, out var bolt))
        {
            return WorldActionRig.Spell(id, SpellType.Projectile) with
            {
                BaseRangeConstant = 60, Power = 300, BaseMana = 35, Name = BoltElement.OfBolt(bolt.Id),
            };
        }

        return FightDebuffs.Spells.FirstOrDefault(s => s.Id == id) is { Id: > 0 } spell
            ? WorldActionRig.Spell(id, SpellType.Enchantment) with
            {
                School = MagicSchool.LifeMagic, BaseRangeConstant = 30, Power = spell.Power,
                BaseMana = spell.BaseMana, Name = spell.Name,
            } : null;
    }

    private static (BoltPick Bare, FightScenario.ElementPlan? Plan) Choose(uint wcid, double health = 575, uint mana = 400,
        double distance = 3, bool knows = true, bool stocked = true, bool opens = true, int cap = 7, uint life = 390,
        FightPicker? picker = null)
    {
        var lines = BoltElement.Lines(wcid, Spell, id => id is 2128 or 2122 or 2136 or 2140, 382, 0.95, 7, caster: Atlan);
        var s = new FightSnapshot
        {
            TargetGuid = 5, TargetHealthFraction = 1, TargetMaxHealth = health, TargetMagicDefense = 280,
            WarSkill = 382, LifeSkill = life, ManaConversion = 300, Mana = mana, ManaMax = 400, Distance = distance,
        };
        var book = new ForecastAttack(Spell, id => knows && id is 2162 or 2170 or 2172 or 2168, DebuffRows.Standard, 0.95, cap)
        {
            ShortOf = _ => stocked ? null : "missing component",
        };
        picker ??= new FightPicker(NullLogSink.Instance, "test") { Rows = book.Rows };
        return (lines[0], FightScenario.PlanElement(lines, wcid, Atlan, 200, s, book, picker, opens: opens));
    }

    [Theory]
    [InlineData(7095u, "acid", "Olthoi's Gift")]
    [InlineData(14516u, "electric", "Astyrrian's Gift")]
    public void A_known_opener_can_overturn_the_strongest_bare_bolt(uint wcid, string element, string opener)
    {
        var (bare, plan) = Choose(wcid);
        Assert.Equal("fire", bare.Element);
        Assert.Equal(element, plan?.Bolt.Element);
        Assert.Equal(opener, plan?.Opener);
    }

    [Fact]
    public void A_one_hit_kill_and_unavailable_openers_keep_the_bare_choice()
    {
        Assert.Null(Choose(7095, health: 10).Plan);
        Assert.Null(Choose(7095, mana: 1).Plan);
        Assert.Null(Choose(7095, distance: 45).Plan);
        Assert.Null(Choose(7095, knows: false).Plan);
        Assert.Null(Choose(7095, stocked: false).Plan);
        Assert.Null(Choose(7095, opens: false).Plan);
        Assert.Null(Choose(7095, cap: 6).Plan);
        Assert.Null(Choose(7095, life: 90).Plan);
    }

    [Fact]
    public void An_existing_vulnerability_counts_without_reopening_or_leaking_to_other_targets()
    {
        var picker = new FightPicker(NullLogSink.Instance, "test") { Rows = DebuffRows.Standard };
        picker.NoteLanded(5, DebuffKind.AcidVulnerability, 2.85, 200);
        var (_, plan) = Choose(7095, picker: picker, opens: false);
        Assert.Equal("acid", plan?.Bolt.Element);
        Assert.Null(plan?.Opener);
        Assert.Equal(1, picker.BoltMultiplier(6, "acid", 0));
        Assert.Equal(1, picker.BoltMultiplier(5, "acid", 201));
    }

    [Fact]
    public void Cleaving_and_vulnerability_take_the_stronger_factor_while_elemental_damage_still_applies()
    {
        var picker = new FightPicker(NullLogSink.Instance, "test");
        var s = new FightSnapshot { BoltCleaving = 2, BoltMeanDamage = 118 };
        Assert.Equal(118, picker.CasterOf(in s, 1.8).WarMeanDamage);
        Assert.Equal(2, picker.TargetOf(in s, 1.8).VulnerabilityMultiplier);
        Assert.Equal(118 * 2.85 / 2, picker.CasterOf(in s, 2.85).WarMeanDamage, 8);
        picker.NoteLanded(5, DebuffKind.FireVulnerability, 2.85, 100);
        Assert.Equal(2.85 / 2, picker.BoltMultiplier(5, "fire", 5, Atlan.Cleaving("fire")), 8);
        Assert.Equal(1, picker.BoltMultiplier(5, "cold", 5, Atlan.Cleaving("cold")));
    }
}
