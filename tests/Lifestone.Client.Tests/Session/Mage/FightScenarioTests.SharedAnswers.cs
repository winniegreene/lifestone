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

    /// <summary>
    /// F-0166, the ground fight: a target outdoors whose shot is blocked and stays blocked. Off: the wall stay's step (one leg), nothing said. Report: the same, and one line names the shared answer. On: she steps to a clear
    /// spot, shoots again, steps once more (the bound is <c>Skirmish.ClearSpotTries</c>, 2), then the fight's own drop; no wall stay.
    /// </summary>
    [Theory]
    [InlineData(SharedFightAnswersMode.Off, 0, 0, 1)]
    [InlineData(SharedFightAnswersMode.Report, 1, 0, 1)]
    [InlineData(SharedFightAnswersMode.On, 0, 2, 0)]
    public void A_blocked_shot_outdoors_is_answered_by_the_mode(SharedFightAnswersMode mode, int reportLines, int clearSpotSteps, int wallStays)
    {
        var r = BeltRig(level: 5);
        r.R.Api.UseShots(new BlockedWithSpots(ScoutGuid));
        r.Add(ScoutGuid, BanderlingScout, BeltCell, 45, "Banderling Scout");
        var walk = new FakeWalk();
        var scenario = new FightScenario(r.Kit, r.Table, r.Buff, r.Fight, walk, r.R.H.Log, endSession: false, stages: FightStages.Mode) { SharedFightAnswers = () => mode };

        r.Run(scenario, maxSeconds: 40);

        Assert.DoesNotContain(ScoutGuid, r.CastTargets);
        Assert.Equal(reportLines, LinesWith(r, "shared fight answers (report): GroundFight fight"));
        Assert.Equal(clearSpotSteps, LinesWith(r, "clear spot: the shot at 0x80003001 (Banderling Scout) is blocked: step"));
        Assert.Equal(wallStays, LinesWith(r, "wall stay: wall hit 1 of 3"));
        if (mode == SharedFightAnswersMode.On)
        {
            Assert.Equal(1, LinesWith(r, "clear spot: 0x80003001 (Banderling Scout) has had 2 step(s) for a line and is still blocked: it is dropped"));
            Assert.Equal(2, walk.Spots.Count);
        }
    }
}
