using System.Text.Json;
using Lifestone.Client.Session.Autopilot.Steer;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The character's stats record (docs/autopilot-steer-contract.md, "The stats record") over a scripted stream of frames and events: kills by the creature's name, the ten biggest hits, casts and fizzles by spell, deaths by
/// killer, a sample every 60 s and at a level-up, the time in the world without a gap over 5 minutes, a reload that carries on, and a new guid's own folder. The desk's wiring is in
/// <see cref="SteerDeskTests"/>.
/// </summary>
public sealed class StatsRecordTests
{
    internal const uint Her = 0x50000A12;
    private const uint Other = 0x50000B01;
    private static readonly DateTimeOffset T0 = new(2026, 11, 27, 2, 0, 0, TimeSpan.Zero);

    private static void InWorld(StatsRecord record, double seconds, int level = 41, long xp = 1_234_567, uint guid = Her) => record.Frame(guid, "Qwinnie", inWorld: true, level, xp, T0.AddSeconds(seconds));

    [Theory]
    [InlineData("Armored Tusker's seared corpse smolders before you!", "Armored Tusker", false)]
    [InlineData("You bring Tusker Guard to a fiery end!", "Tusker Guard", false)]
    [InlineData("Blistered by lightning, Drudge Skulker falls!", "Drudge Skulker", false)]
    [InlineData("You killed Mosswart Worshipper!", "Mosswart Worshipper", false)]
    [InlineData("The deadly force of your attack is so strong that Banderling Scout's ancestors feel it!", "Banderling Scout", false)]
    [InlineData("Gromnie died!", "Gromnie", false)]
    [InlineData("Your killing blow nearly turns Wasp inside-out!", "Wasp", false)]
    [InlineData("A notice no server sends!", "A notice no server sends!", true)]
    public void A_kill_is_counted_under_the_name_the_servers_message_gives(string text, string key, bool unparsed)
    {
        var log = new RecordingLogSink();
        var store = new StatsMemoryStore();
        var record = new StatsRecord(store, log);
        InWorld(record, 0);
        record.Kill(text, T0.AddSeconds(5));
        record.Kill(text, T0.AddSeconds(9));
        record.Save(null, T0.AddSeconds(10));

        var kills = store.Summary().GetProperty("kills");
        Assert.Equal(2, kills.GetProperty("total").GetInt64());
        var row = Assert.Single(kills.GetProperty("by_creature").EnumerateObject());
        Assert.Equal((key, 2L, SteerJson.Utc(T0.AddSeconds(9))), (row.Name, row.Value.GetProperty("n").GetInt64(), row.Value.GetProperty("last_utc").GetString()));
        Assert.Equal(unparsed, row.Value.TryGetProperty("unparsed", out var flag) && flag.GetBoolean());
        Assert.Equal(unparsed ? 1 : 0, log.Entries.Count(e => e.Message.Contains("TODO(stats-kill-name)", StringComparison.Ordinal))); // once per text, never silent
    }

    [Theory]
    [InlineData("Tusker Guard brings you to a fiery end!", false, "Tusker Guard")]
    [InlineData("You were killed by Drudge Ravener!", false, "Drudge Ravener")]
    [InlineData("The thunder of Mattekar crushing Qwinnie is followed by the deafening silence of your death!", false, "Mattekar")]
    [InlineData("Qwinnie's seared corpse smolders before Fire Elemental!", true, "Fire Elemental")]
    [InlineData("You died!", false, StatsRecord.UnknownKiller)]
    [InlineData("Something no server says.", false, StatsRecord.UnknownKiller)]
    public void A_death_is_counted_under_the_killer_the_message_names_else_unknown(string text, bool broadcast, string key)
    {
        var store = new StatsMemoryStore();
        var record = new StatsRecord(store, new RecordingLogSink());
        InWorld(record, 0);
        record.Died(text, broadcast, "Qwinnie");
        InWorld(record, 1); // the summary is written at the frame after a death
        var deaths = store.Summary().GetProperty("deaths");
        Assert.Equal(1, deaths.GetProperty("n").GetInt64());
        Assert.Equal(key, Assert.Single(deaths.GetProperty("by").EnumerateObject()).Name);
    }

    [Fact]
    public void The_top_ten_hits_are_the_biggest_first_and_a_tie_keeps_the_earlier()
    {
        var store = new StatsMemoryStore();
        var record = new StatsRecord(store, new RecordingLogSink());
        InWorld(record, 0);
        long[] amounts = [50, 412, 90, 412, 10, 300, 300, 75, 60, 200, 5, 150, 412];
        for (var i = 0; i < amounts.Length; i++)
        {
            record.Hit(amounts[i], critical: i == 1, "Ilservian's Flame", "Tusker Guard #" + i, T0.AddSeconds(i));
        }

        record.Save(null, T0.AddSeconds(30));
        var hits = store.Summary().GetProperty("hits");
        Assert.Equal((13L, 1L, amounts.Sum()), (hits.GetProperty("n").GetInt64(), hits.GetProperty("crits").GetInt64(), hits.GetProperty("damage").GetInt64()));
        var top = hits.GetProperty("top").EnumerateArray().Select(h => (h.GetProperty("amount").GetInt64(), h.GetProperty("target").GetString())).ToArray();
        Assert.Equal(
            [(412L, "Tusker Guard #1"), (412, "Tusker Guard #3"), (412, "Tusker Guard #12"), (300, "Tusker Guard #5"), (300, "Tusker Guard #6"), (200, "Tusker Guard #9"), (150, "Tusker Guard #11"), (90, "Tusker Guard #2"), (75, "Tusker Guard #7"), (60, "Tusker Guard #8")],
            top);
        var first = hits.GetProperty("top")[0];
        Assert.Equal(("Ilservian's Flame", true, SteerJson.Utc(T0.AddSeconds(1))), (first.GetProperty("spell").GetString(), first.GetProperty("crit").GetBoolean(), first.GetProperty("utc").GetString()));
    }

    [Fact]
    public void Casts_and_fizzles_are_counted_by_spell_with_its_id()
    {
        var store = new StatsMemoryStore();
        var record = new StatsRecord(store, new RecordingLogSink());
        InWorld(record, 0);
        for (var i = 0; i < 5; i++)
        {
            record.Sent(2170, "Ilservian's Flame");
        }

        record.Fizzled(2170, "Ilservian's Flame");
        record.Sent(27, "Flame Bolt I");
        record.Sent(9999, null); // a spell the table does not name is keyed by its id
        record.Save(null, T0.AddSeconds(1));

        var casts = store.Summary().GetProperty("casts");
        Assert.Equal(
            [("Ilservian's Flame", 2170u, 5L, 1L), ("Flame Bolt I", 27u, 1L, 0L), ("#9999", 9999u, 1L, 0L)],
            casts.EnumerateObject().Select(p => (p.Name, p.Value.GetProperty("id").GetUInt32(), p.Value.GetProperty("sent").GetInt64(), p.Value.GetProperty("fizzled").GetInt64())));
    }

    [Fact]
    public void A_sample_is_written_every_60_s_in_the_world_and_at_a_level_up_and_no_gap_over_5_minutes_counts_as_time_in_the_world()
    {
        var store = new StatsMemoryStore();
        var record = new StatsRecord(store, new RecordingLogSink());
        record.Frame(Her, "Qwinnie", inWorld: false, 0, 0, T0); // at the character list: nothing
        Assert.Empty(store.Samples);

        (double At, bool InWorld, int Level, long Xp)[] frames =
        [
            (0, true, 41, 1000), // the first in-world frame: a sample, the series' start
            (30, true, 41, 1500),
            (59.9, true, 41, 1900),
            (60, true, 41, 2000), // 60 s on: a sample
            (75, true, 42, 2600), // a level-up: a sample at once, the 60 s cadence unchanged
            (120, true, 42, 2700), // a sample
            (150, false, 42, 2700), // out of the world (a portal, a log off): no time counted
            (600, true, 42, 2700), // back, 450 s later: a sample, the gap not counted
            (610, true, 42, 2800),
        ];
        foreach (var f in frames)
        {
            record.Frame(Her, "Qwinnie", f.InWorld, f.Level, f.Xp, T0.AddSeconds(f.At));
        }

        var lines = store.Samples[StatsRecord.FolderOf(Her)].Select(l => JsonDocument.Parse(l).RootElement).ToArray();
        Assert.Equal(
            [(SteerJson.Utc(T0), 41, 1000L), (SteerJson.Utc(T0.AddSeconds(60)), 41, 2000L), (SteerJson.Utc(T0.AddSeconds(75)), 42, 2600L), (SteerJson.Utc(T0.AddSeconds(120)), 42, 2700L), (SteerJson.Utc(T0.AddSeconds(600)), 42, 2700L)],
            lines.Select(l => (l.GetProperty("utc").GetString(), l.GetProperty("level").GetInt32(), l.GetProperty("xp").GetInt64())));
        Assert.Equal(["utc", "level", "xp"], lines[0].EnumerateObject().Select(p => p.Name));

        record.Save(null, T0.AddSeconds(610));
        var summary = store.Summary();
        Assert.Equal(130L, summary.GetProperty("seconds_in_world").GetInt64()); // 0 to 120 in the world, then 600 to 610
        Assert.Equal((1000L, 41), (summary.GetProperty("xp_first").GetInt64(), summary.GetProperty("level_first").GetInt32()));
        var level = Assert.Single(summary.GetProperty("levels").EnumerateArray());
        Assert.Equal((42, SteerJson.Utc(T0.AddSeconds(75))), (level.GetProperty("level").GetInt32(), level.GetProperty("utc").GetString()));
    }

    [Fact]
    public void A_kill_tied_to_a_creature_no_line_of_hers_touched_is_a_one_hit_kill_grouped_by_creature_and_health()
    {
        const uint a = 0x80000001, b = 0x80000002, c = 0x80000003, d = 0x80000004, e = 0x80000005, f = 0x80000006, g = 0x80000007;
        var log = new RecordingLogSink();
        var store = new StatsMemoryStore();
        var record = new StatsRecord(store, log);
        InWorld(record, 0);
        foreach (var (guid, name) in new[] { (a, "Armored Tusker"), (b, "Armored Tusker"), (c, "Tusker Guard"), (d, "Drudge Skulker"), (e, "Mosswart"), (f, "Mosswart"), (g, "Shadow") })
        {
            record.Seen(guid, name);
        }

        record.CreatureHealth(a, 312, StatsRecord.AppraisalSource);
        record.Sent(2170, "Ilservian's Flame", a);
        record.Kill("Armored Tusker's seared corpse smolders before you!", T0.AddSeconds(1));
        record.Dead(a, "Armored Tusker", T0.AddSeconds(1.2)); // the death motion ties the notice to the guid: one-hit

        record.Sent(2170, "Ilservian's Flame", b);
        record.CreatureHealth(b, 312, StatsRecord.HealthUpdateSource);
        record.Dead(b, "Armored Tusker", T0.AddSeconds(2)); // the motion first, the notice after: the same kill
        record.Kill("You bring Armored Tusker to a fiery end!", T0.AddSeconds(2.1));

        record.CreatureHealth(c, 400, StatsRecord.AppraisalSource);
        record.Sent(27, "Flame Bolt I", c); // the first missed, with no line
        record.Sent(27, "Flame Bolt I", c); // a second cast sent before the notice does not disqualify it
        record.Kill("You bring Tusker Guard to a fiery end!", T0.AddSeconds(3));
        record.Dead(c, "Tusker Guard", T0.AddSeconds(3));

        record.Sent(27, "Flame Bolt I", d);
        record.Hit(50, false, "Flame Bolt I", "Drudge Skulker", T0.AddSeconds(4)); // a line of hers on it before the kill
        record.Sent(27, "Flame Bolt I", d);
        record.Kill("You killed Drudge Skulker!", T0.AddSeconds(5));
        record.Dead(d, "Drudge Skulker", T0.AddSeconds(5));

        record.Sent(27, "Flame Bolt I", e);
        record.Kill("You killed Mosswart!", T0.AddSeconds(6));
        record.Dead(e, "Mosswart", T0.AddSeconds(6)); // its health never heard: counted with health null
        record.Sent(27, "Flame Bolt I", f);
        record.Kill("You killed Mosswart!", T0.AddSeconds(7));
        record.Dead(f, "Mosswart", T0.AddSeconds(7)); // a second unknown: the same group, logged once

        record.Sent(5385, "Corrosion", g, damageOverTime: true); // a void damage over time: its ticks are silent on this server
        record.Sent(27, "Flame Bolt I", g);
        record.Kill("You killed Shadow!", T0.AddSeconds(8));
        record.Dead(g, "Shadow", T0.AddSeconds(8));
        record.Save(null, T0.AddSeconds(9));

        var ones = store.Summary().GetProperty("hits").GetProperty("one_hit_kills").EnumerateArray().ToArray();
        Assert.Equal(
            [
                ("Armored Tusker", (long?)312, "health_update", 2L, "Ilservian's Flame", SteerJson.Utc(T0.AddSeconds(2.1))),
                ("Tusker Guard", 400, "appraisal", 1L, "Flame Bolt I", SteerJson.Utc(T0.AddSeconds(3))),
                ("Mosswart", null, null, 2L, "Flame Bolt I", SteerJson.Utc(T0.AddSeconds(7))),
            ],
            ones.Select(o => (o.GetProperty("creature").GetString(), o.GetProperty("health").ValueKind == JsonValueKind.Null ? null : (long?)o.GetProperty("health").GetInt64(), o.GetProperty("health_source").GetString(), o.GetProperty("n").GetInt64(), o.GetProperty("spell").GetString(), o.GetProperty("last_utc").GetString())));
        Assert.Equal(["creature", "health", "health_source", "n", "spell", "last_utc"], ones[0].EnumerateObject().Select(p => p.Name));
        Assert.Single(log.Entries, x => x.Message.Contains("TODO(stats-one-hit-health)", StringComparison.Ordinal));
        Assert.Equal(1L, store.Summary().GetProperty("hits").GetProperty("n").GetInt64()); // a one-hit kill is not a damage line

        var again = new StatsRecord(store, new RecordingLogSink()); // carried on
        InWorld(again, 100);
        again.CreatureHealth(0x80000009, 312, StatsRecord.AppraisalSource);
        again.Kill("You bring Armored Tusker to a fiery end!", T0.AddSeconds(101));
        again.Dead(0x80000009, "Armored Tusker", T0.AddSeconds(101));
        again.Save(null, T0.AddSeconds(102));
        Assert.Equal(3L, store.Summary().GetProperty("hits").GetProperty("one_hit_kills")[0].GetProperty("n").GetInt64());
    }

    [Fact]
    public void A_damage_over_time_tick_is_her_hit_and_a_kill_after_it_is_not_a_one_hit_kill()
    {
        var store = new StatsMemoryStore();
        var record = new StatsRecord(store, new RecordingLogSink());
        InWorld(record, 0);
        record.Seen(0x80000001, "Shadow");
        record.CreatureHealth(0x80000001, 900, StatsRecord.AppraisalSource);
        Assert.True(Lifestone.Client.Session.Scenarios.FightTally.TryPeriodicHit("You wither Shadow for 61 points of periodic nether damage!", out var amount, out var spell, out var target));
        record.Hit(amount, false, spell, target, T0.AddSeconds(1));
        record.Kill("You killed Shadow!", T0.AddSeconds(2));
        record.Dead(0x80000001, "Shadow", T0.AddSeconds(2));
        record.Save(null, T0.AddSeconds(3));
        var hits = store.Summary().GetProperty("hits");
        Assert.Empty(hits.GetProperty("one_hit_kills").EnumerateArray());
        Assert.Equal((1L, 61L, "periodic nether damage", "Shadow"), (hits.GetProperty("n").GetInt64(), hits.GetProperty("damage").GetInt64(), hits.GetProperty("top")[0].GetProperty("spell").GetString(), hits.GetProperty("top")[0].GetProperty("target").GetString()));
    }

    [Fact]
    public void A_kill_is_tied_to_the_creature_that_died_not_to_the_one_she_targeted()
    {
        var log = new RecordingLogSink();
        var store = new StatsMemoryStore();
        var record = new StatsRecord(store, log);
        InWorld(record, 0);
        record.Seen(0x80000001, "Drudge Skulker");
        record.Seen(0x80000002, "Drudge Skulker");
        record.Sent(27, "Flame Bolt I", 0x80000001); // her target
        record.Hit(40, false, "Ring of Fire", "Drudge Skulker", T0.AddSeconds(1)); // a ring's line names the name: both are marked
        record.Kill("You killed Drudge Skulker!", T0.AddSeconds(2));
        record.Dead(0x80000002, "Drudge Skulker", T0.AddSeconds(2)); // the other one died
        record.Forget(0x80000002);
        record.Seen(0x80000003, "Drudge Skulker"); // a third, after the ring: untouched
        record.Kill("You killed Drudge Skulker!", T0.AddSeconds(3));
        record.Dead(0x80000003, "Drudge Skulker", T0.AddSeconds(3));
        record.Kill("You killed Drudge Skulker!", T0.AddSeconds(4)); // a notice no death motion follows
        record.Frame(Her, "Qwinnie", inWorld: true, 41, 1, T0.AddSeconds(20));
        record.Kill("You killed Drudge Skulker!", T0.AddSeconds(21)); // expiry runs at the next kill or death
        record.Save(null, T0.AddSeconds(22));
        var one = Assert.Single(store.Summary().GetProperty("hits").GetProperty("one_hit_kills").EnumerateArray());
        Assert.Equal((1L, JsonValueKind.Null), (one.GetProperty("n").GetInt64(), one.GetProperty("spell").ValueKind)); // the third, with no cast of hers aimed at it
        Assert.Equal(4L, store.Summary().GetProperty("kills").GetProperty("total").GetInt64());
        Assert.Contains(log.Entries, x => x.Message.Contains("TODO(stats-one-hit-untied)", StringComparison.Ordinal));
    }

    [Fact]
    public void The_status_block_names_the_root_and_the_folder_while_a_record_is_open()
    {
        string Status(StatsRecord r) => SteerJson.Text(w =>
        {
            w.WriteStartObject();
            r.WriteStatus(w);
            w.WriteEndObject();
        });

        var record = new StatsRecord(new StatsMemoryStore(), new RecordingLogSink(), Path.Combine(Path.GetTempPath(), "stats"));
        Assert.Equal("{\"stats_record\":null}", Status(record));
        InWorld(record, 0);
        var block = JsonDocument.Parse(Status(record)).RootElement.GetProperty("stats_record");
        Assert.Equal((Path.Combine(Path.GetTempPath(), "stats"), "50000A12"), (block.GetProperty("root").GetString(), block.GetProperty("folder").GetString()));
        Assert.Equal(Path.Combine("cache", "avatar", "stats"), StatsRecord.DefaultRoot(Path.Combine("cache", "avatar", "run-1")));
    }

    [Fact]
    public void The_summary_has_the_formats_fields_in_order()
    {
        var store = new StatsMemoryStore();
        var record = new StatsRecord(store, new RecordingLogSink());
        InWorld(record, 0);
        var summary = store.Summary();
        Assert.Equal(
            ["version", "guid", "name", "since_utc", "updated_utc", "seconds_in_world", "xp_first", "level_first", "kills", "deaths", "hits", "casts", "levels"],
            summary.EnumerateObject().Select(p => p.Name));
        Assert.Equal((1, "0x50000A12", "Qwinnie"), (summary.GetProperty("version").GetInt32(), summary.GetProperty("guid").GetString(), summary.GetProperty("name").GetString()));
        Assert.Equal("50000A12", StatsRecord.FolderOf(Her));
    }

    [Fact]
    public void A_new_record_over_the_same_files_carries_on_and_a_new_guid_starts_its_own_folder()
    {
        var store = new StatsMemoryStore();
        var first = new StatsRecord(store, new RecordingLogSink());
        InWorld(first, 0, xp: 1000);
        first.Kill("You killed Drudge Skulker!", T0.AddSeconds(10));
        first.Hit(120, false, "Flame Bolt I", "Drudge Skulker", T0.AddSeconds(9));
        first.Sent(27, "Flame Bolt I");
        InWorld(first, 50, xp: 1500);
        first.Save(null, T0.AddSeconds(50));

        var second = new StatsRecord(store, new RecordingLogSink()); // the next game run
        InWorld(second, 3600, xp: 9000);
        second.Kill("You killed Drudge Skulker!", T0.AddSeconds(3610));
        second.Sent(27, "Flame Bolt I");
        InWorld(second, 3620, xp: 9100);
        second.Save(null, T0.AddSeconds(3620));

        var summary = store.Summary();
        Assert.Equal(SteerJson.Utc(T0), summary.GetProperty("since_utc").GetString());
        Assert.Equal((1000L, 70L), (summary.GetProperty("xp_first").GetInt64(), summary.GetProperty("seconds_in_world").GetInt64())); // 50 s and then 20 s: the hour between runs is a gap
        Assert.Equal(2L, summary.GetProperty("kills").GetProperty("by_creature").GetProperty("Drudge Skulker").GetProperty("n").GetInt64());
        Assert.Equal(2L, summary.GetProperty("casts").GetProperty("Flame Bolt I").GetProperty("sent").GetInt64());
        Assert.Equal(120L, summary.GetProperty("hits").GetProperty("top")[0].GetProperty("amount").GetInt64());

        InWorld(second, 3700, guid: Other); // another character logs in: hers is written, the new one starts empty in its own folder
        second.Kill("You killed Mosswart!", T0.AddSeconds(3705));
        second.Save(null, T0.AddSeconds(3710));
        Assert.Equal(2L, store.Summary().GetProperty("kills").GetProperty("total").GetInt64());
        var other = store.Summary(Other);
        Assert.Equal(("0x50000B01", 1L, SteerJson.Utc(T0.AddSeconds(3700))), (other.GetProperty("guid").GetString(), other.GetProperty("kills").GetProperty("total").GetInt64(), other.GetProperty("since_utc").GetString()));
        Assert.Equal(Other, second.Guid);
    }

    [Fact]
    public void A_summary_that_cannot_be_carried_on_is_never_overwritten()
    {
        var store = new StatsMemoryStore();
        store.Summaries[StatsRecord.FolderOf(Her)] = "{\"version\":2}";
        var log = new RecordingLogSink();
        var record = new StatsRecord(store, log);
        InWorld(record, 0);
        record.Kill("You killed Drudge Skulker!", T0);
        record.Save(null, T0.AddSeconds(1));
        Assert.Equal("{\"version\":2}", store.Summaries[StatsRecord.FolderOf(Her)]);
        Assert.Empty(store.Samples);
        Assert.Contains(log.Entries, e => e.Message.Contains("cannot be carried on", StringComparison.Ordinal));
    }

}

/// <summary>The store in memory: each summary as last replaced and each folder's sample lines.</summary>
internal sealed class StatsMemoryStore : IStatsStore
{
    public Dictionary<string, string> Summaries { get; } = new(StringComparer.Ordinal);

    public Dictionary<string, List<string>> Samples { get; } = new(StringComparer.Ordinal);

    public int Replaces { get; private set; }

    public string? ReadSummary(string folder) => Summaries.GetValueOrDefault(folder);

    public void ReplaceSummary(string folder, string json)
    {
        Summaries[folder] = json;
        Replaces++;
    }

    public void AppendSample(string folder, string line)
    {
        if (!Samples.TryGetValue(folder, out var lines))
        {
            Samples[folder] = lines = [];
        }

        lines.Add(line);
    }

    public JsonElement Summary(uint guid = StatsRecordTests.Her) => JsonDocument.Parse(Summaries[StatsRecord.FolderOf(guid)]).RootElement;
}
