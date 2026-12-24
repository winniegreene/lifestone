using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.Session.Travel;

namespace Lifestone.Client.Session.Grounds;

/// <summary>One generated ground's or quest place's files as a host read them: the profile, its proof and its travel overlay (null for a file that is not there).</summary>
/// <param name="Key">The ground's or place's key: its folder's name.</param>
/// <param name="Profile">The text of <c>&lt;key&gt;.json</c>; null for a quest place (<see cref="AutoPlace"/>), which has no profile.</param>
/// <param name="Proof">The text of <c>&lt;key&gt;.proof.json</c>, or null.</param>
/// <param name="Travel">The text of <c>&lt;key&gt;.travel.json</c>, or null.</param>
public sealed record GeneratedGroundFiles(string Key, string? Profile, string? Proof, string? Travel);

/// <summary>
/// The generated grounds a run may hunt (docs/session.md section 217.6): the profiles <see cref="AutoGround"/> wrote, each with its travel overlay and its proof. A profile is taken only when its proof names no refusal,
/// says its walks arrived, and was made for the profile's exact text. Every other one is refused by name (<see cref="Refused"/>), and so is one whose key an embedded profile holds: the hand file wins.
/// </summary>
/// <remarks>
/// This library reads no file. A host reads the folder of <c>--autopilot-grounds-dir</c> (one folder a ground: <c>&lt;key&gt;/&lt;key&gt;.json</c>, <c>.travel.json</c>, <c>.proof.json</c>) and hands the texts to
/// <see cref="Supply"/> once, before the grounds or the travel routes are first read; with nothing supplied, only the embedded profiles exist.
/// </remarks>
public static partial class GeneratedGrounds
{
    /// <summary>Resolve profiles and their matching proofs and routes before the catalog is opened. Hosts own the file access.</summary>
    public static IReadOnlyList<GeneratedGroundFiles> Discover(string? given, string character, IEnumerable<string> roots,
        Func<string, bool> exists, Func<string, IEnumerable<string>> directories, Func<string, string?> read)
    {
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(exists);
        ArgumentNullException.ThrowIfNull(directories);
        ArgumentNullException.ThrowIfNull(read);
        var automatic = string.IsNullOrWhiteSpace(given);
        if (automatic && (string.IsNullOrWhiteSpace(character) || character is "." or ".." || character.IndexOfAny(['/', '\\', ';', ':']) >= 0))
        {
            return [];
        }

        var folders = automatic ? roots.Select(root => Path.Combine(root, character)) :
            given!.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(Path.GetFullPath);
        var files = new List<GeneratedGroundFiles>();
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var folder in folders)
        {
            if (!exists(folder))
            {
                if (automatic)
                {
                    continue;
                }

                throw new DirectoryNotFoundException($"{Option}: no folder '{folder}'");
            }

            foreach (var dir in directories(folder).Order(StringComparer.Ordinal))
            {
                var key = Path.GetFileName(dir);
                string? Text(string extension) => read(Path.Combine(dir, key + extension));
                var (profile, travel, proof) = (Text(".json"), Text(".travel.json"), Text(".proof.json"));
                if ((profile is not null || travel is not null || proof is not null) && (!automatic || keys.Add(key)))
                {
                    files.Add(new GeneratedGroundFiles(key, profile, proof, travel));
                }
            }
        }

        return files;
    }

    /// <summary>A quest step's <c>ground_from</c> for a ground this folder supplies (<see cref="Quests.QuestStep.GroundFrom"/>).</summary>
    public const string AutoGroundFrom = "auto-ground";

    /// <summary>True when <paramref name="key"/> has the shape of a dungeon map's key, as <c>tools/auto-ground.ps1</c> names the ground it makes: lower-case words joined by hyphens, then the landblock in four hex digits.</summary>
    /// <param name="key">The key.</param>
    public static bool IsDungeonKey(string key) => DungeonKeyShape().IsMatch(key);

    [System.Text.RegularExpressions.GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*-[0-9a-f]{4}$", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex DungeonKeyShape();

    /// <summary>The option that names the folder (<c>--autopilot-grounds-dir</c>).</summary>
    public const string Option = "--autopilot-grounds-dir";

    private static IReadOnlyList<GeneratedGroundFiles>? _supplied;
    private static readonly Lazy<GroundLibrary> Loaded = new(() =>
    {
        // A read before the host's Supply would leave the generated grounds out for the whole run, silently: it fails here instead, and every later read with it.
        if (LateRead(Environment.GetCommandLineArgs(), _supplied is not null) is { } problem)
        {
            throw new InvalidOperationException(problem);
        }

        return new GroundLibrary(_supplied ?? []);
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
    /// <param name="Refused">Each refused ground's or place's key and the named reason.</param>
    /// <param name="Places">The quest places taken, in the order merged: travel only, never a ground.</param>
    internal sealed record Read(IReadOnlyList<HuntingGround> Grounds, string? TravelJson, IReadOnlyDictionary<string, string> Refused, IReadOnlyList<string> Places);

    /// <summary>Seeds the catalog once before its first read. Live changes use the session's validated reload.</summary>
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
    public static IReadOnlyDictionary<string, string> Refused => Current.Refused;

    /// <summary>Whether the host discovered any generated hunting grounds with valid proofs.</summary>
    public static bool Available => Current.Grounds.Count > 0;

    internal static GroundLibrary Library => Loaded.Value;
    internal static Read Current => Library.Active.Generated;

    /// <summary>The quest places taken (docs/session.md section 217.8): their places and edges are in the travel routes, and no ground is made of them.</summary>
    public static IReadOnlyList<string> Places => Current.Places;

    /// <summary>A quest place's proof: the overlay it is for, the refusals standing, and whether every leg of its way arrived.</summary>
    /// <param name="key">The place's key.</param>
    /// <param name="travelJson">The overlay's text.</param>
    /// <param name="refusals">The named TODOs that keep the place from being used.</param>
    /// <param name="wayPassed">Whether the way's walk proof arrived on every leg; null when it has not run.</param>
    /// <param name="cacheKey">What the place was made from, by name.</param>
    /// <param name="lines">The walk's lines, for the reader.</param>
    /// <param name="madeBy">The command that made the place, for a stale proof's refusal (<see cref="WalkCodeRefusal(JsonNode, string, bool)"/>); null: not known.</param>
    public static string PlaceProofJson(string key, string travelJson, IEnumerable<string> refusals, bool? wayPassed, IReadOnlyDictionary<string, string> cacheKey, IEnumerable<string> lines, string? madeBy = null)
    {
        var all = refusals.ToList();
        if (wayPassed != true)
        {
            all.Add(wayPassed is null ? "TODO(auto-ground-way-in-walk): the place's walk proof has not run" : "TODO(auto-ground-way-in-walk): the place's walk proof did not arrive on every leg");
        }

        var proof = new JsonObject
        {
            ["kind"] = AutoPlace.Kind,
            ["key"] = key,
            ["travel_sha256"] = Sha256(travelJson),
            ["refusals"] = new JsonArray([.. all.Select(r => (JsonNode)r)]),
            ["way_in_passed"] = wayPassed,
            [WalkCodeField] = WalkCode,
            [MadeByField] = madeBy,
            ["cache_key"] = new JsonObject(cacheKey.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => KeyValuePair.Create(p.Key, (JsonNode?)p.Value))),
            ["lines"] = new JsonArray([.. lines.Select(l => (JsonNode)l)]),
        };
        return proof.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n";
    }

    /// <summary>The proof's field that names the walk code it was made by (<see cref="WalkCode"/>).</summary>
    public const string WalkCodeField = "walk_code";

    /// <summary>The proof's field that holds the command that made it, when the command gave it (<c>tools\auto-ground.ps1</c>).</summary>
    public const string MadeByField = "made_by";

    private static readonly Lazy<IReadOnlyList<string>> WalkCodeLines = new(() =>
    {
        using var stream = typeof(GeneratedGrounds).Assembly.GetManifestResourceStream("Lifestone.Client.Session.Grounds.walk-proof-code.txt")
            ?? throw new InvalidOperationException("the build embedded no walk-proof-code.txt (Lifestone.Client.csproj, the target LifestoneWalkProofCode)");
        using var reader = new StreamReader(stream);
        string[] lines = [.. reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(l => l.Replace('\\', '/')).Order(StringComparer.Ordinal)];
        return lines.Length == 0 ? throw new InvalidOperationException("the build's walk-proof-code.txt names no file") : lines;
    });

    /// <summary>The sources of <see cref="WalkCode"/>, one <c>path=SHA-256</c> a file, the path from the client project's folder with forward slashes, in ordinal order.</summary>
    internal static IReadOnlyList<string> WalkCodeFiles => WalkCodeLines.Value;

    private static readonly Lazy<string> WalkCodeOfThisBuild = new(() => Sha256(string.Join("\n", WalkCodeFiles)));

    /// <summary>
    /// The walk code of this build (docs/session.md section 217.4, "The walk code"): the SHA-256 over the sources a walk proof runs, each by its path and its own SHA-256 as the build read them
    /// (Lifestone.Client.csproj, <c>LifestoneWalkProofSource</c>). A proof holds the value of the build that walked it, and a build with another refuses the proof (<see cref="WalkCodeRefusal(JsonNode, string, bool)"/>).
    /// </summary>
    public static string WalkCode => WalkCodeOfThisBuild.Value;

    /// <summary>The name a proof made by other walk code is refused by.</summary>
    public const string StaleWalkProof = "stale-walk-proof";

    /// <summary>
    /// Why a proof made by other walk code than this build's may not be used, or null: a walk it passed may fail now, and a walk it failed may pass. The refusal says how to make the ground or place again: the proof's own
    /// command when it holds one, else the command's shape.
    /// </summary>
    /// <param name="proof">The proof.</param>
    /// <param name="key">The ground's or the place's key.</param>
    /// <param name="place">The proof is a quest place's.</param>
    internal static string? WalkCodeRefusal(JsonNode proof, string key, bool place) => WalkCodeRefusal(proof, key, place, WalkCode);

    /// <summary><see cref="WalkCodeRefusal(JsonNode, string, bool)"/> against the walk code <paramref name="current"/>.</summary>
    internal static string? WalkCodeRefusal(JsonNode proof, string key, bool place, string current)
    {
        var proved = proof[WalkCodeField]?.GetValue<string>();
        if (proved == current)
        {
            return null;
        }

        var dungeon = key.Length > 5 && key[^5] == '-' && key[^4..].All(Uri.IsHexDigit) ? key[^4..].ToUpperInvariant() : "<its landblock>";
        var again = proof[MadeByField]?.GetValue<string>()
            ?? (place ? $"pwsh -File tools\\auto-ground.ps1 -Her <character> -Place {key} with the goals it was made with" : $"pwsh -File tools\\auto-ground.ps1 -Her <character> -Dungeon {dungeon} -Kit <the ground whose kit she carries>");
        return proved is null
            ? $"{StaleWalkProof}: the proof names no walk code (it was made before proofs recorded it; this build's is {current[..12]}): a walk it passed may fail now; make it again: {again}"
            : $"{StaleWalkProof}: the proof was made by walk code {(proved.Length > 12 ? proved[..12] : proved)} and this build's is {current[..12]}: a walk it passed may fail now; make it again: {again}";
    }

    /// <summary>The cache key's entry that names the land graph a proof's walks were planned by: its file's <see cref="NavMap.TileVersion"/>. Absent: the attached tiles alone.</summary>
    public const string LandGraphKey = "land_graph";

    /// <summary>Why a proof whose walks went by the land graph may not be used: the run has no land graph, or one of another tile version; null for a proof made without one, or a run with the same.</summary>
    /// <param name="proof">The proof.</param>
    /// <param name="landTileVersion">The tile version of the run's land graph (<see cref="LandGraph.Routes"/>); null: the run has none.</param>
    internal static string? LandGraphRefusal(JsonNode proof, int? landTileVersion)
    {
        if (proof["cache_key"]?[LandGraphKey]?.GetValue<string>() is not { } proved || proved == landTileVersion?.ToString(System.Globalization.CultureInfo.InvariantCulture))
        {
            return null;
        }

        return landTileVersion is null
            ? $"its walks were proved by the land graph of tile version {proved}, and this run has none: pass {LandGraph.Option}"
            : $"its walks were proved by the land graph of tile version {proved}, and this run's is version {landTileVersion}: prove it again";
    }

    /// <summary><see cref="CheckPlace(string?, string?, int?)"/> against the host's land graph.</summary>
    internal static string? CheckPlace(string? travelJson, string? proofJson) => CheckPlace(travelJson, proofJson, LandGraph.Routes?.TileVersion);

    /// <summary>Why a quest place's files may not be used, or null: no overlay, no proof, a proof for another text or of a ground, a refusal standing, a proof made by other walk code, or walks proved by a land graph the run does not have.</summary>
    /// <param name="travelJson">The overlay's text.</param>
    /// <param name="proofJson">The proof's text.</param>
    /// <param name="landTileVersion">The tile version of the run's land graph; null: none.</param>
    internal static string? CheckPlace(string? travelJson, string? proofJson, int? landTileVersion)
    {
        if (travelJson is null)
        {
            return "TODO(auto-ground-way-in): no travel overlay and no profile stand in the folder";
        }

        if (proofJson is null)
        {
            return "TODO(auto-ground-way-in-walk): no proof stands beside the place's overlay";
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

        if (proof?["kind"]?.GetValue<string>() != AutoPlace.Kind)
        {
            return "the proof is not a place's: a folder with no profile is read as a quest place";
        }

        if (proof["travel_sha256"]?.GetValue<string>() != Sha256(travelJson))
        {
            return "TODO(auto-ground-way-in-walk): the overlay's text is not the one its proof was made for";
        }

        var stale = WalkCodeRefusal(proof, proof["key"]?.GetValue<string>() ?? "<key>", place: true);
        return proof["refusals"] is JsonArray { Count: > 0 } refusals
            ? string.Join("; ", refusals.Select(r => r!.GetValue<string>()).Concat(stale is null ? [] : [stale]))
            : stale ?? LandGraphRefusal(proof, landTileVersion);
    }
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
    /// <param name="madeBy">The command that made the ground, for a stale proof's refusal (<see cref="WalkCodeRefusal(JsonNode, string, bool)"/>); null: not known.</param>
    /// <param name="plateCrossings">The priced plates the dungeon's walk crossed (<c>--plate-crossing=priced</c>), or null for none: the proof then names them, and a run without that option refuses the ground.</param>
    /// <param name="recallOnly">The plates whose wall alone stops the walk back from the hold spot to the arrival, or null for none: the proof then names them, and a run without <c>--leave-by-recall=on</c> refuses the ground (<see cref="LeaveByRecall"/>).</param>
    /// <param name="travelJson">The exact overlay used for the way-in walk. Required for live replacement.</param>
    public static string ProofJson(string key, string profileJson, IEnumerable<string> refusals, bool? walkPassed, bool? wayInPassed, IReadOnlyDictionary<string, string> cacheKey, IEnumerable<string> lines, string? madeBy = null, IReadOnlyCollection<string>? plateCrossings = null, IReadOnlyCollection<string>? recallOnly = null, string? travelJson = null)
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
            [WalkCodeField] = WalkCode,
            [MadeByField] = madeBy,
            ["cache_key"] = new JsonObject(cacheKey.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => KeyValuePair.Create(p.Key, (JsonNode?)p.Value))),
            ["lines"] = new JsonArray([.. lines.Select(l => (JsonNode)l)]),
        };
        if (travelJson is not null)
        {
            proof["travel_sha256"] = Sha256(travelJson);
        }

        if (plateCrossings is { Count: > 0 })
        {
            proof[PlateCrossingPrice.ProofField] = new JsonObject { ["option"] = $"{PlateCrossingPrice.Option}={PlateCrossingPrice.Priced}", ["plates"] = new JsonArray([.. plateCrossings.Order(StringComparer.Ordinal).Select(p => (JsonNode)p)]) };
        }

        if (recallOnly is { Count: > 0 })
        {
            proof[LeaveByRecall.ProofField] = new JsonObject { ["option"] = $"{LeaveByRecall.Option}={LeaveByRecall.OnValue}", ["plates"] = new JsonArray([.. recallOnly.Order(StringComparer.Ordinal).Select(p => (JsonNode)p)]) };
        }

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

    /// <summary><see cref="Check(string, string, string?, int?, out HuntingGround?)"/> against the host's land graph.</summary>
    internal static string? Check(string key, string profileJson, string? proofJson, out HuntingGround? ground) => Check(key, profileJson, proofJson, LandGraph.Routes?.TileVersion, out ground);

    /// <summary>
    /// Why a ground's files may not be used, or null: the proof is missing, is for another text, names a refusal, was made by other walk code, its walks went by a land graph the run does not have, or the profile does not load.
    /// A proof that crossed priced plates or that needs a recall to leave does not refuse the ground: the ground carries what the proof names (<see cref="HuntingGround.ProofPlateCrossings"/>,
    /// <see cref="HuntingGround.ProofRecallPlates"/>), and a run without the switch is refused it at use (<see cref="GroundSwitches.Refusal"/>).
    /// </summary>
    /// <param name="key">The ground's key.</param>
    /// <param name="profileJson">The profile's text.</param>
    /// <param name="proofJson">The proof's text.</param>
    /// <param name="landTileVersion">The tile version of the run's land graph; null: none.</param>
    /// <param name="ground">The ground, when it may be used.</param>
    internal static string? Check(string key, string profileJson, string? proofJson, int? landTileVersion, out HuntingGround? ground) => Check(key, profileJson, proofJson, landTileVersion, walked: true, out ground);

    /// <summary>
    /// Why a ground's files may not be used to place a character at its arrival, or null: <see cref="Check(string, string, string?, int?, out HuntingGround?)"/> without the land graph's version, which only
    /// a walk to the ground reads. A host that walks nothing (Dora's build, docs/session.md section 219) reads a ground through this.
    /// </summary>
    /// <param name="key">The ground's key.</param>
    /// <param name="profileJson">The profile's text.</param>
    /// <param name="proofJson">The proof's text.</param>
    /// <param name="ground">The ground, when it may be used.</param>
    public static string? CheckPlaced(string key, string profileJson, string? proofJson, out HuntingGround? ground) => Check(key, profileJson, proofJson, null, walked: false, out ground);

    private static string? Check(string key, string profileJson, string? proofJson, int? landTileVersion, bool walked, out HuntingGround? ground)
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

        var stale = WalkCodeRefusal(proof, key, place: false);
        if (proof["refusals"] is JsonArray { Count: > 0 } refusals)
        {
            return string.Join("; ", refusals.Select(r => r!.GetValue<string>()).Concat(stale is null ? [] : [stale]));
        }

        if (stale is not null)
        {
            return stale;
        }

        if (walked && LandGraphRefusal(proof, landTileVersion) is { } land)
        {
            return land;
        }

        try
        {
            ground = GroundCatalog.Parse(key + ".json", profileJson) with { Generated = true, ProfileVersion = Sha256(profileJson), ProofPlateCrossings = ProofPlates(proof, PlateCrossingPrice.ProofField), ProofRecallPlates = ProofPlates(proof, LeaveByRecall.ProofField) };
            return null;
        }
        catch (GroundProfileException e)
        {
            return $"the catalog refuses the profile: {e.Message}";
        }
    }

    // The plates a proof's field names; a field that names none still counts as one need, so a hand-edited proof asks what it asked.
    private static IReadOnlyList<string> ProofPlates(JsonNode proof, string field) =>
        proof[field] is JsonObject asked ? (asked["plates"] as JsonArray is { Count: > 0 } plates ? [.. plates.Select(p => p!.GetValue<string>())] : ["(no plate named)"]) : [];

    /// <summary>Judges the supplied grounds against the embedded keys and the embedded travel file, in key order.</summary>
    internal static Read ReadFiles(IEnumerable<GeneratedGroundFiles> files, IReadOnlySet<string> embeddedKeys, string? travelJson)
    {
        var grounds = new List<HuntingGround>();
        var refused = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var merged = travelJson;
        var all = files.ToList();
        foreach (var f in all.Where(f => f.Profile is not null).OrderBy(f => f.Key, StringComparer.Ordinal))
        {
            if (embeddedKeys.Contains(f.Key))
            {
                refused[f.Key] = "an embedded profile has this key, and the hand file wins";
                continue;
            }

            var why = Check(f.Key, f.Profile!, f.Proof, out var ground);
            if (why is null && JsonNode.Parse(f.Proof!)?["travel_sha256"] is { } hash &&
                (f.Travel is null || hash is not JsonValue value || !value.TryGetValue<string>(out var digest) || digest != Sha256(f.Travel)))
            {
                why = "the travel overlay differs from the one used for the walk proof";
            }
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

        var places = MergePlaces(all.Where(f => f.Profile is null), travelJson, ref merged, refused);
        return new Read(grounds, ReferenceEquals(merged, travelJson) ? null : merged, refused, places);
    }

    /// <summary>
    /// Merges the quest places' overlays whose proof stands (<see cref="CheckPlace(string?, string?, int?)"/>): in key order, each one after the places its <c>extends</c> names and its edges join are in. A join
    /// that doubles an edge of the hand file (the same from and to) is refused. A place's overlay adds places and edges under keys the file
    /// does not hold yet, and adds landblocks only to a place another generated overlay made: a place of the hand file is never extended, and an overlay that asks it is refused. Returns the places taken.
    /// </summary>
    /// <param name="files">The places' files (no profile).</param>
    /// <param name="travelJson">The hand travel file's text.</param>
    /// <param name="merged">The travel text so far; the places are merged into it.</param>
    /// <param name="refused">Receives each place refused, with the reason.</param>
    internal static IReadOnlyList<string> MergePlaces(IEnumerable<GeneratedGroundFiles> files, string? travelJson, ref string? merged, IDictionary<string, string> refused)
    {
        var taken = new List<string>();
        if (travelJson is null || merged is null)
        {
            return taken;
        }

        static HashSet<string> PlaceKeys(string text) => JsonNode.Parse(text)!["places"]!.AsArray().Select(p => p!["key"]!.GetValue<string>()).ToHashSet(StringComparer.Ordinal);
        static IEnumerable<(string From, string To)> Joins(JsonObject overlay) =>
            (overlay["edges"] as JsonArray ?? []).Where(e => e?["kind"]?.GetValue<string>() == TravelEdge.WalkKind).Select(e => (e!["from"]!.GetValue<string>(), e["to"]!.GetValue<string>()));
        static IEnumerable<string> EdgePlaces(JsonObject overlay)
        {
            var own = (overlay["places"] as JsonArray ?? []).Select(p => p!["key"]!.GetValue<string>()).ToHashSet(StringComparer.Ordinal);
            return (overlay["edges"] as JsonArray ?? []).SelectMany(e => new[] { e!["from"]!.GetValue<string>(), e["to"]!.GetValue<string>() }).Where(p => !own.Contains(p)).Distinct();
        }

        var hand = PlaceKeys(travelJson);
        var handEdges = JsonNode.Parse(travelJson)!["edges"]!.AsArray().Select(e => (e!["from"]!.GetValue<string>(), e["to"]!.GetValue<string>())).ToHashSet();
        var waiting = new List<(string Key, JsonObject Overlay)>();
        foreach (var f in files.OrderBy(f => f.Key, StringComparer.Ordinal))
        {
            if (CheckPlace(f.Travel, f.Proof) is { } why)
            {
                refused[f.Key] = why;
                continue;
            }

            try
            {
                waiting.Add((f.Key, JsonNode.Parse(f.Travel!)!.AsObject()));
            }
            catch (JsonException e)
            {
                refused[f.Key] = $"the place's overlay is not JSON: {e.Message}";
            }
        }

        for (var progress = true; progress && waiting.Count > 0;)
        {
            progress = false;
            foreach (var (key, overlay) in waiting.ToArray())
            {
                var targets = (overlay["extends"] as JsonObject ?? []).Select(e => e.Key).ToArray();
                if (targets.FirstOrDefault(hand.Contains) is { } handPlace)
                {
                    refused[key] = $"the place's overlay adds landblocks to '{handPlace}', a place of the hand file: the hand file wins";
                    waiting.RemoveAll(w => w.Key == key);
                    continue;
                }

                if (Joins(overlay).FirstOrDefault(handEdges.Contains) is { From: not null } handJoin)
                {
                    refused[key] = $"the join's walk from '{handJoin.From}' to '{handJoin.To}' doubles an edge of the hand file: the hand file wins";
                    waiting.RemoveAll(w => w.Key == key);
                    continue;
                }

                // An overlay waits for the places its edges leave from or lead to (a join's two), as for the places it extends, and for every other overlay that extends one of them: an edge's cell is checked
                // against its place's landblocks (the join from the crater ends in 0xB4EE, which tenkarrdun-foundry adds to aerlinthe-landing).
                var edgePlaces = EdgePlaces(overlay).ToArray();
                var extendedLater = waiting.Where(w => w.Key != key).SelectMany(w => (w.Overlay["extends"] as JsonObject ?? []).Select(e => e.Key));
                if (!targets.Concat(edgePlaces).All(PlaceKeys(merged!).Contains) || extendedLater.Any(edgePlaces.Contains))
                {
                    continue;
                }

                waiting.RemoveAll(w => w.Key == key);
                progress = true;
                if (MergePlace(merged!, overlay, out var withPlace) is { } why)
                {
                    refused[key] = why;
                    continue;
                }

                merged = withPlace!;
                taken.Add(key);
            }
        }

        foreach (var (key, overlay) in waiting)
        {
            refused[key] = overlay["extends"] is JsonObject { Count: > 0 } extends
                ? $"the place's overlay adds landblocks to {string.Join(", ", extends.Select(e => $"'{e.Key}'"))}, which no place taken holds"
                : $"the places its edges join, {string.Join(", ", EdgePlaces(overlay).Select(p => $"'{p}'"))}, are not all taken";
        }

        return taken;
    }

    /// <summary>Merges one place's overlay into the travel file's text: its places and edges under new keys, its landblocks added to the places it extends. The merged text must read as a travel file.</summary>
    internal static string? MergePlace(string travelJson, JsonObject overlay, out string? merged)
    {
        merged = null;
        try
        {
            var root = JsonNode.Parse(travelJson)!.AsObject();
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

            foreach (var (place, landblocks) in overlay["extends"] as JsonObject ?? [])
            {
                var target = root["places"]!.AsArray().First(p => p!["key"]!.GetValue<string>() == place)!["landblocks"]!.AsArray();
                foreach (var l in landblocks!.AsArray().Select(l => l!.GetValue<string>()).Where(l => !target.Any(t => t!.GetValue<string>() == l)).ToArray())
                {
                    target.Add(l);
                }
            }

            var text = root.ToJsonString();
            _ = TravelRoutes.Parse(TravelRoutes.FileName, text);
            merged = text;
            return null;
        }
        catch (Exception e) when (e is JsonException or TravelRoutesException or InvalidOperationException or NullReferenceException or KeyNotFoundException)
        {
            return $"the place's overlay does not merge: {e.Message}";
        }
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
