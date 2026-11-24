using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Input;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Chat;

// The chat window's keys (docs/retail-ui.md section 21.2.1): ChatInterface::OnAction (11.6096 0x004F62F0), the map actions of the maps the main chat registers (0x1000000D at 3010, 0x1000000A at 1000:
// gmMainChatUI::PostInit 0x004CEDA0), and ChatInterface::OnChildAction (0x004F61F0), the entry's own text keys, taken before the entry edits.
public sealed partial class GameChatWindow : IChatWindowHandler
{
    /// <summary>The chat-mode map: Enter/Exit Chat Mode (Tab by default).</summary>
    public const uint ChatModeMap = 0x1000000D;

    /// <summary>The chat map: Begin Chat Mode (Enter by default), the reply keys, Start Command and Tell to Selected (unbound by default).</summary>
    public const uint ChatMap = 0x1000000A;

    /// <summary>The priority the main chat registers <see cref="ChatModeMap"/> at (above the focused field's 3000, so Tab leaves the entry).</summary>
    public const int ChatModeMapPriority = 3010;

    /// <summary>The priority the main chat registers <see cref="ChatMap"/> at.</summary>
    public const int ChatMapPriority = 1000;

    /// <summary>Monarch-Reply.</summary>
    public const uint MonarchReplyAction = 0x10000020;

    /// <summary>Patron-Reply.</summary>
    public const uint PatronReplyAction = 0x10000021;

    /// <summary>Reply.</summary>
    public const uint ReplyAction = 0x10000022;

    /// <summary>Begin Chat Mode.</summary>
    public const uint BeginChatModeAction = 0x10000023;

    /// <summary>Enter/Exit Chat Mode.</summary>
    public const uint ToggleChatModeAction = 0x10000024;

    /// <summary>Start Command.</summary>
    public const uint StartCommandAction = 0x10000028;

    /// <summary>Tell to Selected.</summary>
    public const uint TellToSelectedAction = 0x10000119;

    /// <summary>The table enum of the command prefix and the assisted tell (<c>ID_CmdPrefix</c>, <c>ID_AssistedTell</c>).</summary>
    public const uint CommandStringsEnum = 6;

    private ChatHistoryCursor _historyCursor = new();

    /// <summary>True while Stay in Chat Mode is on (<c>PlayerModule::StayInChatMode</c>, 11.6096 0x005D3DF0: options word 1, bit 0x800); <see cref="GameChat"/> sets it.</summary>
    public Func<bool>? StayInChatMode { get; set; }

    /// <summary>The last teller (<c>gmCCommunicationSystem::GetLastTellerName</c>, 11.6096 0x0058A380), or null; <see cref="GameChat"/> sets it.</summary>
    public Func<string?>? LastTeller { get; set; }

    /// <summary>The last @monarch speaker (<c>GetLastAtMonarchUserName</c>, 11.6096 0x0058A440), or null; <see cref="GameChat"/> sets it.</summary>
    public Func<string?>? LastAtMonarchUser { get; set; }

    /// <summary>The last @patron speaker (<c>GetLastAtPatronUserName</c>, 11.6096 0x0058A500), or null; <see cref="GameChat"/> sets it.</summary>
    public Func<string?>? LastAtPatronUser { get; set; }

    /// <summary>The selected object's name when its id is a player's (0x50000001 to 0x6FFFFFFF), else null; <see cref="GameChat"/> sets it (Tell to Selected).</summary>
    public Func<string?>? SelectedPlayerName { get; set; }

    /// <summary>The entry's history cursor (-1 none).</summary>
    public int HistoryPosition => _historyCursor.Position;

    /// <summary><c>ChatInterface::IsTextEntryFocused</c> (11.6096 0x004F3D00): the entry has the keyboard focus.</summary>
    public bool IsTextEntryFocused => Entry is not null && ReferenceEquals(_manager.FocusElement, Entry);

    /// <inheritdoc/>
    public bool OnAction(in UiInputAction action)
    {
        if (!action.Activation.Start || Entry is null)
        {
            return false;
        }

        if (action.InputMapId == ChatModeMap && action.ActionId == ToggleChatModeAction)
        {
            OnToggleChatEntry();
            return true;
        }

        if (action.InputMapId != ChatMap)
        {
            return false;
        }

        switch (action.ActionId)
        {
            case BeginChatModeAction:
                ActivateChatEntry();
                Entry.SelectAll();
                return true;
            case StartCommandAction:
                HandleCommandOrAliasKey();
                return true;
            case TellToSelectedAction:
                if (SelectedPlayerName?.Invoke() is { Length: > 0 } name)
                {
                    StartTell(name); // CM_UI::SendNotice_StartTell: the main chat alone hears it, whatever its entry's focus
                }

                return true;
            case MonarchReplyAction:
                HandleReplyKey(LastAtMonarchUser?.Invoke());
                return true;
            case PatronReplyAction:
                HandleReplyKey(LastAtPatronUser?.Invoke());
                return true;
            case ReplyAction:
                HandleReplyKey(LastTeller?.Invoke());
                return true;
            default:
                return false;
        }
    }

    /// <inheritdoc/>
    public bool OnChildAction(UiElement child, in UiInputAction action)
    {
        if (!action.Activation.Start || Entry is null || !ReferenceEquals(child, Entry))
        {
            return false;
        }

        switch (action.ActionId)
        {
            case UiTextElement.TextActions.Accept:
                HandleEnterKey();
                return true;
            case UiTextElement.TextActions.TextStart:
                Log?.ScrollToStart();
                return true;
            case UiTextElement.TextActions.TextEnd:
                Log?.ScrollToEnd();
                return true;
            case UiTextElement.TextActions.PageUp:
                Log?.ScrollPageBy(up: true);
                return true;
            case UiTextElement.TextActions.PageDown:
                Log?.ScrollPageBy(up: false);
                return true;
            case UiTextElement.TextActions.Up:
                SelectCommandFromHistory(previous: true);
                return true;
            case UiTextElement.TextActions.Down:
                SelectCommandFromHistory(previous: false);
                return true;
            case UiTextElement.TextActions.Escape:
                DeactivateChatEntry();
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// <c>ChatInterface::ActivateChatEntry</c> (11.6096 0x004F3BF0): the entry is activated (its window with it) and takes the keyboard, two calls on the entry as retail makes them (text mode drops
    /// the held movement, <c>ClientUISystem::RecvNotice_ToggleChatEntry</c>).
    /// </summary>
    public void ActivateChatEntry()
    {
        if (Entry is null)
        {
            return;
        }

        Entry.Activate();
        Entry.TakeFocus();
    }

    /// <summary><c>ChatInterface::DeactivateChatEntry</c> (11.6096 0x004F3C20): the entry gives the keyboard up.</summary>
    public void DeactivateChatEntry()
    {
        if (IsTextEntryFocused)
        {
            Entry!.RelinquishFocus();
        }
    }

    /// <summary><c>ChatInterface::OnToggleChatEntry</c> (11.6096 0x004F4790): out of chat mode when the entry has the focus, else into it.</summary>
    public void OnToggleChatEntry()
    {
        if (IsTextEntryFocused)
        {
            DeactivateChatEntry();
        }
        else
        {
            ActivateChatEntry();
        }
    }

    /// <summary>
    /// <c>ChatInterface::HandleEnterKey</c> (11.6096 0x004F5F30): with the entry focused, it gives the focus up first unless Stay in Chat Mode is on, then sends (<see cref="ProcessCommand"/>).
    /// </summary>
    public void HandleEnterKey()
    {
        if (!IsTextEntryFocused)
        {
            return;
        }

        if (!(StayInChatMode?.Invoke() ?? false))
        {
            DeactivateChatEntry();
        }

        ProcessCommand();
    }

    /// <summary><c>ChatInterface::StartTell</c> (11.6096 0x004F4E50): focus the entry, set it to <c>@tell &lt;name&gt;, </c>, the caret at the end, no selection.</summary>
    public void StartTell(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        ActivateChatEntry();
        SetEntryText(ChatEntryRules.StartTellText(name));
    }

    /// <summary><c>ChatInterface::SelectCommandFromHistory</c> (11.6096 0x004F4690): Up recalls the line before, Down the line after (past the last, the entry clears).</summary>
    public void SelectCommandFromHistory(bool previous)
    {
        if (Entry is null)
        {
            return;
        }

        var step = previous ? _historyCursor.Previous(_history.Count) : _historyCursor.Next(_history.Count, Entry.Glyphs.Count > 0);
        switch (step)
        {
            case ChatHistoryStep.Show:
                SetEntryText(_history[_historyCursor.Position]);
                break;
            case ChatHistoryStep.Clear:
                Entry.ClearAllText();
                break;
        }
    }

    // ChatInterface::HandleCommandOrAliasKey (11.6096 0x004F3C50): the entry, activated, holds the command prefix ID_CmdPrefix (table enum 6), the caret at its end.
    private void HandleCommandOrAliasKey()
    {
        if (!TryString("ID_CmdPrefix", null, out var prefix))
        {
            return;
        }

        ActivateChatEntry();
        SetEntryText(prefix);
    }

    // ChatInterface::HandleReplyKey (11.6096 0x004F5FB0): with a target, the entry holds ID_AssistedTell (PREFIX = ID_CmdPrefix, TARGET = the name), activated, the caret at the end.
    private void HandleReplyKey(string? target)
    {
        if (string.IsNullOrEmpty(target))
        {
            return;
        }

        // ID_AssistedTell's PREFIX is a string reference in retail (StringInfo::AddVariable_StringInfo with ID_CmdPrefix); UiStringVariables holds text, so ID_CmdPrefix is resolved first and passed as text: the same rendering.
        if (!TryString("ID_CmdPrefix", null, out var prefix))
        {
            return;
        }

        var variables = new UiStringVariables().SetText("PREFIX", prefix).SetText("TARGET", target);
        if (!TryString("ID_AssistedTell", variables, out var text))
        {
            return;
        }

        ActivateChatEntry();
        SetEntryText(text);
    }

    // ChatInterface::HandleTextReplacements (11.6096 0x004F5D30): a typed space may turn "/r " and its kin into "@tell <name>, ".
    private void HandleTextReplacements()
    {
        var entry = Entry!;
        if (!ChatEntryRules.TryReplaceReplyAlias(entry.PreParsedText, LastTeller?.Invoke(), LastAtMonarchUser?.Invoke(), LastAtPatronUser?.Invoke(), out var replaced, out var caret))
        {
            return;
        }

        entry.SetText(replaced);
        entry.SetCursorPosition(Math.Min(caret, entry.Glyphs.Count), UiCaretSelection.DontSelect);
        entry.Deselect();
    }

    private void SetEntryText(string text)
    {
        var entry = Entry!;
        entry.SetText(text);
        entry.SetCursorPosition(entry.Glyphs.Count, UiCaretSelection.DontSelect);
        entry.Deselect();
    }

    private bool TryString(string token, UiStringVariables? variables, out string text)
    {
        text = string.Empty;
        var strings = _manager.Services.Strings;
        if (strings is null || !strings.TryReference(CommandStringsEnum, token, out var reference) || !strings.TryGetString(reference, variables, out text) || text.Length == 0)
        {
            _manager.LogOnce($"chat:string:{token}", LogSeverity.Warning, $"TODO(g4-chat-strings): string {token} of table enum {CommandStringsEnum} does not render; the chat key that needs it does nothing");
            return false;
        }

        return true;
    }
}
