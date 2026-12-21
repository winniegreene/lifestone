using System.Text.Json;
using Lifestone.Client.Session.Autopilot.Steer;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The live picture's <c>run_tally</c> block (docs/autopilot-steer-contract.md, "status.json") and <c>xp.to_target</c>, by their pure parts: every count is a sum of rises, so a source that starts again from 0 (a rung move's new
/// scenario, a new session's bus) loses nothing and never counts down. The desk's own wiring is proved in <see cref="SteerDeskTests"/>.
/// </summary>
public sealed class SteerRunTallyTests
{
    private static readonly DateTimeOffset Start = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_rung_restart_cannot_repeat_a_death_and_the_next_death_still_counts()
    {
        var tally = new SteerRunTally(Start);
        tally.ObserveDeaths(this, 0, 3);
        tally.ObserveDeaths(this, 1, 3);
        Assert.Equal(1, tally.Deaths);
        for (var i = 0; i < 4; i++)
        {
            var rung = new object();
            tally.Tallies(rung, default);
            tally.Tallies(rung, new SteerRunCounts(0, 4, 0, 0, 0));
            tally.ObserveDeaths(this, 1, 4);
            Assert.Equal(1, tally.Deaths);
        }

        var reconnect = new object();
        tally.ObserveDeaths(reconnect, 0, null);
        tally.ObserveDeaths(reconnect, 0, 4);
        tally.ObserveDeaths(reconnect, 1, 5);
        Assert.Equal(2, tally.Deaths);
        tally.ObserveDeaths(reconnect, 1, 6); // no victim notice
        Assert.Equal(3, tally.Deaths);
    }

    [Fact]
    public void A_rung_moves_reset_to_zero_loses_nothing_and_counts_nothing_negative()
    {
        var tally = new SteerRunTally(Start);
        tally.ObserveDeaths(this, 0, 1);
        object first = new(), second = new(), third = new();
        tally.Tallies(first, new SteerRunCounts(Cycles: 2, Deaths: 1, Retreats: 3, Trips: 1, SpentXp: 500)); // seen first mid-run: a baseline, nothing counted
        tally.Tallies(first, new SteerRunCounts(3, 1, 4, 2, 900));
        tally.Tallies(first, new SteerRunCounts(4, 2, 4, 2, 900)); // the replaced scenario's last frame, read once more by the desk before the new one
        tally.ObserveDeaths(this, 1, 2);
        tally.Tallies(second, default); // the rung move: a new scenario from 0
        tally.Tallies(second, new SteerRunCounts(1, 0, 1, 1, 200));
        tally.Tallies(third, new SteerRunCounts(1, 0, 1, 1, 200)); // a hand-back carries its tallies: a new baseline, not a rise
        tally.Tallies(third, new SteerRunCounts(1, 0, 0, 1, 100)); // a count that fell is never negative
        tally.Tallies(third, new SteerRunCounts(2, 0, 1, 1, 150));
        tally.Tallies(null, default); // the dial holds none
        tally.Tallies(null, default);

        Assert.Equal((4, 1, 3, 2, 650L), (tally.Cycles, tally.Deaths, tally.Retreats, tally.Trips, tally.SpentXp)); // cycles 2+1+1, retreats 1+1+1, trips 1+1, spent 400+200+50
    }

    [Fact]
    public void Kill_notices_count_their_rises_and_a_new_bus_is_a_new_baseline()
    {
        var tally = new SteerRunTally(Start);
        tally.Character(level: 30, xpTotal: 1000, pyreals: 50, killNotices: 7, null, null); // the kills before the desk opened are not the run's
        Assert.Equal((0L, (DateTimeOffset?)null, (string?)null), (tally.Kills, tally.LastKillUtc, tally.LastKill));

        var at = Start.AddSeconds(30);
        tally.Character(30, 1000, 50, 9, at, "You killed the Drudge Skulker!");
        tally.Character(30, 1000, 50, 0, at.AddSeconds(5), "ignored: the count fell"); // a new session's bus counts from 0
        tally.Character(30, 1000, 50, 1, at.AddSeconds(9), "You killed the Drudge Slinker!");
        tally.Character(30, 1000, 50, 1, at.AddSeconds(20), "ignored: no rise");

        Assert.Equal(3, tally.Kills);
        Assert.Equal((at.AddSeconds(9), "You killed the Drudge Slinker!"), (tally.LastKillUtc!.Value, tally.LastKill));
    }

    [Fact]
    public void The_start_values_wait_for_a_level_and_the_experience_gained_is_never_negative()
    {
        var tally = new SteerRunTally(Start);
        tally.Character(level: 0, xpTotal: 0, pyreals: 0, killNotices: 0, null, null); // the server has not said yet
        Assert.Equal(((long?)null, (int?)null, (long?)null, (long?)null), (tally.XpStart, tally.LevelStart, tally.PyrealsStart, tally.XpGained));

        tally.Character(12, 50_000, 1_234, 0, null, null);
        tally.Character(13, 80_500, 900, 0, null, null);
        Assert.Equal((50_000L, 12, 1_234L, 30_500L), (tally.XpStart!.Value, tally.LevelStart!.Value, tally.PyrealsStart!.Value, tally.XpGained!.Value));

        tally.Character(13, 40_000, 900, 0, null, null);
        Assert.Equal(0, tally.XpGained);
    }

    [Fact]
    public void The_block_is_written_with_the_contracts_names()
    {
        var tally = new SteerRunTally(Start);
        var scenario = new object();
        tally.Tallies(scenario, default);
        tally.Tallies(scenario, new SteerRunCounts(1, 1, 2, 1, 300));
        tally.ObserveDeaths(this, 1, 1);
        tally.Character(20, 10_000, 70, 0, null, null);
        tally.Character(20, 12_500, 70, 2, Start.AddSeconds(61), "You killed the Mosswart!");
        using var doc = JsonDocument.Parse(SteerJson.Text(w =>
        {
            w.WriteStartObject();
            tally.Write(w, Start.AddSeconds(90.04), 3600.26);
            w.WriteEndObject();
        }));
        var run = doc.RootElement.GetProperty("run_tally");
        Assert.Equal(
            ["started_utc", "seconds", "autopilot_seconds", "cycles", "kills", "deaths", "retreats", "trips", "spent_xp", "xp_start", "xp_gained", "level_start", "pyreals_start", "last_kill_utc", "last_kill"],
            run.EnumerateObject().Select(p => p.Name));
        Assert.Equal(SteerJson.Utc(Start), run.GetProperty("started_utc").GetString());
        Assert.Equal((90.0, 3600.3), (run.GetProperty("seconds").GetDouble(), run.GetProperty("autopilot_seconds").GetDouble()));
        Assert.Equal((1, 2L, 1, 2, 1, 300L), (run.GetProperty("cycles").GetInt32(), run.GetProperty("kills").GetInt64(), run.GetProperty("deaths").GetInt32(), run.GetProperty("retreats").GetInt32(), run.GetProperty("trips").GetInt32(), run.GetProperty("spent_xp").GetInt64()));
        Assert.Equal((10_000L, 2_500L, 20, 70L), (run.GetProperty("xp_start").GetInt64(), run.GetProperty("xp_gained").GetInt64(), run.GetProperty("level_start").GetInt32(), run.GetProperty("pyreals_start").GetInt64()));
        Assert.Equal((SteerJson.Utc(Start.AddSeconds(61)), "You killed the Mosswart!"), (run.GetProperty("last_kill_utc").GetString(), run.GetProperty("last_kill").GetString()));

        var bare = new SteerRunTally(Start);
        using var empty = JsonDocument.Parse(SteerJson.Text(w =>
        {
            w.WriteStartObject();
            bare.Write(w, Start, null);
            w.WriteEndObject();
        }));
        var none = empty.RootElement.GetProperty("run_tally");
        foreach (var name in new[] { "autopilot_seconds", "xp_start", "xp_gained", "level_start", "pyreals_start", "last_kill_utc", "last_kill" })
        {
            Assert.Equal(JsonValueKind.Null, none.GetProperty(name).ValueKind);
        }
    }

    [Fact]
    public void The_experience_to_the_target_level_reads_the_tables_cumulative_list()
    {
        IReadOnlyList<ulong> table = [0, 0, 1_000, 2_500, 5_000]; // CharacterLevelXpList's shape: index = level, the total to be that level
        (string Case, IReadOnlyList<ulong>? Table, int? Target, long Total, long? Want)[] rows =
        [
            ("below the target", table, 4, 1_200, 3_800),
            ("no table", null, 4, 1_200, null),
            ("no target", table, null, 1_200, null),
            ("a target of 0", table, 0, 1_200, null),
            ("at the target", table, 3, 2_500, null),
            ("past the target", table, 3, 2_600, null),
            ("past the table's end", table, 5, 1_200, null),
        ];
        foreach (var row in rows)
        {
            Assert.Equal((row.Case, row.Want), (row.Case, SteerPicture.XpToTarget(row.Table, row.Target, row.Total)));
        }
    }
}
