using System.Globalization;
using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Grounds.Maps;
using Lifestone.Data.Animation;
using Lifestone.Data.Physics.Geometry;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Tests;
using Lifestone.Data.World;
using Lifestone.Tests.Shared;
using Xunit.Abstractions;
using PhysicsState = Lifestone.Data.Physics.PhysicsState;

namespace Lifestone.Client.Tests.Movement.Wayfinding;

/// <summary>
/// The last leg of two foundries' ways in on the dats, with the server's placed objects standing (docs/session.md section 217.4; Exhaustive tier, skips without the dats or the pinned world SQL). At each, a
/// Pedestal Weak Spot (wcid 16919, a Door she can Use) stands outdoors 1.40 m before the doorway into the entry portal's building, beyond its own extent of the sill, so it is its own doorway
/// (<see cref="DoorCrossings.Map(IReadOnlyList{NavDoor}, RoomGraph?, NavMap?, bool)"/>). Stonehold's heads out of the building at about 185 degrees, Kara's at about 0.
/// </summary>
[Trait("Tier", "Exhaustive")]
public sealed class PedestalDoorDatTests(DatSetFixture fixture, MapWorldFixture sql, ITestOutputHelper output) : IClassFixture<DatSetFixture>, IClassFixture<MapWorldFixture>
{
    private static readonly Dictionary<string, Pedestal> Rows = new(StringComparer.Ordinal)
    {
        // Mammet Foundry: the drop is where the Town Network's Stonehold Portal put her (live 2026-12-03 13:26:57 UTC: "the player is teleported cell=0x64D5000B at=<30, 50, 78.005>"); the front is
        // auto-mammet-foundry-portal-5458.json's entry as the live leg logged it; the portal 0x764D5030 is landblock_instance's wcid 19716 row; Cyphis Suldow (wcid 30627) is a Creature on the landblock.
        ["mammet"] = new(
            0x764D5029,
            new CellFrame(0x64D5001Cu, new AcFrame(new Vector3(83.3536f, 78.9561f, 78f), Quaternion.Normalize(new Quaternion(0f, 0f, -0.99891f, -0.046671f)))),
            new CellFrame(0x64D5000Bu, new AcFrame(new Vector3(30f, 50f, 78.005f), Quaternion.Identity)),
            NavGoal.ToPoint(new NavPoint(0x64D50000u, new Vector3(85.12f, 99.04f, 72.81f)), 0x64D50130u),
            new NavPoint(0x64D50000u, new Vector3(84.9684f, 96.0482f, 72.805f)),
            [19716, 30627]),

        // Colossus Foundry: the start is where the live leg planned from (2026-12-03 22:34:34 UTC, lifestone.log, journey-cell-12: "at=0xBA170029 [122.185 18.105 136.045]"); the front is
        // the leg's goal ("0xBA170000 [66.04 49.96 126.81] in cell 0xBA170142"); the portal 0x7BA17028 is landblock_instance's wcid 19715 row in 0xBA170142.
        ["colossus"] = new(
            0x7BA17021,
            new CellFrame(0xBA170013u, new AcFrame(new Vector3(66.4293f, 70.4997f, 132f), Quaternion.Normalize(new Quaternion(0f, 0f, 0.00491f, -0.999988f)))),
            new CellFrame(0xBA170029u, new AcFrame(new Vector3(122.185f, 18.105f, 136.045f), Quaternion.Identity)),
            NavGoal.ToPoint(new NavPoint(0xBA170000u, new Vector3(66.04f, 49.96f, 126.81f)), 0xBA170142u),
            new NavPoint(0xBA170000u, new Vector3(66.2036f, 52.9584f, 126.805f)),
            [19715]),
    };

    /// <summary>The pedestal as ACE makes it: the world SQL's row and weenie, each value as the read-only SELECTs of landblock_instance and weenie_properties_* for wcid 16919 give it.</summary>
    [DatsAndWorldSqlTheory]
    [InlineData("mammet")]
    [InlineData("colossus")]
    public void The_pedestal_stands_as_a_shut_unlocked_door_she_can_use(string row)
    {
        var p = Rows[row];
        var landblock = (ushort)(p.At.CellId >> 16);
        var pedestal = sql.World!.Placed(landblock).Single(o => o.Guid == p.Guid);
        Assert.Equal(16919u, pedestal.Wcid);
        Assert.Equal("Pedestal Weak Spot", pedestal.Name);
        Assert.Equal(0x02000D55u, pedestal.SetupId); // PropertyDataId 1
        Assert.Equal(p.At.CellId, pedestal.At.CellId); // the outdoor cell of its obj_Cell_Id-0 row's origin
        Assert.Equal(p.At.Origin, pedestal.At.Origin);
        Assert.Equal((uint)(PhysicsState.ReportCollisions | PhysicsState.IgnoreCollisions), pedestal.PhysicsState); // PropertyInt 93 = 24; PropertyBool Ethereal 0, ReportCollisions 1
        Assert.Equal(new PlacedDoor(Locked: false, DefaultOpen: false, Usable: true, ResetSeconds: 60f, UseRadius: 2f), pedestal.Door); // no Locked row, DefaultOpen 0, ItemUseable 32, ResetInterval 60, UseRadius 2
        Assert.Equal(DoorCrossings.DoorFlag, pedestal.Description.DescriptionFlags);

        // Creatures and portals stand out of the walk's world.
        Assert.DoesNotContain(sql.World!.Placed(landblock), o => p.NotStanding.Contains(o.Wcid));
    }

    /// <summary>
    /// The leg's planned route crosses the pedestal as its own doorway: no doorway sill lies within its extent, so the doorway mapping alone leaves it out (as a door she could not Use, without the lever
    /// rule), and as a door she can Use its place is the sill and its heading the way through. The route then crosses it once, from outside the building.
    /// </summary>
    [DatsAndWorldSqlTheory]
    [InlineData("mammet")]
    [InlineData("colossus")]
    public void The_planned_route_crosses_the_pedestal_as_its_own_doorway(string row)
    {
        var p = Rows[row];
        var geometry = new PhysicsGeometryLibrary(fixture.Dats);
        var map = new NavMap();
        using var streamer = new HeadlessStreamer(fixture.Dats, geometry, new PhysicsWorld(), map, NullLogSink.Instance, workers: 1, build: new LandblockCollisionBuilder(fixture.Dats, geometry).Build);
        streamer.EnsureNow(p.Start.CellId);
        var source = new JourneyLegPlanner(fixture.Dats).SourceFor(p.Start.CellId, JourneyLegPlanner.GoalCellOf(p.Front), map);
        var path = source.Plan(p.Start, p.Front, new NavScars());
        Assert.Equal(NavPathStatus.Found, path.Status);

        var extent = DoorCrossings.SetupExtents(fixture.Dats)(0x02000D55u)!.Value; // the selection sphere of the pedestal's Setup
        Assert.Equal(1.149f, extent, 3);
        var door = new NavDoor(p.Guid, p.At, extent, Open: false, Locked: null);
        Assert.Empty(DoorCrossings.Map([door with { Unusable = true }], source));

        var crossing = Assert.Single(DoorCrossings.Map([door], source));
        Assert.Equal(p.At.CellId, crossing.CellId);
        Assert.Equal(p.At.Origin, crossing.Sill);
        Assert.Null(crossing.Lane);
        var heading = Vector3.Transform(Vector3.UnitY, p.At.Frame.Orientation);
        Assert.Equal(Vector2.Normalize(new Vector2(heading.X, heading.Y)), crossing.Outward);

        var step = Assert.Single(DoorCrossings.StepsOf(path, [crossing], new NavRunnerOptions().DoorStandOffMetres));
        Assert.Equal(p.Guid, step.Guid);
        Assert.False(DoorCrossings.Behind(p.At, step.From!.Value)); // she comes to it from its front, outside the building
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{row}: route {path.Waypoints.Count} waypoints; crosses 0x{p.Guid:X8} at {step.CrossArc:F2} m, stops at {step.StopArc:F2} m ({step.StopRule})"));
    }

    /// <summary>
    /// The leg with the server's objects standing: the walk crosses the pedestal, Uses it once, sees it open (Ethereal) and is taken by the entry portal on its run to the front. With the pedestal standing
    /// as a plain solid the same leg does not arrive, as live: the rig's world holds it where the live world does.
    /// </summary>
    [DatsAndWorldSqlTheory]
    [InlineData("mammet")]
    [InlineData("colossus")]
    public void The_leg_to_the_foundry_front_uses_the_pedestal_and_is_stopped_by_it_as_a_plain_solid(string row)
    {
        var p = Rows[row];
        var world = sql.World!;
        OfflineWalkResult Leg(string name, Func<ushort, IReadOnlyList<PlacedObject>> placed) => Say(NewRig().Walk(new OfflineWalkRequest(name, p.Start, p.Front, 240)
        {
            RunSkill = 230,
            PathSource = map => new JourneyLegPlanner(fixture.Dats).SourceFor(p.Start.CellId, JourneyLegPlanner.GoalCellOf(p.Front), map),
            JourneyKeepOff = true,
            TouchAt = p.Portal,
            LeverDoors = DoorLevers.Default,
            Placed = placed,
        }));

        var door = Leg(row + "-to-foundry-front", world.Placed);
        Assert.True(door.Touched, door.Reason);
        Assert.Equal([p.Guid], door.DoorsUsed.Distinct());
        Assert.Equal(1, door.DoorsOpened);
        Assert.Equal(0, door.DoorUsesBeyondReach);
        Assert.Equal(0, door.Rungs);

        var solid = Leg(row + "-to-foundry-front-pedestal-solid", b => [.. world.Placed(b).Select(o => o.Guid == p.Guid ? o with { Door = null } : o)]);
        Assert.False(solid.Touched);
        Assert.NotEqual(NavRunState.Arrived, solid.State);
        Assert.Empty(solid.DoorsUsed);
    }

    private OfflineWalkRig NewRig()
    {
        var geometry = new PhysicsGeometryLibrary(fixture.Dats);
        return new OfflineWalkRig(fixture.Dats, geometry, new DatAnimationSource(fixture.Dats), new LandblockCollisionBuilder(fixture.Dats, geometry).Build, NullLogSink.Instance);
    }

    private OfflineWalkResult Say(OfflineWalkResult walk)
    {
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{walk.Name}: {walk.State}{(walk.Touched ? " (touched the portal)" : string.Empty)} in {walk.SimSeconds:F1} s, walked {walk.WalkedMetres:F1} m, {walk.LeftMetres:F1} m left, rungs {walk.Rungs}, objects placed {walk.ObjectsPlaced}, doors placed {walk.DoorsPlaced}, doors used {string.Join(",", walk.DoorsUsed.Select(g => "0x" + g.ToString("X8", CultureInfo.InvariantCulture)))}, opened {walk.DoorsOpened}, body in 0x{walk.EndCellId:X8} {walk.End.Origin}{(walk.Reason is { } r ? " -- " + r : string.Empty)}"));
        return walk;
    }

    /// <summary>A pedestal and the leg to its foundry's entry.</summary>
    /// <param name="Guid">The pedestal's instance.</param>
    /// <param name="At">Its landblock_instance row: the outdoor cell of its origin, and its rotation.</param>
    /// <param name="Start">Where the leg starts.</param>
    /// <param name="Front">The entry portal's front, the leg's goal.</param>
    /// <param name="Portal">The entry portal, whose touch takes her.</param>
    /// <param name="NotStanding">Weenie classes placed on the landblock that do not stand in the walk's world: the portal, a creature.</param>
    private sealed record Pedestal(uint Guid, CellFrame At, CellFrame Start, NavGoal Front, NavPoint Portal, uint[] NotStanding);
}

/// <summary>A theory that needs the retail dats and the pinned world SQL zip; skipped, with the reason, without either.</summary>
internal sealed class DatsAndWorldSqlTheoryAttribute : TheoryAttribute
{
    public DatsAndWorldSqlTheoryAttribute()
    {
        if (!Lifestone.Data.Dat.DatSet.Exists())
        {
            Skip = "needs the retail dats";
        }
        else if (Session.Mage.RequiresPinnedWorldSqlFactAttribute.Find() is null)
        {
            Skip = "needs the pinned world SQL zip (" + Session.Mage.RequiresPinnedWorldSqlFactAttribute.ZipRelativePath + ")";
        }
    }
}

/// <summary>A fact that needs the retail dats and the pinned world SQL zip; skipped, with the reason, without either.</summary>
internal sealed class DatsAndWorldSqlFactAttribute : FactAttribute
{
    public DatsAndWorldSqlFactAttribute()
    {
        if (!Lifestone.Data.Dat.DatSet.Exists())
        {
            Skip = "needs the retail dats";
        }
        else if (Session.Mage.RequiresPinnedWorldSqlFactAttribute.Find() is null)
        {
            Skip = "needs the pinned world SQL zip (" + Session.Mage.RequiresPinnedWorldSqlFactAttribute.ZipRelativePath + ")";
        }
    }
}
