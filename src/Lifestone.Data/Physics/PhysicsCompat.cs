namespace Lifestone.Data.Physics;

/// <summary>
/// The switches that restore ACE's physics where ACE (ACEmulator/ACE @95ef426d, <c>Source/ACE.Server/Physics/</c>)
/// deviates from the retail client: one per row of the decision table in docs/physics.md §2. Lifestone runs
/// <see cref="Retail"/>; <see cref="Ace"/> exists only so tests can reproduce ACE's results (the ACE oracle, PH-O, is
/// deferred).
/// </summary>
/// <remarks>
/// <para><b>Test-only.</b> No command-line option sets these and no product code builds anything but
/// <see cref="Retail"/>; a test that wants ACE's behaviour passes <see cref="Ace"/> (or a copy with one switch changed)
/// to the physics type it tests.</para>
/// <para>Rows 4 and 5 (the constraint and interpolation offsets) are physics decisions applied by the avatars track's
/// position managers (m2-plan AV6), which read the same instance.</para>
/// </remarks>
public sealed record PhysicsCompat
{
    /// <summary>Retail behaviour everywhere: the default.</summary>
    public static PhysicsCompat Retail { get; } = new();

    /// <summary>ACE's behaviour for every row of the decision table.</summary>
    public static PhysicsCompat Ace { get; } = new()
    {
        MaxQuantum = 0.1,
        CheckWalkableOverwritesPathBackup = true,
        MaxTransitionSteps = 1000,
        ConstraintOffsetAssigned = true,
        InterpolationOffsetDiscarded = true,
        AddCellBlockSameLandblockOnly = true,
        PositionEventInterval = 1.875,
        SlideSphereGivesUpWithOk = true,
        CylStepDownLeavesContactCellUnset = true,
        CylSecondSphereSlidesWithFirstDisplacement = true,
        CheckWalkableStopsAtFirstOutsideEdge = true,
        PlacementPolyNegatesOnce = true,
        CollisionNormalsStoredAsGiven = true,
        StepUpSlideKeepsStepUp = true,
        EdgeSlideSlidesBeforeRestore = true,
        PlacementInsertKeepsHitPolygon = true,
        BspCentreOnPlaneGoesNegative = true,
        CheckWalkablesHalvesCopy = true,
        OutsideCellSearchAce = true,
        PlacementSpiralUsesMathPi = true,
        TransitionCellsKeepToVisible = true,
        ValidateWalkableAlwaysAdjustsBelow = true,
        PointInPoly2DInFloat = true,
        ObjectCollisionsNewestFirst = true,
    };

    /// <summary>
    /// Row 1: the largest physics step in seconds. Retail 0.2 (<c>MAX_QUANTUM</c>, set to 1/5 by CPhysicsObj.obj's static
    /// initialiser at 11.4186 0x006FBC80 and used by <c>CPhysicsObj::update_object</c>, 11.4186 0x00515D10, 11.6096
    /// 0x00516810), with the 30 Hz gate of <c>CPhysics::UseTime</c> (owner decision D21). ACE 0.1
    /// (PhysicsGlobals.cs:41).
    /// </summary>
    public double MaxQuantum { get; init; } = PhysicsGlobals.MaxQuantum;

    /// <summary>
    /// Row 2: true makes <c>check_walkable</c> save the check position into the path's own backup slot, overwriting it,
    /// as ACE does (Transition.cs:211). Retail <c>CTransition::check_walkable</c> (11.4186 0x0050AFF0, 11.6096
    /// 0x0050BAC0) keeps its copy in a local, so a caller's saved backup survives.
    /// </summary>
    public bool CheckWalkableOverwritesPathBackup { get; init; }

    /// <summary>
    /// Row 3: the most steps a transition may take, or null for none. Retail
    /// <c>CTransition::find_transitional_position</c> (11.4186 0x0050BDF0, 11.6096 0x0050C8C0) has no cap; ACE refuses
    /// a transition of more than 1,000 steps (Transition.cs:506).
    /// </summary>
    public int? MaxTransitionSteps { get; init; }

    /// <summary>
    /// Row 4: true assigns the constraint offset instead of adding to it, as ACE does (ConstraintManager.cs:76). Retail
    /// <c>ConstraintManager::adjust_offset</c> (11.4186 0x00556180, 11.6096 0x00556DA0) accumulates the length of every
    /// offset. Applied by the avatars track's ConstraintManager.
    /// </summary>
    public bool ConstraintOffsetAssigned { get; init; }

    /// <summary>
    /// Row 5: true discards the clamped interpolation offset, as ACE does (it assigns a local, InterpolationManager.cs:253).
    /// Retail <c>InterpolationManager::adjust_offset</c> (11.4186 0x00555D30, 11.6096 0x00556950) writes it into the
    /// caller's offset. Applied by the avatars track's InterpolationManager.
    /// </summary>
    public bool InterpolationOffsetDiscarded { get; init; }

    /// <summary>
    /// Row 6: true limits <c>add_cell_block</c> to the landblock of the object's cell, as ACE does (LandCell.cs:197).
    /// Retail <c>CLandCell::add_cell_block</c> (11.4186 0x005331D0, 11.6096 0x00533F10) adds every outdoor cell of the
    /// block range on the map, across landblock edges.
    /// </summary>
    public bool AddCellBlockSameLandblockOnly { get; init; }

    /// <summary>
    /// Row 7: seconds between periodic AutonomousPosition events. Retail 1.0 (<c>time_between_position_events</c>, set by
    /// the <c>CommandInterpreter</c> constructor, 11.4186 0x006B3E40, 11.6096 0x006B4D80, and read by
    /// <c>ShouldSendPositionEvent</c>, 11.4186 0x006B45E0, 11.6096 0x006B5520). ACE 1.875 (CommandInterpreter.cs:32).
    /// </summary>
    public double PositionEventInterval { get; init; } = 1.0;

    // Rows 8 onward: the fixes of docs/third-party/physics.md, "ACE deviations", that a single step of a walking body
    // reaches (session §, "Retail collision vs ACE"). Each is named after its row there; true is ACE's behaviour.

    /// <summary>
    /// Row 8 (deviation 3): true makes the last branch of the four-argument <c>slide_sphere</c> (nothing can slide, the
    /// obstacle faces against the contact plane) answer OK, as ACE does (Sphere.cs:603). Retail <c>CSphere::slide_sphere</c>
    /// (11.4186 0x00537440, 11.6096 0x00538180) answers 2, collided.
    /// </summary>
    public bool SlideSphereGivesUpWithOk { get; init; }

    /// <summary>
    /// Row 9 (deviation 5): true leaves the contact plane's cell as it was when a step down lands on a cylinder's top, as
    /// ACE does (CylSphere.cs:418). Retail <c>CCylSphere::step_sphere_down</c> (11.4186 0x0053A9B0, 11.6096 0x0053B710)
    /// records the check position's cell.
    /// </summary>
    public bool CylStepDownLeavesContactCellUnset { get; init; }

    /// <summary>
    /// Row 10 (deviation 6): true slides an object's second sphere off a cylinder with the first sphere's displacement, as
    /// ACE does (CylSphere.cs:279). Retail <c>CCylSphere::intersects_sphere</c> (11.4186 0x0053B440, 11.6096 0x0053C1A0)
    /// passes the second sphere's own.
    /// </summary>
    public bool CylSecondSphereSlidesWithFirstDisplacement { get; init; }

    /// <summary>
    /// Row 11 (deviation 7): true makes <c>check_walkable</c> refuse a polygon whose normal points away from up and stop at
    /// the first edge the centre is outside of beyond its ends, as ACE does (Polygon.cs:136, 165). Retail
    /// <c>CPolygon::check_walkable</c> (11.4186 0x00538E60, 11.6096 0x00539BA0) refuses only an absolute dot below the
    /// epsilon and keeps testing the corners.
    /// </summary>
    public bool CheckWalkableStopsAtFirstOutsideEdge { get; init; }

    /// <summary>
    /// Row 12 (deviation 8): true negates the push radius once for a solid centre or a centre at or behind the plane, as
    /// ACE does (Polygon.cs:119). Retail <c>CPolygon::adjust_to_placement_poly</c> (11.4186 0x00538CE0, 11.6096 0x00539A20)
    /// negates for each, so both together cancel.
    /// </summary>
    public bool PlacementPolyNegatesOnce { get; init; }

    /// <summary>
    /// Row 13 (deviation 13): true stores the collision normal as given and the sliding normal's horizontal part
    /// unnormalised (zero only when the whole vector is short), as ACE does (CollisionInfo.cs:53, 61). Retail
    /// <c>COLLISIONINFO::set_collision_normal</c> and <c>set_sliding_normal</c> (11.4186 0x0050A000, 0x0050A060; 11.6096
    /// 0x0050AAD0, 0x0050AB30) store them normalised.
    /// </summary>
    public bool CollisionNormalsStoredAsGiven { get; init; }

    /// <summary>
    /// Row 14 (deviation 14): true leaves <c>step_up</c> set when a refused step up becomes a slide, as ACE does
    /// (SpherePath.cs:309). Retail <c>SPHEREPATH::step_up_slide</c> (11.4186 0x0050C3B0, 11.6096 0x0050CE80) clears it.
    /// </summary>
    public bool StepUpSlideKeepsStepUp { get; init; }

    /// <summary>
    /// Row 15 (deviation 15): true cliff-slides or precipice-slides before the check position is restored, so the restore
    /// discards the slide and keeps only its normal and answer, as ACE does (Transition.cs:278, 284). Retail
    /// <c>CTransition::edge_slide</c> (11.4186 0x0050B3D0, 11.6096 0x0050BEA0) restores first, then slides.
    /// </summary>
    public bool EdgeSlideSlidesBeforeRestore { get; init; }

    /// <summary>
    /// Row 16 (deviation 18): true keeps the hit polygon and the doubled radius after a placement push, as ACE does
    /// (BSPTree.cs:267). Retail <c>BSPTREE::placement_insert</c> (11.4186 0x00539960, 11.6096 0x0053A6C0) resets both.
    /// </summary>
    public bool PlacementInsertKeepsHitPolygon { get; init; }

    /// <summary>
    /// Row 17 (deviation 19): true sends a sphere centred exactly on a splitting plane to the negative side first in the
    /// placement test, as ACE does (BSPNode.cs:309). Retail <c>BSPNODE::sphere_intersects_solid_poly</c> (11.4186
    /// 0x0053CD50, 11.6096 0x0053DAB0) goes negative first only for a centre strictly behind.
    /// </summary>
    public bool BspCentreOnPlaneGoesNegative { get; init; }

    /// <summary>
    /// Row 18 (deviation 21): true halves a copy of the stored walkable sphere, as ACE does (SpherePath.cs:213). Retail
    /// <c>SPHEREPATH::check_walkables</c> (11.4186 0x0050C3E0, 11.6096 0x0050CEB0) halves the stored sphere in place, so
    /// each call halves it again.
    /// </summary>
    public bool CheckWalkablesHalvesCopy { get; init; }

    /// <summary>
    /// Row 19 (deviation 23): true runs the sphere cell search as ACE does: the outside cells are never marked added
    /// (LandCell.cs:84), an outdoor cell whose landblock is not attached is dropped (LandCell.cs:217), and a new search
    /// empties neither the array's cells nor the ones it already holds (ObjCell.cs:337), so the cells of earlier
    /// searches of the same transition stay in it. Retail <c>CLandCell::add_all_outside_cells</c> (11.4186 0x00533630,
    /// 11.6096 0x00534370) marks them, <c>CLandCell::add_outside_cell</c> (0x00532EC0, 0x00533C00) keeps the id, and
    /// <c>CObjCell::find_cell_list</c> (0x0052B4E0, 0x0052C0F0) empties the array.
    /// </summary>
    public bool OutsideCellSearchAce { get; init; }

    /// <summary>
    /// Row 20 (deviation 26): true spirals a sliding placement with the double <c>Math.PI</c>, as ACE does
    /// (Transition.cs:384). Retail <c>CTransition::find_placement_pos</c> (11.4186 0x0050BA50, 11.6096 0x0050C520) uses the
    /// float 3.1415999.
    /// </summary>
    public bool PlacementSpiralUsesMathPi { get; init; }

    /// <summary>
    /// Row 21 (deviation 27, found by this comparison): true makes every transition's indoor cell search keep only the
    /// start cell and the cells it can see, as ACE does: its transitions build a <c>CellArray</c> whose
    /// <c>LoadCells</c> is false (CellArray.cs:8, never set for a transition), and <c>find_cell_list</c> then removes
    /// every other cell, the land cells beyond a doorway among them (ObjCell.cs:387). Retail <c>CTransition::init</c>
    /// (11.4186 0x00509DD0, 11.6096 0x0050A8A0) clears <c>do_not_load_cells</c>, so <c>CObjCell::find_cell_list</c>
    /// (0x0052B4E0, 0x0052C0F0) filters only a static object's search.
    /// </summary>
    public bool TransitionCellsKeepToVisible { get; init; }

    /// <summary>
    /// Row 22 (deviation 28, found by this comparison): true makes <c>validate_walkable</c> answer Adjusted whenever the
    /// sphere is below the terrain plane, as ACE does (ObjectInfo.cs:169), even when the plane is too steep for a walking
    /// object to record or rise onto and nothing moved. Retail <c>OBJECTINFO::validate_walkable</c> (11.4186 0x0050D010,
    /// 11.6096 0x0050DAE0) starts its answer at 1 (OK) and sets 3 (Adjusted) only when it raises the sphere, so a walking
    /// body's transition goes on to step down and edge-slide there.
    /// </summary>
    public bool ValidateWalkableAlwaysAdjustsBelow { get; init; }

    /// <summary>
    /// Row 23 (deviation 29, found by this comparison): true picks a land cell's terrain triangle with the edge test in
    /// float, as ACE's <c>Polygon.point_in_poly2D</c> does (Polygon.cs:245), so a point within a float's rounding of a
    /// cell's diagonal can fall into the other triangle. Retail <c>CPolygon::point_in_poly2D</c> (11.4186 0x00538060,
    /// 11.6096 0x00538DA0), called by <c>CLandCell::find_terrain_poly</c> (0x00532CF0, 0x00533A30), keeps the products and
    /// sums on the x87 stack, where for terrain corners they are exact.
    /// </summary>
    public bool PointInPoly2DInFloat { get; init; }

    /// <summary>
    /// Row 24 (deviation 30, found by this comparison): true tests a cell's objects from the last of its shadow list to
    /// the first, as ACE does (ObjCell.cs:166, a for loop run backwards "to avoid the InvalidOperationException"), so where
    /// two statics overlap the later one is met first. Retail <c>CObjCell::find_obj_collisions</c> (11.4186 0x0052B750,
    /// 11.6096 0x0052C360) runs from the first.
    /// </summary>
    public bool ObjectCollisionsNewestFirst { get; init; }

    /// <summary>True when every switch has its retail value.</summary>
    public bool IsRetail => this == Retail;
}
