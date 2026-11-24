using Lifestone.Client.Session.StandIn;

namespace Lifestone.Client.Tests.Session;

/// <summary>
/// Retail-gap S11: the stand-in's alternate-currency vendor, Ianto (the world database: guid 0x7A9B4076, weenie 42428, cell 0xA9B4012A, rates 1 and 1, currency 20630 "Trade Notes (250,000)", seven unlimited Gem rows), the player's
/// placeholder purse of three notes (<c>TODO(ui-gap-standin-alt-purse)</c>), a buy paid in notes as ACE spends them (<c>TryConsumeFromInventoryWithNetworking</c>) and the 0062's count (held + spent after a buy,
/// <c>GameEventApproachVendor</c>), and a split stack that keeps its Value (<c>GameMessageSetStackSize</c>).
/// </summary>
public sealed class StandInAltVendorTests
{
    private const uint Ianto = StandInWorld.IantoGuid;
    private const uint TopTool = StandInWorld.IantoRowGuid;
    private const uint MainReduction = StandInWorld.IantoRowGuid + 4;
    private const uint Notes = StandInWorld.SellNotesGuid;

    [Fact]
    public void Ianto_stands_at_his_cell_and_the_player_holds_three_trade_notes()
    {
        using var rig = new StandInVendorRig();
        Assert.True(rig.Cast.Session.State.Objects.TryGet(Ianto, out var ianto));
        Assert.Equal(("Ianto" + StandInWorld.VendorNameTag, 42428u, 0xA9B4012Au), (ianto.Name, ianto.Weenie.WeenieClassId, ianto.Position?.CellId ?? 0));
        Assert.Equal(60.0283f, ianto.Position!.Value.Frame.Origin.X, 3);
        Assert.True(rig.Held(Notes));
        Assert.Equal(StandInWorld.PlaceholderNotes, rig.Stack(Notes));
        Assert.True(rig.Cast.Session.State.Objects.TryGet(Notes, out var notes));
        Assert.Equal((20630u, "Trade Notes (250,000)", 750_000u), (notes.Weenie.WeenieClassId, notes.Weenie.PluralName, notes.Weenie.Value ?? 0));
        Assert.Contains("TODO(ui-gap-standin-alt-purse)", string.Join('\n', rig.Cast.Log.Entries.Select(e => e.Line)), StringComparison.Ordinal);
    }

    [Fact]
    public void Iantos_0062_names_his_currency_the_count_held_his_rates_and_seven_unlimited_gem_rows()
    {
        using var rig = new StandInVendorRig();
        rig.Net.SendUse(Ianto);
        rig.Run(4.0);
        var approach = Assert.Single(rig.World.Approaches);
        Assert.Equal((Ianto, 0u, 0u, 100_000u, true, 1f, 1f, 20630u, 3u, "Trade Notes (250,000)"), (approach.Vendor, approach.MerchandiseItemTypes, approach.MerchandiseMinValue, approach.MerchandiseMaxValue, approach.DealMagicalItems, approach.BuyPrice, approach.SellPrice, approach.AlternateCurrencyWcid, approach.AlternateCurrencyCount, approach.AlternateCurrencyPluralName));
        Assert.Equal([42724u, 42726, 51445, 41956, 42622, 44880, 44879], approach.Items.Select(static i => i.Desc.WeenieClassId));
        Assert.All(approach.Items, static i => Assert.True(i.IsUnlimited && i.Desc.ItemType == 0x800));
    }

    [Fact]
    public void A_buy_from_Ianto_spends_one_note_and_the_refresh_says_held_plus_spent()
    {
        using var rig = new StandInVendorRig();
        rig.Open(Ianto);
        var coins = rig.World.Coins;

        rig.Net.SendBuy(Ianto, [(TopTool, 1)]);
        rig.Run(2.0);

        Assert.Equal(["0197", "02CD", "0022", "02CD", "0062", "01C7", "F745", "F750"], rig.Tags); // the notes' 0197 and burden, the tool's 0022 and burden; no CoinValue
        Assert.Equal(2, rig.Stack(Notes));
        Assert.True(rig.Cast.Session.State.Objects.TryGet(Notes, out var notes));
        Assert.Equal(500_000u, notes.Weenie.Value);
        Assert.Equal(coins, rig.World.Coins);
        Assert.Equal(3u, rig.World.Approaches[^1].AlternateCurrencyCount); // 2 held + 1 spent
        Assert.Equal([0u], rig.Done.Select(static d => d.Error));

        rig.Open(Ianto);
        Assert.Equal(2u, rig.World.Approaches[^1].AlternateCurrencyCount); // a fresh open: what is held
    }

    [Fact]
    public void A_buy_the_notes_do_not_cover_is_a_bare_refusal()
    {
        using var rig = new StandInVendorRig();
        rig.Open(Ianto);
        var approaches = rig.World.Approaches.Count;

        rig.Net.SendBuy(Ianto, [(MainReduction, 1)]); // 50 notes at Ianto's rate 1
        rig.Run(2.0);

        Assert.Equal(approaches, rig.World.Approaches.Count);
        Assert.Equal(StandInWorld.PlaceholderNotes, rig.Stack(Notes));
        Assert.Equal([0u], rig.Done.Select(static d => d.Error));
    }

    [Fact]
    public void A_split_keeps_the_stacks_values_as_ace_sends_them()
    {
        using var rig = new StandInVendorRig();
        rig.Net.SendSplitToContainer(Notes, rig.Self, 0, 1);
        rig.Run(1.0);

        Assert.Equal(2, rig.Stack(Notes));
        Assert.True(rig.Cast.Session.State.Objects.TryGet(Notes, out var old));
        Assert.Equal(500_000u, old.Weenie.Value);
        var split = rig.Cast.Session.State.Self.Inventory.Pack.Select(static e => e.Guid).Where(g => g != Notes)
            .Select(g => rig.Cast.Session.State.Objects.TryGet(g, out var o) ? o : null)
            .Single(static o => o is not null && o.Weenie.WeenieClassId == 20630 && o.Weenie.StackSize == 1)!;
        Assert.Equal((250_000u, (ushort?)1), (split.Weenie.Value ?? 0, split.Weenie.Burden));
    }
}
