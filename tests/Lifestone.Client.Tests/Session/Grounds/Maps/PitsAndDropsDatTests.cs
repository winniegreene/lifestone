using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement;
using Lifestone.Client.Movement.Routes;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Data.Physics.Geometry;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;
using Lifestone.Data.Tests;
using Lifestone.Data.World.Cells;
using Xunit;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Grounds.Maps;

/// <summary>
/// Pits and drops found on the dats with no hand (M7 head start, docs/dungeon-maps.md), against the Tusker Abode's hand-measured jump (tusker-abode.json, jumps): the converter finds the pit 0x5C4502A9 between 0x5C4502B9 and
/// 0x5C4502A0 with the hand's 10 m gap and 10.75 m need, and a body stepping off the east brink falls 18 m to the floor of 0x5C45010F (the lower level the profile names, at z -18). Skipped without the dats.
/// </summary>
public sealed class PitsAndDropsDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private static readonly LandblockCoord Abode = new(0x5C, 0x45);

    [RequiresDatsFact]
    public void The_Abodes_pit_is_found_with_the_hands_gap_and_need()
    {
        var graph = new RoomGraph(LandblockCellSet.Load(new CellStructureLibrary(fixture.Dats), Abode), RoomGraph.BuildingDoorwayLean);
        var pits = PitFinder.Find(graph);
        foreach (var p in pits)
        {
            output.WriteLine($"{p.Name}: 0x{p.A.Cell:X8} to 0x{p.B.Cell:X8}, gap {p.GapMetres:0.00} m, need {p.NeedMetres:0.00} m");
        }

        var pit = Assert.Single(pits, p => p.PitCell == 0x5C4502A9 && new[] { p.A.Cell, p.B.Cell }.Order().SequenceEqual(new uint[] { 0x5C4502A0, 0x5C4502B9 }));
        Assert.Equal(10f, pit.GapMetres, 2);
        Assert.Equal(10.75f, pit.NeedMetres, 2);
    }

    /// <summary>
    /// The pit's need measured by the runner's own jump (<see cref="RoomJumps"/>), against the hand's measurement with the runner itself (PitJumpDatTests, Run 103): Jump 120 (9.70 m) caught the far brink and Jump 130 (10.06 m)
    /// landed, so the shortest landing lies between them both ways, and the need is it and the 0.69 m margin: at most the hand's 10.75 m.
    /// </summary>
    [RequiresDatsFact]
    public void The_Abodes_pit_need_is_measured_by_the_runners_jump_between_the_hands_samples()
    {
        var geometry = new PhysicsGeometryLibrary(fixture.Dats);
        var structures = new CellStructureLibrary(fixture.Dats);
        var world = new PhysicsWorld();
        world.Attach(new LandblockCollisionBuilder(fixture.Dats, geometry, structures).Build(Abode));
        var weenie = new JumpTrialWeenie();
        var walker = OfflineWalker.Create(fixture.Dats, world, NullLogSink.Instance, weenie, geometry);
        world.UseTime(0.0);
        var graph = new RoomGraph(LandblockCellSet.Load(structures, Abode), RoomGraph.BuildingDoorwayLean);
        var clock = 0.0;
        var landings = new List<float>();
        var pits = PitFinder.Find(graph, null, jump =>
        {
            var measured = RoomJumps.Measure(walker, weenie, jump, ref clock, out var trials, out var miss);
            var flight = measured?.FlightMetres;
            output.WriteLine($"{jump.Name}: shortest landing {flight:0.00} m from a {measured?.RunUpMetres:0.0} m run-up in {trials} runs{(measured is null ? $", the last {miss}" : string.Empty)}");
            if (jump.Crossing.PitCell == 0x5C4502A9 && jump.Crossing.GapMetres > 9.9f && jump.Crossing.GapMetres < 10.1f)
            {
                landings.Add(flight ?? float.NaN);
            }

            return measured;
        });

        var hand = Assert.Single(pits, p => p.PitCell == 0x5C4502A9 && new[] { p.A.Cell, p.B.Cell }.Order().SequenceEqual(new uint[] { 0x5C4502A0, 0x5C4502B9 }));
        Assert.Equal(2, landings.Count);
        Assert.All(landings, l => Assert.InRange(l, JumpReach.FlightMetres(RoomJumps.TrialRunSkill, 121, 0f), JumpReach.FlightMetres(RoomJumps.TrialRunSkill, 130, 0f)));
        Assert.Equal(landings.Max() + RoomJumps.MarginMetres, hand.NeedMetres, 3);
        Assert.InRange(hand.NeedMetres, 10.3f, 10.75f);
    }

    [RequiresDatsFact]
    public void A_step_off_the_east_brink_falls_to_the_lower_level()
    {
        var geometry = new PhysicsGeometryLibrary(fixture.Dats);
        var structures = new CellStructureLibrary(fixture.Dats);
        var world = new PhysicsWorld();
        world.Attach(new LandblockCollisionBuilder(fixture.Dats, geometry, structures).Build(Abode));
        var walker = OfflineWalker.Create(fixture.Dats, world, NullLogSink.Instance, new OfflinePlayerWeenie(), geometry);
        world.UseTime(0.0);
        var graph = new RoomGraph(LandblockCellSet.Load(structures, Abode), RoomGraph.BuildingDoorwayLean);
        var clock = 0.0;

        var drops = RoomDrops.From(walker, graph, 0x5C4502B9, ref clock);
        foreach (var d in drops)
        {
            output.WriteLine($"0x{d.FromCell:X8} to 0x{d.ToCell:X8}: {d.DropMetres:0.00} m, landing ({d.Landing.X:0.0}, {d.Landing.Y:0.0}, {d.Landing.Z:0.0})");
        }

        var drop = Assert.Single(drops, d => d.ToCell == 0x5C45010Fu); // the plain step off, straight down to the shaft's floor
        Assert.Equal(18f, drop.DropMetres, 1);
        Assert.All(drops.Where(d => !d.Level), d => Assert.True(d.DropMetres > 0.6f, $"0x{d.ToCell:X8}"));
    }
}
