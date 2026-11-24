using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Lifestone.Client.Session.Autopilot.Commands;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;

namespace Lifestone.Client.Session.Autopilot.Instructions.Kinds;

/// <summary>
/// M7 S5 (section C4 of the S5 plan, the go row): a go to a travel place (<c>go &lt;place&gt;</c>) or to an NPC a catalog step names (<c>go npc &lt;target&gt;</c>), only as part of a group whose next item acts there (the group rule,
/// <see cref="GroupRefusal"/>).
/// <list type="bullet">
/// <item>The catalog check: <c>unknown-place</c>; <c>go-ground:use-hunt</c> for a hunting ground's key (a ground goes by hunt); <c>unknown-target</c> and <c>no-route:&lt;key&gt;</c> for an NPC (<see cref="PlaceStands.TargetRefusal"/>);
/// one of place or npc.</item>
/// <item>Before, at the take: the quest station's own town trip rule, <see cref="TownNetworkTrip.Judge"/> over <see cref="OrderTurn.Town"/> (one rule for the check before and the walk): a hop's gate is <c>portal-level:&lt;edge&gt;</c>,
/// and <c>no-route:&lt;place&gt;</c>, <c>no-way-back:&lt;place&gt;</c>, <c>no-way-home:&lt;place&gt;</c> and <c>lever-door:&lt;key&gt;</c> are its other refusals. The town is read as the station's trip reads a go step's place.</item>
/// <item>Already: she stands in the place (<see cref="OrderTurn.BodyPlace"/>).</item>
/// <item>The plan: a go to the chosen trip's drop, the arrival by its last hop (a place), or to the NPC's stand with the NPC as its target.</item>
/// <item>The proof: its steps passed (where she stood cannot be read again at home).</item>
/// </list>
/// The buy, get, use and give rows reach their stands by the same rule (<see cref="Reach"/>).
/// </summary>
public sealed class Go : IErrandKind
{
    /// <summary>The one instance.</summary>
    public static Go Instance { get; } = new();

    /// <summary>The act kinds a go may serve: the next item of its group acts in its place.</summary>
    public static IReadOnlyList<string> Acts { get; } = ["buy", "get", "use", "give"];

    /// <summary>The go row's binder: <c>{"do":"go","place":"&lt;key&gt;"}</c> to <c>go &lt;key&gt;</c>, <c>{"do":"go","npc":"&lt;key&gt;"}</c> to <c>go npc &lt;key&gt;</c>, then the line's check.</summary>
    /// <param name="item">The item, its declared arguments checked.</param>
    public static InstructionBind Bind(JsonElement item)
    {
        var place = InstructionKinds.Text(item, "place");
        var npc = InstructionKinds.Text(item, "npc");
        if ((place is null) == (npc is null))
        {
            return InstructionKinds.Bad("go names one of place or npc");
        }

        string[] args = place is not null ? [place] : ["npc", npc!];
        return LineRefusal(args) ?? InstructionKinds.Line("go " + string.Join(' ', args));
    }

    /// <summary>The go row's catalog check over a chat line's arguments (<c>&lt;place&gt;</c> or <c>npc &lt;target&gt;</c>), or null.</summary>
    /// <param name="args">The words after the command.</param>
    public static InstructionBind? LineRefusal(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (args is [var key] && key != "npc")
        {
            if (GroundCatalog.TryGet(key) is { } ground)
            {
                return new InstructionBind(null, "go-ground:use-hunt", $"'{key}' is the hunting ground {ground.Name}: a ground is reached by hunt, not by go");
            }

            return PlaceStands.Place(key) is null ? new InstructionBind(null, "unknown-place", $"'{key}' is no travel place (catalog kind=places lists them)") : null;
        }

        if (args is ["npc", var target])
        {
            return PlaceStands.TargetRefusal(target);
        }

        return InstructionKinds.Bad("go takes <place> or npc <target>");
    }

    /// <summary>
    /// M7 S5 B14 (decision E7): the group rule, catalog only: a go must be followed in its group by a buy, get, use or give whose place (its stand's, by <see cref="PlaceStands"/> and <see cref="ItemSources"/>) is the go's;
    /// else the group is refused <c>go-alone:no-purpose</c> at the go. A buy or get that names no vendor chooses its seller only at the take, her ground's home first (<see cref="SellerOrder"/>), so after a go its sellers must
    /// stand in one place (<see cref="SellerPlaces"/>); else the same refusal names the vendor to name. Null when every go has its act.
    /// </summary>
    /// <param name="items">The group's items, bound (their lines).</param>
    public static (string Refusal, string Detail, int Item)? GroupRefusal(IReadOnlyList<InstructItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        for (var i = 0; i < items.Count; i++)
        {
            if (items[i].Do != "go")
            {
                continue;
            }

            var place = PlaceOfLine(items[i].Line);
            var next = i + 1 < items.Count ? items[i + 1] : null;
            var acts = next is not null && Acts.Contains(next.Do) ? PlaceOfLine(next.Line) : null;
            if (place is not null && next is not null && SellerPlaces(next.Line) is { Count: > 1 } several && several.Contains(place)
                && CommandLine.TryParse(next.Line, out var request, out _) && request is { Args: [var ware, var have, ..] } && InstructionKinds.WcidArg(ware) is { } wcid)
            {
                var vendor = PlaceStands.VendorsSelling(wcid, [place]).First(); // a seller stands in the go's place: several holds it
                return ("go-alone:no-purpose", string.Create(CultureInfo.InvariantCulture, $"item {items[i].N} (go): the next item ({next.Do}) names no vendor, and the sellers she can reach stand in {string.Join(", ", several)}: its seller is chosen at the take, her ground's home first, so it may stand outside {place}; to buy in {place}, write 'buy {ware} {have} {vendor.Key}' ({vendor.Name}) (every walk has a named reason)"), items[i].N);
            }

            if (place is null || acts != place)
            {
                var why = next is null ? "it is the group's last item"
                    : !Acts.Contains(next.Do) ? $"the next item ({next.Do}) is no buy, get, use or give"
                    : $"the next item ({next.Do}) acts in {acts ?? "no travel place"}, not in {place}";
                return ("go-alone:no-purpose", string.Create(CultureInfo.InvariantCulture, $"item {items[i].N} (go): a go needs a next item that acts in its place ({place ?? "no place"}); {why} (every walk has a named reason)"), items[i].N);
            }
        }

        return null;
    }

    /// <summary>
    /// The places of the sellers a buy or get that names no vendor may stand at, in the catalog's order (<see cref="PlaceStands.VendorsSelling"/>; the take picks among them by <see cref="SellerOrder"/>), or null when the line's
    /// stand does not hang on the take: a named vendor, a get from a quest or a ground, a ware no seller she can reach sells, or another kind.
    /// </summary>
    /// <param name="line">The bound chat line (<c>buy 27319 5</c>).</param>
    public static IReadOnlyList<string>? SellerPlaces(string line)
    {
        if (!CommandLine.TryParse(line, out var request, out _) || request is null)
        {
            return null;
        }

        var unnamed = request switch
        {
            { Name: "buy", Args: [var w, _] } => w,
            { Name: "get", Args: [var w, _] } => w,
            { Name: "get", Args: [var w, _, "vendor"] } => w,
            _ => null,
        };
        if (unnamed is null || InstructionKinds.WcidArg(unnamed) is not { } wcid)
        {
            return null;
        }

        var places = PlaceStands.VendorsSelling(wcid).Select(s => s.PlaceKey).Distinct(StringComparer.Ordinal).ToList();
        return places.Count == 0 ? null : places;
    }

    /// <summary>The travel place a bound errand line acts in (a go's place or NPC's, a buy's or get's vendor's, a use's or give's target's), or null when the catalogs name none.</summary>
    /// <param name="line">The bound chat line (<c>buy 27319 5</c>).</param>
    public static string? PlaceOfLine(string line)
    {
        if (!CommandLine.TryParse(line, out var request, out _) || request is null)
        {
            return null;
        }

        var args = request.Args;
        return request.Name switch
        {
            "go" when args is [var key] => PlaceStands.Place(key)?.Key,
            "go" when args is ["npc", var target] => PlaceStands.Target(target)?.PlaceKey,
            "buy" => Buy.StandOf(args)?.PlaceKey,
            "get" => Get.SourceOf(args)?.Vendor?.PlaceKey,
            "use" or "give" when args.Count >= 1 => PlaceStands.Target(args[0])?.PlaceKey,
            _ => null,
        };
    }

    /// <inheritdoc />
    public ErrandRefusal? Before(OrderTurn turn, ErrandItem item)
    {
        ArgumentNullException.ThrowIfNull(turn);
        ArgumentNullException.ThrowIfNull(item);
        return Goal(item) is { } goal ? Reach(turn, goal.Place, goal.Stand).Refusal : new ErrandRefusal("bad-args", $"the go line '{item.Line}' names no place or NPC of the catalogs");
    }

    /// <inheritdoc />
    public ErrandEvidence? Already(OrderTurn turn, ErrandItem item)
    {
        ArgumentNullException.ThrowIfNull(turn);
        ArgumentNullException.ThrowIfNull(item);
        return Goal(item) is { } goal && turn.BodyPlace == goal.Place.Key
            ? new ErrandEvidence("already", string.Create(CultureInfo.InvariantCulture, $"she stands in {goal.Place.Key} (cell 0x{turn.State.Self.Position?.CellId ?? 0:X8})"))
            : null;
    }

    /// <inheritdoc />
    public IReadOnlyList<ErrandStepPlan> Plan(OrderTurn turn, ErrandItem item)
    {
        ArgumentNullException.ThrowIfNull(turn);
        ArgumentNullException.ThrowIfNull(item);
        if (Goal(item) is not { } goal)
        {
            return [];
        }

        var (place, stand) = goal;
        if (stand is not null)
        {
            return [ToStand(stand, "to " + stand.Name)];
        }

        var reach = Reach(turn, place, null);
        var arrival = Arrival(place, turn.Context.Routes);
        var (cell, point, edge) = reach.Plan is { Hops.Count: > 0 } trip ? (trip.DropCell, trip.DropOrigin, trip.Hops[^1].Key) : (arrival.DestCell, arrival.DestOrigin, arrival.Key);
        var why = reach.Plan is { Hops.Count: > 0 } ? "TownNetworkTrip.Judge's plan at the take, its last hop" : "the place's first arrival in the file (she starts in its place)";
        return [new ErrandStepPlan(QuestStepKind.Go, "to " + place.Name, new QuestPlace(cell, point, $"{place.Name}: the arrival by {edge}"), null, null, null, Nothing, $"{TravelRoutes.FileName} edge {edge} dest_cell and dest_origin ({why})")];
    }

    /// <inheritdoc />
    public ErrandEvidence? Proof(OrderTurn turn, ErrandItem item, bool stepsPassed) => stepsPassed ? new ErrandEvidence("done", "its go step passed: she stood in the place") : null;

    /// <summary>No check expected after a step (a go's, a buy's: the station's own check is the step's).</summary>
    internal static QuestExpect Nothing { get; } = new(null, null, null);

    /// <summary>The go step to <paramref name="stand"/>, with its NPC or vendor as the target (the station walks to the point, then waits for him in view).</summary>
    /// <param name="stand">The stand.</param>
    /// <param name="what">What the step is for.</param>
    internal static ErrandStepPlan ToStand(Stand stand, string what) =>
        new(QuestStepKind.Go, what, new QuestPlace(stand.Cell, stand.Point, stand.Name + "'s stand"), new QuestThing(stand.Wcid, stand.Name), null, null, Nothing, stand.Source);

    /// <summary>
    /// Whether the town trip reaches <paramref name="place"/> (and the stand in it, when named) from where she is: no refusal when she stands in the place already, else the town trip rule's verdict
    /// (<see cref="TownNetworkTrip.Judge"/>), its refusal renamed for the order (see the class).
    /// </summary>
    /// <param name="turn">The take's read view.</param>
    /// <param name="place">The travel place.</param>
    /// <param name="stand">The NPC's or vendor's stand in it, or null (the place itself).</param>
    internal static (ErrandRefusal? Refusal, TownTripPlan? Plan) Reach(OrderTurn turn, TravelPlace place, Stand? stand)
    {
        if (turn.BodyPlace == place.Key)
        {
            return (null, null);
        }

        var routes = turn.Context.Routes;
        var arrival = Arrival(place, routes);
        var (cell, point) = stand is null ? (arrival.DestCell, arrival.DestOrigin) : (stand.Cell, stand.Point ?? Vector3.Zero);
        var candidate = new TownTripCandidate(place.Name, stand?.Name ?? place.Name, stand?.Wcid ?? 0, new ScrivenerPlace(place.Name, stand?.Guid ?? 0, cell, cell, point)); // the vendor's guid: the lever-door check reads it
        var verdict = TownNetworkTrip.Judge(candidate, turn.Town, routes, LeverDoors.Default);
        if (verdict.Refusal is not { } refused)
        {
            return (null, verdict.Plan);
        }

        var token = refused switch
        {
            "no-route" or "off-network" => "no-route:" + place.Key,
            "no-way-back" => "no-way-back:" + place.Key,
            "no-way-home" => "no-way-home:" + place.Key,
            _ when refused.StartsWith("gate:", StringComparison.Ordinal) => "portal-level:" + refused.Split(':')[1],
            _ => refused, // lever-door:<key>
        };
        return (new ErrandRefusal(token, $"{verdict.Why} ({refused}, TownNetworkTrip.Judge at the take)"), null);
    }

    /// <summary>
    /// The places whose sellers come first when an order names no vendor (<see cref="PlaceStands.VendorsSelling"/>): her run's ground's home, where the errand starts (the take compiles it from the ground's home lifestone), then the
    /// place she stands in. A place the travel file does not hold is left out.
    /// </summary>
    /// <param name="turn">The take's read view.</param>
    internal static IReadOnlyList<string> SellerOrder(OrderTurn turn)
    {
        ArgumentNullException.ThrowIfNull(turn);
        string?[] places = [turn.Context.Routes.PlaceAt((ushort)(turn.Ground.Home.LifestoneCell >> 16))?.Key, turn.BodyPlace];
        return [.. places.OfType<string>().Distinct(StringComparer.Ordinal)];
    }

    /// <summary>The place's first arrival in the travel file: the first edge into it (every place has one, by the travel file's count).</summary>
    private static TravelEdge Arrival(TravelPlace place, TravelRoutes routes) =>
        routes.Edges.FirstOrDefault(e => e.To == place.Key) ?? throw new InvalidOperationException($"TODO(m7-place-arrival): no edge of {TravelRoutes.FileName} leads into {place.Key}");

    /// <summary>The go line's place, and the NPC's stand for <c>go npc</c>; null when the catalogs name neither.</summary>
    private static (TravelPlace Place, Stand? Stand)? Goal(ErrandItem item)
    {
        if (item.Args is [var key] && PlaceStands.Place(key) is { } place)
        {
            return (place, null);
        }

        return item.Args is ["npc", var target] && PlaceStands.Target(target) is { } stand && PlaceStands.Place(stand.PlaceKey) is { } at ? (at, stand) : null;
    }
}
