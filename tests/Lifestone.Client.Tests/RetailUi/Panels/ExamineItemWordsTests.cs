using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.Tests.RetailUi.TestSupport;
using Lifestone.Data.Tests;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The item window's word tables and number formats (<see cref="ExamineItemWords"/>), each against the 11.6096 function it re-expresses: <c>AppraisalSystem::SkillToString</c> 0x005B5AE0, <c>ClothingPriorityToString</c> 0x005B5FE0,
/// <c>LockpickSuccessPercentToString</c> 0x005B56B0, <c>InqPluralizedGemName</c> 0x005B68B0, <c>ExperienceSystem::ItemTotalXPToLevel</c> 0x005C9190 and <c>ItemLevelToTotalXP</c> 0x005C90E0, and
/// <c>ItemExamineUI::Appraisal_ShowWeaponAndArmorData</c> 0x004B1780 and <c>Appraisal_ShowDescription</c> 0x004B75B0.
/// </summary>
public sealed class ExamineItemWordsTests
{
    [Theory]
    [InlineData(0x2C, "Heavy Weapons")]
    [InlineData(0x13, "Person Appraisal")] // the client's own name, not the SkillTable's
    [InlineData(0x1B, "Creature Appraisal")]
    [InlineData(0x29, "Two Handed Combat")]
    [InlineData(0x11, "Spellcraft")]
    [InlineData(0x35, "Challenge")]
    [InlineData(0x36, "Summoning")]
    [InlineData(0x30, null)] // Shield: no entry, so no "Skill:" line
    [InlineData(0x37, null)]
    [InlineData(0, null)]
    public void The_weapon_skill_table_is_the_clients_own(int skill, string? name) => Assert.Equal(name, ExamineItemWords.SkillToString(skill));

    [Theory]
    [InlineData(1, " (Unarmed Weapon)")]
    [InlineData(2, " (Sword)")]
    [InlineData(8, " (Bow)")]
    [InlineData(10, " (Thrown)")]
    [InlineData(11, "")]
    public void The_weapon_type_suffix(int type, string suffix) => Assert.Equal(suffix, ExamineItemWords.WeaponTypeSuffix(type));

    [Theory]
    [InlineData(0x4000u, "Covers Head")]
    [InlineData(0x8u | 0x400u, "Covers Chest")]
    [InlineData(0x400u | 0x800u | 0x1000u | 0x2000u, "Covers Chest, Abdomen, Upper Arms, Lower Arms")] // a hauberk's outer layer
    [InlineData(0x8000u, "Covers Hands")]
    [InlineData(0x2u | 0x4u | 0x10000u, "Covers Upper Legs, Lower Legs, Feet")]
    [InlineData(0x1u, null)] // a bit no part reads
    [InlineData(0u, null)]
    public void Coverage_names_the_parts_in_retails_order(uint priority, string? text) => Assert.Equal(text, ExamineItemWords.CoverageText(priority));

    [Theory]
    [InlineData(-1, null)]
    [InlineData(0, "impossible")]
    [InlineData(1, "ridiculously difficult")]
    [InlineData(4, "ridiculously difficult")]
    [InlineData(5, "extremely difficult")]
    [InlineData(15, "quite difficult")]
    [InlineData(35, "difficult")]
    [InlineData(50, "challenging")]
    [InlineData(70, "mildly challenging")]
    [InlineData(85, "easy")]
    [InlineData(94, "easy")]
    [InlineData(95, "trivial")]
    [InlineData(100, "trivial")]
    public void The_lockpick_word_at_each_threshold(int percent, string? word) => Assert.Equal(word, ExamineItemWords.LockpickWord(percent));

    [Fact]
    public void Attuned_and_bonded_words()
    {
        Assert.Equal("Attuned", ExamineItemWords.AttunedWord(1));
        Assert.Equal("Attuned", ExamineItemWords.AttunedWord(2));
        Assert.Null(ExamineItemWords.AttunedWord(0));
        Assert.Equal("Destroyed on Death", ExamineItemWords.BondedWord(-2));
        Assert.Equal("Dropped on Death", ExamineItemWords.BondedWord(-1));
        Assert.Equal("Bonded", ExamineItemWords.BondedWord(1));
        Assert.Null(ExamineItemWords.BondedWord(0));
    }

    [Fact]
    public void The_imbue_words_come_in_retails_order_with_nether_before_cold()
    {
        var words = new List<string>();
        ExamineItemWords.ImbueWords(0x1 | 0x80 | 0x4000 | 0x80000000, words);
        Assert.Equal(["Critical Strike", "Nether Rending", "Cold Rending", "Phantasmal"], words);
    }

    [Theory]
    [InlineData(38, "Ruby", "Rubies")]
    [InlineData(11, "Amber", "pieces of Amber")]
    [InlineData(26, "Topaz", "Topazes")]
    [InlineData(49, "Zircon", "Zircones")]
    [InlineData(10, "Agate", "Agates")]
    public void Plural_gem_names(int type, string name, string plural) => Assert.Equal(plural, ExamineItemWords.PluralGemName(type, name));

    [Theory]
    // Linear: each level costs the base (1000).
    [InlineData(1, 0ul, 0)]
    [InlineData(1, 999ul, 0)]
    [InlineData(1, 1000ul, 1)]
    [InlineData(1, 2500ul, 2)]
    [InlineData(1, 99_000ul, 5)] // capped at the maximum
    // Doubling: 1000, then 2000, 4000 (totals 1000, 3000, 7000).
    [InlineData(2, 2999ul, 1)]
    [InlineData(2, 3000ul, 2)]
    [InlineData(2, 7000ul, 3)]
    // Rising: 1000, 2000, 3000 (totals 1000, 3000, 6000).
    [InlineData(3, 5999ul, 2)]
    [InlineData(3, 6000ul, 3)]
    [InlineData(4, 6000ul, 0)] // another scheme
    public void Item_levels_from_total_xp_in_the_three_schemes(int scheme, ulong xp, int level) => Assert.Equal(level, ExamineItemWords.ItemTotalXpToLevel(xp, 1000, 5, scheme));

    [Theory]
    [InlineData(1, 0, 0ul)]
    [InlineData(1, 3, 3000ul)]
    [InlineData(1, 9, 5000ul)] // capped at the maximum
    [InlineData(2, 1, 1000ul)]
    [InlineData(2, 3, 7000ul)]
    [InlineData(3, 3, 6000ul)]
    [InlineData(3, 5, 15000ul)]
    [InlineData(4, 3, 0ul)]
    public void Total_xp_of_a_level_in_the_three_schemes(int scheme, int level, ulong total) => Assert.Equal(total, ExamineItemWords.ItemLevelToTotalXp(level, 1000, 5, scheme));

    [Fact]
    public void Xp_text_groups_by_three_with_commas() => Assert.Equal("1,234,567,890", ExamineItemWords.XpText(1_234_567_890));

    [Theory]
    [InlineData(-1, "This item is in the act of disintegrating.")]
    [InlineData(0, "This item expires in 0 seconds.")]
    [InlineData(60, "This item expires in 60 seconds.")] // a unit is written only when the time is over it
    [InlineData(61, "This item expires in 1 minutes, 1 seconds.")]
    [InlineData(3600, "This item expires in 60 minutes, 0 seconds.")]
    [InlineData(3661, "This item expires in 1 hours, 1 minutes, 1 seconds.")]
    [InlineData(86_401, "This item expires in 1 days, 1 seconds.")]
    [InlineData(31_536_001, "This item expires in 1 years, 1 seconds.")]
    public void Expiry_text_at_each_unit_edge(int remaining, string text) => Assert.Equal(text, ExamineItemWords.ExpiryText(remaining));

    [Fact]
    public void Ammunition_lines()
    {
        Assert.Equal("Uses arrows as ammunition.", ExamineItemWords.AmmoUsesText(1));
        Assert.Equal("Uses quarrels as ammunition.", ExamineItemWords.AmmoUsesText(2));
        Assert.Equal("Uses atlatl darts as ammunition.", ExamineItemWords.AmmoUsesText(4));
        Assert.Null(ExamineItemWords.AmmoUsesText(3));
        Assert.Equal("Used as ammunition by crossbows.", ExamineItemWords.AmmoUsedByText(2));
    }

    [Theory]
    // yards = v^2 x 0.1020408163265306 x 1.094: v 30 gives 100.47, above the cap of 85, so 85; v 20 gives 44.65, floored to a multiple of 5: 40; v 9 gives 9.04, rounded up: 10; v 5 gives 2.79: 3.
    [InlineData(30.0, false, "Range: 85 yds.")]
    [InlineData(20.0, false, "Range: 40 yds.")]
    [InlineData(9.0, false, "Range: 10 yds.")]
    [InlineData(5.0, true, "Range: 3 yds. (based on STRENGTH 100)")]
    public void Missile_range(double velocity, bool estimated, string text) => Assert.Equal(text, ExamineItemWords.MissileRangeText(velocity, estimated));

    [Fact]
    public void The_range_cap_is_the_clients_85_yards() => Assert.Equal(85.0, ExamineItemWords.MissileRangeCap);

    [Theory]
    [InlineData(12, 0.25, "9 - 12")] // low 9: three digits below 10
    [InlineData(17, 0.25, "12.75 - 17")] // 12.75: four digits from 10
    [InlineData(30, 0.5, "15 - 30")]
    [InlineData(7, 0.5, "3.5 - 7")]
    [InlineData(20, 0.0, "20")] // no spread: the damage alone
    [InlineData(20, 0.000001, "20")] // within 0.0002
    public void Damage_range_digits(int damage, double variance, string text) => Assert.Equal(text, ExamineItemWords.DamageRangeText(damage, variance));

    [Theory]
    [InlineData(1.125, "Bonus to Attack Skill: +13%.")] // 12.5 rounds up (Math.Round would give 12)
    [InlineData(0.875, "Bonus to Attack Skill: -13%.")]
    [InlineData(1.135, "Bonus to Attack Skill: +14%.")] // 13.5
    [InlineData(0.9, "Bonus to Attack Skill: -10%.")]
    public void The_attack_bonus_rounds_half_up(double offense, string text) => Assert.Equal(text, ExamineItemWords.AttackBonusText(offense));

    [RequiresDatsFact]
    public void The_material_names_are_the_uis_one_lookup_over_the_dats_with_spaces_for_underscores()
    {
        // ACE's MaterialType (ACE.Entity/Enum/MaterialType.cs): 0x0F BlackGarnet, 0x26 Ruby, 0x3C Gold, 0x35 ArmoredilloHide. The dats name 0 "Undef"; the window never asks for it.
        using var dats = Lifestone.Data.Dat.DatSet.Open();
        var services = new Lifestone.Client.RetailUi.Core.UiServices { Descs = new FakeDescSource([]), ItemMaps = Lifestone.Data.Dat.ItemEnumMaps.Load(dats) };
        var lookup = ExamineItemWords.MaterialLookup(services.MaterialName);
        Assert.Equal("Black Garnet", lookup(0x0F));
        Assert.Equal("Ruby", lookup(0x26));
        Assert.Equal("Gold", lookup(0x3C));
        Assert.Equal("Armoredillo Hide", lookup(0x35));
        Assert.Null(lookup(0));
        Assert.Null(lookup(-1));
    }
}
