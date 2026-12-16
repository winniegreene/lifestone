using System.Diagnostics;
using System.Text.Json;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Commands;
using Lifestone.Client.Session.Autopilot.Steer;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The live picture of an ordered hunt (docs/instructions.md section 6): <c>queue.lease</c> from the runner's lease (<see cref="CommandRunner.Lease"/>), and <c>rung.reason</c> and <c>rung.displaced</c> from the run's last rung read
/// (<see cref="AutopilotScenario.RungReason"/>, <see cref="AutopilotScenario.RungDisplaced"/>). Over the climb rig with a runner over its dial; the lease is armed by the test. The ground and the counts are test arguments.
/// </summary>
public sealed class SteerPictureLeaseTests(ITestOutputHelper output)
{
    private const string Quarters = "tusker-quarters";

    private sealed class Rig
    {
        public Rig(ITestOutputHelper output)
        {
            Climb = new AutopilotMoveOnLoopTests.Climb(output, tripFirst: false, level: 39);
            Climb.Press();
            Climb.Run(c => c.Logic.Scenario?.Rung is not null);
            Orders = new CommandRunner(CommandRegistry.Default, new DialCommandTarget(Climb.Logic, () => Climb.World.Trip.View, _ => "pressed", _ => "stopped"), NullLogSink.Instance);
        }

        public AutopilotMoveOnLoopTests.Climb Climb { get; }

        public CommandRunner Orders { get; }

        public string Text() => SteerPicture.Status(new SteerStatusInput(Climb.World.Trip.View, Climb.Logic, DateTimeOffset.UnixEpoch, 1, "run-1", "test-build", true, 300, 0, null, null, Desk: new SteerDeskPicture(0, Orders, default, [], 0, [])));

        public JsonElement Status() => JsonDocument.Parse(Text()).RootElement.Clone();
    }

    [Fact]
    public void No_lease_writes_null_and_the_rung_carries_its_reason_and_what_a_steer_displaced()
    {
        var rig = new Rig(output);
        var status = rig.Status();

        Assert.Equal(JsonValueKind.Null, status.GetProperty("queue").GetProperty("lease").ValueKind);
        var rung = status.GetProperty("rung");
        var scenario = rig.Climb.Logic.Scenario!;
        Assert.Equal(scenario.Rung!.Key, rung.GetProperty("key").GetString());
        Assert.Equal(scenario.RungReason, rung.GetProperty("reason").GetString());
        Assert.Equal(scenario.RungDisplaced, rung.GetProperty("displaced").GetString());
        Assert.False(rung.GetProperty("held").GetBoolean());
    }

    [Fact]
    public void An_armed_lease_is_written_whole_and_follows_its_phase_counts_warnings_and_end()
    {
        var rig = new Rig(output);
        var leases = rig.Climb.Logic.Options.Leases;
        var lease = new HuntLease("g7.1", Quarters, new HuntUntil(HuntUntilKind.Item, 5, 1234), DateTimeOffset.UnixEpoch);
        leases.Arm(lease);

        var armed = rig.Status().GetProperty("queue").GetProperty("lease");
        Assert.Equal(("g7.1", Quarters, "armed", 0, 0L), (armed.GetProperty("id").GetString(), armed.GetProperty("ground").GetString(), armed.GetProperty("phase").GetString(), armed.GetProperty("kills").GetInt32(), armed.GetProperty("fight_s").GetInt64()));
        var until = armed.GetProperty("until");
        Assert.Equal(("item", 5, 1234u), (until.GetProperty("kind").GetString(), until.GetProperty("n").GetInt32(), until.GetProperty("wcid").GetUInt32()));
        Assert.Equal(JsonValueKind.Null, armed.GetProperty("first_kill_utc").ValueKind);
        Assert.Equal(JsonValueKind.Null, armed.GetProperty("end_asked").ValueKind);
        Assert.Equal(0, armed.GetProperty("warnings").GetArrayLength());
        Assert.Equal(rig.Climb.Logic.Scenario!.RungDisplaced is { } d && d.StartsWith(RungOwner.JobPrefix, StringComparison.Ordinal) ? d : null, armed.GetProperty("due").GetString());

        var log = NullLogSink.Instance;
        var first = DateTimeOffset.UnixEpoch.AddMinutes(8);
        lease.Reached(log);
        lease.Kill(3, first, log);
        lease.Fought(61.7);
        lease.Warn("gate-shut:abode: the abode gate's lines are read shut at the way out");
        lease.AskEnd("cancelled:at-lull", "a test's cancel");

        var on = rig.Status().GetProperty("queue").GetProperty("lease");
        Assert.Equal(("on", 3, 61L), (on.GetProperty("phase").GetString(), on.GetProperty("kills").GetInt32(), on.GetProperty("fight_s").GetInt64())); // whole seconds, floored, as the book saves them
        Assert.Equal(SteerJson.Utc(first), on.GetProperty("first_kill_utc").GetString());
        Assert.Equal("cancelled:at-lull", on.GetProperty("end_asked").GetString());
        Assert.Equal(["gate-shut:abode"], on.GetProperty("warnings").EnumerateArray().Select(e => e.GetString()));

        lease.End("cancelled:at-lull", "a test's cancel", log);
        Assert.Equal("ended", rig.Status().GetProperty("queue").GetProperty("lease").GetProperty("phase").GetString()); // until the runner clears it

        leases.Clear();
        Assert.Equal(JsonValueKind.Null, rig.Status().GetProperty("queue").GetProperty("lease").ValueKind);
    }

    [Fact]
    public void A_lease_of_an_order_that_asked_for_several_tries_writes_them_and_the_failed_ones_and_no_other_lease_does()
    {
        var rig = new Rig(output);
        var leases = rig.Climb.Logic.Options.Leases;
        var lease = new HuntLease("g7.3", Quarters, new HuntUntil(HuntUntilKind.Kills, 200), DateTimeOffset.UnixEpoch, null, 3);
        leases.Arm(lease);
        Assert.False(lease.TryFailed("fight-retreat", NullLogSink.Instance));

        var written = rig.Status().GetProperty("queue").GetProperty("lease");
        Assert.Equal((3, 1), (written.GetProperty("tries").GetInt32(), written.GetProperty("tries_failed").GetInt32()));

        leases.Clear();
        leases.Arm(new HuntLease("g7.4", Quarters, new HuntUntil(HuntUntilKind.Kills, 200), DateTimeOffset.UnixEpoch));
        var one = rig.Status().GetProperty("queue").GetProperty("lease");
        Assert.False(one.TryGetProperty("tries", out _)); // one try is every order's: a picture of an earlier build reads as before
        Assert.False(one.TryGetProperty("tries_failed", out _));
    }

    [Fact]
    public void A_kills_lease_writes_no_weenie()
    {
        var rig = new Rig(output);
        rig.Climb.Logic.Options.Leases.Arm(new HuntLease("g7.2", Quarters, new HuntUntil(HuntUntilKind.Kills, 200), DateTimeOffset.UnixEpoch));

        var until = rig.Status().GetProperty("queue").GetProperty("lease").GetProperty("until");

        Assert.Equal(("kills", 200, JsonValueKind.Null), (until.GetProperty("kind").GetString(), until.GetProperty("n").GetInt32(), until.GetProperty("wcid").ValueKind));

        var tapers = new Rig(output);
        tapers.Climb.Logic.Options.Leases.Arm(new HuntLease("g7.3", Quarters, new HuntUntil(HuntUntilKind.Tapers, 0), DateTimeOffset.UnixEpoch));
        until = tapers.Status().GetProperty("queue").GetProperty("lease").GetProperty("until");
        Assert.Equal(("tapers", JsonValueKind.Null, JsonValueKind.Null), (until.GetProperty("kind").GetString(), until.GetProperty("n").ValueKind, until.GetProperty("wcid").ValueKind)); // tapers takes no n
    }

    [Fact]
    [Trait("Tier", "Timing")] // a wall-clock measure of the live picture's build with a lease; a busy machine stretches it (rerun alone, then report the numbers)
    public void The_live_picture_with_a_lease_builds_within_the_desks_budget()
    {
        var rig = new Rig(output);
        var lease = new HuntLease("g7.1", Quarters, new HuntUntil(HuntUntilKind.Kills, 200), DateTimeOffset.UnixEpoch);
        rig.Climb.Logic.Options.Leases.Arm(lease);
        lease.Warn("gate:none: a test's reason");
        rig.Text();
        var times = new List<double>();
        for (var i = 0; i < 200; i++)
        {
            var started = Stopwatch.GetTimestamp();
            rig.Text();
            times.Add(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }

        times.Sort();
        var median = times[times.Count / 2];
        output.WriteLine($"status build with a lease: median {median:0.###} ms, worst {times[^1]:0.###} ms");
        Assert.True(median < 1.0, $"the median status build took {median:0.###} ms (design section 9: the desk inside about 4 ms)");
    }
}
