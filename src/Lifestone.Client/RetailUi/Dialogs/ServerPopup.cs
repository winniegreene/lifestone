using System.Runtime.CompilerServices;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Chat;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Dialogs;

// Re-expressed from CM_Communication::DispatchUI_PopUpString (11.6096 0x006A5E00, 11.4186 0x006A4EA0) and
// ClientCommunicationSystem::Handle_Communication__PopUpString (11.6096 0x00580B90, 11.4186 0x0057FE80).
/// <summary>
/// The server's pop-up (GameEvent 0x0004 PopupString) as retail's message box (docs/retail-ui.md section 21.11): a type 3 message (property 0x8E = 3) in the immediate queue (0xC3 = 1), not modal,
/// with the server's text shown exactly (0xC5, an escaped literal); OK closes it, and several show at once. Retail writes nothing to the chat; the session's chat log keeps the line
/// (<see cref="ChatKind.Popup"/>) for the trackers, the log and the MCP, and the chat windows skip it (<see cref="ChatLineText.TryFormat"/>).
/// </summary>
/// <remarks>
/// The pop-ups of the current world entry that arrived before the shell was built (ACE's first-login pop-up comes while the staged shell builds) are shown when it is; one the player already
/// closed is not shown again by a second shell of the same entry (retail's pop-up is a UI-queue event, delivered once).
/// </remarks>
public sealed class ServerPopup : IDisposable
{
    /// <summary>
    /// Seconds a server pop-up stays before it closes itself, as its OK would (the owner's ruling, F-1124). The dialog's duration (property 0xC6) counts it down and ends in
    /// <see cref="UiDialog.CancelDialog"/>, which for a message box is the OK path. No other dialog gets a duration.
    /// </summary>
    public const float LifetimeSeconds = 10f;

    // The absolute chat-log index of the last pop-up shown, per chat log and world entry.
    private static readonly ConditionalWeakTable<ChatLog, Seen> Shown_ = [];

    private readonly UiElementManager _manager;
    private readonly IGameSessionView _session;
    private readonly List<uint> _open = [];
    private readonly IDisposable _subscription;
    private bool _disposed;

    /// <summary>The pop-ups of <paramref name="session"/> as message boxes in <paramref name="manager"/>'s dialogs; shows the current entry's earlier ones.</summary>
    public ServerPopup(UiElementManager manager, IGameSessionView session)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(session);
        _manager = manager;
        _session = session;
        var log = session.State.Chat;
        var seen = SeenOf(log);
        var fromEntry = Math.Min(log.Count, (int)Math.Max(0, log.Total - log.EntryMark)); // the current entry's lines, as GameChat.EntryLines
        for (var i = log.Count - fromEntry; i < log.Count; i++)
        {
            var at = log.Total - log.Count + i;
            if (log[i].Kind == ChatKind.Popup && at > seen.Last)
            {
                seen.Last = at;
                Show(log[i].Text);
            }
        }

        _subscription = session.Events.Subscribe<ChatReceived>(OnChat);
    }

    /// <summary>How many pop-ups this shell has shown.</summary>
    public int Shown { get; private set; }

    /// <summary>The dialog contexts of the pop-ups open now, oldest first.</summary>
    public IReadOnlyList<uint> OpenContexts => _open;

    /// <summary>Shows <paramref name="text"/> as the server's pop-up.</summary>
    public void Show(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        uint context = 0;
        context = MakeBox(_manager, text, _ =>
        {
            _open.Remove(context);
            _manager.Services.Log.Info("retailui", "a server pop-up closed (OK, or its 10 s ran out)");
        });
        if (context == 0)
        {
            return;
        }

        _open.Add(context);
        Shown++;
    }

    /// <summary>
    /// Makes retail's message box for a server pop-up of <paramref name="text"/> in <paramref name="manager"/>'s dialogs, on whatever screen is current (<c>DialogFactory::MakeDialogInCurrentUI</c> 0x00478810):
    /// a type 3 message in the immediate queue, not modal. Returns its dialog context, or 0, logged, when the dialog layout made none. The world's shell and, outside a world entry, the screen host call it.
    /// </summary>
    /// <param name="manager">The element runtime.</param>
    /// <param name="text">The server's text, shown exactly.</param>
    /// <param name="closed">Called when the box closes, or null.</param>
    public static uint MakeBox(UiElementManager manager, string text, Action<UiDialogData>? closed = null)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(text);
        // Retail escapes the literal (SetLiteralValue with escape 1) because its InqString unescapes it again; the text element here shows a literal as it is, so the text goes in as is.
        var data = UiDialogData.Of(UiDialogType.Message, UiStringRef.FromLiteral(text))
            .WithQueue(DialogFactory.ImmediateQueue) // property 0xC3 = 1; no 0xAC (not modal)
            .WithDuration(LifetimeSeconds);
        var context = closed is null ? manager.Dialogs.MakeDialog(data) : manager.Dialogs.MakeCallbackDialog(data, closed);
        var length = new LogField("length", text.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (manager.Dialogs.Find(context) is null)
        {
            manager.Services.Log.Error("retailui", "the server's pop-up could not be shown: the dialog layout made no message box", length);
            return 0;
        }

        manager.Services.Log.Info("retailui", "a server pop-up as retail's message box (Handle_Communication__PopUpString 0x00580B90)", length);
        return context;
    }

    /// <summary>Closes every open pop-up as its OK does, logging each with <paramref name="reason"/>; returns how many it closed.</summary>
    public int DismissAll(string reason)
    {
        ArgumentNullException.ThrowIfNull(reason);
        var closed = 0;
        foreach (var context in _open.ToList())
        {
            _manager.Dialogs.CloseDialog(context);
            closed++;
            _manager.Services.Log.Info("retailui", "a server pop-up was closed: " + reason);
        }

        _open.Clear();
        return closed;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _subscription.Dispose(); // the dialogs go with the flow's mode change, as retail's UIMainFramework resets them
    }

    private static Seen SeenOf(ChatLog log)
    {
        var seen = Shown_.GetValue(log, static _ => new Seen());
        if (seen.Entry != log.EntryMark || seen.Last >= log.Total)
        {
            seen.Entry = log.EntryMark; // a new world entry (or a cleared log): nothing of it shown yet
            seen.Last = log.EntryMark - 1;
        }

        return seen;
    }

    private void OnChat(in ChatReceived e)
    {
        if (e.Line.Kind != ChatKind.Popup || _disposed)
        {
            return;
        }

        var log = _session.State.Chat;
        SeenOf(log).Last = log.Total - 1;
        Show(e.Line.Text);
    }

    private sealed class Seen
    {
        public long Entry { get; set; } = -1;

        public long Last { get; set; } = -1;
    }
}
