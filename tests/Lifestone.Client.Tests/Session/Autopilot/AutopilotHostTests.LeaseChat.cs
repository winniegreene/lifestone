using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Commands;
using Lifestone.Client.Session.Autopilot.Instructions;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// What a running hunt says in chat (the runner's lease watch): a kill alone moves the entry and the order book silently; a line goes out at a phase change, a new or changed warning, an end asked, and at most once per
/// <see cref="InstructionLimits.LeaseProgressStep"/> of fight time. Each count is a placeholder.
/// </summary>
public sealed partial class AutopilotHostTests
{
    [Fact]
    public void A_running_hunt_saves_each_kill_silently_and_speaks_only_at_a_phase_change_a_warning_an_end_asked_or_a_step_of_fight_time()
    {
        var (w, dial) = LeaseRig();
        var log = w.Context().Log;
        var store = new MemoryCheckpointStore();
        var runner = LeaseRunner(dial, log, store);
        var chat = new List<string>();
        runner.Line += chat.Add;
        runner.Tick(); // her guid settles: the book is bound
        var g = HuntGround;
        var entry = runner.Submit($"hunt {g} kills 200", "desk", "h1", by: "director", kind: "hunt");
        var lease = Take(dial, runner, entry);
        Assert.Contains(chat, l => l.Contains("lease-armed:" + g, StringComparison.Ordinal));

        chat.Clear();
        lease.Reached(log);
        lease.Kill(1, dial.Utc, log);
        runner.Tick();
        Assert.Single(chat, l => l.Contains("lease-on:" + g, StringComparison.Ordinal)); // the phase change speaks

        chat.Clear();
        for (var k = 2; k <= 6; k++)
        {
            var version = runner.QueueVersion;
            lease.Kill(1, dial.Utc, log);
            dial.Now += 2; // past the book's coalesce
            runner.Tick();
            Assert.True(runner.QueueVersion > version, $"kill {k} did not move the queue's version (the book would not save it)");
            Assert.StartsWith($"kills {k} of 200", entry.Detail, StringComparison.Ordinal); // the entry reads the kill
        }

        Assert.Empty(chat); // five kills, no line
        runner.Tick();
        Assert.Equal(6, Assert.Single(Stored(store).Items).Lease!.Kills); // the book saved them

        lease.Fought(InstructionLimits.LeaseProgressStep.TotalSeconds / 2);
        lease.Kill(1, dial.Utc, log);
        runner.Tick();
        Assert.Empty(chat); // under a step of fight time: still silent

        lease.Fought(InstructionLimits.LeaseProgressStep.TotalSeconds);
        runner.Tick();
        Assert.Single(chat, l => l.Contains("kills 7 of 200", StringComparison.Ordinal)); // a step of fight time: one progress line

        chat.Clear();
        lease.Kill(1, dial.Utc, log);
        runner.Tick();
        Assert.Empty(chat); // the step's line was said: the next kill is silent again

        Assert.True(lease.Warn("level:out-of-band: a placeholder"));
        runner.Tick();
        Assert.Single(chat, l => l.Contains("warning level:out-of-band: a placeholder", StringComparison.Ordinal)); // a new warning speaks

        chat.Clear();
        Assert.True(lease.Warn("level:out-of-band: another placeholder"));
        runner.Tick();
        Assert.Single(chat, l => l.Contains("warning level:out-of-band: another placeholder", StringComparison.Ordinal)); // a changed one too

        chat.Clear();
        Assert.Equal(CommandRunner.AtLull, runner.CancelItem("h1", "director", owner: false));
        Assert.Single(chat, l => l.Contains("lease-ending:at-lull", StringComparison.Ordinal)); // the end asked speaks

        chat.Clear();
        lease.Kill(1, dial.Utc, log);
        runner.Tick();
        Assert.Empty(chat);
        Assert.StartsWith("kills 9 of 200", entry.Detail, StringComparison.Ordinal);

        lease.End("cancelled:at-lull", "cancelled by director: it ended at a lull", log);
        runner.Tick();
        Assert.Single(chat, l => l.Contains("cancelled: " + CommandRunner.AtLull, StringComparison.Ordinal)); // its end speaks, as every order's does
    }
}
