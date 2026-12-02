using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;
using Lifestone.Client.Tests.Session.Grounds.Maps;
using Lifestone.Data.Tests;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Grounds;

/// <summary>
/// A quest place's request and the places made before it (docs/session.md section 217.8): the folder's <c>request.json</c> (its key, name, goals or landblock, and start), and the travel file with every other place of the
/// places' folder merged in, as a run reads them.
/// </summary>
internal static class AutoPlaceFiles
{
    /// <summary>The variable naming the place's folder: <c>tools\auto-ground.ps1 -Place</c> sets it.</summary>
    public const string Variable = "LIFESTONE_AUTO_PLACE";

    /// <summary>A place's request; with <see cref="Join"/>, a walk-only join's (its end, <c>-To</c>).</summary>
    public sealed record Request(string Key, string Name, IReadOnlyList<AutoPlaceGoal> Goals, ushort? Landblock, (uint Cell, Vector3 Point)? From, (uint Cell, Vector3 Point)? Join = null);

    private static Vector3 V(JsonNode n) => new(n[0]!.GetValue<float>(), n[1]!.GetValue<float>(), n[2]!.GetValue<float>());

    private static uint Hex(JsonNode n) => Convert.ToUInt32(n.GetValue<string>(), 16);

    public static Request Read(string folder)
    {
        var r = JsonNode.Parse(File.ReadAllText(Path.Combine(folder, "request.json")))!;
        var goals = (r["goals"]?.AsArray() ?? []).Select(g => new AutoPlaceGoal(g!["name"]!.GetValue<string>(), Hex(g["cell"]!), V(g["point"]!))).ToList();
        return new Request(r["key"]!.GetValue<string>(), r["name"]!.GetValue<string>(), goals, r["landblock"] is { } lb ? (ushort)Hex(lb) : null, r["from"] is JsonObject f ? (Hex(f["cell"]!), V(f["point"]!)) : null,
            r["join"] is JsonObject j ? (Hex(j["cell"]!), V(j["point"]!)) : null);
    }

    /// <summary>The hand travel file with the places of <paramref name="root"/> merged in (all but <paramref name="except"/>), and the keys of the places they made.</summary>
    public static (TravelRoutes Travel, string Text, IReadOnlySet<string> Generated, IReadOnlyDictionary<string, string> Refused) Known(string root, string? except)
    {
        var files = Directory.Exists(root)
            ? Directory.EnumerateDirectories(root).Select(Path.GetFileName).Where(k => k != except).Select(k => (Key: k!, Dir: Path.Combine(root, k!)))
                .Select(f => new GeneratedGroundFiles(f.Key, null, ReadText(f.Dir, f.Key + ".proof.json"), ReadText(f.Dir, f.Key + ".travel.json"))).Where(f => f.Travel is not null).ToList()
            : [];
        var hand = TravelRoutes.ResourceText()!;
        if (AutoGroundHost.Land is { } land && Lifestone.Client.Movement.Wayfinding.LandGraph.Routes is null)
        {
            Lifestone.Client.Movement.Wayfinding.LandGraph.Supply(land); // a place proved with the land graph is taken only with it (217.8): a join of it is made and proved with the same graph
        }

        var read = GeneratedGrounds.ReadFiles(files, GroundCatalog.EmbeddedKeys(), hand);
        var text = read.TravelJson ?? hand;
        var handKeys = JsonNode.Parse(hand)!["places"]!.AsArray().Select(p => p!["key"]!.GetValue<string>()).ToHashSet(StringComparer.Ordinal);
        var generated = JsonNode.Parse(text)!["places"]!.AsArray().Select(p => p!["key"]!.GetValue<string>()).Where(k => !handKeys.Contains(k)).ToHashSet(StringComparer.Ordinal);
        return (TravelRoutes.Parse(TravelRoutes.FileName, text), text, generated, read.Refused);
    }

    private static string? ReadText(string dir, string name) => Path.Combine(dir, name) is var p && File.Exists(p) ? File.ReadAllText(p) : null;
}

/// <summary>
/// The quest place's command (docs/session.md section 217.8): the way from the travel file's start, or from the request's own start, to the place's first goal, by <see cref="AutoGround.WayTo"/> over the pinned world SQL's portals
/// with the dats' buildings, written as a travel-only overlay (<see cref="AutoPlace.Overlay"/>) with its first proof. The walk proof is <c>AutoGroundWalkTests.A_body_walks_the_generated_place_s_way</c>. A tool: <c>Tier=Tool</c>,
/// skipped without its variable.
/// </summary>
public sealed class AutoPlaceRunTests(DatSetFixture dats, MapWorldFixture sql, ITestOutputHelper output) : IClassFixture<DatSetFixture>, IClassFixture<MapWorldFixture>
{
    [AutoPlaceFact]
    [Trait("Tier", "Tool")]
    public void Generate_the_named_place_into_cache()
    {
        var folder = Environment.GetEnvironmentVariable(AutoPlaceFiles.Variable)!;
        var request = AutoPlaceFiles.Read(folder);
        var world = sql.World ?? throw new InvalidOperationException("the pinned world SQL zip is not on disk");
        var host = new AutoGroundHost(dats, world);
        var fit = Environment.GetEnvironmentVariable(AutoGroundRunTests.FitVariable) is { Length: > 0 } f ? Path.Combine(RepositoryFiles.MainCheckout, f) : null;
        var (level, quests) = (0, (IReadOnlySet<string>)new HashSet<string>());
        if (fit is not null)
        {
            (_, quests, _) = AutoGroundHost.KillsOf(fit);
            level = int.Parse(Path.GetFileName(fit.TrimEnd('\\', '/'))["level-".Length..], CultureInfo.InvariantCulture);
        }

        var spells = fit is null ? (IReadOnlySet<uint>)new HashSet<uint>() : AutoGroundHost.SpellsOf(fit);
        var (known, _, generated, _) = AutoPlaceFiles.Known(Path.GetDirectoryName(folder)!, request.Key);
        var refusals = new List<string>();
        var notes = new List<string>();

        // The goals: the request's, or the one arrival a placed portal gives the landblock (a dungeon's).
        var goals = request.Goals.ToList();
        if (goals.Count == 0 && request.Landblock is { } lb)
        {
            var into = world.Portals.Where(p => p.Destination >> 16 == lb).GroupBy(p => (p.Destination, X: MathF.Round(p.DestinationPoint.X, 2), Y: MathF.Round(p.DestinationPoint.Y, 2), Z: MathF.Round(p.DestinationPoint.Z, 2))).ToList();
            if (into.Count == 1)
            {
                goals.Add(new AutoPlaceGoal($"the arrival of {into[0].First().Name}", into[0].Key.Destination, into[0].First().DestinationPoint));
            }
            else
            {
                refusals.Add(into.Count == 0
                    ? $"TODO(auto-place-goal): no placed portal leads into landblock 0x{lb:X4}, so the request names a cell and a point (-Cell, -Point)"
                    : $"TODO(auto-place-goal): {into.Count} arrivals lead into landblock 0x{lb:X4} ({string.Join(", ", into.Select(g => $"0x{g.Key.Destination:X8} by {g.First().Name}"))}): the request names one (-Cell, -Point)");
            }
        }

        var start = request.From ?? (GroundDraft.OutdoorCell(known.StartLifestone.Cell, known.StartLifestone.Origin), known.StartLifestone.Origin);
        var refusedWalks = AutoGroundHost.RefusedWalks();
        AutoRoute? route = null;
        JsonObject overlay = new() { ["kind"] = AutoPlace.Kind, ["key"] = request.Key, ["places"] = new JsonArray(), ["edges"] = new JsonArray(), ["extends"] = new JsonObject(), ["ways_home"] = new JsonArray() };
        if (request.Join is { } end)
        {
            // A walk-only join (217.8, "Joins"): no search; the walk proof walks it.
            if (request.From is null)
            {
                refusals.Add("TODO(auto-place-join): a join names its start (-From)");
            }
            else
            {
                overlay = AutoPlace.Join(request.Key, request.Name, start, new AutoPlaceGoal("the join's end", end.Cell, end.Point), goals, known, generated, refusals);
            }
        }
        else if (goals.Count > 0)
        {
            route = AutoGround.WayTo(world.Portals, start.Item1, start.Item2, goals[0].Cell, goals[0].Point, goals[0].Name, level, quests, known.Edges.Select(e => e.Guid).ToHashSet(), known, host.IsBuildingCell, refusedWalks.Select(w => (w.From, w.To)).ToHashSet());
            overlay = AutoPlace.Overlay(request.Key, request.Name, route, goals, start, known, generated, refusals);
            notes.AddRange(AutoPlace.Notes(route, goals));
        }

        overlay["goals"] ??= new JsonArray([.. goals.Select(g => (JsonNode)new JsonObject { ["name"] = g.Name, ["cell"] = $"0x{g.Cell:X8}", ["point"] = new JsonObject { ["x"] = g.Point.X, ["y"] = g.Point.Y, ["z"] = g.Point.Z } })]);
        overlay["start"] ??= new JsonObject { ["cell"] = $"0x{start.Item1:X8}", ["point"] = new JsonObject { ["x"] = start.Item2.X, ["y"] = start.Item2.Y, ["z"] = start.Item2.Z } };
        var keyParts = new Dictionary<string, string>
        {
            ["level"] = level.ToString(CultureInfo.InvariantCulture),
            ["lifestone_recall"] = spells.Contains(Lifestone.Client.Session.Fighter.RecallHome.LifestoneRecallSpell) ? "yes" : "no",
            ["fit"] = fit is null ? "none" : Path.GetRelativePath(RepositoryFiles.MainCheckout, fit).Replace('\\', '/'),
        };
        var text = overlay.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n";
        File.WriteAllText(Path.Combine(folder, request.Key + ".travel.json"), text);
        File.WriteAllText(Path.Combine(folder, request.Key + ".proof.json"), GeneratedGrounds.PlaceProofJson(request.Key, text, refusals, null, keyParts, [], AutoGroundHost.MadeBy));

        var report = new StringBuilder();
        report.Append(CultureInfo.InvariantCulture, $"{request.Key}: {request.Name}; for level {level}; quests {string.Join(", ", quests.Order(StringComparer.Ordinal))}\n");
        report.Append(CultureInfo.InvariantCulture, $"from 0x{start.Item1:X8} ({start.Item2.X:0.#}, {start.Item2.Y:0.#}, {start.Item2.Z:0.#}){(request.From is null ? " (the travel file's start lifestone)" : string.Empty)}\n");
        foreach (var g in goals)
        {
            report.Append(CultureInfo.InvariantCulture, $"goal '{g.Name}' in 0x{g.Cell:X8} ({g.Point.X:0.##}, {g.Point.Y:0.##}, {g.Point.Z:0.##})\n");
        }

        foreach (var h in route?.Hops ?? [])
        {
            report.Append(h.Portal.Guid == AutoGround.PlaceGoal
                ? string.Create(CultureInfo.InvariantCulture, $"  from 0x{h.From:X8} walk {h.WalkMetres:0.#} m (straight) to the goal\n")
                : string.Create(CultureInfo.InvariantCulture, $"  from 0x{h.From:X8} walk {h.WalkMetres:0.#} m (straight) to 0x{h.Portal.Guid:X8} '{h.Portal.Name}' (wcid {h.Portal.Wcid}) in 0x{h.Portal.Cell:X8}; level {h.Portal.MinLevel?.ToString(CultureInfo.InvariantCulture) ?? "-"} to {h.Portal.MaxLevel?.ToString(CultureInfo.InvariantCulture) ?? "-"}, quest {h.Portal.Quest ?? "none"}; it puts her in 0x{h.Portal.Destination:X8}\n"));
        }

        foreach (var w in refusedWalks)
        {
            report.Append(CultureInfo.InvariantCulture, $"  a chain tried before this one was refused by the walk proof: the walk from 0x{w.From:X8} to 0x{w.To:X8} ({w.Why})\n");
        }

        report.Append(CultureInfo.InvariantCulture, $"places made: {string.Join(", ", overlay["places"]!.AsArray().Select(p => $"{p!["key"]} [{string.Join(", ", p["landblocks"]!.AsArray())}]"))}; extended: {string.Join(", ", (overlay["extends"] as JsonObject ?? []).Select(e => $"{e.Key} + [{string.Join(", ", e.Value!.AsArray())}]"))}; edges new: {overlay["edges"]!.AsArray().Count}\n");
        foreach (var r in refusals)
        {
            report.Append(CultureInfo.InvariantCulture, $"refusal\t{r}\n");
        }

        foreach (var n in notes)
        {
            report.Append(CultureInfo.InvariantCulture, $"note\t{n}\n");
        }

        File.WriteAllText(Path.Combine(folder, request.Key + ".txt"), report.ToString());
        output.WriteLine(report.ToString());
    }
}

/// <summary>The place command's switch: skipped without <see cref="AutoPlaceFiles.Variable"/>, the dats or the pinned dump.</summary>
internal sealed class AutoPlaceFactAttribute : FactAttribute
{
    public AutoPlaceFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(AutoPlaceFiles.Variable)))
        {
            Skip = $"the place command: set {AutoPlaceFiles.Variable} to the place's folder (tools\\auto-ground.ps1 -Place)";
        }
        else if (!Lifestone.Data.Dat.DatSet.Exists())
        {
            Skip = "the place command needs the retail dats";
        }
        else if (PinnedWorldSql.Zip() is null)
        {
            Skip = "the place command needs the pinned world SQL dump under server/runtime/downloads of the main checkout";
        }
    }
}
