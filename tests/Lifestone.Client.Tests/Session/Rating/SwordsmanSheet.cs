using System.Collections.Immutable;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Tests.Session.Fighter;
using Lifestone.Data.Dat;

namespace Lifestone.Client.Tests.Session.Rating;

/// <summary>
/// Hazzard at the levels his rating is held at, as the simulator prints him: <c>tools/fight-sim.ps1 her --her Hazzard --build &lt;build file&gt; --build-level &lt;level&gt; --build-buffs bot</c>, with the Academy Dirk and the
/// Round Shield in his hands under level 20 (<c>--wield "wcid:12750;wcid:93"</c>), the Sword of Lost Light and the Superior Shield from there (<c>"wcid:24598;wcid:1457"</c>), and his Pathwarden plate on
/// (<c>--wear "wcid:33597;wcid:33601;wcid:33605;wcid:33606;wcid:33607"</c>). <see cref="Plain"/> keeps the dirk and the Round Shield at every level: no rule of his brings him the other two.
/// </summary>
internal static class SwordsmanSheet
{
    /// <summary>The first level his better sword and shield are in his hands.</summary>
    private const int Better = 20;

    private static readonly double[] ShieldTypes = [1.3, 1.2, 1.2, 0.7, 0.7, 0.7, 0.7]; // ArmorModVsSlash to ArmorModVsElectric of 1457

    /// <summary>His armour by damage type (slash, pierce, bludgeon, cold, fire, acid, electric): as it stands, without the magic on it, without the magic on him, and without either.</summary>
    private static readonly double[][] Plate = [[446, 395, 395, 293, 293, 327, 293], [381, 345, 345, 273, 273, 297, 273], [221, 170, 170, 68, 68, 102, 68], [156, 120, 120, 48, 48, 72, 48]];

    private static readonly double[][] LivedPlate = [[438, 380, 530, 218, 218, 250, 218], [281, 245, 245, 173, 173, 197, 173], [313, 255, 405, 93, 93, 125, 93], [156, 120, 120, 48, 48, 72, 48]];

    /// <summary>Strength and Quickness are with the enchantments on him, 40 over his base; Endurance is his base.</summary>
    private sealed record Figures(uint Health, uint Stamina, uint Mana, uint Strength, uint Endurance, uint Quickness, uint HeavyWeapons, DefenceRead Defence, int Shield, int Healing, int Run, int Jump);

    private static Figures At(int level) => level switch
    {
        5 => new(33, 56, 51, 144, 14, 53, 173, new DefenceRead(142, 84, 77), 194, 145, 103, 194),
        6 => new(36, 58, 52, 146, 16, 54, 177, new DefenceRead(145, 85, 78), 196, 147, 104, 196),
        10 => new(51, 73, 57, 155, 25, 63, 206, new DefenceRead(175, 88, 79), 206, 154, 113, 205),
        12 => new(61, 82, 60, 161, 31, 68, 220, new DefenceRead(188, 90, 82), 214, 161, 120, 212),
        20 => new(104, 127, 77, 188, 58, 93, 267, new DefenceRead(235, 101, 99), 256, 197, 157, 251),
        30 => new(145, 180, 103, 215, 85, 121, 310, new DefenceRead(277, 112, 128), 307, 241, 207, 300),
        40 => new(171, 218, 123, 233, 103, 139, 345, new DefenceRead(313, 119, 155), 346, 274, 246, 339),
        60 => new(207, 268, 149, 257, 127, 163, 395, new DefenceRead(362, 129, 191), 398, 318, 299, 392),
        _ => throw new ArgumentOutOfRangeException(nameof(level), level, "no sheet of him at this level"),
    };

    /// <summary>His sheet at <paramref name="level"/> on the dats.</summary>
    public static HerSheet At(int level, DatSet dats) => HerSheet.Build(Read(level), HerTables.FromDats(dats, string.Empty));

    /// <summary>His sheet at <paramref name="level"/> with the dirk and the shield he starts with.</summary>
    public static HerSheet Plain(int level, DatSet dats) => HerSheet.Build(Read(level, better: false), HerTables.FromDats(dats, string.Empty));

    /// <summary>What the rating reads of him beside his sheet. The quests are those of the start every climber has.</summary>
    public static RatedBody Body(int level)
    {
        var f = At(level);
        return new RatedBody("Hazzard", level) { RunSkill = f.Run, JumpSkill = f.Jump, WarInitPlusRanks = 0, Quests = new HashSet<string>(["CallingStoneGiven", "PathwardenComplete", "PathwardenFound1111"], StringComparer.OrdinalIgnoreCase) };
    }

    /// <summary>His figures under the lines of his own pass alone. Strength and Quickness are with them, 15 over his base; Endurance is his base.</summary>
    private static Figures AloneAt(int level) => level switch
    {
        8 => new(31, 40, 29, 125, 20, 33, 136, new DefenceRead(105, 36, 31), 135, 93, 43, 135),
        15 => new(65, 72, 40, 146, 41, 51, 182, new DefenceRead(150, 44, 40), 163, 116, 67, 161),
        20 => new(92, 102, 52, 163, 58, 68, 210, new DefenceRead(178, 51, 52), 191, 140, 92, 186),
        30 => new(132, 155, 78, 190, 85, 96, 253, new DefenceRead(221, 62, 81), 242, 185, 142, 235),
        40 => new(158, 191, 98, 208, 103, 113, 284, new DefenceRead(252, 69, 108), 280, 216, 180, 274),
        60 => new(194, 243, 124, 232, 127, 138, 338, new DefenceRead(306, 79, 144), 333, 261, 234, 327),
        _ => throw new ArgumentOutOfRangeException(nameof(level), level, "no sheet of him without the buff bot at this level"),
    };

    /// <summary>
    /// Him with no buff bot (<c>--build-buffs self</c>), on the dirk and the Round Shield. At 8 he is as the double of him that hunted the Redoubt live was for half of its hunt, with none of his protections.
    /// </summary>
    public static (HerSheet Sheet, RatedBody Body) Alone(DatSet dats, int level = 8, bool kit = true)
    {
        var f = AloneAt(level);
        var warded = level >= 15;
        double[][] first = warded ? [.. Plate[2..].Select(layer => layer.Select(l => l + 20).ToArray())] : Plate[2..]; // Armor Self I
        double[] protections = warded ? [1, 1, 0.8, 0.8, 1, 0.91, level >= 30 ? 0.67 : 0.8] : [1, 1, 1, 1, 1, 1, 1];
        var read = Read(6);
        read = read with
        {
            Level = level,
            HealthMax = f.Health,
            StaminaMax = f.Stamina,
            StrengthBase = f.Strength - 15,
            EnduranceBase = f.Endurance,
            RunSkill = (uint)f.Run,
            Defence = f.Defence,
            MeleeDefenceMod = 1.03,
            RegenHealth = warded ? 1.1 : 1,
            RegenStamina = warded ? 1.1 : 1,
            RegenMana = 1,
            Armour = Factors(first[0]),
            ArmourLevels = Levels([.. first, .. Plate[2..]]),
            BodyArmour = warded ? 20 : 0,
            RegistryResistance = [.. protections],
            Swing = read.Swing! with
            {
                Sheet = SwingSimulatorTests.Him(6, "self") with
                {
                    Attack = SwingMath.AttackSkill(f.HeavyWeapons, 1.03),
                    AttributeFactor = SwingMath.AttributeFactor(f.Strength),
                    AnimationSpeed = SwingMath.AnimationSpeed(f.Quickness, 15),
                    StaminaShare = SwingMath.StaminaShare(f.Endurance),
                    DamageRating = 5,
                },
                SparedMelee = SwingDefence.Spared((int)f.Endurance, trained: true),
                Healing = f.Healing,
                Remedies = kit ? read.Swing.Remedies : [],
            },
        };
        return (HerSheet.Build(read, HerTables.FromDats(dats, string.Empty)), Body(6) with { Level = level, RunSkill = f.Run, JumpSkill = f.Jump });
    }

    /// <summary>
    /// Him as the live rating read him under the lines of his own pass, with a cestus and a shield: at the pick before the hour he then hunted in <paramref name="run"/> (its sheet and its lines under <c>cache/live</c>; the armour is that of most
    /// of his parts). In h13-a another's Blood Drinker, Swift Killer, Regeneration and Rejuvenation stood on him. In h23-own he held a sword.
    /// </summary>
    public static (HerSheet Sheet, RatedBody Body) Lived(DatSet dats, string run)
    {
        var (level, health, stamina, mana, attack, strength, speed, skill) = run switch
        {
            "h13-a" => (22, 110u, 135u, 80u, 319u, 2.655, 1.6, 186),
            "h14-own" => (26, 115u, 135u, 68u, 257u, 2.374, 1.23, 120),
            "h16-own" => (30, 133u, 159u, 85u, 261u, 2.49, 1.27, 155),
            "h18-own" => (32, 138u, 166u, 84u, 288u, 2.595, 1.282, 158),
            "h19-own" => (32, 138u, 166u, 84u, 269u, 2.595, 1.282, 158),
            "h21-own" => (36, 148u, 183u, 94u, 282u, 2.661, 1.293, 164),
            "h23-own" => (38, 151u, 188u, 82u, 311u, 2.543, 1.158, 181),
            _ => throw new ArgumentOutOfRangeException(nameof(run), run, "no hour of his from this run"),
        };
        var (others, sword) = (run == "h13-a", run == "h23-own");
        double[] shield = level >= 36 ? [188, 150, 226, 113, 113, 188, 113, 113, 90, 136, 68, 68, 113, 68] : [125, 125, 125, 113, 113, 125, 113, 113, 90, 125, 68, 68, 113, 68];
        var read = Read(20);
        read = read with
        {
            Level = level,
            HealthMax = health,
            StaminaMax = stamina,
            ManaMax = mana,
            StrengthBase = 180,
            EnduranceBase = 89,
            RunSkill = (uint)skill,
            Defence = sword ? new DefenceRead(248, 86, 102) : new DefenceRead(233, 65, 89),
            MeleeDefenceMod = 1.03,
            RegenHealth = others ? 2.15f : 1,
            RegenStamina = others ? 2.15f : 1,
            RegenMana = 1,
            Armour = Factors(LivedPlate[0]),
            ArmourLevels = Levels(LivedPlate),
            BodyArmour = 125,
            RegistryResistance = [0.885, 0.67, 0.67, 0.8, 0.885, 0.67, 0.885],
            Swing = read.Swing! with
            {
                Sheet = read.Swing.Sheet! with
                {
                    Weapon = read.Swing.Sheet!.Weapon with { Name = sword ? "Flaming Ken" : "Flaming Cestus", DamageType = 0x10, AttackType = sword ? 0x6u : 0x1u, Top = sword ? 34 : others ? 42 : 28, Variance = sword ? 0.47 : 0.53, CriticalChance = 0.1 },
                    Stance = sword ? CombatStances.SwordShieldCombat : CombatStances.HandCombat,
                    Attack = attack,
                    AttributeFactor = strength,
                    AnimationSpeed = speed,
                    Burden = sword ? 917 : 555,
                    StaminaShare = 0.91875,
                },
                Shield = [.. shield],
                SparedMelee = 0.08,
                Healing = 190,
                Remedies = [new Remedy(0, "Adept Healing Kit", IsKit: true, Remedies.Health, 75, 1, 156), new Remedy(1, "Handy Healing Kit", IsKit: true, Remedies.Health, 50, 1, 60)],
            },
        };
        return (HerSheet.Build(read, HerTables.FromDats(dats, string.Empty)), Body(20) with { Level = level, RunSkill = skill });
    }

    public static HerRead Read(int level) => Read(level, level >= Better);

    private static HerRead Read(int level, bool better)
    {
        var f = At(level);
        return new HerRead($"swordsman {level}", level)
        {
            Defence = f.Defence,
            MeleeDefenceMod = (better ? 1.05 : 1.03) + 0.17f,
            HealthMax = f.Health,
            StaminaMax = f.Stamina,
            ManaMax = f.Mana,
            StrengthBase = f.Strength - 40,
            EnduranceBase = f.Endurance,
            RegenHealth = 2.15f,
            RegenStamina = 2.15f,
            RegenMana = 2.15f,
            RunSkill = (uint)f.Run,
            Knows = _ => false,
            Armour = Factors(Plate[0]),
            ArmourLevels = Levels(Plate),
            BodyArmour = 225,
            RegistryResistance = [.. Enumerable.Repeat((double)0.35f, RatingElements.Count)],
            XpModifier = 1.04f,
            Swing = Swing(f, better),
        };
    }

    /// <summary>One armour level a damage type, the same on every part of him.</summary>
    private static ImmutableArray<double> Factors(double[] levels) => [.. Levels(levels).Select(ArmorReport.FactorOf)];

    private static ImmutableArray<double> Levels(params double[][] layers) => [.. layers.SelectMany(t => t).SelectMany(l => Enumerable.Repeat(l, ArmorReport.HitShares.Count))];

    private static SheetSwing Swing(Figures f, bool better)
    {
        var (name, top, critical, offence, burden) = better ? ("Sword of Lost Light", 44.0, 0.25, 1.22, 900) : ("Academy Dirk", 40.0, 0.1, 1.2, 740);
        var most = (int)Math.Round(f.Shield / 2.0);
        double[] shield = better
            ? [.. ShieldTypes.Select(t => Math.Min(most, Math.Round(220 * t))), .. ShieldTypes.Select(t => Math.Min(most, Math.Round(120 * t)))] // Impenetrability IV adds 100
            : [20, 16, 24, 12, 12, 20, 12, 20, 16, 24, 12, 12, 20, 12];
        return new SheetSwing(new SwingSheet(
            new SwingWeapon(name, 0x3, 0x6, top, 0.5) { CriticalChance = critical, Cuts = Enumerable.Range(0, RatingElements.Count).ToDictionary(RatingElements.BitOf, _ => 1.0) },
            CombatStances.SwordShieldCombat,
            SwingMath.AttackSkill(f.HeavyWeapons, offence),
            SwingMath.AttributeFactor(f.Strength),
            SwingMath.AnimationSpeed(f.Quickness, 0),
            burden,
            SwingMath.StaminaShare(f.Endurance))
        {
            DamageRating = 5,
        })
        {
            Shield = [.. shield],
            SparedMelee = SwingDefence.Spared((int)f.Endurance, trained: true), // and none of a missile: his Missile Defense is untrained
            Healing = f.Healing,
            Remedies = [new Remedy(0, "Handy Healing Kit", IsKit: true, Remedies.Health, 50, 1, 18)],
            Rest = CharacterRole.Fighter.PullRest,
        };
    }
}
