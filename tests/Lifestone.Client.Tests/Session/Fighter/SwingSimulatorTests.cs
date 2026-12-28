using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Tests;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Fighter;

/// <summary>
/// His swings held against the simulator, which calls ACE's own functions on the real objects (docs/fight-sim.md, "The swing"). Each row was printed by the command <see cref="Command"/> writes for it: him at a level by his own
/// spending rules, with the buff bot's sword round ("bot") or with what he holds alone ("self"), in his plate. The build file is { "base": "Hazzard", "plays_as": "fighter", "start": { "Strength": 100, "Endurance": 10,
/// "Coordination": 100, "Quickness": 10, "Focus": 100, "Self": 10 } }.
/// </summary>
public sealed class SwingSimulatorTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private const string Plate = "wcid:33597;wcid:33601;wcid:33605;wcid:33606;wcid:33607";

    /// <summary>The creatures of <see cref="Picks"/>' columns: three drudges of the Holtburg Redoubt, the tuskers of each step of his ladder, the Armored Tusker and an olthoi of the Matron Hive.</summary>
    private static readonly uint[] Creatures = [7, 192, 940, 11, 1627, 22520, 22519, 1628, 7184, 1629, 11540, 24306];

    /// <summary>What he holds and what it is to a swing: 12750 the Academy Dirk and 93 the Round Shield, 24598 the Sword of Lost Light, 46094 the Minor Smoldering Atlan Sword, 1457 the Superior Shield.</summary>
    private static string Hands(int level) => level < 35 ? "wcid:12750;wcid:93" : level < 60 ? "wcid:24598;wcid:1457" : "wcid:46094;wcid:1457";

    private static string Command(int level, string buffs, string what) =>
        $"tools/fight-sim.ps1 {what} --her Hazzard --build <build file> --build-level {level} --build-buffs {buffs} --wield \"{Hands(level)}\" --wear \"{Plate}\"";

    /// <summary>The most his weapon does, its offence and its time as <c>her</c> prints them, his auras in.</summary>
    internal static (double Top, double Offence, uint Time) WeaponOf(int level, string buffs) => (level, buffs) switch
    {
        (6 or 12, "bot") => (40, 1.2, 0),
        (6 or 12, _) => (18, 1.03, 15),
        (35, "bot") => (44, 1.22, 0),
        (35, _) => (34, 1.15, 0),
        (60, "bot") => (74, 1.25, 0),
        _ => (52, 1.08, 35),
    };

    /// <summary>Him as <c>her</c> prints him: Heavy Weapons, Strength and Quickness with the enchantments on him, Endurance without.</summary>
    internal static SwingSheet Him(int level, string buffs)
    {
        var (heavy, strength, quickness, endurance) = (level, buffs) switch
        {
            (6, "bot") => (177u, 146u, 55u, 16u),
            (6, _) => (123u, 121u, 30u, 16u),
            (12, "bot") => (220u, 161u, 68u, 31u),
            (12, _) => (163u, 136u, 43u, 31u),
            (35, "bot") => (327u, 225u, 130u, 95u),
            (35, _) => (272u, 200u, 106u, 95u),
            (60, "bot") => (395u, 257u, 163u, 127u),
            _ => (338u, 232u, 138u, 127u),
        };
        var (top, offence, time) = WeaponOf(level, buffs);

        // damage type, variance, burden with the shield, and the sword's own critical chance or fire cleaving: weenie_properties_int and _float of 12750, 24598 and 46094
        var (type, variance, burden) = level < 35 ? (0x3u, 0.5, 740) : level < 60 ? (0x3u, 0.5, 900) : (0x10u, 0.43, 1050);
        var weapon = new SwingWeapon(Hands(level), type, 0x6, top, variance)
        {
            CriticalChance = level == 35 ? 0.25 : SwingWeapon.DefaultCriticalChance,
            Cuts = new Dictionary<uint, double> { [0x10] = level == 60 ? 2 : 1 },
        };
        return new SwingSheet(weapon, CombatStances.SwordShieldCombat, SwingMath.AttackSkill(heavy, offence), SwingMath.AttributeFactor(strength), SwingMath.AnimationSpeed(quickness, time), burden, SwingMath.StaminaShare(endurance))
        {
            DamageRating = level < 60 ? 5 : 0, // the Atlan sword is tough to master
        };
    }

    [RequiresDatsTheory]
    [InlineData(6, "bot", 212, 1.2245)]
    [InlineData(6, "self", 127, 1)]
    [InlineData(12, "bot", 264, 1.2931)]
    [InlineData(12, "self", 168, 1.0453)]
    [InlineData(35, "bot", 399, 1.7647)]
    [InlineData(35, "self", 313, 1.5464)]
    [InlineData(60, "bot", 494, 2)]
    [InlineData(60, "self", 365, 1.2931)]
    public void His_attack_skill_and_his_speed_are_the_simulator_s(int level, string buffs, uint attack, double speed)
    {
        output.WriteLine(Command(level, buffs, "her"));
        Assert.Equal((attack, speed), (Him(level, buffs).Attack, Math.Round(Him(level, buffs).AnimationSpeed, 4)));
    }

    [RequiresDatsFact]
    public void A_creature_s_health_defence_and_regeneration_are_the_simulator_s()
    {
        // the first line of each matchup: health, Melee Defense, the health a heartbeat of 5 s gives. It counts 20 heartbeats in whole points, so the drudges' 0.067 (weenie_properties_float type 3) reads 0.05 there
        (int, uint, double)[] printed =
        [
            (42, 72, 0.067), (36, 100, 0.067), (47, 80, 0.067), (100, 93, 0.25), (110, 100, 0.25), (250, 287, 0.25), (250, 307, 0.25), (400, 337, 0.8), (400, 347, 0.8), (400, 357, 0.8), (435, 392, 2), (410, 363, 0.6),
        ];
        Assert.Equal(printed, Creatures.Select(It).Select(it => (it.Health, it.MeleeDefence, Math.Round(it.HealthPerSecond * 5, 3))));
    }

    [RequiresDatsTheory] // what a matchup marks as his swing for each of the creatures: the '+' where it prints one, else the '*'. L, M and H are the heights; 3, 6 and 10 the powers 0.32, 0.65 and 1.00
    [InlineData(6, "bot", "L6 L6 L6 L3 M3 L3 L3 M3 M3 L3 L3 L3")]
    [InlineData(6, "self", "L10 L10 L10 L3 L3 L3 L3 M3 M3 L3 L3 L3")]
    [InlineData(12, "bot", "L6 L6 L6 L3 L3 L3 L3 M3 M3 L3 L3 L3")]
    [InlineData(12, "self", "L10 L10 L10 L3 M3 L3 L3 M3 M3 L3 L3 L3")]
    [InlineData(35, "bot", "L6 L6 L6 L3 L3 L3 L3 M3 M3 L3 L3 L3")]
    [InlineData(35, "self", "L6 L6 L6 L3 M3 L3 L3 M3 M3 L3 L3 L3")]
    [InlineData(60, "bot", "L6 L6 L6 L6 M6 H6 H6 M6 M6 L6 H6 L6")]
    [InlineData(60, "self", "L6 L6 L6 L6 M6 H6 H6 M6 M6 L6 H6 L6")]
    public void He_takes_the_swing_the_simulator_marks(int level, string buffs, string marked)
    {
        output.WriteLine(Command(level, buffs, "matchup <each of " + string.Join(", ", Creatures) + ">"));
        var him = Him(level, buffs);
        var taken = Creatures.Select(w => SwingChoice.Of(him, It(w), Motions).Choice!).Select(c => $"{c.Height.ToString()[0]}{(int)(c.Power * 10)}");
        Assert.Equal(marked, string.Join(' ', taken));
    }

    /// <summary>Level, buffs, creature, height, power; then as printed: lands %, a plain hit and a critical on average, seconds a swing, damage a second, swings a kill, seconds a kill.</summary>
    public static TheoryData<int, string, uint, AttackHeight, float, double[]> Rows => new()
    {
        { 6, "bot", 7, AttackHeight.Low, 0.65f, [98.5, 58.3, 156.0, 1.983, 33.97, 1.1, 0.6] },
        { 6, "bot", 192, AttackHeight.High, 0.32f, [96.6, 32.8, 87.4, 1.600, 23.17, 1.6, 1.5] },
        { 6, "self", 7, AttackHeight.Low, 1.00f, [83.9, 29.5, 79.0, 2.633, 11.03, 2.3, 3.8] },
        { 6, "self", 940, AttackHeight.Medium, 0.65f, [80.4, 22.3, 59.4, 2.283, 9.16, 3.0, 5.1] },
        { 12, "bot", 11, AttackHeight.Low, 0.32f, [99.4, 32.7, 87.6, 1.467, 25.84, 3.2, 3.7] },
        { 12, "bot", 1627, AttackHeight.Medium, 1.00f, [99.3, 28.7, 76.5, 2.250, 14.73, 3.9, 7.0] },
        { 12, "self", 11, AttackHeight.Low, 0.32f, [90.5, 12.9, 34.2, 1.733, 7.81, 8.1, 12.7] },
        { 12, "self", 192, AttackHeight.High, 1.00f, [88.5, 29.7, 79.3, 2.567, 11.98, 1.9, 2.9] },
        { 35, "bot", 1629, AttackHeight.Low, 0.32f, [77.9, 48.1, 128.2, 1.167, 45.73, 8.3, 8.8] },
        { 35, "bot", 24306, AttackHeight.High, 0.65f, [74.6, 31.6, 84.3, 1.583, 21.06, 13.2, 19.6] },
        { 35, "bot", 11540, AttackHeight.Low, 0.32f, [55.2, 9.6, 26.0, 1.167, 6.51, 62.1, 71.5] },
        { 35, "self", 22520, AttackHeight.Low, 0.32f, [68.6, 23.3, 62.0, 1.283, 17.64, 11.9, 14.3] },
        { 35, "self", 7184, AttackHeight.Medium, 0.32f, [26.5, 18.9, 50.4, 1.317, 5.38, 60.5, 78.6] },
        { 60, "bot", 11540, AttackHeight.High, 0.65f, [95.5, 90.5, 231.0, 1.483, 67.12, 5.0, 6.2] },
        { 60, "bot", 24306, AttackHeight.Low, 0.65f, [98.1, 95.0, 241.3, 1.483, 72.46, 4.5, 5.4] },
        { 60, "bot", 1628, AttackHeight.Medium, 1.00f, [99.1, 251.5, 636.2, 1.833, 156.86, 2.0, 2.0] },
        { 60, "self", 1629, AttackHeight.Low, 0.65f, [56.0, 172.1, 438.6, 1.900, 58.48, 4.7, 7.4] },
        { 60, "self", 7184, AttackHeight.High, 0.32f, [63.2, 68.0, 173.4, 1.533, 32.43, 9.0, 12.7] },
        { 12, "self", 235, AttackHeight.Low, 0.32f, [87.5, 9.0, 24.0, 1.733, 5.30, 14.9, 24.6] },
        { 35, "bot", 235, AttackHeight.Low, 0.32f, [100.0, 33.3, 89.0, 1.167, 40.71, 3.4, 3.1] },
    };

    [RequiresDatsTheory]
    [MemberData(nameof(Rows))]
    public void A_swing_s_figures_are_the_simulator_s_within_one_percent(int level, string buffs, uint wcid, AttackHeight height, float power, double[] printed)
    {
        output.WriteLine(Command(level, buffs, $"matchup {wcid}"));
        Same(Him(level, buffs), wcid, height, power, printed);
    }

    /// <summary>The Guardian of the Lost Light (1404) holds the Superior Shield and the Sword of Lost Light in every build. He wears the rings of his own save here: Heavy Weapons 330 and Strength 230, the attack skill 403 it prints.</summary>
    [RequiresDatsTheory]
    [InlineData(AttackHeight.High, 1.00f, new[] { 99.1, 10.3, 27.0, 1.933, 7.41, 14.9, 27.1 })]
    [InlineData(AttackHeight.Medium, 0.65f, new[] { 99.1, 7.8, 20.9, 1.583, 6.93, 19.2, 29.0 })]
    [InlineData(AttackHeight.Low, 0.32f, new[] { 99.1, 4.1, 11.0, 1.167, 4.93, 36.2, 41.3 })]
    public void A_swing_at_one_with_a_shield_is_the_simulator_s_within_one_percent(AttackHeight height, float power, double[] printed)
    {
        output.WriteLine(Command(35, "bot", "matchup 1404"));
        var him = Him(35, "bot") with { Attack = SwingMath.AttackSkill(330, WeaponOf(35, "bot").Offence), AttributeFactor = SwingMath.AttributeFactor(230) };
        Assert.Equal((403u, 245u), (him.Attack, It(1404).MeleeDefence));
        Same(him, 1404, height, power, printed);
    }

    private void Same(SwingSheet him, uint wcid, AttackHeight height, float power, double[] printed)
    {
        var it = It(wcid);
        var o = SwingChoice.Options(him, it, Motions).Single(s => s.Height == height && s.Power == power);
        double Mean(double critical) => SwingMath.Blow(him with { Weapon = him.Weapon with { CriticalChance = critical } }, it, o.Motion.AttackType, height, power).Mean;
        var kill = SwingMath.Kill(it, o.Blow, o.Clock)!;
        double[] mine = [o.Blow.Lands * 100, Mean(0), Mean(1), o.Clock.Seconds, o.DamagePerSecond, kill.Swings, kill.Seconds];
        double[] digit = [0.1, 0.1, 0.1, 0.001, 0.01, 0.1, 0.1]; // the last one it prints
        output.WriteLine($"mine {string.Join(", ", mine.Select(m => Math.Round(m, 3)))}; the simulator's {string.Join(", ", printed)}");
        Assert.All(mine.Zip(printed, digit), f => Assert.Equal(f.Second, f.First, (0.01 * f.Second) + (f.Third / 2)));
    }

    [RequiresDatsFact]
    public void He_takes_the_swing_the_simulator_marks_at_the_Goldenback_Tusker_of_his_roads()
    {
        // matchup 235 on the eight sheets, in the order of the rows above
        (int, string)[] sheets = [(6, "bot"), (6, "self"), (12, "bot"), (12, "self"), (35, "bot"), (35, "self"), (60, "bot"), (60, "self")];
        var taken = sheets.Select(s => SwingChoice.Of(Him(s.Item1, s.Item2), It(235), Motions).Choice!).Select(c => $"{c.Height.ToString()[0]}{(int)(c.Power * 10)}");
        Assert.Equal("L3 L3 L3 L3 L3 L3 H6 H6", string.Join(' ', taken));
    }

    [RequiresDatsTheory] // the most stamina he has and what 5 s give back, as her prints them; then a kill as matchup prints it: swings, seconds, stamina. In each he runs out of it in some of the fights or in all
    [InlineData(6, "bot", 22520, AttackHeight.Low, 1.00f, 56, 3.23, 121.3, 277.2, 227.3)]
    [InlineData(6, "self", 235, AttackHeight.Low, 1.00f, 31, 1.5, 18.4, 46.2, 36.5)]
    [InlineData(12, "self", 22520, AttackHeight.Medium, 0.32f, 46, 1.5, 1934.3, 3131.8, 984.9)]
    [InlineData(35, "self", 1629, AttackHeight.High, 1.00f, 110, 1.5, 63.5, 126.6, 121.1)]
    public void A_kill_he_runs_out_of_stamina_in_is_the_simulator_s_within_one_percent(int level, string buffs, uint wcid, AttackHeight height, float power, int stamina, double back, double swings, double seconds, double paid)
    {
        output.WriteLine(Command(level, buffs, $"matchup {wcid}"));
        var (him, it) = (Him(level, buffs), It(wcid));
        var swing = SwingChoice.Options(him, it, Motions).Single(s => s.Height == height && s.Power == power);
        var kill = SwingMath.Kill(him, it, swing, SwingChoice.Options(him, it, Motions, spent: true).Single(s => s.Height == height), new SwingStamina(stamina, stamina, back))!;
        output.WriteLine($"mine {kill}");
        Assert.InRange(kill.Tires, 0.01, 1);
        Assert.All(new[] { (kill.Swings, swings), (kill.Seconds, seconds), (kill.Stamina, paid) }, f => Assert.Equal(f.Item2, f.Item1, (0.01 * f.Item2) + 0.05));
    }

    private SwingMotions Motions => SwingMotions.For(fixture.Dats)!;

    private SwingTarget It(uint wcid)
    {
        var unknown = new List<string>();
        var it = SwingTarget.Of(wcid, SkillTableData.Load(fixture.Dats), unknown).Armed();
        Assert.True(it.IsWhole, string.Join(' ', unknown));
        return it;
    }
}
