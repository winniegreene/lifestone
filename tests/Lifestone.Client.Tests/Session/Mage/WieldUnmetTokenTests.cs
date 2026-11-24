using System.Collections.Immutable;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// M7 S5 B12 (docs/instructions.md section 3, the equip row's <c>cant-wield:&lt;req&gt;</c>): the wield refusal names its requirement as a token beside its prose. ACE's wield requirement types are read as the read model holds them
/// (<c>CheckWieldRequirement</c>, Player_Inventory.cs:2126-2229 @95ef426d; PropertyInt 158 to 160, <see cref="AppraisalIds.WieldType"/>): 1 a skill's current value, 2 its base, 3 an attribute, 4 its base, 5 a vital's maximum, 6 its base, 7 the
/// level, 8 the skill's training. An unreadable requirement is <c>unread</c>, never met, and does not hide a later one read unmet. What these prove: one appraisal per type answers its token, the prose is the existing overload's word for
/// word but for the attribute (type 3), which the order compares current as ACE does and the autopilot's own read takes raw, and a met set answers no token.
/// The skill, attribute and vital ids and the difficulties are placeholders: the read is the code's, not a game fact.
/// </summary>
public sealed class WieldUnmetTokenTests
{
    private const uint Skill = MageTemplate.WarMagic;
    private const uint Attribute = MageTemplate.Focus;
    private const uint Vital = 5; // a placeholder vital maximum id (IGearSkills.VitalMax)

    [Theory]
    [InlineData(1, Skill, "skill:")]
    [InlineData(2, Skill, "raw-skill:")]
    [InlineData(3, Attribute, "attribute:")]
    [InlineData(4, Attribute, "raw-attribute:")]
    [InlineData(5, Vital, "vital:")]
    [InlineData(6, Vital, "raw-vital:")]
    [InlineData(8, Skill, "training:")]
    public void An_unmet_requirement_names_its_type_and_its_id(int type, uint id, string token)
    {
        var appraisal = Requiring(type, id, 300);

        var prose = SelfEquipJudge.WieldUnmetNamed(appraisal, Low.Instance, out var named);

        Assert.Equal(token + id, named);
        Assert.Equal(SelfEquipJudge.WieldUnmet(appraisal, Low.Instance)!.Replace(" (current, read raw)", " (current)", StringComparison.Ordinal), prose); // the existing callers' words, but an attribute the order reads current
        Assert.NotNull(prose);
    }

    [Fact]
    public void An_unmet_level_is_the_level()
    {
        var appraisal = Requiring(7, 0, 300);
        var prose = SelfEquipJudge.WieldUnmetNamed(appraisal, Low.Instance, out var token);
        Assert.Equal("level", token);
        Assert.Equal(SelfEquipJudge.WieldUnmet(appraisal, Low.Instance), prose);
    }

    [Theory]
    [InlineData(1, Skill)] // a skill the read model cannot read (Current is null)
    [InlineData(3, 99u)] // an attribute it does not hold
    [InlineData(42, Skill)] // a type this code does not read
    public void An_unreadable_requirement_is_unread_and_never_met(int type, uint id)
    {
        var appraisal = Requiring(type, id, 1);
        var prose = SelfEquipJudge.WieldUnmetNamed(appraisal, Unread.Instance, out var token);
        Assert.Equal("unread", token);
        Assert.Contains("TODO(m5-self-equip-", prose, StringComparison.Ordinal);
        Assert.Equal(SelfEquipJudge.WieldUnmet(appraisal, Unread.Instance)!.Replace(" (current, read raw)", " (current)", StringComparison.Ordinal), prose);
    }

    [Fact]
    public void A_met_requirement_answers_no_token_and_lists_what_was_met()
    {
        var appraisal = Requiring(1, Skill, 10);
        var met = new List<string>();
        Assert.Null(SelfEquipJudge.WieldUnmetNamed(appraisal, Low.Instance, out var token, met));
        Assert.Null(token);
        Assert.Single(met);
        Assert.Null(SelfEquipJudge.WieldUnmetNamed(Requiring(0, 0, 0), Low.Instance, out var none));
        Assert.Null(none);
    }

    [Fact]
    public void An_attribute_requirement_met_only_by_a_buff_she_holds_is_met_as_ACE_judges_it()
    {
        // CheckWieldRequirement (Player_Inventory.cs:2126-2229 @95ef426d): Attrib compares attribute.Current (her buffs in), RawAttrib attribute.Base (start plus ranks). Strength 90 raw with a +35 buff is 125 current.
        var buffed = new QualitiesSkills(Strong(raw: 90, buff: 35f));
        var bare = new QualitiesSkills(Strong(raw: 90, buff: null));

        Assert.Null(SelfEquipJudge.WieldUnmetNamed(Requiring(3, Strength, 100), buffed, out var token));
        Assert.Null(token);
        Assert.NotNull(SelfEquipJudge.WieldUnmetNamed(Requiring(3, Strength, 100), bare, out var unbuffed));
        Assert.Equal("attribute:" + Strength, unbuffed);
        Assert.NotNull(SelfEquipJudge.WieldUnmetNamed(Requiring(4, Strength, 100), buffed, out var raw));
        Assert.Equal("raw-attribute:" + Strength, raw); // RawAttrib reads the base: the buff does not count

        // The autopilot's own gear pick keeps the raw floor: a piece worn only while a buff lasts is not one it puts on.
        Assert.NotNull(SelfEquipJudge.WieldUnmet(Requiring(3, Strength, 100), buffed));
    }

    [Fact]
    public void An_unread_requirement_does_not_hide_a_later_unmet_one()
    {
        // ACE checks every requirement in turn (CheckWieldRequirements): a readable unmet one is the server's refusal whatever comes before it; only when none is unmet is an unread one the answer.
        var unmet = Requiring2((42, Skill, 1), (7, 0, 300));
        Assert.NotNull(SelfEquipJudge.WieldUnmetNamed(unmet, Low.Instance, out var token));
        Assert.Equal("level", token);
        Assert.NotNull(SelfEquipJudge.WieldUnmet(unmet, Low.Instance));

        var met = new List<string>();
        Assert.Contains("TODO(m5-self-equip-", SelfEquipJudge.WieldUnmetNamed(Requiring2((42, Skill, 1), (7, 0, 1)), Low.Instance, out var unread, met), StringComparison.Ordinal);
        Assert.Equal(SelfEquipJudge.WieldUnread, unread);
        Assert.Single(met); // the level after the unread one is read and met
    }

    private const uint Strength = 1;

    /// <summary>Her qualities with Strength at <paramref name="raw"/> (start, no ranks) and, when given, an additive Strength enchantment of <paramref name="buff"/> (the wire's attribute kind; a placeholder spell and category).</summary>
    private static PlayerQualities Strong(uint raw, float? buff)
    {
        ImmutableArray<EnchantmentDesc> enchantments = buff is { } b
            ? [new EnchantmentDesc(901, 1, 77, 0, 100, 0, 1800.0, 0x50000001, 0f, 0f, 0.0, EnchantmentRules.BeneficialKind | EnchantmentRules.Additive | EnchantmentRules.AttributeKind, Strength, b, 0, EnchantmentBucket.Additive)]
            : [];
        var q = new PlayerQualities { IsKnown = true, Enchantments = enchantments };
        q.Attributes[Strength] = new AttributeDesc(Strength, 0, raw, 0);
        return q;
    }

    private static Appraisal Requiring2((int Type, uint Id, int Difficulty) first, (int Type, uint Id, int Difficulty) second) => Appraise(ImmutableDictionary<uint, int>.Empty
        .Add(AppraisalIds.WieldType, first.Type).Add(AppraisalIds.WieldSkill, (int)first.Id).Add(AppraisalIds.WieldDifficulty, first.Difficulty)
        .Add(AppraisalIds.WieldType2, second.Type).Add(AppraisalIds.WieldSkill2, (int)second.Id).Add(AppraisalIds.WieldDifficulty2, second.Difficulty));

    private static Appraisal Requiring(int type, uint id, int difficulty) =>
        Appraise(type == 0 ? ImmutableDictionary<uint, int>.Empty : ImmutableDictionary<uint, int>.Empty.Add(AppraisalIds.WieldType, type).Add(AppraisalIds.WieldSkill, (int)id).Add(AppraisalIds.WieldDifficulty, difficulty));

    private static Appraisal Appraise(ImmutableDictionary<uint, int> ints)
    {
        return new Appraisal(
            new IdentifyResponseMsg(0x80001000, IdentifyResponseFlags.IntStatsTable, true, ints, ImmutableDictionary<uint, long>.Empty, ImmutableDictionary<uint, bool>.Empty, ImmutableDictionary<uint, double>.Empty, ImmutableDictionary<uint, string>.Empty, ImmutableDictionary<uint, uint>.Empty, [], null, null, null, null, null, null, null, null),
            1,
            0);
    }

    /// <summary>A character whose every number reads 20, trained in nothing (class 1), at level 2.</summary>
    private sealed class Low : IGearSkills
    {
        public static readonly Low Instance = new();

        public int Level => 2;

        public int AdvancementClass(uint skill) => 1;

        public int? Current(uint skill) => 20;

        public int? Base(uint skill) => 20;

        public int? Attribute(uint attribute) => 20;

        public int? VitalMax(uint vital) => 20;
    }

    /// <summary>A character whose skills and stats the read model does not hold.</summary>
    private sealed class Unread : IGearSkills
    {
        public static readonly Unread Instance = new();

        public int Level => 2;

        public int AdvancementClass(uint skill) => 1;

        public int? Current(uint skill) => null;

        public int? Base(uint skill) => null;
    }
}
