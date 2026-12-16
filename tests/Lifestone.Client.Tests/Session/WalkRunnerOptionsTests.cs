using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Scenarios;

namespace Lifestone.Client.Tests.Session;

/// <summary>
/// The one factory of the live walk runner's options (<see cref="WalkRunnerOptions"/>) gives each caller the options it set by hand before: the headless fight walk (no confirm budget), the game's fight walk,
/// the headless body's runner (the budget its caller passes) and the Godot journey host's runner. Each row is a caller's inputs and, written out field by field, what that caller's own object initializer set.
/// </summary>
public sealed class WalkRunnerOptionsTests
{
    [Theory]
    [InlineData("ground-walk", null, double.PositiveInfinity)] // the headless fight walk: the default budget, unbounded
    [InlineData("ground-walk", WalkRunnerOptions.ConfirmBudgetMilliseconds, 2.0)] // the game's fight walk
    [InlineData("wayfind-3", WalkRunnerOptions.ConfirmBudgetMilliseconds, 2.0)] // the headless body's runner for the wayfind scenario and the headless journeys
    [InlineData("wayfind-3", 5.0, 5.0)] // the headless body passes its caller's budget on as it is
    [InlineData("journey-hunt", WalkRunnerOptions.ConfirmBudgetMilliseconds, 2.0)] // the Godot journey host's runner
    public void Each_caller_gets_the_options_it_set_by_hand(string name, double? budget, double expectedBudget)
    {
        var expected = new NavRunnerOptions { Name = name, ConfirmBudgetMilliseconds = expectedBudget, PredictiveSteering = true, PredictiveOutdoors = true };

        var actual = WalkRunnerOptions.Live(name, budget);

        Assert.Equal(expected, actual);
        Assert.Equal(name, actual.Name);
        Assert.Equal(expectedBudget, actual.ConfirmBudgetMilliseconds);
        Assert.True(actual.PredictiveSteering);
        Assert.True(actual.PredictiveOutdoors);
        Assert.Null(actual.Pilot);
        Assert.Null(actual.Thinking);
        Assert.False(actual.PilotDoors);
    }
}
