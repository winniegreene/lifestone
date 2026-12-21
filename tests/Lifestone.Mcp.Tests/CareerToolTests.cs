using System.Globalization;
using System.Text.Json.Nodes;
using Lifestone.Mcp.Run;
using Lifestone.Mcp.Stats;
using Lifestone.Mcp.Tools;

namespace Lifestone.Mcp.Tests;

/// <summary>
/// The <c>career</c> tool: the game's whole-life record (summary.json and samples.ndjson in the stats folder beside the run folders) worked
/// out into the reader's answer. The record files are hand-written in the shared format.
/// </summary>
public sealed class CareerToolTests : IDisposable
{
    private const string Guid8 = "50000A12";
    private static readonly DateTimeOffset Two = new(2026, 11, 27, 2, 0, 0, TimeSpan.Zero);

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "lifestone-mcp-career-" + Guid.NewGuid().ToString("N"));

    public CareerToolTests()
    {
        Directory.CreateDirectory(RunDir);
        File.WriteAllText(Path.Combine(RunDir, "status.json"), """{"v":1,"at_utc":"2020-01-01T00:00:00Z","character":{"name":"Test Mage","guid":"0x50000A12"}}""");
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string RunDir => Path.Combine(_dir, "run");

    private string HerStats => Path.Combine(_dir, McpTools.StatsFolder, Guid8);

    private const string FullSummary = """
        {"version":1,"guid":"0x50000A12","name":"Qwinnie","since_utc":"2026-11-27T02:00:00Z","updated_utc":"2026-11-27T05:00:00Z",
         "seconds_in_world":10800,"xp_first":1000,"level_first":41,
         "kills":{"total":812,"by_creature":{"Mosswart":{"n":12},"Armored Tusker":{"n":400},"Tusker Guard":{"n":400},"Drudge":{"n":0}}},
         "deaths":{"n":3,"by":{"unknown":1,"Tusker Guard":2}},
         "hits":{"n":2400,"crits":130,"damage":512000,"top":[
           {"amount":300,"spell":"Flame Bolt VI","target":"Drudge","crit":false,"utc":"2026-11-27T02:10:00Z"},
           {"amount":412,"spell":"Ilservian's Flame","target":"Tusker Guard","crit":true,"utc":"2026-11-27T02:20:00Z"},
           {"amount":412,"spell":"Ilservian's Flame","target":"Armored Tusker","crit":true,"utc":"2026-11-27T02:30:00Z"}],
           "one_hit_kills":[
           {"creature":"Mosswart","health":350,"health_source":"appraisal","n":12,"spell":"Flame Bolt VI","last_utc":"2026-11-27T02:40:00Z"},
           {"creature":"Drudge","health":null,"health_source":"unknown","n":3,"spell":"Flame Bolt VI","last_utc":"2026-11-27T02:41:00Z"},
           {"creature":"Armored Tusker","health":null,"health_source":"unknown","n":5,"spell":"Flame Bolt VI","last_utc":"2026-11-27T02:42:00Z"}]},
         "casts":{"Flame Bolt VI":{"id":2128,"sent":100,"fizzled":0},"Ilservian's Flame":{"id":2170,"sent":2600,"fizzled":40},"Never Sent":{"id":1,"sent":0,"fizzled":0}},
         "levels":[{"level":42,"utc":"2026-11-27T03:00:00Z"}]}
        """;

    [Fact]
    public void A_previous_record_joins_at_the_restart_once_without_changing_the_game_files()
    {
        var previous = Directory.CreateDirectory(Path.Combine(HerStats, "previous")).FullName;
        var current = FullSummary.Replace("2026-11-27", "2026-11-28", StringComparison.Ordinal);
        WriteRecord(current, ["""{"utc":"2026-11-28T02:00:00Z","level":41,"xp":1000}"""]);
        var file = Path.Combine(previous, "summary.json");
        var samples = Path.Combine(previous, "samples.ndjson");
        File.WriteAllText(file, FullSummary);
        File.WriteAllText(samples, """{"utc":"2026-11-27T05:00:00Z","level":41,"xp":1000}""");
        var answer = Career(null);
        Assert.Equal(6.0, answer["hours_in_world"]!.GetValue<double>());
        Assert.Equal(1624, answer["kills"]!["total"]!.GetValue<long>());
        Assert.Equal(1624, Career(null)["kills"]!["total"]!.GetValue<long>());
        Assert.Equal(FullSummary, File.ReadAllText(file));
        Assert.Equal(current, File.ReadAllText(Path.Combine(HerStats, "summary.json")));

        // A reset can keep the name. Overlapping records or a different XP handoff are not continuations either.
        File.WriteAllText(file, FullSummary.Replace("50000A12", "50000A13", StringComparison.Ordinal));
        Assert.Equal(812, Career(null)["kills"]!["total"]!.GetValue<long>());
        File.WriteAllText(file, current);
        Assert.Equal(812, Career(null)["kills"]!["total"]!.GetValue<long>());
        File.WriteAllText(file, FullSummary);
        File.WriteAllText(samples, """{"utc":"2026-11-27T05:00:00Z","level":41,"xp":999}""");
        Assert.Equal(812, Career(null)["kills"]!["total"]!.GetValue<long>());
    }

    [Fact]
    public void A_whole_summary_is_answered_sorted_biggest_first_with_every_number_sourced()
    {
        WriteRecord(FullSummary, Steady(0, 120, 1, 1000, 100));
        var answer = Career(null);

        Assert.Equal("Qwinnie", answer["character"]!["name"]!.GetValue<string>());
        Assert.Equal("0x50000A12", answer["character"]!["guid"]!.GetValue<string>());
        Assert.Equal(3.0, answer["hours_in_world"]!.GetValue<double>());
        Assert.Equal(812, answer["kills"]!["total"]!.GetValue<long>());
        Assert.Equal(["Armored Tusker 400", "Tusker Guard 400", "Mosswart 12", "Drudge 0"], Rows(answer["kills"]!["by_creature"]));
        Assert.Equal(["Tusker Guard 2", "unknown 1"], Rows(answer["deaths"]!["by"]));
        Assert.Equal(3, answer["deaths"]!["n"]!.GetValue<long>());

        // The two 412s tie: the earlier stays first. The Mosswart group's known health ranks it; the two of unknown health are only listed.
        var top = answer["top_hits"]!.AsArray();
        Assert.Equal(["hit 412 Tusker Guard", "hit 412 Armored Tusker", "one_hit_kill 350 Mosswart", "hit 300 Drudge"], top.Select(h => $"{h!["kind"]} {h["amount"]} {h["target"]}"));
        Assert.Equal(12, top[2]!["n"]!.GetValue<long>());
        Assert.Equal(["Armored Tusker 5", "Drudge 3"], answer["one_hit_kills_unknown"]!.AsArray().Select(k => $"{k!["creature"]} {k["n"]}"));
        Assert.True(JsonNode.DeepEquals(top[0], answer["biggest_hit"]));
        Assert.True(answer["biggest_hit"]!["crit"]!.GetValue<bool>());
        Assert.Equal(130, answer["hits"]!["crits"]!.GetValue<long>());

        var spells = answer["spells"]!.AsArray();
        Assert.Equal(["Ilservian's Flame", "Flame Bolt VI", "Never Sent"], spells.Select(s => s!["name"]!.GetValue<string>()));
        Assert.Equal(1.5, spells[0]!["fizzle_pct"]!.GetValue<double>()); // 40 / 2600 * 100 = 1.538...
        Assert.Equal(0, spells[1]!["fizzle_pct"]!.GetValue<double>());
        Assert.Null(spells[2]!["fizzle_pct"]); // nothing sent: no rate

        // 120 minutes at 100 a minute from xp_first: 12000 gained over 3 hours in the world.
        Assert.Equal(12_000, answer["xp"]!["gained"]!.GetValue<long>());
        Assert.Equal(4000, answer["xp"]!["per_hour_in_world"]!.GetValue<double>());
        Assert.Equal(6000, answer["xp"]!["best_hour"]!["xp"]!.GetValue<long>());

        var sources = answer["sources"]!.AsObject();
        foreach (var key in new[] { "hours_in_world", "since_utc", "updated_utc", "kills", "deaths", "hits", "spells", "xp.gained", "xp.per_hour_in_world", "xp.best_hour", "series.xp_per_hour", "series.level" })
        {
            Assert.False(string.IsNullOrWhiteSpace(sources[key]?.GetValue<string>()), key);
            Assert.DoesNotContain("not recorded", sources[key]!.GetValue<string>(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_field_the_summary_lacks_is_null_and_its_source_says_not_recorded()
    {
        WriteRecord("""{"version":1,"guid":"0x50000A12","kills":{"by_creature":{"Drudge":{"n":2}}}}""", []);
        var answer = Career(null);

        Assert.Equal("Test Mage", answer["character"]!["name"]!.GetValue<string>()); // the status's name, the summary naming none
        Assert.Null(answer["kills"]!["total"]);
        Assert.Equal(["Drudge 2"], Rows(answer["kills"]!["by_creature"]));
        foreach (var field in new[] { "hours_in_world", "since_utc", "updated_utc", "deaths", "biggest_hit", "top_hits", "one_hit_kills_unknown", "hits", "spells" })
        {
            Assert.Null(answer[field]);
        }

        Assert.Null(answer["xp"]!["gained"]);
        Assert.Null(answer["xp"]!["per_hour_in_world"]);
        Assert.Null(answer["xp"]!["best_hour"]);
        Assert.Empty(answer["series"]!["level"]!.AsArray());
        var sources = answer["sources"]!;
        foreach (var key in new[] { "hours_in_world", "deaths", "hits", "spells", "top_hits", "one_hit_kills_unknown", "xp.gained", "xp.per_hour_in_world" })
        {
            Assert.StartsWith("not recorded", sources[key]!.GetValue<string>(), StringComparison.Ordinal);
        }
    }

    // Damage lines are "amount@minute" and one-hit-kill groups "health@minute" (minutes after 02:00; health "?" is unknown), joined by ;.
    // The answer is each ranked row as "kind amount".
    [Theory]
    [InlineData("500@0", "312@5", "hit 500;one_hit_kill 312")] // a real hit outranks a one-hit kill
    [InlineData("200@0", "312@5", "one_hit_kill 312;hit 200")] // and the reverse
    [InlineData("312@30", "312@10", "one_hit_kill 312;hit 312")] // a tie: the earlier first
    [InlineData("312@10", "312@10", "hit 312;one_hit_kill 312")] // a tie at the same time: the damage line first
    [InlineData("100@0", "?@0;90@1", "hit 100;one_hit_kill 90")] // an unknown health is never ranked
    [InlineData("1@0;2@0;3@0;4@0;5@0;6@0", "7@0;8@0;9@0;10@0;11@0", "one_hit_kill 11;one_hit_kill 10;one_hit_kill 9;one_hit_kill 8;one_hit_kill 7;hit 6;hit 5;hit 4;hit 3;hit 2")] // 10 rows
    [InlineData("", "", "")]
    public void The_biggest_hits_mix_damage_lines_and_one_hit_kills_biggest_first(string lines, string kills, string expected)
    {
        static IEnumerable<(string Amount, DateTimeOffset At)> Each(string list) => list.Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(x => x.Split('@')).Select(p => (p[0], Two.AddMinutes(int.Parse(p[1], CultureInfo.InvariantCulture))));
        var top = new JsonArray([.. Each(lines).Select(h => (JsonNode)new JsonObject { ["amount"] = long.Parse(h.Amount, CultureInfo.InvariantCulture), ["spell"] = "S", ["target"] = "T", ["crit"] = false, ["utc"] = h.At.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture) })]);
        var groups = new JsonArray([.. Each(kills).Select(k => (JsonNode)new JsonObject { ["creature"] = "C", ["health"] = k.Amount == "?" ? null : long.Parse(k.Amount, CultureInfo.InvariantCulture), ["n"] = 2, ["spell"] = "S", ["last_utc"] = k.At.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture) })]);
        var ranked = Stats.Career.TopHits(top, groups);
        Assert.Equal(expected, string.Join(';', ranked.Select(r => $"{r["kind"]} {r["amount"]}")));
    }

    // Each run is "from,to,step,xp0,perMinute" in minutes after 02:00; runs are joined by |. The best hour is "xp from-to" in minutes, or none.
    [Theory]
    [InlineData("0,30,1,0,100", "none")] // under an hour in the world
    [InlineData("0,90,1,0,100", "6000 0-60")]
    [InlineData("0,60,5,0,100", "6000 0-60")] // 5 minutes between samples is no gap
    [InlineData("0,50,5,0,1000|60,130,5,50000,100", "6000 60-120")] // the rise across the 10-minute gap is never a rate, nor the 50-minute stretch
    [InlineData("0,60,1,0,100|61,180,1,6100,200", "12000 61-121")] // the faster stretch; of equal hours the first stays
    [InlineData("0,59,1,0,100|65,124,1,10000,100", "none")] // two stretches of 59 minutes each
    public void The_best_hour_is_the_largest_rise_in_an_hour_she_was_in_the_world(string runs, string best)
    {
        var found = Stats.Career.BestHour(Parse(runs));
        Assert.Equal(best, found is { } b ? $"{b.Xp} {(b.From - Two).TotalMinutes}-{(b.To - Two).TotalMinutes}" : "none");
    }

    // The series: "hour:v" for each clock hour (UTC), joined by ;.
    [Theory]
    [InlineData("0,120,1,0,100", "02:6000;03:6000")]
    [InlineData("30,90,1,0,100", "02:6000;03:6000")] // half of each hour sampled: the rate of the half
    [InlineData("0,30,1,0,100|60,90,1,10000,200", "02:6000;03:12000")] // the 30-minute gap's rise is in neither
    [InlineData("58,64,3,0,100", "02:6000;03:6000")] // a pair across the hour is split by its time
    [InlineData("0,0,1,0,100", "")] // one sample: no rise
    public void The_xp_series_has_one_point_per_clock_hour_sampled(string runs, string series)
    {
        var points = Stats.Career.HourSeries(Parse(runs));
        Assert.Equal(series, string.Join(';', points.Select(p => $"{DateTimeOffset.Parse(p!["utc"]!.GetValue<string>(), CultureInfo.InvariantCulture).UtcDateTime:HH}:{p["v"]}")));
    }

    // count samples, a level-up every `every` samples, a cap of `points`: the series' length, and whether every change of level is in it.
    [Theory]
    [InlineData(10, 3, 300, 10, true)] // under the cap: every sample
    [InlineData(1000, 100, 300, 11, true)] // the first, the 9 changes and the last
    [InlineData(1000, 1, 50, 50, false)] // more changes than the cap: an even spread of them
    [InlineData(1000, 1000, 2, 2, true)] // no change: the first and the last
    public void The_level_series_keeps_the_first_the_last_and_the_changes_within_the_cap(int count, int every, int points, int length, bool allChanges)
    {
        var samples = Enumerable.Range(0, count).Select(i => new CareerSample(Two.AddMinutes(i), 1 + (i / every), i)).ToList();
        var series = Stats.Career.LevelSeries(samples, points);
        Assert.Equal(length, series.Count);
        Assert.Equal(samples[0].At, DateTimeOffset.Parse(series[0]!["utc"]!.GetValue<string>(), CultureInfo.InvariantCulture));
        Assert.Equal(samples[^1].Level, series[^1]!["v"]!.GetValue<long>());
        Assert.Equal(samples[^1].At, DateTimeOffset.Parse(series[^1]!["utc"]!.GetValue<string>(), CultureInfo.InvariantCulture));
        var levels = series.Select(p => p!["v"]!.GetValue<long>()).ToList();
        Assert.Equal(levels.Order(), levels);
        Assert.Equal(allChanges, samples.Select(s => s.Level).Distinct().All(levels.Contains));
    }

    [Theory]
    [InlineData("no-status", null, "no-stats:")]
    [InlineData("no-folder", null, "no-stats:")]
    [InlineData("no-summary", null, "no-stats:")]
    [InlineData("torn", null, "no-stats:")]
    [InlineData("another-character", null, "no-stats:")]
    [InlineData("version-2", null, "stats-version: summary.json is version 2")]
    [InlineData("no-version", null, "stats-version:")]
    [InlineData("whole", 1, "bad-args:")]
    [InlineData("whole", 2001, "bad-args:")]
    public void A_record_that_cannot_be_read_is_refused_by_name(string record, int? points, string refusal)
    {
        switch (record)
        {
            case "no-status":
                File.Delete(Path.Combine(RunDir, "status.json"));
                break;
            case "no-summary":
                Directory.CreateDirectory(HerStats);
                break;
            case "torn":
                WriteRecord("""{"version":1,"gu""", []);
                break;
            case "another-character":
                WriteRecord("""{"version":1,"guid":"0x50000B00"}""", []);
                break;
            case "version-2":
                WriteRecord("""{"version":2,"guid":"0x50000A12"}""", []);
                break;
            case "no-version":
                WriteRecord("""{"guid":"0x50000A12"}""", []);
                break;
            case "whole":
                WriteRecord(FullSummary, []);
                break;
        }

        var answer = Call(points is { } p ? new JsonObject { ["points"] = p } : []);
        Assert.Null(answer.Body);
        Assert.StartsWith(refusal, answer.Refusal, StringComparison.Ordinal);
    }

    [Fact]
    public void A_torn_last_sample_line_is_skipped_and_points_caps_the_level_series()
    {
        var lines = Enumerable.Range(0, 400).Select(i => $$"""{"utc":"{{Two.AddMinutes(i):yyyy-MM-dd'T'HH:mm:ss'Z'}}","level":{{41 + (i / 10)}},"xp":{{i * 100}}}""").ToList();
        lines.Add("""{"utc":"2026-11-28T00:00:00Z","lev""");
        WriteRecord(FullSummary, lines);
        var answer = Career(30);
        Assert.Equal(30, answer["series"]!["level"]!.AsArray().Count);
        Assert.Equal(39_900 - 1000, answer["xp"]!["gained"]!.GetValue<long>()); // the last whole sample's xp less xp_first
    }

    [Theory]
    [InlineData(McpRole.Observer)]
    [InlineData(McpRole.Director)]
    [InlineData(McpRole.Owner)]
    public void Every_role_lists_career_as_a_read(McpRole role)
    {
        using var run = new RunFolder(RunDir);
        var tool = new McpTools(run, null, new Redactor(), role).All.Single(t => t.Name == "career");
        Assert.True(tool.ReadOnly);
    }

    [Fact]
    public async Task Under_a_runs_root_the_stats_folder_is_the_roots_own()
    {
        WriteRecord(FullSummary, []);
        using var runs = new RunSwitch(new RunPicker(_dir), folder => new McpTools(folder, null, new Redactor(), McpRole.Observer));
        var answer = await runs.All.Single(t => t.Name == "career").Run([], CancellationToken.None);
        Assert.Null(answer.Refusal);
        Assert.Equal(812, answer.Body!["kills"]!["total"]!.GetValue<long>());
    }

    private JsonObject Career(int? points)
    {
        var answer = Call(points is { } p ? new JsonObject { ["points"] = p } : []);
        Assert.Null(answer.Refusal);
        return answer.Body!.AsObject();
    }

    // The record's folder: status.json's stats_record when it names an absolute root and an 8-hex folder, else the run folder's parent + stats
    // and her guid; a run folder given with a trailing separator is the same folder. sources.record names which was read.
    [Theory]
    [InlineData(null, false, "default", "the run folder's parent")]
    [InlineData(null, true, "default", "the run folder's parent")]
    [InlineData("""{"root":"<elsewhere>","folder":"50000A12"}""", false, "elsewhere", "status.json stats_record")]
    [InlineData("""{"root":"<elsewhere>","folder":"50000a12"}""", false, "default", "stats_record names no absolute root")]
    [InlineData("""{"root":"relative","folder":"50000A12"}""", false, "default", "stats_record names no absolute root")]
    public async Task The_record_is_read_where_status_says_or_beside_the_run_folder(string? record, bool trailingSeparator, string read, string source)
    {
        var elsewhere = Path.Combine(_dir, "elsewhere");
        WriteRecord("""{"version":1,"guid":"0x50000A12","kills":{"total":1}}""", []);
        Directory.CreateDirectory(Path.Combine(elsewhere, Guid8));
        File.WriteAllText(Path.Combine(elsewhere, Guid8, Stats.Career.SummaryFile), """{"version":1,"guid":"0x50000A12","kills":{"total":2}}""");
        var status = JsonNode.Parse(File.ReadAllText(Path.Combine(RunDir, "status.json")))!.AsObject();
        if (record is not null)
        {
            status["stats_record"] = JsonNode.Parse(record.Replace("<elsewhere>", elsewhere.Replace("\\", "\\\\", StringComparison.Ordinal), StringComparison.Ordinal));
        }

        File.WriteAllText(Path.Combine(RunDir, "status.json"), status.ToJsonString());
        using var run = new RunFolder(trailingSeparator ? RunDir + Path.DirectorySeparatorChar : RunDir);
        var answer = await new McpTools(run, null, new Redactor(), McpRole.Observer).All.Single(t => t.Name == "career").Run([], CancellationToken.None);
        Assert.Null(answer.Refusal);
        Assert.Equal(read == "elsewhere" ? 2 : 1, answer.Body!["kills"]!["total"]!.GetValue<long>());
        Assert.Contains(source, answer.Body["sources"]!["record"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_kill_message_the_game_could_not_read_is_flagged_unparsed()
    {
        WriteRecord("""{"version":1,"guid":"0x50000A12","kills":{"total":5,"by_creature":{"Drudge":{"n":3},"You killed a ??? !":{"n":2,"unparsed":true}}}}""", []);
        var rows = Career(null)["kills"]!["by_creature"]!.AsArray();
        Assert.Null(rows[0]!["unparsed"]);
        Assert.True(rows[1]!["unparsed"]!.GetValue<bool>());
    }

    private ToolAnswer Call(JsonObject args)
    {
        using var run = new RunFolder(RunDir);
        return new McpTools(run, null, new Redactor(), McpRole.Observer).All.Single(t => t.Name == "career").Run(args, CancellationToken.None).GetAwaiter().GetResult();
    }

    private void WriteRecord(string summary, IEnumerable<string> samples)
    {
        Directory.CreateDirectory(HerStats);
        File.WriteAllText(Path.Combine(HerStats, Stats.Career.SummaryFile), summary);
        File.WriteAllLines(Path.Combine(HerStats, Stats.Career.SamplesFile), samples);
    }

    private static IEnumerable<string> Steady(int from, int to, int step, long xp0, long perMinute) =>
        Run(from, to, step, xp0, perMinute).Select(s => $$"""{"utc":"{{s.At:yyyy-MM-dd'T'HH:mm:ss'Z'}}","level":{{s.Level}},"xp":{{s.Xp}}}""");

    private static List<CareerSample> Parse(string runs) => [.. runs.Split('|').SelectMany(r =>
    {
        var n = r.Split(',').Select(x => long.Parse(x, CultureInfo.InvariantCulture)).ToArray();
        return Run((int)n[0], (int)n[1], (int)n[2], n[3], n[4]);
    })];

    private static IEnumerable<CareerSample> Run(int from, int to, int step, long xp0, long perMinute)
    {
        for (var m = from; m <= to; m += step)
        {
            yield return new CareerSample(Two.AddMinutes(m), 41, xp0 + ((m - from) * perMinute));
        }
    }

    private static List<string> Rows(JsonNode? rows) => [.. rows!.AsArray().Select(r => $"{r!["name"]} {r["n"]}")];
}
