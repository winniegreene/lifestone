using System.Globalization;
using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Vitals;

/// <summary>One stop of a guarded walk by attackers: how far she stood from the walk's goal when it stopped, and what its fight-back did.</summary>
/// <param name="Metres">Her planar straight-line distance to the walk's goal when the walk was stopped.</param>
/// <param name="Casts">The fight-back's casts.</param>
/// <param name="Kills">The fight-back's kills.</param>
/// <param name="RouteMetres">The metres of way left to the goal then: the land's (<see cref="WalkStops.RouteLeft"/>), or a dungeon's rooms'; null when no way was known.</param>
public readonly record struct WalkStop(double Metres, int Casts, int Kills, double? RouteMetres = null);

/// <summary>The rule's answer: retreat or fight on, in words with its numbers.</summary>
/// <param name="Retreat">True: the walk retreats (<c>why=cap</c>).</param>
/// <param name="Why">The answer in words.</param>
public readonly record struct WalkStopVerdict(bool Retreat, string Why);

/// <summary>
/// M6 14 the crowded passage (live ladder44, the Crater Pathway 0x01A7, 2026-11-16 22:26:23-22:30:07 UTC: the walk to the Surface portal's front was stopped 8 times by Jibrit, Kilif and Zofrit Zefirs and Dark Wisps; every fight-back killed what it cast
/// at, 24 casts for 24 kills; she stood 457, 285, 268, 266, 255, 182, 165 and 95 m from the front at the stops, gaining each time; the fixed cap of 8 stops recalled her 95 m short of the portal while the guard read her race winning, then holding):
/// a walk's stops by attackers are judged by progress and by the fight, not by their count. Pure. The safety lines (her health under the derived retreat line, her mana at the way out's reserve) stand as before and are read elsewhere.
/// <list type="bullet">
/// <item><b>Stalled</b>: over the last window of stops she gained under <see cref="RunPast.BlockedGainMetres"/> on the goal (the walk is not getting through): retreat, unless the fight-backs of those stops killed and she
/// gained over the long window, twice that (fewer stops than that: she fights on). A crowded approach pulls her back while she wins: sprint 18's walk to the Tusker Armory's front stood 228, 174, 135, 98, 106 and 108 m from it
/// with kills at every window, and the short window recalled her at 111 m (lifestone.log 2026-11-24 02:51:59 UTC).</item>
/// <item><b>Not winning</b>: the last window's fight-backs cast and killed nothing (attackers her casts do not kill): retreat.</item>
/// <item>Else she fights on: the walk is gaining ground and the fight-backs kill.</item>
/// </list>
/// The gain is read in route metres left when every stop it compares knows them, else in the straight line, and the verdict names which. A route that first bends away from the goal reads as lost ground in the straight line:
/// the walk to Tusker Lacuna's entry, a 4,623.9 m route by the ground's walk proof, read -151.8 m in the straight line over six stops (2,020 m then, 2,172 m now) and retreated (lifestone.log 2026-12-03 23:16:05 UTC).
/// The window is her settings file's tries before she moves on (<c>OwnerFigures.TriesBeforeMovingOn</c>), which the caller passes; with fewer stops she fights on. A distance not read (no goal, no position) falls back to the count
/// cap the caller names.
/// </summary>
public static class WalkStops
{
    /// <summary>The longer window a stall is read over while the fight-backs kill: twice <paramref name="window"/>.</summary>
    /// <param name="window">The stops the rule reads back over.</param>
    public static int LongWindow(int window) => 2 * window;

    /// <summary>The verdict's words for a gain read in route metres left.</summary>
    public const string ByRoute = "by route metres left";

    /// <summary>The verdict's words for a gain read in the straight line.</summary>
    public const string ByStraightLine = "by straight line, no route";

    [ThreadStatic]
    private static WorldRouteSearch? t_search;

    /// <summary>
    /// The route metres left from her to the walk's goal over the land graph (<see cref="WorldRouteSearch.MetresLeft"/>), or null when no route is known: no graph, an end in no outdoor cell, or land that does not join them.
    /// The graph's route is the land's shortest way from where she stands, worked out again at each stop, not the walker's plan of the moment. A replan of the walk (a horizon, a reroute round a group) leaves it unchanged, so a longer
    /// plan never reads as lost ground; only her place moves it.
    /// </summary>
    /// <param name="land">The land graph, <see cref="LandGraph.Routes"/> in play.</param>
    /// <param name="fromCell">Her cell.</param>
    /// <param name="from">Her planar global position.</param>
    /// <param name="goalCell">The goal's cell.</param>
    /// <param name="goal">The goal's planar global position.</param>
    public static double? RouteLeft(WorldRoutes? land, uint fromCell, Vector2 from, uint goalCell, Vector2 goal)
    {
        if (land is null || !LandDefs.IsOutdoorCell(fromCell) || !LandDefs.IsOutdoorCell(goalCell))
        {
            return null;
        }

        var search = t_search is { } s && ReferenceEquals(s.Routes, land) ? s : t_search = new WorldRouteSearch(land); // a search is not thread-safe: one a thread
        return search.MetresLeft(NavPoint.FromGlobal(from, 0f), NavPoint.FromGlobal(goal, 0f));
    }

    /// <summary>The verdict at a new stop, <paramref name="metresNow"/> from the goal, after <paramref name="stops"/> (the earlier stops, first first).</summary>
    /// <param name="stops">The walk's earlier stops.</param>
    /// <param name="metresNow">Her straight-line distance to the goal now.</param>
    /// <param name="window">The stops the rule reads back over: her settings file's tries before she moves on.</param>
    /// <param name="routeNow">The route metres left now; null when no route is known.</param>
    public static WalkStopVerdict Judge(IReadOnlyList<WalkStop> stops, double metresNow, int window, double? routeNow = null)
    {
        ArgumentNullException.ThrowIfNull(stops);
        ArgumentOutOfRangeException.ThrowIfLessThan(window, 1);
        var c = CultureInfo.InvariantCulture;
        var longWindow = LongWindow(window);
        if (stops.Count < window)
        {
            return new(false, string.Create(c, $"stop {stops.Count + 1}, {routeNow ?? metresNow:0} m from the goal {(routeNow is null ? ByStraightLine : ByRoute)}: fewer than {window} stops to judge"));
        }

        // one measure for the whole verdict: the route only when now and every stop it compares against know it
        var byRoute = routeNow is not null && stops[^window].RouteMetres is not null && (stops.Count < longWindow || stops[^longWindow].RouteMetres is not null);
        var by = byRoute ? ByRoute : ByStraightLine;
        double Left(WalkStop s) => byRoute ? s.RouteMetres!.Value : s.Metres;
        var now = byRoute ? routeNow!.Value : metresNow;

        var back = stops[^window];
        var gained = Left(back) - now;
        var recent = stops.Skip(stops.Count - window).ToList();
        var (casts, kills) = (recent.Sum(s => s.Casts), recent.Sum(s => s.Kills));
        if (gained < RunPast.BlockedGainMetres && kills > 0)
        {
            if (stops.Count < longWindow)
            {
                return new(false, string.Create(c, $"held but winning: {gained:0.#} m gained over the last {window} stops {by} ({Left(back):0} m then, {now:0} m now), their fight-backs {kills} kill(s) in {casts} cast(s); fewer than {longWindow} stops to judge the stall: she fights on"));
            }

            var longBack = stops[^longWindow];
            var longGained = Left(longBack) - now;
            if (longGained >= RunPast.BlockedGainMetres)
            {
                return new(false, string.Create(c, $"held but winning: {gained:0.#} m gained over the last {window} stops, {longGained:0} m over the last {longWindow} {by} ({Left(longBack):0} m then, {now:0} m now), their fight-backs {kills} kill(s) in {casts} cast(s): she fights on"));
            }

            return new(true, string.Create(c, $"stalled: {longGained:0.#} m gained on the goal over the last {longWindow} stops {by} ({Left(longBack):0} m then, {now:0} m now; under {RunPast.BlockedGainMetres:0} m), though the fight-backs kill"));
        }

        if (gained < RunPast.BlockedGainMetres)
        {
            return new(true, string.Create(c, $"stalled: {gained:0.#} m gained on the goal over the last {window} stops {by} ({Left(back):0} m then, {now:0} m now; under {RunPast.BlockedGainMetres:0} m)"));
        }

        if (kills == 0)
        {
            return new(true, string.Create(c, $"not winning: the last {window} fight-backs made {casts} cast(s) and no kill"));
        }

        return new(false, string.Create(c, $"gaining: {gained:0} m on the goal over the last {window} stops {by} ({Left(back):0} m then, {now:0} m now), their fight-backs {kills} kill(s) in {casts} cast(s): she fights on"));
    }
}
