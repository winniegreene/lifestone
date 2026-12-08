using System.Globalization;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;
using Lifestone.Client.World;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>What a race lost on a rung change out came to (<see cref="RaceLostRoute.Note"/>).</summary>
public enum RaceLostOutcome
{
    /// <summary>The route under way was not known: nothing was remembered (a loud named TODO).</summary>
    Unknown,

    /// <summary>The route is remembered as lost and the next way out takes another admitted route.</summary>
    OtherRoute,

    /// <summary>Every other admitted route passes where the race was lost and none is cheaper: the route is kept, neither lost nor failed, and the next way out takes it again.</summary>
    Kept,

    /// <summary>Every admitted route of the ground has lost a race this run: the ground's crossing is given up for one buff cycle (docs/session.md section 213.4), and the ladder's way out holds it.</summary>
    GivenUp,

    /// <summary>
    /// As <see cref="GivenUp"/>, under <c>gates = ignore</c>: the named exception to report-only (the owner's ruling of 2026-11-22; before it the ground was not given up there and the next way out took a lost route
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
public sealed record RaceLostDecision(RaceLostOutcome Outcome, string? Ground, string? Route, string? Next, IReadOnlyList<(bool Warn, string Text)> Lines)
{
    /// <summary>The choice in a player's words for the HUD's story, or null when the decision has none of its own.</summary>
    public string? Plain { get; init; }
}

/// <summary>
/// m6-race-lost-route (sprint run 10, 2026-11-21: the Holding's approach from the Barracks drop lost its race to Reapers at 09:02:21, 09:14:23 and 09:24:50 UTC, each attempt by the same route, by-facility-hub-barracks: 1,654 s and 0 kills,
/// <c>the race is lost at health ... 'Reaper' 11.9/s ... 21 alive</c>). A race lost on a rung change out (the survival layer's <c>losing-race</c> leave, <see cref="AutopilotScenario"/>) is a fact of the route it ran, read by the next attempt.
/// Check, act, check, one line each:
/// <list type="bullet">
/// <item><b>Check before:</b> the route under way (<see cref="JourneyFacts.RouteOut"/>, set by the rung change's plan out). None known: the loud <c>TODO(m6-race-lost-route-unknown)</c>, and nothing is remembered.</item>
/// <item><b>Act:</b> the route is remembered as lost for the run (<see cref="JourneyFacts.RouteRaceLost"/>, which also marks it failed): the next rung change plans the ground's next admitted route first (<see cref="TravelRoutes.FirstAdmitted"/>'s
/// <c>avoid</c>, docs/session.md section 96). The one exception (<see cref="Judge"/>): when every other admitted route passes where the race was lost and none is cheaper (<see cref="RoutePrice"/>), the route is kept
/// (<see cref="RaceLostOutcome.Kept"/>): a switch would meet the same place by a dearer way.</item>
/// <item><b>Check after:</b> the choice the next way out makes, read now from home (<see cref="TravelRoutes.StartPlace"/>: the leave recalls her there) at her level, with the ground's entry gate. Another route that has not lost a race: named.
/// None left: the ground's crossing is given up for one buff cycle (<see cref="JourneyFacts.AbandonApproach"/>), so the ladder's next way out holds the ground by name (<c>approach-abandoned:</c>) and the rung stays where it was. Under
/// <c>gates = ignore</c> (that option's rule: nothing but her level holds a rung) this is the one named exception (the owner's ruling of 2026-11-22; sprint run 10 took the lost route again after each leave): with every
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

    /// <summary>The loud name of a lost race whose place is not known: the route is remembered as lost, the rule before the place was read.</summary>
    public const string PlaceTodo = "TODO(m6-race-lost-place)";

    /// <summary>The reach round where the race was lost that a route's path passes within: the race's own reach for the attackers it counts (<see cref="HostileReach.DefaultMetres"/>).</summary>
    public const double PlaceReachMetres = HostileReach.DefaultMetres;

    /// <summary>Records the lost race and decides what the next way out does (see the class's summary).</summary>
    /// <param name="facts">The run's journey facts.</param>
    /// <param name="routes">The travel file.</param>
    /// <param name="level">Her level now.</param>
    /// <param name="reportOnly">True under <c>gates = ignore</c>.</param>
    /// <param name="why">The race's numbers in words.</param>
    /// <param name="at">Where she stood when the race was lost, or null when not known.</param>
    public static RaceLostDecision Note(JourneyFacts facts, TravelRoutes routes, int level, bool reportOnly, string why, CellPosition? at = null)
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
        lines.Add((true, $"{Prefix}check before: the race is lost on route {route} of {ground} (the rung change out under way){(at is { } where ? $" at {where}" : string.Empty)}: {why}"));
        var entry = GroundCatalog.TryGet(ground)?.Entry;
        var place = GroundCatalog.TryGet(ground)?.Name ?? ground;
        var judged = Judge(facts, routes, ground, route, level, entry, at);
        if (judged.Keep is { } keep)
        {
            var times = facts.RouteRaceKept(ground, route);
            lines.Add((true, string.Create(CultureInfo.InvariantCulture, $"{Prefix}act: route {route} of {ground} is kept, not remembered as lost ({times} race(s) lost on it and kept this run): {judged.Words}")));
            var again = routes.FirstAdmitted(ground, level, entry?.MinLevel, entry?.MaxLevel, facts.FailedRoutesOf(ground), routes.StartPlace);
            if (string.Equals(again.Route?.Key, route, StringComparison.Ordinal))
            {
                lines.Add((false, string.Create(CultureInfo.InvariantCulture, $"{Prefix}check after: the next way out to {ground} at level {level} takes route {route} again")));
                return new RaceLostDecision(RaceLostOutcome.Kept, ground, route, route, lines) { Plain = AutopilotPlain.SameWayAfterFallBack(place, keep.Mine.Metres, keep.Other.Metres) };
            }

            lines.Add((true, string.Create(CultureInfo.InvariantCulture, $"TODO(m6-race-lost-route-kept): {Prefix}check after: route {route} of {ground} was kept, but the next way out at level {level} reads {again.Route?.Key ?? again.Stop ?? "no route"}")));
            return new RaceLostDecision(RaceLostOutcome.Kept, ground, route, again.Route?.Key, lines);
        }

        facts.RouteRaceLost(ground, route, why);
        var lost = facts.RaceLostOf(ground);
        var lostWords = string.Join(", ", lost.Keys.Order(StringComparer.Ordinal));
        lines.Add((true, $"{Prefix}act: route {route} of {ground} is remembered as lost for the run (lost: {lostWords}): {judged.Words}"));
        var next = routes.FirstAdmitted(ground, level, entry?.MinLevel, entry?.MaxLevel, facts.FailedRoutesOf(ground), routes.StartPlace);
        if (next.Route is { } other && !lost.ContainsKey(other.Key))
        {
            lines.Add((false, string.Create(CultureInfo.InvariantCulture, $"{Prefix}check after: the next way out to {ground} at level {level} takes route {other.Key}, not a route lost this run")));
            return new RaceLostDecision(RaceLostOutcome.OtherRoute, ground, route, other.Key, lines) { Plain = AutopilotPlain.OtherWayAfterFallBack(place) };
        }

        var giveUp = string.Create(CultureInfo.InvariantCulture, $"the race was lost on every route of {ground} that admits level {level} ({lostWords}) this run; the last on {route}: {why}");
        if (reportOnly)
        {
            // m6-race-lost-route (the owner's ruling of 2026-11-22): the named exception to report-only: a crossing whose every admitted route lost its race this run is given up all the same, and she hunts her current ground
            facts.AbandonApproachOverReport(ground, giveUp);
            var held = facts.AbandonedOverReportOf(ground) is not null && facts.ApproachAbandonedOf(ground) is not null;
            lines.Add((true, $"{Prefix}check after: report only (the settings file's gates = ignore), but a race lost on every admitted route is its named exception (the owner's ruling of 2026-11-22): "
                + (held
                    ? $"the crossing to {ground} is given up for one buff cycle all the same, so the ladder's next way out holds it (approach-abandoned) and she hunts her current ground; the next way out would have taken {next.Route?.Key ?? "no route"}, a route lost this run: {giveUp}"
                    : $"TODO(m6-race-lost-report-exception): the run's facts do not read the crossing to {ground} as given up after the act, so the next way out may take a lost route again: {giveUp}")));
            return new RaceLostDecision(RaceLostOutcome.GivenUpOverReport, ground, route, null, lines);
        }

        facts.AbandonApproach(ground, giveUp);
        lines.Add((true, $"{Prefix}check after: no route of {ground} is left that has not lost its race: the crossing is given up for one buff cycle, and the ladder's next way out holds it (approach-abandoned): {giveUp}"));
        return new RaceLostDecision(RaceLostOutcome.GivenUp, ground, route, null, lines);
    }

    /// <summary>
    /// Whether the lost route is kept, with the reason in words either way. Kept only when where she stood is known, the route has not failed on a hop this run, and every other admitted route from home that has not lost a race
    /// passes within <see cref="PlaceReachMetres"/> of the place with none cheaper on every count (<see cref="RoutePrice.CheaperThan"/>). A route that keeps clear of the place means the race was lost on the route's own stretch: it is lost.
    /// </summary>
    private static (Keeping? Keep, string Words) Judge(JourneyFacts facts, TravelRoutes routes, string ground, string route, int level, GroundEntry? entry, CellPosition? at)
    {
        if (at is not { } where)
        {
            return (null, $"where the race was lost is not known ({PlaceTodo}): the next admitted route is taken");
        }

        if (routes.RoutesFor(ground).FirstOrDefault(r => string.Equals(r.Key, route, StringComparison.Ordinal)) is not { } lostRoute)
        {
            return (null, $"route {route} is not among the travel file's routes of {ground}: nothing to price");
        }

        if (facts.FailedRoutesOf(ground).Contains(route))
        {
            return (null, $"route {route} failed on a hop this run");
        }

        var lost = facts.RaceLostOf(ground);
        var failed = facts.FailedRoutesOf(ground);
        var others = routes.RoutesFor(ground)
            .Where(r => !string.Equals(r.Key, route, StringComparison.Ordinal) && string.Equals(r.Start, routes.StartPlace, StringComparison.Ordinal) && r.Admits(level, entry?.MinLevel, entry?.MaxLevel) && !lost.ContainsKey(r.Key) && !failed.Contains(r.Key))
            .Select(r => RoutePrice.Of(routes, r, level))
            .ToList();
        if (others.Count == 0)
        {
            return (null, string.Create(CultureInfo.InvariantCulture, $"no other route of {ground} admits level {level} that has not lost a race or failed this run"));
        }

        var mine = RoutePrice.Of(routes, lostRoute, level);
        string Near(RoutePrice p) => p.NearestMetres(where.CellId, where.Local) is { } d ? string.Create(CultureInfo.InvariantCulture, $"{d:0.#} m") : "never in its frame";
        var prices = string.Join(", ", others.Select(p => p.ToString()));
        if (others.FirstOrDefault(p => p.NearestMetres(where.CellId, where.Local) is not { } d || d > PlaceReachMetres) is { } clear)
        {
            return (null, string.Create(CultureInfo.InvariantCulture, $"{clear.Route} keeps clear of where it was lost ({Near(clear)} from its path, past the {PlaceReachMetres:0} m reach; {route} {Near(mine)}): the race was lost on {route}'s own stretch; {mine} against {prices}"));
        }

        var passes = string.Join(", ", others.Select(p => $"{p.Route} {Near(p)}"));
        if (others.FirstOrDefault(p => p.CheaperThan(mine)) is { } cheaper)
        {
            return (null, $"every other route passes where it was lost too ({passes}), and {cheaper.Route} is cheaper on every count: {cheaper} against {mine}");
        }

        var nearest = others.MinBy(p => p.Metres)!;
        var order = others.All(mine.CheaperThan) ? "the cheaper stays" : "no other is cheaper on every count, so the travel file's order keeps it";
        return (new Keeping(mine, nearest), string.Create(CultureInfo.InvariantCulture, $"the race was lost {Near(mine)} from its path, and every other admitted route passes the same place within the {PlaceReachMetres:0} m reach ({passes}): a switch keeps no clear of it; {order}: {mine} against {prices}"));
    }

    /// <summary>The kept route's price and the shortest other's, for the HUD's words.</summary>
    private sealed record Keeping(RoutePrice Mine, RoutePrice Other);
}
