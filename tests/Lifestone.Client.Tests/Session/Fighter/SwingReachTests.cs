using System.Numerics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Data.World;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.Session.Fighter;

/// <summary>From where the server swings (<see cref="SwingReach"/>): ACE's two distances, the line between them, and the place to walk to.</summary>
public sealed class SwingReachTests
{
    private const uint Target = SwingScriptRig.Target;
    private readonly SwingScriptRig _rig = new();

    [Theory]
    [InlineData(0.3f, true, "InReach")]
    [InlineData(0.3f, false, "InReach")] // this near ACE asks for no line
    [InlineData(0.59f, false, "InReach")]
    [InlineData(0.7f, false, "NoLine")]
    [InlineData(0.7f, true, "InReach")]
    [InlineData(3.99f, true, "InReach")]
    [InlineData(4.01f, true, "TooFar")]
    [InlineData(20f, false, "TooFar")]
    public void The_gap_between_the_bodies_and_the_line_decide(float gap, bool clear, string answer)
    {
        _rig.Step(Target, gap);
        _rig.LineClear = clear;
        var reading = SwingReach.Read(_rig, Target);
        Assert.Equal(answer, reading.Gap.ToString());
        Assert.Equal(gap, reading.Metres, 0.001f);
        Assert.Equal(gap, SwingReach.Metres(_rig, Target), 0.001f);
    }

    [Fact]
    public void A_target_a_storey_below_is_farther_than_it_looks_on_the_map()
    {
        // ACE adds the gap between the two heights to the distance: 1 m across and 5 m down.
        _rig.Put(Target, ReducerHarness.Position(0x860201AD, 10, 21, 25));
        Assert.Equal(SwingGap.TooFar, SwingReach.Read(_rig, Target).Gap);
    }

    [Fact]
    public void What_is_not_known_is_said_and_never_in_reach()
    {
        _rig.BodiesKnown = false;
        var reading = SwingReach.Read(_rig, Target);
        Assert.Equal((SwingGap.Unknown, true), (reading.Gap, float.IsNaN(reading.Metres)));
        Assert.StartsWith("TODO(swing-reach-unknown)", reading.Why, StringComparison.Ordinal);
        Assert.Null(SwingReach.StandFor(_rig, Target));

        _rig.BodiesKnown = true;
        Assert.Equal(SwingGap.Unknown, SwingReach.Read(_rig, 0x80009999).Gap);
    }

    [Fact]
    public void Ground_that_is_not_loaded_is_not_known_and_no_step()
    {
        _rig.GroundLoaded = false;
        var reading = SwingReach.Read(_rig, Target);
        Assert.Equal(SwingGap.Unknown, reading.Gap);
        Assert.Equal(3f, reading.Metres, 0.001f);
        Assert.StartsWith("TODO(swing-reach-unknown)", reading.Why, StringComparison.Ordinal);
        Assert.Null(SwingReach.StandFor(_rig, Target));
    }

    [Fact]
    public void The_place_to_walk_to_is_on_his_side_a_metre_inside_the_reach()
    {
        Assert.Equal(_rig.Me.Position, SwingReach.StandFor(_rig, Target)); // 3 m away: he may stay

        _rig.Step(Target, 12f);
        var stand = SwingReach.StandFor(_rig, Target)!.Value;
        Assert.Equal(0f, Vector3.Distance(new Vector3(10, 20 + 12f - SwingReach.StandMetres, 30), stand.Origin), 0.001f);
        _rig.Me.At = stand;
        Assert.True(SwingReach.Read(_rig, Target).InReach);
    }

    [Fact]
    public void A_wall_on_his_side_sends_him_round_the_target_to_the_nearest_clear_place()
    {
        // A wall runs east and west 1 m before the target, which stands at y 32.6; only its far side is open.
        const float wall = 31.6f;
        _rig.Step(Target, 12f);
        _rig.Passes = (from, to) => from.Y < wall == to.Y < wall;
        Assert.Equal(SwingGap.TooFar, SwingReach.Read(_rig, Target).Gap);
        var stand = SwingReach.StandFor(_rig, Target)!.Value;
        Assert.InRange(stand.Origin.Y, wall, 32.7f); // beside the target: the first heading whose line stays behind the wall
        _rig.Me.At = stand;
        Assert.True(SwingReach.Read(_rig, Target).InReach);

        _rig.Me.At = null;
        _rig.LineClear = false;
        Assert.Null(SwingReach.StandFor(_rig, Target));
    }

    [Theory]
    [InlineData(10f, 21.8f, 30f, "NoLine")] // half way
    [InlineData(10.59f, 21.8f, 30f, "NoLine")]
    [InlineData(10.61f, 21.8f, 30f, "InReach")] // the two bodies are 0.3 m wide each way
    [InlineData(10f, 20.3f, 30f, "NoLine")] // pressed against him, on the target's side
    [InlineData(10f, 19.3f, 30f, "InReach")] // behind him
    [InlineData(10f, 24.3f, 30f, "InReach")] // behind the target
    [InlineData(10.7f, 23.6f, 30f, "InReach")] // beside the target
    [InlineData(10f, 21.8f, 31.7f, "NoLine")] // its feet lower than his head
    [InlineData(10f, 21.8f, 31.9f, "InReach")] // on the floor above
    [InlineData(10f, 21.8f, 28.1f, "InReach")] // on the floor below
    public void Another_creature_blocks_the_line_where_his_body_would_touch_it(float x, float y, float z, string answer)
    {
        _rig.Stands(SwingScriptRig.Other, SwingScriptRig.OtherName, ReducerHarness.Position(0x860201AD, x, y, z));
        var reading = SwingReach.Read(_rig, Target);
        Assert.Equal(answer, reading.Gap.ToString());
        Assert.Equal(!reading.InReach, reading.Why.Contains($"'{SwingScriptRig.OtherName}' stands between", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(ItemTypeIds.Creature, 0x10u, PhysicsState.None, "NoLine")]
    [InlineData(ItemTypeIds.Creature, 0x10u, PhysicsState.Ethereal, "InReach")] // a pet
    [InlineData(ItemTypeIds.Creature, 0x18u, PhysicsState.None, "InReach")] // a player
    [InlineData(0x80u, 0x10u, PhysicsState.None, "InReach")] // a thing on the floor
    public void Only_what_stops_a_players_body_on_the_server_blocks_the_line(uint type, uint flags, PhysicsState state, string answer)
    {
        _rig.Stands(SwingScriptRig.Other, SwingScriptRig.OtherName, ReducerHarness.Position(0x860201AD, 10, 21.8f), type, flags, state);
        Assert.Equal(answer, SwingReach.Read(_rig, Target).Gap.ToString());
    }

    [Theory]
    [InlineData(0.5f, "InReach")]
    [InlineData(1f, "NoLine")]
    [InlineData(-1f, "NoLine")]
    public void A_step_no_body_makes_is_in_the_way_though_a_flight_passes_over_it(float step, string answer)
    {
        _rig.Floor = at => at.Y < 22 ? 30 : 30 + step;
        _rig.Put(Target, ReducerHarness.Position(0x860201AD, 10, 23.6f, 30 + step));
        Assert.Equal(answer, SwingReach.Read(_rig, Target).Gap.ToString());
    }

    [Theory]
    [InlineData(20f, 33f)] // right over him
    [InlineData(20.5f, 33f)]
    [InlineData(21f, 33f)]
    [InlineData(20f, 27.5f)] // right under him
    [InlineData(20.5f, 27.5f)]
    public void The_floor_between_two_storeys_is_in_the_way(float y, float z)
    {
        // The upper storey's floor is 0.2 m thick, and the one sphere of the sweep reaches from 0.6 to 1.2 m over his feet.
        var top = MathF.Max(z, 30f);
        _rig.Passes = (from, to) => MathF.Max(from.Z, to.Z) + 1.2f < top - 0.2f || MathF.Min(from.Z, to.Z) + 0.6f > top;
        _rig.Put(Target, ReducerHarness.Position(0x860201AD, 10, y, z));
        var reading = SwingReach.Read(_rig, Target);
        Assert.Equal((SwingGap.NoLine, true), (reading.Gap, reading.Metres < SwingReach.StickyMetres));
    }

    [Fact]
    public void The_place_to_walk_to_has_no_creature_on_its_line()
    {
        _rig.Stands(SwingScriptRig.Other, SwingScriptRig.OtherName, ReducerHarness.Position(0x860201AD, 10, 21.8f));
        var stand = SwingReach.StandFor(_rig, Target)!.Value;
        Assert.Equal(3.6f, Vector3.Distance(new Vector3(10, 23.6f, 30), stand.Origin), 0.001f);
        Assert.True(MathF.Abs(stand.Origin.X - 10) > 0.6f, $"{stand.Origin} has '{SwingScriptRig.OtherName}' on its line");
        _rig.Me.At = stand;
        Assert.True(SwingReach.Read(_rig, Target).InReach);
        Assert.Equal(stand, SwingReach.StandFor(_rig, Target));
    }

    [Fact]
    public void A_place_a_charge_got_stuck_at_is_not_named_again_until_the_target_moves()
    {
        var stuck = _rig.Me.Position;
        SwingReach.NoteStuck(_rig, Target);
        Assert.Contains("got stuck", SwingReach.Read(_rig, Target).Why, StringComparison.Ordinal);
        var stand = SwingReach.StandFor(_rig, Target)!.Value;
        Assert.NotEqual(stuck, stand);

        // The next line is blocked too: both places are kept.
        _rig.Me.At = stand;
        SwingReach.NoteStuck(_rig, Target);
        var next = SwingReach.StandFor(_rig, Target)!.Value;
        _rig.Me.At = next;
        Assert.True(SwingReach.Read(_rig, Target).InReach);
        Assert.All(new[] { stuck, stand }, s => Assert.True(Vector3.Distance(s.Origin, next.Origin) >= 2 * SwingScriptRig.BodyRadius));

        // Another target's line is free, and so is this one's when it stands elsewhere.
        _rig.Me.At = null;
        _rig.Place(SwingScriptRig.Other, SwingScriptRig.OtherName, 3f);
        Assert.True(SwingReach.Read(_rig, SwingScriptRig.Other).InReach);
        _rig.Step(Target, 2.1f);
        Assert.False(SwingReach.Read(_rig, Target).InReach);
        _rig.Step(Target, 1.9f);
        Assert.True(SwingReach.Read(_rig, Target).InReach);
    }

    /// <summary>A creature that ran round a corner drew the charge into a wall and then came back to him: this near the server swings and charges no more.</summary>
    [Fact]
    public void A_place_a_charge_got_stuck_at_is_no_bar_to_a_target_within_melee_distance()
    {
        _rig.Step(Target, 0.3f);
        SwingReach.NoteStuck(_rig, Target);
        Assert.True(SwingReach.Read(_rig, Target).InReach, SwingReach.Read(_rig, Target).Why);
    }

    [Fact]
    public void Out_of_doors_the_place_carries_the_cell_it_is_in()
    {
        // Two metres west of the landblock's east edge; the place to stand is over it.
        _rig.Me.At = new CellFrame(0xA9B50001, new(new Vector3(20, 10, 0), Quaternion.Identity));
        _rig.Put(Target, ReducerHarness.Position(0xA9B40039, 190, 10, 0));
        var stand = SwingReach.StandFor(_rig, Target)!.Value;
        Assert.Equal(LandDefs.IsOutdoorCell(stand.CellId), stand.IsOutdoor);
        Assert.InRange(stand.Origin.X, 0f, 192f);
        Assert.InRange(stand.Origin.Y, 0f, 192f);
        Assert.Equal(SwingReach.StandMetres + (2 * SwingScriptRig.BodyRadius), Offset(stand).Length(), 0.01f);

        Vector3 Offset(CellFrame at) => Lifestone.Data.Physics.PhysicsPositions.GetOffset(new CellFrame(0xA9B40039, new(new Vector3(190, 10, 0), Quaternion.Identity)), at);
    }
}
