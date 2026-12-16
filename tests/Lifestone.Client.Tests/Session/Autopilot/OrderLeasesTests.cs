using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.Mage;
using Xunit;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The hunt lease on its own (<see cref="OrderLeases"/>, <see cref="HuntLease"/>, <see cref="HuntUntil"/>): the end's parse, the phase moves, the kills and fight seconds it counts, the revision that saves its progress, a stop's drop and a
/// cancel's end asked. Pure: no run, no world. The grounds, counts and times are test arguments.
/// </summary>
public sealed class OrderLeasesTests
{
    private const string Ground = "test-ground";
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static HuntLease Lease(HuntUntil? until = null, LeaseProgress? saved = null) => new("g1.1", Ground, until ?? new HuntUntil(HuntUntilKind.Kills, 10), T0, saved);

    [Theory]
    [InlineData("kills 200", HuntUntilKind.Kills, 200, null, "kills 200", "kills|200|")]
    [InlineData("minutes 45", HuntUntilKind.Minutes, 45, null, "minutes 45", "minutes|45|")]
    [InlineData("level 30", HuntUntilKind.Level, 30, null, "level 30", "level|30|")]
    [InlineData("item 5 1234", HuntUntilKind.Item, 5, 1234u, "item 5 1234", "item|5|1234")]
    [InlineData("KILLS 3", HuntUntilKind.Kills, 3, null, "kills 3", "kills|3|")]
    [InlineData("tapers", HuntUntilKind.Tapers, 0, null, "tapers", "tapers||")]
    public void An_end_parses_from_its_words_and_reads_back(string words, HuntUntilKind kind, int n, uint? wcid, string back, string key)
    {
        var until = HuntUntil.Parse(words.Split(' '), out var refusal);

        Assert.Null(refusal);
        Assert.NotNull(until);
        Assert.Equal(new HuntUntil(kind, n, wcid), until);
        Assert.Equal(back, until.Words);
        Assert.Equal(key, until.Key);
        Assert.Equal(until, HuntUntil.Parse(until.Words.Split(' '), out _)); // the book saves the line's words and reads them back
    }

    [Theory]
    [InlineData("", "until-required")]
    [InlineData("dances 3", "bad-args")]
    [InlineData("kills", "bad-args")]
    [InlineData("kills 0", "bad-args")]
    [InlineData("kills -1", "bad-args")]
    [InlineData("kills 2.5", "bad-args")]
    [InlineData("kills 3 1234", "bad-args")]
    [InlineData("item 3", "bad-args")]
    [InlineData("item 3 0", "bad-args")]
    [InlineData("item 3 1234 9", "bad-args")]
    [InlineData("tapers 5", "bad-args")]
    public void An_end_that_cannot_be_read_is_refused_by_name(string words, string token)
    {
        var until = HuntUntil.Parse(words.Length == 0 ? [] : words.Split(' '), out var refusal);

        Assert.Null(until);
        Assert.NotNull(refusal);
        Assert.StartsWith(token + ": ", refusal, StringComparison.Ordinal);
    }

    [Fact]
    public void A_lease_moves_armed_then_on_then_ended_and_steers_only_until_it_ends()
    {
        var log = new MemoryLog();
        var leases = new OrderLeases();
        Assert.Null(leases.Current);
        Assert.Null(leases.Steering);

        var lease = Lease();
        leases.Arm(lease);
        Assert.Same(lease, leases.Current);
        Assert.Equal(LeasePhase.Armed, lease.Phase);
        Assert.Equal(new OrderedHunt("g1.1", Ground), leases.Steering);

        var armed = lease.Revision;
        lease.Reached(log);
        Assert.Equal(LeasePhase.On, lease.Phase);
        Assert.True(lease.Revision > armed);
        var on = lease.Revision;
        lease.Reached(log);
        Assert.Equal(on, lease.Revision);
        Assert.NotNull(leases.Steering);

        lease.End("done:hunt:test-ground:kills", "kills 10 of 10", log);
        Assert.Equal(LeasePhase.Ended, lease.Phase);
        Assert.Equal("done:hunt:test-ground:kills", lease.Outcome);
        Assert.Equal("kills 10 of 10", lease.OutcomeDetail);
        Assert.Null(leases.Steering);
        Assert.Same(lease, leases.Current);

        lease.End("expired", "a later end", log);
        Assert.Equal("done:hunt:test-ground:kills", lease.Outcome);
        Assert.Contains(log.Lines, l => l.Contains("hunt test-ground", StringComparison.Ordinal) && l.Contains("done:hunt:test-ground:kills", StringComparison.Ordinal));

        leases.Clear();
        Assert.Null(leases.Current);
    }

    [Fact]
    public void Kills_count_only_while_on_and_the_minutes_run_from_the_first_kill()
    {
        var log = new MemoryLog();
        var lease = Lease();

        lease.Kill(3, T0, log);
        Assert.Equal(0, lease.Kills);
        lease.Reached(log);
        lease.Fought(30);
        Assert.Equal(0, lease.FightSeconds);
        Assert.Null(lease.FirstKillUtc);

        lease.Kill(2, T0.AddMinutes(1), log);
        lease.Kill(0, T0.AddMinutes(2), log);
        lease.Kill(1, T0.AddMinutes(3), log);
        Assert.Equal(3, lease.Kills);
        Assert.Equal(T0.AddMinutes(1), lease.FirstKillUtc);

        lease.Fought(12.5);
        lease.Fought(double.NaN);
        lease.Fought(-4);
        lease.Fought(double.PositiveInfinity);
        Assert.Equal(12.5, lease.FightSeconds);
        Assert.Single(log.Lines, l => l.Contains("first kill", StringComparison.Ordinal));
    }

    [Fact]
    public void The_revision_rises_at_each_kill_each_progress_step_of_fight_and_each_new_warning()
    {
        var log = new MemoryLog();
        var lease = Lease();
        lease.Reached(log);
        lease.Kill(1, T0, log);
        var step = InstructionLimits.LeaseProgressStep.TotalSeconds;

        var r = lease.Revision;
        lease.Fought(step - 1);
        Assert.Equal(r, lease.Revision);
        lease.Fought(1);
        Assert.Equal(r + 1, lease.Revision);
        lease.Fought(step / 2);
        Assert.Equal(r + 1, lease.Revision);

        r = lease.Revision;
        lease.Kill(1, T0.AddMinutes(5), log);
        Assert.Equal(r + 1, lease.Revision);

        r = lease.Revision;
        Assert.True(lease.Warn("gate-shut:test-rung: lines read shut"));
        Assert.Equal(r + 1, lease.Revision);
        Assert.False(lease.Warn("gate-shut:test-rung: lines read shut"));
        Assert.Equal(r + 1, lease.Revision);
        Assert.True(lease.Warn("gate-shut:test-rung: other lines read shut"));
        Assert.True(lease.Warn("gate:none: no rung names it"));
        Assert.Equal(r + 3, lease.Revision);
        Assert.Equal(["gate-shut:test-rung: other lines read shut", "gate:none: no rung names it"], lease.Warnings);
    }

    [Theory]
    [InlineData(HuntUntilKind.Kills, 3, 2, false, "kills 2 of 3")]
    [InlineData(HuntUntilKind.Kills, 3, 3, true, "kills 3 of 3")]
    [InlineData(HuntUntilKind.Minutes, 2, 119, false, "fight 119 s of 120 s from the first kill")]
    [InlineData(HuntUntilKind.Minutes, 2, 120, true, "fight 120 s of 120 s from the first kill")]
    [InlineData(HuntUntilKind.Level, 31, 30, false, "level 30 of 31 (PropertyInt 25)")]
    [InlineData(HuntUntilKind.Level, 30, 30, true, "level 30 of 30 (PropertyInt 25)")]
    [InlineData(HuntUntilKind.Item, 5, 4, false, "held 4 of 5 of 1234")]
    [InlineData(HuntUntilKind.Item, 5, 5, true, "held 5 of 5 of 1234")]
    public void Each_end_is_met_by_its_own_read(HuntUntilKind kind, int n, int read, bool met, string evidence)
    {
        var until = new HuntUntil(kind, n, kind == HuntUntilKind.Item ? 1234u : null);
        var saved = new LeaseProgress(kind == HuntUntilKind.Kills ? read : 0, kind == HuntUntilKind.Minutes ? read : 0, T0, T0, null);
        var lease = Lease(until, saved);

        Assert.Equal(met, lease.Met(read, w => w == 1234u ? read : 0, out var said));
        Assert.Equal(evidence, said);
    }

    [Fact]
    public void A_tapers_hunt_wants_the_full_kit_until_she_fights_there_and_its_end_once_read_stays_met()
    {
        var log = new MemoryLog();
        var held = 10;
        var lease = Lease(new HuntUntil(HuntUntilKind.Tapers, 0));
        int Tapers(uint wcid) => wcid == FociComponents.PrismaticTaperWcid ? held : 0;

        Assert.True(lease.WantsFullTapers);
        Assert.False(lease.Met(1, Tapers, out var said)); // armed: she has not fought there, so a low count calls the fill, not the end
        Assert.Equal("held 10 Prismatic Tapers (the end: under 25 once she has fought there)", said);
        lease.TapersFilled();
        Assert.False(lease.WantsFullTapers);

        lease.Reached(log);
        held = 600;
        Assert.False(lease.Met(1, Tapers, out _));
        held = 24;
        Assert.True(lease.Met(1, Tapers, out said));
        Assert.Equal("held 24 Prismatic Tapers, under 25", said);
        held = 1500; // a trip home refilled her before the end was made
        Assert.True(lease.Met(1, Tapers, out said));
        Assert.Equal("held 24 Prismatic Tapers on its ground, under 25 (now 1500)", said);

        var on = Lease(new HuntUntil(HuntUntilKind.Tapers, 0));
        on.Reached(log);
        Assert.False(on.WantsFullTapers); // on its ground: the ruled line, though the fill was never served
        var restored = Lease(new HuntUntil(HuntUntilKind.Tapers, 0), new LeaseProgress(3, 60, T0, T0, null));
        Assert.Equal((LeasePhase.Armed, false), (restored.Phase, restored.WantsFullTapers)); // a restart after a kill there: she has fought there, so no second fill
        held = 10;
        Assert.True(restored.Met(1, Tapers, out _));
    }

    [Fact]
    public void A_tapers_end_read_on_its_ground_is_saved_so_a_restart_after_a_refill_still_ends_the_hunt()
    {
        var log = new MemoryLog();
        var held = 24;
        int Tapers(uint wcid) => wcid == FociComponents.PrismaticTaperWcid ? held : 0;
        var lease = Lease(new HuntUntil(HuntUntilKind.Tapers, 0));
        lease.Reached(log);
        lease.Kill(1, T0, log);
        var r = lease.Revision;

        Assert.True(lease.Met(1, Tapers, out _));
        Assert.Equal(r + 1, lease.Revision); // the low read is progress: the book saves it
        Assert.Equal(24, lease.Progress.TapersLow);

        held = 1500; // a trip home refilled her, then the client restarted before the end was made
        var restored = Lease(new HuntUntil(HuntUntilKind.Tapers, 0), lease.Progress);
        Assert.True(restored.Met(1, Tapers, out var said));
        Assert.Equal("held 24 Prismatic Tapers on its ground, under 25 (now 1500)", said);
        Assert.Null(Lease(new HuntUntil(HuntUntilKind.Tapers, 0)).Progress.TapersLow);
    }

    [Fact]
    public void A_saved_progress_carries_into_the_lease_and_is_written_back_in_whole_seconds()
    {
        var log = new MemoryLog();
        var armed = T0.AddHours(-2);
        var lease = Lease(saved: new LeaseProgress(7, 300, T0.AddHours(-1), armed, null));

        Assert.Equal(LeasePhase.Armed, lease.Phase);
        Assert.Equal(7, lease.Kills);
        Assert.Equal(300, lease.FightSeconds);
        Assert.Equal(T0.AddHours(-1), lease.FirstKillUtc);

        lease.Reached(log);
        lease.Fought(10.9);
        lease.Kill(1, T0, log);
        Assert.Equal(new LeaseProgress(8, 310, T0.AddHours(-1), armed, null), lease.Progress);
        Assert.Equal(new LeaseProgress(0, 0, null, T0, null), Lease().Progress);
    }

    [Fact]
    public void An_end_asked_is_kept_once_and_a_stop_drops_the_lease_at_once()
    {
        var log = new MemoryLog();
        var leases = new OrderLeases();
        Assert.Null(leases.Drop("cancelled:person-stopped", "no lease", log));

        var lease = Lease();
        leases.Arm(lease);
        Assert.Throws<InvalidOperationException>(() => leases.Arm(Lease()));

        var r = lease.Revision;
        lease.AskEnd("cancelled:at-lull", "a model's cancel");
        lease.AskEnd("expired", "its life ended");
        Assert.Equal("cancelled:at-lull", lease.EndAsked);
        Assert.Equal(r + 1, lease.Revision);
        Assert.Equal("cancelled:at-lull", lease.Progress.EndAsked);
        Assert.Equal(LeasePhase.Armed, lease.Phase);

        Assert.Same(lease, leases.Drop("cancelled:kill-switch", "the kill switch is on", log));
        Assert.Equal(LeasePhase.Ended, lease.Phase);
        Assert.Equal("cancelled:kill-switch", lease.Outcome);
        Assert.Null(leases.Steering);
        Assert.Null(leases.Drop("cancelled:person-stopped", "already ended", log));

        var next = Lease();
        leases.Arm(next);
        Assert.Same(next, leases.Current);
    }

    /// <summary>An ended lease's ground outlives the runner's clear, so a run on it after a stop moves back by the lease's rung change; she leaving it, or another lease armed, forgets it.</summary>
    [Fact]
    public void An_ended_leases_ground_outlives_the_clear_until_she_leaves_it_or_another_is_armed()
    {
        var log = new MemoryLog();
        var leases = new OrderLeases();
        Assert.Null(leases.EndedGround);

        var lease = Lease();
        leases.Arm(lease);
        Assert.Null(leases.EndedGround); // it steers
        leases.Drop("cancelled:person-stopped", "a person's /stop", log);
        Assert.Equal(Ground, leases.EndedGround);
        leases.Clear(); // the runner read its end
        Assert.Null(leases.Current);
        Assert.Equal(Ground, leases.EndedGround);

        leases.Left("another-ground");
        Assert.Equal(Ground, leases.EndedGround);
        leases.Left(Ground); // the rung change back is made
        Assert.Null(leases.EndedGround);

        var again = Lease();
        leases.Arm(again);
        again.End("done:hunt:" + Ground + ":kills", "kills 10 of 10", log);
        leases.Left(Ground); // the move back before the runner reads the end
        leases.Clear();
        Assert.Null(leases.EndedGround);

        var third = Lease();
        leases.Arm(third);
        leases.Drop("cancelled:kill-switch", "the kill switch is on", log);
        leases.Clear();
        leases.Arm(Lease());
        Assert.Null(leases.EndedGround); // a new lease forgets the old one's ground
    }

    [Fact]
    public void The_desk_names_the_progress_step_among_its_undecided_limits()
    {
        Assert.Contains("TODO(m7-lease-progress-s)", SteerLimits.Undecided(), StringComparison.Ordinal);
    }

    /// <summary>A log that keeps its messages.</summary>
    private sealed class MemoryLog : ILogSink
    {
        public List<string> Lines { get; } = [];

        public bool IsEnabled(LogSeverity severity) => true;

        public void Write(LogSeverity severity, string category, string message, ReadOnlySpan<LogField> fields) => Lines.Add(message);
    }
}
