using System.Collections.Immutable;
using System.Numerics;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.World;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The house tab's text (<see cref="HouseRules"/>; <c>gmHouseUI</c>, 11.6096 0x004A2A40 to 0x004A3850; docs/retail-ui.md section 23.15.1): the seven writers in order, the price and rent lines, the times, the
/// location and its letters, the paid sentence and the warning with their colours, and the purchase wait. Made-up houses and prices (the real ones come from the server).
/// </summary>
public sealed class HouseRulesTests
{
    private static readonly TimeZoneInfo Utc = TimeZoneInfo.Utc;

    /// <summary>13:05:09 UTC on 22 November 2026, as Unix seconds.</summary>
    private static readonly int Noon = (int)new DateTimeOffset(2026, 11, 22, 13, 5, 9, TimeSpan.Zero).ToUnixTimeSeconds();

    private static HousePayment Pay(int required, int paid, string name, string plural) => new(required, paid, 1, name, plural);

    private static AcPosition Inside(int x, int y) => new(LandDefs.LandCoordToCellId(x, y), new Vector3((x % 8 * 24) + 10, (y % 8 * 24) + 10, 0), Quaternion.Identity);

    private static OwnedHouse House(HouseType type, uint bought, uint rentTime, bool free, ImmutableArray<HousePayment> buy, ImmutableArray<HousePayment> rent, AcPosition where) =>
        new(new HouseDataMsg(bought, rentTime, (uint)type, free, buy, rent, where), 0);

    private static readonly ImmutableArray<HousePayment> VillaPrice = [Pay(1000, 1000, "Pyreal", "Pyreals"), Pay(5, 5, "Writ of Refuge", "Writs of Refuge"), Pay(1, 1, "Crude Lockpick", "Crude Lockpicks")];

    [Fact]
    public void With_no_house_there_are_the_no_house_line_and_the_purchase_line_only()
    {
        var lines = HouseRules.Lines(null, 0, Noon, Utc, retail: false);
        Assert.Equal(
            [new HouseTabLine("You do not currently own a house.", HouseRules.NormalColor), new HouseTabLine("You may buy another house immediately.", HouseRules.NormalColor)],
            lines);
        Assert.Single(HouseRules.Lines(null, null, Noon, Utc, retail: false)); // no player: no purchase line
    }

    [Fact]
    public void An_unpaid_villa_has_its_seven_lines_in_order_and_the_warning_in_the_not_paid_colour()
    {
        var rent = ImmutableArray.Create(Pay(1000, 400, "Pyreal", "Pyreals"), Pay(1, 0, "Writ of Refuge", "Writs of Refuge"));
        var house = House(HouseType.Villa, (uint)Noon, (uint)Noon, false, VillaPrice, rent, Inside(1300, 1400));
        var lines = HouseRules.Lines(house, Noon, Noon + 60, Utc, retail: false);
        Assert.Equal(
            [
                "The purchase price for this dwelling is:\n1000 Pyreals, 5 Writs of Refuge, 1 Crude Lockpick",
                "Rent:\n400/1000 Pyreals, 0/1 Writ of Refuge",
                "Bought: 11/22/2026 1:05:09 PM",
                "This maintenance period ends: 12/22/2026 1:05:09 PM",
                "Maintenance is next due: 12/22/2026 1:05:09 PM",
                "Location: 38.1N, 28.1E",
                "Warning!  You have not paid your maintenance costs for the last 30 day maintenance period.  Please pay these costs by this deadline or you will lose your house, and all your items within it.",
                "You may buy another landscape house at 12/22/2026 1:05:09 PM. This restriction does not apply to apartments.",
            ],
            lines.Select(static l => l.Text));
        Assert.Equal(HouseRules.RentNotPaidColor, lines[6].Color);
        Assert.All(lines.Where((_, i) => i != 6), static l => Assert.Equal(HouseRules.NormalColor, l.Color));
    }

    [Fact]
    public void A_paid_or_maintenance_free_house_says_so_in_the_paid_colour_and_is_next_due_a_period_later()
    {
        var paidRent = ImmutableArray.Create(Pay(1000, 1000, "Pyreal", "Pyreals"));
        foreach (var house in (OwnedHouse[])[House(HouseType.Villa, 1, (uint)Noon, false, VillaPrice, paidRent, Inside(1300, 1400)), House(HouseType.Cottage, 1, (uint)Noon, true, VillaPrice, [Pay(9, 0, "Pyreal", "Pyreals")], Inside(1300, 1400))])
        {
            var lines = HouseRules.Lines(house, 0, Noon, Utc, retail: false);
            var paid = Assert.Single(lines, static l => l.Color == HouseRules.RentPaidColor);
            Assert.Equal("The maintenance has already been paid for this period. You may not prepay next period's maintenance.", paid.Text);
            Assert.Contains(new HouseTabLine("This maintenance period ends: 12/22/2026 1:05:09 PM", HouseRules.NormalColor), lines);
            Assert.Contains(new HouseTabLine("Maintenance is next due: 1/21/2027 1:05:09 PM", HouseRules.NormalColor), lines); // two periods of 2,592,000 s after the period's start
            Assert.Equal("You may buy another house immediately after you abandon this one.", lines[^1].Text);
        }
    }

    [Fact]
    public void An_apartment_has_no_location_a_ninety_day_period_and_a_bought_time_of_none()
    {
        var house = House(HouseType.Apartment, 0, (uint)Noon, false, VillaPrice, [Pay(1, 0, "Pyreal", "Pyreals")], Inside(1300, 1400));
        var lines = HouseRules.Lines(house, 0, Noon, Utc, retail: false);
        Assert.Contains(new HouseTabLine("Bought: N/A", HouseRules.NormalColor), lines);
        Assert.Contains(new HouseTabLine("This maintenance period ends: 2/20/2027 1:05:09 PM", HouseRules.NormalColor), lines); // 7,776,000 s
        Assert.DoesNotContain(lines, static l => l.Text.StartsWith("Location:", StringComparison.Ordinal));
        Assert.Contains("for the last 90 day maintenance period", Assert.Single(lines, static l => l.Color == HouseRules.RentNotPaidColor).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void The_purchase_wait_ends_only_once_more_than_thirty_days_have_gone()
    {
        Assert.Equal("You may buy another landscape house at 12/22/2026 1:05:09 PM. This restriction does not apply to apartments.", HouseRules.Lines(null, Noon, Noon + HouseRules.PurchaseWaitSeconds, Utc, false)[^1].Text);
        Assert.Equal("You may buy another house immediately.", HouseRules.Lines(null, Noon, Noon + HouseRules.PurchaseWaitSeconds + 1, Utc, false)[^1].Text);
    }

    [Fact]
    public void Times_are_none_for_zero_nothing_for_a_negative_time_and_the_english_locales_date_and_time_otherwise()
    {
        Assert.Equal("N/A", HouseRules.Time(0, Utc));
        Assert.Equal(string.Empty, HouseRules.Time(-5, Utc));
        Assert.Equal("11/22/2026 1:05:09 PM", HouseRules.Time(Noon, Utc));
        Assert.Equal("1/2/2027 9:03:04 AM", HouseRules.Time((int)new DateTimeOffset(2027, 1, 2, 9, 3, 4, TimeSpan.Zero).ToUnixTimeSeconds(), Utc));
        var eastern = TimeZoneInfo.CreateCustomTimeZone("test-5", TimeSpan.FromHours(-5), "test-5", "test-5");
        Assert.Equal("11/22/2026 8:05:09 AM", HouseRules.Time(Noon, eastern)); // localtime: the zone's
    }

    [Fact]
    public void The_character_informations_birth_date_is_written_as_the_house_tabs_times()
    {
        // gmCharacterInfoUI::UpdatePlayerBirthAgeDeaths and HouseSystem::ConvertTime both write localtime through strftime("%c") in the English locale.
        Assert.Equal("11/22/2026 1:05:09 PM", GameCharacterInfo.BirthText(Noon, Utc));
        Assert.Equal(HouseRules.Time(Noon, Utc), GameCharacterInfo.BirthText(Noon, Utc));
        Assert.Equal(string.Empty, GameCharacterInfo.BirthText(-1, Utc));
        Assert.Equal("M/d/yyyy h:mm:ss tt", RetailTimeText.Format);
    }

    [Fact]
    public void A_name_is_singular_for_one_the_plural_name_otherwise_and_an_ending_without_one()
    {
        Assert.Equal("Writ of Refuge", HouseRules.PaymentName(new HousePaymentLine(1, 0, "Writ of Refuge", "Writs of Refuge"), false));
        Assert.Equal("Writs of Refuge", HouseRules.PaymentName(new HousePaymentLine(5, 0, "Writ of Refuge", "Writs of Refuge"), false));
        Assert.Equal("Pyreals", HouseRules.PaymentName(new HousePaymentLine(0, 0, "Pyreal", ""), false));
        Assert.Equal("Boxes", HouseRules.PaymentName(new HousePaymentLine(2, 0, "Box", ""), false));
        Assert.Equal("Boxs", HouseRules.PaymentName(new HousePaymentLine(2, 0, "Box", ""), true)); // retail reads the terminator, never the x
    }

    [Fact]
    public void The_price_and_rent_lines_drop_their_last_separator_and_an_empty_list_keeps_its_head()
    {
        IReadOnlyList<HousePaymentLine> lines = [new(3, 1, "Gem", "Gems"), new(1, 1, "Key", "Keys")];
        Assert.Equal("Head:3 Gems, 1 Key", HouseRules.PriceText("Head:", lines, false));
        Assert.Equal("Head:1/3 Gems, 1/1 Key", HouseRules.RentText("Head:", lines, false));
        Assert.Equal("Rent:\n", HouseRules.RentText("Rent:\n", [], false));
        Assert.True(HouseRules.IsPaidInFull([]));
        Assert.False(HouseRules.IsPaidInFull(lines));
    }

    [Theory]
    [InlineData(1022, 1022, false, "Location: 0.3N, 0.3E")]
    [InlineData(1022, 1022, true, "Location: 0.3S, 0.3W")] // retail: S and W below row and column 1024
    [InlineData(1000, 1100, false, "Location: 8.1N, 1.9W")]
    [InlineData(1000, 1100, true, "Location: 8.1N, 1.9W")]
    public void The_location_is_the_outside_cells_map_point_with_its_letters(int x, int y, bool retail, string want)
    {
        var at = Inside(x, y);
        Assert.Equal(want, HouseRules.LocationText(new CellFrame(at.CellId, new Lifestone.Data.Animation.AcFrame(at.Origin, at.Rotation)), retail));
    }
}
