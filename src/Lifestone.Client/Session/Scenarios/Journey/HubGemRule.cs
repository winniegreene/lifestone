using System.Globalization;
using Lifestone.Client.Session.Travel;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// The Facility Hub Portal Gem as one more leg of the shared planner (<c>--hub-gem</c>, on by default): where a plan's hops reach the Facility Hub, a held gem whose cooldown is clear replaces every leg up to that hop
/// when its cost is lower than theirs. ACE refuses the gem only while the PK timer runs, or while she is busy, teleporting or in the air (Gem.cs ActOnUse; WorldObject_Magic.cs HandleCastSpell_PortalSending); it asks nothing of the place.
/// The costs are <see cref="LegCost"/>'s. Docs: docs/session.md, the routing section.
/// </summary>
public static class HubGemRule
{
    /// <summary>True when the shortcut gem may be planned: the option is on, the pack holds it and its cooldown has run out.</summary>
    /// <param name="on">The option.</param>
    /// <param name="gem">The gem, or null.</param>
    /// <param name="held">The pack holds it.</param>
    /// <param name="now">The clock second.</param>
    /// <param name="usedAt">The clock second of its last use this run, or null.</param>
    public static bool Ready(bool on, TravelGem? gem, bool held, double now, double? usedAt) =>
        on && gem is not null && held && (usedAt is not { } at || now - at >= gem.CooldownSeconds);

    /// <summary>The plan with its legs up to the first hop into the gem's place replaced by the gem, when the gem costs less; else the plan as it is. Both costs go in the plan's reason.</summary>
    /// <param name="plan">The plan by the route.</param>
    /// <param name="input">The plan's input.</param>
    /// <param name="routes">The travel file.</param>
    public static RungPlan Apply(RungPlan plan, RungRouteInput input, TravelRoutes routes)
    {
        if (input.ShortcutGem is not { } gem || plan.Stop is not null || routes.PlaceOf(gem.ReplacesHopsInto) is not { } place)
        {
            return plan;
        }

        var hub = -1;
        for (var i = 0; i < plan.Legs.Count && hub < 0; i++)
        {
            if (plan.Legs[i] is { Kind: RungLegKind.Hop, Portal: { Walk: false } p } && place.Landblocks.Contains((ushort)p.DestLandblock))
            {
                hub = i;
            }
        }

        if (hub < 0)
        {
            return plan;
        }

        // A town stock stop is made at the door a hop drops her at (RungChangeStation.TownStockStops); the gem skips every door up to the hub, so a stop due at one keeps the portals.
        foreach (var skippedLeg in plan.Legs.Take(hub + 1))
        {
            if (skippedLeg is { Kind: RungLegKind.Hop, Portal: { Walk: false } hop }
                && routes.PlaceOf(RungRoute.Hex((uint)hop.DestLandblock)) is { } door
                && input.DueTownStops?.FirstOrDefault(d => d.Place == door.Key) is { } stop)
            {
                return plan with { Why = $"{plan.Why}; hub gem: not planned, the town stock stop at {stop.Vendor} in {stop.Town} ({string.Join(", ", stop.Wares)}) is due at {door.Key}, which the gem skips: the portals" };
            }
        }

        var portals = LegCost.Of(plan.Legs.Take(hub + 1));
        var byGem = LegCost.GemSeconds;
        var skipped = string.Join(",", plan.Legs.Take(hub + 1).Select(l => l.KindName + ":" + l.Label));
        if (byGem >= portals)
        {
            return plan with { Why = string.Create(CultureInfo.InvariantCulture, $"{plan.Why}; hub gem: {gem.Name} {byGem:0.0} s, not under the portals' {portals:0.0} s ([{skipped}]): the portals") };
        }

        var leg = new RungLeg(RungLegKind.GemUse, gem.Key, Cell: gem.DestCell & 0xFFFF0000u, At: gem.DestOrigin);
        return plan with
        {
            Legs = [leg, .. plan.Legs.Skip(hub + 1)],
            Why = string.Create(CultureInfo.InvariantCulture, $"{plan.Why}; hub gem: {gem.Name} {byGem:0.0} s under the portals' {portals:0.0} s: it replaces [{skipped}]"),
        };
    }
}

/// <summary>
/// What a leg of a plan costs in seconds, for choosing between ways to the same place. Measured, from the live sprint run-fresh-m6r16 (cache/m6/sprint/run-fresh-m6r16/one-window.log): <c>rung_change_leg</c> holtburg-to-network
/// 82 m in 21.25 s (2026-12-12 16:28:33Z) and network-to-facility-hub 36 m in 16.5 s (16:28:50Z), a line through the two: 12.78 s a hop and 0.103 s a metre (the other samples of that log, 16.2 to 22.1 s, sit on it).
/// A Lifestone Recall is the log's <c>recall_s</c> 10.7 (2026-12-12 15:27:31Z).
/// </summary>
public static class LegCost
{
    /// <summary>The seconds a portal hop takes at no walk: its Use, the teleport and the arrival.</summary>
    public const double HopFixedSeconds = 12.78;

    /// <summary>The seconds a metre of the walk to a portal takes.</summary>
    public const double HopSecondsPerMetre = 0.103;

    /// <summary>The seconds of a Lifestone Recall.</summary>
    public const double LifestoneRecallSeconds = 10.7;

    /// <summary>
    /// The seconds of a gem's use: a hop's fixed seconds and no walk. ACE's gem teleports at once (HandleCastSpell_PortalSending has no delay; a recall has 2 s), and the Use needs no walk, so this is an upper bound.
    /// </summary>
    public const double GemSeconds = HopFixedSeconds;

    /// <summary>The seconds of <paramref name="legs"/>; a hop's walk is the straight line from the previous hop's drop when that is in the portal's landblock, else 0 (a lower bound).</summary>
    /// <param name="legs">The legs in order.</param>
    public static double Of(IEnumerable<RungLeg> legs)
    {
        var total = 0.0;
        RungPortal? previous = null;
        foreach (var leg in legs)
        {
            switch (leg.Kind)
            {
                case RungLegKind.LifestoneRecall:
                    total += LifestoneRecallSeconds;
                    previous = null;
                    break;
                case RungLegKind.Hop when leg.Portal is { } portal:
                    var metres = previous?.Drop is { } drop && (previous.DestLandblock == (portal.Cell >> 16)) ? System.Numerics.Vector2.Distance(new(drop.X, drop.Y), new(portal.Origin.X, portal.Origin.Y)) : 0;
                    total += HopFixedSeconds + (metres * HopSecondsPerMetre);
                    previous = portal;
                    break;
                case RungLegKind.GemUse:
                    total += GemSeconds;
                    previous = null;
                    break;
            }
        }

        return total;
    }
}
