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
/// The Mammet Foundry way in's last leg on the dats with the server's placed objects standing (docs/session.md section 217.4; Exhaustive tier, skips without the dats or the pinned world SQL). Stonehold's
/// Pedestal Weak Spot 0x764D5029 is a Door she can Use standing before the doorway into the entry portal's building. Live, the walk pressed on it with no door step and ended <c>goal-scarred</c>
/// (2026-12-03 13:27:32 UTC, game-lifestone.1.log, leg cell-10). The proof's rig now stands it, and the walk Uses it, as the live walk does with its own crossing (<see cref="DoorCrossings.Map(IReadOnlyList{NavDoor}, RoomGraph?, NavMap?, bool)"/>).
/// </summary>
[Trait("Tier", "Exhaustive")]
public sealed class StoneholdPedestalDoorDatTests(DatSetFixture fixture, MapWorldFixture sql, ITestOutputHelper output) : IClassFixture<DatSetFixture>, IClassFixture<MapWorldFixture>
{
    private const uint Pedestal = 0x764D5029;

    /// <summary>Where the Town Network's Stonehold Portal puts her (live 2026-12-03 13:26:57 UTC: "the player is teleported cell=0x64D5000B at=&lt;30, 50, 78.005&gt;").</summary>
    private static readonly CellFrame StoneholdDrop = new(0x64D5000Bu, new AcFrame(new Vector3(30f, 50f, 78.005f), Quaternion.Identity));

    /// <summary>The ground's entry front (auto-mammet-foundry-portal-5458.json's <c>entry</c>, as the live leg logged it: "0x64D50000 [85.12 99.04 72.81] in cell 0x64D50130").</summary>
    private static readonly NavGoal EntryFront = NavGoal.ToPoint(new NavPoint(0x64D50000u, new Vector3(85.12f, 99.04f, 72.81f)), 0x64D50130u);

    /// <summary>The Mammet Foundry Portal 0x764D5030 (landblock_instance: wcid 19716 in 0x64D50130 at (84.9684, 96.0482, 72.805)), whose touch takes her.</summary>
    private static readonly NavPoint EntryPortal = new(0x64D50000u, new Vector3(84.9684f, 96.0482f, 72.805f));

    /// <summary>The pedestal as ACE makes it: the world SQL's row and weenie, each value as the read-only SELECTs of landblock_instance and weenie_properties_* for wcid 16919 give it.</summary>
    [DatsAndWorldSqlFact]
    public void The_pedestal_stands_as_a_shut_unlocked_door_she_can_use()
    {
        var world = sql.World!;
        var pedestal = world.Placed(0x64D5).Single(o => o.Guid == Pedestal);
        Assert.Equal(16919u, pedestal.Wcid);
        Assert.Equal("Pedestal Weak Spot", pedestal.Name);
        Assert.Equal(0x02000D55u, pedestal.SetupId); // PropertyDataId 1
        Assert.Equal(0x64D5001Cu, pedestal.At.CellId); // the outdoor cell of (83.3536, 78.9561, 78)
        Assert.Equal(new Vector3(83.3536f, 78.9561f, 78f), pedestal.At.Origin);
        Assert.Equal((uint)(PhysicsState.ReportCollisions | PhysicsState.IgnoreCollisions), pedestal.PhysicsState); // PropertyInt 93 = 24; PropertyBool Ethereal 0, ReportCollisions 1
        Assert.Equal(new PlacedDoor(Locked: false, DefaultOpen: false, Usable: true, ResetSeconds: 60f, UseRadius: 2f), pedestal.Door); // no Locked row, DefaultOpen 0, ItemUseable 32, ResetInterval 60, UseRadius 2
        Assert.Equal(DoorCrossings.DoorFlag, pedestal.Description.DescriptionFlags);

        // Creatures and portals stand out of the walk's world: the Mammet Foundry Portal and Cyphis Suldow (wcid 30627, a Creature) are placed on the same landblock.
        Assert.DoesNotContain(world.Placed(0x64D5), o => o.Wcid is 19716 or 30627);
    }

    /// <summary>
    /// The leg with the server's objects standing: the walk crosses the pedestal, Uses it once, sees it open (Ethereal) and is taken by the entry portal on its run to the front. With the pedestal standing
    /// as a plain solid the same leg does not arrive, as live: the rig's world holds it where the live world does.
    /// </summary>
    [DatsAndWorldSqlFact]
    public void The_leg_to_the_foundry_front_uses_the_pedestal_and_is_stopped_by_it_as_a_plain_solid()
    {
        var world = sql.World!;
        OfflineWalkResult Leg(string name, Func<ushort, IReadOnlyList<PlacedObject>> placed) => Say(NewRig().Walk(new OfflineWalkRequest(name, StoneholdDrop, EntryFront, 240)
        {
            RunSkill = 230,
            PathSource = map => new JourneyLegPlanner(fixture.Dats).SourceFor(StoneholdDrop.CellId, JourneyLegPlanner.GoalCellOf(EntryFront), map),
            JourneyKeepOff = true,
            TouchAt = EntryPortal,
            LeverDoors = DoorLevers.Default,
            Placed = placed,
        }));

        var door = Leg("stonehold-drop-to-foundry-front", world.Placed);
        Assert.True(door.Touched, door.Reason);
        Assert.Equal([Pedestal], door.DoorsUsed.Distinct());
        Assert.Equal(1, door.DoorsOpened);
        Assert.Equal(0, door.DoorUsesBeyondReach);
        Assert.Equal(0, door.Rungs);

        var solid = Leg("stonehold-drop-to-foundry-front-pedestal-solid", b => [.. world.Placed(b).Select(o => o.Guid == Pedestal ? o with { Door = null } : o)]);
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
