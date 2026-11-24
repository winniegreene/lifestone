using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Panels;

// The alternate currency (retail-gap S11; docs/retail-ui.md section 23.11.1): the 0062's profile names it (VendorProfile::UnPack, 11.6096 0x005D2D20; VendorProfile::VendorTradeCurrency 0x005D2BD0), the items and buy pages count
// prices in it (VendorItemsUI::UpdateItemsUI 0x004C44D0, VendorBuyUI::UpdateTransactionValue 0x004C3D40, UpdateTotalValue 0x004C3FC0), a buy it does not cover is refused (gmVendorUI::BuySingleItem 0x004C3410); the sell page stays
// in pyreals (ACE pays coins). G7 (the count less the last spend) is fixed unless --retail-vendor-window.
public sealed partial class GameVendorPanel
{
    // Retail's m_last_sale: the price of the last alternate buy sent, cleared by gmVendorUI::OpenTab (0x004C1010), AddItemToSell, SellSingleItem, sell all and a fresh open (OpenVendor 0x004C5790); a refresh of the open vendor keeps it.
    private long _lastSale;

    /// <summary>
    /// The count of the vendor's currency the window shows and checks (0 for a pyreal vendor): what the player holds now as ACE counts it (<see cref="VendorStock.HeldCurrency"/>), the 0062's count while the inventory is not known;
    /// with <see cref="Core.UiRetailGlitches.VendorWindow"/>, retail's G7: the 0062's count (ACE sends held plus spent after a buy) less the last alternate buy's price.
    /// </summary>
    public long HeldAlternate
    {
        get
        {
            if (_context?.Session.State is not { Vendor: { AlternateCurrencyWcid: not 0 } stock } state)
            {
                return 0;
            }

            if (Retail)
            {
                return stock.AlternateCurrencyCount - _lastSale;
            }

            return state.Self.Inventory.IsKnown ? VendorStock.HeldCurrency(state, stock.AlternateCurrencyWcid) : stock.AlternateCurrencyCount;
        }
    }

    // True when the purse covers the price: pyreals, or the vendor's currency.
    private bool CanAfford(VendorStock stock, long price) => price <= (stock.AlternateCurrencyWcid != 0 ? HeldAlternate : Coins());

    // The currency's name in the texts: the 0062's plural name.
    private static string CurrencyName(VendorStock stock) => stock.AlternateCurrencyPluralName;

    // The buy page's two lines: pyreals with commas, or the vendor's currency with %d.
    private (string Buying, string Purse) BuyTexts(VendorStock stock, long units, long coins)
    {
        if (stock.AlternateCurrencyWcid != 0)
        {
            var currency = CurrencyName(stock);
            return (VendorRules.AltBuyingLine(units, CartTotal, currency), VendorRules.AltPurseLine(HeldAlternate, currency));
        }

        return ($"Buying {units.ToString(System.Globalization.CultureInfo.InvariantCulture)} {Plural(units)} worth {Coins(CartTotal)}", $"You have {Coins(coins)}");
    }
}
