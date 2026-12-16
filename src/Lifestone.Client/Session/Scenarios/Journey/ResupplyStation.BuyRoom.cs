using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quartermaster;

namespace Lifestone.Client.Session.Scenarios.Journey;

public sealed partial class ResupplyRun
{
    private readonly HashSet<uint> _roomMadeAt = [];
    private string? _lastBuyRefusal;
    private bool _roomFreed;

    /// <summary>
    /// The slots the buys need as ACE counts them: each bought stack is a new object of at most the row's MaxStackSize (<c>Vendor.BuyItems_ValidateTransaction</c>, Vendor.cs 470-503 @95ef426d, over <c>Container.GetFreeInventorySlots</c>),
    /// read from the open shop's rows. A side pack takes a container slot, not one of these.
    /// </summary>
    private int SlotsNeeded(IReadOnlyList<ResupplyBuy> buys)
    {
        var rows = S.State.Vendor?.Entries ?? [];
        var slots = 0;
        foreach (var b in buys.Where(b => b.Line.Wcid != FighterKit.SidePackWcid))
        {
            var row = rows.FirstOrDefault(e => e.WeenieClassId == b.Line.Wcid);
            if (row?.MaxStackSize is not { } max)
            {
                Log(Text($"TODO(buy-room-stack-unknown): the open shop shows no MaxStackSize for wcid {b.Line.Wcid}: each of the {b.Count} counts as its own slot, the most the buy can take"));
            }

            slots += BuyChunks.WareStacks(b.Count, row?.MaxStackSize ?? 1u);
        }

        return slots;
    }

    /// <summary>
    /// The one named recovery of a buy that has no room (<c>buy-room</c>): at the open counter of the vendor who sells the purse's notes, the coin over the float becomes trade notes (the rule of <see cref="NotesDue"/>, moved to where the
    /// buy needs it: the coin of this stop's own sale fills the slots, and the notes that free them were bought last). Check before: the slots the buys need against the free slots, now that the stop's sale has paid. Act: the notes.
    /// Check after: the free slots. Once for a vendor's stop; a vendor that sells no note, or no coin over the float, is named and the buy refuses by name (<c>m6-visit-left-a-trip-due</c> then holds the trip's end).
    /// </summary>
    /// <param name="ground">The ground.</param>
    /// <param name="vendor">The vendor whose counter is open.</param>
    /// <param name="guid">The vendor's live id.</param>
    /// <param name="buys">The buys still to make at this stop.</param>
    /// <param name="refused">True when a buy was refused for room (the slots read short or not).</param>
    private IEnumerable<ActionHandle?> MakeRoomForBuys(HuntingGround ground, GroundVendor vendor, uint guid, IReadOnlyList<ResupplyBuy> buys, bool refused)
    {
        _roomFreed = false;
        var need = SlotsNeeded(buys);
        var free = PackView.ReceiveRoom(S.State);
        if (buys.Count == 0 || (!refused && need <= free))
        {
            yield break;
        }

        var shortBy = Text($"buy-room: {vendor.Name}: the buys need {need} slot(s) and {free} are free (the stop's sale and buys have filled the pack; the coin is {Coins()})");
        if (!_roomMadeAt.Add(vendor.Guid))
        {
            Log(shortBy + ": the one recovery of this stop was made; the buy refuses by name");
            yield break;
        }

        if (NoteToBuy(ground) is not { } largest || ground.VendorSelling(largest.Wcid) is not { } seller || seller.Guid != vendor.Guid)
        {
            Log(shortBy + ": this vendor sells no note of the purse, so the coin cannot be changed here; the buy refuses by name (TODO(buy-room-no-notes))");
            yield break;
        }

        var due = NotesDue(ground);
        if (due == 0)
        {
            Log(shortBy + Text($": no note frees a slot (the coin {Coins()} over the float {PurseFloor(ground)}, {PackView.ReceiveRoom(S.State)} slot(s) free for the note stack); the buy refuses by name (TODO(buy-room-no-change))"));
            yield break;
        }

        Log(shortBy + Text($": recovery buy-room: the coin over the float {PurseFloor(ground)} becomes {due} trade note(s) here, before the buys"));
        foreach (var h in BuyNotesAtOpenCounter(ground, vendor, guid)) { yield return h; }

        var after = PackView.ReceiveRoom(S.State);
        _roomFreed = after > free;
        Log(Text($"buy-room: check after: free slots {free} -> {after}, the buys need {need}: {(after >= need ? "they fit" : _roomFreed ? "the buys that fit are made, the rest refuses by name" : "no slot was freed")}"));
    }

    /// <summary>
    /// One buy, with the one recovery: a buy refused for room makes room once (<see cref="MakeRoomForBuys"/>) and is made again; a second refusal stays the refusal. The one buy of the stop and of every caller of <see cref="BuyLine"/>.
    /// </summary>
    private IEnumerable<ActionHandle?> BuyLine(HuntingGround ground, GroundVendor vendor, uint guid, ResupplyBuy buy, bool chunked = false)
    {
        foreach (var h in BuyLineOnce(ground, vendor, guid, buy, chunked)) { yield return h; }

        if (_lastBuyRefusal != "pack-full" || buy.Line.Wcid == FighterKit.SidePackWcid)
        {
            yield break;
        }

        foreach (var h in MakeRoomForBuys(ground, vendor, guid, [buy], refused: true)) { yield return h; }

        if (_roomFreed)
        {
            Log(Text($"buy-room: {buy.Line.Name}: bought again at {vendor.Name} with the room made"));
            foreach (var h in BuyLineOnce(ground, vendor, guid, buy, chunked)) { yield return h; }
        }
    }
}
