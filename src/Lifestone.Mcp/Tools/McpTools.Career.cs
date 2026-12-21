using System.Globalization;
using System.Text.Json.Nodes;
using Lifestone.Mcp.Run;
using Lifestone.Mcp.Stats;

namespace Lifestone.Mcp.Tools;

/// <summary>
/// The <c>career</c> tool (docs/instructions.md section 7): the character's whole-life record, which the game keeps in the stats folder
/// beside the run folders (<c>&lt;run folder's parent&gt;/stats/&lt;guid&gt;/</c>), worked out by <see cref="Career"/>. Read only.
/// </summary>
public sealed partial class McpTools
{
    /// <summary>The stats root's folder name beside the run folders: the game's default for <c>--autopilot-stats-dir</c>.</summary>
    public const string StatsFolder = "stats";

    private ToolSpec CareerTool() => new(
        "career",
        string.Create(CultureInfo.InvariantCulture, $"Her whole life as this character, across every game run since this build first saw her (a new character starts again): kills in all and by creature; deaths and by whom; her biggest hit with its spell, target and whether critical, and her 10 biggest; her hits, crits and damage; each spell's casts sent, fizzles and fizzle percentage; XP gained, XP per hour in the world and her best hour with its times; and two series, XP per clock hour and her level over time (at most points points, default {Career.DefaultPoints}). Lists are biggest first. A field the game did not record is null, and sources names where every number comes from. Refused no-stats when the game has kept no record for her yet."),
        Schema(("points", Integer(string.Create(CultureInfo.InvariantCulture, $"At most this many points of the level series, {Career.MinPoints} to {Career.MaxPoints}.")), false)),
        true,
        (args, _) => Task.FromResult(CareerAnswer(args)));

    /// <summary>The stats root by default: the <see cref="StatsFolder"/> folder beside the run folder (a trailing separator on the run folder is no level).</summary>
    public string StatsRoot
    {
        get
        {
            var run = Path.TrimEndingDirectorySeparator(_run.Directory);
            return Path.Combine(Path.GetDirectoryName(run) ?? run, StatsFolder);
        }
    }

    // Her record's folder: status.json's stats_record (the game's own root and folder) while it names an absolute root and an 8-hex folder;
    // else the default root and her guid. Null when neither names one; the second value says which was used, for sources.
    private (string? Folder, string? Name, string Source) RecordFolder(JsonObject? status)
    {
        var record = F(status, "stats_record");
        if (Str(F(record, "root")) is { } root && Path.IsPathFullyQualified(root) && Str(F(record, "folder")) is { } named && Career.FolderName(named) == named)
        {
            return (Path.Combine(root, named), named, "status.json stats_record: the game's own stats root and her folder in it");
        }

        var why = record is null ? "status.json has no stats_record" : "status.json stats_record names no absolute root and 8-hex folder";
        var name = Career.FolderName(Str(F(status, "character", "guid")));
        return (name is null ? null : Path.Combine(StatsRoot, name), name, "the run folder's parent + " + StatsFolder + " and her guid (" + why + ")");
    }

    private ToolAnswer CareerAnswer(JsonObject args)
    {
        var points = Career.DefaultPoints;
        if (args["points"] is not null)
        {
            if (IntArg(args, "points") is not { } asked || asked < Career.MinPoints || asked > Career.MaxPoints)
            {
                return ToolAnswer.Refused(string.Create(CultureInfo.InvariantCulture, $"bad-args: points is a whole number from {Career.MinPoints} to {Career.MaxPoints}"));
            }

            points = asked;
        }

        var (status, _) = Picture();
        var (folder, folderName, from) = RecordFolder(status);
        if (folder is null)
        {
            return ToolAnswer.Refused("no-stats: no status.json names her guid or her record yet, so whose record to read is not known");
        }

        if (!Directory.Exists(folder))
        {
            return ToolAnswer.Refused("no-stats: the game has kept no record for her yet (no folder " + folderName + ", read from " + from + "); it starts when she next plays on a build that keeps one");
        }

        if (RunFolder.ReadJson(Path.Combine(folder, Career.SummaryFile)) is not JsonObject summary)
        {
            return ToolAnswer.Refused("no-stats: her folder " + folderName + " holds no whole " + Career.SummaryFile + " yet (the game writes it every 60 s while she is in the world)");
        }

        if (summary["version"] is not JsonValue v || !v.TryGetValue<int>(out var version) || version != Career.Version)
        {
            return ToolAnswer.Refused(string.Create(CultureInfo.InvariantCulture, $"stats-version: {Career.SummaryFile} is version {S(summary["version"])}; this server reads version {Career.Version}"));
        }

        if (Str(summary["guid"]) is { } written && Career.FolderName(written) != folderName)
        {
            return ToolAnswer.Refused("no-stats: the " + Career.SummaryFile + " in " + folderName + " names another character (" + written + ")");
        }

        var samples = Career.ReadSamples(Path.Combine(folder, Career.SamplesFile));
        var previous = Path.Combine(folder, "previous");
        if (RunFolder.ReadJson(Path.Combine(previous, Career.SummaryFile)) is JsonObject prior)
        {
            var earlier = Career.ReadSamples(Path.Combine(previous, Career.SamplesFile));
            if (Career.JoinPrevious(prior, earlier, summary, samples) is { } combined)
            {
                summary = combined;
                samples = [.. earlier.Concat(samples).TakeLast(Career.MaxSamples)];
                from += " and its previous folder (same character, consecutive XP records)";
            }
        }

        var answer = Career.Compute(summary, samples, points, Str(F(status, "character", "name")));
        answer["sources"]!["record"] = from;
        return new ToolAnswer(CleanTree(answer));
    }
}
