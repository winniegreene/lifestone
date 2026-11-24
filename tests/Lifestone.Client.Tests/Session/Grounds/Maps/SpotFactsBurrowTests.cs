using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Data.Animation;
using Lifestone.Data.Physics.Geometry;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;
using Lifestone.Data.Tests;
using Lifestone.Data.World.Cells;
using Xunit;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Grounds.Maps;

/// <summary>
/// The spot facts on the Tusker Burrow (M7 head start, docs/dungeon-maps.md), against the one fight position ever chosen by hand: the Burrow's <c>hunt.pulls[0].stand</c> in 0x5748013D (tusker-burrow.json; a one-off survey,
/// commit fd9c86e4, picked it for the tusk carrier in 0x57480106 at 35.1 m). The converter finds, in that room or its neighbour 0x57480142, a place with a clear bolt line to that carrier's slot that no creature notices;
/// every candidate stands where a body stands and is walked to from the arrival. Exhaustive tier (the whole world SQL); skipped without the dats or the SQL.
/// </summary>
[Trait("Tier", "Exhaustive")]
public sealed class SpotFactsBurrowTests(DatSetFixture dats, MapWorldFixture sql, ITestOutputHelper output) : IClassFixture<DatSetFixture>, IClassFixture<MapWorldFixture>
{
    private const ushort Burrow = 0x5748;

    [DatsGapTheory]
    [InlineData(0x57480106u)]
    public void A_place_by_the_hand_stand_shoots_the_carrier_unnoticed(uint carrierCell)
    {
        if (sql.World is not { } world)
        {
            DynamicSkipException.Skip("the pinned world SQL zip is not on disk");
            return;
        }

        var geometry = new PhysicsGeometryLibrary(dats.Dats);
        var structures = new CellStructureLibrary(dats.Dats);
        var collision = new LandblockCollisionBuilder(dats.Dats, geometry, structures);
        var host = new DatSpotWorld(dats.Dats, geometry, new DatAnimationSource(dats.Dats), structures, coord => collision.Build(coord), DatSpotWorld.PlayerBody(dats.Dats, geometry)!.Value, DatSpotWorld.WidestBolt(dats.Dats, geometry)!.Value);
        var graph = host.GraphOf(Burrow);
        var portals = world.Portals.Where(p => !DungeonSplit.IsRoom(p.Destination) || p.Destination >> 16 == Burrow).ToArray();
        var plan = Assert.Single(DungeonSplit.Split(portals, cell => DungeonMapBuilder.Reached(graph, cell)));
        var map = SpotFacts.With(DungeonMapBuilder.Build(plan, host.GraphOf, world.Draft, world.Source), host);

        var carrier = Assert.Single(map.Slots, s => s.Cell == carrierCell);
        var near = map.Candidates.Where(c => c.Cell is 0x5748013D or 0x57480142 && c.Wakes.Count == 0 && c.Lines.Any(l => l.Slot == carrier.Id && l.Clear)).ToArray();
        output.WriteLine($"{map.Candidates.Count} candidates; the carrier is slot {carrier.Id} at ({carrier.Point.X:0.0}, {carrier.Point.Y:0.0}, {carrier.Point.Z:0.0}); by the hand stand:");
        foreach (var c in near)
        {
            output.WriteLine($"  0x{c.Cell:X8} ({c.Point.X:0.0}, {c.Point.Y:0.0}, {c.Point.Z:0.0}): {c.Lines.Count} clear lines, {c.Lines.Single(l => l.Slot == carrier.Id).Metres:0.0} m to the carrier, {c.FromArrival:0} m from the arrival");
        }

        Assert.NotEmpty(near);
        Assert.All(map.Candidates, c => Assert.True(c.FromArrival >= 0, $"candidate {c.Id} in 0x{c.Cell:X8} is not walked to from the arrival"));
        Assert.All(map.Candidates, c => Assert.NotEmpty(c.Lines));
    }
}
