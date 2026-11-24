using System.Numerics;
using Lifestone.Data.Physics;
using Lifestone.Data.Physics.Primitives;
using Lifestone.Data.Physics.Transitions;
using Lifestone.Data.Terrain;
using Lifestone.Data.World.Scenery;
using static Lifestone.Data.Tests.Physics.PhysicsTestKit;

namespace Lifestone.Data.Tests.Physics;

/// <summary>
/// The test-only switches of decision-table rows 8-24 (docs/physics.md §2), found or given a switch by the single-step
/// comparison with ACE (docs/session.md §198): each is retail by default and ACE's behaviour in <see cref="PhysicsCompat.Ace"/>,
/// and the four deviations that comparison found are pinned to retail here.
/// </summary>
public sealed class AceDeviationSwitchTests
{
    [Fact]
    public void Every_behaviour_switch_is_off_in_Retail_and_on_in_Ace()
    {
        var switches = typeof(PhysicsCompat).GetProperties().Where(p => p.PropertyType == typeof(bool) && p.Name != nameof(PhysicsCompat.IsRetail)).ToArray();
        Assert.Equal(21, switches.Length);
        foreach (var property in switches)
        {
            Assert.False((bool)property.GetValue(PhysicsCompat.Retail)!, property.Name);
            Assert.True((bool)property.GetValue(PhysicsCompat.Ace)!, property.Name);
        }
    }

    [Fact]
    public void Retail_validate_walkable_answers_OK_for_a_steep_plane_a_walking_sphere_has_sunk_into()
    {
        // OBJECTINFO::validate_walkable (11.4186 0x0050D010): the answer starts at 1 and becomes 3 only when the sphere is
        // raised. A walking object (OnWalkable, no step down) sunk into a plane steeper than FloorZ is neither raised nor
        // given the plane, so retail answers OK and the transition goes on to step down; ACE answers Adjusted.
        var steep = new Plane(Vector3.Normalize(new Vector3(0.8f, 0f, 0.6f)), 0f);
        var sphere = new PhysSphere(new Vector3(0f, 0f, 0.3f), 0.48f);
        Assert.True(steep.Normal.Z < PhysicsGlobals.FloorZ);

        var retail = Walking(PhysicsCompat.Retail);
        Assert.Equal(TransitionState.OK, retail.ObjectInfo.ValidateWalkable(sphere, steep, false, 0f, retail, 0x40400001));
        Assert.False(retail.CollisionInfo.ContactPlaneValid);

        var ace = Walking(PhysicsCompat.Retail with { ValidateWalkableAlwaysAdjustsBelow = true });
        Assert.Equal(TransitionState.Adjusted, ace.ObjectInfo.ValidateWalkable(sphere, steep, false, 0f, ace, 0x40400001));
        Assert.False(ace.CollisionInfo.ContactPlaneValid);

        // A walkable plane is risen onto under both.
        var floor = new Plane(Vector3.UnitZ, 0f);
        Assert.Equal(TransitionState.Adjusted, Walking(PhysicsCompat.Retail).ObjectInfo.ValidateWalkable(sphere, floor, false, 0f, Walking(PhysicsCompat.Retail), 0x40400001));
    }

    [Fact]
    public void Retail_point_in_poly2D_is_exact_for_terrain_where_ACEs_float_test_rounds_onto_the_diagonal()
    {
        // Landblock 0x203F, cell (5, 1): a body sliding along the cell's diagonal from (138.5, 42.5) reached
        // (138.72626, 42.72626), which as floats lies just on the second triangle's side of the diagonal. Retail's x87
        // edge test (CPolygon::point_in_poly2D, 11.4186 0x00538060) is exact for terrain corners and finds the second
        // triangle; ACE's float test (Polygon.cs:245) rounds the point onto the first.
        var coord = new LandblockCoord(0x20, 0x3F);
        var sampler = new TerrainSampler(TerrainOf(coord, (_, _) => 0), Heights(_ => 0f));
        var first = 2 * ((5 * 8) + 1);
        const float X = 138.72626f, Y = 42.72626f;
        Assert.False(sampler.PointInPolygon2D(first, X, Y));
        Assert.True(sampler.PointInPolygon2D(first + 1, X, Y));
        Assert.Equal(first + 1, sampler.FindTerrainPolygon(5, 1, X, Y));
        Assert.True(sampler.PointInPolygon2DFloat(first, X, Y));

        // Away from the diagonal both tests agree.
        Assert.True(sampler.PointInPolygon2D(first, 140f, 30f));
        Assert.True(sampler.PointInPolygon2DFloat(first, 140f, 30f));
        Assert.False(sampler.PointInPolygon2DFloat(first + 1, 140f, 30f));
    }

    [Fact]
    public void Retail_cell_array_empties_per_search_and_ACEs_keeps_its_cells_and_fills_holes_newest_first()
    {
        var retail = new CellArray();
        retail.Add(1, null);
        retail.Add(2, null);
        retail.AddedOutside = true;
        retail.Reset();
        Assert.Equal(0, retail.Count);
        Assert.False(retail.AddedOutside);

        // ACE (ObjCell.cs:337; .NET's Dictionary): a search clears only added_outside; a removed entry's slot is reused by
        // the next addition, so the new cell is met where the old one was.
        var ace = new CellArray { AceKeepsCells = true };
        ace.Add(1, null);
        ace.Add(2, null);
        ace.Add(3, null);
        ace.RemoveAt(1);
        ace.AddedOutside = true;
        ace.Reset();
        Assert.False(ace.AddedOutside);
        Assert.Equal(2, ace.Count);
        ace.Add(4, null);
        ace.Add(3, null);
        Assert.Equal([1u, 4u, 3u], Enumerable.Range(0, ace.Count).Select(ace.IdAt));
        Assert.False(ace.Contains(2));
        ace.Clear();
        Assert.Equal(0, ace.Count);
    }

    private static Transition Walking(PhysicsCompat compat)
    {
        var transition = new Transition(null, compat);
        transition.ObjectInfo.State = ObjectInfoState.Contact | ObjectInfoState.OnWalkable;
        return transition;
    }
}
