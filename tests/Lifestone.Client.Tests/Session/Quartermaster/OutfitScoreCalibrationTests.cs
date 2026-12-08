using System.Globalization;
using System.Text.Json.Nodes;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Dat;
using Lifestone.Data.Tests;
using Xunit;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Quartermaster;

/// <summary>A test that needs the retail dats and Qwinnie's saved sheet: skipped, not failed, without either.</summary>
public sealed class RequiresSavedSheetFactAttribute : FactAttribute
{
    public RequiresSavedSheetFactAttribute()
    {
        if (!DatSet.Exists())
        {
            Skip = $"Retail dats not found in '{DatSet.ResolveDirectory()}' (set {DatSet.DirectoryEnvironmentVariable}).";
        }
        else if (!File.Exists(OutfitScoreCalibrationTests.SheetPath))
        {
            Skip = $"No saved sheet at '{OutfitScoreCalibrationTests.SheetPath}' (tools\\fight-sim.ps1 sheet --her Qwinnie --sheet-file <it>, or set {OutfitScoreCalibrationTests.SheetVariable}).";
        }
    }
}

/// <summary>
/// The outfit score against the simulator (docs/rating.md section 12, which holds the table): the gear variants of the design ranked by the client's fast score on a saved sheet, beside the simulator's all in with her
/// heals on the same her. The sheet is <c>cache\m6\armour-keep\qwinnie-60.sheet.json</c> in the main checkout (<c>tools\fight-sim.ps1 sheet --her Qwinnie --sheet-file</c>, level 60). The simulator's base is
/// <c>matchup 11540 --her-sheet</c> that file; each variant is <c>matchup 11540 --her Qwinnie --set "..."</c>, because <c>--her-sheet</c> refuses <c>--set</c>; the base on the shard read the same within 0.2%.
/// <see cref="Outfit_gains_match_the_simulator"/> runs the simulator again.
/// </summary>
public sealed class OutfitScoreCalibrationTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    public const string SheetVariable = "LIFESTONE_OUTFIT_SHEET";

    /// <summary>The sheet the recorded figures were made on: Qwinnie at level 60 as saved (<c>tools\fight-sim.ps1 sheet --her Qwinnie --sheet-file</c>), in the main checkout's cache.</summary>
    public static string SheetPath => Environment.GetEnvironmentVariable(SheetVariable) is { Length: > 0 } given ? given : Path.Combine(RepositoryFiles.MainCheckout, "cache", "m6", "armour-keep", "qwinnie-60.sheet.json");

    /// <summary>The Armored Tusker, her ground's creature at level 60 (the Tusker Armory's profile).</summary>
    private const uint ArmoredTusker = 11540;

    /// <summary>The simulator's spread from run to run: about 3% (the design's section 1: "the Minor row beats the Major row on the Armored Tusker"). Two variants closer than it are no order to keep.</summary>
    private const double RunToRunSpread = 0.03;

    /// <summary>
    /// One variant of the design's section 1: the attributes it raises (a cantrip is a flat bonus to the figure; the simulator's <c>--set</c> raises the ranks, so the base rises with it) and the skills it sets outright, as the
    /// simulator was given them. Its figure is the simulator's <c>ALL IN WITH HER HEALS</c> row, one on her, in M xp an hour.
    /// </summary>
    private sealed record Variant(string Name, int Focus, int Self, int Endurance, (string Skill, uint Figure)[] Skills, double Simulator);

    // tools\fight-sim.ps1 matchup 11540 --her-sheet qwinnie-60.sheet.json (the base) and --her Qwinnie --set "..." (each variant), 2026-12-07 04:23 UTC: cache\m6\armour-keep\sim-60\11540-*.txt, the ALL IN WITH HER HEALS row, 1 on her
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

    [RequiresSavedSheetFact]
    public void The_recorded_simulator_order_is_kept() => Check(Variants.Select(v => (v, v.Simulator)).ToList(), SheetPath);

    /// <summary>
    /// The variants run again on her as she is now. Her save is written to a fresh sheet first (<c>tools\fight-sim.ps1 sheet --her Qwinnie</c>); the base is <c>matchup 11540 --her-sheet</c> that sheet, each variant
    /// <c>matchup 11540 --her Qwinnie --set "..."</c> with the variant's raises over that sheet's figures, and the client rates the same sheet. Her save moves while she climbs, so the variants are never asked of the
    /// recorded sheet's figures against her save of another day. <c>Tier=Tool</c>: it runs the simulator nine times (minutes) and reads her live save. The variants are skill figures, not pieces: the client has no outfit sheet
    /// of a saved file, so <c>--wear</c> is not asked here (<c>TODO(outfit-tool-wear)</c>); a worn piece's sheet is proved in <c>OutfitSheetTests</c>.
    /// </summary>
    [RequiresSavedSheetFact]
    [Trait("Tier", "Tool")]
    public void Outfit_gains_match_the_simulator()
    {
        var c = CultureInfo.InvariantCulture;
        var now = Path.Combine(RepositoryFiles.Root, "cache", "outfit-tool", "qwinnie-now.sheet.json");
        Directory.CreateDirectory(Path.GetDirectoryName(now)!);
        File.Delete(now);
        Run(["sheet", "--her", "Qwinnie", "--sheet-file", now]);
        Assert.True(File.Exists(now), "fight-sim wrote no sheet at " + now);
        var recorded = JsonNode.Parse(File.ReadAllText(SheetPath))!.AsObject();
        var fresh = JsonNode.Parse(File.ReadAllText(now))!.AsObject();
        var variants = Variants.Select(v => Shifted(v, recorded, fresh)).ToList();
        Check([.. variants.Select(v => (v, Simulate(v.Skills.Length == 0 && v.Focus == 0 && v.Endurance == 0 ? ["--her-sheet", now] : ["--her", "Qwinnie", "--set", SetOf(v)])))], now);

        string SetOf(Variant v)
        {
            var parts = new List<string>();
            foreach (var (name, by) in new[] { ("Focus", v.Focus), ("Self", v.Self), ("Endurance", v.Endurance) })
            {
                if (by != 0)
                {
                    parts.Add(string.Create(c, $"{name}={Figure(fresh, "attributes", name) + by}"));
                }
            }

            parts.AddRange(v.Skills.Select(s => string.Create(c, $"{System.Text.RegularExpressions.Regex.Replace(s.Skill, "(?<=[a-z])(?=[A-Z])", " ")}={s.Figure}")));
            return string.Join(",", parts);
        }
    }

    /// <summary>A figure of a sheet: an attribute's or a skill's <c>current</c>.</summary>
    private static uint Figure(JsonObject sheet, string table, string name) => (uint)sheet[table]!.AsArray().Select(x => x!.AsObject()).First(x => (string)x["name"]! == name)["current"]!;

    /// <summary>The variant on another sheet: each skill it sets raised over that sheet's figure by as much as the recorded variant raised it over the recorded sheet's.</summary>
    private static Variant Shifted(Variant v, JsonObject recorded, JsonObject fresh) =>
        v with { Skills = [.. v.Skills.Select(s => (s.Skill, (uint)((int)Figure(fresh, "skills", s.Skill) + ((int)s.Figure - (int)Figure(recorded, "skills", s.Skill)))))] };

    /// <summary>One run of the simulator; its output.</summary>
    private static string Run(string[] arguments)
    {
        var start = new System.Diagnostics.ProcessStartInfo("pwsh") { WorkingDirectory = RepositoryFiles.Root, RedirectStandardOutput = true, UseShellExecute = false };
        foreach (var a in (string[])["-NoProfile", "-File", Path.Combine("tools", "fight-sim.ps1"), .. arguments])
        {
            start.ArgumentList.Add(a);
        }

        using var run = System.Diagnostics.Process.Start(start)!;
        var text = run.StandardOutput.ReadToEnd();
        Assert.True(run.WaitForExit(TimeSpan.FromMinutes(15)), "fight-sim did not end within 15 minutes"); // a matchup's 2,000 fights with her heals: under a minute on this machine
        return text;
    }

    /// <summary>The simulator's <c>ALL IN WITH HER HEALS</c> row, one on her, in M xp an hour.</summary>
    private double Simulate(string[] her)
    {
        var text = Run(["matchup", ArmoredTusker.ToString(CultureInfo.InvariantCulture), .. her]);
        var lines = text.Split('\n');
        var at = Array.FindIndex(lines, l => l.StartsWith("ALL IN WITH HER HEALS", StringComparison.Ordinal));
        Assert.True(at >= 0, "no ALL IN WITH HER HEALS row: " + text[^Math.Min(text.Length, 2000)..]);
        var row = lines.Skip(at).First(l => l.TrimStart().StartsWith("1 on her", StringComparison.Ordinal)).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return double.Parse(row[8], CultureInfo.InvariantCulture);
    }

    private void Check(List<(Variant Variant, double Simulator)> variants, string sheet)
    {
        var rows = Rate(variants.Select(v => (v.Variant.Name, Json: Apply(File.ReadAllText(sheet), v.Variant), v.Simulator)).ToList());
        var c = CultureInfo.InvariantCulture;
        var base0 = rows[0];
        foreach (var r in rows)
        {
            output.WriteLine(string.Create(c, $"{r.Name,-32} client {r.Client.XpPerHour / 1e6,6:0.00} M ({((r.Client.XpPerHour / base0.Client.XpPerHour) - 1) * 100,6:+0.0;-0.0}%)  simulator {r.Simulator,6:0.00} M ({((r.Simulator / base0.Simulator) - 1) * 100,6:+0.0;-0.0}%)  {r.Client.Why}"));
        }

        var wrong = new List<string>();
        foreach (var r in rows.Skip(1))
        {
            // the client's gain has the simulator's sign: never the opposite one (a gain of nothing where the simulator's is inside its spread, Major Endurance's, is no sign against it)
            var (client, simulator) = ((r.Client.XpPerHour / base0.Client.XpPerHour) - 1, (r.Simulator / base0.Simulator) - 1);
            if (Math.Sign(client) * Math.Sign(simulator) < 0)
            {
                wrong.Add(string.Create(c, $"{r.Name}: the simulator's gain is {simulator * 100:+0.0;-0.0}%, the client's {client * 100:+0.0;-0.0}%"));
            }
        }

        for (var i = 0; i < rows.Count; i++)
        {
            for (var j = 0; j < rows.Count; j++)
            {
                if (rows[j].Simulator > rows[i].Simulator * (1 + RunToRunSpread) && !(rows[j].Client.XpPerHour > rows[i].Client.XpPerHour))
                {
                    wrong.Add(string.Create(c, $"the simulator puts {rows[j].Name} ({rows[j].Simulator:0.00} M) over {rows[i].Name} ({rows[i].Simulator:0.00} M); the client has {rows[j].Client.XpPerHour / 1e6:0.00} M against {rows[i].Client.XpPerHour / 1e6:0.00} M"));
                }
            }
        }

        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    /// <summary>Her sheet with the variant's figures, derived as ACE derives them: each skill by its formula over the raised attributes (<see cref="QualitiesSkills.Formula"/>), the vitals by theirs, then the skills set outright.</summary>
    private static string Apply(string json, Variant v)
    {
        var root = JsonNode.Parse(json)!.AsObject();
        var attributes = root["attributes"]!.AsArray().Select(a => a!.AsObject()).ToDictionary(a => (string)a["name"]!, StringComparer.Ordinal);
        uint Current(string name) => (uint)attributes[name]["current"]!;
        var before = new Dictionary<uint, uint> { [MageTemplate.Focus] = Current("Focus"), [MageTemplate.Self] = Current("Self"), [MageTemplate.Endurance] = Current("Endurance") };
        var after = new Dictionary<uint, uint> { [MageTemplate.Focus] = before[MageTemplate.Focus] + (uint)v.Focus, [MageTemplate.Self] = before[MageTemplate.Self] + (uint)v.Self, [MageTemplate.Endurance] = before[MageTemplate.Endurance] + (uint)v.Endurance };
        foreach (var (name, by) in new[] { ("Focus", v.Focus), ("Self", v.Self), ("Endurance", v.Endurance) })
        {
            attributes[name]["current"] = (uint)attributes[name]["current"]! + (uint)by;
            attributes[name]["base"] = (uint)attributes[name]["base"]! + (uint)by;
        }

        uint Attr(Dictionary<uint, uint> set, uint id) => set.GetValueOrDefault(id);
        int Delta(SkillTableFormula f) => f.TryCalculate(Attr(after, f.Attribute1), Attr(after, f.Attribute2), out var a) && f.TryCalculate(Attr(before, f.Attribute1), Attr(before, f.Attribute2), out var b) ? (int)a - (int)b : 0;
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

            if (v.Skills.FirstOrDefault(s => s.Skill == name) is { Skill: not null } set)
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

    private List<(string Name, OutfitVerdict Client, double Simulator)> Rate(List<(string Name, string Json, double Simulator)> sheets)
    {
        using var doc = System.Text.Json.JsonDocument.Parse(sheets[0].Json);
        var account = doc.RootElement.TryGetProperty("save", out var save) && save.ValueKind == System.Text.Json.JsonValueKind.Object ? save.GetProperty("account_name").GetString() ?? string.Empty : string.Empty;
        var tables = HerTables.FromDats(fixture.Dats, account);
        var times = CreatureAttackTimes.For(fixture.Dats);
        var paces = CreaturePaces.For(fixture.Dats);
        var kind = Bestiary.Find(ArmoredTusker);
        Assert.NotNull(kind);
        var pack = new OutfitPack("tusker-armory", [(kind, 1)], "one Armored Tusker on her, as the simulator's row");
        return [.. sheets.Select(s => (s.Name, OutfitScore.Fast(HerSheetFile.FromJson(s.Json, tables), pack, times, paces), s.Simulator))];
    }
}
