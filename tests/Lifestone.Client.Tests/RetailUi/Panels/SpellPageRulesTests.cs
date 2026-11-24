using Lifestone.Client.RetailUi.Panels;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// Retail gap S09: <see cref="SpellPageRules"/>. The buy rate is read as retail's <c>PStringBase&lt;unsigned short&gt;::to_int32</c> (11.6096 0x00489EC0, <c>wcstol</c> base 0) under the flag and in base 10 by default
/// (white space, a sign, stop at the first other character, no digits read 0, out of range clamped); the delete question names the spell.
/// </summary>
public sealed class SpellPageRulesTests
{
    [Theory]
    [InlineData("50", 50, 50)]
    [InlineData(" 7", 7, 7)]
    [InlineData("050", 50, 40)] // retail: a leading 0 is octal
    [InlineData("0x20", 0, 32)] // retail: 0x is hex; base 10 stops at the x
    [InlineData("0X1f", 0, 31)]
    [InlineData("08", 8, 0)] // retail: 8 is no octal digit, so the read stops after the 0
    [InlineData("0x", 0, 0)] // 0x with no hex digit reads the 0 alone
    [InlineData("12abc", 12, 12)]
    [InlineData("abc", 0, 0)]
    [InlineData("", 0, 0)]
    [InlineData("-5", -5, -5)]
    [InlineData("+8", 8, 8)]
    [InlineData("99999999999", int.MaxValue, int.MaxValue)]
    [InlineData("-99999999999", int.MinValue, int.MinValue)]
    public void ParseBuyRate_reads_decimal_by_default_and_wcstol_base_0_under_the_flag(string text, int lifestone, int retail)
    {
        Assert.Equal(lifestone, SpellPageRules.ParseBuyRate(text, retail: false));
        Assert.Equal(retail, SpellPageRules.ParseBuyRate(text, retail: true));
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(5000, true)]
    [InlineData(5001, false)]
    [InlineData(-1, false)]
    public void A_buy_rate_is_0_to_5000(long amount, bool valid) => Assert.Equal(valid, SpellPageRules.IsBuyRate(amount));

    [Fact]
    public void The_delete_question_names_the_spell_and_warns_it_must_be_learned_again()
    {
        var text = SpellPageRules.DeleteQuestion("Flame Bolt I");
        Assert.StartsWith("Are you sure you want to remove Flame Bolt I from your spellbook?", text, StringComparison.Ordinal);
        Assert.EndsWith("unless you learn it again!", text, StringComparison.Ordinal);
    }
}
