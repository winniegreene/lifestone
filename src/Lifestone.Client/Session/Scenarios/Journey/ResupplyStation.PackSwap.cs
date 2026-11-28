using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// The trip's part of the side column (docs/autopilot-rules.md, "The last Sack becomes a Pack" and "The side column"; docs/session.md section 53): once every focus is held, the Sack is swapped for a Pack
/// (<see cref="PackSwap"/>), and after every sort the side column is put in its order (<see cref="SideColumn"/>). Each step checks before and after; a swap that cannot be done is set aside for one buff cycle
/// (<see cref="PackSwapDesk"/>) and the trip goes on.
/// </summary>
public sealed partial class ResupplyRun
{
    /// <summary>The trip's word on the sack's swap: <c>n/a</c>, <c>not-due</c>, <c>aside</c>, <c>done</c> or <c>failed</c>.</summary>
    public string SackSwap { get; private set; } = "n/a";

    /// <summary>
    /// The side column put in order (<see cref="SideColumn.Plan"/>): the foci on top, the packs below, the major-cantrip pack (<see cref="PackJob.Review"/>) lowest. Each move is a put into the player at its place, checked by
    /// the place the read model then lists; a refused move is named and the next sort puts it in order.
    /// </summary>
    private IEnumerable<ActionHandle?> OrderColumn(HuntingGround ground, string why)
    {
        var lowest = Layout(ground).PackOf(PackJob.Review)?.Guid ?? 0;
        var now = SideColumn.Read(S.State);
        var moves = SideColumn.Plan(now, lowest);
        Log(Text($"packs: column ({why}): {SideColumn.Words(now)}: {(moves.Count == 0 ? "in order (the foci on top, the major-cantrip pack lowest)" : $"{moves.Count} move(s) to put it in order")}"));
        if (moves.Count == 0)
        {
            yield break;
        }

        PackSwapDesk.For(S.State).Note(new PackNews(PackNewsKind.Ordered, string.Empty));
        foreach (var move in moves)
        {
            if (SideColumn.Read(S.State).FindIndex(e => e.Guid == move.Guid) < 0)
            {
                Log(Text($"{move}: no longer in the side column: skipped"));
                continue;
            }

            var put = S.Actions.MoveToPack(move.Guid, 0, (uint)move.Placement, ActionSource.Automation);
            yield return put;
            var at = SideColumn.Read(S.State).FindIndex(e => e.Guid == move.Guid);
            Log(Text($"{move}: {(put.Outcome is { Kind: ActionOutcomeKind.Confirmed } && at == move.Placement ? "done" : $"{Describe(put)}, at place {at + 1}: the next sort puts it in order")}"));
        }

        var after = SideColumn.Read(S.State);
        Log(Text($"packs: column: check after: {(SideColumn.InOrder(after, lowest) ? "in order" : "still out of order: " + SideColumn.Words(after) + "; the next sort tries again")}"));
    }

    /// <summary>
    /// The sack's swap at the home, after the sale and the buys (check, act, check): the plan reads her foci, her side packs, the slots, the purse and the home's seller of the Pack; due, it runs in the plan's order
    /// (<see cref="PackSwapOrder"/>), each move checked; the check after reads the Sack gone and one more Pack in her side column. What cannot be done is set aside for one buff cycle, named; the trip goes on.
    /// </summary>
    private IEnumerable<ActionHandle?> PackSwapPass(HuntingGround ground)
    {
        var desk = PackSwapDesk.For(S.State);
        if (desk.Standing(Context.Facts.Clock()) is { } standing)
        {
            SackSwap = "aside";
            Log("packs: swap: set aside: " + standing);
            yield break;
        }

        var seller = ground.VendorSelling(PackSwap.PackWcid);
        var buyer = ground.Vendors.FirstOrDefault(v => v.Buys(PackSwap.ContainerType));
        var plan = PackSwap.Plan(PackSwap.Read(S.State, PackView.MainPackFree(S.State), seller?.Name, ground.PriceOf(PackSwap.PackWcid), FloorPurse(), buyer?.Name));
        if (plan.Kind == PackSwapKind.NotDue)
        {
            SackSwap = "not-due";
            if (plan.Sack is not null)
            {
                Log("packs: swap: not due: " + plan.Why);
            }

            yield break;
        }

        Log("packs: swap: check before: " + plan.Why);
        if (plan.Sack is { } held && HeldByPolicy(held) is { } policy)
        {
            SackSwap = "held";
            Log(Text($"packs: swap: the Sack 0x{held.Guid:X8} is held by the policy ({policy}): it is neither emptied, sold nor dropped while the owner keeps it (/unpin or /unkeep)"));
            yield break;
        }

        if (plan.Kind == PackSwapKind.Aside || seller is null || plan.Sack is not { } sack)
        {
            SwapAside(plan.Why, plan.Plain.Length > 0 ? plan.Plain : "the swap could not start");
            yield break;
        }

        var before = PackLayout.SidePacks(S.State);
        var line = new StockLine(PackSwap.PackWcid, seller.Sells.FirstOrDefault(w => w.Wcid == PackSwap.PackWcid)?.Name ?? "Pack", PackLayout.PacksWanted, 1, 1);
        var buy = new ResupplyBuy(line, seller, before.Count, 1);
        if (plan.Order == PackSwapOrder.BuyFirst)
        {
            foreach (var h in BuySwapPack(ground, buy)) { yield return h; }

            var bought = PackLayout.SidePacks(S.State).FirstOrDefault(p => p.Wcid == PackSwap.PackWcid && before.All(b => b.Guid != p.Guid));
            if (bought.Guid == 0)
            {
                SwapAside(Text($"the Pack was not bought at {seller.Name}: nothing else was moved"), Text($"she could not buy a Pack from {seller.Name}"));
                yield break;
            }

            foreach (var h in EmptySack(sack, bought.Guid, "the new Pack")) { yield return h; }

            if (S.State.Self.Inventory.ItemsIn(sack.Guid).Count > 0)
            {
                SwapAside(Text($"the Sack still holds {S.State.Self.Inventory.ItemsIn(sack.Guid).Count} item(s) after the moves into the new Pack: it is kept beside it"), "the things in her Sack would not move to the new Pack");
                yield break;
            }

            foreach (var h in ShedSack(ground, buyer, sack)) { yield return h; }
        }
        else
        {
            foreach (var h in EmptySack(sack, 0, "the main pack")) { yield return h; }

            if (S.State.Self.Inventory.ItemsIn(sack.Guid).Count > 0)
            {
                SwapAside(Text($"the Sack still holds {S.State.Self.Inventory.ItemsIn(sack.Guid).Count} item(s) after the moves to the main pack: it is kept, and no Pack is bought"), "the things in her Sack would not move to her main pack");
                yield break;
            }

            foreach (var h in ShedSack(ground, buyer, sack)) { yield return h; }

            if (S.State.Self.Inventory.Contains(sack.Guid))
            {
                SwapAside("the empty Sack was neither sold nor dropped: it is kept, and no Pack is bought", "she could not part with her empty Sack");
                yield break;
            }

            foreach (var h in BuySwapPack(ground, buy with { Held = PackLayout.SidePacks(S.State).Count })) { yield return h; }
        }

        var after = PackLayout.SidePacks(S.State);
        if (PackSwap.CheckAfter(before, after, sack.Guid) is { } wrong)
        {
            SackSwap = "failed";
            var gone = after.All(p => p.Guid != sack.Guid);
            Log(Text($"packs: swap: check after: {wrong}{(gone ? "; the Sack is gone, so the next trip's pack line buys the Pack the layout lacks (ResupplyPlanner.PackBuy)" : string.Empty)}"));
            if (!gone)
            {
                SwapAside(wrong, "the swap of her Sack did not finish");
            }

            yield break;
        }

        SackSwap = "done";
        Log(Text($"packs: swap: check after: the Sack 0x{sack.Guid:X8} is gone and a Pack is in her side column ({before.Count(p => p.Wcid == PackSwap.PackWcid)} -> {after.Count(p => p.Wcid == PackSwap.PackWcid)} Packs); the sort after the buys puts the items and the column in order"));
        PackSwapDesk.For(S.State).Note(new PackNews(PackNewsKind.Swapped, seller.Name));
    }

    /// <summary>The pin on the Sack, or the keep on its weenie, by name (docs/instructions.md section 4, "Pins and keeps"), or null: a held Sack is never parted with.</summary>
    private string? HeldByPolicy(SidePack sack) =>
        Wardrobe.For(S.State).IsPinned(sack.Guid) ? Text($"pin 0x{sack.Guid:X8}") : OrderKeeps.For(S.State).ReasonOf(sack.Wcid == 0 ? PackSwap.SackWcid : sack.Wcid);

    private void SwapAside(string why, string plain)
    {
        SackSwap = "aside";
        PackSwapDesk.For(S.State).SetAside(why, plain, Context.Facts.Clock());
        Log(Text($"packs: swap: set aside for one buff cycle: {why}; the trip goes on"));
    }

    /// <summary>The Pack bought at its seller: met, opened, then the trip's one buy (<see cref="BuyLine"/>, with its own checks).</summary>
    private IEnumerable<ActionHandle?> BuySwapPack(HuntingGround ground, ResupplyBuy buy)
    {
        uint guid = 0;
        foreach (var h in Meet(buy.Vendor, g => guid = g)) { yield return h; }

        if (guid == 0)
        {
            Log(Text($"packs: swap: {buy.Vendor.Name} was not reached{(_unreachable is { } why ? $" ({why})" : string.Empty)}: no Pack bought"));
            yield break;
        }

        var open = OpenShop(guid);
        yield return open;
        if (open.Outcome is not { Kind: ActionOutcomeKind.Confirmed } || S.State.Vendor is not { } opened || opened.Vendor != guid)
        {
            Log(Text($"packs: swap: {buy.Vendor.Name} did not open: {Describe(open)}: no Pack bought"));
            yield break;
        }

        foreach (var h in BuyLine(ground, buy.Vendor, guid, buy)) { yield return h; }
    }

    /// <summary>Each item of the Sack moved to <paramref name="into"/> (0 the main pack), each checked by where the read model then holds it.</summary>
    private IEnumerable<ActionHandle?> EmptySack(SidePack sack, uint into, string where)
    {
        var target = into == 0 ? S.State.Self.Guid : into;
        var items = S.State.Self.Inventory.ItemsIn(sack.Guid).Where(e => e.ContainerType == 0).Select(e => e.Guid).ToList();
        Log(Text($"packs: swap: the Sack 0x{sack.Guid:X8} holds {items.Count} item(s): each to {where}"));
        var moved = 0;
        foreach (var item in items)
        {
            if (S.State.Self.Inventory.Find(item).Container != sack.Guid)
            {
                continue;
            }

            var move = S.Actions.MoveToPack(item, into, 0, ActionSource.Automation);
            yield return move;
            if (S.State.Self.Inventory.Find(item).Container == target)
            {
                moved++;
            }
            else
            {
                Log(Text($"packs: swap: 0x{item:X8} stayed in the Sack: {Describe(move)}"));
            }
        }

        Log(Text($"packs: swap: check after: {moved} of {items.Count} item(s) moved to {where}; the Sack holds {S.State.Self.Inventory.ItemsIn(sack.Guid).Count}"));
    }

    /// <summary>
    /// The empty Sack sold to the home vendor whose mask takes a container, through the vendor counter's one sale (<see cref="VendorCounter.Sell"/>), else dropped at home; checked by its leaving her side column. The pin and
    /// the keep are read again before each act: a held Sack is kept.
    /// </summary>
    private IEnumerable<ActionHandle?> ShedSack(HuntingGround ground, GroundVendor? buyer, SidePack sack)
    {
        if (buyer is not null)
        {
            uint guid = 0;
            foreach (var h in Meet(buyer, g => guid = g)) { yield return h; }

            var open = guid == 0 ? null : OpenShop(guid);
            if (open is not null)
            {
                yield return open;
            }

            if (open?.Outcome is { Kind: ActionOutcomeKind.Confirmed } && S.State.Vendor is { } opened && opened.Vendor == guid && HeldByPolicy(sack) is null)
            {
                var sale = new VendorSaleResult();
                foreach (var h in VendorCounter.Sell(S, guid, sack.Guid, new VendorCounterHost("packs: swap: ", Log, Until, () => PackView.MainPackFree(S.State)), sale)) { yield return h; }

                Log(Text($"packs: swap: the empty Sack 0x{sack.Guid:X8} to {buyer.Name}: {(sale.Sold ? $"sold for {sale.Payout} pyreals" : "not sold: " + sale.Detail)}"));
            }
            else
            {
                Log(Text($"packs: swap: {buyer.Name} was not reached or did not open{(_unreachable is { } why ? $" ({why})" : string.Empty)}: the empty Sack is dropped at home"));
            }
        }

        if (!S.State.Self.Inventory.Contains(sack.Guid))
        {
            yield break;
        }

        var pinned = Wardrobe.For(S.State).IsPinned(sack.Guid);
        var kept = OrderKeeps.For(S.State).ReasonOf(sack.Wcid == 0 ? PackSwap.SackWcid : sack.Wcid);
        if (pinned || kept is not null)
        {
            Log(Text($"packs: swap: the empty Sack 0x{sack.Guid:X8} is held by the policy ({(pinned ? "a pin" : kept)}): not dropped"));
            yield break;
        }

        var drop = S.Actions.Drop(sack.Guid, ActionSource.Automation);
        yield return drop;
        foreach (var h in Until(() => !S.State.Self.Inventory.Contains(sack.Guid), 2)) { yield return h; }

        Log(Text($"packs: swap: the empty Sack 0x{sack.Guid:X8} dropped at home{(buyer is null ? $" (no vendor of {ground.Home.Town} buys a container)" : string.Empty)}: {(S.State.Self.Inventory.Contains(sack.Guid) ? "still held: " + Describe(drop) : "gone")}"));
    }
}
