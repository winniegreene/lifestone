using System.Globalization;
using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Physics;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session;
using Lifestone.Client.Tests.Session.Grounds.Maps;
using Lifestone.Data.Animation;
using Lifestone.Data.Physics.Geometry;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Tests;
using Lifestone.Data.World;
using Xunit;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Movement.Wayfinding;

/// <summary>
/// The building's legs (docs/wayfinding.md, "Jump and drop legs"; <c>--building-legs</c>) on the walk Dora could not make on 2026-12-03 (13:27 and 13:32 UTC, cache/dora-overnight/foundry-stall, <c>journey-cell-10</c> and
/// <c>journey-cell-20</c>): from Stonehold's arrival to the front of the Mammet Foundry Portal in the pit 0x64D50130, past the server's "Pedestal Weak Spot" 0x764D5029 in front of the building's door. Her Run 146 and Jump 159
/// are the run's (the leg's path source line at 13:25:52). Skipped without the dats; the walks also need the pinned world SQL.
/// </summary>
/// <remarks>
/// The pedestal's Setup 0x02000D55 (the world SQL's PropertyDataId 1 of wcid 16919, <c>StoneholdPedestalDoorDatTests</c>) is one part with a physics BSP 3.15 m wide and 5.9 m high (the dats): standing at the porch's mouth it
/// closes the whole south entrance, the doorway of 0x64D50131 (z 78.21 to 80.00) and the opening of 0x64D50132 above it (to 83.90). The building has a roof: a body let fall from z 90 over it rests on it at z 84.805.
/// </remarks>
[Trait("Tier", "Exhaustive")]
public sealed class BuildingLegsDatTests(DatSetFixture fixture, MapWorldFixture sql, ITestOutputHelper output) : IClassFixture<DatSetFixture>, IClassFixture<MapWorldFixture>
{
    private const int HerRun = 146, HerJump = 159;

    private const uint Pit = 0x64D50130, Ramp = 0x64D50131, AirOverTheRamp = 0x64D50132, PedestalGuid = 0x764D5029;

    /// <summary>Where the Town Network's Stonehold Portal puts her (live 2026-12-03 13:26:57 UTC: "the player is teleported cell=0x64D5000B at=&lt;30, 50, 78.005&gt;").</summary>
    private static readonly CellFrame Arrival = new(0x64D5000B, new AcFrame(new Vector3(30f, 50f, 78.005f), Quaternion.Identity));

    /// <summary>The entry portal's front, as the run asked it (13:27:06.176 UTC, <c>run started name=journey-cell-10</c>).</summary>
    private static readonly NavGoal EntryFront = NavGoal.ToPoint(new NavPoint(0x64D50000u, new Vector3(85.12f, 99.04f, 72.81f)), Pit);

    /// <summary>The building 0x01002A1B's rooms: the pit, the ramp down to it from the door, and the air over the ramp.</summary>
    [RequiresDatsFact]
    public void The_building_of_the_pit_is_its_three_rooms()
    {
        var building = BuildingCells.BuildingOf(fixture.Dats, Pit);
        Assert.Equal([Pit, Ramp, AirOverTheRamp], building.Order());
        Assert.Equal(building, BuildingCells.BuildingOf(fixture.Dats, AirOverTheRamp));
        Assert.Empty(BuildingCells.BuildingOf(fixture.Dats, 0x64D5FFFE));
    }

    /// <summary>
    /// The walk with the pedestal standing as a plain solid (a door she cannot open), from the Network drop to the entry front at her Run 146. Off: no legs, and she does not arrive: she presses on the pedestal where she
    /// stopped live. On: the walk is given the building's legs and asks for them once no walk reaches the goal; her body makes none (every jump and drop from the land meets the pedestal, which closes the whole entrance), so
    /// she stops in the same place.
    /// </summary>
    [DatsAndWorldSqlFact]
    public void With_the_pedestal_a_solid_the_walk_ends_blocked_and_the_buildings_legs_give_none_her_body_makes()
    {
        var off = Walk("foundry-front-legs-off", on: false);
        var on = Walk("foundry-front-legs-on", on: true);
        Assert.Null(off.Given);
        AssertStoppedAtThePedestal(off.Walk);
        Assert.DoesNotContain(off.Log, l => l.Contains("building legs", StringComparison.Ordinal));

        Assert.Contains($"at her Run {HerRun} and Jump {HerJump}, taken only when no walk reaches the goal", on.Given, StringComparison.Ordinal);
        AssertStoppedAtThePedestal(on.Walk);
        var worked = Assert.Single(on.Log, l => l.Contains("building legs: worked out", StringComparison.Ordinal));
        Assert.Contains("legs=0", worked, StringComparison.Ordinal);
        Assert.Contains("0 ways in from the land", worked, StringComparison.Ordinal);
    }

    /// <summary>
    /// Not arrived, and resting in front of the pedestal within 0.5 m of where she pressed on it live (13:33:33.828 UTC, journey-cell-20's fourth stuck rung: 0x64D5001C (83.389, 78.605)). At Run 146 the runner is still on its
    /// rungs at the request's 240 s (the rig's <c>over-time</c>); live it gave up at 13:27:32 (journey-cell-10, <c>goal-scarred</c>).
    /// </summary>
    private static void AssertStoppedAtThePedestal(OfflineWalkResult walk)
    {
        Assert.NotEqual(NavRunState.Arrived, walk.State);
        Assert.Equal(0x64D5001Cu, walk.EndCellId);
        Assert.True(Vector2.Distance(new Vector2(walk.End.Origin.X, walk.End.Origin.Y), new Vector2(83.389f, 78.605f)) < 0.5f, walk.End.ToString());
    }

    private (OfflineWalkResult Walk, string? Given, IReadOnlyList<string> Log) Walk(string name, bool on)
    {
        var world = sql.World!;
        IReadOnlyList<PlacedObject> Placed(ushort landblock) => [.. world.Placed(landblock).Select(o => o.Guid == PedestalGuid ? o with { Door = null } : o)];
        Assert.Equal(0x02000D55u, world.Placed(0x64D5).Single(o => o.Guid == PedestalGuid).SetupId);
        var log = new RecordingLogSink();
        string? given = null;
        var geometry = new PhysicsGeometryLibrary(fixture.Dats);
        var rig = new OfflineWalkRig(fixture.Dats, geometry, new DatAnimationSource(fixture.Dats), new LandblockCollisionBuilder(fixture.Dats, geometry).Build, NullLogSink.Instance);
        var walk = rig.Walk(new OfflineWalkRequest(name, Arrival, EntryFront, 240)
        {
            RunSkill = HerRun,
            PathSource = map =>
            {
                var planner = new JourneyLegPlanner(fixture.Dats) { Land = null };
                var source = planner.SourceFor(Arrival.CellId, JourneyLegPlanner.GoalCellOf(EntryFront), map);
                given = planner.GiveBuildingLegs(source, Arrival.CellId, Pit, on, () => (HerRun, HerJump), () => [.. Placed(0x64D5).Select(o => new OfflineObject(o.Description, o.At))], log, "journey-runner");
                return source;
            },
            JourneyKeepOff = true,
            LeverDoors = DoorLevers.Default,
            Placed = Placed,
        });
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{name}: {walk.State} in {walk.SimSeconds:F1} s, rungs {walk.Rungs}, body in 0x{walk.EndCellId:X8} {walk.End.Origin}; given: {given}; {walk.Reason}"));
        foreach (var line in log.Lines)
        {
            output.WriteLine(line);
        }

        return (walk, given, log.Lines);
    }
}
