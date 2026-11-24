using Lifestone.Client.RetailUi.Text;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// <c>TimeUtils::QueryDuration</c> (11.6096 0x00685170; retail-gap S15, docs/retail-ui.md section 21.8): a number of seconds as the dat's <c>ID_DurationFormat</c> (STRINGTABLE enum 2) words it, each
/// part a variable and blank when zero, so the string's choice blocks pick "day" or "days" and drop the separators of blank parts.
/// </summary>
public static class DurationText
{
    /// <summary>The STRINGTABLE enum of <c>ID_DurationFormat</c>.</summary>
    public const uint TableEnum = 2;

    /// <summary>The duration string's token.</summary>
    public const string Token = "ID_DurationFormat";

    /// <summary>The seven parts' variable names, largest first (the order of <see cref="Split"/>).</summary>
    public static readonly string[] VariableNames = ["YEARS", "MONTHS", "WEEKS", "DAYS", "HOURS", "MINUTES", "SECONDS"];

    /// <summary>The parts' sizes in seconds: a year of 365 days, a month of 30, a week, a day, an hour, a minute, a second (<c>QueryDuration</c>'s divisors).</summary>
    public static readonly uint[] PartSeconds = [31_536_000, 2_592_000, 604_800, 86_400, 3_600, 60, 1];

    /// <summary>The seven parts of <paramref name="seconds"/>, largest first, by unsigned division of the value as retail divides it.</summary>
    public static uint[] Split(int seconds)
    {
        var rest = unchecked((uint)seconds);
        var parts = new uint[PartSeconds.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            parts[i] = rest / PartSeconds[i];
            rest %= PartSeconds[i];
        }

        return parts;
    }

    /// <summary>
    /// The variables <c>QueryDuration</c> adds: a non-zero part as an unsigned integer (<c>AddVariable_UInt</c>, which formats through <c>NumToString</c> with grouping), a zero part as the empty
    /// string.
    /// </summary>
    public static UiStringVariables Variables(int seconds, UiLanguageInfo? language)
    {
        var variables = new UiStringVariables();
        var parts = Split(seconds);
        for (var i = 0; i < parts.Length; i++)
        {
            var id = StringHash.Tokenize(VariableNames[i]);
            if (parts[i] == 0)
            {
                variables.SetText(id, string.Empty);
            }
            else if (language is not null)
            {
                variables.SetInteger(id, parts[i], language);
            }
            else
            {
                variables.SetText(id, parts[i].ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
        }

        return variables;
    }

    /// <summary>The rendered duration, or null when the string does not render (no string source, table enum 2 unresolved, or the string fails).</summary>
    public static string? Render(int seconds, IUiStringSource? strings)
    {
        if (strings is null || !strings.TryReference(TableEnum, Token, out var reference))
        {
            return null;
        }

        return strings.TryGetString(reference, Variables(seconds, strings.Language), out var text) ? text : null;
    }
}
