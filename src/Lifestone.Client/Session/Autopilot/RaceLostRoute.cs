using System.Globalization;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>What a race lost on a rung change out came to (<see cref="RaceLostRoute.Note"/>).</summary>
public enum RaceLostOutcome
{
    /// <summary>The route under way was not known: nothing was remembered (a loud named TODO).</summary>
    Unknown,

    /// <summary>The route is remembered as lost and the next way out takes another admitted route.</summary>
    OtherRoute,

    /// <summary>Every admitted route of the ground has lost a race this run: the ground's crossing is given up for one buff cycle (docs/session.md section 213.4), and the ladder's way out holds it.</summary>
    GivenUp,

    /// <summary>
    /// As <see cref="GivenUp"/>, under <c>--autopilot-rung-holds=report</c>: the named exception to report-only (the owner's ruling of 2026-11-22; before it the ground was not given up there and the next way out took a lost route
    /// again): the crossing is given up for one buff cycle all the same (<see cref="JourneyFacts.AbandonApproachOverReport"/>), the ladder's way out holds it by name and she hunts her current ground.
    /// </summary>
    GivenUpOverReport,
}

/// <summary>What <see cref="RaceLostRoute.Note"/> decided, with its lines (each a warning or not).</summary>
/// <param name="Outcome">The outcome.</param>
/// <param name="Ground">The ground's key, or null when the route was not known.</param>
/// <param name="Route">The route the race was lost on, or null.</param>
/// <param name="Next">The route the next way out takes, or null.</param>
/// <param name="Lines">The check before, the act and the check after, in order.</param>
public sealed record RaceLostDecision(RaceLostOutcome Outcome, string? Ground, string? Route, string? Next, IReadOnlyList<(bool Warn, string Text)> Lines);

/// <summary>
/// m6-race-lost-route (sprint run 10, 2026-11-21: the Holding's approach from the Barracks drop lost its race to Reapers at 09:02:21, 09:14:23 and 09:24:50 UTC, each attempt by the same route, by-facility-hub-barracks: 1,654 s and 0 kills,
/// <c>the race is lost at health ... 'Reaper' 11.9/s ... 21 alive</c>). A race lost on a rung change out (the survival layer's <c>losing-race</c> leave, <see cref="AutopilotScenario"/>) is a fact of the route it ran, read by the next attempt.
/// Check, act, check, one line each:
/// <list type="bullet">
/// <item><b>Check before:</b> the route under way (<see cref="JourneyFacts.RouteOut"/>, set by the rung change's plan out). None known: the loud <c>TODO(m6-race-lost-route-unknown)</c>, and nothing is remembered.</item>
/// <item><b>Act:</b> the route is remembered as lost for the run (<see cref="JourneyFacts.RouteRaceLost"/>, which also marks it failed): the next rung change plans the ground's next admitted route first (<see cref="TravelRoutes.FirstAdmitted"/>'s
/// <c>avoid</c>, docs/session.md section 96).</item>
/// <item><b>Check after:</b> the choice the next way out makes, read now from home (<see cref="TravelRoutes.StartPlace"/>: the leave recalls her there) at her level, with the ground's entry gate. Another route that has not lost a race: named.
/// None left: the ground's crossing is given up for one buff cycle (<see cref="JourneyFacts.AbandonApproach"/>), so the ladder's next way out holds the ground by name (<c>approach-abandoned:</c>) and the rung stays where it was. Under
/// <c>--autopilot-rung-holds=report</c> (that option's rule: nothing but her level holds a rung) this is the one named exception (the owner's ruling of 2026-11-22; sprint run 10 took the lost route again after each leave): with every
/// admitted route lost this run the crossing is given up all the same (<see cref="JourneyFacts.AbandonApproachOverReport"/>), and the way out's report-only read lets that one hold stand (<c>AutopilotScenario.ApproachForRung</c>): she
/// hunts her current ground.</item>
/// </list>
/// Nothing here is a number: the routes and their gates are the travel file's, the level is hers. Not retail: Lifestone's own.
/// </summary>
public static class RaceLostRoute
{
    /// <summary>The loud name of a lost race whose route is not known.</summary>
    public const string UnknownTodo = "TODO(m6-race-lost-route-unknown)";

    /// <summary>The lines' prefix.</summary>
    public const string Prefix = "race_lost_route: ";

    /// <summary>Records the lost race and decides what the next way out does (see the class's summary).</summary>
    /// <param name="facts">The run's journey facts.</param>
    /// <param name="routes">The travel file.</param>
    /// <param name="level">Her level now.</param>
    /// <param name="reportOnly">True under <c>--autopilot-rung-holds=report</c>.</param>
    /// <param name="why">The race's numbers in words.</param>
    public static RaceLostDecision Note(JourneyFacts facts, TravelRoutes routes, int level, bool reportOnly, string why)
    {
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(routes);
        var lines = new List<(bool, string)>();
        if (facts.RouteOut is not { } under)
        {
            lines.Add((true, $"{UnknownTodo}: survival: travel: the race is lost on a rung change out whose route is not known: nothing is remembered ({why})"));
            return new RaceLostDecision(RaceLostOutcome.Unknown, null, null, null, lines);
        }

        var (ground, route) = under;
        lines.Add((true, $"{Prefix}check before: the race is lost on route {route} of {ground} (the rung change out under way): {why}"));
        facts.RouteRaceLost(ground, route, why);
        var lost = facts.RaceLostOf(ground);
        var lostWords = string.Join(", ", lost.Keys.Order(StringComparer.Ordinal));
        lines.Add((true, $"{Prefix}act: route {route} of {ground} is remembered as lost for the run (lost: {lostWords})"));
        var entry = GroundCatalog.TryGet(ground)?.Entry;
        var next = routes.FirstAdmitted(ground, level, entry?.MinLevel, entry?.MaxLevel, facts.FailedRoutesOf(ground), routes.StartPlace);
        if (next.Route is { } other && !lost.ContainsKey(other.Key))
        {
            lines.Add((false, string.Create(CultureInfo.InvariantCulture, $"{Prefix}check after: the next way out to {ground} at level {level} takes route {other.Key}, not a route lost this run")));
            return new RaceLostDecision(RaceLostOutcome.OtherRoute, ground, route, other.Key, lines);
        }

        var giveUp = string.Create(CultureInfo.InvariantCulture, $"the race was lost on every route of {ground} that admits level {level} ({lostWords}) this run; the last on {route}: {why}");
        if (reportOnly)
        {
            // m6-race-lost-route (the owner's ruling of 2026-11-22): the named exception to report-only: a crossing whose every admitted route lost its race this run is given up all the same, and she hunts her current ground
            facts.AbandonApproachOverReport(ground, giveUp);
            var held = facts.AbandonedOverReportOf(ground) is not null && facts.ApproachAbandonedOf(ground) is not null;
            lines.Add((true, $"{Prefix}check after: report only (--autopilot-rung-holds=report), but a race lost on every admitted route is its named exception (the owner's ruling of 2026-11-22): "
                + (held
                    ? $"the crossing to {ground} is given up for one buff cycle all the same, so the ladder's next way out holds it (approach-abandoned) and she hunts her current ground; the next way out would have taken {next.Route?.Key ?? "no route"}, a route lost this run: {giveUp}"
                    : $"TODO(m6-race-lost-report-exception): the run's facts do not read the crossing to {ground} as given up after the act, so the next way out may take a lost route again: {giveUp}")));
            return new RaceLostDecision(RaceLostOutcome.GivenUpOverReport, ground, route, null, lines);
        }

        facts.AbandonApproach(ground, giveUp);
        lines.Add((true, $"{Prefix}check after: no route of {ground} is left that has not lost its race: the crossing is given up for one buff cycle, and the ladder's next way out holds it (approach-abandoned): {giveUp}"));
        return new RaceLostDecision(RaceLostOutcome.GivenUp, ground, route, null, lines);
    }
}
