using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>The friends tab's three buttons (<c>gmFriendsUI::UpdateButtons</c>, 11.6096 0x0048D580).</summary>
/// <param name="Add">Add 0x10000514.</param>
/// <param name="Remove">Remove 0x10000515.</param>
/// <param name="Tell">Send Tell 0x10000516.</param>
public readonly record struct FriendsButtons(SocialButtonState Add, SocialButtonState Remove, SocialButtonState Tell);

/// <summary>
/// The friends tab's rules (retail-gap S08, docs/retail-ui.md section 23.18.3): <c>gmFriendsUI</c> (11.6096 0x0048D340 to 0x0048E550) re-expressed as pure functions: the sorted row place, the buttons,
/// the <c>/friends</c> lines and the name match of <c>/friends remove</c>.
/// </summary>
public static class FriendsRules
{
    /// <summary>The list's limit (0x32 in <c>Request_AddFriend</c> 0x0048D520 and <c>UpdateButtons</c>).</summary>
    public const int MaxFriends = 50;

    /// <summary>The WeenieError shown at the limit (<c>Request_AddFriend</c>: <c>ECM_UI::SendNotice_DisplayWeenieError</c>, 0x00693550).</summary>
    public const uint TooManyFriendsError = 0x0561;

    /// <summary>The WeenieError of <c>/friends remove</c> for a name not listed (<c>RecvNotice_ChatCommand_RemoveFriend</c>, 0x0048DDA0).</summary>
    public const uint FriendNotFoundError = 0x0563;

    /// <summary>PlayerOption AppearOffline (ACE <c>CharacterOption.AppearOffline</c>, 0x27).</summary>
    public const uint AppearOfflinePlayerOption = 0x27;

    /// <summary>
    /// The Appear Offline option: word 2, bit 0x1000 (<c>PlayerModule::SetAppearOffline</c>, 11.6096 0x005D4790), the option table's off-page row (<see cref="PlayerOptionTable.AppearOffline"/>). Not on the
    /// options page (<c>gmCharacterSettingsUI::InitOptions</c> does not add it): there is no <c>ID_PlayerOption_AppearOffline</c> string and the box keeps its layout label.
    /// </summary>
    public static PlayerOptionDef AppearOffline => PlayerOptionTable.AppearOffline;

    /// <summary>The line of <c>/friends remove -all</c> (<c>RecvNotice_ChatCommand_RemoveAllFriends</c>, 0x0048E300; the client's own literal).</summary>
    public const string ClearedLine = "Your friends list has been cleared.";

    /// <summary>
    /// <c>gmFriendsUI::FindSortedInsertPosition</c> (11.6096 0x0048D650): where a row goes among <paramref name="rows"/> (name and online, in row order): online friends before offline ones, each group in
    /// ordinal (case-sensitive) name order, an equal name after the existing one.
    /// </summary>
    public static int InsertIndex(IReadOnlyList<(string Name, bool Online)> rows, string name, bool online)
    {
        ArgumentNullException.ThrowIfNull(rows);
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            if (online && !row.Online)
            {
                return i;
            }

            if (online == row.Online && string.CompareOrdinal(name, row.Name) < 0)
            {
                return i;
            }
        }

        return rows.Count;
    }

    /// <summary>
    /// <c>UpdateButtons</c> (0x0048D580): Remove with a selected row; Send Tell only when the selected row is online; Add under the limit. Retail (<paramref name="retail"/>) enables Add with an empty name
    /// entry (glitch 6.2b); the default needs a name.
    /// </summary>
    public static FriendsButtons Buttons(bool rowSelected, bool selectedOnline, int count, bool entryEmpty, bool retail)
    {
        var add = count >= MaxFriends || (!retail && entryEmpty) ? SocialButtonState.Ghosted : SocialButtonState.Normal;
        return new FriendsButtons(add, rowSelected ? SocialButtonState.Normal : SocialButtonState.Ghosted, rowSelected && selectedOnline ? SocialButtonState.Normal : SocialButtonState.Ghosted);
    }

    /// <summary>Typing or deleting in the name entry (<c>ListenToElementMessage</c> 0x0048D800, messages 0x12 and 0x44): at the limit nothing; else Add ghosted for an empty entry.</summary>
    public static SocialButtonState AddAfterTyping(int count, bool entryEmpty) =>
        count >= MaxFriends ? SocialButtonState.Unchanged : entryEmpty ? SocialButtonState.Ghosted : SocialButtonState.Normal;

    /// <summary>
    /// The lines of <c>/friends</c> and <c>/friends online</c> (<c>RecvNotice_ChatCommand_DisplayFriends</c>, 0x0048DA40; the client's own literals): "empty" tests the list, the lines come from the
    /// rows in row order.
    /// </summary>
    public static IReadOnlyList<string> DisplayLines(int listCount, IReadOnlyList<(string Name, bool Online)> rows, bool onlineOnly)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (listCount == 0)
        {
            return ["Your friends list is empty!"];
        }

        var lines = new List<string>(rows.Count + 2) { "Your friends:" };
        foreach (var (name, online) in rows)
        {
            if (online)
            {
                lines.Add("  " + name + " (Online)");
            }
            else if (!onlineOnly)
            {
                lines.Add("  " + name);
            }
        }

        if (lines.Count == 1)
        {
            lines.Add("  You have no friends that are online.");
        }

        return lines;
    }

    /// <summary><c>/friends remove &lt;name&gt;</c> (0x0048DDA0): the first friend in list order whose name, a leading '+' trimmed, equals <paramref name="name"/> ignoring case; null for none.</summary>
    public static FriendRecord? FindForRemove(IReadOnlyList<FriendRecord> ordered, string name)
    {
        ArgumentNullException.ThrowIfNull(ordered);
        ArgumentNullException.ThrowIfNull(name);
        foreach (var friend in ordered)
        {
            var listed = friend.Name.StartsWith('+') ? friend.Name[1..] : friend.Name;
            if (string.Equals(listed, name, StringComparison.OrdinalIgnoreCase))
            {
                return friend;
            }
        }

        return null;
    }
}
