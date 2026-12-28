using Lifestone.Client.Session.Scenarios;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>The player's sentences for the body-recovery rule (<see cref="BodyRecovery"/>).</summary>
public static partial class AutopilotPlain
{
    /// <summary>The first try at her body.</summary>
    /// <param name="place">Where she died.</param>
    public static string BodyFirstTry(string place) => $"Going back for her body in {place}: it holds what she dropped when she died.";

    /// <summary>A try failed and she works off her death's weakness first.</summary>
    /// <param name="place">Where her body lies.</param>
    /// <param name="why">The plain reason from <see cref="BodyWhy"/>.</param>
    /// <param name="ground">The ground she hunts meanwhile.</param>
    /// <param name="percentLeft">The weakness left, in percent.</param>
    public static string BodyBurn(string place, string why, string ground, int percentLeft) =>
        $"Could not get her body back from {place}: {why}. Hunting {ground} until her death's weakness wears off ({percentLeft}% left), then she tries again.";

    /// <summary>The second try at her body.</summary>
    /// <param name="place">Where her body lies.</param>
    /// <param name="weaknessGone">True when the weakness is gone, false when the body is about to decay.</param>
    public static string BodySecondTry(string place, bool weaknessGone) =>
        $"Going back for her body in {place} again: {(weaknessGone ? "her death's weakness is gone" : "it will soon decay")}.";

    /// <summary>She died again while an older body is owed.</summary>
    /// <param name="place">Where the older body lies.</param>
    public static string BodyDiedAgain(string place) => $"Died again: her older body in {place} is still the one she goes back for first.";

    /// <summary>The run ended because her body could not be got back.</summary>
    public const string BodyLostStop = "She could not get her body back, so the run ended.";

    /// <summary>The plain reason a try failed.</summary>
    /// <param name="end">How the try ended.</param>
    /// <param name="tripAbort">The named abort for <see cref="BodyTryEnd.Aborted"/>, or null.</param>
    /// <param name="diedOnTheWay">True when she died on the trip.</param>
    public static string BodyWhy(BodyTryEnd end, string? tripAbort, bool diedOnTheWay = false)
    {
        if (diedOnTheWay)
        {
            return "she died again on the way";
        }

        return end switch
        {
            BodyTryEnd.NotFound or BodyTryEnd.Rotted => "it was not where she died",
            BodyTryEnd.CorpseLost => "the trip kept failing",
            BodyTryEnd.Aborted when tripAbort is not null && tripAbort.StartsWith("health-under", StringComparison.Ordinal) => "her health ran low on the way",
            BodyTryEnd.Aborted when tripAbort is not null && tripAbort.StartsWith("trip-over", StringComparison.Ordinal) => "the trip took too long",
            BodyTryEnd.Aborted when tripAbort is not null && tripAbort.StartsWith("open-refused", StringComparison.Ordinal) => "it would not open",
            BodyTryEnd.Aborted when tripAbort is "gate-shut" or "approach" or "cell-unsafe" => "the way there is too dangerous for her now",
            BodyTryEnd.Aborted when tripAbort is DeathLegVerdict.TripAbortRoundShort => $"{KojiName}'s buffs would not last for what waits there",
            BodyTryEnd.Aborted when tripAbort is "corpse-off-route" or "no-runner" => "she has no way there",
            _ => "the trip kept failing",
        };
    }
}
