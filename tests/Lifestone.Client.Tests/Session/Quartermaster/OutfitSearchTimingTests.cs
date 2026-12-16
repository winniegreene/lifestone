using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Rating;
using Xunit;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Quartermaster;

/// <summary>The outfit search at a town visit's size (<see cref="OutfitSearchHarness"/>): its cost and its picks.</summary>
public sealed class OutfitSearchTimingTests(ITestOutputHelper output)
{
    /// <summary>Every profile's finalists and pick on the harness pack, one line a profile: the outfit's guids and its fast score.</summary>
    internal static List<string> Picks(OutfitSearchJob job)
    {
        var c = CultureInfo.InvariantCulture;
        var result = job.Finish(report: false);
        return [.. result.Profiles.Select(r => string.Create(c, $"{r.Profile.Name}: pool={r.Pool} dominated={r.Dominated} covers={r.Covers} sheets={r.Sheets} pick=[{r.Pick!.Key}] {r.Pick.Fast} finalists={string.Join(" | ", r.Finalists.Select(f => string.Create(c, $"[{f.Key}] {f.Fast.XpPerHour:R} {f.Fast.Death:R} {f.Fast.HealthLost:R}")))}"))];
    }

    /// <summary>
    /// The harness pack's picks and finalists as the search chose them before the fast-score memo (on master before it, every sheet scored apart): the memo and the fight's written-out loop change no choice. Guids after 0x8007.
    /// </summary>
    private static readonly Dictionary<string, (string Pick, string[] Finalists)> Recorded = new()
    {
        ["now"] = ("0005,0006,0008,0009,000E,0011,0013,0014,0018,001A,001E,0026,002D,0030,0034,0038,0041",
        [
            "0005,0006,0008,0009,000E,0011,0013,0014,0018,001A,001E,0026,002D,0030,0034,0038,0041",
            "0006,0007,0008,0009,000E,0011,0013,0014,0018,001A,001E,0026,0027,002D,0030,0038,0041",
            "0005,0006,0008,0009,000E,0011,0013,0015,0018,001A,001E,0026,002D,0030,0034,0038,0041",
            "0005,0006,0008,0009,000E,0011,0013,0014,0018,001A,001E,0023,002D,0030,0034,0038,0041",
            "0005,0006,0008,0009,000E,0011,0016,0018,001A,001E,0026,002D,0030,0034,0038,0041",
            "0006,0007,0008,0009,000E,0011,0013,0015,0018,001A,001E,0026,0027,002D,0030,0038,0041",
            "0006,0007,0008,0009,000E,0011,0013,0014,0018,001A,001E,0023,0027,002D,0030,0038,0041",
            "0006,0007,0008,0009,000E,0011,0016,0018,001A,001E,0026,0027,002D,0030,0038,0041",
            "0001,0002,0003,0004,0005,0006,0007,0008,0009,000A",
        ]),
        ["next 1"] = ("0006,0008,0009,000E,0011,0013,0014,0018,001A,001E,0026,002B,002D,0030,0034,0038,0041",
        [
            "0006,0008,0009,000E,0011,0013,0014,0018,001A,001E,0026,002B,002D,0030,0034,0038,0041",
            "0006,0008,0009,000E,0011,0016,0018,001A,001E,0026,002B,002D,0030,0034,0038,0041",
            "0006,0008,0009,000E,0011,0013,0015,0018,001A,001E,0026,002B,002D,0030,0034,0038,0041",
            "0005,0006,0008,0009,000E,0011,0013,0014,0018,001A,001E,0026,002D,0030,0034,0038,0041",
            "0005,0006,0008,0009,000E,0011,0016,0018,001A,001E,0026,002D,0030,0034,0038,0041",
            "0006,0007,0008,0009,000E,0011,0013,0014,0018,001A,001E,0026,0027,002D,0030,0038,0041",
            "0006,0007,0008,0009,000E,0011,0016,0018,001A,001E,0026,0027,002D,0030,0038,0041",
            "0006,0007,0008,0009,000E,0011,0013,0015,0018,001A,001E,0026,0027,002D,0030,0038,0041",
            "0001,0002,0003,0004,0005,0006,0007,0008,0009,000A",
        ]),
        ["next 2"] = ("0001,0002,0003,0004,0005,0006,0007,0008,0009,000A",
        [
            "0001,0002,0003,0004,0005,0006,0007,0008,0009,000A",
            "0002,0005,0006,0007,0008,0009,002D,002F,0038,0041",
            "0005,0006,0007,0008,0009,000E,0011,0012,0014,0018,001A,001E,0023,002D,002F,0038,0041",
            "0005,0006,0007,0008,0009,000E,0011,0012,0014,0018,001A,001E,0024,002D,002F,0038,0041",
            "0005,0006,0007,0008,0009,000E,0011,0012,0014,0018,001A,001E,0026,002D,002F,0038,0041",
            "0005,0006,0007,0008,0009,000E,0011,0012,0014,0018,001A,001F,0023,002D,002F,0038,0041",
            "0005,0006,0007,0008,0009,000E,0011,0012,0014,0018,001A,001F,0024,002D,002F,0038,0041",
            "0005,0006,0007,0008,0009,000E,0011,0012,0014,0018,001A,001F,0026,002D,002F,0038,0041",
        ]),
        ["reach"] = ("0005,0006,0008,0009,000E,0011,0013,0014,0018,001A,001E,0026,002D,0030,0034,0038,0041",
        [
            "0005,0006,0008,0009,000E,0011,0013,0014,0018,001A,001E,0026,002D,0030,0034,0038,0041",
            "0006,0007,0008,0009,000E,0011,0013,0014,0018,001A,001E,0026,0027,002D,0030,0038,0041",
            "0005,0006,0008,0009,000E,0011,0013,0015,0018,001A,001E,0026,002D,0030,0034,0038,0041",
            "0005,0006,0008,0009,000E,0011,0013,0014,0018,001A,001E,0023,002D,0030,0034,0038,0041",
            "0005,0006,0008,0009,000E,0011,0016,0018,001A,001E,0026,002D,0030,0034,0038,0041",
            "0006,0007,0008,0009,000E,0011,0017,0018,001A,001E,0026,002B,002D,0030,0038,0041",
            "0006,0007,0008,0009,000E,0011,0013,0015,0018,001A,001E,0026,0027,002D,0030,0038,0041",
            "0006,0007,0008,0009,000E,0011,0013,0014,0018,001A,001E,0023,0027,002D,0030,0038,0041",
            "0001,0002,0003,0004,0005,0006,0007,0008,0009,000A",
        ]),

    };

    [Fact]
    public void The_harness_pack_s_picks_are_the_recorded_ones()
    {
        var owned = OutfitSearchHarness.Owned();
        var job = OutfitSearch.Prepare(owned, OutfitSearchHarness.Worn(owned), OutfitSearchTests.Context(), OutfitSearchTests.Terms(), OutfitSearchHarness.Profiles(), null, GearJudgeMode.On);
        static string Short(string key) => key.Replace("8007", string.Empty, StringComparison.Ordinal);
        foreach (var run in job.Finish(report: false).Profiles)
        {
            var (pick, finalists) = Recorded[run.Profile.Name];
            Assert.Equal(pick, Short(run.Pick!.Key));
            Assert.Equal(finalists, run.Finalists.Select(f => Short(f.Key)));
        }
    }

    [Fact]
    public void The_game_thread_part_scores_nothing_and_the_run_reads_the_frozen_frame()
    {
        var owned = OutfitSearchHarness.Owned();
        var worn = OutfitSearchHarness.Worn(owned);
        var armory = OutfitSearchHarness.Profiles()[2];
        var (live, frozen, fast) = (0, 0, 0);
        var terms = new OutfitTerms(GearJudgeMode.On, armory.Ground, (o, l) => { live++; return armory.Terms.SheetOf(o, l); }, s => { fast++; return armory.Terms.Fast(s); })
        {
            SheetOver = _ => (o, l) => { frozen++; return armory.Terms.SheetOf(o, l); },
        };
        var state = new GameState();
        var search = OutfitSearch.Begin(owned, worn, OutfitSearchTests.Context(), OutfitSearchTests.Terms(), [armory with { Terms = terms }], HerFrame.Frozen(state, 0, owned.Select(p => p.Guid)), null, GearJudgeMode.On);
        Assert.Equal((0, 0, 0), (live, frozen, fast));
        Assert.Null(search.Job);

        search.Run(1);
        Assert.Equal(0, live);
        Assert.True(frozen > 0 && fast > 0);

        // the pool reads the frame's skills (an empty sheet here), never the context's live ones
        var direct = OutfitSearch.Prepare(owned, worn, OutfitSearchTests.Context() with { Skills = new QualitiesSkills(state.Self.Qualities) }, OutfitSearchTests.Terms(), [armory], null, GearJudgeMode.On);
        Assert.Equal(Picks(direct), Picks(search.Job!));
    }

    [Fact]
    public void Four_cores_pick_what_one_picks()
    {
        var owned = OutfitSearchHarness.Owned();
        var worn = OutfitSearchHarness.Worn(owned);
        List<string> On(int cores)
        {
            var search = OutfitSearch.Begin(owned, worn, OutfitSearchTests.Context(), OutfitSearchTests.Terms(), OutfitSearchHarness.Profiles(), null, null, GearJudgeMode.Report);
            search.Run(cores);
            return Picks(search.Job!);
        }

        Assert.Equal(On(1), On(OutfitSearch.Cores)); // every pick, finalist, score and sheet count, the report's second search in
    }

    /// <summary>The harness with her sheet where the Tusker Armory's fight is close enough that the healed chain plays it (700 health, heals of 200, War Magic 300, body armour 900).</summary>
    internal static List<OutfitProfile> CloseFights()
    {
        var b = OutfitSearchHarness.Base();
        return OutfitSearchHarness.Profiles(b with { HealthMax = 700, Heal = b.Heal with { Heal = 200 }, WarMagic = 300 }, 900);
    }

    /// <summary>The bound set for the live-sized search: under 5 s on four cores at below-normal priority, Debug build.</summary>
    private const double LiveSizedBoundMs = 5000;

    [Fact]
    [Trait("Tier", "Timing")] // a wall-clock bound: the test host's own cores at below-normal priority (TestHostLimits)
    public void The_live_sized_search_takes_under_five_seconds_on_four_cores()
    {
        var owned = OutfitSearchHarness.Owned();
        var search = OutfitSearch.Begin(owned, OutfitSearchHarness.Worn(owned), OutfitSearchTests.Context(), OutfitSearchTests.Terms(), OutfitSearchHarness.LiveSized(), null, TimeProvider.System, GearJudgeMode.On);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        search.Run(OutfitSearch.Cores);
        var ms = clock.Elapsed.TotalMilliseconds;
        output.WriteLine($"the live-sized search on {OutfitSearch.Cores} cores: {ms:0} ms, {search.Job!.Runs.Sum(r => r.Sheets)} sheets");
        Assert.True(ms < LiveSizedBoundMs, $"the live-sized search took {ms:0} ms on {OutfitSearch.Cores} cores, over {LiveSizedBoundMs:0} ms");
    }

    [Fact]
    [Trait("Tier", "Timing")] // wall-clock reads of the whole search on the harness pack, one core and four, reported, never asserted
    public void The_town_visit_s_search_is_timed()
    {
        var owned = OutfitSearchHarness.Owned();
        var worn = OutfitSearchHarness.Worn(owned);
        foreach (var (name, profiles) in new[] { ("harness", (Func<List<OutfitProfile>>)OutfitSearchHarness.Profiles), ("close fights", CloseFights), ("live-sized", OutfitSearchHarness.LiveSized) })
        {
            foreach (var cores in new[] { 1, OutfitSearch.Cores })
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var search = OutfitSearch.Begin(owned, worn, OutfitSearchTests.Context(), OutfitSearchTests.Terms(), profiles(), null, TimeProvider.System, GearJudgeMode.On);
                search.Run(cores);
                var job = search.Job!;
                output.WriteLine($"the outfit search, {name} ({owned.Count} pieces, 4 profiles), {cores} core(s): {clock.Elapsed.TotalMilliseconds:0} ms; game-thread part {job.BeginMilliseconds:0.###} ms, search {job.PrepareMilliseconds:0} ms, exact {job.ExactMilliseconds:0} ms; sheets {string.Join("/", job.Runs.Select(r => r.Sheets))}");
                foreach (var line in Picks(job))
                {
                    output.WriteLine(line[..Math.Min(line.Length, 200)]);
                }
            }

            // a second visit with her numbers the same: the session's memo holds every sheet's score
            var weighing = new OutfitWeighing();
            var keyed = profiles().Select(p => p with { Terms = p.Terms with { FastKey = p.Ground } }).ToList();
            foreach (var visit in new[] { "first", "second" })
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                OutfitSearch.Begin(owned, worn, OutfitSearchTests.Context(), OutfitSearchTests.Terms(), keyed, null, TimeProvider.System, GearJudgeMode.On, weighing).Run(OutfitSearch.Cores);
                output.WriteLine($"the outfit search, {name}, {visit} visit on {OutfitSearch.Cores} cores: {clock.Elapsed.TotalMilliseconds:0} ms; {weighing.Scores.Played} fast scores played so far");
            }
        }
    }
}
