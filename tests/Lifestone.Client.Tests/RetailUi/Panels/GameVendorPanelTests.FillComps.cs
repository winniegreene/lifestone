using Lifestone.Client.RetailUi.Chat;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Tests.Session;
using Lifestone.Data.Tests;
using Lifestone.Net.Messages;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.RetailUi.Panels;

// /fillcomps over the real layout (docs/retail-ui.md section 23.11.2): the chat command posts CM_UI::SendNotice_FillComponentBuyList (11.6096 0x00479F90) to the vendor window, which fills its buy list as
// gmVendorUI::FillComponentList (0x004C5130) does from the book's desired components, the carried components and the stock.
public sealed partial class GameVendorPanelTests
{
    private const uint LeadScarabWcid = 691;
    private const uint IronScarabWcid = 689;
    private const uint HyssopWcid = 774;
    private const uint AgateWcid = 782;
    private const uint LeadRow = 0x80000380;
    private const uint HyssopRow = 0x80000381;
    private const uint HeldLead = 0x80000390;
    private const uint HeldIron = 0x80000391;

    private static CreateObjectMsg Component(uint guid, string name, uint wcid, ushort stack)
    {
        var basis = Item(guid, name, SpellPageData.ItemTypeSpellComponent, 1, stack: stack);
        return basis with { Weenie = basis.Weenie with { WeenieClassId = wcid } };
    }

    private static AceVendorRow[] ComponentRows() =>
    [
        VendorRig.Row(-1, LeadRow, "Lead Scarab", LeadScarabWcid, 0x1000, 10, stackSize: 1, maxStack: 100),
        VendorRig.Row(2, HyssopRow, "Hyssop", HyssopWcid, 0x1000, 5, stackSize: 1, maxStack: 100),
    ];

    // The player carries 4 Lead Scarabs and 6 Iron Scarabs and wants 10 Lead Scarabs, 5 Hyssop, 3 Powdered Agate and 4 Iron Scarabs, set in that order; the vendor sells Lead Scarabs without limit and 2 Hyssop.
    // The client's table has 256 buckets (PlayerModule::SetDesiredCompLevel), so the walk goes by wcid % 256: Hyssop (774, bucket 6), Powdered Agate (782, 14), Iron Scarab (689, 177), Lead Scarab (691, 179).
    private Game EnterWithComponents(bool openVendor = true, UiRetailGlitches glitches = UiRetailGlitches.None)
    {
        var g = Enter(openVendor: false, glitches: glitches, extra: [Component(HeldLead, "Lead Scarab", LeadScarabWcid, 4), Component(HeldIron, "Iron Scarab", IronScarabWcid, 6)]);
        var book = g.Session.State.Self.Spellbook;
        foreach (var (wcid, amount) in new[] { (LeadScarabWcid, 10), (HyssopWcid, 5), (AgateWcid, 3), (IronScarabWcid, 4) })
        {
            Assert.True(book.SetDesiredComponent(wcid, amount)); // the description's desired components, in its order
        }

        if (openVendor)
        {
            g.Stock(rows: ComponentRows());
            g.Frames(3);
        }

        return g;
    }

    private static ChatCommands Commands(Game g) => Assert.IsType<GamePlayScreen>(g.Rig.Flow.CurrentScreen).Chat!.Commands;

    [RequiresLocalDatsFact]
    public void Fillcomps_fills_the_buy_list_up_to_the_desired_amounts_names_what_the_vendor_lacks_and_opens_the_buy_tab()
    {
        using var g = EnterWithComponents();
        Assert.Equal(4, g.Session.State.CarriedComponentCount(LeadScarabWcid));
        var commands = Commands(g);
        Assert.Same(g.Window, commands.Components);

        var result = commands.Run("/fillcomps");
        g.Frames(2);
        Assert.Empty(result.Lines);
        Assert.Equal([new VendorCartLine(HyssopRow, 2), new VendorCartLine(LeadRow, 6)], g.Window.Cart); // the hash's order; Hyssop as far as the 2 the vendor holds; 10 - 4 held; the Iron Scarabs are carried
        Assert.Equal([GameVendorPanel.NotEnoughPrefix + "Hyssop, Powdered Agate"], g.Window.LastFillLines);
        Assert.Equal(GameVendorPanel.BuyTabId, g.Window.OpenTabId);
        Assert.Contains("There was not enough: Hyssop, Powdered Agate", Assert.IsType<GamePlayScreen>(g.Rig.Flow.CurrentScreen).Chat!.Windows[0].LogText, StringComparison.Ordinal);

        // Again: the Lead Scarab line already holds what is missing, and the Hyssop line holds all the row has, so nothing changes and the Hyssop is named again, with no stock refusal.
        commands.Run("/fillcomps");
        g.Frames(2);
        Assert.Equal([new VendorCartLine(HyssopRow, 2), new VendorCartLine(LeadRow, 6)], g.Window.Cart);
        Assert.Equal([GameVendorPanel.NotEnoughPrefix + "Hyssop, Powdered Agate"], g.Window.LastFillLines);
        Assert.DoesNotContain("out of stock", g.Window.Status, StringComparison.Ordinal);
    }

    // The cost of an amount of a stock row, as the fill counts it (VendorStock.PriceToBuy, VendorProfile::VendorSellPrice).
    private static long Cost(Game g, uint row, uint amount)
    {
        var stock = g.Session.State.Vendor!;
        return stock.PriceToBuy(stock.Entries.First(e => e.Guid == row), amount);
    }

    [RequiresLocalDatsFact]
    public void Fillcomps_of_one_category_fills_only_its_components()
    {
        using var g = EnterWithComponents();
        Commands(g).Run("/fillcomps herbs");
        g.Frames(2);
        Assert.Equal([new VendorCartLine(HyssopRow, 2)], g.Window.Cart);
        Assert.Equal([GameVendorPanel.NotEnoughPrefix + "Hyssop"], g.Window.LastFillLines);
    }

    [RequiresLocalDatsFact]
    public void Fillcomps_with_a_price_limit_begins_no_component_that_would_pass_it_and_keeps_the_buy_list()
    {
        // The limit holds the 2 Hyssop but not the 6 Lead Scarabs after them: the Lead Scarabs are not begun, nothing is taken out, and the abort line comes before the names.
        using var g = EnterWithComponents();
        var limit = Cost(g, HyssopRow, 2) + Cost(g, LeadRow, 6) - 1;
        Commands(g).Run("/fillcomps " + limit);
        g.Frames(2);
        Assert.Equal([new VendorCartLine(HyssopRow, 2)], g.Window.Cart);
        Assert.Equal([GameVendorPanel.FillAbortedText, GameVendorPanel.NotEnoughPrefix + "Hyssop, Powdered Agate"], g.Window.LastFillLines);
    }

    [RequiresLocalDatsFact]
    public void Retail_fillcomps_tests_the_limit_before_each_component_so_the_last_one_passes_it()
    {
        // --retail-fillcomps: the cost so far is below the limit when the Lead Scarabs come, so they are bought past it and the walk ends with no abort.
        using var g = EnterWithComponents(glitches: UiRetailGlitches.FillComponents);
        var limit = Cost(g, HyssopRow, 2) + Cost(g, LeadRow, 6) - 1;
        Commands(g).Run("/fillcomps " + limit);
        g.Frames(2);
        Assert.Equal([new VendorCartLine(HyssopRow, 2), new VendorCartLine(LeadRow, 6)], g.Window.Cart);
        Assert.Equal([GameVendorPanel.NotEnoughPrefix + "Hyssop, Powdered Agate"], g.Window.LastFillLines);
    }

    [RequiresLocalDatsFact]
    public void Retail_fillcomps_tests_the_limit_before_a_component_set_to_0_too()
    {
        // PlayerModule::SetDesiredCompLevel (11.6096 0x005D5A90) keeps a 0 as a key, and FillComponentList (0x004C5130) tests its limit before every key: the Hyssop is bought past the limit of 1 and
        // only 0s follow it, yet retail aborts and takes out the list's last line, the Hyssop's (PackableList::RemoveTail 0x004C1B60).
        using var g = EnterWithComponents(glitches: UiRetailGlitches.FillComponents);
        var book = g.Session.State.Self.Spellbook;
        foreach (var wcid in new[] { AgateWcid, IronScarabWcid, LeadScarabWcid })
        {
            Assert.True(book.SetDesiredComponent(wcid, 0));
        }

        Assert.True(Cost(g, HyssopRow, 2) >= 1);
        Commands(g).Run("/fillcomps 1");
        g.Frames(2);
        Assert.Empty(g.Window.Cart);
        Assert.Equal([GameVendorPanel.FillAbortedText, GameVendorPanel.NotEnoughPrefix + "Hyssop"], g.Window.LastFillLines);
    }

    [RequiresLocalDatsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_fill_stopped_by_its_limit_takes_out_the_players_own_line_only_under_the_retail_flag(bool retail)
    {
        // The player put 1 Hyssop and then 3 Lead Scarabs in the list. Retail tops up the Hyssop line (its cost passes 1 pyreal), stops at the next component and takes out the list's last line, the
        // player's Lead Scarabs (PackableList::RemoveTail 0x004C1B60). Lifestone does not begin the Hyssop and leaves the list as the player made it.
        using var g = EnterWithComponents(glitches: retail ? UiRetailGlitches.FillComponents : UiRetailGlitches.None);
        g.Window.SplitSizeSource = guid => guid == HyssopRow ? 1u : guid == LeadRow ? 3u : null;
        Assert.True(g.Window.AddToCart(HyssopRow));
        Assert.True(g.Window.AddToCart(LeadRow));
        Assert.True(Cost(g, HyssopRow, 1) > 1);

        Commands(g).Run("/fillcomps 1");
        g.Frames(2);
        VendorCartLine[] cart = retail ? [new VendorCartLine(HyssopRow, 2)] : [new VendorCartLine(HyssopRow, 1), new VendorCartLine(LeadRow, 3)];
        string[] lines = retail ? [GameVendorPanel.FillAbortedText, GameVendorPanel.NotEnoughPrefix + "Hyssop"] : [GameVendorPanel.FillAbortedText];
        Assert.Equal(cart, g.Window.Cart);
        Assert.Equal(lines, g.Window.LastFillLines);
    }

    [RequiresLocalDatsFact]
    public void Fillcomps_tops_a_limited_row_the_buy_list_holds_part_of_up_to_what_the_row_has_left()
    {
        // One Hyssop of the row's 2 is in the list: the fill adds the other one and names the Hyssop, as 5 are wanted (retail's G10 would ask for 2 more, past the row).
        using var g = EnterWithComponents();
        g.Window.SplitSizeSource = guid => guid == HyssopRow ? 1u : null;
        Assert.True(g.Window.AddToCart(HyssopRow));
        Assert.Equal([new VendorCartLine(HyssopRow, 1)], g.Window.Cart);

        Commands(g).Run("/fillcomps herbs");
        g.Frames(2);
        Assert.Equal([new VendorCartLine(HyssopRow, 2)], g.Window.Cart);
        Assert.Equal([GameVendorPanel.NotEnoughPrefix + "Hyssop"], g.Window.LastFillLines);
        Assert.DoesNotContain("out of stock", g.Window.Status, StringComparison.Ordinal);
    }

    [RequiresLocalDatsFact]
    public void Fillcomps_with_a_price_limit_after_a_full_fill_adds_nothing_counts_nothing_and_does_not_abort()
    {
        // The second run adds nothing, so its cost stays 0 and never reaches the limit: no line is taken out.
        using var g = EnterWithComponents();
        var commands = Commands(g);
        commands.Run("/fillcomps");
        g.Frames(2);
        VendorCartLine[] filled = [new(HyssopRow, 2), new(LeadRow, 6)];
        Assert.Equal(filled, g.Window.Cart);

        commands.Run("/fillcomps 1");
        g.Frames(2);
        Assert.Equal(filled, g.Window.Cart);
        Assert.Equal([GameVendorPanel.NotEnoughPrefix + "Hyssop, Powdered Agate"], g.Window.LastFillLines);
    }

    [RequiresLocalDatsFact]
    public void Retail_vendor_window_fillcomps_caps_at_the_whole_stock_before_the_buy_line_and_counts_the_amount_asked()
    {
        // G10 (gmVendorUI::FillComponentList 0x004C5130): ShopHasItem caps the 5 missing Hyssop at the row's 2 before the line's 2 come off, so a refill asks 2 more and the line holds 4 of a row of 2.
        using var g = EnterWithComponents(glitches: UiRetailGlitches.VendorWindow);
        var commands = Commands(g);
        commands.Run("/fillcomps");
        g.Frames(2);
        commands.Run("/fillcomps");
        g.Frames(2);
        Assert.Equal([new VendorCartLine(HyssopRow, 4), new VendorCartLine(LeadRow, 6)], g.Window.Cart);
        Assert.Equal([GameVendorPanel.NotEnoughPrefix + "Hyssop, Powdered Agate"], g.Window.LastFillLines);

        // With a limit of 1 the Hyssop's 1 more (the amount asked) would pass it, so the fill stops there and takes nothing out (the limit's retail form is --retail-fillcomps).
        commands.Run("/fillcomps 1");
        g.Frames(2);
        Assert.Equal([new VendorCartLine(HyssopRow, 4), new VendorCartLine(LeadRow, 6)], g.Window.Cart);
        Assert.Equal([GameVendorPanel.FillAbortedText], g.Window.LastFillLines);
    }

    [RequiresLocalDatsFact]
    public void Fillcomps_with_no_open_vendor_says_so_and_fills_nothing()
    {
        using var g = EnterWithComponents(openVendor: false);
        Commands(g).Run("/fillcomps scarabs 100");
        g.Frames(1);
        Assert.Equal([GameVendorPanel.NeedVendorText], g.Window.LastFillLines);
        Assert.Empty(g.Window.Cart);
    }
}
