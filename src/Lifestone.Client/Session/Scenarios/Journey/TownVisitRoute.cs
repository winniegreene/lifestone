using System.Globalization;
using System.Numerics;
using Lifestone.Client.Session.Grounds;
using Lifestone.Data.World;
using Lifestone.Data.Animation;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>When a stop of the town visit can be made: before the outfit search's answer, after it, or last of all (the trade note seller).</summary>
public enum TownStopPhase
{
    /// <summary>Nothing done here needs the outfit search's answer: the scrivener, a shop that only sells her supplies, the peas' buyer.</summary>
    Free,

    /// <summary>She may sell gear here or give an attuned piece back: the stop waits for the answer.</summary>
    Answer,

    /// <summary>A vendor whose only task is a buy the purse could not pay before the sales (<see cref="ResupplyBuy.Rest"/>), or a healer with such a buy of kits or drinks, whatever loot he takes: after every gear sale, so the coin they brought pays it.</summary>
    Rest,

    /// <summary>The trade note seller: after every sale, so the notes take the coin the sales brought.</summary>
    Notes,
}

/// <summary>What the town visit does at one vendor, before the stops are merged: any of the peas' sale, the buys, a gear sale, an attuned piece's return and the notes.</summary>
/// <param name="Vendor">The vendor (or the NPC who takes an attuned piece back).</param>
/// <param name="Buys">The lines bought here.</param>
/// <param name="Peas">She sells her peas here.</param>
/// <param name="Gear">She may sell gear here: the outfit search's sale list is asked at this stop.</param>
/// <param name="Return">An attuned piece goes back to this NPC.</param>
/// <param name="Notes">She changes her coin into trade notes here.</param>
/// <param name="Trade">She sells here the loot the armour math never weighs (trade goods, gems, weapons: not armour or jewellery), which needs no outfit answer: the stop comes first when the purse cannot pay the buys, but for a healer whose own wares wait for the coin.</param>
/// <param name="Swap">The Sack's swap is done here: its Pack is sold here and the empty Sack goes here. It needs every focus held, so its stop comes after the stops that buy one.</param>
/// <param name="Foci">A focus is bought here.</param>
/// <param name="Ust">An Ust is bought here, to salvage with.</param>
public sealed record TownStopNeed(GroundVendor Vendor, IReadOnlyList<ResupplyBuy> Buys, bool Peas = false, bool Gear = false, bool Return = false, bool Notes = false, bool Trade = false, bool Swap = false, bool Foci = false, bool Ust = false);

/// <summary>One stop of the visit's one walk: every need of one vendor, merged, and when it can be made.</summary>
/// <param name="Vendor">The vendor.</param>
/// <param name="Buys">Every line bought here.</param>
/// <param name="Peas">She sells her peas here.</param>
/// <param name="Gear">She may sell gear here.</param>
/// <param name="Return">An attuned piece goes back here.</param>
/// <param name="Notes">She buys trade notes here.</param>
/// <param name="Phase">When the stop can be made.</param>
/// <param name="Trade">She sells the loot the armour math never weighs here, before the answer.</param>
/// <param name="Swap">The Sack's swap is done here, after the buys of the stop.</param>
/// <param name="SwapDeferred">The swap was wanted here but its stop must come before a stop that buys a focus (its sale pays that buy), so it waits for the next visit.</param>
/// <param name="Foci">A focus is bought here.</param>
/// <param name="Ust">An Ust is bought here.</param>
public sealed record TownStop(GroundVendor Vendor, IReadOnlyList<ResupplyBuy> Buys, bool Peas, bool Gear, bool Return, bool Notes, TownStopPhase Phase, bool Trade = false, bool Swap = false, bool SwapDeferred = false, bool Foci = false, bool Ust = false)
{
    /// <summary>What she does here, in the order she does it, for the visit's planned route line.</summary>
    public string Tasks
    {
        get
        {
            var tasks = new List<string>();
            if (Peas)
            {
                tasks.Add("sell the peas");
            }

            if (Trade)
            {
                tasks.Add("sell the trade goods and weapons");
            }

            if (Buys.Count > 0)
            {
                tasks.Add(string.Create(CultureInfo.InvariantCulture, $"buy {string.Join(", ", Buys.Select(b => $"{b.Count} {b.Line.Name}"))}"));
            }

            if (Ust)
            {
                tasks.Add("buy an Ust");
            }

            if (Gear)
            {
                tasks.Add("sell what the outfit's answer sells here");
            }

            if (Return)
            {
                tasks.Add("give the attuned pieces back");
            }

            if (Notes)
            {
                tasks.Add("buy trade notes");
            }

            if (Swap)
            {
                tasks.Add("swap the Sack for a Pack");
            }

            return tasks.Count == 0 ? "nothing" : string.Join(", then ", tasks);
        }
    }
}

/// <summary>
/// The town visit's one walk: every vendor, the scrivener and the NPC who takes an attuned piece back is walked to at most once, and everything she does there is done in that stop. The stops
/// that need no outfit answer come first, the peas' buyer first among them so its coin pays the buys, then the buyers of the loot the armour math never weighs (a store that sells and buys is one stop, after the sale that funds it); then the stops where she may sell gear; then the vendors of a buy the sales pay for; the trade note seller last, after every sale, whatever else it does. Each group is
/// walked in the shortest order from where the last one left her. Pure.
/// </summary>
public static class TownVisitRoute
{
    /// <summary>
    /// The stops of <paramref name="needs"/>, one per vendor, in the walk's order from <paramref name="start"/> (world metres, <see cref="ResupplyPlanner.WorldMetres"/>). Standing outdoors, the stops outdoors of a group come
    /// before those in buildings, so no stop waits on leaving a building (<see cref="ResupplyPlanner.OutdoorStopsFirst"/>); <paramref name="startCell"/> is the cell she starts in (0: not outdoors).
    /// </summary>
    public static IReadOnlyList<TownStop> Plan(IReadOnlyList<TownStopNeed> needs, Vector2 start, uint startCell = 0, Func<GroundVendor, CellFrame?>? window = null)
    {
        ArgumentNullException.ThrowIfNull(needs);
        var merged = needs.GroupBy(n => n.Vendor.Guid).Select(g =>
        {
            var peas = g.Any(n => n.Peas);
            var gear = g.Any(n => n.Gear);
            var back = g.Any(n => n.Return);
            var notes = g.Any(n => n.Notes);
            var trade = g.Any(n => n.Trade);
            var rest = g.Any(n => n.Buys.Any(b => b.Rest)); // paid by the coin the sales bring
            var heals = g.Any(n => n.Buys.Any(b => b.Rest && b.Remedy is not null)); // the healer buys spare kits too, and what he pays is only a part of the coin his own wares wait for
            var phase = notes ? TownStopPhase.Notes : gear || back ? TownStopPhase.Answer : trade && !heals ? TownStopPhase.Free : rest ? TownStopPhase.Rest : TownStopPhase.Free;
            return new TownStop(g.First().Vendor, [.. g.SelectMany(n => n.Buys)], peas, gear, back, notes, phase, trade, g.Any(n => n.Swap), false, g.Any(n => n.Foci), g.Any(n => n.Ust));
        }).ToList();

        // The swap needs every focus held: its stop comes after the stops that buy one. A stop that only swaps (or buys what no sale pays for) is moved after them; a stop that sells or is paid by a sale cannot move,
        // so its swap waits for the next visit. A stop that buys the focus itself swaps after its own buys.
        var fociPhase = merged.Where(s => s.Foci).Select(s => s.Phase).DefaultIfEmpty(TownStopPhase.Free).Max();
        for (var i = 0; i < merged.Count; i++)
        {
            var stop = merged[i];
            if (!stop.Swap || stop.Foci || stop.Phase >= fociPhase || merged.All(s => !s.Foci))
            {
                continue;
            }

            var movable = !stop.Peas && !stop.Gear && !stop.Return && !stop.Trade && !stop.Notes && stop.Buys.All(b => !b.Rest);
            merged[i] = movable ? stop with { Phase = fociPhase } : stop with { Swap = false, SwapDeferred = true };
        }

        // Preserve the original counter as a fallback. Only the walking order uses the predicted street position.
        var stands = merged.ToDictionary(s => s.Vendor.Guid, s => window?.Invoke(s.Vendor)
            ?? new CellFrame(s.Vendor.StopCell, new AcFrame(s.Vendor.StopPoint ?? s.Vendor.Point, Quaternion.Identity)));
        CellFrame Stand(TownStop stop) => stands[stop.Vendor.Guid];
        Vector2 Point(TownStop stop) => ResupplyPlanner.WorldMetres(Stand(stop).CellId, Stand(stop).Origin);

        var ordered = new List<TownStop>(merged.Count);
        var here = start;
        var cell = startCell;
        foreach (var phase in new[] { TownStopPhase.Free, TownStopPhase.Answer, TownStopPhase.Rest, TownStopPhase.Notes })
        {
            var open = merged.Where(s => s.Phase == phase).ToList();
            if (phase == TownStopPhase.Free && open.Where(s => s.Peas).MinBy(s => Vector2.Distance(here, Point(s))) is { } peas)
            {
                Take(peas);
            }

            while (open.Count > 0)
            {
                var due = open.Where(s => !s.Swap || s.Foci).ToList(); // a stop that only swaps comes after the stops of its phase that may buy a focus
                if (due.Count == 0)
                {
                    due = open;
                }

                var nearby = due.Where(s => LandDefs.IsOutdoorCell(cell) ? Stand(s).IsOutdoor : Stand(s).CellId == cell).ToList();
                Take((nearby.Count > 0 ? nearby : due).MinBy(s => Vector2.Distance(here, Point(s)))!);
            }

            void Take(TownStop stop)
            {
                ordered.Add(stop);
                open.Remove(stop);
                here = Point(stop);
                cell = Stand(stop).CellId;
            }
        }

        return ordered;
    }

    /// <summary>The route's log line: every stop, in order, with what she does there.</summary>
    public static string Line(IReadOnlyList<TownStop> stops)
    {
        ArgumentNullException.ThrowIfNull(stops);
        return stops.Count == 0
            ? "town visit: the route: no stop"
            : "town visit: the route: " + string.Join(" -> ", stops.Select((s, i) => string.Create(CultureInfo.InvariantCulture, $"{i + 1}. {s.Vendor.Name} ({s.Phase.ToString().ToLowerInvariant()}: {s.Tasks})")));
    }

    /// <summary>Check after: the vendors <paramref name="walked"/> to more than once this visit, by name; empty when each was walked to once at most.</summary>
    public static IReadOnlyList<string> WalkedTwice(IEnumerable<GroundVendor> walked)
    {
        ArgumentNullException.ThrowIfNull(walked);
        return [.. walked.GroupBy(v => v.Guid).Where(g => g.Count() > 1).Select(g => string.Create(CultureInfo.InvariantCulture, $"{g.First().Name} ({g.Count()} walks)"))];
    }
}
