using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement;
using Lifestone.Client.Movement.Routes;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Movement.Wayfinding;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>
/// The options of a live walk runner, set in one place (docs/automation-engine.md section 8, "RunnerSetups"): the fight walks and the journeys of the game and of the headless client steer predictively,
/// indoors and out. A caller adds what is its own on the result (its ghost pilot, its thinking thread) with <c>with</c>.
/// </summary>
public static class WalkRunnerOptions
{
    /// <summary>The milliseconds a frame may spend confirming a route (<c>RouteConfirmer</c>'s sliced confirm), so a long confirmation never stalls the net pump.</summary>
    public const double ConfirmBudgetMilliseconds = 2.0;

    /// <summary>The options of a live walk runner with the predictive steerings on (<see cref="NavRunnerOptions.PredictiveSteering"/>, <see cref="NavRunnerOptions.PredictiveOutdoors"/>).</summary>
    /// <param name="name">The runner's name, carried by its log lines and failure reasons.</param>
    /// <param name="confirmBudgetMilliseconds">The confirmation budget per step, usually <see cref="ConfirmBudgetMilliseconds"/>; null: unbounded, as the headless walk confirms.</param>
    public static NavRunnerOptions Live(string name, double? confirmBudgetMilliseconds = null)
    {
        var options = new NavRunnerOptions { Name = name, PredictiveSteering = true, PredictiveOutdoors = true };
        return confirmBudgetMilliseconds is { } budget ? options with { ConfirmBudgetMilliseconds = budget } : options;
    }

    /// <summary>All live route followers use the session's keys and the same body, door and creature rules.
    /// The host supplies its collision world, scheduling options and optional movement audit.</summary>
    public static NavRunner Create(IGameSessionView session, PlayerMovementController controller, INavPathSource source,
        RouteConfirmer? confirmer, NavRunnerOptions options, ILogSink log, Func<uint, float?>? setupRadius,
        Func<uint, float?>? setupExtent, MovementAudit? audit = null)
    {
        var objects = session.State.Objects;
        var self = session.State.Self.Guid;
        return new NavRunner(session.Actions.Move, new ControllerNavBody(controller), source, confirmer, audit, options, log,
            new HostileCreatureFeed(objects, self, log, setupRadius))
        {
            Doors = new SessionDoorFeed(session, log, setupExtent),
            BodyFeed = new NpcBodyFeed(objects, self, log, setupRadius),
        };
    }
}
