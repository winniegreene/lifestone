using Lifestone.Data.Dat;
using Lifestone.Data.Ui;

namespace Lifestone.Data.Tests.Ui;

/// <summary>
/// <see cref="UiLanguageInfo.FormatNumber"/>: <c>StringInfoDataHelper::NumToString</c> (11.6096 0x0042F4A0) with decimals, both with the
/// default carry fix and with retail's dropped carry, and <see cref="UiStringVariables.SetFloat(string, double, int, UiLanguageInfo, bool)"/>
/// over the link status page's strings (docs/retail-ui.md section 23.23).
/// </summary>
public sealed class UiLanguageInfoNumberTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    // The English LanguageInfo's values (StringTests.Integers_format_with_the_languages_grouping pins them against the dats).
    private static readonly UiLanguageInfo English = new(10, 5, false, 3, "0123456789", ".", ",", "-%s");

    [Theory]
    [InlineData(0.0, 2, "0.00")]
    [InlineData(0.5, 2, "0.50")]
    [InlineData(0.07, 2, "0.07")]
    [InlineData(1234.5, 2, "1,234.50")]
    [InlineData(16.4, 0, "16")]
    [InlineData(1499.6, 0, "1,500")]
    [InlineData(-2.25, 2, "-2.25")]
    [InlineData(12.0, 1, "12.0")]
    public void Numbers_read_the_same_with_and_without_the_carry_fix(double value, int precision, string expected)
    {
        Assert.Equal(expected, English.FormatNumber(value, precision));
        Assert.Equal(expected, English.FormatNumber(value, precision, retailCarry: true));
    }

    [Theory]
    [InlineData(9.6, 0, "10", "0")]
    [InlineData(99.7, 0, "100", "00")]
    [InlineData(999.6, 0, "1,000", "000")]
    [InlineData(9.996, 2, "10.00", "0.00")]
    public void A_fraction_that_rounds_into_a_new_top_digit_keeps_it_unless_retail(double value, int precision, string fixedText, string retailText)
    {
        Assert.Equal(fixedText, English.FormatNumber(value, precision));
        Assert.Equal(retailText, English.FormatNumber(value, precision, retailCarry: true));
    }

    [Fact]
    public void Integers_are_unchanged_by_the_shared_loop()
    {
        foreach (var value in new long[] { 0, 7, 999, 1000, 1234567, -5, -12000 })
        {
            Assert.Equal(English.FormatInteger(value), English.FormatNumber(value, 0));
        }

        Assert.Equal("1,234,567", English.FormatInteger(1234567));
    }

    [Fact]
    public void Leading_zeros_pad_to_the_digit_count_when_the_language_asks()
    {
        var padded = English with { LeadingZero = true };

        // The stop rule waits for NumDecimalDigits (5) digits when LeadingZero is on; grouping still applies.
        Assert.Equal("00,007", padded.FormatInteger(7));
        Assert.Equal("000.50", padded.FormatNumber(0.5, 2));
    }

    [Fact]
    public void A_precision_outside_retails_range_is_a_loud_stub()
    {
        var error = Assert.Throws<InvalidDataException>(() => English.FormatNumber(1.0, 21));
        Assert.Contains("TODO(retailui-data)", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(double.NaN, 0)]
    [InlineData(double.PositiveInfinity, 2)]
    [InlineData(double.NegativeInfinity, 0)]
    [InlineData(1e70, 0)] // 71 digits and 23 separators: past NumToString's 62 characters
    [InlineData(1e55, 10)]
    public void A_number_retail_cannot_write_is_a_loud_stub_and_never_hangs(double value, int precision)
    {
        var error = Assert.Throws<InvalidDataException>(() => English.FormatNumber(value, precision));
        Assert.Contains("TODO(retailui-data)", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_long_number_inside_the_buffer_still_formats()
    {
        Assert.Equal("1,000,000,000,000", English.FormatNumber(1e12, 0));
        Assert.Equal("123,456,789,012,345", English.FormatInteger(123_456_789_012_345));
    }

    [RequiresLocalDatsFact]
    public void The_link_pages_loss_and_ping_strings_render_with_float_variables()
    {
        var dats = fixture.Dats;
        var language = UiLanguageInfo.Load(dats);
        var tables = new UiStringTables(dats);
        var strings = new UiStrings(tables);

        Assert.Equal("2.50", language.FormatNumber(2.5, 2));
        var loss = strings.Render(
            tables.Reference(UiStringTables.UiEnum, "ID_LinkStatus_PacketLoss"),
            new UiStringVariables().SetFloat("PACKET_LOSS", 2.5, 2, language));
        Assert.True(loss.Succeeded, $"{loss.Status} {loss.Detail}");
        Assert.Contains("2.50", loss.Text, StringComparison.Ordinal);

        var ping = strings.Render(
            tables.Reference(UiStringTables.UiEnum, "ID_LinkStatus_Ping"),
            new UiStringVariables().SetFloat("PING", 16.4, 0, language));
        Assert.True(ping.Succeeded, $"{ping.Status} {ping.Detail}");
        Assert.Contains("16", ping.Text, StringComparison.Ordinal);

        // The variables' ids are the strings' own (table 0x23000001): StringHash.Tokenize of the names.
        Assert.Equal(0x0AD86373u, StringHash.Tokenize("PACKET_LOSS"));
        Assert.Equal(0x00054E27u, StringHash.Tokenize("PING"));
    }
}
