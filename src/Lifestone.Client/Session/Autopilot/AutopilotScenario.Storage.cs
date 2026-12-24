using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// The retrieve and discard orders in the run (docs/session.md section 117, "Retrieve and discard"): the check at the ask and again at the take (<see cref="StorageOrderRule.Judge"/>), the storage trip with the order's pieces
/// at the home known state, and the check after, read from her packs. Its owner pins a retrieved piece and puts a discarded one on the discard list; the next town trip drops it at home
/// (<c>ResupplyRun.DropDiscards</c>), and this file passes each drop's end on to the owner and to the HUD's story. A discard's pieces she carries are dropped where she stands at its first safe point
/// (<see cref="CarriedDrop"/>), before its villa half, if any.
/// </summary>
public sealed partial class AutopilotScenario
{
    private ScenarioOrder? _storageOrder; // the retrieve or discard order whose storage trip runs now
    private CarriedDrop? _carriedDrop; // the drop of a discard's carried pieces, stepped at the known state
    private ScenarioOrder? _carriedOrder; // the discard order it runs for

    /// <summary>
    /// A retrieve's or discard's check now, over the live state: the house status, the owned house, the chests' views (this session's, else an earlier session's), the pieces the buff bot holds (<see cref="BankBook.Shared"/>),
    /// the pieces she holds already, and for a discard the quest materials she keeps.
    /// </summary>
    /// <param name="ask">The order's ask.</param>
    internal StorageOrderVerdict StorageVerdict(StorageAsk ask)
    {
        ArgumentNullException.ThrowIfNull(ask);
        if (_session is not { } session)
        {
            return new StorageOrderVerdict(StorageOrderAnswer.Hold, StorageOrderRule.StatusUnread, "nothing is read yet: the run has no session", []);
        }

        var state = session.State;
        var house = state.HouseStatus == HouseOwnership.Owned && state.House is { } owned ? VillaFacts.HouseAt(owned.Position.CellId >> 16) : null;
        var pins = Wardrobe.For(state);
        return StorageOrderRule.Judge(ask.Discard, ask.Guids, state.HouseStatus, house, VillaChestMemory.For(state), g => BankBook.Shared.Pieces.FirstOrDefault(p => p.Guid == g)?.Name, g => HeldThing(state, g), VillaQuestMaterials, pins.IsPinned);
    }

    /// <summary>The order's pieces less those already dropped where she stood: what its check and its villa half read.</summary>
    private static StorageAsk Remaining(ScenarioOrder order)
    {
        var ask = order.Storage!;
        return order.Dropped.Count == 0 ? ask : ask with { Guids = [.. ask.Guids.Where(g => order.Dropped.All(d => d.Guid != g))] };
    }

    /// <summary>
    /// A discard to act on where she stands, at any safe point: its check's refusal, or a run with pieces she carries (each dropped here, before any villa half). Null for a hold, or when every piece left is in a chest: the
    /// villa half goes home as it always has.
    /// </summary>
    private StorageOrderVerdict? DiscardHere(ScenarioOrder order)
    {
        if (order.Storage is null)
        {
            return null;
        }

        var verdict = StorageVerdict(Remaining(order));
        return verdict.Answer == StorageOrderAnswer.Refuse || (verdict.Answer == StorageOrderAnswer.Run && verdict.Pieces.Any(p => p.Held)) ? verdict : null;
    }

    /// <summary>A discard taken where she stands, check, act: a refusal ends it by name; else the drop of the pieces she carries begins (<see cref="CarriedDropStep"/> runs it each frame).</summary>
    private ScenarioStatus? CarriedDropTake(ScenarioOrder order, StorageOrderVerdict verdict)
    {
        OrderTake(order, "known-state");
        if (verdict.Answer == StorageOrderAnswer.Refuse)
        {
            OrderEnd(order, ok: false, "refused:" + verdict.Token, "check before: " + verdict.Detail);
            return null;
        }

        var pieces = verdict.Pieces.Where(p => p.Held).Select(p => (p.Guid, p.Name)).ToList();
        _log.Info(LogCategory, $"autopilot order: {order.Id} {Describe(order)}: check before: {verdict.Detail}: the {pieces.Count} piece(s) she carries are dropped where she stands");
        _carriedDrop = new CarriedDrop(pieces, line => _log.Info(LogCategory, $"autopilot order: {order.Id} {Describe(order)}: drop: {line}"));
        _carriedOrder = order;
        order.Detail = string.Create(CultureInfo.InvariantCulture, $"dropping {pieces.Count} piece(s) she carries where she stands");
        return _session is { } session ? CarriedDropStep(session) : ScenarioStatus.Running;
    }

    /// <summary>
    /// One known-state frame of the drop: <see cref="ScenarioStatus.Running"/> while it runs, else null (the known state decides). A hostile in reach ends the order by name, the pieces left still hers, and the fight answers
    /// first; the drop's end is its check after (<see cref="CarriedDropChecked"/>).
    /// </summary>
    private ScenarioStatus? CarriedDropStep(IGameSessionView session)
    {
        var (drop, order) = (_carriedDrop!, _carriedOrder!);
        if (order.Ended)
        {
            (_carriedDrop, _carriedOrder) = (null, null);
            return null;
        }

        if (_hostiles?.InReach(_clock, out _) == true)
        {
            (_carriedDrop, _carriedOrder) = (null, null);
            order.Dropped = [.. order.Dropped, .. drop.Gone];
            OrderEnd(order, ok: false, "failed:discard:hostile", string.Create(CultureInfo.InvariantCulture, $"check after: a hostile came in reach after {drop.Gone.Count} piece(s) were dropped; the rest stay in her packs"));
            return null;
        }

        if (drop.Step(session, _clock))
        {
            return ScenarioStatus.Running;
        }

        (_carriedDrop, _carriedOrder) = (null, null);
        CarriedDropChecked(order, drop);
        return null;
    }

    /// <summary>
    /// The drop's check after, read from her packs by the drop: every carried piece gone ends the order <c>dropped</c>, or, with pieces left in a chest, puts it back to waiting for its villa half; a piece left ends it by
    /// that piece's token (<c>pinned</c>, <c>kept</c>, <c>attuned</c>, <c>unappraised</c>, <c>take-off-refused</c>, <c>drop-refused</c>, <c>not-held</c>), the pieces dropped still dropped.
    /// </summary>
    private void CarriedDropChecked(ScenarioOrder order, CarriedDrop drop)
    {
        var c = CultureInfo.InvariantCulture;
        order.Dropped = [.. order.Dropped, .. drop.Gone];
        if (drop.Gone.Count > 0)
        {
            _story.Add(_clock, AutopilotPlain.CarriedDropped([.. drop.Gone.Select(g => g.Name)]));
        }

        var carried = drop.Gone.Count + drop.Left.Count;
        var gone = drop.Gone.Count == 0 ? "none" : string.Join(", ", drop.Gone.Select(g => string.Create(c, $"'{g.Name}' 0x{g.Guid:X8}")));
        if (drop.Left.Count > 0)
        {
            order.Took = [.. drop.Left.Where(l => _session?.State.Self.Inventory.Contains(l.Guid) == true).Select(l => (l.Guid, l.Name))];
            OrderEnd(order, ok: false, drop.Left[0].Token, string.Create(c, $"check after: {drop.Gone.Count} of {carried} piece(s) she carried gone from her packs ({gone}); not dropped: {string.Join(", ", drop.Left.Select(l => $"0x{l.Guid:X8} {l.Token}"))}"));
            return;
        }

        var chests = Remaining(order).Guids;
        if (chests.Count == 0)
        {
            OrderEnd(order, ok: true, StorageOrderRule.Dropped, string.Create(c, $"check after: {carried} of {carried} piece(s) she carried gone from her packs: {gone}"));
            return;
        }

        order.State = ScenarioOrderState.Waiting;
        order.Detail = string.Create(c, $"dropped {carried} piece(s) she carried ({gone}); {chests.Count} piece(s) in the villa's chests are taken at home");
        _log.Info(LogCategory, $"autopilot order: {order.Id} {Describe(order)}: check after: {order.Detail}: the order waits for its villa half");
    }

    /// <summary>Each frame: a drop whose known state was left before its check after (a station began, a death) ends its order by name.</summary>
    private void CarriedDropWatch()
    {
        if (_carriedDrop is not { } drop || _state == AutopilotState.KnownState)
        {
            return;
        }

        var order = _carriedOrder!;
        (_carriedDrop, _carriedOrder) = (null, null);
        if (!order.Ended)
        {
            order.Dropped = [.. order.Dropped, .. drop.Gone];
            OrderEnd(order, ok: false, "failed:discard:interrupted", string.Create(CultureInfo.InvariantCulture, $"check after: the known state was left ({StateName(_state)}) after {drop.Gone.Count} piece(s) were dropped; the rest stay in her packs"));
        }
    }

    /// <summary>The piece <paramref name="guid"/> in her packs, as a chest would list it, or null when she does not hold it.</summary>
    private static ChestThing? HeldThing(GameState state, uint guid) =>
        state.Self.Inventory.Contains(guid) && state.Objects.TryGet(guid, out var o) ? new ChestThing(guid, o.Weenie.WeenieClassId, o.Name, o.Weenie.StackSize ?? 1, o.ItemType) : null;

    /// <summary>A retrieve's or discard's refusal when it is asked: none with no ask (a fault in its owner, <c>no-villa</c>), or its check's refusal; null when it may wait for its safe point.</summary>
    private string? StorageAskRefusal(ScenarioOrder order)
    {
        if (order.Storage is not { } ask)
        {
            _log.Warn(LogCategory, $"autopilot order: {order.Id} {Describe(order)}: refused: {StorageOrderRule.NoVilla}: a {order.KindToken} order needs its pieces (a fault in its owner)");
            return StorageOrderRule.NoVilla;
        }

        return StorageVerdict(Remaining(order)) is { Answer: StorageOrderAnswer.Refuse } refused ? refused.Token : null;
    }

    /// <summary>
    /// A retrieve or discard at the home known state, check, act, check: its check again; a refusal ends it; a hold, a villa step or quest trip in flight, or a stop due ends it <see cref="ScenarioOrder.Again"/> (its owner queues
    /// it again); else the storage trip with the order's pieces (and the quest materials' take-back, as every storage trip makes), storing nothing.
    /// </summary>
    private ScenarioStatus? StorageOrderTake(ScenarioOrder order)
    {
        var ask = Remaining(order);
        var verdict = StorageVerdict(ask);
        OrderTake(order, "known-state");
        if (verdict.Answer == StorageOrderAnswer.Refuse)
        {
            OrderEnd(order, ok: false, "refused:" + verdict.Token, "check before at home: " + verdict.Detail);
            return null;
        }

        var busy = verdict.Answer == StorageOrderAnswer.Hold ? (verdict.Token, verdict.Detail)
            : _villaActive || _villaFetchKey is not null || _questTripActive ? (VillaOrderRule.StepRunning, "a villa step or a quest trip runs now: the order is read again when it ends")
            : StopDue() is { } stop ? (VillaOrderRule.NotStarted, $"a stop is due ({stop}): the stop's own way home goes first")
            : ((string Token, string Detail)?)null;
        if (busy is { } hold)
        {
            order.Again = true;
            OrderEnd(order, ok: true, VillaOrderRule.HoldName(hold.Token), "check before at home: " + hold.Detail);
            return null;
        }

        var take = verdict.Pieces.Where(p => !p.Held).Select(p => p.Guid).ToList();
        if (take.Count == 0)
        {
            StorageOrderChecked(order, string.Empty, "check before at home: she holds every piece already: "); // a take before a cut took them: nothing to fetch, and the check after reads her packs
            return null;
        }

        var spec = VillaStations.Spec(VillaStep.Storage, items: [], materials: VillaQuestMaterials(), take: take);
        var why = $"order {order.Id}: {order.KindToken} {take.Count} piece(s) from the villa's chests: {verdict.Detail}";
        _log.Info(LogCategory, $"villa: {why}: the {spec.Name} station takes them out");
        _villaActive = true;
        _villaStep = VillaStep.Storage;
        _tripPending = false;
        _storageOrder = order;
        var started = BeginRun(AutopilotState.Trip, spec, why);
        if (_spec is null || !ReferenceEquals(_spec, spec))
        {
            _villaActive = false; // a stop or the factory took the run instead
            _storageOrder = null;
            order.Again = true;
            OrderEnd(order, ok: true, VillaOrderRule.HoldName(VillaOrderRule.NotStarted), "check after at home: the storage trip did not start (the lines above name why)");
            return started;
        }

        order.Detail = $"the trip to the villa's chests for {take.Count} piece(s) runs";
        return started;
    }

    /// <summary>The storage trip of a retrieve or discard ended well: its check after (<see cref="StorageOrderChecked"/>).</summary>
    private void StorageOrderDone(string fields)
    {
        var order = _storageOrder!;
        _storageOrder = null;
        StorageOrderChecked(order, fields, "check after: ");
    }

    /// <summary>
    /// A retrieve's or discard's check after, read from her packs for each piece (<see cref="ScenarioOrder.Took"/>). Every piece held ends it done (<c>retrieved:&lt;n&gt;</c>, or <c>held-to-discard</c>); else it fails by the
    /// first piece's reason, from the trip's line (<paramref name="fields"/>): <c>not-in-chest</c>, <c>no-room</c> or <c>take-refused</c>, the pieces taken still taken.
    /// </summary>
    private void StorageOrderChecked(ScenarioOrder order, string fields, string lead)
    {
        var ask = Remaining(order);
        var state = _session!.State;
        var noRoom = FieldGuids(Token(fields, "take_no_room"));
        var failed = FieldGuids(Token(fields, "take_failed"));
        var took = new List<(uint, string)>();
        var missed = new List<(uint Guid, string Token)>();
        foreach (var guid in ask.Guids)
        {
            if (state.Self.Inventory.Contains(guid))
            {
                took.Add((guid, state.Objects.TryGet(guid, out var o) ? o.Name : "?"));
            }
            else
            {
                missed.Add((guid, noRoom.Contains(guid) ? StorageOrderRule.NoRoom : failed.Contains(guid) ? StorageOrderRule.TakeRefused : StorageOrderRule.NotInChest));
            }
        }

        order.Took = took;
        var c = CultureInfo.InvariantCulture;
        var held = took.Count == 0 ? "none" : string.Join(", ", took.Select(t => string.Create(c, $"'{t.Item2}' 0x{t.Item1:X8}")));
        lead += order.Dropped.Count == 0 ? string.Empty : string.Create(c, $"{order.Dropped.Count} piece(s) she carried dropped where she stood; ");
        if (missed.Count == 0)
        {
            OrderEnd(order, ok: true, ask.Discard ? StorageOrderRule.HeldToDiscard : StorageOrderRule.RetrievedPrefix + took.Count.ToString(c), string.Create(c, $"{lead}{took.Count} of {ask.Guids.Count} piece(s) in her packs: {held}"));
            return;
        }

        var first = missed[0].Token;
        OrderEnd(order, ok: false, first, string.Create(c, $"{lead}{took.Count} of {ask.Guids.Count} piece(s) in her packs ({held}); not taken: {string.Join(", ", missed.Select(s => $"0x{s.Guid:X8} {s.Token}"))}"));
    }

    /// <summary>The storage trip of a retrieve or discard failed, was cut, or a death or a leave took it: the order ends <c>failed:&lt;kind&gt;:&lt;reason&gt;</c>, a cut when <paramref name="cut"/>; what she holds of its pieces is read.</summary>
    private void StorageOrderFailed(string outcome, string detail, bool cut)
    {
        var order = _storageOrder!;
        _storageOrder = null;
        var state = _session?.State;
        order.Took = state is null ? [] : [.. order.Storage!.Guids.Where(g => state.Self.Inventory.Contains(g)).Select(g => (g, state.Objects.TryGet(g, out var o) ? o.Name : "?"))];
        var prefix = "failed:villa:" + VillaSchedule.Name(VillaStep.Storage) + ":";
        var reason = outcome.StartsWith(prefix, StringComparison.Ordinal) ? outcome[prefix.Length..] : outcome;
        order.Cut = cut;
        OrderEnd(order, ok: false, "failed:" + order.KindToken + ":" + reason, detail);
    }

    private static HashSet<uint> FieldGuids(string? text) =>
        text is null or "-" ? [] : [.. text.Split(',').Select(g => uint.TryParse(g, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var guid) ? guid : 0u)];

    private readonly List<(uint Guid, string Outcome)> _discardEnds = [];

    /// <summary>
    /// Each frame: the ends the town trip's discard drop wrote (<see cref="OrderKeeps.TakeDiscardEnds"/>) are kept for the runner, which strikes them from the list (<see cref="TakeDiscardEnds"/>), and the pieces dropped make one line of the HUD's story.
    /// </summary>
    private void DiscardWatch(IGameSessionView session)
    {
        var ends = OrderKeeps.For(session.State).TakeDiscardEnds();
        if (ends.Count == 0)
        {
            return;
        }

        _discardEnds.AddRange(ends);
        var dropped = ends.Count(e => e.Outcome == OrderKeeps.Dropped);
        if (dropped > 0)
        {
            _story.Add(_clock, AutopilotPlain.DiscardsDropped(dropped));
        }
    }

    /// <summary>Each frame: what the armour rule did at a stop (<see cref="ArmourSetMemory.TakeEvents"/>), one line of the HUD's story each.</summary>
    private void ArmourWatch(IGameSessionView session)
    {
        var memory = ArmourSetMemory.For(session.State);
        foreach (var e in memory.TakeEvents())
        {
            _story.Add(_clock, AutopilotPlain.ArmourStory(e, robe: ArmourSet.FirstOf(session.State.Policy.Role) is null));
        }

        foreach (var sentence in memory.TakeSaid())
        {
            _story.Add(_clock, sentence);
        }
    }

    /// <summary>The discard drops' ends since the last call (each piece's guid and <see cref="OrderKeeps.Dropped"/> or the reason it was struck), for the owner to strike from the discard list.</summary>
    public IReadOnlyList<(uint Guid, string Outcome)> TakeDiscardEnds()
    {
        if (_discardEnds.Count == 0)
        {
            return [];
        }

        var ends = _discardEnds.ToList();
        _discardEnds.Clear();
        return ends;
    }
}
