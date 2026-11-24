using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Housing;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The villa chests' last views cross a restart through the autopilot's checkpoint (docs/session.md section 117), as her bank's book does. What this proves: the run's checkpoint writes what this session saw in a chest; a restart on
/// a new read model (a new session) reads it back into that session's memory as an earlier session's view, with the time it was seen, while the chest stays unseen this session; and its own next write keeps it.
/// </summary>
public sealed class AutopilotChestCarryTests(ITestOutputHelper output)
{
    private const uint Chest = 0x70389000; // housevilla1423's first chest (VillaFacts)

    [Fact]
    public void A_restart_reads_the_chests_last_views_back_as_an_earlier_sessions_and_writes_them_again()
    {
        var store = new MemoryCheckpointStore();
        var first = new ApWorld(Den, output);
        var mote = new ChestThing(0x80002000, 6353, "Pyreal Mote", 2);
        VillaChestMemory.For(first.Trip.Vendor.State).Saw(Chest, [mote], first.Now);
        var seenUtc = first.Trip.Vendor.H.R.Clock.Time.GetUtcNow();
        first.Run(first.Autopilot(new AutopilotOptions(), store), a => a.State == AutopilotState.Fight);
        Assert.Contains("\"chests\"", store.Json, StringComparison.Ordinal);

        var second = new ApWorld(Den, output);
        Assert.NotSame(first.Trip.Vendor.State, second.Trip.Vendor.State);
        second.Run(second.Autopilot(new AutopilotOptions(), store), a => a.State == AutopilotState.Fight);

        var memory = VillaChestMemory.For(second.Trip.Vendor.State);
        Assert.False(memory.Read(Chest)); // not opened this session: the rules still go and look
        var earlier = memory.Earlier(Chest);
        Assert.NotNull(earlier);
        Assert.Equal([mote], earlier.Things);
        Assert.Equal(seenUtc, earlier.SeenUtc);
        Assert.Contains(second.Lines, l => l.Contains("chests: carried from the checkpoint as an earlier session's views: 0x70389000 1 item(s)", StringComparison.Ordinal));

        var written = Assert.Single(AutopilotCheckpoint.ReadChests(store, second.Trip.Context().Character, second.Trip.Vendor.State.Self.Guid, out _) ?? []);
        Assert.Equal((Chest, seenUtc, 1), (written.Guid, written.LastSeenUtc, written.Items.Count)); // the restart's own writes keep it for the next one
    }
}
