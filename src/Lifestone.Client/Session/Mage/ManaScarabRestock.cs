using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Mage;

/// <summary>What <see cref="ManaScarabRestock.Plan"/> says about the Mana Scarab on her shopping list.</summary>
/// <param name="Needed">True when a spell of her book holds the Mana Scarab in its formula.</param>
/// <param name="Held">The Mana Scarabs held.</param>
/// <param name="Want">The shopping list's count (<see cref="ComponentNeeds.WantOf"/>: two passes of the lines that burn it).</param>
/// <param name="Count">The Mana Scarabs to buy: the want less what she holds, or 0.</param>
/// <param name="Seller">The seller chosen, or null.</param>
/// <param name="Place">His place, or null.</param>
/// <param name="Price">His price of one, or 0.</param>
/// <param name="Route">The Town Network's choice over the sellers, or null when no seller was judged.</param>
/// <param name="Token">The reason as a token: <c>due</c>, <c>no-route</c>, <c>holds</c>, <c>unused</c>, <c>book-unread</c>, <c>table-unread</c>, <c>no-seller</c>.</param>
/// <param name="Why">The reason in words, with every number.</param>
public sealed record ManaScarabPlan(bool Needed, int Held, int Want, int Count, ScarabSeller? Seller, ScrivenerPlace? Place, int Price, TownTripChoice? Route, string Token, string Why)
{
    /// <summary>The pyreals of <see cref="Count"/> at <see cref="Price"/>.</summary>
    public long Cost => (long)Count * Price;

    /// <summary>The burden <see cref="Count"/> adds.</summary>
    public int Burden => Count * ManaScarabRestock.Burden;
}

/// <summary>
/// The owner's ruling of 2026-11-24: Mana Scarabs go on her shopping list. Every level VIII spell burns one (component 193 in its formula), and no vendor of her home sells it, so the buff passes
/// skipped Revitalize Self VIII and Stamina to Mana Self VIII. This rule says whether she needs it, how many, and who sells it off home.
/// The seller is the catalog's cheapest away from home that a trip of the travel file reaches, else the cheapest listed, with the refusal named.
/// docs/session.md section 194 holds the design.
/// </summary>
public static class ManaScarabRestock
{
    /// <summary>The Mana Scarab's SpellComponentTable id (<see cref="ComponentWeenies"/>).</summary>
    public const uint ComponentId = 193;

    /// <summary>The Mana Scarab's burden: weenie 37155, PropertyInt 5, read-only SELECT of ace_world.weenie_properties_int, 2026-11-24.</summary>
    public const int Burden = 4;

    /// <summary>The loud name of the missing route: no trip of the travel file reaches a seller of the Mana Scarab.</summary>
    public const string RouteTodo = "TODO(m6-mana-scarab-route)";

    /// <summary>The Mana Scarab's weenie.</summary>
    public static ComponentWeenie Component { get; } = ComponentWeenies.TryGetByComponent(ComponentId, out var c) ? c : throw new InvalidOperationException("ComponentWeenies holds no component 193");

    /// <summary>The spells of <paramref name="book"/> whose formula holds the Mana Scarab, in the book's order, with the slots each holds.</summary>
    /// <param name="book">The spellbook.</param>
    /// <param name="spells">The spell table.</param>
    public static IReadOnlyList<(SpellInfo Spell, int Slots)> Burners(Spellbook book, IReadOnlyDictionary<uint, SpellInfo> spells)
    {
        ArgumentNullException.ThrowIfNull(book);
        ArgumentNullException.ThrowIfNull(spells);
        var burners = new List<(SpellInfo, int)>();
        foreach (var id in book.Spells.Keys)
        {
            if (spells.TryGetValue(id, out var info) && info.Formula.Count(f => f == ComponentId) is > 0 and var slots)
            {
                burners.Add((info, slots));
            }
        }

        return burners;
    }

    /// <summary>The plan (see the class). Pure.</summary>
    /// <param name="book">Her spellbook.</param>
    /// <param name="spells">The spell table, or null.</param>
    /// <param name="held">The Mana Scarabs held.</param>
    /// <param name="want">The shopping list's count for it (<see cref="ComponentNeeds.WantOf"/>). When the passes noted none, the list wants <see cref="ComponentNeeds.PassesKept"/> casts of the burner that holds the most slots. The list never wants fewer than the scarab stock's keep (her file's <c>scarab_keep</c>).</param>
    /// <param name="catalog">The scrivener catalog (its scarab sellers).</param>
    /// <param name="homeTown">Her ground's home town.</param>
    /// <param name="homeVendors">Her ground's home vendors.</param>
    /// <param name="trip">The Town Network rule's input.</param>
    /// <param name="routes">The travel file.</param>
    /// <param name="doors">The lever-only doors.</param>
    /// <param name="figures">Her settings file's scarab counts; the defaults when null.</param>
    public static ManaScarabPlan Plan(Spellbook book, IReadOnlyDictionary<uint, SpellInfo>? spells, int held, int want, ScrivenerCatalog catalog, string homeTown, IReadOnlyList<GroundVendor> homeVendors, TownTripInput trip, TravelRoutes routes, LeverDoors doors, ScarabFigures? figures = null)
    {
        ArgumentNullException.ThrowIfNull(book);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(homeVendors);
        ArgumentNullException.ThrowIfNull(trip);
        ArgumentNullException.ThrowIfNull(routes);
        ArgumentNullException.ThrowIfNull(doors);
        var c = CultureInfo.InvariantCulture;
        var name = Component.Name;
        if (!book.IsKnown)
        {
            return new(false, held, 0, 0, null, null, 0, null, "book-unread", $"the spellbook is not read, so whether a spell burns the {name} is not known: nothing is bought");
        }

        if (spells is null || (book.Count > 0 && !book.Spells.Keys.Any(spells.ContainsKey)))
        {
            return new(false, held, 0, 0, null, null, 0, null, "table-unread", string.Create(c, $"none of the book's {book.Count} spells is in the spell table given, so whether a spell burns the {name} is not known: nothing is bought"));
        }

        var burners = Burners(book, spells);
        if (burners.Count == 0)
        {
            return new(false, held, 0, 0, null, null, 0, null, "unused", string.Create(c, $"no spell of the book burns the {name} (component {ComponentId}; {book.Count} spells read): nothing is bought"));
        }

        var named = string.Join(", ", burners.Take(3).Select(b => b.Spell.Name)) + (burners.Count > 3 ? string.Create(c, $" and {burners.Count - 3} more") : string.Empty);
        want = want > 0 ? want : ComponentNeeds.PassesKept * burners.Max(b => b.Slots);
        want = ScarabStock.Of(FociComponents.BookBurns(book.Spells.Keys, spells, out _), figures).KeepOf(Component.Wcid, want); // the scarab stock: at least her file's count of a scarab her book burns
        var count = Math.Max(0, want - held);
        if (count == 0)
        {
            return new(true, held, want, 0, null, null, 0, null, "holds", string.Create(c, $"{held} {name} held, the list wants {want} ({named} burn it): nothing is bought"));
        }

        var candidates = new List<(TownTripCandidate Candidate, ScarabSeller Seller, int Price)>();
        foreach (var seller in catalog.ScarabSellersOf(Component.Wcid))
        {
            if (homeVendors.Any(v => v.Wcid == seller.Wcid) || seller.SaleOf(Component.Wcid) is not { } sale)
            {
                continue;
            }

            candidates.AddRange(seller.Places.Where(p => !string.Equals(p.Town, homeTown, StringComparison.Ordinal)).Select(p => (new TownTripCandidate(p.Town, seller.Name, seller.Wcid, p), seller, seller.PriceOf(sale.Value))));
        }

        if (candidates.Count == 0)
        {
            return new(true, held, want, count, null, null, 0, null, "no-seller", string.Create(c, $"{held} {name} held, the list wants {want} ({named} burn it), and no seller of the catalog stands away from {homeTown}: nothing is bought"));
        }

        var ordered = candidates.OrderBy(k => k.Price).ToList(); // the cheapest first; a stable sort keeps the catalog's order on a tie
        var choice = TownNetworkTrip.Choose(ordered.Select(k => k.Candidate), trip, routes, doors);
        var pick = choice.Chosen is { } chosen ? ordered.First(k => k.Candidate == chosen.Candidate) : ordered[0];
        var buy = string.Create(c, $"{held} {name} held, the list wants {want} ({named} burn it): {count} at {pick.Seller.Name} in {pick.Candidate.Town}, {(long)count * pick.Price} pyreals at {pick.Price} each, burden {count * Burden}");
        return choice.Chosen is null
            ? new(true, held, want, count, pick.Seller, pick.Candidate.Vendor, pick.Price, choice, "no-route", $"{buy}; {RouteTodo}: no trip of {TravelRoutes.FileName} reaches him ({choice.Why})")
            : new(true, held, want, count, pick.Seller, pick.Candidate.Vendor, pick.Price, choice, "due", $"{buy}; {choice.Why}");
    }
}
