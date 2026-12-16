using System.Text.Json;
using Lifestone.Client.Session.Autopilot.Steer;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>The outbox's size: the start sweep reads a bounded number of reports and the tidy pass deletes the ended ones past their retention (the steer contract, section 3). Counted reads, never timings.</summary>
public sealed partial class SteerDeskTests
{
    private static readonly DateTimeOffset OutboxStarted = Issued.AddMinutes(-5);

    private static string EndedReport(string id) => $"{{\"id\":\"{id}\",\"kind\":\"sheet\",\"state\":\"done\",\"name\":\"sheet:house\"}}";

    private static SteerSpool OutboxSpool(FakeDisk disk, IReadOnlySet<string>? keep = null) => new(disk, OutboxStarted, keep); // its wall time is the start plus the steady seconds Step is given

    [Fact]
    public void A_huge_old_outbox_costs_the_first_turn_no_report_read_and_the_first_status_is_out()
    {
        var disk = new FakeDisk();
        for (var i = 0; i < 50_000; i++)
        {
            var id = $"mcp-{i}-1";
            disk.Files[$"outbox/{id}.json"] = EndedReport(id);
            disk.ReportWritten[id] = Issued.AddDays(-3).AddSeconds(i); // past the sweep's lookback and the retention
        }

        disk.Files["outbox/stuck.json"] = RunningReport("stuck", SteerKinds.Trip, "asked");
        disk.ReportWritten["stuck"] = Issued.AddDays(-4); // unfinished, written by a client long gone

        var spool = OutboxSpool(disk);
        spool.PostStatus("{\"s\":1}");
        spool.Step(0);

        Assert.Equal("{\"s\":1}", disk.Files[SteerSpool.StatusFile]);
        Assert.True(disk.ReportReads <= SteerSpool.TidyReadsPerStep, $"{disk.ReportReads} reports read on the first turn");
        Assert.NotNull(spool.Standing);

        // the tidy pass finishes in bounded turns: the old ended reports go but the newest ones, the stuck one answers restarted
        var turns = 0;
        for (double now = 1; turns < 200 && disk.Files.Count(f => f.Key.StartsWith("outbox/", StringComparison.Ordinal)) > SteerSpool.NewestReportsKept + 1; now++, turns++)
        {
            spool.Step(now);
        }

        Assert.Equal(SteerSpool.NewestReportsKept + 1, disk.Files.Count(f => f.Key.StartsWith("outbox/", StringComparison.Ordinal)));
        Assert.True(disk.Files.ContainsKey("outbox/mcp-49999-1.json"));
        using var stuck = JsonDocument.Parse(disk.Files["outbox/stuck.json"]);
        Assert.Equal("restarted", stuck.RootElement.GetProperty("name").GetString());
    }

    [Fact]
    public void The_start_sweep_reads_a_bounded_batch_a_turn_and_holds_the_writes_until_it_is_through()
    {
        var disk = new FakeDisk();
        var total = (SteerSpool.SweepReadsPerStep * 2) + 500;
        for (var i = 0; i < total; i++)
        {
            var id = $"r{i}";
            disk.Files[$"outbox/{id}.json"] = EndedReport(id);
            disk.ReportWritten[id] = Issued.AddMinutes(-2); // inside the lookback, so the sweep reads it
        }

        var spool = OutboxSpool(disk);
        spool.Post(new SteerWrite(SteerWriteKind.Append, SteerSpool.EventsFile, "e\n"));
        spool.Step(0);
        Assert.Equal(SteerSpool.SweepReadsPerStep, disk.ReportReads);
        Assert.Null(spool.Standing);
        Assert.False(disk.Files.ContainsKey(SteerSpool.EventsFile));
        spool.Step(1);
        spool.Step(2);
        Assert.Equal(total, disk.ReportReads);
        Assert.NotNull(spool.Standing);
        Assert.True(disk.Files.ContainsKey(SteerSpool.EventsFile));
    }

    [Fact]
    public void An_unfinished_report_inside_the_lookback_is_still_refused_restarted_and_a_kept_one_stands()
    {
        var disk = new FakeDisk();
        disk.Files["outbox/lost.json"] = RunningReport("lost", SteerKinds.Trip, "asked");
        disk.ReportWritten["lost"] = Issued.AddHours(-20);
        var kept = RunningReport("k", SteerKinds.Trip, "held:resume");
        disk.Files["outbox/k.json"] = kept;
        disk.ReportWritten["k"] = Issued.AddHours(-20);

        OutboxSpool(disk, Ids("k")).Step(0);

        using var lost = JsonDocument.Parse(disk.Files["outbox/lost.json"]);
        Assert.Equal(("refused", "restarted"), (lost.RootElement.GetProperty("state").GetString(), lost.RootElement.GetProperty("name").GetString()));
        Assert.Equal(kept, disk.Files["outbox/k.json"]);
    }

    [Fact]
    public void The_tidy_pass_keeps_what_a_reader_may_still_want()
    {
        var disk = new FakeDisk();
        void Put(string id, string text, DateTimeOffset written)
        {
            disk.Files[$"outbox/{id}.json"] = text;
            disk.ReportWritten[id] = written;
        }

        for (var i = 0; i < SteerSpool.NewestReportsKept; i++)
        {
            Put($"new{i}", EndedReport($"new{i}"), Issued.AddMinutes(-30)); // inside the retention: stays
        }

        Put("old-ended", EndedReport("old-ended"), Issued.AddHours(-5)); // past the retention: goes
        Put("old-kept", EndedReport("old-kept"), Issued.AddHours(-5)); // a kept id: stays

        var spool = OutboxSpool(disk, Ids("old-kept"));
        spool.Step(0);

        Assert.False(disk.Files.ContainsKey("outbox/old-ended.json"));
        Assert.True(disk.Files.ContainsKey("outbox/old-kept.json"));
        Assert.Equal(SteerSpool.NewestReportsKept, disk.Files.Keys.Count(k => k.StartsWith("outbox/new", StringComparison.Ordinal)));
    }
}
