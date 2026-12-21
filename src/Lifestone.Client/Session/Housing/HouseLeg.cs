using System.Globalization;
using System.Numerics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Housing;

/// <summary>
/// What the villa's steps share (M6 villa): a <see cref="StationLeg"/> with check, act, check helpers in the player's own ways (M5 D141; the owner's player rules, 2026-11-11): the walk to a placed thing through the journey's
/// travel seam, the guardian opened by a Use (the window a player sees, <see cref="GuardianWindowModel"/>), <c>/house recall</c>, the house query, Lifestone Recall home, and the packs' count of a price. A failure is a named token
/// (<c>&lt;step&gt;:&lt;what&gt;</c>), logged and kept as the verdict's <c>reason=</c>.
/// </summary>
public abstract class HouseLeg : StationLeg
{
    /// <summary>The seconds an after-check waits for the server's answer to show in the read model (a HouseData follows a purchase by 3 s: ACE <c>Player_House.SetHouseOwner</c>).</summary>
    public const double AfterSeconds = 10;

    /// <summary>The seconds the arrival of a teleport (a recall, a portal) has to settle before the check after reads the body's place.</summary>
    public const double TeleportSeconds = 30;

    /// <summary>The seconds before the one named retry of a house recall the server called busy or moved (<c>recovery=recall-again</c>).</summary>
    public const double RecallRetrySeconds = 3;

    private readonly List<uint> _scratch = [];

    /// <summary>Creates the leg.</summary>
    /// <param name="name">The station's name.</param>
    /// <param name="context">The journey's context.</param>
    protected HouseLeg(string name, JourneyContext context)
        : base(name, context)
    {
    }

    /// <summary>The verdict's <c>reason=</c> token (<c>none</c> until set).</summary>
    protected string Reason { get; set; } = "none";

    /// <summary>The step's token prefix (<c>writ</c>, <c>lockpick</c>, <c>villa</c>, <c>storage</c>, <c>rent</c>).</summary>
    protected abstract string Prefix { get; }

    /// <inheritdoc />
    public override string VerdictFields() => Fields() + (Failure is null ? string.Empty : " why=" + Failure.Replace(' ', '_'));

    /// <summary>The station's own fields (its one line), with <c>ok=</c> and <c>reason=</c>.</summary>
    protected abstract string Fields();

    /// <summary>Fails the step by name: <c>&lt;prefix&gt;:&lt;token&gt;: why</c>; the first failure stands.</summary>
    /// <param name="token">The token after the prefix.</param>
    /// <param name="why">The reason with its numbers.</param>
    protected void Fail(string token, string why)
    {
        Reason = token;
        var text = Prefix + ":" + token + ": " + why;
        Check(false, text);
        Failure ??= text;
    }

    /// <summary>Ends the step well without acting (a rule said not now): the reason is logged and kept.</summary>
    /// <param name="token">The rule's token.</param>
    /// <param name="why">The rule's reason.</param>
    protected void NotNow(string token, string why)
    {
        Reason = "not-due:" + token;
        Log($"{Prefix}: no step: {why}");
    }

    /// <summary>How many of <paramref name="wcid"/> the player holds (stacks summed, side packs counted).</summary>
    protected int Held(uint wcid) => GearInventory.CountOf(S.State, _scratch, wcid);

    /// <summary>What the packs hold toward a price: pyreal stacks, trade notes' face value, writs and lockpicks.</summary>
    protected PriceHeld ReadPrice() => VillaReads.Price(S.State, _scratch);

    /// <summary>The body's place in words.</summary>
    protected string Where() => S.State.Self.Position is { } p ? string.Create(CultureInfo.InvariantCulture, $"cell 0x{p.CellId:X8} ({p.Origin.X:0.#}, {p.Origin.Y:0.#}, {p.Origin.Z:0.#})") : "an unknown place";

    /// <summary>True when the body stands in <paramref name="landblock"/>.</summary>
    protected bool InLandblock(uint landblock) => S.State.Self.Position is { } p && p.CellId >> 16 == landblock;

    /// <summary>The live distance from the body to <paramref name="guid"/> (landblock-global metres), or null when either is unplaced.</summary>
    protected double? DistanceTo(uint guid) =>
        S.State.Objects.TryGet(guid, out var o) && o.Position is { } there && S.State.Self.Position is { } me
            ? Vector2.Distance(ResupplyPlanner.WorldMetres(me.CellId, me.Origin), ResupplyPlanner.WorldMetres(there.CellId, there.Origin))
            : null;

    /// <summary>
    /// M6 sprint (<c>m6-villa-agent-class</c>, docs/session.md section 148): the guid <paramref name="thing"/> has in the object table now, or 0 while it is not in view. A placed thing keeps its landblock_instance guid; a
    /// generator's child (<see cref="PlacedThing.Generated"/>) is the object of its weenie class nearest its point, in its landblock, within <see cref="QuestStepLeg.SearchMetres"/>: the stations' one lookup
    /// (<see cref="StationItems.WorldObjectNear"/>, the quest station's person's, section 129).
    /// </summary>
    /// <param name="thing">The placed thing.</param>
    protected uint LiveGuid(PlacedThing thing) => thing.Generated ? StationItems.WorldObjectNear(S.State, thing.Wcid, thing.Cell, thing.Point, QuestStepLeg.SearchMetres) : thing.Guid;

    /// <summary>
    /// Walks to <paramref name="thing"/> through the travel seam (an object goal with <paramref name="range"/> when the object table holds it, else its point) and checks after that the live distance is within
    /// <paramref name="reach"/>; a second walk when it stands beyond. Returns through <paramref name="found"/> the guid met in reach (0: not met) and leaves <see cref="StationLeg.LastTravelFailure"/> set when the walk failed.
    /// A generator's child is looked up by its weenie class (<see cref="LiveGuid"/>); out of view when the walk begins, the walk is handed it as its person (<see cref="TravelPerson"/>, section 129's rule), so the walk's goal
    /// becomes him once he is in view, or it ends on a contact with him.
    /// </summary>
    protected IEnumerable<ActionHandle?> Meet(PlacedThing thing, TravelPurpose purpose, double range, double reach, Action<uint> found)
    {
        for (var walk = 0; walk < 2; walk++)
        {
            var guid = LiveGuid(thing);
            if (thing.Generated && guid == 0)
            {
                Log(string.Create(CultureInfo.InvariantCulture, $"{Prefix}: check before: {thing.Name} ({thing.Wcid}) is a generator's child (the landblock_instance 0x{thing.Guid:X8} is never sent): not in view within {QuestStepLeg.SearchMetres:0} m of his point in 0x{thing.Cell:X8}; the walk goes to the point, and its goal becomes him once he is in view (m6-villa-agent-class)"));
            }
            else if (thing.Generated)
            {
                Log(string.Create(CultureInfo.InvariantCulture, $"{Prefix}: check before: {thing.Name} ({thing.Wcid}) is a generator's child (the landblock_instance 0x{thing.Guid:X8} is never sent): found by his weenie class as 0x{guid:X8} (m6-villa-agent-class)"));
            }

            var seek = thing.Generated && guid == 0 ? new TravelPerson(thing.Name, thing.Wcid, () => LiveGuid(thing), range) : null;
            var request = guid != 0 && S.State.Objects.TryGet(guid, out var live) && live.Position is { } at
                ? new TravelRequest(Destination(thing.Name, at.CellId, at.Origin), purpose, guid, range, UseReach: purpose == TravelPurpose.Cell ? reach : 0)
                : new TravelRequest(Destination(thing.Name, thing.Cell, thing.Point), purpose, Range: range, Person: seek);
            Log(string.Create(CultureInfo.InvariantCulture, $"walking: purpose={purpose.ToString().ToLowerInvariant()} ({Prefix}: to {thing.Name} 0x{(guid == 0 ? thing.Guid : guid):X8} in 0x{thing.Cell:X8}, walk {walk + 1})"));
            // The Wedding Planner stands beside the Agent. Run to the hall, then walk past the people inside.
            if (thing == WritFacts.HoltburgAgent)
            {
                request = request with { WalkIndoors = true };
            }

            foreach (var h in TravelTo(request, thing.Name, optional: true)) { yield return h; }

            if (LastTravelFailure is not null)
            {
                found(0);
                yield break;
            }

            foreach (var h in Until(() => LiveGuid(thing) is var seen and not 0 && DistanceTo(seen) is not null, NpcSeconds)) { yield return h; }

            guid = LiveGuid(thing);
            if (guid != 0 && DistanceTo(guid) is { } metres && metres <= reach)
            {
                Log(string.Create(CultureInfo.InvariantCulture, $"{Prefix}: check after the walk: {thing.Name} 0x{guid:X8} is {metres:0.0} m away, within {reach:0.0} m"));
                found(guid);
                yield break;
            }

            Log(string.Create(CultureInfo.InvariantCulture, $"{Prefix}: {thing.Name} 0x{(guid == 0 ? thing.Guid : guid):X8} is {(guid != 0 && DistanceTo(guid) is { } d ? d.ToString("0.0", CultureInfo.InvariantCulture) + " m" : "not seen")} after walk {walk + 1}, beyond {reach:0.0} m{(thing.Generated && guid == 0 ? $" (no {thing.Name} of weenie {thing.Wcid} within {QuestStepLeg.SearchMetres:0} m of his point)" : string.Empty)}"));
        }

        found(0);
    }

    /// <summary>
    /// The way to <paramref name="thing"/> before the walk to it, check, act, check. When a place of the travel file holds its landblock and the body stands in another, the trip by portals into that place
    /// (<see cref="TownNetworkTrip.Choose"/> over the one candidate, each hop a <see cref="PortalHopLeg"/>; from outside the first hop's place, the walk to the home lifestone's point first); after, the body in that place.
    /// When no place holds it (a house walked to from home, as 0x9DAF's from Holtburg), the body goes home first unless it stands in the home's place or in the thing's landblock. Fails <c>trip</c>, <c>trip-start</c>,
    /// <c>hop:&lt;name&gt;</c> or <c>trip-off-place</c>.
    /// </summary>
    /// <param name="thing">The placed thing the next walk goes to.</param>
    /// <param name="deadly">
    /// The caller's other way, or null: a hop whose walk stopped before a creature she cannot beat (<see cref="WakeReachWalk.DeadlyOnRoute"/>) is handed to it in words and the trip ends without failing the step.
    /// </param>
    protected IEnumerable<ActionHandle?> TripToPlaceOf(PlacedThing thing, Action<string>? deadly = null)
    {
        var routes = Context.Routes;
        var home = Context.Dungeon.Home;
        var goal = thing.Cell >> 16;
        var here = S.State.Self.Position;
        var herePlace = here is { } at ? TownNetworkTrip.PlaceKeyOf(at.CellId >> 16, routes) : null;
        var homePlace = TownNetworkTrip.PlaceKeyOf(home.LifestoneCell >> 16, routes);
        if (routes.PlaceAt((ushort)goal) is not { } place)
        {
            if (here is { } stand && (stand.CellId >> 16 == goal || (herePlace is not null && herePlace == homePlace)))
            {
                yield break;
            }

            Log(string.Create(CultureInfo.InvariantCulture, $"{Prefix}: check before the way to {thing.Name} 0x{thing.Guid:X8}: no travel place holds its landblock 0x{goal:X4}, so it is walked to from {home.Town}; the body stands at {Where()} ({herePlace ?? "no place"}): home first"));
            foreach (var h in GoHome()) { yield return h; }

            yield break;
        }

        if (herePlace == place.Key)
        {
            Log($"{Prefix}: check before the way to {thing.Name} 0x{thing.Guid:X8}: the body stands in its place {place.Key} ({Where()}): the walk only");
            yield break;
        }

        var input = TownNetworkTrip.InputOf(S.State, routes, home.LifestoneCell, RecallReadiness.Of(S.State, Context.Facts, Context.Spells).Castable);
        var candidate = new TownTripCandidate(place.Name, thing.Name, thing.Wcid, new ScrivenerPlace(place.Name, thing.Guid, thing.Cell, thing.Cell, thing.Point));
        var choice = TownNetworkTrip.Choose([candidate], input, routes, LeverDoors.Default);
        Log($"{Prefix}: the way to {thing.Name} 0x{thing.Guid:X8} in {place.Key}: {choice.Why}");
        if (choice.Chosen is not { } trip)
        {
            Fail("trip", $"{choice.Stop}: {place.Key} is not reached by the travel file's portals from {input.StartPlace ?? "no place"} ({choice.Why})");
            yield break;
        }

        if (trip.Hops.Count > 0 && trip.Hops[0].FromLandblocks.Count > 0 && (S.State.Self.Position is not { } start || !trip.Hops[0].FromLandblocks.Contains((ushort)(start.CellId >> 16))))
        {
            Log($"walking: purpose=town-trip ({Prefix}: to {home.Town}'s lifestone point, in the place of {trip.Hops[0].Name}, the first portal to {place.Key})");
            foreach (var h in TravelTo(new TravelRequest(Destination("home-lifestone-point", home.LifestoneCell, home.LifestonePoint), TravelPurpose.Bind), "the trip's start", optional: true)) { yield return h; }

            if (LastTravelFailure is not null || S.State.Self.Position is not { } there || !trip.Hops[0].FromLandblocks.Contains((ushort)(there.CellId >> 16)))
            {
                Fail("trip-start", $"the walk to the trip's start ended at {Where()}, not in {trip.Hops[0].Name}'s place: {LastTravelFailure ?? "the check after"}");
                yield break;
            }
        }

        Log($"{Prefix}: by portals to {place.Key}: hops {trip.HopKeys}, the drop 0x{trip.DropCell:X8} {trip.DropMetres:0} m from {thing.Name}, home by {trip.Home}");
        for (var n = 0; n < trip.Hops.Count; n++)
        {
            var portal = trip.Hops[n];
            var leg = new PortalHopLeg(Context, portal, $"the {Prefix} trip to {thing.Name} in {place.Key}, hop {n + 1} of {trip.Hops.Count}");
            while (leg.Step(S, S.Clock.Now) == ScenarioStatus.Running)
            {
                yield return null;
            }

            var seen = leg.Outcome;
            Log(string.Create(CultureInfo.InvariantCulture, $"{Prefix}_hop: n={n + 1} edge={portal.Key} to={RungRoute.Hex(S.State.Self.Position?.CellId >> 16 ?? 0)} walk_m={seen.WalkMetres:0} taken={Yes(seen.Taken)} recoveries={seen.Recoveries} ok={Yes(leg.Failure is null)}"));
            if (leg.Failure is not null)
            {
                if (deadly is not null && leg.FailureName?.EndsWith(WakeReachWalk.DeadlyOnRoute, StringComparison.Ordinal) == true)
                {
                    // the walk stopped before a creature she cannot beat (docs/session.md section 200.6): the caller has another way to try, so the step does not fail here
                    deadly(string.Create(CultureInfo.InvariantCulture, $"the hop {portal.Key} to {place.Key}: {leg.Failure}"));
                    yield break;
                }

                Fail("hop:" + (leg.FailureName ?? portal.Key), $"the hop {portal.Key} to {place.Key} failed: {leg.Failure}");
                yield break;
            }
        }

        if (S.State.Self.Position is not { } after || !place.Landblocks.Contains((ushort)(after.CellId >> 16)))
        {
            Fail("trip-off-place", $"after the hops the body stands at {Where()}, not in {place.Key}");
            yield break;
        }

        Log($"{Prefix}: check after the trip: in {place.Key} at {Where()}, {trip.Hops.Count} hops");
    }

    /// <summary>
    /// Opens <paramref name="guardian"/>'s window the way a player does: in use reach, a Use (ACE's <c>SlumLord.ActOnUse</c> answers HouseProfile 0x021D); after, <see cref="GameState.Guardian"/> names it. Fails
    /// <c>guardian-unreached</c> or <c>guardian-closed</c>.
    /// </summary>
    protected IEnumerable<ActionHandle?> OpenGuardian(PlacedThing guardian)
    {
        if (S.State.Guardian?.Guardian == guardian.Guid)
        {
            Log($"{Prefix}: the guardian 0x{guardian.Guid:X8} is already open");
            yield break;
        }

        var reached = false;
        foreach (var h in Meet(guardian, TravelPurpose.Cell, PathwardenRun.UseRange, QuestStepLeg.UseReachMetres, g => reached = g != 0)) { yield return h; }

        if (!reached)
        {
            Fail("guardian-unreached", $"the guardian 0x{guardian.Guid:X8} was not met in reach: {LastTravelFailure ?? "not seen in reach"} (the body at {Where()})");
            yield break;
        }

        var use = S.Actions.Use(guardian.Guid, ActionSource.Automation);
        yield return use;
        foreach (var h in Until(() => S.State.Guardian?.Guardian == guardian.Guid, NpcSeconds)) { yield return h; }

        if (S.State.Guardian is not { } open || open.Guardian != guardian.Guid)
        {
            Fail("guardian-closed", $"the Use of the guardian 0x{guardian.Guid:X8} opened no window within {NpcSeconds:0} s: {Describe(use)}");
            yield break;
        }

        Log(string.Create(CultureInfo.InvariantCulture, $"{Prefix}: check after the Use: the guardian 0x{open.Guardian:X8} is open: {open.Type}, {(open.IsOwned ? "owned by " + open.OwnerName : "unowned")}, min level {open.MinLevel}, buy [{Lines(open.Buy)}], rent [{Lines(open.Rent)}]{(open.IsRentPaid ? ", rent paid" : string.Empty)}"));
    }

    /// <summary>The window model the drawn window shares when the session has one, else one over the session's state and actions.</summary>
    protected GuardianWindowModel Window() => S is GameSession session ? session.GuardianWindow : (_window ??= new GuardianWindowModel(S.State, S.Actions));

    private GuardianWindowModel? _window;

    /// <summary>Asks the server for the house status (HouseQuery) and waits for its answer: after, <see cref="GameState.HouseStatus"/> is not Unknown. Fails <c>status-unread</c>.</summary>
    protected IEnumerable<ActionHandle?> QueryHouse()
    {
        var before = S.State.HouseInfoRevision;
        var query = S.Actions.QueryHouse(ActionSource.Automation);
        yield return query;
        foreach (var h in Until(() => S.State.HouseInfoRevision > before, AfterSeconds)) { yield return h; }

        if (S.State.HouseStatus == HouseOwnership.Unknown)
        {
            Fail("status-unread", $"the house query got no answer: {Describe(query)}");
            yield break;
        }

        Log(string.Create(CultureInfo.InvariantCulture, $"{Prefix}: house status {S.State.HouseStatus}{(S.State.House is { } house ? $": a {house.Type} at 0x{house.Position.CellId:X8}, rent due {DateTimeOffset.FromUnixTimeSeconds(house.RentDue):yyyy-MM-dd HH:mm}Z, {(house.IsRentPaid ? "paid" : "owed")}" : string.Empty)}"));
    }

    /// <summary>
    /// <c>/house recall</c>, check, act, check: before, an owned house; the act, RecallHouse; after, the body present in <paramref name="landblock"/> (the guardian's). One named retry when the server answers busy or moved
    /// (<c>recovery=recall-again</c>); any other refusal fails <c>house-recall</c>.
    /// </summary>
    protected IEnumerable<ActionHandle?> RecallToHouse(uint landblock)
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var mark = S.ActionLog.Total;
            Log($"{Prefix}: /house recall (attempt {attempt + 1}) from {Where()}");
            var recall = S.Actions.RecallHouse(ActionSource.Automation);
            yield return recall;
            if (recall.Outcome is { Kind: ActionOutcomeKind.Confirmed })
            {
                foreach (var h in Until(() => S.State.Self.Travel == SelfTravel.Present && LoginCompleteConfirmedSince(mark) && InLandblock(landblock), TeleportSeconds)) { yield return h; }

                if (InLandblock(landblock))
                {
                    Log($"{Prefix}: check after the house recall: at {Where()}");
                    foreach (var h in Pause(1)) { yield return h; }

                    yield break;
                }

                Fail("house-recall", string.Create(CultureInfo.InvariantCulture, $"after the recall the body stands at {Where()}, not in the house's landblock 0x{landblock:X4}"));
                yield break;
            }

            var detail = recall.Outcome?.Detail ?? "no answer";
            if (attempt == 0 && (detail.Contains("YoureTooBusy", StringComparison.Ordinal) || detail.Contains("YouHaveMovedTooFar", StringComparison.Ordinal)))
            {
                Log($"{Prefix}: recovery=recall-again: the server said {detail}; one more recall after {RecallRetrySeconds:0} s");
                foreach (var h in Pause(RecallRetrySeconds)) { yield return h; }

                continue;
            }

            Fail("house-recall", $"the house recall was refused: {Describe(recall)}");
            yield break;
        }
    }

    /// <summary>
    /// Lifestone Recall home (the journey's <see cref="TravelPurpose.Home"/>, the ground's home lifestone) and the check after: present in the home's landblock. One named retry after a failed recall
    /// (<c>recovery=recall-home-again</c>); a second failure fails <c>way-back</c> (the body stays where it is, named, for the caller's recovery).
    /// </summary>
    protected IEnumerable<ActionHandle?> GoHome()
    {
        var home = Context.Dungeon.Home;
        for (var attempt = 0; attempt < 2; attempt++)
        {
            Log($"walking: purpose=home ({Prefix}: Lifestone Recall to {home.Town}, attempt {attempt + 1})");
            foreach (var h in TravelTo(new TravelRequest(Destination("home-lifestone", home.LifestoneCell, home.LifestonePoint), TravelPurpose.Home), "home", optional: true)) { yield return h; }

            if (LastTravelFailure is null && InLandblock(home.LifestoneCell >> 16))
            {
                Log($"{Prefix}: check after the way back: at {Where()}");
                yield break;
            }

            if (attempt == 0)
            {
                Log($"{Prefix}: recovery=recall-home-again: the way back ended at {Where()}: {LastTravelFailure ?? "not in the home's landblock"}");
                foreach (var h in Pause(RecallRetrySeconds)) { yield return h; }
            }
        }

        if (Failure is null)
        {
            Fail("way-back", string.Create(CultureInfo.InvariantCulture, $"the way back to {home.Town} failed twice: {LastTravelFailure ?? "not in the home's landblock 0x" + (home.LifestoneCell >> 16).ToString("X4", CultureInfo.InvariantCulture)} (the body at {Where()})"));
        }
        else
        {
            Check(false, $"{Prefix}:way-back: the way back to {home.Town} failed twice (the body at {Where()})");
        }
    }

    /// <summary>A price list in words: <c>2,000,000 Pyreals (0 paid), 5 Writs of Refuge (0 paid)</c>.</summary>
    protected static string Lines(IEnumerable<Lifestone.Net.Messages.HousePayment> lines) =>
        string.Join(", ", lines.Select(l => string.Create(CultureInfo.InvariantCulture, $"{l.Required:N0} {(l.Required == 1 ? l.Name : l.PluralName)} ({l.Paid:N0} paid)")));

    /// <summary>The pane's lines in words: what each asks, holds and the placed stacks bring.</summary>
    protected static string PaneText(IEnumerable<PaneLine> lines) =>
        string.Join("; ", lines.Select(l => string.Create(CultureInfo.InvariantCulture, $"{l.Line.Name}: left {l.Line.Remaining:N0}, placed {l.Placed:N0}, missing {l.Missing:N0}")));
}
