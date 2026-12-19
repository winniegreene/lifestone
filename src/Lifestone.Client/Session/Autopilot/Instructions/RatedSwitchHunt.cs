using Lifestone.Client.Session.Rating;

namespace Lifestone.Client.Session.Autopilot.Instructions;

/// <summary>The hunt order her own switch of ground asks of the run (<see cref="RatedSwitch"/>; docs/rating.md, "In play"): a hunt whose end is the rating's next weighing.</summary>
public static class RatedSwitchHunt
{
    /// <summary>The order: a hunt on the ground the rating picked, carrying what the rating weighed.</summary>
    /// <param name="id">The order's id.</param>
    /// <param name="facts">What the rating weighed.</param>
    public static ScenarioOrder Order(string id, RatedSwitchFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        return new ScenarioOrder(id, ScenarioOrderKind.Hunt, facts.To) { Automatic = true, Hunt = new HuntAsk(facts.To, new HuntUntil(HuntUntilKind.Rating, 0) { Rated = facts }, null) };
    }
}
