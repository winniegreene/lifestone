namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// The pure rules of the character titles tab (<c>gmCharacterTitleUI</c>, retail-gap S15, docs/retail-ui.md section 23.2.1): a title's text, where a row goes in the sorted list and the button's state.
/// </summary>
public static class CharacterTitleRules
{
    /// <summary>The EnumMapper of the titles' tokens (<c>CharacterTitleTable::GetCharacterTitleFromID</c>, 11.6096 0x005C7EB0).</summary>
    public const uint TitleTokenMap = 0x10000006;

    /// <summary>The STRINGTABLE enum of the titles' text.</summary>
    public const uint TitleStringTable = ExamineCreatureLines.CharacterTitleStringTable;

    /// <summary>The display text with no display title (<c>gmCharacterTitleUI::Refresh</c>, 11.6096 0x0049AE30, sets the client's literal).</summary>
    public const string UnknownTitleText = "Unknown";

    /// <summary>
    /// <c>CharacterTitleTable::GetCharacterTitleFromID</c> (11.6096 0x005C7EB0): title 0 is none; the id's token in EnumMapper 0x10000006 (absent: none) rendered from the string table 0x10000007, whatever
    /// the table returns (a string it lacks shows the string table's error text, as retail). Null for none, or with no name tables.
    /// </summary>
    public static string? TitleText(uint title, IExamineNames? names)
    {
        if (title == 0 || names is null || names.EnumName(TitleTokenMap, unchecked((int)title)) is not { } token)
        {
            return null;
        }

        return names.StringText(TitleStringTable, token);
    }

    /// <summary>
    /// <c>gmCharacterTitleUI::FindSortedInsertPosition</c> (11.6096 0x0049AA40): the index of the first row whose text is greater than <paramref name="text"/> in an ordinal comparison (<c>wcscmp</c>; an
    /// equal text goes after it), or the end.
    /// </summary>
    public static int SortedInsertIndex(IReadOnlyList<string> rows, string text)
    {
        ArgumentNullException.ThrowIfNull(rows);
        for (var i = 0; i < rows.Count; i++)
        {
            if (string.CompareOrdinal(rows[i], text) > 0)
            {
                return i;
            }
        }

        return rows.Count;
    }

    /// <summary><c>gmCharacterTitleUI::UpdateButtons</c> (11.6096 0x0049A7E0): the button is enabled (state 1) when a row is selected and its title is not the display title, else ghosted (13).</summary>
    public static bool ButtonEnabled(uint? selected, uint display) => selected is { } title && title != display;
}
