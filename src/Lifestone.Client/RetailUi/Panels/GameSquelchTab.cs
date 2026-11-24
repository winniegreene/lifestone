using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// The squelch tab of the social page (panel 12, layout 0x21000005 element 0x1000018F; <c>gmSquelchUI</c>, class 0x10000047, tab page 0x1000054A of base 0x1000053C in layout 0x21000060; 11.6096 0x0048C440 to
/// 0x0048D320; docs/retail-ui.md section 23.17): the squelched characters, a Remove button, a name box and the Squelch Character and Squelch Account buttons.
/// </summary>
/// <remarks>
/// <para><b>Built</b> (<c>PostInit</c> 0x0048C440): the list 0x1000053E, the name box 0x10000540, Remove 0x10000547, Squelch Character 0x1000054B, Squelch Account 0x1000054C. Each row is the list's first
/// template (element 0x10000541), its text 0x10000542 the name in state 0x10000056 (a character) or 0x10000057 (an account) (<c>AddSquelchDisplay</c> 0x0048C6C0); <see cref="SquelchRules.Rows"/> sorts them.</para>
/// <para><b>Updates</b>: the list is rebuilt on the session's <see cref="SquelchesChanged"/> (retail's UpdateSquelchPanel notice 0x004DD27C), whether or not the tab shows; showing it does not refresh it.</para>
/// <para><b>Clicks</b> (<c>ListenToElementMessage</c> 0x0048CB40): Remove unsquelches the selected row (account or character); Squelch Character and Squelch Account squelch the name box's text, every type,
/// and clear the box. ACE answers with chat lines and a new SetSquelchDB.</para>
/// </remarks>
public sealed class GameSquelchTab : IGamePanel, IUiElementListener, IDisposable
{
    /// <summary>The social page (panel 12).</summary>
    public const uint Page = 12;

    /// <summary><c>gmSquelchUI</c>'s class.</summary>
    public const uint ClassId = 0x10000047;

    /// <summary>The squelch tab's page element.</summary>
    public const uint TabPageId = 0x1000054A;

    /// <summary>The squelch tab's header button.</summary>
    public const uint TabButtonId = 0x1000053B;

    /// <summary>The list box.</summary>
    public const uint ListId = 0x1000053E;

    /// <summary>The name box.</summary>
    public const uint EditId = 0x10000540;

    /// <summary>The Remove button.</summary>
    public const uint RemoveId = 0x10000547;

    /// <summary>The Squelch Character button.</summary>
    public const uint SquelchCharacterId = 0x1000054B;

    /// <summary>The Squelch Account button.</summary>
    public const uint SquelchAccountId = 0x1000054C;

    /// <summary>A row's text element.</summary>
    public const uint RowTextId = 0x10000542;

    /// <summary>A character row's text state.</summary>
    public const uint CharacterState = 0x10000056;

    /// <summary>An account row's text state.</summary>
    public const uint AccountState = 0x10000057;

    private readonly UiElementManager _manager;
    private readonly IGameSessionView _session;
    private readonly UiElement _tab;
    private readonly UiListBox? _list;
    private readonly UiTextElement? _edit;
    private readonly UiElement? _remove;
    private readonly UiElement? _squelchCharacter;
    private readonly UiElement? _squelchAccount;
    private readonly IDisposable _subscription;
    private readonly List<SquelchRow> _rows = [];
    private bool _afterRefresh;
    private bool _disposed;

    private GameSquelchTab(UiElementManager manager, IGameSessionView session, UiElement tab)
    {
        _manager = manager;
        _session = session;
        _tab = tab;
        _list = tab.GetChildRecursive(ListId) as UiListBox;
        _edit = tab.GetChildRecursive(EditId) as UiTextElement;
        _remove = tab.GetChildRecursive(RemoveId);
        _squelchCharacter = tab.GetChildRecursive(SquelchCharacterId);
        _squelchAccount = tab.GetChildRecursive(SquelchAccountId);
        if (_list is null || _edit is null || _remove is null || _squelchCharacter is null || _squelchAccount is null)
        {
            manager.Services.Log.Error(UiElementManager.Category, "gmSquelchUI: the squelch tab lacks an element of PostInit (list, name box or a button); the tab shows its art only (TODO(s05-squelch-layout))");
        }

        _subscription = session.Events.Subscribe<SquelchesChanged>((in SquelchesChanged _) => Rebuild());
        tab.RegisterForElementMessages(this);
        Rebuild();
    }

    /// <summary>Makes the controller for the social page's squelch tab (queued by <c>GamePanels.S05.cs</c>); null, with the reason logged, when the page or the tab is missing.</summary>
    public static GameSquelchTab? Create(GamePanels panels)
    {
        ArgumentNullException.ThrowIfNull(panels);
        var log = panels.Context.Manager.Services.Log;
        if (panels.Host.ElementFor(Page) is not { } root)
        {
            log.Error(UiElementManager.Category, $"gmSquelchUI: the social page (panel {Page}) is missing from the layout; the squelch tab is not built (TODO(g4-panel-page))");
            return null;
        }

        if (root.GetChildRecursive(TabPageId) is not { } tab)
        {
            log.Error(UiElementManager.Category, $"gmSquelchUI: the squelch tab 0x{TabPageId:X8} is missing from the social page; it is not built (TODO(s05-squelch-layout))");
            return null;
        }

        return new GameSquelchTab(panels.Context.Manager, panels.Context.Session, tab);
    }

    /// <inheritdoc/>
    public uint PanelId => Page;

    /// <summary>The rows the list shows now, in order.</summary>
    public IReadOnlyList<SquelchRow> Rows => _rows;

    /// <summary>The list's row elements now.</summary>
    public IReadOnlyList<UiElement> RowElements => _list?.Items ?? [];

    /// <summary>The buttons' states now.</summary>
    public SquelchButtons Buttons { get; private set; }

    /// <summary>How many times <see cref="Rebuild"/> ran.</summary>
    public int Rebuilds { get; private set; }

    /// <summary>The name box, or null.</summary>
    public UiTextElement? NameBox => _edit;

    /// <inheritdoc/>
    public void OnShown()
    {
    }

    /// <inheritdoc/>
    public void OnHidden()
    {
    }

    /// <inheritdoc/>
    public void Step(double now)
    {
    }

    /// <summary><c>RefreshSquelchDisplay</c> (11.6096 0x0048C9F0): the list flushed and filled again from the session's squelch DB, nothing selected, then <c>UpdateButtons</c>.</summary>
    public void Rebuild()
    {
        var retail = (_manager.Services.RetailGlitches & UiRetailGlitches.ChatCommands) != 0;
        _rows.Clear();
        _rows.AddRange(SquelchRules.Rows(_session.State.Squelches, retail));
        Rebuilds++;
        if (_list is { } list)
        {
            list.Flush();
            foreach (var row in _rows)
            {
                if (list.AddItemFromTemplateList(0) is not { } element)
                {
                    _manager.LogOnce("squelch:row", LogSeverity.Error, "gmSquelchUI: the squelch list's row template is missing; the rows are not shown (TODO(s05-squelch-layout))");
                    break;
                }

                if ((element.ElementId == RowTextId ? element : element.GetChildRecursive(RowTextId)) is UiTextElement text)
                {
                    text.SetText(row.Name);
                    text.SetState(row.Account ? AccountState : CharacterState);
                }
            }

            list.SetSelectedItem(null, false);
        }

        _afterRefresh = true;
        UpdateButtons();
    }

    /// <summary>Clicks Remove (tests and the play check): the selected row's unsquelch; nothing without a selection.</summary>
    public ActionHandle? Remove()
    {
        if (_list?.SelectedIndex is not (>= 0 and var index) || index >= _rows.Count)
        {
            return null;
        }

        return _session.Actions.CommandAction(SquelchRules.RemoveMessage(_rows[index]), ActionSource.Ui);
    }

    /// <summary>Clicks Squelch Character or Squelch Account (tests and the play check): the name box's text squelched, the box cleared; nothing with an empty box.</summary>
    public ActionHandle? Squelch(bool account)
    {
        var name = (_edit?.Text ?? string.Empty).Trim();
        if (name.Length == 0)
        {
            return null;
        }

        var handle = _session.Actions.CommandAction(SquelchRules.SquelchMessage(name, account), ActionSource.Ui);
        _edit?.SetText(string.Empty);
        _afterRefresh = false;
        if ((_manager.Services.RetailGlitches & UiRetailGlitches.ChatCommands) != 0)
        {
            // G4: the click clears the box and disables the clicked button alone; the other keeps the state it had.
            Buttons = SquelchRules.AfterSquelchClick(Buttons, account);
            _squelchCharacter?.SetState(Buttons.SquelchCharacter);
            _squelchAccount?.SetState(Buttons.SquelchAccount);
        }
        else
        {
            UpdateButtons();
        }

        return handle;
    }

    /// <inheritdoc/>
    public UiListenResult ListenToElementMessage(in UiElementMessage message)
    {
        switch (message.MessageId)
        {
            case UiMessageIds.ListBoxSelection or UiMessageIds.ListBoxReselect when message.ElementId == ListId:
                _afterRefresh = true; // UpdateButtons runs, which under G4 enables both squelch buttons whatever the box holds
                UpdateButtons();
                break;
            case UiMessageIds.CharacterTyped or UiMessageIds.TextDeleted when message.ElementId == EditId:
                _afterRefresh = false;
                UpdateButtons();
                break;
            case UiMessageIds.ButtonClick when message.ElementId == RemoveId:
                Remove();
                break;
            case UiMessageIds.ButtonClick when message.ElementId == SquelchCharacterId:
                Squelch(account: false);
                break;
            case UiMessageIds.ButtonClick when message.ElementId == SquelchAccountId:
                Squelch(account: true);
                break;
        }

        return UiListenResult.Default;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _subscription.Dispose();
        _tab.UnregisterForElementMessages(this);
    }

    // UpdateButtons and the text rule: see SquelchRules.Buttons.
    private void UpdateButtons()
    {
        var retail = (_manager.Services.RetailGlitches & UiRetailGlitches.ChatCommands) != 0;
        Buttons = SquelchRules.Buttons(_list?.SelectedItem is not null, _edit?.Text ?? string.Empty, retail, _afterRefresh);
        _remove?.SetState(Buttons.Remove);
        _squelchCharacter?.SetState(Buttons.SquelchCharacter);
        _squelchAccount?.SetState(Buttons.SquelchAccount);
    }
}
