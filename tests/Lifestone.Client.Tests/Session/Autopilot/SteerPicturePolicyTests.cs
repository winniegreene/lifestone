using System.Diagnostics;
using System.Text.Json;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Commands;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.Quartermaster;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The live picture of the pins and keeps (docs/instructions.md section 4, "Pins and keeps"): <c>queue.policy</c> from the runner's policy (<see cref="CommandRunner.PolicyStore"/>) with <c>read_revision</c> from the run
/// (<see cref="AutopilotScenario.PolicyRead"/>), and the gear sheet's <c>worn[].pinned</c>. Over the climb rig with a runner over its dial; the pins and keeps are stored by the test. Every guid, weenie and count is a test argument.
/// </summary>
public sealed class SteerPicturePolicyTests(ITestOutputHelper output)
{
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

        public OrderPolicy Policy => Climb.Logic.Options.Policy;

        public string Text() => SteerPicture.Status(new SteerStatusInput(Climb.World.Trip.View, Climb.Logic, DateTimeOffset.UnixEpoch, 1, "run-1", "test-build", true, 300, 0, null, null, Desk: new SteerDeskPicture(0, Orders, default, [], 0, [])));

        public JsonElement Status() => JsonDocument.Parse(Text()).RootElement.Clone();

        public JsonElement Gear() => JsonDocument.Parse(SteerPicture.Sheet("gear", Climb.World.Trip.View, null, new SteerSheetArgs(Orders))).RootElement.Clone();
    }

    [Fact]
    public void The_workshop_reports_both_workmanship_ranges_separately()
    {
        var rig = new Rig(output);
        var goals = SalvageGoals.For(rig.Climb.World.Trip.View.State);
        goals.State(SalvageMode.On, new Dictionary<uint, SalvageWant> { [64] = new(8, 16, 6) });
        var rows = rig.Status().GetProperty("workshop").GetProperty("materials").EnumerateArray().ToArray();
        Assert.Equal(["Steel WM8+", "Steel WM4–7"], rows.Select(r => r.GetProperty("name").GetString()));
        Assert.Equal([16, 6], rows.Select(r => r.GetProperty("target").GetInt32()));
        Assert.Equal([8, 4], rows.Select(r => r.GetProperty("min_workmanship").GetInt32()));
    }

    [Fact]
    public void The_workshop_shows_the_live_material_goals_and_no_invented_companion()
    {
        var rig = new Rig(output);
        var goals = SalvageGoals.For(rig.Climb.World.Trip.View.State);
        var steel = SalvageMaterials.ByName("steel")!;
        goals.State(SalvageMode.On, new Dictionary<uint, SalvageWant> { [steel.Id] = new(8, 16) });
        var workshop = rig.Status().GetProperty("workshop");
        Assert.Equal("on", workshop.GetProperty("mode").GetString());
        Assert.False(workshop.GetProperty("paired").GetBoolean());
        Assert.Equal(JsonValueKind.Null, workshop.GetProperty("wren").ValueKind);
        var row = Assert.Single(workshop.GetProperty("materials").EnumerateArray());
        Assert.Equal("Steel", row.GetProperty("name").GetString());
        Assert.Equal(8, row.GetProperty("min_workmanship").GetInt32());
        Assert.Equal(16, row.GetProperty("target").GetInt32());
        Assert.Equal(0, row.GetProperty("salvaged").GetInt32());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("wren").ValueKind);
    }

    [Fact]
    public void No_pin_or_keep_writes_null_and_no_worn_piece_reads_pinned()
    {
        var rig = new Rig(output);
        Assert.Equal(JsonValueKind.Null, rig.Status().GetProperty("queue").GetProperty("policy").ValueKind);
        var worn = rig.Gear().GetProperty("worn");
        Assert.NotEqual(0, worn.GetArrayLength());
        Assert.All(worn.EnumerateArray(), w => Assert.False(w.GetProperty("pinned").GetBoolean()));
    }

    [Fact]
    public void Standing_pins_and_keeps_are_written_whole_with_their_names_what_she_wears_and_holds_and_the_runs_read()
    {
        var rig = new Rig(output);
        var state = rig.Climb.World.Trip.View.State;
        var worn = state.Self.Inventory.Equipped.First().Guid;
        var ring = rig.Climb.World.Trip.Own("Test Ring", 9_001, 0x8, 10);
        rig.Climb.World.Trip.Vendor.Tick();
        var utc = DateTimeOffset.UnixEpoch;
        rig.Policy.Pin(worn, "o1", utc);
        rig.Policy.Pin(ring, "chat-2", utc);
        rig.Policy.Pin(0x80FFFFFF, "o3", utc); // pinned, then no longer held
        rig.Policy.Keep(9_001, 4, "g.1", utc);
        rig.Policy.Keep(9_001, 2, "o2", utc);

        var policy = rig.Status().GetProperty("queue").GetProperty("policy");
        Assert.Equal(rig.Policy.Revision, policy.GetProperty("revision").GetInt64());
        Assert.Equal(rig.Climb.Logic.Scenario!.PolicyRead, policy.GetProperty("read_revision").GetInt64()); // the run's last read: a pin is in force once it reaches the revision
        var pins = policy.GetProperty("pins").EnumerateArray().Select(p => (p.GetProperty("guid").GetString(), p.GetProperty("name").GetString(), p.GetProperty("worn").GetBoolean(), string.Join(",", p.GetProperty("by").EnumerateArray().Select(b => b.GetString())))).ToList();
        Assert.True(state.Objects.TryGet(worn, out var piece));
        Assert.Equal([(SteerJson.Guid(worn), piece!.Name, true, "o1"), (SteerJson.Guid(ring), "Test Ring", false, "chat-2"), ("0x80FFFFFF", null, false, "o3")], pins);
        var keep = Assert.Single(policy.GetProperty("keeps").EnumerateArray());
        Assert.Equal((9_001u, 4, 1), (keep.GetProperty("wcid").GetUInt32(), keep.GetProperty("have").GetInt32(), keep.GetProperty("held").GetInt32()));
        Assert.Equal(["g.1", "o2"], keep.GetProperty("by").EnumerateArray().Select(b => b.GetString()));

        var gear = rig.Gear().GetProperty("worn").EnumerateArray().ToList();
        Assert.True(gear.Single(w => w.GetProperty("guid").GetString() == SteerJson.Guid(worn)).GetProperty("pinned").GetBoolean());
        Assert.All(gear.Where(w => w.GetProperty("guid").GetString() != SteerJson.Guid(worn)), w => Assert.False(w.GetProperty("pinned").GetBoolean()));
    }

    /// <summary>
    /// Pin lifetimes (section 16, "2026-11-26, pin lifetimes"): each pin writes <c>until</c> and <c>ends_in</c>, null for forever; a level from her live level (the rig's 39); seconds from the picture's time; both when its claims
    /// differ. The gear sheet's worn row writes the same <c>until</c>.
    /// </summary>
    [Fact]
    public void Each_pins_lifetime_and_what_is_left_of_it_are_written_and_the_gear_sheet_names_a_worn_pins()
    {
        var rig = new Rig(output);
        var worn = rig.Climb.World.Trip.View.State.Self.Inventory.Equipped.First().Guid;
        var utc = DateTimeOffset.UnixEpoch; // the picture's time (Rig.Text)
        rig.Policy.Pin(worn, "o1", utc, PinUntil.AtLevel(45));
        rig.Policy.Pin(0x80F00001, "o2", utc, PinUntil.At(utc.AddSeconds(3600.4)));
        rig.Policy.Pin(0x80F00002, "o3", utc, PinUntil.AtLevel(41));
        rig.Policy.Pin(0x80F00002, "o4", utc, PinUntil.At(utc.AddHours(2)));
        rig.Policy.Pin(0x80F00003, "o5", utc, PinUntil.AtLevel(50));
        rig.Policy.Pin(0x80F00003, "o6", utc); // a forever claim: forever

        var pins = rig.Status().GetProperty("queue").GetProperty("policy").GetProperty("pins").EnumerateArray().Select(p => (p.GetProperty("until").GetRawText(), p.GetProperty("ends_in").GetRawText())).ToList();
        Assert.Equal(
            [
                ("""{"level":45}""", """{"levels":6}"""),
                ($$"""{"utc":"{{SteerJson.Utc(utc.AddSeconds(3600.4))}}"}""", """{"seconds":3601}"""),
                ($$"""{"level":41,"utc":"{{SteerJson.Utc(utc.AddHours(2))}}"}""", """{"levels":2,"seconds":7200}"""),
                ("null", "null"),
            ],
            pins);

        var gear = rig.Gear().GetProperty("worn").EnumerateArray().ToList();
        var row = gear.Single(w => w.GetProperty("guid").GetString() == SteerJson.Guid(worn));
        Assert.Equal((true, """{"level":45}"""), (row.GetProperty("pinned").GetBoolean(), row.GetProperty("until").GetRawText()));
        Assert.All(gear.Where(w => w.GetProperty("guid").GetString() != SteerJson.Guid(worn)), w => Assert.Equal(JsonValueKind.Null, w.GetProperty("until").ValueKind));
    }

    /// <summary>The discard list (section 4, "The discard list") is <c>queue.policy.discards</c>, beside the pins and keeps: each piece's guid, name, claimants and time; a list alone writes the policy, with empty pins and keeps.</summary>
    [Fact]
    public void A_standing_discard_list_is_written_beside_the_pins_and_keeps()
    {
        var rig = new Rig(output);
        var utc = new DateTimeOffset(2026, 11, 24, 10, 0, 0, TimeSpan.Zero);
        rig.Policy.Discard(0x80003001, "Rusted Sword", "o5.1", utc);
        rig.Policy.Discard(0x80003001, "Rusted Sword", "chat-7", utc);

        var policy = rig.Status().GetProperty("queue").GetProperty("policy");
        Assert.Equal((0, 0), (policy.GetProperty("pins").GetArrayLength(), policy.GetProperty("keeps").GetArrayLength()));
        var discard = Assert.Single(policy.GetProperty("discards").EnumerateArray());
        Assert.Equal(("0x80003001", "Rusted Sword", SteerJson.Utc(utc)), (discard.GetProperty("guid").GetString(), discard.GetProperty("name").GetString(), discard.GetProperty("utc").GetString()));
        Assert.Equal(["o5.1", "chat-7"], discard.GetProperty("by").EnumerateArray().Select(b => b.GetString()));

        rig.Policy.Strike(0x80003001);
        Assert.Equal(JsonValueKind.Null, rig.Status().GetProperty("queue").GetProperty("policy").ValueKind); // none stands: null
    }

    [Fact]
    [Trait("Tier", "Timing")] // a wall-clock measure of the live picture's build; a busy machine stretches it (rerun alone, then report the numbers)
    public void The_live_picture_with_a_full_policy_builds_within_the_desks_budget()
    {
        var rig = new Rig(output);
        var utc = DateTimeOffset.UnixEpoch;
        for (uint i = 1; i <= InstructionLimits.PolicyCap; i++)
        {
            rig.Policy.Pin(0x80F00000 + i, "o1", utc);
            rig.Policy.Keep(9_000 + i, 1, "o1", utc);
        }

        var times = new List<double>();
        for (var i = 0; i < 200; i++)
        {
            var started = Stopwatch.GetTimestamp();
            _ = rig.Text();
            times.Add(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }

        times.Sort();
        var median = times[times.Count / 2];
        output.WriteLine($"status build with {InstructionLimits.PolicyCap} pins and keeps: median {median:0.###} ms, worst {times[^1]:0.###} ms");
        Assert.True(median < 1.0, $"the median status build took {median:0.###} ms (design section 9: the desk inside about 4 ms; the picture's own budget in SteerDeskTests, 1 ms)");
    }
}
