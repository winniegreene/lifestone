using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;

namespace Lifestone.Client.Tests.Session.Journey;

public sealed partial class RungChangeTests
{
    [Fact]
    public void Food_Storage_at_80_requires_the_Waterfall_quest_and_both_dungeon_crossings()
    {
        var ground = GroundCatalog.Get("tusker-food-storage");
        Assert.Equal(TravelOutcome.Refused, Routes.FirstAdmitted(ground.Key, 79).Outcome);
        var plan = RungRoute.Decide(Input(ground, 80, tie: true), Routes);
        Assert.Null(plan.Stop);
        Assert.Equal([
            "hop:holtburg-to-network", "hop:network-to-facility-hub", "hop:hub-barracks",
            "hop:island-to-waterfall", "hop:waterfall-to-warriors-lair", "run:entry-front",
            "gate:entry:tusker-food-storage", "enter:entry:tusker-food-storage"
        ], Shape(plan));
        Assert.Equal("KingOolutangaEnter", plan.Legs[3].Portal!.QuestRestriction);
        Assert.Equal(0x60430192u, plan.Legs[5].Cell);
        Assert.Equal(22671u, plan.Legs[^1].Portal!.Wcid);
        Assert.Equal(0x5E440367u, ground.Arrival.Cell);
    }
}
