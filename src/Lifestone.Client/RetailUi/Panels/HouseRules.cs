using System.Globalization;
using System.Text;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Physics;
using Lifestone.Data.World;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>One line of the map page's house tab: its text and its colour, an index into the row template's colour list (white, green, yellow).</summary>
/// <param name="Text">The line's text.</param>
/// <param name="Color">The colour index (<see cref="HouseRules.NormalColor"/>, <see cref="HouseRules.RentPaidColor"/> or <see cref="HouseRules.RentNotPaidColor"/>).</param>
public readonly record struct HouseTabLine(string Text, int Color);

/// <summary>
/// The text of the map page's house tab (<c>gmHouseUI</c>, 11.6096 0x004A2A40 to 0x004A3850; docs/retail-ui.md section 23.15.1): <c>DisplayHouseData</c> (0x004A36B0) rebuilds the list with seven writers in turn,
/// each adding its line or nothing. Pure: the caller gives the house, the player's purchase timestamp, the time now and the time zone.
/// </summary>
/// <remarks>
/// <para>The sentences are the user's own client's (11.6096 <c>.rdata</c> 0x007AC6F4 to 0x007AC8B0 and 0x007E83E0 to 0x007E8478, read in place and matched there); the rent periods are the doubles at 0x007E83D0
/// (2,592,000 seconds) and 0x007E83D8 (7,776,000, an apartment's), and the warning's day count is the period times the double at 0x007E83E8 (the nearest double to 1/86400), cut to an integer: 30 and 90.</para>
/// <para><b>Times</b> (<c>HouseSystem::ConvertTime</c>, 0x005BC3F0): 0 reads "N/A"; otherwise the C runtime's <c>%c</c> of the local time in the "English" locale the client sets at start
/// (<see cref="RetailTimeText"/>). A negative time has no local time and adds nothing.</para>
/// <para><b>Fixes</b> (<see cref="Core.UiRetailGlitches.HouseTabText"/> restores retail's): the location's letters follow the sign of the coordinate, as the map's own coordinates do (retail picks S and W by the cell
/// column or row below 1024, so the cells within half a unit north or east of the centre read 0.1S to 0.4S); and a plural with no plural name takes "es" after an s or an x (retail's test reads the name's
/// terminator, so it is always "s"; ACE always sends a plural name).</para>
/// </remarks>
public static class HouseRules
{
    /// <summary>The ordinary colour (white).</summary>
    public const int NormalColor = 0;

    /// <summary><c>RentPaid_HousePanelTextColor</c> (green): <c>DisplayWarningText</c> (0x004A3350) pushes 1 for the paid sentence.</summary>
    public const int RentPaidColor = 1;

    /// <summary><c>RentNotPaid_HousePanelTextColor</c> (yellow): <c>DisplayWarningText</c> pushes 2 for the warning.</summary>
    public const int RentNotPaidColor = 2;

    /// <summary>The player's integer quality <c>DisplayPurchaseTimeText</c> (0x004A3440) reads: 0xC7, ACE's <c>PropertyInt.HousePurchaseTimestamp</c>.</summary>
    public const uint PurchaseTimestampProperty = 0xC7;

    /// <summary>The maintenance period of a cottage, villa or mansion (<c>HouseSystem::GetRentPeriod</c>: the double at 0x007E83D0).</summary>
    public const int RentPeriodSeconds = 2_592_000;

    /// <summary>The maintenance period of an apartment, type 4 (the double at 0x007E83D8).</summary>
    public const int ApartmentRentPeriodSeconds = 7_776_000;

    /// <summary>The wait after a purchase before another landscape house (<c>HouseSystem::HasPurchaseWaitPeriodExpired</c> 0x005BC330, and the 2,592,000 <c>DisplayPurchaseTimeText</c> adds).</summary>
    public const int PurchaseWaitSeconds = 2_592_000;

    // The user's own client's sentences (11.6096 .rdata; see the remarks).
    private const string PriceHead = "The purchase price for this dwelling is:\n";
    private const string NoHouse = "You do not currently own a house.";
    private const string RentHead = "Rent:\n";
    private const string BoughtHead = "Bought: ";
    private const string PeriodEndsHead = "This maintenance period ends: ";
    private const string NextDueHead = "Maintenance is next due: ";
    private const string LocationHead = "Location: ";
    private const string PaidText = "The maintenance has already been paid for this period. You may not prepay next period's maintenance.";
    private const string WarningHead = "Warning!  You have not paid your maintenance costs for the last ";
    private const string WarningMiddle = " day maintenance period.  Please pay these costs by this deadline";
    private const string WarningTail = " or you will lose your house, and all your items within it.";
    private const string BuyNowAfterAbandon = "You may buy another house immediately after you abandon this one.";
    private const string BuyNow = "You may buy another house immediately.";
    private const string BuyLaterHead = "You may buy another landscape house at ";
    private const string BuyLaterTail = ". This restriction does not apply to apartments.";
    private const string NotAvailable = "N/A";

    /// <summary>The day count's factor: the double at 0x007E83E8.</summary>
    private const double SecondsToDays = 1.0 / 86400.0;

    /// <summary>The maintenance period of a house (<c>HouseSystem::GetRentPeriod</c>: type 4, an apartment, has the longer one).</summary>
    public static int RentPeriod(bool apartment) => apartment ? ApartmentRentPeriodSeconds : RentPeriodSeconds;

    /// <summary><c>HousePaymentList::IsPaidInFull</c> (0x005BB7E0): every line's paid count at least its required count (true for no lines).</summary>
    public static bool IsPaidInFull(IReadOnlyList<HousePaymentLine> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        foreach (var line in lines)
        {
            if (line.Paid < line.Required)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// <c>HousePayment::GetName</c> (0x005BBC90): one required, the name; otherwise the plural name, or with none the name and a plural ending (<paramref name="retailPlural"/>: always "s", retail's; else "es"
    /// after an s or an x).
    /// </summary>
    public static string PaymentName(in HousePaymentLine line, bool retailPlural)
    {
        if (line.Required == 1)
        {
            return line.Name;
        }

        if (line.PluralName.Length > 0)
        {
            return line.PluralName;
        }

        return retailPlural ? line.Name + "s" : RetailObjectName.Plural(line.Name, null, retail: false);
    }

    /// <summary><c>HousePaymentList::ComposeText</c> (0x005BC210) after <paramref name="head"/>: each line's required count, a space and its name, joined by ", ", and the trailing commas and spaces trimmed.</summary>
    public static string PriceText(string head, IReadOnlyList<HousePaymentLine> lines, bool retailPlural) => Compose(head, lines, retailPlural, paid: false);

    /// <summary><c>HousePaymentList::ComposeText2</c> (0x005BC2A0) after <paramref name="head"/>: each line's paid count, "/", its required count, a space and its name, as <see cref="PriceText"/>.</summary>
    public static string RentText(string head, IReadOnlyList<HousePaymentLine> lines, bool retailPlural) => Compose(head, lines, retailPlural, paid: true);

    /// <summary>
    /// <c>HouseSystem::ConvertTime</c> (0x005BC3F0): "N/A" for 0; the local time of <paramref name="time"/> (Unix seconds, as the client's 32-bit integer) in <see cref="RetailTimeText.Format"/>; nothing for a time with no local
    /// time (a negative one).
    /// </summary>
    public static string Time(int time, TimeZoneInfo zone) => time == 0 ? NotAvailable : LocalTime(time, zone);

    /// <summary>The C runtime's <c>%c</c> of <paramref name="time"/>'s local time in <paramref name="zone"/> (<see cref="RetailTimeText.Local"/>).</summary>
    public static string LocalTime(int time, TimeZoneInfo zone) => RetailTimeText.Local(time, zone);

    /// <summary>
    /// <c>DisplayLocation</c> (0x004A3210) through <c>GetHouseLocation</c> (0x004A2AE0): for a valid position, the column and row of its outside cell, written "Location: " and the north-south value and letter, then
    /// the east-west, each value (column or row less 1024) times 0.1 plus 0.5 with one decimal. Null with no valid position (<see cref="MapRules.HouseMarker"/>'s reading of it).
    /// </summary>
    public static string? LocationText(CellFrame location, bool retailLetters)
    {
        if (!RetailFrames.PositionIsValid(location))
        {
            return null;
        }

        var cell = location.CellId;
        var local = location.Origin;
        if (!LandDefs.AdjustToOutside(ref cell, ref local) || !LandDefs.TryGetLandCoord(cell, out var x, out var y))
        {
            return null;
        }

        var eastWest = ((double)(x - 1024) * 0.1) + 0.5;
        var northSouth = ((double)(y - 1024) * 0.1) + 0.5;
        if (!retailLetters)
        {
            return LocationHead + MapCoordinateText.Format(eastWest, northSouth);
        }

        // DisplayLocation: "%.1f%s, %.1f%s" of the magnitudes, S below row 1024 and W below column 1024.
        return string.Create(CultureInfo.InvariantCulture, $"{LocationHead}{Math.Abs(northSouth):0.0}{(y < 1024 ? "S" : "N")}, {Math.Abs(eastWest):0.0}{(x < 1024 ? "W" : "E")}");
    }

    /// <summary>
    /// <c>gmHouseUI::DisplayHouseData</c> (0x004A36B0): the tab's lines for <paramref name="house"/> (null: no house), the player's purchase timestamp <paramref name="purchaseTime"/> (null: the player is not
    /// known, so no line), the time now <paramref name="now"/> (Unix seconds) and the local zone <paramref name="zone"/>.
    /// </summary>
    public static IReadOnlyList<HouseTabLine> Lines(OwnedHouse? house, int? purchaseTime, int now, TimeZoneInfo zone, bool retail)
    {
        ArgumentNullException.ThrowIfNull(zone);
        var lines = new List<HouseTabLine>(8);

        // DisplayBuyPayment (0x004A2E60).
        lines.Add(new HouseTabLine(house is null ? NoHouse : PriceText(PriceHead, house.BuyLines, retail), NormalColor));
        if (house is not null)
        {
            var period = RentPeriod(house.IsApartment);
            var rentTime = unchecked((int)house.RentTime);
            var paid = house.MaintenanceFree || IsPaidInFull(house.RentLines);

            // DisplayRentPayment (0x004A2F50), DisplayBuyTime (0x004A2FF0) and DisplayRentTimes (0x004A3090): the period's end, and the next due date one period later when this one is paid.
            lines.Add(new HouseTabLine(RentText(RentHead, house.RentLines, retail), NormalColor));
            lines.Add(new HouseTabLine(BoughtHead + Time(unchecked((int)house.BuyTime), zone), NormalColor));
            lines.Add(new HouseTabLine(PeriodEndsHead + Time(unchecked((int)((long)rentTime + period)), zone), NormalColor));
            lines.Add(new HouseTabLine(NextDueHead + Time(unchecked((int)((long)rentTime + ((paid ? 2L : 1L) * period))), zone), NormalColor));

            // DisplayLocation (0x004A3210): an apartment has none (GetHouseLocation leaves -1).
            if (!house.IsApartment && LocationText(house.Location, retail) is { } location)
            {
                lines.Add(new HouseTabLine(location, NormalColor));
            }

            // DisplayWarningText (0x004A3350) with HouseSystem::ConstructRentWarningMessage (0x005BC4A0).
            if (paid)
            {
                lines.Add(new HouseTabLine(PaidText, RentPaidColor));
            }
            else
            {
                var days = (long)(period * SecondsToDays);
                lines.Add(new HouseTabLine(string.Create(CultureInfo.InvariantCulture, $"{WarningHead}{days}{WarningMiddle}{WarningTail}"), RentNotPaidColor));
            }
        }

        // DisplayPurchaseTimeText (0x004A3440): the wait has passed once more than PurchaseWaitSeconds have gone since the timestamp (0 when the player has none).
        if (purchaseTime is { } bought)
        {
            string text;
            if (unchecked(now - bought) > PurchaseWaitSeconds)
            {
                text = house is not null ? BuyNowAfterAbandon : BuyNow;
            }
            else
            {
                text = BuyLaterHead + LocalTime(unchecked(bought + PurchaseWaitSeconds), zone) + BuyLaterTail;
            }

            lines.Add(new HouseTabLine(text, NormalColor));
        }

        return lines;
    }

    private static string Compose(string head, IReadOnlyList<HousePaymentLine> lines, bool retailPlural, bool paid)
    {
        ArgumentNullException.ThrowIfNull(head);
        ArgumentNullException.ThrowIfNull(lines);
        var text = new StringBuilder(head);
        foreach (var line in lines)
        {
            if (paid)
            {
                text.Append(line.Paid.ToString(CultureInfo.InvariantCulture)).Append('/');
            }

            text.Append(line.Required.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(PaymentName(line, retailPlural)).Append(", ");
        }

        // PStringBase::trim of ", " from the right: every trailing comma and space.
        var end = text.Length;
        while (end > 0 && text[end - 1] is ',' or ' ')
        {
            end--;
        }

        return text.ToString(0, end);
    }
}
