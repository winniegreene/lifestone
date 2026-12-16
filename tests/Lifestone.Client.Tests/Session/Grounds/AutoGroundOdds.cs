using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Grounds.Maps;

namespace Lifestone.Client.Tests.Session.Grounds;

/// <summary>
/// The odds file of a generated ground, <c>&lt;key&gt;.odds.json</c> beside its proof (docs/session.md section 217.9): what the way in, the spot and the way out would cost her as a level 60, 80 and 100 mage, said by the same judges the generator
/// searched the way in with, run on each level's dungeon-fit numbers. It is a figure to show the owner with the route, never a gate: no judge here refuses anything. A level with no dungeon-fit run says so and names the command that makes one.
/// </summary>
internal static class AutoGroundOdds
{
    /// <summary>The levels the owner weighs a route at.</summary>
    public static readonly int[] Levels = [60, 80, 100];

    /// <summary>The odds file's extension.</summary>
    public const string Extension = ".odds.json";

    /// <summary>What each percent in the file is, from the simulator's own definition (docs/fight-sim.md, "The samples" and the healed fights).</summary>
    public const string Meaning = "A percent is her chance of dying in one fight against the pack named beside it, from full health, with her own heals played by her rules: the simulator's seeded fights of ACE's combat code on her sheet at that level (fight-sim packs, healed). The walk meets each pack once. The generator's bar is 1 percent (GroundPickRule.DeathBar).";

    /// <summary>A dungeon-fit run's <c>level-N</c> folder and what it says of itself.</summary>
    public sealed record Fit(string Folder, string Run, int SheetLevel, string FightCode, string Finished, string Model, string? StandIns);

    /// <summary>
    /// The newest dungeon-fit run of <paramref name="character"/> whose sheet is at <paramref name="level"/> (its manifest's <c>sheet_level</c>) and that holds her kill table, or null. A folder named for a level that holds another level's
    /// sheet (ranked as if she were 60 on a level-79 sheet) is no run at that level.
    /// </summary>
    public static Fit? FitFor(string character, int level)
    {
        var runs = Path.Combine(RepositoryFiles.MainCheckout, "cache", "dungeon-fit", "runs");
        Fit? best = null;
        if (!Directory.Exists(runs))
        {
            return null;
        }

        foreach (var name in Directory.EnumerateDirectories(runs))
        {
            foreach (var run in Directory.EnumerateDirectories(name))
            {
                if (!File.Exists(Path.Combine(run, "kills.json")))
                {
                    continue;
                }

                foreach (var folder in Directory.EnumerateDirectories(run, "level-*"))
                {
                    var path = Path.Combine(folder, "manifest.json");
                    if (!File.Exists(path))
                    {
                        continue;
                    }

                    using var doc = JsonDocument.Parse(File.ReadAllText(path));
                    var root = doc.RootElement;
                    if (root.TryGetProperty("character", out var who) && who.GetString() == character && root.TryGetProperty("sheet_level", out var sheet) && sheet.GetInt32() == level
                        && root.TryGetProperty("maps", out var maps) && Directory.Exists(maps.GetString() ?? string.Empty))
                    {
                        var finished = root.TryGetProperty("finished_utc", out var f) ? f.GetString() ?? string.Empty : string.Empty;
                        if (best is null || string.CompareOrdinal(finished, best.Finished) > 0)
                        {
                            best = new Fit(folder, Path.GetRelativePath(runs, run).Replace('\\', '/'), level, root.TryGetProperty("fight_code", out var code) ? code.GetString() ?? string.Empty : string.Empty, finished,
                                root.TryGetProperty("model", out var model) ? model.GetString() ?? string.Empty : string.Empty, root.TryGetProperty("stand_ins", out var stand) ? stand.GetString() : null);
                        }
                    }
                }
            }
        }

        return best;
    }

    /// <summary>The command that makes the run <paramref name="level"/> lacks.</summary>
    public static string CommandFor(string character, int level) =>
        string.Create(CultureInfo.InvariantCulture, $"pwsh -File tools\\dungeon-fit.ps1 -Her {character} -Build cache\\dungeon-fit\\builds\\{character.ToLowerInvariant()}.json -Level {level}");

    /// <summary>
    /// The odds file's content. Per level: the way in's walks (each crossing and surface walk of the chain, judged on that level's numbers), the spot (the hold spot and the tour's cells against the packs the ranking reads there) and the way out.
    /// </summary>
    /// <param name="makeHost">A fresh generator host: the way-in creatures judge keeps its search count by host.</param>
    /// <param name="character">Whose numbers.</param>
    /// <param name="key">The ground's key.</param>
    /// <param name="mapKey">The dungeon's map key.</param>
    /// <param name="route">The way in the generator chose.</param>
    /// <param name="inputs">What the ground was generated from.</param>
    /// <param name="ground">The generated profile.</param>
    /// <param name="notes">The generator's notes, whose tour-risk lines are kept as generated.</param>
    /// <param name="sheetLine">The line naming the sheet the generator itself read.</param>
    public static JsonObject Build(Func<AutoGroundHost> makeHost, string character, string key, string mapKey, AutoRoute route, AutoGroundInputs inputs, JsonNode ground, IReadOnlyList<string> notes, string sheetLine)
    {
        var levels = new JsonObject();
        foreach (var level in Levels)
        {
            levels[level.ToString(CultureInfo.InvariantCulture)] = FitFor(character, level) is { } fit
                ? AtLevel(makeHost(), fit, level, mapKey, route, inputs, ground)
                : new JsonObject { ["not_known"] = $"no dungeon-fit run holds {character}'s numbers at a level-{level} sheet", ["command"] = CommandFor(character, level) };
        }

        return new JsonObject
        {
            ["ground"] = key,
            ["character"] = character,
            ["meaning"] = Meaning,
            ["source"] = "AutoGroundOdds: the way-in judges of AutoGround.WayIn (SpotRanking.Crossing, WayInCreatures.JudgeWalk) and AutoGround.PackCuts, each on the numbers of the dungeon-fit run whose sheet is at the level; no figure is made here",
            ["as_generated"] = new JsonObject
            {
                ["sheet"] = sheetLine,
                ["way_in_risks"] = new JsonArray([.. route.Risks.Select(r => (JsonNode?)JsonValue.Create(r.Text))]),
                ["tour_risks"] = new JsonArray([.. notes.Where(n => n.StartsWith("tour risk ", StringComparison.Ordinal)).Select(n => (JsonNode?)JsonValue.Create(n))]),
            },
            ["levels"] = levels,
            ["way_out"] = RouteReply.WayOutNotKnown,
        };
    }

    private static JsonObject AtLevel(AutoGroundHost host, Fit fit, int level, string mapKey, AutoRoute route, AutoGroundInputs inputs, JsonNode ground)
    {
        var her = AutoGroundHost.HerOf(fit.Folder, level);
        var crossing = AutoGroundHost.CrossingJudge(fit.Folder, her, mapKey);
        var walks = new Dictionary<(uint From, uint To), WayInWalk>();
        var creatures = host.WayInCreaturesJudge(fit.Folder, her.DeathBar, walks, Path.Combine(fit.Folder, "sheet.json"));

        var wayIn = new JsonArray();
        foreach (var hop in route.Hops)
        {
            var walk = string.Create(CultureInfo.InvariantCulture, $"0x{hop.FromPortal:X8} to 0x{hop.Portal.Guid:X8} '{hop.Portal.Name}', {hop.WalkMetres:0.#} m");
            if (hop.Crossing is not null)
            {
                var c = crossing(hop);
                wayIn.Add(new JsonObject { ["walk"] = walk, ["kind"] = "crossing", ["danger"] = c.Refused is not null, ["line"] = c.Refused ?? $"she survives it: {c.Why}" });
            }
            else if (!hop.InDungeon)
            {
                var refusal = creatures(hop);
                var lines = walks.TryGetValue((hop.FromPortal, hop.Portal.Guid), out var judged) ? judged.Lines : [];
                wayIn.Add(new JsonObject { ["walk"] = walk, ["kind"] = "creatures", ["danger"] = refusal is not null, ["line"] = refusal ?? $"no group she loses to is on the route ({lines.Count} group line(s) read)" });
            }
        }

        return new JsonObject
        {
            ["sheet"] = new JsonObject
            {
                ["run"] = fit.Run,
                ["folder"] = Path.GetRelativePath(RepositoryFiles.MainCheckout, fit.Folder).Replace('\\', '/'),
                ["sheet_level"] = fit.SheetLevel,
                ["fight_code"] = fit.FightCode,
                ["finished_utc"] = fit.Finished,
                ["model"] = fit.Model,
                ["stand_ins"] = fit.StandIns,
            },
            ["way_in"] = wayIn,
            ["spot"] = Spot(fit, her, mapKey, inputs, ground),
        };
    }

    /// <summary>The hold spot and the tour's cells against the packs of the ranking's own map at this level (<see cref="AutoGround.PackCuts"/>): what is cut and why.</summary>
    private static JsonObject Spot(Fit fit, Lifestone.Client.Session.Grounds.Maps.SpotHer her, string mapKey, AutoGroundInputs inputs, JsonNode ground)
    {
        var onLevel = inputs with { Her = her, Map = AutoGroundHost.RankedMapOf(fit.Folder, mapKey) ?? inputs.Map };
        var kinds = ground["targets"]!.AsArray().Where(t => t!["role"]!.GetValue<string>() == "target").Select(t => t!["wcid"]!.GetValue<uint>()).ToHashSet();
        uint Cell(JsonNode? n) => Convert.ToUInt32(n!.GetValue<string>(), 16);
        var tour = ground["tour"]!.AsArray().Select(Cell).ToArray();
        var hold = ground["hold_spots"]?.AsArray() is { Count: > 0 } spots ? (uint?)Cell(spots[0]!["cell"]) : null;
        var cuts = AutoGround.PackCuts(onLevel, tour.Concat(hold is { } h ? [h] : []).Distinct(), kinds);
        var cutTour = tour.Where(cuts.ContainsKey).ToArray();
        return new JsonObject
        {
            ["hold_spot"] = hold is not { } cell ? "none" : cuts.TryGetValue(cell, out var why) ? $"0x{cell:X8}: {why}" : $"0x{cell:X8}: she survives the packs she meets there",
            ["tour_cells"] = tour.Length,
            ["tour_cells_cut"] = cutTour.Length,
            ["tour_cuts"] = new JsonArray([.. cutTour.Take(5).Select(c => (JsonNode?)JsonValue.Create($"0x{c:X8}: {cuts[c]}"))]),
        };
    }
}
