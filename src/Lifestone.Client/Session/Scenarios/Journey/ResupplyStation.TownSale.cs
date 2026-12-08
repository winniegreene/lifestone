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
    /// The town stop's sale: the trip's sale, and nothing else. Where she stands is checked as the trip checks it; the keep-aside appraisal and the gear phase run before the sale as they do on a trip, so what her gear rules keep is
    /// not offered; the discards are dropped; the verdict's list (<see cref="SaleItems"/>) goes to the vendors of the town that buy it (<see cref="Sellers"/>), in the trip's walk order, at the trip's counter
    /// (<see cref="VisitVendor"/>). No stock is counted and nothing is bought. The coin becomes notes only when a payout did not fit (the rounds); the visit's pack measure is the trip's and is not restarted here.
    /// </summary>
    /// <param name="ground">The ground.</param>
    /// <param name="stop">The stop, in the log's words.</param>
    internal IEnumerable<ActionHandle?> TownSaleScript(HuntingGround ground, string stop)
    {
        Stage = "town-sale";
        SaleDesk.For(S.State).StateIfNone(Context.Character, Context.Spells, Context.Facts);
        if (AtHome(ground) is null)
        {
            yield break;
        }

        Log(Text($"town sale: {stop}: the trip's own sale at the vendors of {ground.Home.Town}, with no count and no buys ({TownSale.Rule})"));
        foreach (var h in SaleReads(ground)) { yield return h; }

        foreach (var h in DropDiscards()) { yield return h; }

        var kept = SaleItems(ground);
        var sellers = Sellers(ground, kept);
        if (sellers.Count == 0 || S.State.Self.Position is not { } at)
        {
            Log(Text($"town sale: {stop}: nothing for a vendor of {ground.Home.Town}: no walk ({TownSale.Rule})"));
            Stage = "done";
            Log("town sale: done: " + VerdictFields());
            yield break;
        }

        _visits = ResupplyPlanner.Order([], sellers, ResupplyPlanner.WorldMetres(at.CellId, at.Origin));
        if (_visits.Count > 1)
        {
            _visits = ResupplyPlanner.OutdoorStopsFirst(_visits, at.CellId, out var orderWhy);
            Log("town sale: the walk's order: " + orderWhy);
        }

        Log(Text($"town sale: the walk {string.Join(" -> ", _visits.Select(v => Text($"{v.Vendor.Name} ({System.Numerics.Vector2.Distance(ResupplyPlanner.WorldMetres(at.CellId, at.Origin), ResupplyPlanner.WorldMetres(v.Vendor.Cell, v.Vendor.Point)):0} m)")))} ({TownSale.InTownRule})"));
        foreach (var h in StepOffLifestone(ground)) { yield return h; }

        foreach (var visit in _visits)
        {
            foreach (var h in VisitVendor(ground, visit, kept)) { yield return h; }
        }

        if (_slotLimited)
        {
            Log("town sale: a payout did not fit the free slots: the coin over the float becomes notes, then the rounds (12b)");
            foreach (var h in ConvertCoin(ground)) { yield return h; }

            foreach (var h in SaleRounds(ground)) { yield return h; }
        }

        Stage = "done";
        Log("town sale: done: " + VerdictFields());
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

    /// <summary>The reads before a sale: the keep-aside appraisal when looting is on, and the gear phase (<see cref="GearPhase"/>) before the sale, so the main pack holds the loot to sell alone.</summary>
    private IEnumerable<ActionHandle?> SaleReads(HuntingGround ground)
    {
        if (_options.Loot && KeepAsideRule.For(ground, Context.Character) is { } keepAside) // the profile's block, else the climber's default (m6-lore-cantrips)
        {
            foreach (var h in AppraiseForKeepAside(keepAside)) { yield return h; }
        }

        if (_options.Gear)
        {
            foreach (var h in GearPhase(ground)) { yield return h; }
        }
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
    /// m5-logistics-step-off (3-R19): after Lifestone Recall the player stands inside the lifestone's cylinder, which the client does not collide with (TODO(d25-server-object-host)), and the first walk would start from there. As the recall-home
    /// station does before it ends, the player first walks to the ground's known lifestone point (the home profile's measure) when a lifestone object is within its stand-off.
    /// </summary>
    private IEnumerable<ActionHandle?> StepOffLifestone(HuntingGround ground)
    {
        if (S.State.Self.Position is { } standing && S.State.Objects.NearestWithFlags(WorldObjectTable.LifestoneFlag, in standing, RecallHomeStation.OnLifestoneMetres, out var lifestone))
        {
            Stage = "step-off";
            SteppedOff = true;
            Log(Text($"resupply: stands in lifestone {lifestone:X8} (within {RecallHomeStation.OnLifestoneMetres} m): stepping off it to the lifestone point before the first walk (m5-logistics-step-off)"));
            foreach (var h in TravelTo(new TravelRequest(Destination("home-lifestone-point", ground.Home.LifestoneCell, ground.Home.LifestonePoint), TravelPurpose.Bind), "off the lifestone")) { yield return h; }
        }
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

            var buyers = ResupplyPlanner.LootBuyers(ground, [.. again.Select(k => k.Object.ItemType)]);
            var soldBefore = Sold;
            Log(Text($"sale: round {round + 1}: {again.Count} items waited for a free slot"));
            foreach (var visit in ResupplyPlanner.Order([], buyers, ResupplyPlanner.WorldMetres(now.CellId, now.Origin)))
            {
                foreach (var h in VisitVendor(ground, visit, again)) { yield return h; }
            }

            foreach (var h in ConvertCoin(ground)) { yield return h; }

            if (Sold == soldBefore)
            {
                Log(Text($"sale: round {round + 1} sold nothing: the rest waits for the next trip"));
                break;
            }
        }
    }
}
