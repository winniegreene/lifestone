using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Grounds;

namespace Lifestone.Client.Tests.Session.Creatures;

/// <summary>
/// What a strike lands on, read from creature-armour.json (docs/fight-sim.md, "The bestiary"). The numbers are the world database's rows; what they come to in a swing is <c>SwingSimulatorTests</c>'.
/// </summary>
public sealed class CreatureArmourTests
{
    private const uint Skulker = 7, TuskerGuard = 1629, ArmoredTusker = 11540, Bandit = 185, Lich = 204, Undead = 16, TumerokCommander = 11869, TumerokGladiator = 11870, LichLord = 1630, Guardian = 1404;

    private static CreatureArmourRow Of(uint wcid) => Bestiary.ArmourOf(wcid)!;

    [Fact]
    public void A_strike_s_height_picks_the_parts_and_the_parts_of_one_armour_are_one_share()
    {
        // SELECT key, base_Armor, h_l_f, m_l_f, l_l_f FROM weenie_properties_body_part WHERE object_Id=7
        Assert.Equal([new(0.33, 3), new(0.23, 5), new(0.44, 7)], Of(Skulker).Struck(AttackHeight.High, StruckSide.LeftFront));
        Assert.Equal([new(0.36, 5), new(0.64, 7)], Of(Skulker).Struck(AttackHeight.Medium, StruckSide.RightBack).Select(s => new ArmourShare(Math.Round(s.Share, 9), s.BaseArmour)));
        Assert.Equal([new(1, 5)], Of(Skulker).Struck(AttackHeight.Low, StruckSide.RightFront));
    }

    [Fact]
    public void Every_creature_of_the_table_has_a_row_and_its_shares_add_up_to_one_where_a_strike_finds_a_part()
    {
        Assert.Equal(Bestiary.AllTableRows.Select(r => r.Wcid).Order(), CreatureArmour.Wcids.Order());
        Assert.Null(Bestiary.ArmourOf(12750)); // the Academy Dirk
        var bare = 0;
        foreach (var wcid in CreatureArmour.Wcids)
        {
            var struck = Enum.GetValues<AttackHeight>().SelectMany(h => Enum.GetValues<StruckSide>().Select(s => Of(wcid).Struck(h, s))).ToList();
            Assert.All(struck, shares => Assert.True(shares.Count == 0 || Math.Abs(shares.Sum(s => s.Share) - 1) < 1e-9));
            bare += struck.All(shares => shares.Count == 0) ? 1 : 0;
        }

        // SELECT COUNT(*) FROM weenie w WHERE type IN (10,15) AND NOT EXISTS (a weenie_properties_body_part row of it with one of the twelve weights above 0)
        Assert.Equal(BareBodies, bare);
    }

    private const int BareBodies = 1324;

    [Fact]
    public void A_creature_multiplies_its_armour_by_the_damage_type_and_names_the_gear_its_build_may_hold()
    {
        // SELECT object_Id, type, value FROM weenie_properties_float WHERE object_Id IN (1629, 11540) AND type BETWEEN 13 AND 19
        Assert.Equal([0.5, 0.8, 0.66, 0.7, 1, 1, 1], CreatureResists.Elements.Select(Of(TuskerGuard).Versus));
        Assert.Equal([1, 1, 1, 0.5, 0.5, 0.5, 0.5], CreatureResists.Elements.Select(Of(ArmoredTusker).Versus));
        Assert.Equal((230, 0), (Of(TuskerGuard).MeleeDefence.Init, Of(TuskerGuard).DamageResist));
        Assert.Equal((StruckGear.None, StruckGear.Armour, StruckGear.Shield, StruckGear.MeleeDefence, StruckGear.Spell), (Of(TuskerGuard).Gear, Of(Bandit).Gear, Of(Lich).Gear, Of(Undead).Gear, Of(TumerokGladiator).Gear));
        Assert.Equal(StruckGear.None, Of(TumerokCommander).Gear); // its staff raises its Strength and its Creature Enchantment, which no strike on it reads
    }

    /// <summary>
    /// The most a build may hold: the Lich Lord's kite shield (treasure_wielded 249: 23685 or 95), and what the Guardian of the Lost Light always holds, the Superior Shield (1457: ArmorLevel 120, Impenetrability IV,
    /// Invulnerability Self IV) and the Sword of Lost Light (24598: WeaponDefense 1.05, Aura of Defender Self IV).
    /// </summary>
    [Fact]
    public void A_creature_names_the_most_its_shield_and_its_weapon_do_against_a_strike()
    {
        var (lord, guardian) = (Of(LichLord).Held!, Of(Guardian).Held!);
        Assert.Equal([120, 96, 144, 72, 72, 120, 72], CreatureResists.Elements.Select(e => lord.Shield[e]));
        Assert.Equal((0, 1.0), (lord.DefenceAdd, lord.DefenceTimes));
        Assert.Equal([286, 264, 264, 154, 154, 154, 154], CreatureResists.Elements.Select(e => guardian.Shield[e]));
        Assert.Equal((25, 1.15), (guardian.DefenceAdd, guardian.DefenceTimes));
        Assert.All(new[] { TuskerGuard, Bandit }, wcid => Assert.Null(Of(wcid).Held)); // it holds nothing, and it may wear armour
    }

    [Fact]
    public void A_table_of_other_columns_is_refused_by_name()
    {
        var broken = Assert.Throws<InvalidDataException>(() => CreatureArmour.Parse("""{"columns":["wcid","body"],"versus_columns":[],"bodies":[],"versus":[],"creatures":[]}"""));
        Assert.Contains("columns are [wcid, body]", broken.Message, StringComparison.Ordinal);
    }
}
