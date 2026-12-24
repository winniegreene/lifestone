using System.Collections.Immutable;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// What a buff line takes off a blow (<see cref="BlowFactor"/>), against the server's formula worked out by hand: the damage is multiplied by the armour's factor, the shield's and the resistance (DamageEvent.cs 365), each armour factor
/// is 66.67 / (66.67 + armour) (SkillFormula.CalcArmorMod), and a piece's armour is (level + Impenetrability) x (protection + bane) (Creature_BodyPart.cs 65-100, Creature_Combat.cs 643-719 @95ef426d).
/// </summary>
public sealed class BlowFactorTests
{
    private const uint Bludgeon = 0x4;
    private const uint Cold = 0x8;
    private const uint ImpenetrabilityII = 1482; // +50 armour (ArmourSpellRows)
    private const uint BludgeonBaneII = 1512; // +0.25
    private const uint FrostBaneII = 1524; // +0.25

    /// <summary>One piece over the whole body, so a blow meets the same armour wherever it lands: level 120, protections as his plate's.</summary>
    private static readonly HandItem Suit = new("Suit", 1, 0x2, (EquipMask)0x7F21, 1, ArmorLevel: 120) { Coverage = 0x1FF00, Protections = [1.3f, 1f, 1f, 0.4f, 0.4f, 0.6f, 1f, 0.4f] };

    private static double Mod(double armour) => 200.0 / 3 / ((200.0 / 3) + armour);

    /// <summary>A blow on him, with what <paramref name="stands"/> says on his pieces.</summary>
    private static BlowFactor Blow(SwordsmanPassRig t, uint types, BlowFactor.OnPiece? stands = null, ImmutableArray<EnchantmentDesc>? registry = null)
    {
        foreach (var piece in t.Pieces.Append(t.Shield))
        {
            t.View.Actions.Identify(piece);
            t.Tick();
        }

        return new BlowFactor(t.State, t.Shield, types, registry ?? [], stands ?? ((_, _, value) => value));
    }

    /// <summary>The worth of a line is the difference of the two products, the mean over the damage types the ground's creatures deal; on the shield it changes the shield's factor alone.</summary>
    [Theory]
    [InlineData(ImpenetrabilityII, false, Bludgeon)]
    [InlineData(ImpenetrabilityII, true, Bludgeon)]
    [InlineData(ImpenetrabilityII, true, Bludgeon | Cold)]
    [InlineData(BludgeonBaneII, false, Bludgeon | Cold)]
    [InlineData(FrostBaneII, false, Cold)]
    [InlineData(FrostBaneII, true, Bludgeon)]
    public void A_line_on_the_pieces_is_worth_what_the_servers_formula_takes_off_a_blow(uint spell, bool onShield, uint types)
    {
        var t = new SwordsmanPassRig(Sheet(), worn: [Suit]);

        var worth = Blow(t, types).OnPieces(spell, onShield);

        var impen = spell == ImpenetrabilityII ? 50 : 0;
        var expected = new[] { (Bit: Bludgeon, Suit: 1.0, Shield: 1.2, Bane: BludgeonBaneII), (Bit: Cold, Suit: 0.4, Shield: 0.6, Bane: FrostBaneII) }.Where(d => (types & d.Bit) != 0).Average(d =>
        {
            var bane = spell == d.Bane ? 0.25 : 0;
            var before = Mod(120 * d.Suit) * Mod(20 * d.Shield);
            return before - (onShield ? Mod(120 * d.Suit) * Mod((20 + impen) * (d.Shield + bane)) : Mod((120 + impen) * (d.Suit + bane)) * Mod(20 * d.Shield));
        });
        Assert.Equal(expected, worth!.Value, 1e-6);
    }

    /// <summary>Of the lines of one family on a piece only the strongest counts, so a line that is no stronger than what stands there is worth nothing.</summary>
    [Theory]
    [InlineData(50, 0)]
    [InlineData(75, 0)]
    [InlineData(20, 30)]
    public void A_line_no_stronger_than_the_one_that_stands_is_worth_nothing(double stands, double more)
    {
        var t = new SwordsmanPassRig(Sheet(), worn: [Suit]);

        var worth = Blow(t, Bludgeon, (_, key, value) => Math.Max(value, key == ArmourSpellRows.ArmorLevelKey ? stands : 0)).OnPieces(ImpenetrabilityII, onShield: false);

        Assert.Equal((Mod(120 + stands) - Mod(120 + stands + more)) * Mod((20 + stands) * 1.2), worth!.Value, 1e-6);
    }

    /// <summary>The server counts no more of a shield than the Shield skill, or half of it while it is not specialized: past that a line on the shield is worth nothing.</summary>
    [Theory]
    [InlineData(SkillRules.SpecializedClass, 100, 100)]
    [InlineData(SkillRules.TrainedClass, 100, 50)]
    [InlineData(SkillRules.SpecializedClass, 24, 24)]
    public void The_shield_counts_up_to_his_skill(uint skillClass, int skill, double cap)
    {
        var t = new SwordsmanPassRig(Sheet(skillClass, skill), worn: []);

        var worth = Blow(t, Bludgeon).OnPieces(ImpenetrabilityII, onShield: true);

        Assert.Equal(Mod(Math.Min(20 * 1.2, cap)) - Mod(Math.Min(70 * 1.2, cap)), worth!.Value, 1e-6);
    }

    /// <summary>Armor Self adds to the armour under every piece, and a protection scales the damage that the armour and the shield let through.</summary>
    [Fact]
    public void A_line_on_himself_is_worth_what_it_takes_off_the_same_blow()
    {
        var t = new SwordsmanPassRig(Sheet(), worn: [Suit]);
        var blow = Blow(t, Bludgeon);
        var before = Mod(120) * Mod(24);

        Assert.Equal(before - (Mod(120 + 50) * Mod(24)), blow.OnHim(Row("Armor Self", 2))!.Value, 1e-6);
        Assert.Equal(before - (before * 0.8), blow.OnHim(Row("Bludgeon Protection Self", 2))!.Value, 1e-6);
        Assert.Equal(0, blow.OnHim(Row("Cold Protection Self", 2)));
        Assert.Null(blow.OnHim(Row("Mana Renewal Self", 2)));

        EnchantmentDesc Row(string line, int level)
        {
            var of = CharacterRole.Fighter.Buffs.LineNamed(line)!;
            var spell = of.Spells[level - 1];
            return GearBuffs.RowOf(of, spell, t.Caster.Table[spell.Id], t.State.Self.Guid)!.Value;
        }
    }

    /// <summary>A piece the server has not described is named and left out, and with nothing described a line has no worth to give.</summary>
    [Fact]
    public void A_piece_not_examined_is_named_and_left_out()
    {
        var t = new SwordsmanPassRig(Sheet(), worn: [Suit]);

        var blow = new BlowFactor(t.State, t.Shield, Bludgeon, [], (_, _, value) => value);

        Assert.Equal(["Suit", "Round Shield"], blow.Unread);
        Assert.Null(blow.OnPieces(ImpenetrabilityII, onShield: false));
        Assert.Null(blow.OnPieces(ImpenetrabilityII, onShield: true));
    }

    /// <summary>A sheet whose Shield skill reads <paramref name="skill"/>, 5 of it the rig's Jack of All Trades. With no attribute he has no natural resistance either.</summary>
    private static PlayerQualities Sheet(uint skillClass = SkillRules.SpecializedClass, int skill = 600)
    {
        var rig = new WorldActionRig();
        var created = SwordsmanSheet.Description(level: 5);
        rig.H.Describe(created with
        {
            Attributes = [.. created.Attributes.Select(a => a with { Start = 0, Ranks = 0 })],
            Skills = [.. created.Skills.Where(s => s.Id != FighterTemplate.Shield), new SkillDesc(FighterTemplate.Shield, (ushort)(skill - 5), 1, skillClass, 0, 0, 0, 0)],
        });
        return rig.H.State.Self.Qualities;
    }
}
