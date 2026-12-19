using System.Numerics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Data.Animation;
using Lifestone.Data.World;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

public sealed partial class FightScenarioTests
{
    /// <summary>Every shot at <paramref name="blocked"/> is blocked; every spot round her has a clear line and its ground.</summary>
    private sealed class BlockedWithSpots(uint blocked) : IShotCheck
    {
        public ShotVerdict Check(IGameSessionView session, uint spellId, uint target) =>
            new(target == blocked ? ShotAnswer.Blocked : ShotAnswer.Clear, target == blocked ? "a ledge" : "open air");

        public IReachWorld? ReachWorld(IGameSessionView session) => new OpenWorld();

        public CellFrame? GroundAt(in CellFrame near, Vector2 offset) => new CellFrame(near.CellId, near.Frame with { Origin = near.Frame.Origin + new Vector3(offset, 0) });
    }

    private sealed class OpenWorld : IReachWorld
    {
        public ShotBody Player => default;

        public bool Clear(in CellFrame caster, in CellFrame target, uint wcid) => true;

        public bool Chases(in CellFrame from, in CellFrame to, uint wcid) => true;
    }

    [Fact]
    public void A_blocked_outdoor_shot_tries_two_clear_spots_before_dropping_the_target()
    {
        var r = BeltRig(level: 5);
        r.R.Api.UseShots(new BlockedWithSpots(ScoutGuid));
        r.Add(ScoutGuid, BanderlingScout, BeltCell, 45, "Banderling Scout");
        var walk = new FakeWalk();
        var scenario = new FightScenario(r.Kit, r.Table, r.Buff, r.Fight, walk, r.R.H.Log, endSession: false, stages: FightStages.Mode);

        r.Run(scenario, maxSeconds: 40);

        Assert.DoesNotContain(ScoutGuid, r.CastTargets);
        Assert.Equal(2, LinesWith(r, "clear spot: the shot at 0x80003001 (Banderling Scout) is blocked: step"));
        Assert.Equal(0, LinesWith(r, "wall stay: wall hit 1 of 3"));
        Assert.Equal(1, LinesWith(r, "clear spot: 0x80003001 (Banderling Scout) has had 2 step(s) for a line and is still blocked: it is dropped"));
        Assert.Equal(2, walk.Spots.Count);
    }
}
