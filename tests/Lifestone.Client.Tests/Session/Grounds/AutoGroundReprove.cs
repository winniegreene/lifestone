using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;
using Lifestone.Client.Session.Grounds;

namespace Lifestone.Client.Tests.Session.Grounds;

/// <summary>
/// Re-proves generated grounds already made (docs/session.md section 217.4, "Re-proving"): the walk proofs alone are run again on this build's walk code, and each ground's proof is written again. The profile, the ranking
/// and the overlay are not made again, and nothing but the proof is written.
/// </summary>
internal static class AutoGroundReprove
{
    /// <summary>The variable naming the folder to re-prove (<c>tools\auto-ground.ps1 -Reprove</c>).</summary>
    public const string Variable = "LIFESTONE_AUTO_GROUND_REPROVE";

    /// <summary>
    /// The walk proofs of one ground: whether the dungeon's walk and the way in's arrived on every leg (null: not walked), their lines added to <paramref name="lines"/>, and the land graph they plan by recorded in
    /// <paramref name="parts"/> (<see cref="AutoGroundHost.MarkLand"/>), the priced plates the dungeon's walk crossed added to <paramref name="crossed"/>, and the plates that alone stop its walk back to the arrival added to <paramref name="recallOnly"/>.
    /// </summary>
    public delegate (bool? WalkPassed, bool? WayInPassed) Walks(string key, string profileJson, string overlayJson, int level, Dictionary<string, string> parts, List<string> lines, ISet<string> crossed, ISet<string> recallOnly);

    /// <summary>One ground's outcome: whether its proof was stale, whether it was walked again, why it is refused now (null: it stands) and what the report says.</summary>
    public sealed record Outcome(string Key, bool Stale, bool Reproved, string? Refusal, string Says, double Seconds);

    /// <summary>The ground folders at or below <paramref name="root"/>: each one that holds <c>&lt;its name&gt;.json</c> and <c>&lt;its name&gt;.proof.json</c>, in ordinal order.</summary>
    public static IReadOnlyList<string> GroundFolders(string root)
    {
        static bool IsGround(string dir) => File.Exists(Path.Combine(dir, Path.GetFileName(dir) + ".json")) && File.Exists(Path.Combine(dir, Path.GetFileName(dir) + ".proof.json"));
        var trimmed = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        return IsGround(trimmed)
            ? [trimmed]
            : [.. Directory.EnumerateDirectories(trimmed, "*", SearchOption.AllDirectories).Where(IsGround).Order(StringComparer.Ordinal)];
    }

    /// <summary>
    /// Re-proves one ground's folder. A stale walk code or unmatched travel hash requires a walk. The profile must match its proof and load on this build, with its overlay present. The run needs a land
    /// graph exactly when the proof's walks went by one. Then the proof is written again with this build's walk code, the generation's refusals, what the walks did now and the command that made the ground.
    /// </summary>
    /// <param name="folder">The ground's folder.</param>
    /// <param name="walks">The walk proofs.</param>
    /// <param name="landTileVersion">The tile version of the land graph the walks plan by; null: none.</param>
    public static Outcome One(string folder, Walks walks, int? landTileVersion)
    {
        var clock = Stopwatch.StartNew();
        var key = Path.GetFileName(Path.TrimEndingDirectorySeparator(folder));
        var profile = File.ReadAllText(Path.Combine(folder, key + ".json"));
        var proofPath = Path.Combine(folder, key + ".proof.json");
        var proof = JsonNode.Parse(File.ReadAllText(proofPath))!;
        var again = proof[GeneratedGrounds.MadeByField]?.GetValue<string>() ?? "pwsh -File tools\\auto-ground.ps1 -Her <character> -Dungeon <its landblock> -Kit <the ground whose kit she carries>";
        var overlayPath = Path.Combine(folder, key + ".travel.json");
        var travel = File.Exists(overlayPath) ? File.ReadAllText(overlayPath) : null;
        var stale = GeneratedGrounds.WalkCodeRefusal(proof, key, place: false) is not null ||
            travel is null || proof["travel_sha256"]?.GetValue<string>() != GeneratedGrounds.Sha256(travel);
        Outcome Left(string says)
        {
            var (refusal, needs) = Judge(key, profile, File.ReadAllText(proofPath), landTileVersion);
            return new(key, stale, false, refusal, says + needs, clock.Elapsed.TotalSeconds);
        }

        if (proof["profile_sha256"]?.GetValue<string>() != GeneratedGrounds.Sha256(profile))
        {
            return Left($"not re-proved: the profile's text is not the one its proof was made for; make it again: {again}");
        }

        if (!stale)
        {
            return Left("not stale: its proof was made by this build's walk code, and it is left as it is");
        }

        // A walk proof cannot mend a profile this build does not load: it is made again, and its proof is left as it is.
        try
        {
            GroundCatalog.Parse(key + ".json", profile);
        }
        catch (GroundProfileException e)
        {
            return Left($"not re-proved: this build does not load the profile ({e.Message}); make it again: {again}");
        }

        if (travel is null)
        {
            return Left($"not re-proved: no travel overlay stands beside the profile; make it again: {again}");
        }

        var parts = proof["cache_key"]?.AsObject().ToDictionary(p => p.Key, p => p.Value!.GetValue<string>()) ?? [];
        if (parts.TryGetValue(GeneratedGrounds.LandGraphKey, out var land) != landTileVersion is not null)
        {
            return Left(landTileVersion is null
                ? $"not re-proved: its walks went by the land graph of tile version {land}, and this re-prove has none: pass -LandGraph (its command: {again})"
                : "not re-proved: its walks went without a land graph: re-prove it without -LandGraph");
        }

        var standing = proof["refusals"]?.AsArray().Select(r => r!.GetValue<string>())
            .Where(r => !r.StartsWith("TODO(auto-ground-body-run)", StringComparison.Ordinal) && !r.StartsWith("TODO(auto-ground-way-in-walk)", StringComparison.Ordinal)).ToList() ?? [];
        var level = parts.TryGetValue("level", out var keyed) ? int.Parse(keyed, CultureInfo.InvariantCulture) : 0;
        var lines = new List<string>();
        var crossed = new HashSet<string>(StringComparer.Ordinal);
        var recallOnly = new HashSet<string>(StringComparer.Ordinal);
        var (walk, wayIn) = walks(key, profile, travel, level, parts, lines, crossed, recallOnly);
        var written = GeneratedGrounds.ProofJson(key, profile, standing, walk, wayIn, parts, lines.Where(l => !l.StartsWith("tour leg", StringComparison.Ordinal) || !l.Contains(" Arrived ", StringComparison.Ordinal)),
            proof[GeneratedGrounds.MadeByField]?.GetValue<string>(), crossed, recallOnly, travelJson: travel);
        File.WriteAllText(proofPath, written);
        var (refusal, needs) = Judge(key, profile, written, landTileVersion);
        return new(key, stale, true, refusal, refusal is null ? "re-proved: it stands" + needs : $"re-proved: refused: {refusal}", clock.Elapsed.TotalSeconds);
    }

    /// <summary>
    /// Whether a proof stands for a run that has every option a proof may ask for (<c>--plate-crossing=priced</c>, <c>--leave-by-recall=on</c>), and, when it stands, the words naming the options it asks for: a ground
    /// that needs one is sound, not refused, and the report says what a run must pass.
    /// </summary>
    private static (string? Refusal, string Needs) Judge(string key, string profile, string proofText, int? landTileVersion)
    {
        var refusal = GeneratedGrounds.Check(key, profile, proofText, landTileVersion, out _);
        var proof = JsonNode.Parse(proofText)!;
        string[] options = [.. new[] { (PlateCrossingPrice.ProofField, PlateCrossingPrice.Option + "=" + PlateCrossingPrice.Priced), (LeaveByRecall.ProofField, LeaveByRecall.Option + "=" + LeaveByRecall.OnValue) }
            .Where(o => proof[o.Item1] is not null).Select(o => o.Item2)];
        return (refusal, refusal is null && options.Length > 0 ? $" (a run needs {string.Join(" and ", options)})" : string.Empty);
    }

    /// <summary>The report's line for one ground.</summary>
    public static string Line(Outcome o) => string.Create(CultureInfo.InvariantCulture, $"{o.Key}: {(o.Stale ? "stale" : "current")}; {o.Says} ({o.Seconds:0.0} s)");

    /// <summary>The report's last line: how many grounds, how many were stale, re-proved, standing and refused, and the seconds in all.</summary>
    public static string Summary(IReadOnlyList<Outcome> all) => string.Create(CultureInfo.InvariantCulture,
        $"{all.Count} ground(s): {all.Count(o => o.Stale)} stale, {all.Count(o => o.Reproved)} re-proved, {all.Count(o => o.Refusal is null)} stand, {all.Count(o => o.Refusal is not null)} refused, {all.Count(o => o.Stale && !o.Reproved)} stale and not re-proved; {all.Sum(o => o.Seconds):0.0} s");
}
