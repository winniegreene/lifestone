using Lifestone.Client.Session.Autopilot;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The host's two rung asks carry the process's ordered hunt (<see cref="AutopilotOptions.Leases"/>): while a lease steers, the start and the move-on restart build the run on its ground; once it ended, on her own rung's ground, as
/// before; the den's job asks none. Pure over the scripted world's view: nothing runs and nothing is drawn. The ground and the level are test arguments.
/// </summary>
public sealed class HostOrderedAskTests(ITestOutputHelper output)
{
    private const string Outskirts = "holtburg-outskirts";
    private const string Quarters = "tusker-quarters";
    private const int Level = 55;

    private ApWorld World()
    {
        var w = new ApWorld(Outskirts, output, atHome: true);
        w.Level(Level);
        return w;
    }

    private static AutopilotOptions LevelUp() => new() { Job = AutopilotJob.LevelUp, LadderQuests = false };

    private static HuntLease Lease() => new("g7.1", Quarters, new HuntUntil(HuntUntilKind.Kills, 10), DateTimeOffset.UnixEpoch);

    [Fact]
    public void While_a_lease_steers_the_start_and_the_move_on_build_the_run_on_its_ground_and_after_it_her_own()
    {
        var w = World();
        var options = LevelUp();
        var own = AutopilotHostLogic.StartGround(w.Trip.View, out _, null, options)?.Key;
        var ownMove = AutopilotHostLogic.MoveOnGround(w.Trip.View, "rung-moved:armory", out _)?.Key;
        Assert.NotEqual(Quarters, own);
        Assert.NotEqual(Quarters, ownMove);

        var lease = Lease();
        options.Leases.Arm(lease);

        Assert.Equal(Quarters, AutopilotHostLogic.StartGround(w.Trip.View, out _, w.Trip.Context().Log, options)?.Key);
        Assert.Equal(Quarters, AutopilotHostLogic.MoveOnGround(w.Trip.View, "rung-moved:armory", out _, w.Trip.Context().Log, leases: options.Leases)?.Key);
        Assert.Contains(w.Lines, l => l.StartsWith("ladder: rung: asked by start: ", StringComparison.Ordinal) && l.Contains($"ground={Quarters} reason=order-hunt:g7.1 ordered=g7.1@{Quarters}:steers displaced=", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.StartsWith("ladder: rung: asked by move-on: ", StringComparison.Ordinal) && l.Contains($"ground={Quarters} reason=order-hunt:g7.1 ordered=g7.1@{Quarters}:steers", StringComparison.Ordinal));

        lease.End("done:hunt:" + Quarters + ":kills", "kills 10 of 10", w.Trip.Context().Log);

        Assert.Null(options.Leases.Steering);
        Assert.Equal(own, AutopilotHostLogic.StartGround(w.Trip.View, out _, null, options)?.Key);
        Assert.Equal(ownMove, AutopilotHostLogic.MoveOnGround(w.Trip.View, "rung-moved:armory", out _, leases: options.Leases)?.Key);
    }

    [Fact]
    public void The_dens_job_asks_no_lease()
    {
        var w = World();
        var options = LevelUp() with { Job = AutopilotJob.Den };
        var own = AutopilotHostLogic.StartGround(w.Trip.View, out _, null, options)?.Key;
        options.Leases.Arm(Lease());

        Assert.Equal(own, AutopilotHostLogic.StartGround(w.Trip.View, out _, null, options)?.Key);
    }
}
