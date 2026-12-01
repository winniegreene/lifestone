using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Chat;

/// <summary>
/// One chat window (<c>ChatInterface</c>, 11.6096 0x004F4A30 for <c>PostInit</c>): the main chat 0x10000601 or a floating chat. It owns the log (the text element
/// 0x10000011 with its scrollbar), the entry (the text element 0x10000016), the "new text" indicator (the button 0x1000048C) and the Send button (0x10000019),
/// shows the lines whose text type its mask has, and hands a typed line to its owner (docs/retail-ui.md sections 21.2 and 21.2.1).
/// </summary>
/// <remarks>
/// <para>
/// <b>Children.</b> The 11.4186 decompile of <c>PostInit</c> names them by field and type-confuses three of them; the bytes of 11.6096 settle it: element
/// 0x10000011 is the log, 0x1000048C the indicator, 0x10000016 the entry (docs/research/retail-addresses-m2.md section 1.5). A floating chat also has its title 0x100004D9 and its close
/// button 0x1000052A (<c>gmFloatyChatUI::ListenToElementMessage</c>, 11.6096 0x004CEFA0).
/// </para>
/// <para>
/// <b>Lines.</b> <c>RecvNotice_DisplayFinalStringInfo</c> (11.6096 0x004F52A0): a window shows a line when the notice's destination is its window id, or when there is no destination and its type
/// mask has the line's text type; it adds a new line before every line but the first, then the prefix (the time stamp) in text type 12's colour when there is one, then the line in the colour of
/// its text type, truncates the log to 7,500 glyphs at a line break once it passes 10,000 (<c>TruncateChatLog</c>, 11.4186 0x004F2F50), and keeps the view at the end when it was there, else lights
/// the indicator. A line's text tags are parsed in its client-composed head only (<see cref="ChatDisplayLine"/>; <c>--retail-chat-message-tags</c> parses the whole line, as retail).
/// </para>
/// <para>
/// <b>Entry.</b> Enter (<c>HandleEnterKey</c>, 11.6096 0x004F5F30) or a click on Send runs <c>ProcessCommand</c> (0x004F5D60): the entry's pre-parsed text (its tags written back) goes to the owner,
/// joins a history of 100 lines and clears the entry; an empty one does nothing. The keys of <c>ChatInterface::OnAction</c> and <c>OnChildAction</c> (the history, the log's paging, Escape, the
/// chat-mode keys, the reply keys, Start Command and Tell to Selected) are in <c>GameChatWindow.Keys.cs</c>; the idle/active opacity fade in <c>GameChatWindow.Fade.cs</c>.
/// </para>
/// <para>
/// <b>Font.</b> The log takes the Config tab's chat font (<see cref="SetChatFont"/>, <see cref="ChatFontRules"/>) when the chat is made and at each change. The main chat's maximise button
/// grows and restores the window (<see cref="HandleMaximizeButton"/>). The mask starts as retail's default for the window
/// (<see cref="ChatTextTypes.DefaultMask"/>); the Chat tab changes it, and the shell saves the applied one (<see cref="KeptTextTypeMask"/>) with the window layout (<c>LS-CHATMASK</c> lines, <see cref="ScreenLayoutFile"/>; M5 6 u1, D33).
/// </para>
/// </remarks>
public sealed partial class GameChatWindow : IUiNoticeSink, IUiElementListener, IDisposable
{
    /// <summary>The log inside a chat window.</summary>
    public const uint LogId = 0x10000011;

    /// <summary>The entry inside a chat window.</summary>
    public const uint EntryId = 0x10000016;

    /// <summary>The "new text" indicator button.</summary>
    public const uint NewTextIndicatorId = 0x1000048C;

    /// <summary>The Send button.</summary>
    public const uint SendButtonId = 0x10000019;

    /// <summary>A floating chat's title text (<c>gmFloatyChatUI::SetWindowTitle</c>, 11.6096 0x004CF710).</summary>
    public const uint TitleId = 0x100004D9;

    /// <summary>A floating chat's close button (<c>gmFloatyChatUI::ListenToElementMessage</c>, 11.6096 0x004CEFA0).</summary>
    public const uint CloseButtonId = 0x1000052A;

    /// <summary>The main chat's maximise button (<c>gmMainChatUI::ListenToElementMessage</c>, 11.6096 0x004CDA80, runs <see cref="HandleMaximizeButton"/> on its click).</summary>
    public const uint MaximizeButtonId = 0x1000046F;

    /// <summary>The state the maximise button enters when the window grows.</summary>
    public const uint MaximizedButtonState = 0x10000047;

    /// <summary>The state the maximise button enters when the window is restored.</summary>
    public const uint RestoredButtonState = 0x10000048;

    /// <summary>Master property 0x1000007E on a window: which chat window it is (1 and 8 the main chat, 2 to 5 the floating chats).</summary>
    public const uint WindowIdProperty = 0x1000007E;

    /// <summary>The log is cut back when it passes this many glyphs (0x2710).</summary>
    public const int LogLimit = 10000;

    /// <summary>The log is cut back to about this many glyphs (0x1D4C).</summary>
    public const int LogKeep = 7500;

    /// <summary>Lines kept in the entry's history.</summary>
    public const int HistoryLimit = 100;

    /// <summary>The idle opacity retail starts a chat window with (the constructor's 0.5, read from the exe).</summary>
    public const float DefaultOpacity = 0.5f;

    /// <summary>The opacity while the entry has the focus (1.0).</summary>
    public const float ActiveOpacity = 1.0f;

    private readonly UiElementManager _manager;
    private readonly Action<GameChatWindow, string> _submit;
    private readonly UiElement? _indicator;
    private readonly UiTextElement? _title;
    private readonly List<string> _history = [];
    private readonly bool _handled;
    private bool _wasShown;
    private int _oldY;
    private int _oldHeight;
    private ulong _textTypeMask;

    /// <summary>A chat window over <paramref name="window"/>; <paramref name="submit"/> gets each line the player enters.</summary>
    public GameChatWindow(UiElementManager manager, UiElement window, Action<GameChatWindow, string> submit)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(submit);
        _manager = manager;
        _submit = submit;
        Window = window;
        WindowId = window.InqProperty(WindowIdProperty, out var id) && id is UiEnumProperty e ? e.Value : 0;
        TextTypeMask = ChatTextTypes.DefaultMask(WindowId);
        _opacity = ChatWindowOpacity.Start(WindowId);
        _wasShown = window.Visible;
        Log = window.GetChildRecursive(LogId) as UiTextElement;
        Entry = window.GetChildRecursive(EntryId) as UiTextElement;
        _indicator = window.GetChildRecursive(NewTextIndicatorId);
        _title = window.GetChildRecursive(TitleId) as UiTextElement;
        if (Log is null || Entry is null)
        {
            manager.LogOnce($"chat:{window.ElementId:X8}", LogSeverity.Error, $"ChatInterface: window 0x{window.ElementId:X8} has no log 0x{LogId:X8} or entry 0x{EntryId:X8} text element; it shows nothing");
            return;
        }

        // BuildChatColorLookupTable: the log's colour list, one entry per text type.
        var colors = new List<UiProperty>(ChatTextTypes.Count);
        for (var type = 0; type < ChatTextTypes.Count; type++)
        {
            colors.Add(new UiColorProperty(0, ChatTextTypes.ColorOf(type).ToColor32()));
        }

        Log.SetProperty(new UiArrayProperty(UiPropertyIds.TextFontColors, colors));
        _indicator?.SetVisible(false); // TODO(g4-chat-indicator): retail's initial state of the indicator is not read; hidden until text arrives out of view
        if (window is UiChatWindowElement element)
        {
            element.Handler = this; // Enter comes through ChatInterface::OnChildAction, before the entry's own Accept
            _handled = true;
        }
        else
        {
            Entry.AcceptInput += OnAccept; // a layout without retail's window class: the entry's Accept sends
        }

        window.RegisterForElementMessages(this);
    }

    /// <summary>The window.</summary>
    public UiElement Window { get; }

    /// <summary>Which chat window this is (<see cref="WindowIdProperty"/>).</summary>
    public uint WindowId { get; }

    /// <summary>True for the main chat (window ids 1 and 8).</summary>
    public bool IsMain => WindowId is 1 or 8;

    /// <summary>
    /// The text types the window shows (<c>m_llTextTypeFilter</c>). Setting it keeps it as well (<see cref="KeptTextTypeMask"/>): the window layout restores it at the world entry
    /// (<see cref="ScreenLayoutFile"/>). The Chat tab's changes show at once through <see cref="ShowTextTypeMask"/> and are kept at its Apply (<see cref="KeepTextTypeMask"/>).
    /// </summary>
    public ulong TextTypeMask
    {
        get => _textTypeMask;
        set
        {
            _textTypeMask = value;
            KeptTextTypeMask = value;
        }
    }

    /// <summary>The mask the window layout writes: the last one set or applied, never a Chat tab change before its Apply.</summary>
    public ulong KeptTextTypeMask { get; private set; }

    /// <summary>A Chat tab change, shown at once (<c>ChatInterface::RecvNotice_GameplayOptionChanged</c>, 11.6096 0x004F3D40) and not kept until <see cref="KeepTextTypeMask"/>.</summary>
    public void ShowTextTypeMask(ulong mask) => _textTypeMask = mask;

    /// <summary>The Chat tab's Apply: the mask shown now is the one the layout writes.</summary>
    public void KeepTextTypeMask() => KeptTextTypeMask = _textTypeMask;

    /// <summary>The log text element.</summary>
    public UiTextElement? Log { get; }

    /// <summary>The entry text element.</summary>
    public UiTextElement? Entry { get; }

    /// <summary>The floating chat's title text, or null (the main chat has none).</summary>
    public UiTextElement? Title => _title;

    /// <summary>The lines entered so far, oldest first (at most <see cref="HistoryLimit"/>).</summary>
    public IReadOnlyList<string> History => _history;

    /// <summary>The log's text.</summary>
    public string LogText => Log?.Text ?? string.Empty;

    /// <summary>True while the "new text" indicator shows.</summary>
    public bool IndicatorShown => _indicator?.Visible ?? false;

    /// <summary>True when the window's element is retail's chat class, so its keys come through <see cref="IChatWindowHandler"/>.</summary>
    public bool HandlesKeys => _handled;

    /// <summary>Raised when the window shows or hides (element message 0x18; <c>gmGamePlayUI::ListenToElementMessage</c>, 11.6096 0x004EA970, turns it into the panel-visibility notice).</summary>
    public event Action<GameChatWindow, bool>? VisibilityChanged;

    /// <summary>Raised when the title changes (<see cref="SetWindowTitle"/>).</summary>
    public event Action<GameChatWindow, string>? TitleChanged;

    /// <inheritdoc/>
    public void DisplayStringInfo(int textType, in UiStringRef text) => DisplayStringInfo(textType, text, null, 0);

    /// <summary>A notice's line (<c>RecvNotice_DisplayFinalStringInfo</c>): shown when <paramref name="destination"/> is this window's id, or 0 and the mask has the type; <paramref name="prefix"/> first.</summary>
    public bool DisplayStringInfo(int textType, in UiStringRef text, string? prefix, uint destination)
    {
        if (Log is null || !Accepts(textType, destination))
        {
            return false;
        }

        var notice = text;
        Append(textType, prefix, () => Log.AppendStringInfoWithFont(notice, 0, textType));
        return true;
    }

    /// <summary>
    /// M6 sprint (owner ruling 2026-11-19: the sprint's video shows nothing a retail player never saw; the on-screen try of 20:17 UTC showed the start-up's quest reads, "Lifestone: asking the server to has quest ..."): true under
    /// <c>--clean-hud</c>, where a line of Lifestone's own (<see cref="LifestonePrefix"/>) is kept out of the chat window. The lines still reach the log.
    /// </summary>
    public static bool HideLifestoneLines { get; set; }

    /// <summary>The prefix of every chat line Lifestone writes itself (the tools, the autopilot's notices, the quest reads).</summary>
    public const string LifestonePrefix = "Lifestone: ";

    /// <summary>
    /// True when <paramref name="text"/> is kept out of the chat window: <paramref name="hide"/> (<see cref="HideLifestoneLines"/>) holds and it is a line of Lifestone's own. An answer to what the person typed
    /// (<paramref name="answer"/>: a command's reply, the progress of an order they typed) is always shown: they asked, so they see it.
    /// </summary>
    /// <param name="text">The line.</param>
    /// <param name="answer">True for an answer to the person's typed line.</param>
    /// <param name="hide">The hide in force.</param>
    public static bool Hides(string text, bool answer, bool hide) => hide && !answer && text.StartsWith(LifestonePrefix, StringComparison.Ordinal);

    /// <summary>Shows <paramref name="text"/> as a line of <paramref name="textType"/> if the mask has it; the text is not parsed (a player's brackets stay). True when shown.</summary>
    public bool DisplayText(int textType, string text) => DisplayText(textType, text, null, 0, 0);

    /// <summary>
    /// Shows <paramref name="text"/> as a line of <paramref name="textType"/> (<c>RecvNotice_DisplayFinalStringInfo</c>): when <paramref name="destination"/> is this window's id, or 0 and the mask has
    /// the type. <paramref name="prefix"/> (the time stamp), when not empty, goes first in text type 12's colour; the line's tags are parsed in its first <paramref name="taggedLength"/> characters
    /// (-1 all, 0 none) unless <see cref="UiRetailGlitches.ChatMessageTags"/> (then the whole line). An answer to the person's typed line is shown under <see cref="HideLifestoneLines"/> too (<see cref="Hides"/>). True when shown.
    /// </summary>
    public bool DisplayText(int textType, string text, string? prefix, int taggedLength, uint destination, bool answer = false)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (Log is null || !Accepts(textType, destination) || Hides(text, answer, HideLifestoneLines))
        {
            return false;
        }

        var log = Log;
        if ((_manager.Services.RetailGlitches & UiRetailGlitches.ChatMessageTags) != 0 && taggedLength >= 0)
        {
            taggedLength = -1;
        }

        Append(textType, prefix, () =>
        {
            if (taggedLength < 0 || taggedLength >= text.Length)
            {
                log.AppendTextWithFont(text, 0, textType, parseTags: true);
            }
            else if (taggedLength == 0)
            {
                log.AppendTextWithFont(text, 0, textType, parseTags: false);
            }
            else
            {
                log.AppendTextWithFont(text[..taggedLength], 0, textType, parseTags: true);
                log.AppendTextWithFont(text[taggedLength..], 0, textType, parseTags: false);
            }
        });
        return true;
    }

    /// <summary>
    /// <c>ChatInterface::RecvNotice_ClearChatBuffer</c> (11.6096 0x004F3BC0): when <paramref name="windowId"/> is 0 or this window's id, the log is emptied (<c>UIElement_Text::ClearAllText</c>);
    /// the new-text indicator is left as it was, as in retail. S05's <c>/clear</c> sends it (<c>ClientCommunicationSystem::DoClear</c>).
    /// </summary>
    public bool ClearChatBuffer(uint windowId)
    {
        if (Log is null || (windowId != 0 && windowId != WindowId))
        {
            return false;
        }

        Log.ClearAllText();
        return true;
    }

    /// <summary><c>ChatInterface::RecvNotice_FontSettingsChanged</c> (11.6096 0x004F50C0): the log's text, old and new, in <paramref name="font"/> (<see cref="ChatFontRules"/>); false without a log.</summary>
    public bool SetChatFont(IUiFont font)
    {
        ArgumentNullException.ThrowIfNull(font);
        if (Log is null)
        {
            return false;
        }

        Log.ChangeFont(font);
        return true;
    }

    /// <summary><c>gmFloatyChatUI::SetWindowTitle</c> (11.6096 0x004CF710): the title text 0x100004D9 shows <paramref name="title"/> as written; <see cref="TitleChanged"/> lets the owner keep it.</summary>
    public void SetWindowTitle(string title)
    {
        ArgumentNullException.ThrowIfNull(title);
        if (_title is null)
        {
            _manager.LogOnce($"chat:title:{Window.ElementId:X8}", LogSeverity.Warning, $"gmFloatyChatUI: window 0x{Window.ElementId:X8} has no title text 0x{TitleId:X8}; its title is kept but not shown");
        }
        else
        {
            _title.ClearAllText();
            _title.AppendTextWithFont(title, 0, 0, parseTags: false);
        }

        CurrentTitle = title;
        TitleChanged?.Invoke(this, title);
    }

    /// <summary>The title last set (<see cref="SetWindowTitle"/>), or null.</summary>
    public string? CurrentTitle { get; private set; }

    /// <summary><c>ChatInterface::ProcessCommand</c>: sends the entry's pre-parsed text to the owner, keeps it in the history and clears the entry. True when there was text.</summary>
    public bool ProcessCommand()
    {
        if (Entry is null)
        {
            return false;
        }

        var text = Entry.PreParsedText;
        if (text.Length == 0)
        {
            return false; // retail returns before m_LastInputHistoryPos is touched: an empty Enter keeps the history cursor
        }

        _historyCursor.Reset();

        _history.Add(text);
        while (_history.Count > HistoryLimit)
        {
            _history.RemoveAt(0);
        }

        Entry.ClearAllText();
        _submit(this, text);
        return true;
    }

    /// <summary>True while the main chat is grown by its maximise button (<c>gmMainChatUI::m_Maximized</c>).</summary>
    public bool Maximized { get; private set; }

    /// <summary>
    /// <c>gmMainChatUI::HandleMaximizeButton</c> (11.6096 0x004CDAC0): nothing unless the window has the button and both its maximum (0x3C) and minimum (0x3E) height properties. Growing keeps the
    /// place and height to come back to, puts the button in <see cref="MaximizedButtonState"/>, and makes the window half its parent's height taller: downward when its top is in the parent's upper
    /// half and its bottom inside the parent, else from half the parent's height higher up (not above the top); the new height stops at the parent's bottom, and <c>ResizeTo</c> keeps it within the
    /// window's own bounds. Restoring takes the kept height back within the minimum and maximum, the kept top between 0 and the parent's height less the minimum, and puts the button in
    /// <see cref="RestoredButtonState"/>. Both resize through the main chat's own <c>ResizeTo</c>, which keeps a log that was at its end there.
    /// </summary>
    public void HandleMaximizeButton()
    {
        var button = Window.GetChildRecursive(MaximizeButtonId);
        if (button is null || Window.Parent is not { } parent
            || !Window.TryGetIntegerProperty(UiPropertyIds.ElementMaxHeight, out var maxHeight) || !Window.TryGetIntegerProperty(UiPropertyIds.ElementMinHeight, out var minHeight))
        {
            return;
        }

        var box = Window.Box;
        var parentHeight = parent.Box.Height;
        var half = parentHeight / 2;
        var expanded = box.Height + half;
        var top = box.Y0 + box.Height < parentHeight && box.Y0 < half ? box.Y0 : box.Y0 - half;
        if (Maximized)
        {
            _oldHeight = Math.Min(Math.Max(_oldHeight, minHeight), maxHeight);
            _oldY = Math.Min(Math.Max(_oldY, 0), parentHeight - minHeight);
            Maximized = false;
            button.SetState(RestoredButtonState);
            ResizeKeepingLogEnd(box.Width, _oldHeight);
            Window.MoveTo(box.X0, _oldY);
            return;
        }

        _oldY = box.Y0;
        _oldHeight = box.Height;
        Maximized = true;
        button.SetState(MaximizedButtonState);
        top = Math.Max(top, 0);
        if (top + expanded > parentHeight)
        {
            expanded = parentHeight - top;
        }

        ResizeKeepingLogEnd(box.Width, expanded);
        Window.MoveTo(box.X0, top);
    }

    // gmMainChatUI::ResizeTo (11.6096 0x004CDD10) and ChatInterface::ResizeTo (0x004F4640): a log that shows its last line before the resize is scrolled to it after.
    private void ResizeKeepingLogEnd(int width, int height)
    {
        var atEnd = Log?.IsAtVerticalEnd == true;
        Window.ResizeTo(width, height);
        if (atEnd)
        {
            Log!.ScrollToEnd();
        }
    }

    /// <summary>Types <paramref name="text"/> into the entry as a player would (tests, the checks).</summary>
    public void TypeIntoEntry(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        Entry?.AppendText(text);
    }

    /// <inheritdoc/>
    public UiListenResult ListenToElementMessage(in UiElementMessage message)
    {
        switch (message.MessageId)
        {
            case UiMessageIds.ButtonClick when message.ElementId == SendButtonId && IsMine(message.Element):
                ProcessCommand();
                break;
            case UiMessageIds.ButtonClick when message.ElementId == NewTextIndicatorId && IsMine(message.Element):
                Log?.ScrollToEnd();
                _indicator?.SetVisible(false);
                break;
            case UiMessageIds.ButtonClick when message.ElementId == CloseButtonId && IsMine(message.Element):
                Window.SetVisible(false); // gmFloatyChatUI::ListenToElementMessage: the close button hides the window
                break;
            case UiMessageIds.ButtonClick when message.ElementId == MaximizeButtonId && IsMain && IsMine(message.Element): // gmMainChatUI's listener alone
                HandleMaximizeButton();
                break;
            case UiMessageIds.CharacterTyped when Entry is not null && ReferenceEquals(message.Element, Entry) && (message.Param1 & 0xFFFF) == ' ':
                HandleTextReplacements();
                break;
            case UiMessageIds.VisibilityChanged when ReferenceEquals(message.Element, Window):
                NoteVisibility();
                break;
        }

        return UiListenResult.Default;
    }

    /// <summary>Stops listening.</summary>
    public void Dispose()
    {
        if (Entry is not null && !_handled)
        {
            Entry.AcceptInput -= OnAccept;
        }

        if (Window is UiChatWindowElement element && ReferenceEquals(element.Handler, this))
        {
            element.Handler = null;
        }

        Window.UnregisterForElementMessages(this);
    }

    private void NoteVisibility()
    {
        var shown = Window.Visible;
        if (shown == _wasShown)
        {
            return;
        }

        _wasShown = shown;
        VisibilityChanged?.Invoke(this, shown);
    }

    private bool Accepts(int textType, uint destination) => destination != 0 ? destination == WindowId : ChatTextTypes.IsActive(TextTypeMask, textType);

    private bool IsMine(UiElement element)
    {
        for (var e = element; e is not null; e = e.Parent)
        {
            if (ReferenceEquals(e, Window))
            {
                return true;
            }
        }

        return false;
    }

    private void OnAccept() => ProcessCommand();

    private void Append(int textType, string? prefix, Action addLine)
    {
        var log = Log!;
        if (log.Glyphs.Count > 0)
        {
            log.AppendTextWithFont("\n", 0, textType);
        }

        var atEnd = log.IsAtVerticalEnd;
        if (!string.IsNullOrEmpty(prefix))
        {
            log.AppendTextWithFont(prefix, 0, ChatTextTypes.Emote, parseTags: false); // the time stamp in text type 12's colour
        }

        addLine();
        if (log.Glyphs.Count > LogLimit)
        {
            TruncateChatLog(LogKeep);
        }

        if (atEnd)
        {
            log.ScrollToEnd();
            _indicator?.SetVisible(false);
        }
        else
        {
            _indicator?.SetVisible(true);
        }
    }

    // ChatInterface::TruncateChatLog (11.4186 0x004F2F50): drops the oldest glyphs so about newLength remain, cutting after a line break that lies within a tenth of
    // the text past the cut (else exactly at the cut).
    private void TruncateChatLog(int newLength)
    {
        var log = Log!;
        var text = log.Text;
        if (text.Length <= newLength)
        {
            return;
        }

        var cut = text.Length - newLength;
        var line = text.IndexOf('\n', cut);
        if (line >= 0 && line - cut < text.Length / 10)
        {
            cut = line + 1;
        }

        log.DeleteSection(0, cut);
    }
}
