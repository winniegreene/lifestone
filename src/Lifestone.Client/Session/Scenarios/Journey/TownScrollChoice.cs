using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Travel;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// The one way a scroll sold only off home gets its town: the places of the scriveners that sell it, in the town's name order, put to <see cref="TownNetworkTrip.Choose"/> (the first admitted wins). The learn plan, the every-spell
/// step and the school order ask it, so a scroll goes to the same town whichever rule wants it (docs/session.md, the Town Network's learn trips).
/// </summary>
internal static class TownScrollChoice
{
    /// <summary>The places of the scriveners <paramref name="sellers"/> name, by town, as a trip's candidates.</summary>
    /// <param name="catalog">The scriveners.</param>
    /// <param name="sellers">The sellers' weenie classes.</param>
    public static List<TownTripCandidate> Candidates(ScrivenerCatalog catalog, IEnumerable<uint> sellers)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(sellers);
        return
        [
            .. sellers
                .Select(catalog.ScrivenerOf)
                .OfType<Scrivener>()
                .SelectMany(s => s.Places.Select(p => new TownTripCandidate(p.Town, s.Name, s.Wcid, p)))
                .OrderBy(k => k.Town, StringComparer.Ordinal),
        ];
    }

    /// <summary>
    /// The school order's answer for a spell no home scrivener sells (<see cref="SchoolLearnPlan"/>): the town the Town Network takes her to, the scrivener there and his price, or the refusal with the choice's own reason. A choice is made once
    /// for each set of sellers, a price once for each spell.
    /// </summary>
    /// <param name="catalog">The scriveners.</param>
    /// <param name="input">The character, as the trip reads her (<see cref="TownNetworkTrip.InputOf(GameState, TravelRoutes, uint, bool, bool)"/>, from the home's place).</param>
    /// <param name="routes">The travel file.</param>
    /// <param name="doors">The lever doors.</param>
    public static Func<ScrivenerStockSpell, SchoolFarChoice> SchoolFar(ScrivenerCatalog catalog, TownTripInput input, TravelRoutes routes, LeverDoors doors)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(routes);
        ArgumentNullException.ThrowIfNull(doors);
        var chosen = new Dictionary<string, TownTripChoice>(StringComparer.Ordinal);
        return spell =>
        {
            var sellers = spell.Sellers.Select(s => s.VendorWcid).Where(w => catalog.ScrivenerOf(w) is not null).Distinct().Order().ToList();
            var key = string.Join('+', sellers);
            if (!chosen.TryGetValue(key, out var choice))
            {
                chosen[key] = choice = TownNetworkTrip.Choose(Candidates(catalog, sellers), input, routes, doors);
            }

            return choice.Chosen is { } plan
                ? new SchoolFarChoice(new SchoolFar(plan, catalog.ScrivenerOf(plan.Candidate.Wcid)!.PriceOf(spell.ScrollValue)), choice.Why, null)
                : new SchoolFarChoice(null, choice.Why, choice.Stop);
        };
    }
}
