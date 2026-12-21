using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// The town stop's sale (<see cref="ResupplyOptions.Stop"/>; docs/session.md section 149, "The town stop's sale") and the steps it shares with the trip's own sale: where she stands, the reads before the sale, the buyers, the step
/// off the lifestone and the rounds a full pack leaves.
/// </summary>
public sealed partial class ResupplyRun
{
    /// <summary>
    /// The town stop's sale: the town visit's one walk (<see cref="TownVisitPlan"/>, <see cref="TownVisitStops"/>) with no count and no buys, then the wear after it (<see cref="WearAfterSale"/>). Where she stands is checked as the trip checks it;
    /// the keep-aside appraisal and the gear phase run before the sale as they do on a trip and the outfit search is begun there, so what her gear rules keep is not offered once its answer is in; the discards are dropped; the pea buyer
    /// and the vendors of the town that buy the verdict's list are the route's stops, each walked to once, at the trip's counter (<see cref="VisitVendor"/>). The coin over the float becomes notes after the sale, as on a trip
    /// (<see cref="ConvertCoin"/>; before the rounds too when a payout did not fit); the visit's pack measure is the trip's and is not restarted here.
    /// </summary>
    /// <param name="ground">The ground.</param>
    /// <param name="stop">The stop, in the log's words.</param>
    internal IEnumerable<ActionHandle?> TownSaleScript(HuntingGround ground, string stop)
    {
        Stage = "town-sale";
        SaleDesk.For(S.State).StateIfNone(Context.Character, Context.Spells, Context.Facts);
        if (AtHome(ground) is not { } here)
        {
            yield break;
        }

        Log(Text($"town sale: {stop}: the trip's own sale at the vendors of {ground.Home.Town}, with no count and no buys ({TownSale.Rule})"));
        foreach (var h in SaleReads(ground)) { yield return h; }

        foreach (var h in DropDiscards()) { yield return h; }

        var kept = SaleItems(ground);
        var route = TownVisitPlan(ground, kept, here, buys: false);
        if (route.Count == 0)
        {
            Log(Text($"town sale: {stop}: nothing for a vendor of {ground.Home.Town}: no walk ({TownSale.Rule})"));
            foreach (var h in OutfitAnswer("the wear")) { yield return h; }

            foreach (var h in WearAfterSale(ground)) { yield return h; }

            CheckHuntCoin();
            Stage = "done";
            Log("town sale: done: " + VerdictFields());
            yield break;
        }

        Log(Text($"town sale: the walk is the town visit's one walk ({TownSale.InTownRule})"));
        foreach (var h in StepOffLifestone(ground)) { yield return h; }

        foreach (var h in TownVisitStops(ground, route, kept)) { yield return h; }

        if (_slotLimited)
        {
            Log("town sale: a payout did not fit the free slots: the coin over the float becomes notes, then the rounds (12b)");
            foreach (var h in ConvertCoin(ground)) { yield return h; }

            foreach (var h in SaleRounds(ground)) { yield return h; }
        }

        foreach (var h in OutfitAnswer("the wear")) { yield return h; }

        foreach (var h in WearAfterSale(ground)) { yield return h; }

        foreach (var h in ConvertCoin(ground)) { yield return h; } // the notes after the wear, as the trip buys them: a sale's coin never rides out as stacks

        CheckHuntCoin();
        TownVisitCheckAfter(route);
        Stage = "done";
        Log("town sale: done: " + VerdictFields());
    }

    /// <summary>
    /// Before the sale's list is made, at every stop that sells: with the outfit's answer in and her pieces back from the bot, the equip pass puts the outfit on, so a piece she takes off for it is sold in this sale and not carried
    /// to the next. The pass after the sale (<see cref="WearAfterSale"/>) then wears only what the stops bought.
    /// </summary>
    private IEnumerable<ActionHandle?> WearBeforeSale(HuntingGround ground)
    {
        if (_options.Kit is not null || !_options.Gear || OutfitSearchModeOn(ground) != GearJudgeMode.On)
        {
            yield break;
        }

        Log("town visit: the wear before the sale: the outfit goes on now, so what she takes off for it is in this sale's list");
        foreach (var h in EquipPass(ground)) { yield return h; }
    }

    /// <summary>
    /// After the sale, at every stop that sells (the trip's resupply and the town stop's sale alike): the equip pass wears what the outfit search picked (her empty places included) and every better piece she holds, and the
    /// return pass gives an attuned piece back to its NPC, each with check, act, check. The keep holds a piece the search picked "as worn", so a stop that sells and does not wear would leave it in her pack for the bank.
    /// </summary>
    private IEnumerable<ActionHandle?> WearAfterSale(HuntingGround ground)
    {
        if (_options.Kit is not null || (!_options.Gear && _floorBuys.Count == 0))
        {
            yield break;
        }

        foreach (var h in EquipPass(ground)) { yield return h; } // M6 2 b: the floor's caster and robe and every better piece held, worn with check, act, check (M5 D141)
        foreach (var h in ReturnPass(ground)) { yield return h; } // M6 2 d: an attuned piece the pass did not wear, outgrown or blocked, given back to its NPC (GearReturn), with check, act, check
    }

    /// <summary>Where she stands when it is in the ground's home town (<see cref="ResupplyPlanner.InHomeTown"/>); otherwise the run fails by name and the answer is null.</summary>
    private CellFrame? AtHome(HuntingGround ground)
    {
        if (S.State.Self.Position is { } here && ResupplyPlanner.InHomeTown(ground, here.CellId))
        {
            return here;
        }

        Fail(string.Create(CultureInfo.InvariantCulture, $"not at the home: the player stands in 0x{S.State.Self.Position?.CellId ?? 0:X8}, neither the landblock of the home lifestone of {ground.Home.Town} (0x{ground.Home.LifestoneCell:X8}) nor a home vendor's"));
        return null;
    }

    /// <summary>
    /// The reads before every sale: the keep-aside appraisal when looting is on, the gear phase (<see cref="GearPhase"/>) so the main pack holds the loot to sell alone, then the outfit search (<see cref="OutfitBeforeSale"/>)
    /// so the sale asks this visit's keep.
    /// </summary>
    private IEnumerable<ActionHandle?> SaleReads(HuntingGround ground)
    {
        if (_options.Loot && KeepAsideRule.For(ground, S.State.Policy) is { } keepAside) // the profile's block, else the climber's default (m6-lore-cantrips)
        {
            foreach (var h in AppraiseForKeepAside(keepAside)) { yield return h; }
        }

        if (_options.Gear)
        {
            foreach (var h in GearPhase(ground)) { yield return h; }

            foreach (var h in OutfitBeforeSale(ground)) { yield return h; }
        }
    }

    /// <summary>
    /// The outfit search before the sale (docs/rating.md, "The sale"): every piece she holds is weighed and the keep made before a vendor is asked, so a piece looted since the last visit that the keep does not want is sold in
    /// this visit. The gear phase has appraised her pieces and readied the score's terms. Only the first half runs here (<see cref="OutfitBegin"/>): the visit waits for the answer at the first stop that needs it (<see cref="OutfitAnswer"/>).
    /// The equip pass searches again after the sale, with her load read then, for what she wears.
    /// </summary>
    private IEnumerable<ActionHandle?> OutfitBeforeSale(HuntingGround ground)
    {
        _outfitStarted = null;
        var mode = OutfitSearchModeOn(ground);
        if (mode == GearJudgeMode.Off)
        {
            yield break;
        }

        foreach (var h in OutfitScoreReady(ground, "the sale")) { yield return h; }

        var judge = WithWearTerms(ground, Judge(ground), "the sale");
        _outfitStarted = OutfitBegin(ground, judge, report: mode != GearJudgeMode.On);
    }

    /// <summary>The vendors of the town that buy the sale's list (<see cref="ResupplyPlanner.LootBuyers"/>), logged.</summary>
    private IReadOnlyList<(GroundVendor Vendor, int Count)> Sellers(HuntingGround ground, List<(uint Guid, WorldObject Object)> kept)
    {
        var sellers = kept.Count == 0 ? [] : ResupplyPlanner.LootBuyers(ground, [.. kept.Select(k => k.Object.ItemType)]);
        if (_options.Loot && kept.Count > 0)
        {
            Log(sellers.Count == 0
                ? Text($"sale: no vendor of {ground.Home.Town} buys any of the {kept.Count} pack items: nothing is sold")
                : Text($"sale: {kept.Count} pack items for the loot buyers {string.Join(", ", sellers.Select(b => $"{b.Vendor.Name} ({b.Count}, mask 0x{b.Vendor.BuysItemTypes:X8})"))}"));
        }

        return sellers;
    }

    /// <summary>
    /// m5-logistics-step-off (3-R19): the arrival's placement can slide the body clear of the lifestone while it remains within the server position's search radius.
    /// Use the recall-home station's collision check before walking to the ground's known lifestone point. An unknown body or shape keeps the existing fallback walk.
    /// </summary>
    private IEnumerable<ActionHandle?> StepOffLifestone(HuntingGround ground, bool afterLearnTrip = false)
    {
        if (S.State.Self.Position is not { } standing || !S.State.Objects.NearestWithFlags(WorldObjectTable.LifestoneFlag, in standing, RecallHomeStation.OnLifestoneMetres, out var lifestone))
        {
            yield break;
        }

        var prefix = afterLearnTrip ? "learn: town trip" : "resupply";
        S.State.Objects.TryGet(lifestone, out var stone);
        if (TravelLeg.BodyInStone(Context, S, stone, out _, out _, out var detail) == false)
        {
            Log(Text($"{prefix}: the body stands clear of lifestone {lifestone:X8} ({detail}): no step-off"));
            yield break;
        }

        if (!afterLearnTrip)
        {
            Stage = "step-off";
            SteppedOff = true;
        }

        Log(Text($"{prefix}: stands in lifestone {lifestone:X8} ({detail}): stepping off it to the lifestone point (m5-logistics-step-off)"));
        foreach (var h in TravelTo(new TravelRequest(Destination("home-lifestone-point", ground.Home.LifestoneCell, ground.Home.LifestonePoint), TravelPurpose.Bind), "off the lifestone", optional: afterLearnTrip)) { yield return h; }
    }

    /// <summary>The sale a vendor's payout could not fit (free slots, 12b) goes on in rounds: the notes made room, so the items that waited are offered again.</summary>
    private IEnumerable<ActionHandle?> SaleRounds(HuntingGround ground)
    {
        for (var round = 1; round <= MaxSaleRounds && _slotLimited; round++)
        {
            _slotLimited = false;
            var again = SaleItems(ground);
            if (again.Count == 0 || S.State.Self.Position is not { } now)
            {
                break;
            }

            var soldBefore = Sold;
            Log(Text($"sale: round {round + 1}: {again.Count} items waited for a free slot"));
            foreach (var h in TownVisitLate(ground, [], again, $"sale round {round + 1}")) { yield return h; }

            foreach (var h in ConvertCoin(ground)) { yield return h; }

            if (Sold == soldBefore)
            {
                Log(Text($"sale: round {round + 1} sold nothing: the rest waits for the next trip"));
                break;
            }
        }
    }
}
