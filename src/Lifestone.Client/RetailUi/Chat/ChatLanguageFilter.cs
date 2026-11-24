using System.Text;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Chat;

/// <summary>
/// The FilterLanguage option's filter (docs/retail-ui.md section 21.8): <c>ClientSystem::AddTextToScroll</c> (11.6096 0x005649F0) trims the line breaks at a chat line's two ends, splits it at spaces and checks each
/// word against the TabooTable (<c>TabooTableAdaptor::CheckCensorsW</c> 0x00683A30, audience 1 and check type 1, both literals at the call); a banned word becomes the literal <c>****</c>.
/// </summary>
/// <remarks>
/// Retail replaces the word's text everywhere in the line (<c>PStringBase&lt;unsigned short&gt;::replace</c> 0x0040D870 searches with <c>wcsstr</c>), so a longer word holding it is starred too;
/// Lifestone stars the whole word only, and <c>--retail-language-filter-substrings</c> restores retail's. An empty word (a double space) is skipped: retail's replace of empty text would never advance.
/// With no table the line is unchanged and <c>TODO(s23-taboo-table-missing)</c> is logged once (retail's missing-table answer 2 would star every word; not reproduced).
/// </remarks>
public sealed class ChatLanguageFilter
{
    /// <summary>The audience <c>AddTextToScroll</c> checks.</summary>
    public const uint Audience = 1;

    /// <summary>The check type <c>AddTextToScroll</c> passes.</summary>
    public const uint CheckType = 1;

    /// <summary>The replacement (<c>AddTextToScroll</c>'s literal).</summary>
    public const string Stars = "****";

    private readonly Func<TabooTableData?> _table;
    private readonly UiRetailGlitches _glitches;
    private readonly Action<string>? _todo;
    private bool _missingLogged;

    /// <summary>A filter over <paramref name="table"/> (loaded on the first line); <paramref name="todo"/> gets the missing table's TODO once.</summary>
    public ChatLanguageFilter(Func<TabooTableData?> table, UiRetailGlitches glitches, Action<string>? todo = null)
    {
        _table = table ?? throw new ArgumentNullException(nameof(table));
        _glitches = glitches;
        _todo = todo;
    }

    /// <summary>The line with its banned words starred.</summary>
    public string Filter(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        line = line.Trim('\n'); // PStringBase::trim(front, back, "\n"): the two ends only, so a line break inside stays
        if (_table() is not { } table)
        {
            if (!_missingLogged)
            {
                _missingLogged = true;
                _todo?.Invoke("TODO(s23-taboo-table-missing): the TabooTable (DBObj::GetByEnum(17, 2, 0x14)) is not in the dats; chat lines are not filtered");
            }

            return line;
        }

        var words = line.Split(' ');
        List<string>? banned = null;
        foreach (var word in words)
        {
            if (word.Length != 0 && table.CheckCensors(TabooTableData.Narrow(word), Audience, CheckType) != 0)
            {
                (banned ??= []).Add(word);
            }
        }

        if (banned is null)
        {
            return line;
        }

        if ((_glitches & UiRetailGlitches.LanguageFilterSubstrings) != 0)
        {
            foreach (var word in banned)
            {
                line = line.Replace(word, Stars, StringComparison.Ordinal); // every occurrence anywhere, as retail's replace
            }

            return line;
        }

        var builder = new StringBuilder(line.Length);
        for (var i = 0; i < words.Length; i++)
        {
            if (i > 0)
            {
                builder.Append(' ');
            }

            builder.Append(banned.Contains(words[i]) ? Stars : words[i]);
        }

        return builder.ToString();
    }
}
