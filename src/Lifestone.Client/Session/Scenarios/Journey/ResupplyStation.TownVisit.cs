using System.Globalization;
using System.Numerics;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// The town visit's one walk (docs/autopilot-rules.md, "The town visit's order"; docs/session.md section 149, "The town visit's order"), shared by the trip's resupply and the town stop's sale: the stops are planned once by
/// <see cref="TownVisitRoute"/>, each vendor is walked to once and everything done there is done in that stop, and the check after names any vendor walked to twice.
/// </summary>
public sealed partial class ResupplyRun
{
    /// <summary>ItemTypes a vendor may take as her gear: ACE's MeleeWeapon, Armor, Clothing, Jewelry, MissileWeapon and Caster (ACE.Entity/Enum/ItemType.cs).</summary>
    private const uint GearItemTypes = 0x1 | 0x2 | 0x4 | 0x8 | 0x100 | 0x8000;

    private OutfitStarted? _outfitStarted;
    private readonly List<GroundVendor> _walkedTo = [];
    private readonly List<string> _skippedStops = [];
    private readonly HashSet<ResupplyBuy> _restWaits = new(ReferenceEqualityComparer.Instance);

    /// <summary>The vendors the visit walked to, in order: one entry for each walk to a counter she did not already stand at.</summary>
    public IReadOnlyList<GroundVendor> WalkedTo => _walkedTo;

    /// <summary>The stops of the visit's route that were not made, by vendor name, each with its reason in the log.</summary>
    public IReadOnlyList<string> SkippedStops => _skippedStops;

    /// <summary>The outfit search's second half (<see cref="OutfitAwait"/>) when one was begun and not yet waited for; nothing otherwise. The 30 s bound counts from this wait.</summary>
    private IEnumerable<ActionHandle?> OutfitAnswer(string where)
    {
        if (_outfitStarted is not { } started)
        {
            yield break;
        }

        _outfitStarted = null;
        foreach (var h in OutfitAwait(started, where)) { yield return h; }
    }

    /// <summary>
    /// An Ust bought at an open shop that lists it while salvage acts and she holds none (docs/autopilot-rules.md, "Gear and supplies"). A refused buy is named and waits for the next visit: salvage does nothing without the tool.
    /// </summary>
    private IEnumerable<ActionHandle?> BuyUstHere(GroundVendor vendor, uint guid, VendorStock opened)
    {
        var goals = SalvageGoals.For(S.State);
        if (!goals.Acting || !goals.WantsUst(S.State) || !opened.Entries.Any(e => e.WeenieClassId == SalvageMaterials.UstWcid))
        {
            yield break;
        }

        var counter = new VendorBuyResult();
        var host = new VendorCounterHost("salvage", Log, Until, () => PackView.MainPackFree(S.State));
        foreach (var h in VendorCounter.Buy(S, new VendorBuyRequest(guid, SalvageMaterials.UstWcid, 1) { VendorName = vendor.Name, WareName = "Ust" }, counter, host)) { yield return h; }

        var held = SalvageGoals.HeldUst(S.State) != 0;
        Log(Text($"salvage: check after the buy at {vendor.Name}: an Ust in her packs: {(held ? "yes" : "no")}{(held ? string.Empty : $" ({counter.Why}): salvage waits for the next visit")}"));
        if (held)
        {
            ArmourSetMemory.For(S.State).Say(Autopilot.AutopilotPlain.SalvageToolBought(vendor.Name));
        }
    }

    /// <summary>Salvage at the visit (docs/autopilot-rules.md, "Gear and supplies"): the same step as the field's (<see cref="SalvageRun"/>), one press after another until nothing is left to press.</summary>
    private IEnumerable<ActionHandle?> SalvageAtVisit(HuntingGround ground)
    {
        while (SalvageRun.Begin(S.State, ground, S.Clock.Now, (line, _) => Log(line), now: true) is { } run)
        {
            while (run.Step(S, S.Clock.Now) == SalvageRunState.Running)
            {
                yield return null;
            }

            if (run.State == SalvageRunState.Failed)
            {
                yield break;
            }
        }
    }

    /// <summary>
    /// The bank touch (docs/rating.md, "The gear keep", "The visit"): with the outfit's answer in and before the sale's list is read, a stop at the bot for the bank alone, so the pieces the keep lets go are sold on this visit
    /// and the outfit's pieces he holds are worn on it. It runs only when his bank serves the run, the keep acts, he is in view, and there is a piece to take back (or, with no later stop at him, one to leave). Check after:
    /// the stop's verdict and what her book still holds of them. Nothing here fails the visit: the pieces wait for the next stop at him.
    /// </summary>
    private IEnumerable<ActionHandle?> BankTouch(HuntingGround ground)
    {
        var memory = GearKeepMemory.For(S.State);
        if (Context.Facts.BuffBotBankOn?.Invoke() != true || memory.Plan is not { } plan || !memory.Acts(OutfitScoreDesk.For(S.State).KeepMode))
        {
            yield break;
        }

        var (back, worn) = BankTouchDue(plan, BankBook.Shared.Pieces, memory.Released);
        if (_outfit?.Plan.Kind == ArmourSetKind.Keep)
        {
            worn = 0; // the keep protects a deferred winner, but the visit does not need to retrieve it
        }

        var later = Context.Facts.BuffBotOn?.Invoke() == true;
        var give = later ? 0 : BankBook.Deposits(S.State, id => Context.Spells.TryGetValue(id, out var info) ? info.Name : null, static _ => { }, plan, memory.Released).Count;
        var deliver = !later && (WrenArmor.DeliveryDue(S, ground) || WrenWorkshop.BankUpgradeDue(S.State, plan));
        if (back + worn + give == 0 && !deliver)
        {
            Log("town visit: no bank touch: the bot holds no piece the gear keep lets go and none this outfit wears" + (later ? string.Empty : ", and she carries none to leave with him"));
            yield break;
        }

        if (!BuffBotRule.FindBot(S.State, out _))
        {
            Log(Text($"town visit: no bank touch: {BuffBotWire.Name} is not in view from here ({back} piece(s) to take back for the sale, {worn} for the outfit, {give} to leave): they wait for the next stop at him"));
            yield break;
        }

        Log(Text($"town visit: the bank touch before the sale: check before: the bot holds {back} piece(s) the gear keep lets go and {worn} this outfit wears; {give} to leave with him now; Wren delivery due: {deliver}; her packs have {PackView.ReceiveRoom(S.State)} free slot(s)"));
        if (OutfitSearchModeOn(ground) == GearJudgeMode.On && _outfit is { } outfit)
        {
            ArmourSetMemory.For(S.State).Plan = outfit.Plan; // the bot gives back the pieces the set names: the visit's answer is the set from here on, as OutfitActs keeps it, so they come back and go on before the sale
        }

        var stop = new BuffBotStation(bankOnly: true, beforeSale: true).Start(Context);
        var status = stop.Step(S, S.Clock.Now);
        while (status == ScenarioStatus.Running)
        {
            yield return null;
            status = stop.Step(S, S.Clock.Now);
        }

        var (backAfter, wornAfter) = BankTouchDue(plan, BankBook.Shared.Pieces, memory.Released);
        Log(Text($"town visit: the bank touch ended {status}: {stop.VerdictFields()}; check after: the bot still holds {backAfter} piece(s) the gear keep lets go and {wornAfter} this outfit wears{(backAfter + wornAfter > 0 ? " (they wait for the next stop at him)" : string.Empty)}"));
    }

    /// <summary>What a bank touch would take back: the banked pieces the keep does not hold (the sale's) or whose record is to be read again (<see cref="BankedPiece.ReadAgain"/>), and those the outfit for now wears.</summary>
    internal static (int Back, int Worn) BankTouchDue(GearKeepPlan plan, IReadOnlyCollection<BankedPiece> banked, IReadOnlySet<uint> released) =>
        (banked.Count(b => b.ReadAgain || (plan.Of(b.Guid) is { } p && (!p.Held || released.Contains(b.Guid)))), banked.Count(b => plan.Of(b.Guid) is { Held: true, Reason: GearKeepReason.Worn } && !released.Contains(b.Guid)));

    /// <summary>
    /// The visit's route, planned once and logged: what the pea buyer takes, the buys of <see cref="_buyList"/> (when <paramref name="buys"/>), the vendors that may buy her gear and the note seller, merged into one stop for each
    /// vendor by <see cref="TownVisitRoute.Plan"/>. The gear stops are planned before the outfit's answer is in, so they are every vendor that buys an item the sale would offer now or a piece of gear she holds; a stop whose vendor
    /// buys nothing after the answer is skipped by name when she comes to it. Sets <see cref="_visits"/>.
    /// </summary>
    private IReadOnlyList<TownStop> TownVisitPlan(HuntingGround ground, List<(uint Guid, WorldObject Object)> planned, CellFrame here, bool buys)
    {
        var start = ResupplyPlanner.WorldMetres(here.CellId, here.Origin);
        var needs = new List<TownStopNeed>();
        var peas = planned.Where(k => FociComponents.IsPea(k.Object.Weenie.WeenieClassId)).ToList();
        if (peas.Count > 0)
        {
            var buyer = ground.Vendors.Where(v => peas.Any(p => v.Buys(p.Object.ItemType))).MinBy(v => Vector2.Distance(start, ResupplyPlanner.WorldMetres(v.Cell, v.Point)));
            if (buyer is null)
            {
                Log(Text($"town visit: {peas.Count} pea stack(s) to sell and no vendor of {ground.Home.Town} buys them: they stay in her pack"));
            }
            else
            {
                needs.Add(new TownStopNeed(buyer, [], Peas: true));
            }
        }

        if (buys)
        {
            needs.AddRange(_buyList.GroupBy(b => b.Vendor.Guid).Select(g => new TownStopNeed(g.First().Vendor, [.. g], Foci: g.Any(b => ResupplyPlanner.FociWcids.Value.Contains(b.Line.Wcid)))));
            if (SwapVendor(ground, planned.Count > 0) is { } swap)
            {
                needs.Add(new TownStopNeed(swap, [], Swap: true));
            }
        }

        _ = Sellers(ground, planned); // the sale's own log line: who buys the list as it stands
        var purseShort = buys && _buyList.Any(b => b.Rest); // the purse on arrival does not pay the planned buys: the loot the armour math never weighs is sold first
        if (_options.Loot && planned.Count > 0)
        {
            var sold = planned.Where(k => !FociComponents.IsPea(k.Object.Weenie.WeenieClassId)).ToList(); // the peas are the pea stop's: a vendor is a gear stop only for the rest
            var trade = purseShort ? sold.Where(k => !ArmourStore.IsWeighed(S.State, k.Object)).ToList() : [];
            if (purseShort)
            {
                needs.AddRange(ResupplyPlanner.LootBuyers(ground, [.. trade.Select(k => k.Object.ItemType)]).Select(b => new TownStopNeed(b.Vendor, [], Trade: true)));
                Log(Text($"town visit: the purse on arrival, {FloorPurse()}, does not pay the planned buys: {trade.Count} item(s) the armour math never weighs are sold first, at the vendors that buy them; no armour or jewellery is sold before the outfit's answer"));
            }

            needs.AddRange(ResupplyPlanner.LootBuyers(ground, [.. (purseShort ? sold.Where(k => ArmourStore.IsWeighed(S.State, k.Object)) : sold).Select(k => k.Object.ItemType)]).Select(b => new TownStopNeed(b.Vendor, [], Gear: true)));
        }

        if (_options.Loot && _outfitStarted is not null)
        {
            // the answer is not in: a piece of gear the new keep frees is sold too, so every vendor that buys a piece she holds may be a stop (skipped by name when the answer sells nothing there)
            var types = PackItems().Where(p => purseShort ? ArmourStore.IsWeighed(S.State, p.Object) : (p.Object.ItemType & GearItemTypes) != 0).Select(p => p.Object.ItemType).ToList();
            needs.AddRange(ResupplyPlanner.LootBuyers(ground, types).Select(b => new TownStopNeed(b.Vendor, [], Gear: true)));
        }

        if (_options.Kit is null && NoteToBuy(ground) is { } note && ground.VendorSelling(note.Wcid) is { } noteSeller && (NotesDue(ground) > 0 || planned.Count > 0))
        {
            needs.Add(new TownStopNeed(noteSeller, [], Notes: true));
        }

        var salvage = SalvageGoals.For(S.State);
        if (buys && salvage.WantsUst(S.State) && ground.Vendors.FirstOrDefault(v => v.Wcid == SalvageMaterials.UstSellerWcid) is { } ustSeller)
        {
            if (salvage.Acting)
            {
                needs.Add(new TownStopNeed(ustSeller, [], Ust: true));
            }
            else
            {
                Log($"salvage: she holds no Ust: a visit would stop at {ustSeller.Name} to buy one (salvage = report: nothing is bought)");
            }
        }

        var route = TownVisitRoute.Plan(needs, start, here.CellId, WindowFor);
        foreach (var late in route.Where(r => r.SwapDeferred))
        {
            Log(Text($"town visit: the Sack's swap at {late.Vendor.Name} waits for the next visit: its stop sells or is paid by a sale and must come before the stop that buys a focus, and no store is walked to twice"));
        }

        _visits = [.. route.Select(s => new ResupplyVisit(s.Vendor, s.Buys, s.Peas || s.Gear || s.Trade, planned.Count(k => s.Vendor.Buys(k.Object.ItemType))))];
        if (_visits.Count > 1)
        {
            _ = ResupplyPlanner.OutdoorStopsFirst(_visits, here.CellId, out var orderWhy);
            Log("resupply: the walk's order: " + orderWhy + " (within each group of the route)");
        }

        Log(TownVisitRoute.Line(route));
        return route;
    }

    /// <summary>
    /// The route's stops, each walked to once (<see cref="VisitVendor"/> does everything of the stop). A stop that needs no outfit answer is made at once, the peas' sale among it; before the first stop that does, the answer is
    /// waited for (<see cref="OutfitAnswer"/>), the bank touch brings her pieces back, she puts the outfit on (<see cref="WearBeforeSale"/>) and the sale list is made again from the keep, the pieces she took off among it. A stop of the answer's kind where nothing sells and nothing is bought is skipped by name, not walked to; the notes are bought after the wear, at one walk of their own.
    /// </summary>
    private IEnumerable<ActionHandle?> TownVisitStops(HuntingGround ground, IReadOnlyList<TownStop> route, List<(uint Guid, WorldObject Object)> planned)
    {
        var offer = planned;
        var answered = false;
        AllotBegin(ground, route);
        for (var i = 0; i < route.Count; i++)
        {
            var stop = route[i];
            if (stop.Phase != TownStopPhase.Free && !answered)
            {
                answered = true;
                foreach (var h in OutfitAnswer(Text($"{stop.Vendor.Name}, the first stop that needs it"))) { yield return h; }

                foreach (var h in SalvageAtVisit(ground)) { yield return h; } // after the answer, which says what the sale would sell; before the bank, which takes the full bags

                foreach (var h in BankTouch(ground)) { yield return h; }

                foreach (var h in WearBeforeSale(ground)) { yield return h; }

                offer = SaleItems(ground);
                Log(Text($"town visit: the outfit's answer is in: the sale offers {offer.Count} item(s) (before it, {planned.Count})"));
            }

            var free = stop.Phase == TownStopPhase.Free;
            var items = free ? [.. planned.Where(k => FociComponents.IsPea(k.Object.Weenie.WeenieClassId) || (stop.Trade && !ArmourStore.IsWeighed(S.State, k.Object)))] : offer;
            var count = items.Count(k => stop.Vendor.Buys(k.Object.ItemType));
            var sellsHere = count > 0 || stop.Return;
            var buys = free ? stop.Buys : RemediesNow(ground, stop.Vendor, stop.Buys);
            var paid = buys.Count > 0 && Allot(ground, buys, log: false, string.Empty).Count > 0; // a stop that sells is walked anyway and allotted after its sale (VisitVendor)
            if (!free && !paid && count == 0 && !stop.Return && !stop.Swap && !stop.Ust) // the notes are bought at step 10 (ConvertCoin), once, so a stop that only holds them is no business of the walk
            {
                _skippedStops.Add(stop.Vendor.Name);
                _ = Allot(ground, buys, log: false, stop.Vendor.Name, stop.Vendor, commit: true); // each buy that waits is named
                _visits = [.. _visits.Where(v => v.Vendor.Guid != stop.Vendor.Guid)];
                Log(Text($"town visit: stop {i + 1} of {route.Count}, {stop.Vendor.Name}, skipped: the answer sells nothing there and nothing is bought (the notes are bought after the wear, once): not walked to"));
                continue;
            }

            Log(Text($"town visit: stop {i + 1} of {route.Count}: {stop.Vendor.Name} ({stop.Tasks})"));
            var opened = Vendors;
            foreach (var h in VisitVendor(ground, new ResupplyVisit(stop.Vendor, buys, count > 0, count), items)) { yield return h; }

            if (stop.Swap)
            {
                if (Vendors > opened)
                {
                    foreach (var h in PackSwapPass(ground, stop.Vendor)) { yield return h; } // the focus buys of the earlier stops are in: the swap reads what she holds now
                }
                else
                {
                    SackSwap = "aside";
                    Log(Text($"packs: swap: {stop.Vendor.Name} was not reached{(_unreachable is { } why ? $" ({why})" : string.Empty)}: the swap waits for the next visit"));
                }
            }

            AllotRelease([.. stop.Buys, .. RemediesAt(stop.Vendor)]); // a stop not reached (no vendor, no room) frees the coin its buys held

            foreach (var rest in stop.Buys.Where(b => b.Rest && b.Remedy is null).Concat(_restStock.Where(b => b.Remedy is not null && b.Vendor.Guid == stop.Vendor.Guid))) // his kits and drinks as they were chosen last
            {
                if (_restStock.Contains(rest))
                {
                    Log(Text($"town visit: TODO(town-visit-rest-buys): {rest.Line.Name} at {stop.Vendor.Name}: check after: {GearInventory.CountOf(S.State, [], rest.Line.Wcid)} held, keep {rest.Line.Keep}"));
                    continue;
                }

                var held = ScrollsHeld(rest.Line.Wcid).Count;
                Log(Text($"town visit: TODO(town-visit-rest-buys): {rest.Line.Name} at {stop.Vendor.Name}: check after: {(held > 0 ? "the scroll is in the pack" : "the scroll is not in the pack")}"));
                if (held > 0 && _restBuys.TryGetValue(rest, out var learn) && !_toRead.Any(l => l.SpellId == learn.SpellId))
                {
                    _toRead.Add(learn); // bought late: read after the walk like any bought scroll
                    _restCounters?.ReleaseLearn(learn.SpellId); // the hold WaitLearn set is the next trip's: this scroll is bought
                }
            }
        }
    }

    /// <summary>Why a rest focus is not bought now, or null when it is or is none. Its load is asked at its own stop alone: before it the sales still take burden, and its coin stays set aside.</summary>
    private string? FocusHeldBack(HuntingGround ground, ResupplyBuy buy, bool atItsStop) =>
        _restFoci.Contains(buy) && ScrivenerCatalog.Default.Foci.FirstOrDefault(f => f.Wcid == buy.Line.Wcid) is { } focus
            ? FocusWithoutSpells(focus) ?? (atItsStop ? FocusOverLoad(ground, focus) : null)
            : null;

    /// <summary>
    /// Why a rest focus is not bought, or null when its school has a spell she holds or buys this visit (a focus is what makes those spells castable; ACE casts a school without it on the account's full formula, Player_Magic.cs:406
    /// refuses with YouDontHaveAllTheComponents when the pack lacks it). The school of a spell is the spell table's.
    /// </summary>
    private string? FocusWithoutSpells(ScrivenerFocus focus)
    {
        var school = focus.School;
        var spells = S.State.Self.Spellbook.Spells.Keys.Concat(_toRead.Select(l => l.SpellId)).Concat(_restBuys.Values.Select(l => l.SpellId));
        return spells.Any(id => Context.Spells.TryGetValue(id, out var info) && info.School == school)
            ? null
            : $"no {school} spell is in her book or bought this visit, so the focus has nothing to make castable";
    }

    /// <summary>Check after: a trained school with spells in her book and neither its focus nor the full formula's components in the pack is a WARNING naming the school, the coin and why: ACE refuses every cast of it (Player_Magic.cs:406, YouDontHaveAllTheComponents).</summary>
    private void FociStillMissing()
    {
        if (!S.State.Policy.StarterFoci || !S.State.Self.Spellbook.IsKnown)
        {
            return;
        }

        var held = GearInventory.CountAll(S.State, out var unsettled);
        if (unsettled > 0 || string.IsNullOrEmpty(_options.AccountName ?? Context.Facts.FormulaAccount))
        {
            return;
        }

        var account = _options.AccountName ?? Context.Facts.FormulaAccount;
        foreach (var focus in ScrivenerCatalog.Default.Foci)
        {
            if (AccountFormula.HoldsFocus(held, focus.School) || !FociPlan.Trained(focus.School, S.State.Self.Qualities))
            {
                continue;
            }

            var short1 = S.State.Self.Spellbook.Spells.Keys
                .Select(id => Context.Spells.TryGetValue(id, out var info) && info.School == focus.School ? info : null)
                .FirstOrDefault(info => info is not null && LevelFloor.ShortOf(held, info, out _, account));
            if (short1 is not null)
            {
                LevelFloor.ShortOf(held, short1, out var need, account);
                Log(Text($"WARNING: town visit: check after: {focus.School} spells are in her book ({short1.Name} among them) and neither {focus.Name} nor the full formula's components are held ({need}); coin {FloorPurse()}: ACE refuses every cast of the school (YouDontHaveAllTheComponents) (TODO(town-visit-foci-missing))"));
            }
        }
    }

    /// <summary>
    /// The grounds she can reach before her next visit (<see cref="ResupplyOptions.Reach"/>) and the visit's own, logged with why each is in: each stock line is bought to the largest of their keeps, never the sum. A line another
    /// ground keeps higher is raised to it; a line only another ground has is added. Another home town's ground is bought for by its own visit and is named and left out.
    /// </summary>
    private IReadOnlyList<ResupplyBuy> UnionStock(HuntingGround ground, IReadOnlyList<ResupplyBuy> list, ScarabStock scarabs, bool budgeted = true, bool log = true)
    {
        void Say(string line)
        {
            if (log)
            {
                Log(line);
            }
        }

        var reach = (_options.Reach ?? []).GroupBy(r => r.Ground.Key, StringComparer.Ordinal).Select(g => (g.First().Ground, Why: string.Join("; ", g.Select(r => r.Why)))).ToList();
        var own = reach.Where(r => string.Equals(r.Ground.Key, ground.Key, StringComparison.Ordinal)).Select(r => r.Why).ToList();
        if (reach.Count == 0)
        {
            return list;
        }

        Say(Text($"town visit: the buys are for the union of {reach.Count(r => !string.Equals(r.Ground.Key, ground.Key, StringComparison.Ordinal)) + 1} ground(s): {ground.Key} (the visit's own{(own.Count == 0 ? string.Empty : ": " + string.Join("; ", own))}), {string.Join(", ", reach.Where(r => !string.Equals(r.Ground.Key, ground.Key, StringComparison.Ordinal)).Select(r => $"{r.Ground.Key} ({r.Why})"))}: each line is bought to the largest keep among them, never the sum"));
        var union = list.ToList();
        foreach (var (other, why) in reach.Where(r => !string.Equals(r.Ground.Key, ground.Key, StringComparison.Ordinal)))
        {
            if (!string.Equals(other.Home.Town, ground.Home.Town, StringComparison.Ordinal))
            {
                Say(Text($"town visit: {other.Key} is hunted from {other.Home.Town}, not {ground.Home.Town}: its lines are bought there by its own visit, not in this union"));
                continue;
            }

            var counters = TripDesk.For(S.State).On(other);
            if (counters.Check(S.State).Kind == LogisticsKind.Unread)
            {
                Say(Text($"town visit: the counters of {other.Key} are not read: its lines are not in the union (TODO(town-visit-union-unread))"));
                continue;
            }

            foreach (var b in ResupplyPlanner.BuyList(other, counters, budgeted ? FloorPurse() : -1, null, scarabs).Where(b => b.Remedy is null)) // what heals him follows him and the town, not the ground: the visit's own list has it
            {
                var previous = ResupplyPlanner.Include(union, b);
                if (previous is null)
                {
                    Say(Text($"town visit: union: {b.Line.Name}: only {other.Key} ({why}) keeps it: keep {b.Line.Keep}, held {b.Held}: buy {b.Count} at {b.Vendor.Name}"));
                }
                else if (b.Count > previous.Count)
                {
                    Say(Text($"town visit: union: {b.Line.Name}: keep {previous.Line.Keep} on {ground.Key}, {b.Line.Keep} on {other.Key} ({why}): the larger, not the sum: buy {b.Count} (was {previous.Count}) at {previous.Vendor.Name}"));
                }
            }
        }

        return union;
    }

    /// <summary>
    /// A later stage of the same visit that still has vendors to see (the replace walk's buys, the scroll kits' components, a sale round the free slots held back): planned by <see cref="TownVisitRoute.Plan"/> and walked by
    /// <see cref="TownVisitStops"/>, so it is one rule for every caller and a vendor walked to again is named by the check after.
    /// </summary>
    private IEnumerable<ActionHandle?> TownVisitLate(HuntingGround ground, IReadOnlyList<ResupplyBuy> buys, List<(uint Guid, WorldObject Object)> sale, string why)
    {
        if ((buys.Count == 0 && sale.Count == 0) || S.State.Self.Position is not { } now)
        {
            yield break;
        }

        var needs = buys.GroupBy(b => b.Vendor.Guid).Select(g => new TownStopNeed(g.First().Vendor, [.. g])).ToList();
        if (sale.Count > 0)
        {
            needs.AddRange(ResupplyPlanner.LootBuyers(ground, [.. sale.Select(k => k.Object.ItemType)]).Select(b => new TownStopNeed(b.Vendor, [], Gear: true)));
        }

        var route = TownVisitRoute.Plan(needs, ResupplyPlanner.WorldMetres(now.CellId, now.Origin), now.CellId, WindowFor);
        _visits = [.. route.Select(s => new ResupplyVisit(s.Vendor, s.Buys, s.Gear, sale.Count(k => s.Vendor.Buys(k.Object.ItemType))))];
        Log(Text($"town visit: {why}: ") + TownVisitRoute.Line(route));
        foreach (var h in TownVisitStops(ground, route, sale)) { yield return h; }
    }

    /// <summary>
    /// Steps 1 to 3 of the order (<see cref="VisitPreface"/>) for a visit that stands at home and has not made them: the trip's station made them before it started this run (<see cref="TripPlan.PrefaceDone"/>); the town stop,
    /// the death's kit and the replace make them here. A step that fails is a loud line, never a stop of the visit.
    /// </summary>
    private IEnumerable<ActionHandle?> VisitPrefaceFirst(HuntingGround ground)
    {
        if (S.State.Self.Position is not { } where || !ResupplyPlanner.InHomeTown(ground, where.CellId))
        {
            yield break; // the visit's own home check names it
        }

        if (_options.Trip is { PrefaceDone: true })
        {
            Log("town visit: steps 1 to 3 (rebind, turn-ins, the experience spend): made at the start of this trip");
            yield break;
        }

        var preface = new VisitPreface(S, Context, Log, why => Log("WARNING: town visit: " + why), "town visit");
        foreach (var h in preface.Run()) { yield return h; }

        _options.Trip?.PrefaceDone = true;
    }

    /// <summary>Check after: the vendors walked to more than once are named; otherwise the walks and the stops skipped are counted.</summary>
    private void TownVisitCheckAfter(IReadOnlyList<TownStop> route, HuntingGround? ground = null)
    {
        foreach (var rest in _restStock.Where(r => !_walkedTo.Any(v => v.Guid == r.Vendor.Guid) || _restWaits.Contains(r)))
        {
            Log(Text($"town visit: TODO(town-visit-rest-buys): {rest.Line.Name} at {rest.Vendor.Name} was not bought in full this visit ({(_restWaits.Contains(rest) ? "the purse after the sales did not pay it all" : "its stop was not made")}); the purse is {FloorPurse()}: it waits for the next visit, not a second walk"));
        }

        if (ground is not null)
        {
            FociStillMissing();
            StockStillUnder(ground);
        }

        foreach (var rest in _restBuys.Keys.Where(r => !_walkedTo.Any(v => v.Guid == r.Vendor.Guid) || _restWaits.Contains(r)))
        {
            Log(Text($"town visit: TODO(town-visit-rest-buys): {rest.Line.Name} at {rest.Vendor.Name} was not bought this visit ({(_restWaits.Contains(rest) ? "the purse after the sales did not pay it" : "its stop was not made")}): it waits for the next visit, not a second walk"));
        }

        foreach (var focus in _restFoci.Where(r => !_walkedTo.Any(v => v.Guid == r.Vendor.Guid) || _restWaits.Contains(r)))
        {
            Log(Text($"town visit: TODO(town-visit-rest-buys): {focus.Line.Name} at {focus.Vendor.Name} was not bought this visit ({(_restWaits.Contains(focus) ? "the purse after the sales did not pay it, the load had no room for it, or no spell of its school is held or bought" : "its stop was not made")}); the purse is {FloorPurse()}: it waits for the next visit, not a second walk"));
        }

        var twice = TownVisitRoute.WalkedTwice(_walkedTo);
        Log(twice.Count == 0
            ? Text($"town visit: check after: {route.Count} stop(s) planned, {_walkedTo.Count} walk(s) ({(_walkedTo.Count == 0 ? "none" : string.Join(", ", _walkedTo.Select(v => v.Name)))}), no vendor walked to twice; skipped: {(_skippedStops.Count == 0 ? "none" : string.Join(", ", _skippedStops))}")
            : Text($"WARNING: town visit: check after: walked to more than once: {string.Join(", ", twice)} (each store once: TODO(town-visit-walked-twice))"));
    }

    /// <summary>Check after the visit's buys: each stock line a home vendor sells that still stands under its trip line is a WARNING naming the line, the coin held and why it was not bought.</summary>
    private void StockStillUnder(HuntingGround ground)
    {
        var counters = TripDesk.For(S.State).On(ground);
        if (counters.Check(S.State).Kind == LogisticsKind.Unread)
        {
            return;
        }

        for (var i = 0; i < counters.LineCount; i++)
        {
            var line = counters.LineAt(i);
            var held = counters.HeldOf(i);
            if (counters.IsCarried(i) || counters.IsSuspended(i) || ground.SupplierOf(line.Wcid) is null || held >= line.TripUnder)
            {
                continue;
            }

            var waited = _allotCut.Contains(line.Wcid) || _restStock.Any(r => r.Line.Wcid == line.Wcid && _restWaits.Contains(r));
            var planned = _buyList.Where(b => b.Line.Wcid == line.Wcid).Sum(b => b.Count);
            var why = waited ? "the coin the allotment gave it (strict tiers over the whole route) did not pay the rest of it"
                : planned > 0 ? $"{planned} were planned and the pack does not hold them (the vendor did not sell them, or the pack had no room)"
                : "no buy was planned for it (the trip's budget or no stock line of it on this ground)";
            Log(Text($"WARNING: town visit: check after: {line.Name}: {held} held, under its trip line {line.TripUnder}, coin {FloorPurse()}: not bought: {why} (TODO(town-visit-stock-short))"));
        }
    }
}
