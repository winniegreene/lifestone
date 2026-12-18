namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>What one resupply visit of a logistics trip does with the learn plan (<see cref="TripPlan.Ask"/>).</summary>
public enum TripLearnKind
{
    /// <summary>No plan yet this trip: this visit makes the trip's plan.</summary>
    First,

    /// <summary>The trip's plan was made for the ground the trip decided: this visit makes none again.</summary>
    Made,

    /// <summary>The rung moved to another ground after the trip's plan: this visit plans for it.</summary>
    RungMoved,
}

/// <summary>One visit's answer: whether it plans the learns, why, and the line it logs.</summary>
/// <param name="Plan">True when the visit makes a learn plan.</param>
/// <param name="Kind">Which case it is.</param>
/// <param name="Line">The log line, with the rule's name.</param>
public readonly record struct TripLearnVerdict(bool Plan, TripLearnKind Kind, string Line);

/// <summary>One visit's answer on the trip's sale (<see cref="TripPlan.Sale"/>).</summary>
/// <param name="Sells">True when the visit makes the trip's sale.</param>
/// <param name="Line">The log line, with the rule's name.</param>
public readonly record struct TripSaleVerdict(bool Sells, string Line);

/// <summary>
/// One logistics trip's decisions, each made once and shared by every resupply visit the trip starts (<see cref="ResupplyOptions.Trip"/>; docs/session.md section 149): the ground it plans for (<see cref="Decided"/>: the trip's own,
/// or the ground the rung read before the buys moved her to, whose visit is the trip's), its learn plan (<c>m6-learn-plan-once</c>) and its sale (<c>m6-trip-sale-once</c>). A resupply started on its own has none and decides alone.
/// </summary>
/// <param name="tripGround">The key of the ground the trip was called from.</param>
public sealed class TripPlan(string tripGround)
{
    private readonly HashSet<string> _towns = new(StringComparer.Ordinal);
    private string? _movedFrom;

    /// <summary>True once the visit's steps 1 to 3 (rebind, turn-ins, the experience spend) ran for this trip: the visit's walk does not run them again (<see cref="VisitPreface"/>).</summary>
    public bool PrefaceDone { get; set; }

    /// <summary>The key of the ground the trip plans for: the trip's own, until a rung read moves her.</summary>
    public string Decided { get; private set; } = tripGround;

    /// <summary>The key of the ground the trip's learn plan was made for, or null before it.</summary>
    public string? PlannedFor { get; private set; }

    /// <summary>The key of the ground whose visit made the trip's sale, or null before it.</summary>
    public string? SoldOver { get; private set; }

    /// <summary>A rung read moved her to <paramref name="ground"/>, a ground of the same home town: the trip plans for it from now.</summary>
    /// <param name="ground">The new ground's key.</param>
    public void MoveTo(string ground)
    {
        if (string.Equals(ground, Decided, StringComparison.Ordinal))
        {
            return;
        }

        _movedFrom = PlannedFor;
        Decided = ground;
    }

    /// <summary>Whether the visit over <paramref name="visitGround"/> makes a learn plan; a plan it makes is recorded.</summary>
    /// <param name="visitGround">The key of the ground the visit buys for.</param>
    public TripLearnVerdict Ask(string visitGround)
    {
        if (PlannedFor is null)
        {
            PlannedFor = visitGround;
            return new(true, TripLearnKind.First, $"learn: plan: the trip's one plan, for {visitGround} (m6-learn-plan-once)");
        }

        if (string.Equals(PlannedFor, Decided, StringComparison.Ordinal))
        {
            return new(false, TripLearnKind.Made, $"learn: plan: none again: the trip's plan was made for {PlannedFor}; a scroll payable or learnable only now waits for the next trip (m6-learn-plan-once)");
        }

        var from = PlannedFor;
        PlannedFor = Decided;
        return new(true, TripLearnKind.RungMoved, $"learn: plan: again: the rung moved to {Decided} after the trip's plan for {from}, so its scrolls are new to the trip (m6-learn-plan-once)");
    }

    /// <summary>
    /// Whether the visit over <paramref name="visitGround"/> makes the trip's sale: the first visit that asks does, by the keep of the ground it buys for; a later visit of the trip (a next rung's, the recovery's buys again) sells nothing, so no
    /// shop is walked to twice and what the first sale kept waits for the next trip.
    /// </summary>
    /// <param name="visitGround">The key of the ground the visit buys for.</param>
    public TripSaleVerdict Sale(string visitGround)
    {
        if (SoldOver is null)
        {
            SoldOver = visitGround;
            return new(true, $"sale: the trip's one sale, by the keep of {visitGround} (m6-trip-sale-once)");
        }

        return new(false, $"sale: none again: the trip's sale was made in the visit over {SoldOver}; what it kept waits for the next trip (m6-trip-sale-once)");
    }

    /// <summary>A town trip of this logistics trip leaves for <paramref name="town"/>: null the first time; the second time, the line that names why it goes again.</summary>
    /// <param name="town">The town.</param>
    public string? TownAgain(string town)
    {
        if (_towns.Add(town))
        {
            return null;
        }

        return _movedFrom is { } from
            ? $"learn: town trip: a second trip to {town} on this trip: the rung moved to {Decided} after the plan for {from}, and its scrolls are learnable only now (m6-learn-plan-once)"
            : $"WARNING: learn: town trip: a second trip to {town} on this trip with no named reason (m6-learn-plan-once)";
    }
}
