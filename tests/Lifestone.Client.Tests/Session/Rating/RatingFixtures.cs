using System.Collections.Immutable;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Dat;
using Xunit;

namespace Lifestone.Client.Tests.Session.Rating;

/// <summary>The sheets the rating's tests rate on: two the simulator was asked about, and a synthetic one that needs no dats.</summary>
internal static class RatingFixtures
{
    public const uint Golem = 23082;

    /// <summary>The bolts and the Heal Self of the level 81 sheet's book (its <c>spells</c>): I and III to VII of each bolt line and Heal Self I to VII. Her vulnerabilities are left out.</summary>
    private static readonly HashSet<uint> Book81 =
    [
        27, 82, 83, 84, 85, 2128, 28, 71, 72, 73, 74, 2136, 75, 77, 78, 79, 80, 2140, 58, 60, 61, 62, 63, 2122, 64, 66, 67, 68, 69, 2144, 92, 94, 95, 96, 97, 2146, 86, 88, 89, 90, 91, 2132,
        6, 1157, 1158, 1159, 1160, 1161, 2073,
    ];

    /// <summary>
    /// The climber at level 81 as <c>pwsh -File tools\fight-sim.ps1 her --her-sheet &lt;repo&gt;\cache\dungeon-fit\runs\Qwinnie\cf796d6a0ea7\sheet.json</c> printed her on 2026-11-30: War Magic and Life Magic 390, Creature
    /// Enchantment 351, Mana Conversion 274 (x1.034 with her caster), Melee Defense 164 (x1.25 with her caster), Missile Defense 116, Magic Defense 252, health 273, stamina 408, mana 417, base Strength 145 and Endurance 227,
    /// Run 339; a caster on fire (elemental x1.18, cleaving x2, tough to master: rating x1); every protection 0.35. Her armour against bludgeon by body part is the rating's own read of the same file
    /// (<c>RatingSheetFileRunTests</c>); fight-sim's working (<c>matchup 23082 --explain</c>) names two of the parts: chest 0.0386 and upper leg 0.0391.
    /// </summary>
    public static HerSheet Level81(DatSet dats)
    {
        // head, chest, abdomen, upper arm, lower arm, hand, upper leg, lower leg, foot: the order of ArmorReport.HitShares
        double[] bludgeon = [0.0510, 0.0386, 0.0391, 0.0408, 0.0522, 0.0495, 0.0391, 0.0528, 0.0501];
        Assert.Equal(["head", "chest", "abdomen", "upper arm", "lower arm", "hand", "upper leg", "lower leg", "foot"], ArmorReport.HitShares.Select(p => p.Part));
        var fire = RatingElements.IndexOf("fire");
        return HerSheet.Build(
            new HerRead("level 81 fixture", 81)
            {
                WarMagic = 390,
                LifeMagic = 390,
                CreatureEnchantment = 351,
                ManaConversion = 274,
                ManaConversionMod = 1.034,
                Defence = new DefenceRead(164, 116, 252),
                MeleeDefenceMod = 1.25,
                HealthMax = 273,
                StaminaMax = 408,
                ManaMax = 417,
                StrengthBase = 145,
                EnduranceBase = 227,
                RegenHealth = 2.15,
                RegenStamina = 2.15,
                RegenMana = 2.15,
                RunSkill = 339,
                Knows = Book81.Contains,
                Caster = [.. Enumerable.Range(0, RatingElements.Count).Select(e => new WarFactor(e == fire, 1.12, 0.06, e == fire, e == fire ? 2.0 : 1.0, true))],
                CasterMastered = false,
                Armour = [.. Enumerable.Range(0, RatingElements.Count).SelectMany(_ => bludgeon)],
                RegistryResistance = [.. Enumerable.Repeat(0.35, RatingElements.Count)],
            },
            HerTables.FromDats(dats, string.Empty));
    }

    /// <summary>
    /// The climber as last saved on 2026-11-17, the sheet of the live race of 10:42:05 UTC (<c>DerivedIncomingTests</c>): fight-sim's <c>matchup 23082 --explain</c> then named her Melee Defense 112, Missile Defense 85 and
    /// Magic Defense 142, her armour against bludgeon about 0.145 on every part and the buff bot's protections 0.35.
    /// </summary>
    public static HerSheet Ladder57() => new()
    {
        Name = "2026-11-17 fixture",
        Defence = new DefenceRead(112, 85, 142),
        HealthMax = 199,
        Armour = [.. Enumerable.Repeat(0.145, RatingElements.Count * ArmorReport.HitShares.Count)],
        Resistance = [.. Enumerable.Repeat(0.35, RatingElements.Count)],
    };

    /// <summary>A synthetic sheet: no number of it is a game fact. One bolt of each of two elements, a vulnerability of the first, a heal.</summary>
    public static HerSheet Synthetic(double critChance = 0.05) => new()
    {
        Name = "synthetic",
        Level = 50,
        WarMagic = 300,
        LifeMagic = 300,
        ManaConversion = 200,
        Defence = new DefenceRead(200, 150, 220),
        HealthMax = 200,
        StaminaMax = 300,
        ManaMax = 400,
        HealthRegen = 0.1,
        ManaRegen = 0.4,
        CritChance = critChance,
        Bolts =
        [
            new BoltLine(RatingElements.IndexOf("fire"), 5, 84, "synthetic fire bolt", 60, 120, 200, 1.0, 20, 3.0),
            new BoltLine(RatingElements.IndexOf("cold"), 5, 73, "synthetic frost bolt", 60, 120, 200, 1.0, 20, 3.0),
        ],
        Vulnerabilities = [new VulnerabilityLine(RatingElements.IndexOf("fire"), 5, 0, "synthetic fire vulnerability", 2.0, 200, 1.0, 30, 3.0)],
        Heal = new HealLine("synthetic heal", 5, 60, 1.0, 30, 3.0),
        Armour = [.. Enumerable.Repeat(0.25, RatingElements.Count * ArmorReport.HitShares.Count)],
        Resistance = [.. Enumerable.Repeat(0.5, RatingElements.Count)],
        RunSpeed = 8,
    };

    public static ImmutableArray<double> Uniform(double value) => [.. Enumerable.Repeat(value, RatingElements.Count)];
}
