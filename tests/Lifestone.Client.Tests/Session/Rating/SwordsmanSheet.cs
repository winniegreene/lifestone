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
/// (<c>--wear "wcid:33597;wcid:33601;wcid:33605;wcid:33606;wcid:33607"</c>).
/// </summary>
internal static class SwordsmanSheet
{
    /// <summary>The first level his better sword and shield are in his hands.</summary>
    private const int Better = 20;

    private static readonly double[] ShieldTypes = [1.3, 1.2, 1.2, 0.7, 0.7, 0.7, 0.7]; // ArmorModVsSlash to ArmorModVsElectric of 1457

    /// <summary>His armour by damage type (slash, pierce, bludgeon, cold, fire, acid, electric): as it stands, without the magic on it, without the magic on him, and without either.</summary>
    private static readonly double[][] Plate = [[446, 395, 395, 293, 293, 327, 293], [381, 345, 345, 273, 273, 297, 273], [221, 170, 170, 68, 68, 102, 68], [156, 120, 120, 48, 48, 72, 48]];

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
    public static HerSheet At(int level, DatSet dats)
    {
        var tables = HerTables.FromDats(dats, string.Empty);
        return HerSheet.Build(Read(level), tables);
    }

    /// <summary>What the rating reads of him beside his sheet. The quests are those of the start every climber has.</summary>
    public static RatedBody Body(int level)
    {
        var f = At(level);
        return new RatedBody("Hazzard", level) { RunSkill = f.Run, JumpSkill = f.Jump, WarInitPlusRanks = 0, Quests = new HashSet<string>(["CallingStoneGiven", "PathwardenComplete", "PathwardenFound1111"], StringComparer.OrdinalIgnoreCase) };
    }

    /// <summary>
    /// Him at 6 with no buff bot (<c>--build-buffs self</c>), as the double of him that hunted the Redoubt live. His armour is left as the bot makes it: a drudge hits him for 2 at the most either way.
    /// </summary>
    public static (HerSheet Sheet, RatedBody Body) Alone(DatSet dats)
    {
        var (read, sheet) = (Read(6), SwingSimulatorTests.Him(6, "self") with { DamageRating = 5 });
        read = read with { HealthMax = 24, StaminaMax = 34, StrengthBase = 106, RunSkill = 40, Defence = new DefenceRead(94, 35, 31), MeleeDefenceMod = 1.03, Swing = read.Swing! with { Sheet = sheet, Healing = 90 } };
        return (HerSheet.Build(read, HerTables.FromDats(dats, string.Empty)), Body(6) with { RunSkill = 40, JumpSkill = (121 + 120) / 2 }); // his Strength and Coordination over two
    }

    public static HerRead Read(int level)
    {
        var f = At(level);
        return new HerRead($"swordsman {level}", level)
        {
            Defence = f.Defence,
            MeleeDefenceMod = (level < Better ? 1.03 : 1.05) + 0.17f,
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
            Armour = [.. Plate[0].SelectMany(l => Enumerable.Repeat(ArmorReport.FactorOf(l), ArmorReport.HitShares.Count))],
            ArmourLevels = [.. Plate.SelectMany(t => t).SelectMany(l => Enumerable.Repeat(l, ArmorReport.HitShares.Count))],
            BodyArmour = 225,
            RegistryResistance = [.. Enumerable.Repeat((double)0.35f, RatingElements.Count)],
            XpModifier = 1.04f,
            Swing = Swing(level, f),
        };
    }

    private static SheetSwing Swing(int level, Figures f)
    {
        var (name, top, critical, offence, burden) = level < Better ? ("Academy Dirk", 40.0, 0.1, 1.2, 740) : ("Sword of Lost Light", 44.0, 0.25, 1.22, 900);
        var most = (int)Math.Round(f.Shield / 2.0);
        double[] shield = level < Better
            ? [20, 16, 24, 12, 12, 20, 12, 20, 16, 24, 12, 12, 20, 12]
            : [.. ShieldTypes.Select(t => Math.Min(most, Math.Round(220 * t))), .. ShieldTypes.Select(t => Math.Min(most, Math.Round(120 * t)))]; // Impenetrability IV adds 100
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
