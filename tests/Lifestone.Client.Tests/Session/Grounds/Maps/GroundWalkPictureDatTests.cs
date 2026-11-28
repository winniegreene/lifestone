using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Data.Tests;
using Lifestone.Data.World.Cells;
using Xunit;

namespace Lifestone.Client.Tests.Session.Grounds.Maps;

/// <summary>
/// A ground's walk for its picture (docs/dungeon-maps.md, "The walk on the picture"), on the Tusker Armory's profile and the dats: every tour cell is a stop with a planned leg, and a generated ground's cuts are kept
/// only when they do not contradict the profile.
/// </summary>
public sealed class GroundWalkPictureDatTests(DatSetFixture dats) : IClassFixture<DatSetFixture>
{
    [RequiresDatsFact]
    public void The_walk_holds_the_profiles_tour_and_drops_cuts_that_name_a_stop_it_still_walks_to()
    {
        var ground = GroundCatalog.All.Single(g => g.Key == "tusker-armory");
        var all = LandblockCellSet.Load(new CellStructureLibrary(dats.Dats), GroundRooms.CoordOf(ground));
        var (graph, legGraph) = (GroundRooms.GraphOf(all, ground), GroundRooms.LegGraphOf(all, ground));

        var plain = GroundWalkPicture.Of(ground, graph, legGraph);
        Assert.Null(plain.Cuts);
        Assert.Empty(plain.Notes);
        Assert.Equal(ground.Tour.Distinct(), plain.Stops.Where(s => s.Kind == MapWalkKind.Tour).Select(s => s.Cell));
        Assert.All(plain.Stops, s => Assert.True(s.Reached, s.Title));

        // A cut cell outside the tour is what a generator writes: kept as given.
        var off = all.Ids.First(id => !ground.Tour.Contains(id));
        MapWalkCut[] own = [new(MapWalkKind.Tour, off, null, "a reason")];
        var cut = GroundWalkPicture.Of(ground, graph, legGraph, own);
        Assert.Equal(own, cut.Cuts);
        Assert.Empty(cut.Notes);

        // A cut that names a stop the profile walks to is another profile's: no cut is drawn, and the note names the cell.
        var other = GroundWalkPicture.Of(ground, graph, legGraph, [.. own, new(MapWalkKind.Tour, ground.Tour[0], null, "a reason")]);
        Assert.Null(other.Cuts);
        Assert.Equal($"the pack rule's cuts: 0x{ground.Tour[0]:X8} is cut and is a tour stop of the profile, so the cuts are another profile's", Assert.Single(other.Notes));
    }
}
