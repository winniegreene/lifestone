using Lifestone.Client.Session.Scenarios.Journey;
using Xunit;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>Which walks are given a building's legs (<see cref="JourneyLegPlanner.BuildingLegsFor"/>; docs/wayfinding.md, "Jump and drop legs"). Stonehold's foundry building holds 0x64D50130 to 0x64D50132.</summary>
public sealed class BuildingLegsRuleTests
{
    private static readonly HashSet<uint> Foundry = [0x64D50130, 0x64D50131, 0x64D50132];

    [Theory]
    [InlineData(false, 0x64D5000Bu, 0x64D50130u, false, true, false, "the option is off")]
    [InlineData(true, 0x64D5000Bu, 0x64D50130u, false, true, true, "from the land into a building's rooms")]
    [InlineData(true, 0xA9B40019u, 0x64D50130u, false, true, true, "from the land into a building's rooms")]
    [InlineData(true, 0x64D50131u, 0x64D50130u, false, true, true, "within one building's rooms")]
    [InlineData(true, 0x64D50135u, 0x64D50130u, false, true, false, "another building's")]
    [InlineData(true, 0x64D5000Bu, 0x64D5001Cu, false, true, false, "the goal is in no building's rooms")]
    [InlineData(true, 0x64D5000Bu, 0x64D50135u, false, true, false, "the goal is in no building's rooms")]
    [InlineData(true, 0x64D5000Bu, 0x64D50130u, false, false, false, "the goal is in no building's rooms")]
    [InlineData(true, 0x64D5000Bu, 0x64D50130u, true, true, false, "a hunting ground's walk")]
    public void A_walk_is_given_its_goal_buildings_legs_only_from_the_land_or_from_that_buildings_rooms(bool on, uint fromCell, uint toCell, bool huntingGround, bool goalInTheFoundry, bool give, string why)
    {
        var (gives, reason) = JourneyLegPlanner.BuildingLegsFor(on, fromCell, toCell, huntingGround, goalInTheFoundry ? Foundry : []);
        Assert.Equal(give, gives);
        Assert.Contains(why, reason, StringComparison.Ordinal);
    }
}
