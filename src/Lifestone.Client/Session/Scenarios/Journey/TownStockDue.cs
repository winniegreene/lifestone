using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Data.Magic;
using Lifestone.Client.Session.Travel;
using Lifestone.ServerTools;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>A town stock stop that is due at a door: the place it is made from, the town, the vendor and the wares.</summary>
/// <param name="Place">The travel place of the door (the Town Network).</param>
/// <param name="Town">The vendor's town.</param>
/// <param name="Vendor">The vendor's name.</param>
/// <param name="Wares">The names of the wares the stop buys.</param>
public sealed record DueTownStop(string Place, string Town, string Vendor, IReadOnlyList<string> Wares);

/// <summary>One vendor's stop as read at a door: the plan of its lines, the two portals, the gate's refusal, and the orders the stop makes (none when nothing is due or the gate refuses).</summary>
/// <param name="Edges">The portals into the town and back.</param>
/// <param name="Stop">The lines' stop plan.</param>
/// <param name="Into">The portal into the town.</param>
/// <param name="Back">The portal back.</param>
/// <param name="Gate">The gate's refusal at the level, or null.</param>
/// <param name="Orders">The orders the stop makes.</param>
public sealed record TownStockRead((TravelEdge Into, TravelEdge Back) Edges, TownStockStopPlan Stop, RungPortal Into, RungPortal Back, string? Gate, IReadOnlyList<TownStockOrder> Orders);

/// <summary>
/// The one read of whether a town stock stop is due at a door: <see cref="RungChangeStation"/>'s stop makes it after a hop, and <see cref="HubGemRule"/> asks it before the gem skips the door. Docs: docs/session.md, the routing section.
/// </summary>
public static class TownStockDue
{
    /// <summary>One vendor's stop read at <paramref name="place"/>; null when the vendor's town is not reached from and left to that place by one portal each.</summary>
    /// <param name="lines">The vendor's lines.</param>
    /// <param name="place">The travel place of the door.</param>
    /// <param name="level">The character's level.</param>
    /// <param name="ground">The ground.</param>
    /// <param name="state">The read model.</param>
    /// <param name="facts">The run's facts.</param>
    /// <param name="spells">The spell table, or null.</param>
    /// <param name="ditch">The stamina dance covers her mana (<see cref="DrinkDitch"/>).</param>
    /// <param name="danceWhy">Why, when it does.</param>
    /// <param name="routes">The travel file.</param>
    public static TownStockRead? Read(IReadOnlyList<TownStockLine> lines, string place, int level, HuntingGround ground, GameState state, JourneyFacts facts, IReadOnlyDictionary<uint, SpellInfo>? spells, bool ditch, string? danceWhy, TravelRoutes routes)
    {
        if (TownStock.EdgesOf(lines[0], place, routes) is not { } edges)
        {
            return null;
        }

        var stop = TownStock.StopPlan(lines, ground, state, facts, spells, ditch, danceWhy);
        var into = RungPortal.Of(edges.Into, routes);
        var back = RungPortal.Of(edges.Back, routes);
        var gate = into.Refusal(level) ?? back.Refusal(level);
        var orders = gate is null ? stop.Verdicts.Where(v => v.Kind == TownStockKind.Due).Select(v => new TownStockOrder(v.Line, v.Count)).ToList() : [];
        return new TownStockRead(edges, stop, into, back, gate, orders);
    }

    /// <summary>The stops due now at the doors of a way out, one for each place and vendor whose stop the station would make there.</summary>
    /// <param name="ground">The ground.</param>
    /// <param name="level">The character's level.</param>
    /// <param name="state">The read model.</param>
    /// <param name="facts">The run's facts.</param>
    /// <param name="spells">The spell table, or null.</param>
    /// <param name="routes">The travel file.</param>
    public static IReadOnlyList<DueTownStop> Now(HuntingGround ground, int level, GameState state, JourneyFacts facts, IReadOnlyDictionary<uint, SpellInfo>? spells, TravelRoutes routes)
    {
        var stock = SupplyLines.Town(state, ground);
        if (stock.Count == 0)
        {
            return [];
        }

        var ditch = DrinkDitch.Now(state, spells, out var danceWhy);
        var due = new List<DueTownStop>();
        foreach (var vendor in stock.Select(l => l.Vendor.Guid).Distinct())
        {
            var lines = stock.Where(l => l.Vendor.Guid == vendor).ToList();
            foreach (var place in routes.Places)
            {
                if (Read(lines, place.Key, level, ground, state, facts, spells, ditch, danceWhy, routes) is { Orders.Count: > 0 } read)
                {
                    due.Add(new DueTownStop(place.Key, lines[0].Town, lines[0].Vendor.Name, [.. read.Orders.Select(o => o.Line.Name)]));
                }
            }
        }

        return due;
    }
}
