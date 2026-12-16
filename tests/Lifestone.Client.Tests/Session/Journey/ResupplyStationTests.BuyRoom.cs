using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// <c>buy-room</c> (live 2026-12-13 23:33:28 UTC, Qwinnie's taper trip: the stop's own sale paid 661,500 pyreals into 27 coin stacks, "the main pack is full: nothing is bought" for 1,486 Prismatic Tapers, and the notes that would have freed the
/// slots are bought last). The coin over the float becomes trade notes at the counter that sells them before the buys that would not fit; a buy refused for room has that one recovery and then refuses by name.
/// </summary>
public sealed partial class ResupplyStationTests
{
    private static List<uint> Fillers(Home home) =>
        [.. home.Vendor.State.Self.Inventory.Pack.Select(e => e.Guid).Where(g => home.Vendor.State.Objects.TryGet(g, out var o) && o.Name.StartsWith("Filler", StringComparison.Ordinal))];

    private static Home FullCounterHome(int free, out List<uint> coinStacks, byte? sidePackCapacity = null)
    {
        var home = new Home(Den, 3_000_000, held: _ => 0, notes: false, sidePackCapacity: sidePackCapacity);
        FillPackTo(home, free);
        coinStacks = Fillers(home);
        var stacks = coinStacks;
        var noteWcids = PurseNotes.All.Select(n => n.Wcid).ToHashSet();
        home.Shops.AfterBuy = wcid =>
        {
            if (noteWcids.Contains(wcid))
            {
                foreach (var g in stacks.Take(40)) { home.Vendor.Remove(g); } // ACE spends the coin out of its stacks: a note's price frees their slots
            }
        };
        return home;
    }

    [Fact]
    public void A_stop_whose_coin_filled_the_slots_changes_the_coin_to_notes_before_the_buys_and_every_line_lands()
    {
        var home = FullCounterHome(2, out _);
        Assert.Equal(2, PackView.MainPackFree(home.Vendor.State));
        var run = home.Start();

        Assert.Equal(ScenarioStatus.Succeeded, home.Run(run, 1500));

        var lines = home.Lines.ToList();
        var recovery = lines.FindIndex(l => l.Contains("recovery buy-room", StringComparison.Ordinal));
        var firstBuy = lines.FindIndex(l => l.StartsWith("resupply: bought", StringComparison.Ordinal) || l.Contains("resupply: chunk 1", StringComparison.Ordinal) || l.Contains("purse: bought", StringComparison.Ordinal) && !l.Contains("Trade Note", StringComparison.Ordinal));
        Assert.True(recovery >= 0, "the notes were changed for room: " + string.Join('\n', lines.Where(l => l.Contains("buy-room", StringComparison.Ordinal))));
        Assert.True(run.NotesBought > 0);
        Assert.True(home.Logged("buy-room: check after: free slots "), string.Join('\n', lines.Where(l => l.Contains("buy-room", StringComparison.Ordinal))));
        Assert.DoesNotContain(run.Refusals, r => r == "pack");
        Assert.All(run.BuyList, b => Assert.Equal(b.Count, GearInventory.CountOf(home.Vendor.State, [], b.Line.Wcid) - b.Held));
        Assert.True(firstBuy < 0 || recovery < firstBuy, "the notes come before the first buy");
    }

    [Fact]
    public void A_stop_that_has_no_slot_for_a_note_names_it_makes_the_one_recovery_and_refuses_by_name()
    {
        var home = FullCounterHome(0, out _);
        var run = home.Start();

        Assert.Equal(ScenarioStatus.Succeeded, home.Run(run, 1500));

        Assert.Contains("pack", run.Refusals); // refused by name
        Assert.True(home.Logged("TODO(buy-room-no-change)"), "named: no note frees a slot");
        Assert.Single(home.Lines, l => l.Contains("buy-room:", StringComparison.Ordinal) && l.Contains("TODO(buy-room-no-change)", StringComparison.Ordinal)); // one recovery a stop, never a loop
        Assert.Equal(0, run.Bought);
    }

    [Fact]
    public void A_stop_with_the_main_pack_full_and_a_side_pack_with_room_buys_as_ACE_counts_every_pack()
    {
        // Vendor.BuyItems_ValidateTransaction counts the side packs' slots (ItemsToReceive.cs 41): the buy is judged and made, the buy-room recovery is not needed.
        var home = FullCounterHome(0, out _, sidePackCapacity: 24); // the home's three side packs, sent with ACE's ItemsCapacity
        Assert.Equal(0, PackView.MainPackFree(home.Vendor.State));
        Assert.True(PackView.ReceiveRoom(home.Vendor.State) > 0);
        var run = home.Start();

        Assert.Equal(ScenarioStatus.Succeeded, home.Run(run, 1500));

        Assert.DoesNotContain("pack", run.Refusals);
        Assert.False(home.Logged("TODO(buy-room-no-change)"));
        Assert.True(run.Bought > 0);
    }
    [Theory]
    [InlineData(Den)]
    [InlineData("holtburg-redoubt")]
    public void A_sale_with_the_main_pack_full_and_a_side_pack_with_room_sells_all_in_one_round_as_ACE_counts_every_pack(string ground)
    {
        // Live (step3-levelup.log 14:16:00Z "sale: round 2: 6 items waited for a free slot", then "walked to more than once"): the payout room was the main pack's. ACE's sale builds ItemsToReceive (Player_Commerce.cs 176-191), which counts every pack (ItemsToReceive.cs 41, Container.cs 214).
        var home = new Home(ground, 1_000, sidePackCapacity: 24);
        var pieces = Enumerable.Range(0, 8).Select(i => home.Own("Rich Armour " + i, 5_000 + (uint)i, 0x2, 50_000)).ToList();
        FillPackTo(home, 0);
        Assert.Equal(0, PackView.MainPackFree(home.Vendor.State));
        Assert.True(PackView.ReceiveRoom(home.Vendor.State) > 0);
        var buyers = home.Ground.Vendors.Where(v => v.Buys(0x2)).ToList();
        Assert.NotEmpty(buyers);
        var run = home.Start(new ResupplyOptions(true));

        Assert.Equal(ScenarioStatus.Succeeded, home.Run(run, 4000));

        Assert.Equal(0, home.Shops.SlotRefusals);
        Assert.All(pieces, g => Assert.False(home.Vendor.State.Self.Inventory.Contains(g), "every piece sold"));
        Assert.False(home.Logged("items waited for a free slot"), "no round 2");
        Assert.False(home.Logged("items wait: their payout needs more coin stacks"), "no batch waited");
        Assert.False(home.Logged("was dropped at the home to open one"), "nothing dropped for room");
        foreach (var buyer in buyers)
        {
            Assert.True(home.Travel.Requests.Count(r => r.ObjectGuid == buyer.Guid) <= 1, $"{buyer.Name} is walked to once");
        }
    }

    [Theory]
    [InlineData(Den)]
    [InlineData("holtburg-redoubt")]
    public void A_sale_with_every_pack_full_still_waits_for_a_free_slot(string ground)
    {
        var home = new Home(ground, 1_000, sidePackCapacity: 24);
        var piece = home.Own("Rich Armour", 5_000, 0x2, 50_000);
        FillPackTo(home, 0);
        var wcid = 9_500u;
        foreach (var side in home.Vendor.State.Self.Inventory.SidePacks.Where(x => x.ContainerType == 1).Select(x => x.Guid).ToList())
        {
            for (var i = 0; i < 24; i++)
            {
                var filler = home.Vendor.NextGuid();
                home.Vendor.Arrive(filler, "Side Filler " + wcid, wcid++, MiscType, 0);
                home.Vendor.Put(filler, side);
            }
        }

        Assert.Equal(0, PackView.ReceiveRoom(home.Vendor.State));
        var run = home.Start(new ResupplyOptions(true));

        Assert.Equal(ScenarioStatus.Succeeded, home.Run(run, 4000));

        Assert.Equal(0, home.Shops.SlotRefusals);
        var lines = home.Lines.ToList();
        var waited = lines.FindIndex(l => l.Contains("sale: nothing", StringComparison.Ordinal) && l.Contains("fits the free slots", StringComparison.Ordinal));
        Assert.True(waited >= 0, "the payout waited: " + string.Join('\n', lines.Where(l => l.StartsWith("sale:", StringComparison.Ordinal))));
        Assert.DoesNotContain(lines.Take(waited), l => l.Contains("items sold to", StringComparison.Ordinal));
    }
}
