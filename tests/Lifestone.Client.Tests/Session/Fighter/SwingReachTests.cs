using System.Numerics;
using Lifestone.Client.Session.Fighter;
using Lifestone.Data.World;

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
