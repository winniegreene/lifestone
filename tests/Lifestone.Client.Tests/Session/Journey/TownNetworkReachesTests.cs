using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// <see cref="TownNetworkTrip.Reaches"/> is the check the villa's chained stone fetch makes before it starts where the last one ended: a way on from there starts the fetch in place, none sends her home first
/// (Qwinnie near Yinar, <c>cache/m6/sprint/run-fresh-m6r7c/step3-levelup.log</c>, 2026-12-09 04:31:26 UTC: no edge of travel-routes.json leads from yinar to west-mayoi-villas).
/// </summary>
public sealed class TownNetworkReachesTests
{
    [Theory]
    [InlineData("yinar", "west-mayoi-villas", false)] // the live failure: the stone cave near Yinar has no way on to the next cave's villas
    [InlineData("holtburg", "west-mayoi-villas", true)] // from home the next fetch is the same chain the first one took
    [InlineData("mayoi", "west-mayoi-villas", true)] // a town with an edge into the villas takes it
    [InlineData("west-mayoi-villas", "west-mayoi-villas", true)] // already in the cave's place
    public void The_fetch_starts_in_place_only_when_the_travel_file_leads_on_from_where_she_stands(string start, string cave, bool reaches)
    {
        var input = new TownTripInput(start, Level: 67, KnowsLifestoneRecall: true, HomeIsTravelStart: true);
        Assert.Equal(reaches, TownNetworkTrip.Reaches(input, cave, TravelRoutes.Default));
    }

    [Fact]
    public void An_unread_start_or_an_unknown_place_is_no_route()
    {
        Assert.False(TownNetworkTrip.Reaches(new TownTripInput(null, 67, true, true), "west-mayoi-villas", TravelRoutes.Default));
        Assert.False(TownNetworkTrip.Reaches(new TownTripInput("holtburg", 67, true, true), "nowhere", TravelRoutes.Default));
    }
}
