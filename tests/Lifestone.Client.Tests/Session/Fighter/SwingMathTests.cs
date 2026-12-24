using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;

namespace Lifestone.Client.Tests.Session.Fighter;

/// <summary>The terms of a swing one by one, each against the ACE function its method names (ACEmulator/ACE@95ef426d). The whole of them against the simulator is <see cref="SwingSimulatorTests"/>'.</summary>
public sealed class SwingMathTests
{
    private const uint Slash = 0x4, Thrust = 0x2, SwordShield = CombatStances.SwordShieldCombat, TuskerGuard = 1629, DranithMenacet = 15272;

    /// <summary>What comes through an armour of this level (<c>SkillFormula.CalcArmorMod</c>).</summary>
    private static double Through(double level) => 66.667 / (level + 66.667);

    private static readonly SwingWeapon Sword = new("Sword", 0x3, Thrust | Slash, 40, 0.5);

    private static readonly SwingSheet Him = new(Sword, SwordShield, 300, 2, 1, 740, 1);

    /// <summary>A creature with the Tusker Guard's own body, and what else the test sets.</summary>
    private static SwingTarget It(int health = 400, double regains = 0, uint defence = 200, Func<string, double>? resist = null) =>
        new("Tusker Guard", defence, Bestiary.ArmourOf(TuskerGuard)!, resist ?? (_ => 1), health, regains);

    [Fact]
    public void His_figures_go_into_a_hit_as_ACE_s_own_functions_put_them()
    {
        Assert.Equal([1, 1, 1.011, 2.87], new uint[] { 10, 55, 56, 225 }.Select(a => Math.Round(SwingMath.AttributeFactor(a), 3))); // SkillFormula.GetAttributeMod
        Assert.Equal([0.5, 0.82, 1.5], new[] { 0f, 0.32f, 1f }.Select(p => Math.Round(SwingMath.PowerFactor(p), 6))); // Player_Combat.GetPowerMod
        Assert.Equal([1.05, 1, 0.8], new[] { 5, 0, -25 }.Select(SwingMath.RatingFactor)); // Creature_Rating.GetPositiveRatingMod
        Assert.Equal([0.8, 1, 1.05], new[] { 25, 0, -5 }.Select(SwingMath.ResistFactor)); // Creature_Rating.GetNegativeRatingMod
        Assert.Equal([1, 1.7647, 0.5, 2], new (uint Quickness, uint Time)[] { (30, 15), (130, 0), (10, 400), (290, 0) }.Select(s => Math.Round(SwingMath.AnimationSpeed(s.Quickness, s.Time), 4))); // Creature_Combat.GetAnimSpeed
        Assert.Equal([212u, 399, 127], new (uint Skill, double Offence)[] { (177, 1.2), (327, 1.22), (123, 1.03) }.Select(s => SwingMath.AttackSkill(s.Skill, s.Offence))); // Player_Combat.GetEffectiveAttackSkill
        Assert.Equal(0.5, SwingMath.HitChance(300, 300));
    }

    [Fact]
    public void An_imbue_grows_with_his_own_skill_and_stops_at_400()
    {
        // WorldObject_Weapon.cs: GetCriticalStrikeMod, GetCripplingBlowMod, GetArmorRendingMod, GetRendingMod for a melee weapon
        uint[] skills = [40, 160, 280, 400, 500];
        Assert.Equal([0.1, 0.1, 0.3, 0.5, 0.5], skills.Select(SwingMath.CriticalStrike));
        Assert.Equal([1, 2, 4, 6, 6], skills.Select(SwingMath.CripplingBlow));
        Assert.Equal([1, 1, 0.7, 0.4, 0.4], skills.Select(s => Math.Round(SwingMath.ArmourRending(s), 9)));
        Assert.Equal([1, 1, 1.75, 2.5, 2.5], skills.Select(SwingMath.Rending));

        double[] missile = [40, 144, 280, 360, 500]; // a missile weapon's own figures, 360 at most
        Assert.Equal([1, 1, 0.6222, 0.4, 0.4], missile.Select(s => Math.Round(SwingMath.ArmourRending(s, missile: true), 4)));
        Assert.Equal([1, 1, 1.9444, 2.5, 2.5], missile.Select(s => Math.Round(SwingMath.Rending(s, missile: true), 4)));
    }

    [Theory] // StaminaTable.cs: what each full 1600, 1200 and 700 of burden costs at a power under 0.33, under 0.66 and from there on; Player_Combat.GetAttackStamina: rounded to even, never under 1
    [InlineData(50, 1, 1, 1)]
    [InlineData(740, 1, 1, 2)]
    [InlineData(1200, 1, 2, 4)]
    [InlineData(1650, 2, 3, 6)]
    [InlineData(2000, 2, 3, 6)]
    [InlineData(2300, 2, 4, 8)]
    [InlineData(2900, 2, 5, 10)]
    public void A_swing_costs_stamina_by_the_range_of_its_power_and_the_burden_in_his_hands(int burden, int low, int medium, int high)
    {
        Assert.Equal([low, low, medium, medium, high, high], new[] { 0f, 0.32f, 0.33f, 0.65f, 0.66f, 1f }.Select(p => SwingMath.Stamina(p, burden, 1)));
        Assert.Equal(Math.Max(1, (int)Math.Round(high / 2.0)), SwingMath.Stamina(1, burden, SwingMath.StaminaShare(290)));
    }

    [Fact]
    public void His_own_endurance_spares_stamina_from_50_to_290() =>
        Assert.Equal([1, 1, 0.90625, 0.5, 0.5], new uint[] { 10, 50, 95, 290, 400 }.Select(SwingMath.StaminaShare)); // Player_Combat.GetStaminaMod

    [Fact]
    public void Each_wait_of_a_swing_ends_on_a_world_pass()
    {
        // Player_Melee.Attack: the animation at his speed, cut at its strikes, then the power in seconds
        var one = SwingMath.Clock(new SwingMotion(1, Thrust, 1.5, [0.3]), 1, 0.32f);
        Assert.Equal(27 / 60.0, one.Strikes.Single(), 9);
        Assert.Equal((27 + 63 + 20) / 60.0, one.Seconds, 9);
        var two = SwingMath.Clock(new SwingMotion(1, Thrust, 3, [0.25, 0.75]), 1.5, 1);
        Assert.Equal([0.5, 1.5], two.Strikes);
        Assert.Equal(3, two.Seconds, 9);
    }

    [Fact]
    public void A_blow_goes_through_the_armour_the_resistance_and_the_ratings_of_what_it_hits()
    {
        // the Tusker Guard's low parts: base armour 50 (0.22) and 60 (0.78); it multiplies them by 0.8 against pierce and 0.5 against slash (weenie_properties_body_part and weenie_properties_float types 13 and 14 of 1629)
        var chance = SwingMath.HitChance(300, 200);
        var thrust = SwingMath.Blow(Him, It(), Thrust, AttackHeight.Low, 0.32f);
        var slash = SwingMath.Blow(Him, It(resist: e => e == "slash" ? 0.5 : 1), Slash, AttackHeight.Low, 1);
        Assert.Equal(("pierce", "slash", chance, chance), (thrust.Element, slash.Element, thrust.Lands, slash.Lands));
        Assert.Equal(1, thrust.Hits.Sum(), 9);

        // 20 to 40 x 2 x 0.82, a tenth of them criticals of 40 x 2 x 0.82 x 2
        var passes = (0.22 * Through(40)) + (0.78 * Through(48));
        Assert.Equal(((0.9 * 30) + (0.1 * 80)) * 2 * 0.82 * passes, thrust.Mean, 0.1);
        Assert.Equal(((int)Math.Round(40 * 2 * 0.82 * Through(40)), (int)Math.Round(80 * 2 * 0.82 * Through(40))), (thrust.Top, thrust.CriticalTop));
        Assert.Equal(((0.9 * 30) + (0.1 * 80)) * 2 * 1.5 * 0.5 * ((0.22 * Through(25)) + (0.78 * Through(30))), slash.Mean, 0.1);

        // his ratings, a weapon that ignores armour, one that rends what it deals, and a critical every time
        double Of(SwingSheet him) => SwingMath.Blow(him, It(), Thrust, AttackHeight.Low, 0.32f).Mean;
        Assert.Equal(1.2, Of(Him with { DamageRating = 20 }) / thrust.Mean, 0.01);
        Assert.Equal(1 / passes, Of(Him with { Weapon = Sword with { ArmourLeft = 0 } }) / thrust.Mean, 0.01);
        Assert.Equal(2, Of(Him with { Weapon = Sword with { Cuts = new Dictionary<uint, double> { [0x2] = 2, [0x1] = 9 } } }) / thrust.Mean, 0.01);
        Assert.Equal(40 * 3 * 1.3 / 35, Of(Him with { CriticalDamageRating = 30, Weapon = Sword with { CriticalChance = 1, CriticalMultiplier = 2 } }) / thrust.Mean, 0.01);
    }

    [Fact]
    public void A_strike_meets_the_left_and_the_right_of_a_creature_s_front_as_often()
    {
        // SELECT `key`, base_Armor, l_l_f, l_r_f FROM weenie_properties_body_part WHERE object_Id=15272: a low strike meets 460 on average on one side and 370 on the other
        var body = Bestiary.ArmourOf(DranithMenacet)!;
        double Side(StruckSide side) => body.Struck(AttackHeight.Low, side).Sum(s => s.Share * Through(s.BaseArmour * body.Versus("pierce")));
        var (left, right) = (Side(StruckSide.LeftFront), Side(StruckSide.RightFront));
        Assert.True(right > 1.1 * left);
        Assert.Equal(1, SwingMath.Blow(Him, It() with { Body = body }, Thrust, AttackHeight.Low, 0.32f).Mean / (35 * 2 * 0.82 * (left + right) / 2), 0.02);
    }

    [Theory] // DamageTypeExtensions.SelectDamageType: a weapon of several types strikes with its physical ones under 0.33 and with the others from there on, evenly among them
    [InlineData(0x3, Thrust, 0.32f, "pierce")]
    [InlineData(0x3, Slash, 0.65f, "slash")]
    [InlineData(0x10, Thrust, 0.32f, "fire")]
    [InlineData(0x11, Slash, 0.32f, "slash")]
    [InlineData(0x11, Slash, 1f, "fire")]
    [InlineData(0x18, Slash, 0.32f, "fire")]
    public void The_kind_of_swing_and_the_power_pick_the_damage_type(uint weapon, uint attack, float power, string element) =>
        Assert.Equal(element, SwingMath.Blow(Him with { Weapon = Sword with { DamageType = weapon } }, It(), attack, AttackHeight.High, power).Element);

    [Fact]
    public void A_kill_is_the_whole_race_of_its_hits_and_none_where_the_creature_regains_as_much()
    {
        var blow = SwingMath.Blow(Him, It(), Thrust, AttackHeight.Low, 0.32f);
        foreach (var clock in new[] { new SwingClock([0.4], 1.5), new SwingClock([0.5, 1.5], 3) })
        {
            foreach (var health in new[] { 1, 40, 150, 700, 2500 })
            {
                var kill = SwingMath.Kill(It(health), blow, clock)!;
                var (swings, seconds) = Played(blow, clock, health);
                Assert.Equal(swings, kill.Swings, 1e-3 * swings);
                Assert.Equal(seconds, kill.Seconds, 1e-3 * seconds);
            }

            // half of what a swing takes comes back before the next: twice the swings after the first
            var half = blow.Expected * clock.Strikes.Count / clock.Seconds / 2;
            Assert.Equal(1 + (2 * (SwingMath.Kill(It(700), blow, clock)!.Swings - 1)), SwingMath.Kill(It(700, half), blow, clock)!.Swings, 6);
            Assert.Null(SwingMath.Kill(It(700, 2.001 * half), blow, clock));
        }
    }

    /// <summary>The kill the long way: the chance of each health left, strike by strike, until none is.</summary>
    private static (double Swings, double Seconds) Played(SwingBlow blow, SwingClock clock, int health)
    {
        var left = new double[health + 1];
        left[health] = 1;
        var (swings, seconds) = (0.0, 0.0);
        for (var n = 1; left.Sum() > 1e-12; n++)
        {
            foreach (var strike in clock.Strikes)
            {
                var next = new double[health + 1];
                var died = 0.0;
                for (var h = 1; h <= health; h++)
                {
                    for (var hit = 0; hit < blow.Hits.Count && left[h] > 0; hit++)
                    {
                        if (hit < h)
                        {
                            next[h - hit] += left[h] * blow.Hits[hit];
                        }
                        else
                        {
                            died += left[h] * blow.Hits[hit];
                        }
                    }
                }

                swings += died * n;
                seconds += died * (((n - 1) * clock.Seconds) + strike);
                left = next;
            }
        }

        return (swings, seconds);
    }
}
