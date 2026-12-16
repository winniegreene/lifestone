using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>A go step's words become the walk's name once: the travel lines add their own "to".</summary>
public sealed class QuestWalkNameTests
{
    [Theory]
    [InlineData("to the Minor Sparking Stone", "the Minor Sparking Stone")]
    [InlineData("the Agent of the Arcanum", "the Agent of the Arcanum")]
    [InlineData("tomb entrance", "tomb entrance")]
    public void The_walk_name_drops_a_leading_to_and_nothing_else(string what, string walk)
    {
        Assert.Equal(walk, QuestStepLeg.WalkName(what));
        Assert.DoesNotContain("to to ", $"travel to {QuestStepLeg.WalkName(what)}", StringComparison.Ordinal);
    }
}
