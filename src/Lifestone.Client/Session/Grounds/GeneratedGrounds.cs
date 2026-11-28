using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.Session.Travel;

namespace Lifestone.Client.Session.Grounds;

/// <summary>One generated ground's files as a host read them: the profile, its proof and its travel overlay (null for a file that is not there).</summary>
/// <param name="Key">The ground's key: its folder's name.</param>
/// <param name="Profile">The text of <c>&lt;key&gt;.json</c>.</param>
/// <param name="Proof">The text of <c>&lt;key&gt;.proof.json</c>, or null.</param>
/// <param name="Travel">The text of <c>&lt;key&gt;.travel.json</c>, or null.</param>
public sealed record GeneratedGroundFiles(string Key, string Profile, string? Proof, string? Travel);

/// <summary>
/// The generated grounds a run may hunt (docs/session.md section 217.6): the profiles <see cref="AutoGround"/> wrote, each with its travel overlay and its proof. A profile is taken only when its proof names no refusal,
/// says its walks arrived, and was made for the profile's exact text. Every other one is refused by name (<see cref="Refused"/>), and so is one whose key an embedded profile holds: the hand file wins.
/// </summary>
/// <remarks>
/// This library reads no file. A host reads the folder of <c>--autopilot-grounds-dir</c> (one folder a ground: <c>&lt;key&gt;/&lt;key&gt;.json</c>, <c>.travel.json</c>, <c>.proof.json</c>) and hands the texts to
/// <see cref="Supply"/> once, before the grounds or the travel routes are first read; with nothing supplied, only the embedded profiles exist.
/// </remarks>
public static class GeneratedGrounds
{
    /// <summary>The option that names the folder (<c>--autopilot-grounds-dir</c>).</summary>
    public const string Option = "--autopilot-grounds-dir";

    private static IReadOnlyList<GeneratedGroundFiles>? _supplied;
    private static readonly Lazy<Read> Loaded = new(() =>
    {
        // A read before the host's Supply would leave the generated grounds out for the whole run, silently: it fails here instead, and every later read with it.
        if (LateRead(Environment.GetCommandLineArgs(), _supplied is not null) is { } problem)
        {
            throw new InvalidOperationException(problem);
        }

        return ReadFiles(_supplied ?? [], GroundCatalog.EmbeddedKeys(), TravelRoutes.ResourceText());
    });

    /// <summary>The named problem of a first read of the grounds on a command line that asks for generated grounds when none were supplied yet, or null.</summary>
    /// <param name="commandLine">The process's command line.</param>
    /// <param name="supplied">Whether <see cref="Supply"/> was called.</param>
    internal static string? LateRead(IEnumerable<string> commandLine, bool supplied) =>
        !supplied && commandLine.Any(a => a == Option || a.StartsWith(Option + "=", StringComparison.Ordinal))
            ? $"{Option} was given, and the grounds were read before the host supplied the generated grounds: the host calls GeneratedGrounds.Supply first (docs/session.md section 217.6)"
            : null;

    /// <summary>What the supplied files gave: the grounds taken, the travel file with their overlays merged in, and every ground refused with the reason.</summary>
    /// <param name="Grounds">The profiles taken, in key order.</param>
    /// <param name="TravelJson">The embedded travel file's text with the taken grounds' overlays merged in, or null when none was merged.</param>
    /// <param name="Refused">Each refused ground's key and the named reason.</param>
    internal sealed record Read(IReadOnlyList<HuntingGround> Grounds, string? TravelJson, IReadOnlyDictionary<string, string> Refused);

    /// <summary>Hands over the generated grounds' files. Called once by the host, before the grounds or the travel routes are first read: both are read once, so a later call throws.</summary>
    /// <param name="files">One entry a ground's folder.</param>
    public static void Supply(IReadOnlyList<GeneratedGroundFiles> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        if (Loaded.IsValueCreated)
        {
            throw new InvalidOperationException($"{Option}: the grounds were already read; the generated grounds are supplied before the first read");
        }

        _supplied = files;
    }

    /// <summary>The generated grounds that are not usable, each with the named reason. A hunt order for one is refused with it.</summary>
    public static IReadOnlyDictionary<string, string> Refused => Loaded.Value.Refused;

    internal static Read Current => Loaded.Value;
    /// <summary>The SHA-256 of a profile's text, in hex: what a proof is made for.</summary>
    public static string Sha256(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.Replace("\r\n", "\n", StringComparison.Ordinal))));

    /// <summary>A proof's text: the profile it is for, the refusals standing against the ground, and whether each walk arrived.</summary>
    /// <param name="key">The ground's key.</param>
    /// <param name="profileJson">The profile's text.</param>
    /// <param name="refusals">The named TODOs that keep the ground from being used.</param>
    /// <param name="walkPassed">Whether the dungeon's walk proof arrived on every leg; null when it has not run.</param>
    /// <param name="wayInPassed">Whether the way in's walk proof arrived on every leg; null when it has not run.</param>
    /// <param name="cacheKey">What the ground was generated from (<c>AutoGround</c>'s key parts), by name.</param>
    /// <param name="lines">The walks' lines, for the reader.</param>
    public static string ProofJson(string key, string profileJson, IEnumerable<string> refusals, bool? walkPassed, bool? wayInPassed, IReadOnlyDictionary<string, string> cacheKey, IEnumerable<string> lines)
    {
        var all = refusals.ToList();
        if (walkPassed != true)
        {
            all.Add(walkPassed is null ? "TODO(auto-ground-body-run): the dungeon's walk proof has not run" : "TODO(auto-ground-body-run): the dungeon's walk proof did not arrive on every leg");
        }

        if (wayInPassed != true)
        {
            all.Add(wayInPassed is null ? "TODO(auto-ground-way-in-walk): the way in's walk proof has not run" : "TODO(auto-ground-way-in-walk): the way in's walk proof did not arrive on every leg");
        }

        var proof = new JsonObject
        {
            ["key"] = key,
            ["profile_sha256"] = Sha256(profileJson),
            ["refusals"] = new JsonArray([.. all.Select(r => (JsonNode)r)]),
            ["walk_passed"] = walkPassed,
            ["way_in_passed"] = wayInPassed,
            ["cache_key"] = new JsonObject(cacheKey.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => KeyValuePair.Create(p.Key, (JsonNode?)p.Value))),
            ["lines"] = new JsonArray([.. lines.Select(l => (JsonNode)l)]),
        };
        return proof.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n";
    }

    /// <summary>The text of <c>&lt;key&gt;.cuts.json</c>: what the pack rule cut, as data for the ground's picture (docs/dungeon-maps.md, "The walk on the picture"). No run reads it.</summary>
    public static string CutsJson(string key, IEnumerable<MapWalkCut> cuts)
    {
        var list = new JsonArray();
        foreach (var cut in cuts)
        {
            var row = new JsonObject { ["kind"] = cut.Kind == MapWalkKind.Hold ? "hold_spot" : "tour", ["cell"] = $"0x{cut.Cell:X8}" };
            if (cut.Point is { } p)
            {
                row["point"] = new JsonObject { ["x"] = Math.Round(p.X, 4), ["y"] = Math.Round(p.Y, 4), ["z"] = Math.Round(p.Z, 4) };
            }

            row["reason"] = cut.Reason;
            list.Add(row);
        }

        return new JsonObject { ["key"] = key, ["cuts"] = list }.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n";
    }

    /// <summary>Reads a <see cref="CutsJson"/> text. A text that is not one throws <see cref="JsonException"/> or <see cref="FormatException"/>.</summary>
    public static IReadOnlyList<MapWalkCut> ReadCuts(string cutsJson)
    {
        var cuts = new List<MapWalkCut>();
        foreach (var row in JsonNode.Parse(cutsJson)?["cuts"] as JsonArray ?? throw new JsonException("no cuts list"))
        {
            var kind = row?["kind"]?.GetValue<string>() switch
            {
                "tour" => MapWalkKind.Tour,
                "hold_spot" => MapWalkKind.Hold,
                var other => throw new JsonException($"a cut's kind is tour or hold_spot, not '{other}'"),
            };
            Vector3? point = row!["point"] is JsonObject p ? new Vector3(p["x"]!.GetValue<float>(), p["y"]!.GetValue<float>(), p["z"]!.GetValue<float>()) : null;
            cuts.Add(new MapWalkCut(kind, Convert.ToUInt32(row["cell"]!.GetValue<string>(), 16), point, row["reason"]!.GetValue<string>()));
        }

        return cuts;
    }

    /// <summary>Why a ground's files may not be used, or null: the proof is missing, is for another text, names a refusal, or the profile does not load.</summary>
    internal static string? Check(string key, string profileJson, string? proofJson, out HuntingGround? ground)
    {
        ground = null;
        if (proofJson is null)
        {
            return "TODO(auto-ground-body-run): no proof stands beside the profile";
        }

        JsonNode? proof;
        try
        {
            proof = JsonNode.Parse(proofJson);
        }
        catch (JsonException e)
        {
            return $"the proof is not JSON: {e.Message}";
        }

        if (proof?["profile_sha256"]?.GetValue<string>() != Sha256(profileJson))
        {
            return "TODO(auto-ground-body-run): the profile's text is not the one its proof was made for";
        }

        if (proof["refusals"] is JsonArray { Count: > 0 } refusals)
        {
            return string.Join("; ", refusals.Select(r => r!.GetValue<string>()));
        }

        try
        {
            ground = GroundCatalog.Parse(key + ".json", profileJson);
            return null;
        }
        catch (GroundProfileException e)
        {
            return $"the catalog refuses the profile: {e.Message}";
        }
    }

    /// <summary>Judges the supplied grounds against the embedded keys and the embedded travel file, in key order.</summary>
    internal static Read ReadFiles(IEnumerable<GeneratedGroundFiles> files, IReadOnlySet<string> embeddedKeys, string? travelJson)
    {
        var grounds = new List<HuntingGround>();
        var refused = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var merged = travelJson;
        foreach (var f in files.OrderBy(f => f.Key, StringComparer.Ordinal))
        {
            if (embeddedKeys.Contains(f.Key))
            {
                refused[f.Key] = "an embedded profile has this key, and the hand file wins";
                continue;
            }

            var why = Check(f.Key, f.Profile, f.Proof, out var ground);
            string? withOverlay = null;
            if (why is null && merged is not null)
            {
                why = f.Travel is { } overlay ? MergeTravel(merged, f.Key, overlay, out withOverlay) : "TODO(auto-ground-way-in): no travel overlay stands beside the profile";
            }

            if (why is not null)
            {
                refused[f.Key] = why;
                continue;
            }

            grounds.Add(ground!);
            merged = withOverlay ?? merged;
        }

        return new Read(grounds, ReferenceEquals(merged, travelJson) ? null : merged, refused);
    }
    /// <summary>
    /// Merges a ground's travel overlay into the travel file's text: its places, edges and ways home under keys the file does not hold yet, and its routes under its own ground key. The merged text must read as a travel
    /// file (<see cref="TravelRoutes.Parse"/>); a named reason comes back when it does not, and the file's text is left as it was.
    /// </summary>
    internal static string? MergeTravel(string travelJson, string key, string overlayJson, out string? merged)
    {
        merged = null;
        try
        {
            var root = JsonNode.Parse(travelJson)!.AsObject();
            var overlay = JsonNode.Parse(overlayJson)!.AsObject();
            foreach (var list in new[] { "places", "edges", "ways_home" })
            {
                var have = root[list]!.AsArray();
                var keys = have.Select(e => e!["key"]!.GetValue<string>()).ToHashSet(StringComparer.Ordinal);
                foreach (var item in overlay[list] as JsonArray ?? [])
                {
                    if (keys.Add(item!["key"]!.GetValue<string>()))
                    {
                        have.Add(item.DeepClone());
                    }
                }
            }

            var grounds = root["grounds"]!.AsObject();
            if (grounds.ContainsKey(key))
            {
                return $"the travel file already routes '{key}'";
            }

            if (overlay["grounds"]?[key] is not { } routes)
            {
                return $"TODO(auto-ground-way-in): the travel overlay has no routes for '{key}'";
            }

            grounds[key] = routes.DeepClone();
            var text = root.ToJsonString();
            _ = TravelRoutes.Parse(TravelRoutes.FileName, text); // the merged text is the travel file itself
            merged = text;
            return null;
        }
        catch (Exception e) when (e is JsonException or TravelRoutesException or InvalidOperationException or NullReferenceException or KeyNotFoundException)
        {
            return $"the travel overlay does not merge: {e.Message}";
        }
    }
}
