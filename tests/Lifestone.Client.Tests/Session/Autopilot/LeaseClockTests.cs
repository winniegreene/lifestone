using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Scenarios;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.LeaseLadderTests;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The hunt lease's clock (docs/instructions.md section 3, the hunt row: on its ground key, from the first kill, the trial's clock): kills and seconds of fight frames count only on its ground; kills elsewhere and the time between
/// fights never count; its revision rises at each kill and at each <see cref="InstructionLimits.LeaseProgressStep"/> of fight time. The lease is armed by hand over the scripted world; the counts are test arguments.
/// </summary>
public sealed class LeaseClockTests(ITestOutputHelper output)
{
    [Fact]
    public void Kills_off_its_ground_never_count_and_it_stays_armed()
    {
        var c = Climb(output);
        c.Press();
        c.Run(x => x.FightsOn(Abode));
        var lease = new HuntLease("c1", Quarters, new HuntUntil(HuntUntilKind.Kills, 500), DateTimeOffset.UnixEpoch);
        c.Options.Leases.Arm(lease); // by hand, mid-fight: no take, so no cycle check moves her
        var fight = (IStoppableFight)c.Logic.Scenario!.CurrentRun!;
        var before = fight.Kills;

        c.Run(x => fight.Kills >= before + 5, frames: 2000);
        c.Print();

        Assert.True(fight.Kills >= before + 5, "the Abode's fight made kills");
        Assert.Equal((LeasePhase.Armed, 0, 0d, null), (lease.Phase, lease.Kills, lease.FightSeconds, lease.FirstKillUtc));
        Assert.Equal(lease.Warnings.Count, lease.Revision); // only a rung read's warnings moved it
    }

    [Fact]
    public void The_hud_counts_ordered_fight_time_only_after_the_first_kill()
    {
        var c = Climb(output);
        var lease = new HuntLease("timed", Abode, new HuntUntil(HuntUntilKind.Minutes, 5), DateTimeOffset.UnixEpoch);
        c.Options.Leases.Arm(lease);
        c.Press();
        c.Run(_ => lease.Phase == LeasePhase.On);
        Assert.Equal("The 5m hunt starts with the first kill.", c.Logic.Scenario!.HudNow.Why);
        c.Run(_ => lease.FightSeconds >= 3);
        Assert.Equal("4m 57s of fighting left on this hunt.", c.Logic.Scenario!.HudNow.Why);
    }

    [Fact]
    public void Time_between_fights_never_counts_and_the_revision_rises_at_each_kill_and_each_step_of_fight_time()
    {
        var c = Climb(output, o => o with { TripAfterKills = 6 }); // a supply trip forced after the sixth kill: a gap between two fights on its ground
        var lease = new HuntLease("c2", Abode, new HuntUntil(HuntUntilKind.Kills, 500), DateTimeOffset.UnixEpoch);
        c.Options.Leases.Arm(lease);
        var step = InstructionLimits.LeaseProgressStep.TotalSeconds;
        var (kills, seconds, revision) = (0, 0d, 0);
        var (tripFrames, biggest, stepRises) = (0, 0d, 0);
        AutopilotState? was = null;
        void Each(AutopilotMoveOnLoopTests.Climb x)
        {
            var grew = lease.FightSeconds - seconds;
            biggest = Math.Max(biggest, grew);
            if (was == AutopilotState.Trip)
            {
                tripFrames++;
                Assert.Equal(0d, grew); // a frame begun in the trip adds no fight time, its first fight frame after it neither
            }

            was = x.Logic.Scenario?.State;

            if (lease.Kills > kills)
            {
                Assert.True(lease.Revision > revision, "a kill raises the revision");
            }

            if (Math.Floor(lease.FightSeconds / step) > Math.Floor(seconds / step))
            {
                stepRises++;
                Assert.True(lease.Revision >= revision + (lease.Kills > kills ? 2 : 1), "a step of fight time raises the revision");
            }

            (kills, seconds, revision) = (lease.Kills, lease.FightSeconds, lease.Revision);
        }

        c.Press();
        c.Run(x => tripFrames > 0 && lease.FightSeconds > step + 1, frames: 8000, each: Each);
        c.Print();

        Assert.True(tripFrames > 0, "a trip came between two fights");
        Assert.True(stepRises >= 1, "a whole step of fight time was fought");
        Assert.Equal(LeasePhase.On, lease.Phase);
        Assert.NotNull(lease.FirstKillUtc);
        Assert.InRange(biggest, 0, 0.5); // no frame added more than its own quarter second: the trip's time and the gap before the next fight never counted
        Assert.Equal([Abode], c.Grounds);
    }
}
