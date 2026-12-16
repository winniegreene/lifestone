using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Net.Session;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// The rung change's way-out mana need (docs/session.md, "Station preconditions"). The station's flat 20% (<see cref="RungChangeStation.NeedsOf"/>) is a floor; what the route casts before her next chance to refill is the real need.
/// The plan is the station's own (<see cref="RungRoute.Decide"/>); each recall or tie leg is priced from the spell table (<see cref="GearCasts.ManaCeiling"/>). Under the go-on rule
/// (<see cref="StationPreconditions.RouteManaMissGoesOn"/>) a mana miss above that cost is a named warning; a miss below it stays the stop, naming the spells.
/// </summary>
public sealed partial class AutopilotScenario
{
    private (uint Cost, string Spells)? _routeMana;

    /// <summary>The mana the way out's casts cost and their names, for a rung change out whose flat mana need stands; null for any other station or a route whose casts are not all in the spell table.</summary>
    private (uint Cost, string Spells)? RouteManaOf(AutopilotState state, StationSpec spec, StationNeeds needs)
    {
        if (state != AutopilotState.Travel || spec.Kind != StationKinds.RungChange || needs.MinManaPercent <= 0 || _session is not { } session || session.State.Phase != SessionPhase.InWorld
            || spec.Arguments.GetValueOrDefault(RungChangeStation.DirectionArgument) is not (null or "out"))
        {
            return null;
        }

        var input = AutopilotTravelRule.Input(session.State, _ground, _context.Facts, _context.Routes, RungDirection.Out, _context.Grounds, _context.Spells) with { FailedRoutes = _context.Facts.FailedRoutesOf(_ground.Key) };
        var plan = RungRoute.Decide(input, _context.Routes);
        if (plan.Stop is not null)
        {
            return null;
        }

        uint cost = 0;
        var names = new List<string>();
        foreach (var leg in plan.Legs)
        {
            if (leg.Spell == 0)
            {
                continue;
            }

            if (!_context.Spells.TryGetValue(leg.Spell, out var info))
            {
                return null;
            }

            var one = GearCasts.ManaCeiling(info, 0);
            cost += one;
            names.Add(string.Create(CultureInfo.InvariantCulture, $"{info.Name} ({one} mana)"));
        }

        return (cost, names.Count == 0 ? "no spell" : string.Join(", ", names));
    }

    /// <summary>The line of a way out gone on under the rule, or the stop's words when her mana is under the route's cost.</summary>
    private string RouteManaWords(IGameSessionView session, string verb) =>
        _routeMana is { } r ? string.Create(CultureInfo.InvariantCulture, $"the route casts {r.Spells}, {r.Cost} mana in all, and {ManaWords(session)}; {verb}") : string.Empty;
}
