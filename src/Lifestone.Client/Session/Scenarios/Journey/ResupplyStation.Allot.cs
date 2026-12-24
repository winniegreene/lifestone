using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>The tiers the town visit's coin is allotted in, across every stop of the route (docs/session.md, "The town visit's order", the allotment).</summary>
internal enum AllotTier
{
    TripLine = 1,
    Focus = 2,
    GearFloor = 3,
    Scroll = 4,
    Keep = 5,
}

/// <summary>One part of a buy that sits in one tier: <paramref name="Count"/> wares at <paramref name="Price"/> each.</summary>
internal readonly record struct AllotPart(ResupplyBuy Buy, AllotTier Tier, int Count, long Price);

/// <summary>The allotment's pure rule: the coin goes to the parts in strict tier order, whichever stop each belongs to, each part in part when that is all the coin pays.</summary>
internal static class VisitAllotment
{
    /// <summary>The count each part is allotted, in the order of <paramref name="parts"/>.</summary>
    public static int[] Allot(IReadOnlyList<AllotPart> parts, long coin)
    {
        var got = new int[parts.Count];
        var left = coin;
        foreach (var i in Enumerable.Range(0, parts.Count).OrderBy(i => (int)parts[i].Tier)) // stable: the list's order within a tier
        {
            var p = parts[i];
            var n = p.Price > 0 ? (int)Math.Min(p.Count, Math.Max(0, left) / p.Price) : p.Count;
            got[i] = n;
            left -= n * p.Price;
        }

        return got;
    }
}

public sealed partial class ResupplyRun
{
    private readonly List<ResupplyBuy> _allotPending = [];
    private readonly HashSet<ResupplyBuy> _allotDone = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<uint> _allotCut = [];

    /// <summary>The buys of every stop of the route, set before its first stop (<see cref="TownVisitStops"/>); a stop's buys leave it when the stop buys.</summary>
    private void AllotBegin(HuntingGround ground, IReadOnlyList<TownStop> route)
    {
        foreach (var buy in route.SelectMany(s => s.Buys).Where(b => !_allotPending.Any(p => ReferenceEquals(p, b))))
        {
            _allotPending.Add(buy);
        }

        _ = Allot(ground, [], log: true, "before the first stop");
    }

    private void AllotRelease(IReadOnlyList<ResupplyBuy> stopBuys)
    {
        foreach (var buy in stopBuys)
        {
            _allotDone.Add(buy);
            _allotPending.RemoveAll(p => ReferenceEquals(p, buy));
        }
    }

    private AllotTier TierOf(HuntingGround ground, ResupplyBuy buy, out int tripPart)
    {
        tripPart = 0;
        if (_floorBuys.Contains(buy))
        {
            return AllotTier.GearFloor;
        }

        if (_restFoci.Contains(buy) || ResupplyPlanner.FociWcids.Value.Contains(buy.Line.Wcid))
        {
            return AllotTier.Focus;
        }

        if (_restBuys.ContainsKey(buy) || buy.Components is not null)
        {
            return AllotTier.Scroll;
        }

        if (_restStock.Contains(buy))
        {
            tripPart = _restTrip.Contains(buy) ? buy.Count : 0;
            return AllotTier.Keep;
        }

        var counters = TripDesk.For(S.State).On(ground);
        var stock = counters.Check(S.State).Kind != LogisticsKind.Unread
            ? Enumerable.Range(0, counters.LineCount).Any(i => counters.LineAt(i).Wcid == buy.Line.Wcid)
            : buy.Line.TripUnder > 1;
        if (!stock)
        {
            return AllotTier.Scroll;
        }

        tripPart = TripPart(counters, buy.Line, buy.Held, buy.Count);
        return AllotTier.Keep;
    }

    /// <summary>The part of a line's buy that comes before a focus and a scroll: up to its trip line, and all of what heals him.</summary>
    private static int TripPart(LogisticsCounters counters, StockLine line, int held, int count) =>
        Enumerable.Range(0, counters.LineCount).Any(i => counters.IsRemedy(i) && counters.LineAt(i).Wcid == line.Wcid) ? count : Math.Clamp(line.TripUnder - held, 0, count);

    private List<AllotPart> AllotParts(HuntingGround ground, IEnumerable<ResupplyBuy> buys)
    {
        var parts = new List<AllotPart>();
        foreach (var buy in buys)
        {
            if (_allotDone.Contains(buy) || (_restFoci.Contains(buy) && FocusWithoutSpells(buy) is not null))
            {
                continue;
            }

            var tier = TierOf(ground, buy, out var trip);
            var price = PriceAt(buy);
            if (trip > 0)
            {
                parts.Add(new AllotPart(buy, AllotTier.TripLine, trip, price));
            }

            if (buy.Count - trip > 0)
            {
                parts.Add(new AllotPart(buy, tier, buy.Count - trip, price));
            }
        }

        return parts;
    }

    /// <summary>
    /// The visit's one allotment (the owner's ruling, 2026-12-12): the coin held now is allotted over the buys of every stop not yet made and over <paramref name="stopBuys"/>, in strict tiers whichever stop each is at: every stock line to
    /// its trip line, the foci, the gear floor, the scrolls, the keeps. Returns <paramref name="stopBuys"/> as the allotment pays them, a stock line in part when that is all it pays. With <paramref name="commit"/> the stop's buys leave the
    /// pending list: it is read again after every sale, at the next stop.
    /// </summary>
    private IReadOnlyList<ResupplyBuy> Allot(HuntingGround ground, IReadOnlyList<ResupplyBuy> stopBuys, bool log, string where, GroundVendor? vendor = null, bool commit = false)
    {
        var coin = FloorPurse();
        var parts = AllotParts(ground, _allotPending.Concat(stopBuys.Where(b => !_allotPending.Any(p => ReferenceEquals(p, b)))));
        var got = VisitAllotment.Allot(parts, coin);
        if (log)
        {
            foreach (var tier in Enum.GetValues<AllotTier>())
            {
                var rows = Enumerable.Range(0, parts.Count).Where(i => parts[i].Tier == tier).ToList();
                var paid = rows.Sum(i => got[i] * parts[i].Price);
                Log(Text($"town visit: allotment ({where}), tier {(int)tier}, {TierName(tier)}: {rows.Count} buy(s), {paid} pyreals of the {coin} held ({string.Join(", ", rows.Select(i => $"{got[i]} of {parts[i].Count} {parts[i].Buy.Line.Name} at {parts[i].Buy.Vendor.Name}"))})"));
            }
        }

        var kept = new List<ResupplyBuy>();
        foreach (var buy in stopBuys)
        {
            if (_allotDone.Contains(buy))
            {
                continue;
            }

            var mine = Enumerable.Range(0, parts.Count).Where(i => ReferenceEquals(parts[i].Buy, buy)).ToList();
            var n = mine.Sum(i => got[i]);
            var price = (long)PriceAt(buy) * buy.Count;
            if (!commit)
            {
                if (n > 0) { kept.Add(buy); }

                continue;
            }

            _allotDone.Add(buy);
            if (n < buy.Count && !buy.Rest && price > coin)
            {
                Short++;
                Log(Text($"purse: short by {price - coin} pyreals for {buy.Line.Name} (the {buy.Count} cost {price}, the coin is {coin}; the allotment pays {n})"));
            }

            _allotPending.RemoveAll(p => ReferenceEquals(p, buy)); // by reference: two equal buys are two buys
            var name = vendor?.Name ?? buy.Vendor.Name;
            if (n >= buy.Count)
            {
                kept.Add(buy);
                if (buy.Rest) { Log(Text($"town visit: TODO(town-visit-rest-buys): {buy.Line.Name} ({price}) is bought at {name}: the allotment pays it, {coin - n * PriceAt(buy)} left")); }
            }
            else if (n > 0 && !_floorBuys.Contains(buy) && buy.Components is null && TierOf(ground, buy, out _) == AllotTier.Keep)
            {
                kept.Add(buy with { Count = n, Rest = false });
                _restWaits.Add(buy);
                _allotCut.Add(buy.Line.Wcid);
                Log(Text($"town visit: TODO(town-visit-rest-buys): {buy.Line.Name} ({price}) is bought in part at {name}: the allotment pays {n} of the {buy.Count}; the rest waits for the next visit"));
            }
            else
            {
                _restWaits.Add(buy);
                _allotCut.Add(buy.Line.Wcid);
                Log(Text($"town visit: TODO(town-visit-rest-buys): {buy.Line.Name} ({price}) is not bought at {name}: the coin, {coin}, is allotted to the tiers before it ({(_restFoci.Contains(buy) && FocusWithoutSpells(buy) is { } idle ? idle : "strict tiers over the whole route")}); it waits for the next visit"));
            }
        }

        return kept;
    }

    private static string TierName(AllotTier tier) => tier switch
    {
        AllotTier.TripLine => "every stock line to its trip line",
        AllotTier.Focus => "the foci",
        AllotTier.GearFloor => "the gear floor",
        AllotTier.Scroll => "the scrolls",
        _ => "the keeps",
    };
}
