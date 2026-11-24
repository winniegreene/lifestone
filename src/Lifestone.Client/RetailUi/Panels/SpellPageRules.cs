namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// The spell page's text rules (retail gap S09), with no UI: the spellbook's delete question and the components page's buy-rate reading.
/// </summary>
public static class SpellPageRules
{
    /// <summary>
    /// The question <c>gmSpellbookUI::DeleteSpell</c> (11.6096 0x0048C030) asks before a spell is removed, naming it (<c>ClientMagicSystem::GetSpellName</c> 0x00567EF0, the SpellTable's name). Retail's literal: a sprintf in the
    /// exe, not a table string.
    /// </summary>
    /// <param name="spellName">The spell's name.</param>
    public static string DeleteQuestion(string spellName) =>
        $"Are you sure you want to remove {spellName} from your spellbook? You will no longer be able to cast this spell unless you learn it again!";

    /// <summary>
    /// Reads a typed buy rate as <c>gmSpellComponentUI::ListenToElementMessage</c> (11.6096 0x0048A700) does when the box loses the focus. Retail (<paramref name="retail"/> true) is
    /// <c>PStringBase&lt;unsigned short&gt;::to_int32</c> (0x00489EC0), which is <c>wcstol(text, NULL, 0)</c>: leading white space skipped, an optional sign, then the base by its prefix (0x or 0X hex, a leading 0 octal,
    /// else decimal), stopping at the first other character; no digits read 0, and a number out of the 32-bit range is clamped to it. Lifestone (the default) reads the same way in base 10 only, so "050" is 50
    /// and not 40 (<c>--retail-buy-rate-parse</c>). The box takes digits only (<c>NumberInputFilter</c> 0x00466520), so of base 0 a typed text reaches only the leading-zero octal; the rest is read for text set otherwise.
    /// </summary>
    /// <param name="text">The box's text.</param>
    /// <param name="retail">True for retail's base 0.</param>
    public static int ParseBuyRate(string? text, bool retail)
    {
        var s = text ?? string.Empty;
        var i = 0;
        while (i < s.Length && char.IsWhiteSpace(s[i]))
        {
            i++;
        }

        var negative = false;
        if (i < s.Length && (s[i] == '+' || s[i] == '-'))
        {
            negative = s[i] == '-';
            i++;
        }

        var radix = 10;
        if (retail && i < s.Length && s[i] == '0')
        {
            if (i + 2 < s.Length && s[i + 1] is 'x' or 'X' && DigitOf(s[i + 2], 16) >= 0)
            {
                radix = 16;
                i += 2;
            }
            else
            {
                radix = 8;
            }
        }

        long value = 0;
        var overflow = false;
        for (; i < s.Length; i++)
        {
            var digit = DigitOf(s[i], radix);
            if (digit < 0)
            {
                break;
            }

            if (!overflow)
            {
                value = (value * radix) + digit;
                if (value > (long)int.MaxValue + 1)
                {
                    overflow = true;
                }
            }
        }

        if (overflow)
        {
            return negative ? int.MinValue : int.MaxValue;
        }

        var signed = negative ? -value : value;
        return signed > int.MaxValue ? int.MaxValue : signed < int.MinValue ? int.MinValue : (int)signed;
    }

    /// <summary>True when <paramref name="amount"/> is a buy rate retail sends (0 to <see cref="Session.Contracts.Spellbook.MaxDesiredComponentLevel"/>).</summary>
    public static bool IsBuyRate(long amount) => amount is >= 0 and <= Session.Contracts.Spellbook.MaxDesiredComponentLevel;

    private static int DigitOf(char c, int radix)
    {
        var digit = c is >= '0' and <= '9' ? c - '0' : c is >= 'a' and <= 'z' ? c - 'a' + 10 : c is >= 'A' and <= 'Z' ? c - 'A' + 10 : -1;
        return digit < radix ? digit : -1;
    }
}
