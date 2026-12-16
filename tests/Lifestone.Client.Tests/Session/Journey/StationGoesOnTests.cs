using Lifestone.Client.Session.Scenarios.Journey;
using Xunit;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// A station whose plan goes on from its failure (<see cref="StationSpec.GoesOn"/>). The case is the fresh sprint's first bot stop: the buff bot ran out of Prismatic Tapers after 16 of 28 lines, the
/// pathwarden station after it passed, and the climber's whole run ended because the done line read ok=false (run-fresh/one-window.log, 19:27:39 to 19:28:05 UTC).
/// </summary>
public sealed class StationGoesOnTests
{
    [Fact]
    public void A_failure_the_plan_goes_on_from_leaves_the_journey_ok_and_is_named_went_on()
    {
        var verdict = new JourneyVerdict(3);
        var facts = new JourneyFacts { TeleportBudget = 0 };
        verdict.Add(new JourneyStationResult("academy", true, 19.6, string.Empty));
        var line = verdict.Add(new JourneyStationResult("buff-bot", false, 62.1, "lines=28 landed=16", "buffs: buff-bot: bot-out-of: the bot stopped the round short", WentOn: true));
        verdict.Add(new JourneyStationResult("pathwarden", true, 25.5, string.Empty));

        Assert.Contains("journey station=buff-bot ok=false ", line, StringComparison.Ordinal);
        Assert.EndsWith(" went_on=yes", line, StringComparison.Ordinal);
        Assert.True(verdict.Ok(facts));
        Assert.Null(verdict.FirstFailed);
        var done = verdict.DoneLine("qwinnie", facts, 44, 11.2);
        Assert.Contains("journey done ok=true name=qwinnie stations=2/3 failed=none went_on=buff-bot teleports=", done, StringComparison.Ordinal);
    }

    [Fact]
    public void A_failure_without_it_still_fails_the_journey()
    {
        var verdict = new JourneyVerdict(2);
        var facts = new JourneyFacts { TeleportBudget = 0 };
        verdict.Add(new JourneyStationResult("buff-bot", false, 62.1, string.Empty, "bot-out-of"));
        verdict.Add(new JourneyStationResult("pathwarden", true, 25.5, string.Empty));

        Assert.False(verdict.Ok(facts));
        Assert.Equal("buff-bot", verdict.FirstFailed);
        Assert.DoesNotContain("went_on=", verdict.DoneLine("qwinnie", facts, 0, 0), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("climber")]
    [InlineData("qwinnie")]
    public void The_climbers_start_journey_has_no_bot_stop_and_no_station_goes_on(string plan)
    {
        var journey = JourneyPlans.All.Concat(JourneyPlans.Climbers).First(p => p.Name == plan);
        foreach (var station in journey.Stations)
        {
            Assert.NotEqual(StationKinds.BuffBot, station.Kind); // the trip's stop is the last step before the hunt
            Assert.False(station.GoesOn);
        }
    }
}
