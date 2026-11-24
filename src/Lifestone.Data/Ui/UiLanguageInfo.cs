using System.Text;
using DatReaderWriter.DBObjs;
using Lifestone.Data.Dat;

namespace Lifestone.Data.Ui;

/// <summary>
/// The language's number formatting, from LanguageInfo 0x41000000 in <c>client_local_English.dat</c> (STRINGTABLE enum 1,
/// <c>Language</c>): what <c>CLanguageInfoInterface</c> hands <c>StringInfoDataHelper::NumToString</c>.
/// </summary>
/// <param name="Base">The number base (10).</param>
/// <param name="NumDecimalDigits">The minimum digit count when <paramref name="LeadingZero"/> is set (5; unused in English).</param>
/// <param name="LeadingZero">Whether numbers are padded with leading zeros (false).</param>
/// <param name="GroupingSize">Digits per group (3).</param>
/// <param name="Numerals">The digit characters, indexed by digit value.</param>
/// <param name="DecimalSeparator">The decimal separator (".").</param>
/// <param name="GroupingSeparator">The group separator (",").</param>
/// <param name="NegativeNumberFormat">The printf format a negative number's digits go through ("-%s").</param>
public sealed record UiLanguageInfo(
    int Base,
    int NumDecimalDigits,
    bool LeadingZero,
    int GroupingSize,
    string Numerals,
    string DecimalSeparator,
    string GroupingSeparator,
    string NegativeNumberFormat)
{
    /// <summary>The LanguageInfo's DID.</summary>
    public const uint DataId = 0x41000000u;

    /// <summary>Whether 0 is singular (LanguageInfo's <c>isZeroSingular</c>; retail-gap S15, the meta-language's <c>1</c> flag).</summary>
    public bool IsZeroSingular { get; init; }

    /// <summary>Whether 1 is singular (<c>isOneSingular</c>).</summary>
    public bool IsOneSingular { get; init; } = true;

    /// <summary>Whether -1 is singular (<c>isNegativeOneSingular</c>).</summary>
    public bool IsNegativeOneSingular { get; init; }

    /// <summary>Whether a number above 1 is singular (<c>isTwoOrMoreSingular</c>).</summary>
    public bool IsTwoOrMoreSingular { get; init; }

    /// <summary>Whether a number below -1 is singular (<c>isNegativeTwoOrLessSingular</c>).</summary>
    public bool IsNegativeTwoOrLessSingular { get; init; }

    /// <summary>
    /// <c>CLanguageInfoInterface::IsNumberSingular</c> (11.6096 0x00422160): 0, 1 and -1 by their own flags, a number above 1 by <see cref="IsTwoOrMoreSingular"/>, one below -1 by
    /// <see cref="IsNegativeTwoOrLessSingular"/>. The meta-language's <c>StringTableMetaLanguage::IsNumberSingular</c> (0x0067C7C0) asks it when a LanguageInfo is loaded.
    /// </summary>
    public bool IsNumberSingular(int number) => number switch
    {
        0 => IsZeroSingular,
        1 => IsOneSingular,
        -1 => IsNegativeOneSingular,
        > 1 => IsTwoOrMoreSingular,
        _ => IsNegativeTwoOrLessSingular,
    };

    /// <summary>Reads LanguageInfo 0x41000000.</summary>
    /// <exception cref="InvalidDataException">The language dat does not hold it.</exception>
    public static UiLanguageInfo Load(DatSet dats)
    {
        ArgumentNullException.ThrowIfNull(dats);
        dats.RequireLocal("The retail interface's strings");
        if (!dats.TryGetLocal<LanguageInfo>(DataId, out var info))
        {
            throw new InvalidDataException($"TODO(retailui-data): LanguageInfo 0x{DataId:X8} is not in {DatSet.LocalFileName}.");
        }

        return new UiLanguageInfo(
            info.Base, info.NumDecimalDigits, info.LeadingZero, info.GroupingSize, info.Numerals.Value, info.DecimalSeperator.Value,
            info.GroupingSeperator.Value, info.NegativeNumberFormat.Value)
        {
            IsZeroSingular = info.IsZeroSingular,
            IsOneSingular = info.IsOneSingular,
            IsNegativeOneSingular = info.IsNegativeOneSingular,
            IsTwoOrMoreSingular = info.IsTwoOrMoreSingular,
            IsNegativeTwoOrLessSingular = info.IsNegativeTwoOrLessSingular,
        };
    }

    /// <summary>
    /// <c>StringInfoDataHelper::NumToString</c> (11.4186 0x0042F280, 11.6096 0x0042F4A0) for an integer, as
    /// <c>LInt_StringInfoData::ToString</c> (11.4186 0x0042F7E0, 11.6096 0x0042FA00) calls it: precision 0, grouping on,
    /// the language's base. Digits are produced from the lowest place up through the double arithmetic retail uses (exact
    /// below 2^53), a group separator goes before every <see cref="GroupingSize"/>th digit, base 16 is prefixed
    /// <c>0x</c>, and a negative number goes through <see cref="NegativeNumberFormat"/>.
    /// </summary>
    /// <exception cref="InvalidDataException">The base is not above 1 or has no numerals (retail returns an empty string; a loud stub here).</exception>
    public string FormatInteger(long value) => Format((double)value, 0, value < 0, retailCarry: true);

    /// <summary>
    /// <c>StringInfoDataHelper::NumToString</c> (11.6096 0x0042F4A0) for a number with <paramref name="precision"/> decimals, as
    /// <c>Double_StringInfoData::ToString</c> (11.6096 0x0042F9D0) calls it: grouping on, the language's base, the decimal
    /// separator before the units digit's lower neighbour (docs/retail-ui.md section 23.23).
    /// </summary>
    /// <param name="value">The number.</param>
    /// <param name="precision">The decimals shown (0 to 20).</param>
    /// <param name="retailCarry">
    /// Retail's digits: each digit is rounded on its own, so a value that rounds up into a new top digit loses that digit (9.6 at
    /// precision 0 reads "0"). Off (the default), the value is first rounded to <paramref name="precision"/>, so 9.6 reads "10".
    /// An integer reads the same both ways.
    /// </param>
    /// <exception cref="InvalidDataException">
    /// The base is not above 1, has no numerals, or the precision is outside 0 to 20; the number needs more than <see cref="MaxCharacters"/> characters
    /// (retail returns an empty string for all of these; a loud stub here); or the value is not finite (retail's loop would never end).
    /// </exception>
    public string FormatNumber(double value, int precision, bool retailCarry = false) => Format(value, precision, value < 0.0, retailCarry);

    /// <summary>
    /// The most digits and separators <c>NumToString</c> (11.6096 0x0042F4A0) writes: its buffer holds 64 characters, it fills from index 62 down, and it
    /// returns an empty string when index 0 is reached before the number ends.
    /// </summary>
    public const int MaxCharacters = 62;

    private string Format(double value, int precision, bool negative, bool retailCarry)
    {
        if (!double.IsFinite(value))
        {
            throw new InvalidDataException($"TODO(retailui-data): NumToString cannot format {value}: it is not a finite number.");
        }

        if (Base <= 1 || Numerals.Length < Base || precision is < 0 or > 20)
        {
            throw new InvalidDataException(
                $"TODO(retailui-data): LanguageInfo base {Base} with {Numerals.Length} numerals cannot format a number at precision {precision} (NumToString returns an empty string).");
        }

        var absVal = Math.Abs(value);
        if (!retailCarry)
        {
            // The fix for the dropped carry: round to the precision first, so every digit below is exact and none rounds up.
            var scale = Math.Pow(Base, precision);
            absVal = Math.Floor((absVal * scale) + 0.5) / scale;
        }

        var limit = absVal < 1.0 ? 1.0 : absVal;
        var remaining = absVal;
        var exponent = -precision;
        var place = Math.Pow(Base, exponent);
        var digits = new StringBuilder();
        var count = 0;
        while (true)
        {
            var digit = (int)((ulong)((Math.Pow(Base, -(double)exponent) * remaining) + 0.5) % (ulong)Base);
            digits.Insert(0, Numerals[digit]);
            count++;
            exponent++;
            remaining -= digit * place;
            place *= Base;
            if (place > limit && (!LeadingZero || count >= NumDecimalDigits))
            {
                break;
            }

            if (digits.Length >= MaxCharacters)
            {
                throw new InvalidDataException(
                    $"TODO(retailui-data): {value} at precision {precision} needs more than {MaxCharacters} characters (NumToString returns an empty string).");
            }

            if (exponent > 0 && GroupingSize > 0 && exponent % GroupingSize == 0)
            {
                digits.Insert(0, GroupingSeparator);
            }
            else if (exponent == 0)
            {
                digits.Insert(0, DecimalSeparator);
            }
        }

        var text = digits.ToString();
        if (negative)
        {
            var at = NegativeNumberFormat.IndexOf("%s", StringComparison.Ordinal);
            return at < 0
                ? throw new InvalidDataException($"TODO(retailui-data): the negative number format '{NegativeNumberFormat}' has no %s.")
                : string.Concat(NegativeNumberFormat.AsSpan(0, at), text, NegativeNumberFormat.AsSpan(at + 2));
        }

        return Base == 16 ? "0x" + text : text;
    }
}
