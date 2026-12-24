using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Tests;

namespace Lifestone.Client.Tests.Session.Fighter;

/// <summary>Which animation ACE starts for a height, a power and a weapon, and its length, out of the dats.</summary>
public sealed class SwingMotionsTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint ThrustAndSlash = 0x6, DoubleThrust = 0x80, Slash = 0x4;

    private const uint ThrustHigh = 0x1000005A, ThrustMed = 0x10000058, ThrustLow = 0x10000059, SlashHigh = 0x1000005B, SlashMed = 0x1000005C, SlashLow = 0x1000005D,
        BackhandHigh = 0x1000005E, BackhandMed = 0x1000005F, BackhandLow = 0x10000060;

    private SwingMotion Of(uint weapon, AttackHeight height, float power, uint stance = CombatStances.SwordShieldCombat) => SwingMotions.For(fixture.Dats)!.Of(stance, height, weapon, power)!;

    [RequiresDatsFact]
    public void A_sword_beside_a_shield_thrusts_under_the_bar_s_third_and_slashes_over_it_each_for_the_length_the_simulator_reads()
    {
        // fight-sim her, "his swings", at an animation speed of 1 (level 6 with the Academy Dirk and no round): 1.533 s high, 1.517 medium and 1.450 low for a thrust and 1.633 s for a slash, each cut on world passes
        Assert.Equal([(ThrustHigh, 1.5278), (ThrustMed, 1.5), (ThrustLow, 1.4444)], new[] { AttackHeight.High, AttackHeight.Medium, AttackHeight.Low }.Select(h => Of(ThrustAndSlash, h, 0.32f)).Select(m => (m.Motion, Math.Round(m.Seconds, 4))));
        Assert.Equal([(SlashHigh, 1.6111), (SlashMed, 1.6111), (SlashLow, 1.6111)], new[] { AttackHeight.High, AttackHeight.Medium, AttackHeight.Low }.Select(h => Of(ThrustAndSlash, h, 1)).Select(m => (m.Motion, Math.Round(m.Seconds, 4))));
        Assert.Equal([BackhandHigh, BackhandMed, BackhandLow, SlashLow], new[] { (AttackHeight.High, 0.65f), (AttackHeight.Medium, 0.65f), (AttackHeight.Low, 0.65f), (AttackHeight.Low, 0.66f) }.Select(s => Of(ThrustAndSlash, s.Item1, s.Item2).Motion));
        Assert.All(new[] { Of(ThrustAndSlash, AttackHeight.Low, 0.32f), Of(ThrustAndSlash, AttackHeight.Low, 1) }, m => Assert.InRange(m.Strikes.Single(), 0.01, 0.99));
        Assert.Equal((Slash, 0x2u), (Of(ThrustAndSlash, AttackHeight.Low, 0.33f).AttackType, Of(ThrustAndSlash, AttackHeight.Low, 0.3299f).AttackType));
    }

    [RequiresDatsFact]
    public void A_weapon_that_thrusts_twice_strikes_twice_in_one_swing()
    {
        var twice = Of(DoubleThrust | 0x2, AttackHeight.High, 1);
        Assert.Equal((2, 3.1429), (twice.Strikes.Count, Math.Round(twice.Seconds, 4)));
        Assert.Single(Of(DoubleThrust | 0x2, AttackHeight.High, 0.32f).Strikes);
    }

    [Theory] // WorldObject_Weapon.GetAttackType: Thrust 0x2, Slash 0x4, DoubleSlash 0x20, TripleSlash 0x40, DoubleThrust 0x80, TripleThrust 0x100
    [InlineData(CombatStances.SwordShieldCombat, 0x6, 0x2, 0x4)]
    [InlineData(CombatStances.SwordShieldCombat, 0x22, 0x2, 0x2)]
    [InlineData(CombatStances.SwordShieldCombat, 0x82, 0x2, 0x80)]
    [InlineData(CombatStances.SwordShieldCombat, 0x80, 0x80, 0x80)]
    [InlineData(CombatStances.SwordCombat, 0x6, 0x2, 0x4)]
    [InlineData(CombatStances.SwordCombat, 0x22, 0x2, 0x20)]
    [InlineData(CombatStances.SwordCombat, 0x40, 0x40, 0x40)]
    [InlineData(CombatStances.SwordCombat, 0x82, 0x2, 0x2)]
    [InlineData(CombatStances.DualWieldCombat, 0x140, 0x100, 0x40)]
    [InlineData(CombatStances.DualWieldCombat, 0xA0, 0x80, 0x20)]
    [InlineData(CombatStances.DualWieldCombat, 0x42, 0x2, 0x40)]
    public void The_stance_and_the_power_make_the_attack_type_of_a_weapon(uint stance, uint weapon, uint light, uint full)
    {
        Assert.Equal((light, full), (AttackTimings.WeaponAttackType(weapon, stance, 0.3299f), AttackTimings.WeaponAttackType(weapon, stance, 0.33f)));
        Assert.Equal(full, AttackTimings.WeaponAttackType(weapon, stance)); // a monster's half bar
    }
}
