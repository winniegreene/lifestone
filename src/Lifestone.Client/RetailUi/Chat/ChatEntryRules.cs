using System.Globalization;

namespace Lifestone.Client.RetailUi.Chat;

/// <summary>What a history key does to the entry (<c>ChatInterface::SelectCommandFromHistory</c>, 11.6096 0x004F4690).</summary>
public enum ChatHistoryStep
{
    /// <summary>Nothing changes.</summary>
    None,

    /// <summary>The entry is cleared.</summary>
    Clear,

    /// <summary>The entry shows the history line at the cursor, the caret at its end.</summary>
    Show,
}

/// <summary>
/// The entry's history cursor (<c>ChatInterface::m_LastInputHistoryPos</c>; -1 none, reset by <c>ProcessCommand</c>, 11.6096 0x004F5D60) and <c>SelectCommandFromHistory</c>'s two directions.
/// </summary>
public struct ChatHistoryCursor
{
    /// <summary>A cursor at none.</summary>
    public ChatHistoryCursor() => Position = -1;

    /// <summary>The history index the entry shows, or -1 for none.</summary>
    public int Position { get; private set; }

    /// <summary>Back to none (<c>ProcessCommand</c>).</summary>
    public void Reset() => Position = -1;

    /// <summary>
    /// Up: a valid index above 0 moves to the one before; none (or past the end) with a history moves to the last line; else nothing. <see cref="ChatHistoryStep.Show"/> when it moved.
    /// </summary>
    public ChatHistoryStep Previous(int count)
    {
        if (Position > 0 && Position < count)
        {
            Position--;
            return ChatHistoryStep.Show;
        }

        if ((Position < 0 || Position >= count) && count > 0)
        {
            Position = count - 1;
            return ChatHistoryStep.Show;
        }

        return ChatHistoryStep.None;
    }

    /// <summary>
    /// Down: with no cursor the entry is cleared when it has text; else the cursor moves to the next line, and past the last the entry is cleared and the cursor goes back to none.
    /// </summary>
    public ChatHistoryStep Next(int count, bool entryHasText)
    {
        if (Position < 0)
        {
            return entryHasText ? ChatHistoryStep.Clear : ChatHistoryStep.None;
        }

        Position++;
        if (Position >= count)
        {
            Position = -1;
            return ChatHistoryStep.Clear;
        }

        return ChatHistoryStep.Show;
    }
}

/// <summary>The chat entry's text rules (docs/retail-ui.md section 21.2.1), pure for the tests.</summary>
public static class ChatEntryRules
{
    /// <summary>
    /// The time stamp a chat line starts with when Display Time Stamps is on (<c>ClientSystem::AddTextToScroll</c>, 11.6096 0x005649F0): the local time as <c>wcsftime</c>'s <c>%#H:%M:%S </c>, the
    /// hour without a leading zero ("9:05:03 ").
    /// </summary>
    public static string TimeStampPrefix(DateTime local) => local.ToString("H:mm:ss ", CultureInfo.InvariantCulture);

    /// <summary><c>ChatInterface::StartTell</c> (11.6096 0x004F4E50): the entry's text that starts a tell to <paramref name="name"/> (the caret goes at its end).</summary>
    public static string StartTellText(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return "@tell " + name + ", ";
    }

    /// <summary>
    /// <c>ChatInterface::HandleTextReplacements</c> (11.6096 0x004F5D30), run when a space is typed: <c>SetReplyTextInChatBox</c> (0x004F53C0), <c>SetMonarchReplyTextInChatBox</c> (0x004F57D0) and
    /// <c>SetPatronReplyTextInChatBox</c> (0x004F5A80) in turn. Each, with a known target: the text with its leading white space trimmed must start with <c>/</c> or <c>@</c>; after it, a case-blind
    /// <c>r </c>, <c>rp </c> or <c>reply </c> (the last teller), <c>mr </c> (the monarch) or <c>pr </c> (the patron) has its word replaced by <c>@tell &lt;name&gt;,</c> (the typed space stays after it),
    /// the <c>/</c> or <c>@</c> dropped, and the caret goes just after that space. True when a replacement was made.
    /// </summary>
    public static bool TryReplaceReplyAlias(string text, string? teller, string? monarchUser, string? patronUser, out string replaced, out int caret)
    {
        ArgumentNullException.ThrowIfNull(text);
        replaced = text;
        caret = -1;
        var made = false;
        if (TryReplace(replaced, teller, ["r ", "rp ", "reply "], ref replaced, ref caret))
        {
            made = true;
        }

        if (TryReplace(replaced, monarchUser, ["mr "], ref replaced, ref caret))
        {
            made = true;
        }

        if (TryReplace(replaced, patronUser, ["pr "], ref replaced, ref caret))
        {
            made = true;
        }

        return made;
    }

    private static bool TryReplace(string text, string? name, string[] words, ref string replaced, ref int caret)
    {
        if (string.IsNullOrEmpty(name))
        {
            return false;
        }

        var trimmed = text.TrimStart();
        if (trimmed.Length == 0 || trimmed[0] is not ('/' or '@'))
        {
            return false;
        }

        var rest = trimmed[1..];
        foreach (var word in words)
        {
            if (rest.StartsWith(word, StringComparison.OrdinalIgnoreCase))
            {
                var tell = "@tell " + name + ",";
                replaced = tell + rest[(word.Length - 1)..]; // the word alone is replaced: its space stays
                caret = tell.Length + 1; // PStringBase's stored length counts the terminator: just after the kept space
                return true;
            }
        }

        return false;
    }
}
