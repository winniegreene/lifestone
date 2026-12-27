using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Data.Animation;
using Lifestone.Data.World;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

public sealed partial class FightScenarioTests
{
    [Fact]
    public void Slide_respects_a_held_movement_key_even_when_the_mage_has_not_moved_yet()
    {
        var move = new ActionHarness().Api.Move;
        Assert.False(move.FreeToSlide);
        var (body, _) = J2bLieDownKit.Controller();
        move.Bind(body, runByDefault: true);
        Assert.True(move.FreeToSlide);
        body.HandleCommand(MotionCommands.WalkForward, true);
        Assert.False(move.FreeToSlide);
        body.HandleCommand(MotionCommands.WalkForward, false);
        Assert.True(move.FreeToSlide);
    }

    [Fact]
    public void Slide_checks_the_whole_volley_and_ignores_outgoing_and_high_bolts()
    {
        var incoming = new FightScenario.IncomingBolt(1, new(0, 7, 1.3f), new(0, -15, 0), 0.73f);
        var right = System.Numerics.Vector3.UnitX * 1.15f;
        Assert.InRange(incoming.ClosestTime, 0.46f, 0.47f);
        Assert.True(incoming.Intersects(default, 1.8f));
        Assert.False(incoming.Intersects(right, 1.8f));
        var neighbour = incoming with { Offset = incoming.Offset + right };
        Assert.True(neighbour.Intersects(right, 1.8f));
        Assert.False(neighbour.Intersects(-right, 1.8f));
        Assert.False((incoming with { Offset = new(0, 7, 4) }).Intersects(default, 1.8f));
        Assert.False((incoming with { Velocity = -incoming.Velocity }).Intersects(default, 1.8f));
        Assert.True((incoming with { Velocity = incoming.Velocity * 3 }).Intersects(right, 1.8f));
    }

    [Theory]
    [InlineData(true, 86, true)]
    [InlineData(false, 86, false)]
    [InlineData(true, 20, false)]
    public void CornerPull_only_finishes_a_nearly_dead_pursuer_after_self_defence_expires(bool fromCover, int damage, bool finish)
    {
        var r = CaveRig(HarmOneToFour, Unending() with { DefendForgetSeconds = 1 });
        r.CastSeconds = 2;
        var enemy = AddCrimsonback(r);
        r.HarmAmounts.Enqueue(damage);
        var walk = TorchWalk();
        var fight = ToTheFight(r, r.Scenario(walk));
        if (fromCover)
        {
            fight.ReachedCover([CrimsonGuid], r.View.State.Self.Position!.Value, r.Now);
        }

        SpellHit(r);
        for (var i = 0; i < 70 && !enemy.Dead && walk.Legs == 0; i++)
        {
            r.Frame(fight);
        }

        Assert.Equal(finish ? 1 : 0, LinesWith(r, "corner: finishing"));
        Assert.Equal(finish ? 2 : 1, LifeCasts(r));
        Assert.Equal(finish, enemy.Dead);
    }

    private static FightScenario.LostRoom? PreviousLoss(bool alone = false)
    {
        var r = new Rig(characterLevel: 90);
        var fight = ToTheFight(r, r.Scenario(new FakeWalk()));
        r.Add(TuskerGuid, TuskerSlave, Den, 26);
        if (!alone)
        {
            r.Add(TuskerGuid + 1, TuskerSlave, Den, 28);
        }

        return fight.RecordLostRoom(r.View);
    }

    [Fact]
    public void CornerPull_requires_a_group_and_expires_with_the_player_level_ground_and_time()
    {
        Assert.Null(PreviousLoss(alone: true));
        var loss = Assert.IsType<FightScenario.LostRoom>(PreviousLoss());
        Assert.True(loss.Applies(loss.Player, 90, loss.Ground, loss.Until - 1));
        Assert.False(loss.Applies(loss.Player + 1, 90, loss.Ground, 0));
        Assert.False(loss.Applies(loss.Player, 91, loss.Ground, 0));
        Assert.False(loss.Applies(loss.Player, 90, loss.Ground, loss.Until));
        Assert.False(loss.Applies(loss.Player, 90, loss.Ground with { Kind = GroundKind.Outdoor }, 0));
        Assert.False(loss.Applies(loss.Player, 90, loss.Ground with { Key = "elsewhere" }, 0));
        loss.Used = true;
        Assert.False(loss.Applies(loss.Player, 90, loss.Ground, 0));
    }

    [Fact]
    public void CornerPull_remembers_one_lost_room_through_the_ground_hold_and_rung_change_only_this_launch()
    {
        var loss = PreviousLoss()! with { Cell = FloorCell };
        var options = new AutopilotOptions();
        var now = 0.0;
        var holds = options.ApproachHolds;
        holds.Clock = () => now;
        holds.GiveUp(loss.Ground.Key, "lost race", kind: GroundFailure.FightRetreat);
        holds.RememberLostRoom(loss);
        var next = options with { };
        Assert.Null(new AutopilotOptions().ApproachHolds.RetryRoom());
        now = SetAsides.CycleSeconds - 1;
        Assert.NotNull(next.ApproachHolds.GivenUpOf(loss.Ground.Key));
        now += 121;
        Assert.Null(next.ApproachHolds.GivenUpOf(loss.Ground.Key));
        var carried = Assert.IsType<FightScenario.LostRoom>(next.ApproachHolds.RetryRoom());
        Assert.True(carried.Applies(loss.Player, loss.Level, loss.Ground, now));
        var (_, _, walk) = ApproachCorner(carried);
        Assert.Single(walk.Spots);
        Assert.Null(holds.RetryRoom());
        var unused = PreviousLoss()!;
        holds.RememberLostRoom(unused);
        now = unused.Until;
        Assert.Null(holds.RetryRoom());
    }

    private (Rig Rig, FightScenario Fight, FakeWalk Walk) ApproachCorner(FightScenario.LostRoom? loss, bool second = true,
        bool covered = true, bool refuse = false, bool crossed = false, bool keepHunting = false)
    {
        var r = new Rig(characterLevel: 90, fight: keepHunting ? Unending() : null);
        var enemies = crossed ? Den : FloorCell;
        var walk = new FakeWalk
        {
            TicksPerLeg = 1000,
            GoalCell = FloorCell,
            BlockedCell = covered ? enemies : 0,
            KeepBlockedCell = true,
            RefuseSpotLegs = refuse,
        };
        walk.ClearFromCells.Add(FloorCell);
        r.Add(TuskerGuid, TuskerSlave, FloorCell, 80);
        var fight = ToTheFight(r, r.Scenario(walk));
        fight.RetryRoom = loss;
        for (var i = 0; i < 20 && walk.Legs == 0; i++)
        {
            r.Frame(fight);
        }

        Assert.Equal(1, walk.Legs);
        for (var i = 0; i <= 7; i++)
        {
            MovePlayer(r, PlayerX - 2 * i);
            r.Frame(fight);
        }

        var h = r.R.H.R;
        h.Reducer.OnUpdatePosition(h.Context, ReducerHarness.Move(ActionHarness.Amy, 1, ++_playerStamp, 2, 1, cell: FloorCell, x: 84));
        r.Move(TuskerGuid, enemies, 25);
        if (second)
        {
            r.Add(TuskerGuid + (crossed ? 1u : 2u), TuskerSlave, enemies, 28, x: 84);
        }

        for (var i = 0; i < 6 && walk.Abandons == 0; i++)
        {
            r.Frame(fight);
        }

        return (r, fight, walk);
    }

    [Theory]
    [InlineData(false, true, true)]  // routine Tusker hunt
    [InlineData(true, false, true)]  // only one left
    [InlineData(true, true, false)]  // no cover
    public void CornerPull_leaves_the_normal_sight_pick_alone(bool overwhelmed, bool second, bool covered)
    {
        var loss = overwhelmed ? PreviousLoss()! with { Cell = FloorCell } : null;
        var (r, fight, walk) = ApproachCorner(loss, second, covered);
        for (var i = 0; i < 30 && r.CastTargets.Count == 0; i++)
        {
            r.Frame(fight);
        }

        Assert.Empty(walk.Spots);
        Assert.NotEmpty(r.CastTargets);
        Assert.Equal(1, fight.SightPicks);
    }

    [Theory]
    [InlineData(4, true)]
    [InlineData(12, false)]
    public void CornerPull_recognizes_known_pursuers_just_over_the_threshold(float moved, bool draw)
    {
        var loss = PreviousLoss()! with { Cell = FloorCell };
        var old = loss.Group[1];
        loss.Group[1] = old with { At = new(FloorCell, new(new(84 + moved, 28, 30), System.Numerics.Quaternion.Identity)) };
        var (_, _, walk) = ApproachCorner(loss, crossed: true);
        Assert.Equal(draw, walk.Spots.Count != 0);
    }

    [Fact]
    public void CornerPull_uses_the_trail_once_and_resumes_fire_when_a_pursuer_rounds_the_corner()
    {
        var loss = PreviousLoss()! with { Cell = FloorCell };
        var (r, fight, walk) = ApproachCorner(loss);
        var cover = Assert.Single(walk.Spots);
        Assert.Equal(Den, cover.CellId);
        Assert.True(loss.Used);
        Assert.Empty(r.CastTargets);
        MovePlayer(r, cover.Origin.X);
        walk.TicksPerLeg = 1;
        r.Frame(fight);
        r.Frame(fight);
        Assert.Empty(r.CastTargets);
        Assert.Equal(2, walk.Legs);
        r.Move(TuskerGuid + 2, Den, 26);
        for (var i = 0; i < 10 && r.CastTargets.Count == 0; i++)
        {
            r.Frame(fight);
        }

        Assert.Equal(TuskerGuid + 2, Assert.Single(r.CastTargets));
        Assert.Single(walk.Spots);
    }

    private sealed class CornerShots : IShotCheck
    {
        public bool Closed { get; set; }
        public float FirstVisibleFrom { get; init; } = 92;

        public ShotVerdict Check(IGameSessionView session, uint spellId, uint target) =>
            CheckFrom(session, spellId, target, session.State.Self.Position!.Value);

        public ShotVerdict CheckFrom(IGameSessionView session, uint spellId, uint target, in CellFrame caster) =>
            !Closed && caster.Origin.X <= (target == TuskerGuid + 2 ? FirstVisibleFrom : 88)
                ? new(ShotAnswer.Clear, "past the corner") : new(ShotAnswer.Blocked, "door frame");
    }

    [Fact]
    public void CornerPull_after_killing_a_pursuer_checks_the_edge_before_resuming_the_tour()
    {
        var (r, fight, walk) = ApproachCorner(PreviousLoss()! with { Cell = FloorCell }, keepHunting: true);
        r.R.Api.UseShots(new CornerShots { FirstVisibleFrom = 100 });
        MovePlayer(r, Assert.Single(walk.Spots).Origin.X);
        walk.TicksPerLeg = 1;
        for (var i = 0; i < 80 && walk.Spots.Count < 2; i++)
        {
            r.Frame(fight);
        }

        Assert.Contains(TuskerGuid + 2, r.CastTargets);
        Assert.Equal(2, walk.Spots.Count);
        Assert.Equal(88f, walk.Spots[1].Origin.X);
        MovePlayer(r, 88);
        for (var i = 0; i < 15 && !r.CastTargets.Contains(TuskerGuid); i++)
        {
            r.Frame(fight);
        }

        Assert.Contains(TuskerGuid, r.CastTargets);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CornerPull_steps_to_one_bolt_line_and_rechecks_it_before_casting(bool closed)
    {
        var (r, fight, walk) = ApproachCorner(PreviousLoss()! with { Cell = FloorCell });
        var shots = new CornerShots();
        r.R.Api.UseShots(shots);
        MovePlayer(r, Assert.Single(walk.Spots).Origin.X);
        walk.ClearFromCells.Add(Den); // The coarse sight check misses a door frame.
        walk.TicksPerLeg = 1;
        for (var i = 0; i < 10 && walk.Spots.Count == 1; i++)
        {
            r.Frame(fight);
        }

        Assert.Equal(2, walk.Spots.Count);
        Assert.Equal(92f, walk.Spots[1].Origin.X);
        Assert.Empty(r.CastTargets);
        shots.Closed = closed;
        MovePlayer(r, 92);
        for (var i = 0; i < 10 && r.CastTargets.Count == 0; i++)
        {
            r.Frame(fight);
        }

        if (closed)
        {
            Assert.Empty(r.CastTargets);
        }
        else
        {
            Assert.Equal(TuskerGuid + 2, Assert.Single(r.CastTargets));
        }

        Assert.Equal(0, fight.ShotTally.ShotsBlocked);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void CornerPull_gives_up_on_no_path_an_overlong_walk_or_an_empty_corner(bool refuse, bool arrives)
    {
        var (r, fight, walk) = ApproachCorner(PreviousLoss()! with { Cell = FloorCell }, refuse: refuse);
        if (arrives)
        {
            MovePlayer(r, Assert.Single(walk.Spots).Origin.X);
            walk.TicksPerLeg = 1;
        }

        for (var i = 0; i < 26 && r.CastTargets.Count == 0 && walk.Legs < 3; i++)
        {
            r.Frame(fight);
        }

        Assert.Null(fight.Failure);
        Assert.Equal(refuse ? 0 : 1, walk.Spots.Count);
        Assert.True(arrives ? walk.Legs >= 3 : r.CastTargets.Count > 0);
    }
}
