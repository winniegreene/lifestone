using System.Globalization;
using System.Text.Json.Nodes;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Tests.Repository;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Dat;
using Lifestone.Data.Tests;
using Xunit;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Rating;

/// <summary>A test that needs the retail dats and Qwinnie's level 60 sheet in the main checkout's cache: skipped, not failed, without either.</summary>
public sealed class RequiresQwinnie60SheetFactAttribute : FactAttribute
{
    public RequiresQwinnie60SheetFactAttribute()
    {
        if (!DatSet.Exists())
        {
            Skip = $"Retail dats not found in '{DatSet.ResolveDirectory()}' (set {DatSet.DirectoryEnvironmentVariable}).";
        }
        else if (!File.Exists(GearVariantPriceTests.SheetPath))
        {
            Skip = $"No saved sheet at '{GearVariantPriceTests.SheetPath}' (tools\\fight-sim.ps1 sheet --her Qwinnie --sheet-file <it>, at level 60).";
        }
    }
}

/// <summary>
/// The rating's price of a gear variant against the simulator's (docs/rating.md, section 8, "The gear variants"): Qwinnie at level 60 against one Armored Tusker, each variant's experience an hour all in beside the
/// simulator's <c>ALL IN WITH HER HEALS</c> row on the same her. The all in is that row's: the fight, then the mana and the health it leaves owing paid back at her rest's mana a second and her heal's rate.
/// </summary>
public sealed class GearVariantPriceTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    /// <summary>Qwinnie at level 60 as saved (<c>tools\fight-sim.ps1 sheet --her Qwinnie --sheet-file</c>), in the main checkout's cache.</summary>
    public static string SheetPath => Path.Combine(CheckoutFiles.MainCheckoutRoot, "cache", "m6", "armour-keep", "qwinnie-60.sheet.json");

    /// <summary>The most the rating's gain for a variant may differ from the simulator's, in points of the hour.</summary>
    private const double Bound = 0.015;

    private const uint ArmoredTusker = 11540;

    /// <summary>
    /// A variant: the attributes it raises (the simulator's <c>--set</c> raises the ranks, so the skills over them rise with them), the skills it sets outright, and the simulator's figure, in M xp an hour, one on her.
    /// </summary>
    private sealed record Variant(string Name, int Focus, int Self, int Endurance, (string Skill, uint Figure)[] Skills, double Simulator);

    // tools\fight-sim.ps1 matchup 11540 --her-sheet qwinnie-60.sheet.json (the base) and --her Qwinnie --set "..." (each variant), 2026-12-07 04:23 UTC: cache\m6\armour-keep\sim-60\11540-*.txt, ALL IN WITH HER HEALS, 1 on her
    private static readonly Variant[] Variants =
    [
        new("as she is", 0, 0, 0, [], 32.34),
        new("Major War Magic", 0, 0, 0, [("WarMagic", 386)], 33.16),
        new("Epic War Magic", 0, 0, 0, [("WarMagic", 396)], 33.33),
        new("Legendary War Magic", 0, 0, 0, [("WarMagic", 406)], 33.92),
        new("Major Focus + Major Willpower", 15, 15, 0, [], 33.26),
        new("Major Mana Conversion", 0, 0, 0, [("ManaConversion", 263)], 32.56),
        new("Major Endurance", 0, 0, 15, [], 32.42),
        new("full suit (7 Majors)", 15, 15, 15, [("WarMagic", 394), ("LifeMagic", 380), ("ManaConversion", 268), ("MagicDefense", 234)], 36.97),
    ];

    [RequiresQwinnie60SheetFact]
    public void Each_variant_s_gain_is_the_simulator_s_within_its_bound_and_in_its_order()
    {
        var c = CultureInfo.InvariantCulture;
        var json = File.ReadAllText(SheetPath);
        var rate = Rater(json);
        var rows = Variants.Select(v => (v.Name, Client: rate(Apply(json, v.Focus, v.Self, v.Endurance, v.Skills)), v.Simulator)).ToList();
        var (client0, simulator0) = (rows[0].Client.Rate, rows[0].Simulator);
        var gains = rows.Select(r => (r.Name, Client: (r.Client.Rate / client0) - 1, Simulator: (r.Simulator / simulator0) - 1)).ToList();
        for (var i = 0; i < rows.Count; i++)
        {
            output.WriteLine(string.Create(c, $"{rows[i].Name,-30} client {rows[i].Client.Rate / 1e6,6:0.00} M ({gains[i].Client * 100,5:+0.0;-0.0}%)  simulator {rows[i].Simulator,6:0.00} M ({gains[i].Simulator * 100,5:+0.0;-0.0}%)  {rows[i].Client.Why}"));
        }

        Assert.All(gains, g => Assert.True(Math.Abs(g.Client - g.Simulator) <= Bound, string.Create(c, $"{g.Name}: the rating's gain {g.Client * 100:+0.00;-0.00}% against the simulator's {g.Simulator * 100:+0.00;-0.00}%")));
        Assert.Equal(gains.Skip(1).OrderByDescending(g => g.Simulator).Select(g => g.Name), gains.Skip(1).OrderByDescending(g => g.Client).Select(g => g.Name));
    }

    /// <summary>Seven points of Life Magic are worth less to her than seven of War Magic: at level 60 they lift no opener she casts, only its land (docs/rating.md, section 8, "The gear variants").</summary>
    [RequiresQwinnie60SheetFact]
    public void Life_Magic_is_priced_under_War_Magic_at_level_60()
    {
        var json = File.ReadAllText(SheetPath);
        var rate = Rater(json);
        var (base0, life, war) = (rate(json).Rate, rate(Apply(json, 0, 0, 0, [("LifeMagic", 364)])).Rate, rate(Apply(json, 0, 0, 0, [("WarMagic", 378)])).Rate);
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Life +7 {((life / base0) - 1) * 100:+0.00}%, War +7 {((war / base0) - 1) * 100:+0.00}%"));
        Assert.True(base0 < life && life < war);
    }

    /// <summary>A sheet's experience an hour all in on one Armored Tusker, and how it was made.</summary>
    private Func<string, (double Rate, string Why)> Rater(string json)
    {
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        var account = doc.RootElement.TryGetProperty("save", out var save) && save.ValueKind == System.Text.Json.JsonValueKind.Object ? save.GetProperty("account_name").GetString() ?? string.Empty : string.Empty;
        var tables = HerTables.FromDats(fixture.Dats, account);
        var times = CreatureAttackTimes.For(fixture.Dats);
        var paces = CreaturePaces.For(fixture.Dats);
        var kind = Bestiary.Find(ArmoredTusker);
        Assert.NotNull(kind);
        return sheet =>
        {
            var her = HerSheetFile.FromJson(sheet, tables);
            GroupMember[] members = [GroupMember.Of(her, kind, times, paces)];
            var start = SessionStart.AtPullLines(her, members, RatedSpotHer.RetreatShare);
            var g = GroupRating.Of(her, members, start, GroundPickRule.DeathBar);
            Assert.True(g.Won, g.Reason);
            var heal = her.Heal;
            var fight = g.Seconds + (g.HealCasts * (heal.CastSeconds + her.LoopSeconds));
            var missing = Math.Max(0, g.HealthLost - (g.HealCasts * heal.Heal * heal.CastChance));
            var owed = Math.Max(0, start.Mana - g.ManaLeft) + (g.HealCasts * heal.Mana) + (missing * heal.ManaPerHealth);
            var rest = (owed / her.RestManaPerSecond) + (missing / heal.PerSecond);
            var best = members[0].Rating.Best;
            return (best.XpPerKill / (fight + rest) * 3600, string.Create(CultureInfo.InvariantCulture,
                $"{best.Bolt.Name}{(best.Vulnerable ? " opened" : string.Empty)}: {fight:0.00} s, rest {rest:0.00} s for {owed:0.0} mana at {her.RestManaPerSecond:0.00} a second and {missing:0.0} health at {heal.PerSecond:0.0}"));
        };
    }

    /// <summary>Her sheet with the attributes raised and the skills over them derived as ACE derives them (<see cref="QualitiesSkills.Formula"/>), the vitals by theirs, then the skills set outright.</summary>
    private static string Apply(string json, int focus, int self, int endurance, (string Skill, uint Figure)[] skills)
    {
        var root = JsonNode.Parse(json)!.AsObject();
        var attributes = root["attributes"]!.AsArray().Select(a => a!.AsObject()).ToDictionary(a => (string)a["name"]!, StringComparer.Ordinal);
        uint Current(string name) => (uint)attributes[name]["current"]!;
        var before = new Dictionary<uint, uint> { [MageTemplate.Focus] = Current("Focus"), [MageTemplate.Self] = Current("Self"), [MageTemplate.Endurance] = Current("Endurance") };
        var after = new Dictionary<uint, uint> { [MageTemplate.Focus] = before[MageTemplate.Focus] + (uint)focus, [MageTemplate.Self] = before[MageTemplate.Self] + (uint)self, [MageTemplate.Endurance] = before[MageTemplate.Endurance] + (uint)endurance };
        foreach (var (name, by) in new[] { ("Focus", focus), ("Self", self), ("Endurance", endurance) })
        {
            attributes[name]["current"] = (uint)attributes[name]["current"]! + (uint)by;
            attributes[name]["base"] = (uint)attributes[name]["base"]! + (uint)by;
        }

        int Delta(SkillTableFormula f) => f.TryCalculate(after.GetValueOrDefault(f.Attribute1), after.GetValueOrDefault(f.Attribute2), out var a) && f.TryCalculate(before.GetValueOrDefault(f.Attribute1), before.GetValueOrDefault(f.Attribute2), out var b) ? (int)a - (int)b : 0;
        var formulas = new Dictionary<string, SkillTableFormula>(StringComparer.Ordinal)
        {
            ["WarMagic"] = QualitiesSkills.Formula(MageTemplate.WarMagic)!.Value.Formula,
            ["LifeMagic"] = QualitiesSkills.Formula(MageTemplate.LifeMagic)!.Value.Formula,
            ["CreatureEnchantment"] = QualitiesSkills.Formula(MageTemplate.CreatureEnchantment)!.Value.Formula,
            ["ItemEnchantment"] = QualitiesSkills.Formula(MageTemplate.ItemEnchantment)!.Value.Formula,
            ["ManaConversion"] = QualitiesSkills.Formula(MageTemplate.ManaConversion)!.Value.Formula,
            ["ArcaneLore"] = QualitiesSkills.Formula(MageTemplate.ArcaneLore)!.Value.Formula,
            ["MagicDefense"] = GroundDraft.MagicDefenseFormula,
        };
        foreach (var skill in root["skills"]!.AsArray().Select(s => s!.AsObject()))
        {
            var name = (string)skill["name"]!;
            if (formulas.TryGetValue(name, out var formula))
            {
                skill["current"] = (uint)((int)(uint)skill["current"]! + Delta(formula));
            }

            if (skills.FirstOrDefault(s => s.Skill == name) is { Skill: not null } set)
            {
                skill["current"] = set.Figure;
            }
        }

        var (e0, e1) = (before[MageTemplate.Endurance], after[MageTemplate.Endurance]);
        foreach (var vital in root["vitals"]!.AsArray().Select(x => x!.AsObject()))
        {
            // PlayerQualities.TryGetVitalLevelsOver: health (Endurance + 1) / 2, stamina Endurance, mana Self
            var add = (string)vital["name"]! switch
            {
                "health" => (int)(((e1 + 1) / 2) - ((e0 + 1) / 2)),
                "stamina" => (int)(e1 - e0),
                _ => (int)(after[MageTemplate.Self] - before[MageTemplate.Self]),
            };
            vital["max"] = (uint)((int)(uint)vital["max"]! + add);
        }

        return root.ToJsonString();
    }
}
