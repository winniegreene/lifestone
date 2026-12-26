using System.Globalization;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Housing;

/// <summary>
/// The storage trip (M6 villa): <c>/house recall</c>, the walk into the villa and through its house portal to the basement, each storage chest opened in turn, the quest materials found in it taken back, the kept finds the caller names moved
/// into it, the chest closed; every chest unseen this session or seen holding a quest material is opened even with nothing left to store, and Lifestone Recall home. Check, act, check:
/// <list type="number">
/// <item>Before: an owned house this file knows (<see cref="VillaFacts.HouseAt"/>; a HouseQuery when the status is unread); each item appraised for Attuned (<see cref="StorageRule.Plan"/> keeps quest materials, attuned, worn and
/// unheld items out, ACE <c>Player_Inventory.cs:2326</c>); nothing to move and no fetch asked is <c>reason=not-due:nothing-to-store</c>, ok.</item>
/// <item>The house recall (one named retry, <see cref="HouseLeg.RecallToHouse"/>) and the house portal, unless she stands in the basement already; a walk that fails is <c>storage:house-portal-walk</c>; the walk to the chest and
/// its open (the view names it, and <see cref="VillaChestMemory"/> keeps what it lists).</item>
/// <item>Each take-back (<see cref="StorageRule.TakeBack"/>): before, her free main-pack slots and burden; the act, <see cref="IActionApi.MoveToPack"/> into the main pack; after, the item in the packs and gone from the view. A
/// material that does not fit is <c>storage:take-back-no-room</c> once the chest is closed.</item>
/// <item>Each move: before, the item held and not worn, the chest open with room; the act, <see cref="IActionApi.MoveToPack"/> into the chest; after, the item gone from the packs and listed in the chest's view. A refused move
/// leaves the item in the packs and goes on (<c>recovery=move-refused</c>); a full chest moves on to the house's next chest (<c>recovery=next-chest</c>); both full is named on the line (<c>left=</c>).</item>
/// <item>The chest closed (the view gone), then Lifestone Recall home (one named retry, <see cref="HouseLeg.GoHome"/>) unless <c>back</c> is false.</item>
/// <item>An order's pieces (<c>take</c>; docs/session.md section 117, "Retrieve and discard") are taken back as the quest materials are, from the chests whose view lists them, or from every chest unseen this session for one no
/// view lists. A piece with no room stays in the chest by name (<c>take_no_room=</c>), and one no opened chest lists is named too (<c>take_missing=</c>); neither fails the trip: the order reads them.</item>
/// </list>
/// The line: <c>villa_storage: house= asked= moved= refused= left= taken= take_refused= chests= ok= reason=</c>, and with an order's pieces <c>take= took= take_missing= take_no_room= take_failed=</c>. The rule's home is
/// docs/session.md, the villa's storage section.
/// </summary>
/// <param name="items">The kept finds to put away (guids the player holds), in order.</param>
/// <param name="back">False to end the trip in the basement.</param>
/// <param name="materials">The quest materials she keeps (<see cref="QuestMaterials"/>): never stored, taken back when found; null for none.</param>
/// <param name="fetch">True when the trip is asked to fetch: it goes to the basement with nothing to store when a chest of the house is unseen this session or seen holding a material.</param>
/// <param name="take">The pieces an order takes out of the chests (guids), or null for none.</param>
/// <param name="fitPacks">Install missing villa packs during a normal storage errand returning home.</param>
public sealed partial class StorageTripStation(IReadOnlyList<uint> items, bool back = true, QuestMaterials? materials = null, bool fetch = false, IReadOnlyList<uint>? take = null, bool fitPacks = false) : IStation
{
    /// <summary>The station's name.</summary>
    public const string StationName = "villa-storage";

    /// <summary>The line's prefix.</summary>
    public const string LinePrefix = "villa_storage:";

    /// <summary>
    /// True when <paramref name="house"/> is known and its walk from the guardian (where <c>/house recall</c> lands) to the house portal is planned and confirmed on the dats (<see cref="VillaHouse.PortalWalkTodo"/> is null;
    /// <c>TownNetworkWalkDatTests.Villa</c> checks every house): otherwise the villa schedule holds the trip by the house's TODO instead of walking a plan that stops at <c>storage:house-portal-walk</c>.
    /// </summary>
    /// <param name="house">The owned house (<see cref="VillaFacts.HouseAt"/>), or null.</param>
    public static bool WalkEstablished(VillaHouse? house) => house is { PortalWalkTodo: null };

    /// <summary>The use range asked of the walk to a chest (as the chests station's, <see cref="ChestsRun.ChestRange"/>).</summary>
    public const double ChestRange = ChestsRun.ChestRange;

    /// <summary>The seconds a move into or out of a chest has to show in the read model.</summary>
    public const double MoveSeconds = 3;

    /// <summary>The items.</summary>
    public IReadOnlyList<uint> Items { get; } = items ?? throw new ArgumentNullException(nameof(items));

    /// <summary>The quest materials she keeps.</summary>
    public QuestMaterials Materials { get; } = materials ?? QuestMaterials.None;

    /// <summary>True when the trip is asked to fetch.</summary>
    public bool Fetch { get; } = fetch;

    /// <summary>The pieces an order takes out of the chests.</summary>
    public IReadOnlyList<uint> Take { get; } = take ?? [];

    /// <inheritdoc />
    public string Name => StationName;

    /// <inheritdoc />
    /// <remarks>In peace (the recall puts the player in peace anyway), with the mana for the recall home.</remarks>
    public StationNeeds Needs { get; } = new(Peace: true, MinManaPercent: ManaWayOut.MinManaPercent);

    /// <inheritdoc />
    public IStationRun Start(JourneyContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return new Run(context, Items, back, Materials, Fetch, Take, fitPacks && back && context.Character == "Qwinnie");
    }

    private sealed partial class Run(JourneyContext context, IReadOnlyList<uint> items, bool back, QuestMaterials materials, bool fetch, IReadOnlyList<uint> take, bool fitPacks) : HouseLeg(StationName, context)
    {
        private readonly List<string> _refused = [];
        private readonly List<string> _noRoom = [];
        private readonly List<uint> _took = [], _takeNoRoom = [], _takeFailed = [];
        private List<uint> _takeMissing = [];
        private VillaHouse? _house;
        private GroundVendor? _packShop;
        private int _installed;
        private int _moved, _chests, _taken, _takeRefused, _armourStored, _armourTaken, _keepStored, _bagsStored;
        private List<KeepItem> _left = [];
        private bool _lined;

        protected override string Prefix => "storage";

        protected override string Fields() => string.Create(
            CultureInfo.InvariantCulture,
            $"house={_house?.HouseId ?? 0} asked={items.Count} moved={_moved} refused={_refused.Count} left={_left.Count} taken={_taken} take_refused={_takeRefused} chests={_chests} ok={Yes(Failure is null)} reason={Reason}{TakeFields()}");

        /// <summary>The order's pieces on the line, nothing without them: each list is hex guids joined by commas, <c>-</c> when empty.</summary>
        private string TakeFields() => take.Count == 0
            ? string.Empty
            : string.Create(CultureInfo.InvariantCulture, $" take={take.Count} took={_took.Count} take_missing={Guids(_takeMissing)} take_no_room={Guids(_takeNoRoom)} take_failed={Guids(_takeFailed)}");

        private static string Guids(List<uint> guids) => guids.Count == 0 ? "-" : string.Join(',', guids.Select(g => g.ToString("X8", CultureInfo.InvariantCulture)));

        /// <summary>The order's pieces not taken, not left for room and not refused yet.</summary>
        private List<uint> TakePending() => [.. take.Where(g => !_took.Contains(g) && !_takeNoRoom.Contains(g) && !_takeFailed.Contains(g))];

        /// <summary>
        /// True when the trip opens <paramref name="chest"/> for an order's piece: its view (this session's, else an earlier session's) lists one still to take, or one that no chest's view lists is still to take and this
        /// session has not seen the chest.
        /// </summary>
        private bool TakeWants(PlacedThing chest)
        {
            if (take.Count == 0 || _house is not { } house)
            {
                return false;
            }

            var pending = TakePending();
            return pending.Exists(g => StorageOrderRule.Find(house, Memory, g)?.Chest == chest.Guid) || (!Memory.Read(chest.Guid) && pending.Exists(g => StorageOrderRule.Find(house, Memory, g) is null));
        }

        private VillaChestMemory Memory => VillaChestMemory.For(S.State);

        private VillaArmourBook Armour => VillaArmourBook.For(S.State);

        private string? SpellName(uint id) => S.Spell(id)?.Name;

        /// <summary>
        /// Each body-armour piece in the open <paramref name="chest"/> that the villa's armour book does not know (stored by hand, or in an earlier session) is appraised in the chest, at most <see cref="ArmourReadsPerChest"/>
        /// a chest, and recorded when it is cantrip armour, so the wardrobe's merged view holds it (docs/session.md section 117, "The armour in the chests").
        /// </summary>
        private IEnumerable<ActionHandle?> ReadArmour(PlacedThing chest)
        {
            var read = 0;
            foreach (var entry in S.State.Containers.Viewed!.AllEntries.Where(e => e.ContainerType == 0).ToList())
            {
                if (read >= ArmourReadsPerChest || Armour.Knows(entry.Guid) || !S.State.Objects.TryGet(entry.Guid, out var o) || o is null)
                {
                    continue;
                }

                var piece = SelfEquipJudge.CandidateOf(S.State, o);
                var body = GearScore.SlotOf(piece.ItemType, piece.Coverage, piece.ValidLocations) == GearSlot.Armour && (piece.Coverage & GearCoverage.Body) != 0;
                var keepActs = GearKeepMemory.For(S.State).Acts(OutfitScoreDesk.For(S.State).KeepMode);
                if (!body && !(keepActs && ArmourStore.IsWeighed(piece)))
                {
                    continue; // with the gear keep acting every piece the outfit search weighs is read, jewellery too: the keep judges what the chests hold
                }

                if (piece.Appraisal is null)
                {
                    var appraise = S.Actions.Identify(entry.Guid, ActionSource.Automation);
                    yield return appraise;
                    read++;
                    piece = SelfEquipJudge.CandidateOf(S.State, o);
                }

                if (ArmourStore.IsCantripArmour(piece, SpellName, CantripJudge.Of(S.State)))
                {
                    Armour.Stored(chest.Guid, piece);
                    Log($"storage: armour: '{o.Name}' 0x{entry.Guid:X8} in the chest 0x{chest.Guid:X8} is cantrip armour: recorded for the wardrobe");
                }
                else if (keepActs && ArmourStore.Wearable(piece) is not null)
                {
                    Armour.Stored(chest.Guid, piece);
                    Log($"storage: armour: '{o.Name}' 0x{entry.Guid:X8} in the chest 0x{chest.Guid:X8} is recorded for the gear keep, which judges it at the next visit");
                }
            }
        }

        /// <summary>The most appraisals the trip sends in one chest for its armour (a bound on the stop's time; the next trip reads the rest).</summary>
        private const int ArmourReadsPerChest = 26;

        /// <summary>True when the fetch asks for <paramref name="chest"/>: unseen this session, or seen holding a material or a thing the chests never keep.</summary>
        private bool FetchWants(PlacedThing chest) => fetch && Wants(chest);

        /// <summary>
        /// True when a trip in the basement opens <paramref name="chest"/> even with nothing left to store: unseen this session, or seen holding a quest material or a thing the chests never keep (<see cref="VillaSchedule.ComesBack"/>). So every trip that reaches the basement, a store trip too, leaves
        /// no chest of the house unseen, and the fetch before an errand never walks back for one (cache/m6/sprint/run18/step3-levelup.log, 22:07:53 UTC).
        /// </summary>
        private bool Wants(PlacedThing chest) => !Memory.Read(chest.Guid) || Memory.Holding(chest.Guid).Any(t => materials.QuestOf(t.Wcid) is not null || VillaSchedule.ComesBack(t.ItemType));

        protected override IEnumerable<ActionHandle?> Script()
        {
            try
            {
                Stage = "status";
                if (S.State.HouseStatus == HouseOwnership.Unknown)
                {
                    foreach (var h in QueryHouse()) { yield return h; }

                    if (Failure is not null)
                    {
                        yield break;
                    }
                }

                if (S.State.HouseStatus != HouseOwnership.Owned || S.State.House is not { } owned)
                {
                    Fail("no-house", $"the house status is {S.State.HouseStatus}: no house to store in");
                    yield break;
                }

                if (VillaFacts.HouseAt(owned.Position.CellId >> 16) is not { } house)
                {
                    Fail("house-unknown", string.Create(CultureInfo.InvariantCulture, $"the owned house at 0x{owned.Position.CellId:X8} is in no block this file knows (TODO(villa-more-houses))"));
                    yield break;
                }

                _house = house;
                if (fitPacks) _packShop = VillaPacks.Seller(Context);
                Stage = "appraise";
                var keep = new List<KeepItem>();
                foreach (var guid in items)
                {
                    if (S.State.Objects.TryGet(guid, out var heldResearch) && MageResearch.KeepReason(heldResearch.Weenie.WeenieClassId) is { } reason)
                    {
                        _refused.Add("research-reserve");
                        Log($"storage: '{heldResearch.Name}' 0x{guid:X8} stays in the packs: {reason}");
                        continue;
                    }

                    var item = ItemOf(guid);
                    if (item.QuestKey is null && S.State.Self.Inventory.Contains(guid) && !S.TryGetAppraisal(guid, out _))
                    {
                        var appraise = S.Actions.Identify(guid, ActionSource.Automation);
                        yield return appraise;
                        item = ItemOf(guid);
                    }

                    keep.Add(item);
                }

                var (planned, refusedEarly) = StorageRule.Plan(keep, 0, 0, int.MaxValue, int.MaxValue);
                foreach (var (item, token) in refusedEarly)
                {
                    _refused.Add(token);
                    Log($"storage: '{item.Name}' 0x{item.Guid:X8} stays in the packs: {StorageRule.StaysWhy(item, token)}");
                }

                var wanted = house.Chests.Where(ch => FetchWants(ch) || TakeWants(ch) || WantsPack(ch)).ToList();
                var ordered = take.Count == 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $"; an order takes {take.Count} piece(s) out ({string.Join(", ", take.Select(g => $"0x{g:X8}"))})");
                Log(string.Create(CultureInfo.InvariantCulture, $"storage: check before: {planned.Count} of {items.Count} items may go into a chest of house {house.HouseId}; {items.Count - planned.Count} stay; {(fetch ? $"a fetch of quest materials asks {wanted.Count} of its {house.Chests.Count} chests ({materials.Count} weenie classes kept)" : "no fetch asked")}{ordered}; {wanted.Count} of its {house.Chests.Count} chests to open for them"));
                if (planned.Count == 0 && wanted.Count == 0)
                {
                    _left = [];
                    NotNow("nothing-to-store", fetch ? "no item may go into a chest and every chest seen this session holds no quest material" : $"none of the {items.Count} items may go into a chest");
                    yield break;
                }

                var basement = house.BasementArrival.Cell >> 16;
                if (InLandblock(basement))
                {
                    Log($"storage: check before: already in the basement at {Where()}: no house recall");
                }
                else
                {
                    Stage = "recall";
                    foreach (var h in RecallToHouse(house.Guardian.Cell >> 16)) { yield return h; }

                    if (Failure is not null)
                    {
                        yield break;
                    }

                    Stage = "house-portal";
                    var reached = false;
                    foreach (var h in Meet(house.HousePortal, TravelPurpose.Seek, DenTravelStation.PortalRangeMetres, DenTravelStation.PortalRangeMetres + 1, g => reached = g != 0)) { yield return h; }

                    if (!reached)
                    {
                        Fail("house-portal-walk", $"the house portal 0x{house.HousePortal.Guid:X8} of house {house.HouseId} was not reached: {LastTravelFailure ?? "not seen in reach"}{(house.PortalWalkTodo is { } todo ? " (" + todo + ")" : string.Empty)}");
                        yield break;
                    }

                    var mark = S.ActionLog.Total;
                    var use = S.Actions.Use(house.HousePortal.Guid, ActionSource.Automation);
                    yield return use;
                    foreach (var h in Until(() => S.State.Self.Travel == SelfTravel.Present && LoginCompleteConfirmedSince(mark) && InLandblock(basement), TeleportSeconds)) { yield return h; }

                    if (!InLandblock(basement))
                    {
                        Fail("house-portal", string.Create(CultureInfo.InvariantCulture, $"after the house portal's Use the body stands at {Where()}, not in the basement 0x{basement:X4}: {Describe(use)}"));
                        yield break;
                    }

                    Log($"storage: check after the house portal: in the basement at {Where()}");
                }

                var rest = planned.ToList();
                // Read unseen chests before authorizing any deposit. Visit a chest a second
                // time only if it was surveyed before the shared allowance became known.
                var survey = rest.Count == 0 ? [] : house.Chests.Where(c => !Memory.Read(c.Guid)).SkipLast(1).ToList();
                foreach (var chest in survey)
                {
                    _chests++;
                    foreach (var h in IntoChest(chest, [])) { yield return h; }
                    if (Failure is not null) yield break;
                }

                foreach (var chest in house.Chests.Except(survey).Concat(survey))
                {
                    if (survey.Contains(chest))
                    {
                        if (rest.Count == 0 || Memory.Occupied(chest.Guid) >= Memory.Capacity(chest.Guid) ||
                            Allowed(rest).Count == 0) continue;
                    }
                    if (Failure is not null || (rest.Count == 0 && !Wants(chest) && !TakeWants(chest) && !WantsPack(chest)))
                    {
                        continue;
                    }

                    if (_chests > 0 && rest.Count > 0)
                    {
                        Log($"storage: recovery=next-chest: {rest.Count} items left; to the next chest 0x{chest.Guid:X8}");
                    }

                    if (!survey.Contains(chest)) _chests++;
                    foreach (var h in IntoChest(chest, rest)) { yield return h; }
                }

                _left = rest;
                if (Failure is not null)
                {
                    yield break;
                }

                _takeMissing = TakePending();
                foreach (var guid in _takeMissing)
                {
                    Log(string.Create(CultureInfo.InvariantCulture, $"storage: take: 0x{guid:X8} is in none of the {_chests} chests opened: {StorageOrderRule.NotInChest}"));
                }

                if (_noRoom.Count > 0)
                {
                    Fail("take-back-no-room", "quest materials stay in the chest, her packs have no room for them: " + string.Join("; ", _noRoom));
                    yield break;
                }

                if (rest.Count > 0)
                {
                    Log($"storage: no more storage room: {rest.Count} items stay in the packs ({string.Join(", ", rest.Select(r => r.Name))})");
                }

                Reason = rest.Count > 0
                    ? Memory.Used(house) >= Memory.Capacity(house) ? "chests-full" : "storage-ceiling"
                    : _moved > 0 ? "stored" : _taken > 0 ? "fetched" : _installed > 0 ? "packs-installed" : planned.Count > 0 ? "move-refused" : "looked";
                var armour = ArmourSetMemory.For(S.State);
                armour.Note(ArmourStoreEventKind.Stored, _armourStored);
                if (_keepStored > 0)
                {
                    armour.Say(Autopilot.AutopilotPlain.GearToVilla(BuffBotWire.Name, _keepStored));
                }

                if (_bagsStored > 0)
                {
                    armour.Say(Autopilot.AutopilotPlain.SalvageToVilla(_bagsStored));
                }

                armour.Note(ArmourStoreEventKind.FetchedFromVilla, _armourTaken);
                if (_armourTaken > 0 && armour.Plan.Wanted)
                {
                    Stage = "armour-set";
                    var swap = new ArmourSwapResult();
                    foreach (var h in ArmourSetSwap.Run(S, armour.Plan, Log, Describe, swap, Context)) { yield return h; }

                    armour.Note(swap.Worn ? ArmourStoreEventKind.SetWorn : ArmourStoreEventKind.SwapFailed, swap.Worn ? armour.Plan.Pieces.Count : swap.Tried ? 1 : 0, swap.Worn ? armour.Plan.Dark.Count : 0);
                    Log("storage: armour set: " + (swap.Worn ? "worn" : "not worn") + ": " + swap.Why);
                    if (swap.Worn || swap.Stale)
                    {
                        armour.Plan = ArmourSetPlan.None;
                    }
                }

                if (back)
                {
                    Stage = "back";
                    foreach (var h in GoHome()) { yield return h; }
                    if (Failure is null && _installed > 0)
                        foreach (var h in ReplacePacks()) { yield return h; }
                }

                if (Failure is null && planned.Count > 0 && _moved == 0 && _taken == 0 && _installed == 0)
                    Fail(Reason, $"no transfers made for {planned.Count} planned deposits");
            }
            finally
            {
                Emit();
            }
        }

        private List<KeepItem> Allowed(List<KeepItem> rest)
        {
            if (rest.Count == 0 || Memory.Used(_house, liveOnly: true) is not { } used) return [];
            var keep = GearKeepMemory.For(S.State);
            var plan = keep.Acts(OutfitScoreDesk.For(S.State).KeepMode) ? keep.Plan : null;
            var priority = rest.Where(r => plan?.Of(r.Guid) is { Held: true, IsSpare: false } &&
                !keep.Released.Contains(r.Guid)).Select(r => r.Guid).ToArray();
            var byId = rest.ToDictionary(r => r.Guid);
            return [.. VillaSchedule.Fits(priority, [.. byId.Keys], used, Memory.Capacity(_house))
                .Select(g => byId[g])];
        }

        /// <summary>One chest: the walk, the open, the take-back of quest materials, the moves its room allows (removing the moved and the refused from <paramref name="rest"/>), the close.</summary>
        private IEnumerable<ActionHandle?> IntoChest(PlacedThing chest, List<KeepItem> rest)
        {
            Stage = "chest";
            var reached = false;
            foreach (var h in Meet(chest, TravelPurpose.Cell, ChestRange, QuestStepLeg.UseReachMetres, g => reached = g != 0)) { yield return h; }

            if (!reached)
            {
                Fail("chest-unreached", $"the chest 0x{chest.Guid:X8} was not met in reach: {LastTravelFailure ?? "not seen in reach"}");
                yield break;
            }

            var open = S.Actions.OpenContainer(chest.Guid, ActionSource.Automation);
            yield return open;
            if (open.Outcome is not { Kind: ActionOutcomeKind.Confirmed } || S.State.Containers.Viewed is not { } view || view.Guid != chest.Guid)
            {
                Fail("chest-closed", $"the chest 0x{chest.Guid:X8} did not open: {Describe(open)}");
                yield break;
            }

            foreach (var h in Until(() => VillaPacks.Ready(S.State, view), MoveSeconds)) { yield return h; }
            if (!VillaPacks.Ready(S.State, view) || S.State.Containers.Viewed != view)
            {
                Fail("chest-unread", $"incomplete inventory for chest 0x{chest.Guid:X8} or its pack");
                yield break;
            }
            Memory.Saw(chest.Guid, view.AllEntries.Select(e => ThingOf(e.Guid) with
                { PackSlots = view.Packs.ContainsKey(e.Guid) ? VillaPacks.Slots(S.State, e.Guid) : 0 }), S.Clock.Now);
            foreach (var h in ReadArmour(chest)) { yield return h; }

            foreach (var h in TakeBack(chest)) { yield return h; }

            if (S.State.Containers.Viewed is not { } still || still.Guid != chest.Guid)
            {
                Fail("chest-closed", $"the chest 0x{chest.Guid:X8} closed during the take-back");
                yield break;
            }

            if (_packShop is not null && still.Entries.All(e => e.ContainerType == 0) && !rest.Any(i => i.IsPack))
                foreach (var h in FitPack(still)) { yield return h; }
            if (Failure is not null) yield break;
            var inItems = still.AllEntries.Count(e => e.ContainerType == 0);
            var inPacks = still.Entries.Count(e => e.ContainerType != 0);
            var capacity = Memory.Capacity(chest.Guid);
            var (moves, refused) = StorageRule.Plan(Allowed(rest), inItems, inPacks, capacity);
            Log(string.Create(CultureInfo.InvariantCulture, $"storage: the chest 0x{chest.Guid:X8} holds {inItems} of {capacity} items and {inPacks} of {VillaFacts.ChestPacks} packs: {moves.Count} moves, {rest.Count - moves.Count} wait"));
            Stage = "move";
            foreach (var item in moves)
            {
                var target = VillaPacks.Destination(S.State, still, item.IsPack);
                if (target == 0 || S.State.Containers.Viewed != still) break;
                rest.Remove(item);
                if (!S.State.Self.Inventory.Contains(item.Guid) || S.State.Self.Inventory.TryGetEquipped(item.Guid, out _))
                {
                    _refused.Add("not-held");
                    Log($"storage: recovery=move-refused: '{item.Name}' 0x{item.Guid:X8} is no longer a pack item");
                    continue;
                }

                var thing = ThingOf(item.Guid);
                var record = S.State.Objects.TryGet(item.Guid, out var stored) && stored is not null ? SelfEquipJudge.CandidateOf(S.State, stored) : null; // read before the move: the chest's view carries no appraisal
                var bag = S.State.Objects.TryGet(item.Guid, out var moving) && moving is not null && SalvageGoals.For(S.State).StoresBag(moving);
                var move = S.Actions.MoveToPack(item.Guid, target, 0, ActionSource.Automation);
                yield return move;
                bool Landed() => !S.State.Self.Inventory.Contains(item.Guid) && S.State.Containers.Viewed == still &&
                    S.State.Containers.TryGet(target, out var destination) && destination.Contains(item.Guid);
                foreach (var h in Until(Landed, MoveSeconds)) { yield return h; }

                var landed = Landed();
                if (move.Outcome is not { Kind: ActionOutcomeKind.Confirmed } || !landed)
                {
                    _refused.Add("move-refused");
                    Log($"storage: recovery=move-refused: '{item.Name}' 0x{item.Guid:X8} did not land in the chest ({Describe(move)}; held {Yes(S.State.Self.Inventory.Contains(item.Guid))}); it stays in the packs");
                    continue;
                }

                _moved++;
                Memory.Stored(chest.Guid, thing, S.Clock.Now);
                var kept = GearKeepMemory.For(S.State).ToVilla.Remove(item.Guid); // the gear keep holds it and the bank could not take it: recorded so the outfit search counts it
                kept &= !bag; // a bag of salvage is told as salvage, and no outfit counts it
                _keepStored += kept ? 1 : 0;
                _bagsStored += bag ? 1 : 0;
                kept |= GearKeepMemory.For(S.State) is var keep && keep.Acts(OutfitScoreDesk.For(S.State).KeepMode) && keep.Plan?.Of(item.Guid) is { Held: true }; // stored by the keep with no bank on her way: recorded all the same, jewellery too
                if (record is not null && (kept || ArmourStore.IsCantripArmour(record, SpellName, CantripJudge.Of(S.State))))
                {
                    Armour.Stored(chest.Guid, record);
                    _armourStored++;
                }

                Log($"storage: check after the move: '{item.Name}' 0x{item.Guid:X8} is in the chest 0x{chest.Guid:X8}");
            }

            foreach (var (item, token) in refused.Where(r => r.Token is not ("chest-full" or "pack-slot-full")))
            {
                rest.Remove(item);
                _refused.Add(token);
            }

            var close = S.Actions.CloseContainer(chest.Guid, ActionSource.Automation);
            yield return close;
            foreach (var h in Until(() => S.State.Containers.Viewed is null, 2)) { yield return h; }

            if (S.State.Containers.Viewed is not null)
            {
                Check(false, $"storage: the chest 0x{chest.Guid:X8} view is still open after the close: {Describe(close)}");
            }
        }

        /// <summary>
        /// The take-back from the open <paramref name="chest"/>, check, act, check: the pieces an order names first, then every quest material it lists, as many as fit her main pack's slots and her burden, each into the main
        /// pack. An order's piece that does not fit stays in the chest by name and the trip goes on; a material that does not fit fails the trip once the chest is closed, as before.
        /// </summary>
        private IEnumerable<ActionHandle?> TakeBack(PlacedThing chest)
        {
            var c = CultureInfo.InvariantCulture;
            var found = new List<ChestItem>();
            var neverKeptRoom = PackView.MainPackFree(S.State) - GearKeep.TakeBackFreeSlots; // a note or a caster comes out only while her main pack keeps its free slots: no sale loot is dropped for one
            foreach (var entry in S.State.Containers.Viewed!.AllEntries.Where(e => e.ContainerType == 0))
            {
                if (!S.State.Objects.TryGet(entry.Guid, out var o))
                {
                    continue;
                }

                if (entry.ContainerType == 0 && VillaSchedule.ComesBack(o.ItemType))
                {
                    if (neverKeptRoom-- > 0)
                    {
                        found.Add(new ChestItem(entry.Guid, o.Name, o.Weenie.WeenieClassId, (int)(o.Weenie.Burden ?? 0), string.Empty, Ordered: true, NeverKept: true));
                    }
                }
                else if (take.Contains(entry.Guid))
                {
                    found.Insert(found.Count(f => f.Ordered), new ChestItem(entry.Guid, o.Name, o.Weenie.WeenieClassId, (int)(o.Weenie.Burden ?? 0), string.Empty, Ordered: true)); // the order's pieces first: the trip was sent for them
                }
                else if (materials.QuestOf(o.Weenie.WeenieClassId) is { } key)
                {
                    found.Add(new ChestItem(entry.Guid, o.Name, o.Weenie.WeenieClassId, (int)(o.Weenie.Burden ?? 0), key));
                }
            }

            if (neverKeptRoom < 0)
            {
                Log(string.Create(c, $"storage: take back: {-neverKeptRoom} trade note(s) or caster(s) stay in the chest 0x{chest.Guid:X8}: her main pack keeps {GearKeep.TakeBackFreeSlots} free slots"));
            }

            if (found.Count == 0)
            {
                if (materials.Count > 0 || take.Count > 0)
                {
                    Log($"storage: take back: the chest 0x{chest.Guid:X8} holds no {(take.Count > 0 ? "piece the order names and no " : string.Empty)}quest material");
                }

                yield break;
            }

            Stage = "take-back";
            var load = LootContext.Of(S.State);
            var free = PackView.MainPackFree(S.State);
            var (takes, refused) = StorageRule.TakeBack(found, free, load.Burden, load.Capacity);
            for (var made = 0; made < found.Count && refused.Any(r => r.Token == "no-slot"); made++)
            {
                // the plan's own no-slot answer, the one room rule (FreeRoomForPickUp): one piece of sale loot goes, never a piece she is fetching, then the plan is read again
                var dropped = false;
                var first = refused.First(r => r.Token == "no-slot").Item;
                foreach (var h in FreeRoomForPickUp(first.Name, first.Guid, S.State.Chat.Total, null, d => dropped = d, new HashSet<uint>(take.Concat(_took)), refused: true)) { yield return h; }

                if (!dropped)
                {
                    break;
                }

                load = LootContext.Of(S.State);
                free = PackView.MainPackFree(S.State);
                (takes, refused) = StorageRule.TakeBack(found, free, load.Burden, load.Capacity);
            }

            var what = take.Count == 0 ? $"{found.Count} quest materials" : $"{found.Count} pieces to take";
            Log(string.Create(c, $"storage: take back: check before: the chest 0x{chest.Guid:X8} holds {what} ({string.Join(", ", found.Select(f => f.NeverKept ? $"'{f.Name}' never kept here" : f.Ordered ? $"'{f.Name}' for an order" : $"'{f.Name}' for {f.QuestKey}"))}); her main pack has {free} free slots, burden {load.Burden} of {load.Capacity}: {takes.Count} fit, {refused.Count} do not"));
            foreach (var (item, token) in refused)
            {
                _takeRefused++;
                if (item.Ordered)
                {
                    _takeNoRoom.Add(item.Guid);
                }
                else
                {
                    _noRoom.Add(string.Create(c, $"'{item.Name}' 0x{item.Guid:X8} ({token}, burden {item.Burden})"));
                }

                Log(string.Create(c, $"storage: take back: '{item.Name}' 0x{item.Guid:X8} stays in the chest: {token} ({Purpose(item)}){(item.Ordered ? ": " + StorageOrderRule.NoRoom : string.Empty)}"));
            }

            foreach (var item in takes)
            {
                Log($"storage: take back: '{item.Name}' 0x{item.Guid:X8} from the chest 0x{chest.Guid:X8}: {Purpose(item)}");
                var mark = S.State.Chat.Total;
                var move = S.Actions.MoveToPack(item.Guid, 0, 0, ActionSource.Automation);
                yield return move;
                foreach (var h in Until(() => S.State.Self.Inventory.Contains(item.Guid) && S.State.Containers.Viewed is { } v && !v.ContainsItem(item.Guid), MoveSeconds)) { yield return h; }

                if (!S.State.Self.Inventory.Contains(item.Guid))
                {
                    var again = false;
                    foreach (var h in FreeRoomForPickUp(item.Name, item.Guid, mark, move, d => again = d, new HashSet<uint>(take.Concat(_took)))) { yield return h; }

                    if (again && S.State.Containers.Viewed is { } open && open.Guid == chest.Guid)
                    {
                        Log($"storage: take back: recovery=pick-up-again: '{item.Name}' 0x{item.Guid:X8} was refused for room; room is made, one more move");
                        move = S.Actions.MoveToPack(item.Guid, 0, 0, ActionSource.Automation);
                        yield return move;
                        foreach (var h in Until(() => S.State.Self.Inventory.Contains(item.Guid) && S.State.Containers.Viewed is { } v && !v.ContainsItem(item.Guid), MoveSeconds)) { yield return h; }
                    }
                }

                var landed = S.State.Self.Inventory.Contains(item.Guid);
                if (move.Outcome is not { Kind: ActionOutcomeKind.Confirmed } || !landed)
                {
                    _takeRefused++;
                    if (item.Ordered)
                    {
                        _takeFailed.Add(item.Guid);
                    }
                    else
                    {
                        _noRoom.Add($"'{item.Name}' 0x{item.Guid:X8} (refused: {Describe(move)})");
                    }

                    Log($"storage: take back: recovery=take-refused: '{item.Name}' 0x{item.Guid:X8} did not come into the packs ({Describe(move)})");
                    continue;
                }

                _taken++;
                if (item.Ordered)
                {
                    _took.Add(item.Guid);
                }

                Memory.Took(chest.Guid, item.Guid, S.Clock.Now);
                Armour.Took(item.Guid);
                _armourTaken += ArmourSetMemory.For(S.State).Plan.Holds(item.Guid) ? 1 : 0;
                Log($"storage: take back: check after: '{item.Name}' 0x{item.Guid:X8} is in the packs");
            }
        }

        /// <summary>Why a piece is taken, in words: <c>an order names it</c>, or <c>the quest &lt;key&gt; uses it</c>.</summary>
        private static string Purpose(ChestItem item) => item.NeverKept ? "the chests never keep a trade note or a caster" : item.Ordered ? "an order names it" : $"the quest {item.QuestKey} uses it";

        /// <summary>The memory's view of an item in the object table.</summary>
        private ChestThing ThingOf(uint guid) =>
            S.State.Objects.TryGet(guid, out var o) ? new ChestThing(guid, o.Weenie.WeenieClassId, o.Name, o.Weenie.StackSize ?? 1, o.ItemType) : new ChestThing(guid, 0, "an unknown item", 1);

        /// <summary>The rule's view of an item: held, worn, a pack, attuned (from the appraisal; null when unread), the quest that uses it.</summary>
        private KeepItem ItemOf(uint guid)
        {
            var held = S.State.Self.Inventory.Contains(guid);
            var worn = S.State.Self.Inventory.TryGetEquipped(guid, out _);
            var known = S.State.Objects.TryGet(guid, out var o);
            bool? attuned = S.TryGetAppraisal(guid, out var appraisal) ? GearScore.Attuned(appraisal) : null;
            var isPack = known && (o!.ItemType & ContainerItemType) != 0;
            return new KeepItem(guid, known ? o!.Name : "an unknown item", isPack, attuned, held, worn, known ? materials.QuestOf(o!.Weenie.WeenieClassId) : null);
        }

        /// <summary>The ItemType bit of a container (ACE <c>ItemType.Container</c>).</summary>
        private const uint ContainerItemType = 0x00000200;

        private void Emit()
        {
            if (_lined)
            {
                return;
            }

            _lined = true;
            Log(LinePrefix + " " + Fields());
        }
    }
}
