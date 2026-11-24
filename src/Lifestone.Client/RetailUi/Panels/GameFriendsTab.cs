using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Chat;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// The social page's friends tab (page 12; <c>gmFriendsUI</c>, class 0x10000045, tab page 0x10000513 of layout 0x2100005D; 11.6096 0x0048D340 to 0x0048E550; docs/retail-ui.md section 23.18.3): the friends
/// list (online friends first, each group by name; a white name and a green "Online", or grey and "Offline"), Send Tell, Remove, the name entry with Add, and the Appear Offline box, over the session's
/// friends list (<see cref="GameState.Friends"/>). It also takes the notices of <c>/friends</c> (<see cref="IFriendsChatCommands"/>), which the chat commands parse and post here.
/// </summary>
/// <remarks>
/// <para><b>Built</b> (<c>PostInit</c> 0x0048D3D0): the buttons, the list, the entry and the box (<see cref="FriendsRules.AppearOffline"/>, its layout label kept: there is no
/// <c>ID_PlayerOption_AppearOffline</c> string). Until the first list arrives the buttons keep their layout states (all three ghosted), as retail's <c>PostInit</c> calls no <c>UpdateButtons</c>.</para>
/// <para><b>The list</b> (<c>RecvNotice_UpdateFriendsList</c> 0x0048E550): a full list rebuilds (<c>RefreshFriendsDisplay</c> 0x0048DF20), an add inserts a sorted row (<c>AddFriendDisplay</c> 0x0048D760,
/// <see cref="FriendsRules.InsertIndex"/>), a remove deletes the row (<c>RemoveFriendDisplay</c> 0x0048D340), a status change removes and adds the row again (<c>ServerSays_UpdateFriend</c> 0x0048DFB0).</para>
/// <para><b>Glitches</b> (<c>--retail-friends-tab</c>): a. a status change of the selected friend clears the selection (the default selects its new row); b. Add is enabled with an empty entry after a
/// list change or a selection (the default needs a name).</para>
/// </remarks>
public sealed class GameFriendsTab : IGamePanel, IUiElementListener, IFriendsChatCommands, IDisposable
{
    /// <summary><c>gmFriendsUI</c>'s class.</summary>
    public const uint ClassId = 0x10000045;

    /// <summary>The friends tab's header button.</summary>
    public const uint TabId = 0x10000512;

    /// <summary>The friends tab page.</summary>
    public const uint TabPageId = 0x10000513;

    /// <summary>Add.</summary>
    public const uint AddId = 0x10000514;

    /// <summary>Remove.</summary>
    public const uint RemoveId = 0x10000515;

    /// <summary>Send Tell.</summary>
    public const uint TellId = 0x10000516;

    /// <summary>The friends list.</summary>
    public const uint ListId = 0x10000517;

    /// <summary>The friend name entry.</summary>
    public const uint EntryId = 0x1000051B;

    /// <summary>The Appear Offline box.</summary>
    public const uint AppearOfflineId = 0x1000052C;

    /// <summary>A row's name text (its state shows online or offline and reaches the status text, 0x1000051F, through the state's pass-to-children).</summary>
    public const uint RowNameId = 0x1000051A;

    /// <summary>A row's status text.</summary>
    public const uint RowStatusId = 0x1000051F;

    /// <summary>A row's instance-id attribute (the friend's id).</summary>
    public const uint RowFriendProperty = 0x10000085;

    /// <summary>The row name's online state.</summary>
    public const uint OnlineState = 0x10000054;

    /// <summary>The row name's offline state.</summary>
    public const uint OfflineState = 0x10000055;

    private readonly GamePanels _panels;
    private readonly UiLoginContext _context;
    private readonly UiElementManager _manager;
    private readonly IGameSessionView _session;
    private readonly UiElement _tab;
    private readonly UiListBox? _list;
    private readonly UiTextElement? _entry;
    private readonly UiElement? _add;
    private readonly UiElement? _remove;
    private readonly UiElement? _tell;
    private readonly UiOptionCheckbox? _appearOffline;
    private readonly List<Row> _rows = [];
    private readonly List<string> _lines = [];
    private readonly IDisposable _friends;
    private readonly IDisposable _qualities;
    private readonly bool _retail;
    private bool _disposed;

    private GameFriendsTab(GamePanels panels, UiElement tab)
    {
        _panels = panels;
        _context = panels.Context;
        _manager = _context.Manager;
        _session = _context.Session;
        _tab = tab;
        _retail = (_manager.Services.RetailGlitches & UiRetailGlitches.FriendsTab) != 0;
        _list = tab.GetChildRecursive(ListId) as UiListBox;
        _entry = tab.GetChildRecursive(EntryId) as UiTextElement;
        _add = tab.GetChildRecursive(AddId);
        _remove = tab.GetChildRecursive(RemoveId);
        _tell = tab.GetChildRecursive(TellId);
        _appearOffline = tab.GetChildRecursive(AppearOfflineId) as UiOptionCheckbox;
        if (_list is null || _entry is null || _add is null || _remove is null || _tell is null || _appearOffline is null)
        {
            _manager.Services.Log.Error(UiElementManager.Category, "gmFriendsUI: the friends tab lacks the list, the entry, a button or the Appear Offline box; the parts it has are driven (TODO(social-layout))");
        }

        if (_appearOffline is not null)
        {
            _appearOffline.Option = FriendsRules.AppearOffline;
            RefreshBox();
        }

        _friends = _session.Events.Subscribe<FriendsChanged>(OnFriendsChanged);
        _qualities = _session.Events.Subscribe<QualitiesChanged>(OnQualitiesChanged);
        if (panels.Screen.Options is { } options)
        {
            options.Changed += OnOptionChanged;
        }

        tab.RegisterForElementMessages(this);
        if (_session.State.Friends.Known)
        {
            Refresh();
        }
    }

    /// <summary>Makes the controller for the social page's friends tab (queued by <c>GamePanels.S08.cs</c>); null, with the reason logged, when the page or the tab is missing.</summary>
    public static GameFriendsTab? Create(GamePanels panels)
    {
        ArgumentNullException.ThrowIfNull(panels);
        var log = panels.Context.Manager.Services.Log;
        if (panels.Host.ElementFor(GameFellowshipTab.Page) is not { } root)
        {
            log.Error(UiElementManager.Category, $"gmFriendsUI: the social page (panel {GameFellowshipTab.Page}) is missing from the layout; the friends tab is not built (TODO(g4-panel-page))");
            return null;
        }

        if (root.GetChildRecursive(TabPageId) is not { } tab)
        {
            log.Error(UiElementManager.Category, $"gmFriendsUI: the friends tab 0x{TabPageId:X8} is missing from the social page; it is not built (TODO(social-layout))");
            return null;
        }

        return new GameFriendsTab(panels, tab);
    }

    /// <inheritdoc/>
    public uint PanelId => GameFellowshipTab.Page;

    /// <summary>The tab page.</summary>
    public UiElement Tab => _tab;

    /// <summary>The rows now, in row order: the friend's id, name and whether the row shows online.</summary>
    public IReadOnlyList<(uint Id, string Name, bool Online)> Rows => [.. _rows.Select(static r => (r.Id, r.Name, r.Online))];

    /// <summary>The list's row elements now.</summary>
    public IReadOnlyList<UiElement> RowElements => _list?.Items ?? [];

    /// <summary>The selected row's friend id (0 for none).</summary>
    public uint SelectedFriend => SelectedRow()?.Id ?? 0;

    /// <summary>The element <paramref name="id"/> of the tab, or null.</summary>
    public UiElement? Element(uint id) => _tab.GetChildRecursive(id);

    /// <summary>The lines this tab wrote (the <c>/friends</c> answers), oldest first.</summary>
    public IReadOnlyList<string> Lines => _lines;

    /// <summary>The friend id of row <paramref name="row"/> (0 for none).</summary>
    public static uint IdOf(UiElement row) =>
        row.InqProperty(RowFriendProperty, out var property) && property is UiInstanceIdProperty id ? id.Value : 0u;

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

    /// <summary><c>RefreshFriendsDisplay</c> (0x0048DF20): the rows flushed, the selection cleared, one row per friend, then the buttons.</summary>
    public void Refresh()
    {
        _list?.SetSelectedItem(null, broadcast: false);
        _list?.Flush();
        _rows.Clear();
        foreach (var friend in _session.State.Friends.Ordered)
        {
            AddRow(friend);
        }

        UpdateButtons();
    }

    /// <summary><c>UpdateButtons</c> (0x0048D580).</summary>
    public void UpdateButtons()
    {
        var selected = SelectedRow();
        var buttons = FriendsRules.Buttons(selected is not null, selected?.Online == true, _session.State.Friends.Count, string.IsNullOrEmpty(_entry?.Text), _retail);
        Set(_add, buttons.Add);
        Set(_remove, buttons.Remove);
        Set(_tell, buttons.Tell);
    }

    /// <inheritdoc/>
    public UiListenResult ListenToElementMessage(in UiElementMessage message)
    {
        if (message.MessageId is UiMessageIds.ListBoxSelection or UiMessageIds.ListBoxReselect && ReferenceEquals(message.Element, _list))
        {
            UpdateButtons();
            return UiListenResult.Handled;
        }

        if (message.MessageId is UiMessageIds.CharacterTyped or UiMessageIds.TextDeleted && ReferenceEquals(message.Element, _entry))
        {
            Set(_add, FriendsRules.AddAfterTyping(_session.State.Friends.Count, string.IsNullOrEmpty(_entry?.Text)));
            return UiListenResult.Default;
        }

        if (message.MessageId != UiMessageIds.ButtonClick)
        {
            return UiListenResult.Default;
        }

        if (ReferenceEquals(message.Element, _appearOffline) && _appearOffline is not null)
        {
            AppearOfflineClicked(_appearOffline);
            return UiListenResult.Handled;
        }

        switch (message.ElementId)
        {
            case AddId:
                // Add (ListenToElementMessage 0x0048D800): Request_AddFriend with the entry exactly as it is, then the entry is cleared and Add ghosted. Only 6.2b's normal Add reaches here with an
                // empty entry; retail sends it and ACE answers that the character does not exist.
                if (_entry is not null && (_entry.Text.Length > 0 || _retail))
                {
                    Add(_entry.Text);
                }

                _entry?.SetText(string.Empty);
                Set(_add, SocialButtonState.Ghosted);
                return UiListenResult.Handled;
            case RemoveId:
                if (SelectedRow() is { } row)
                {
                    _session.Actions.RemoveFriend(row.Id, ActionSource.Ui);
                }

                return UiListenResult.Handled;
            case TellId:
                if (SelectedRow() is { Online: true } online)
                {
                    if (_panels.Screen.Chat is not { } chat || !chat.StartTell(online.Name))
                    {
                        _manager.LogOnce("friends:tell", LogSeverity.Warning, "gmFriendsUI: Send Tell has no chat entry to start the tell in (TODO(social-start-tell))");
                    }
                }

                return UiListenResult.Handled;
            default:
                return UiListenResult.Default;
        }
    }

    // ---------------------------------------------------------------- the /friends notices (ChatCommands parses the words)

    /// <summary><c>/friends add &lt;name&gt;</c> and the Add button: <c>Request_AddFriend</c> (0x0048D520): under the limit AddFriend goes out, at 50 WeenieError 0x561 is shown. The entry is left alone.</summary>
    public void Add(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (_session.State.Friends.Count >= FriendsRules.MaxFriends)
        {
            WeenieError(FriendsRules.TooManyFriendsError);
            return;
        }

        _session.Actions.AddFriend(name, ActionSource.Ui);
    }

    /// <summary><c>/friends remove &lt;name&gt;</c> (<c>RecvNotice_ChatCommand_RemoveFriend</c>, 0x0048DDA0): the first friend of that name goes; none is WeenieError 0x563.</summary>
    public void Remove(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (FriendsRules.FindForRemove(_session.State.Friends.Ordered, name) is { } friend)
        {
            _session.Actions.RemoveFriend(friend.Id, ActionSource.Ui);
            return;
        }

        WeenieError(FriendsRules.FriendNotFoundError);
    }

    /// <summary><c>/friends remove -all</c> (<c>RecvNotice_ChatCommand_RemoveAllFriends</c>, 0x0048E300): RemoveAllFriends, the list cleared locally, and retail's line.</summary>
    public void RemoveAll()
    {
        _session.Actions.RemoveAllFriends(ActionSource.Ui);
        Line(0, FriendsRules.ClearedLine);
    }

    /// <summary><c>/friends</c> and <c>/friends online</c>: the list's lines (<c>RecvNotice_ChatCommand_DisplayFriends</c>, 0x0048DA40), the online friends alone when <paramref name="onlineOnly"/>.</summary>
    public void Display(bool onlineOnly)
    {
        foreach (var line in FriendsRules.DisplayLines(_session.State.Friends.Count, [.. _rows.Select(static r => (r.Name, r.Online))], onlineOnly))
        {
            Line(0, line);
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _friends.Dispose();
        _qualities.Dispose();
        if (_panels.Screen.Options is { } options)
        {
            options.Changed -= OnOptionChanged;
        }

        _tab.UnregisterForElementMessages(this);
    }

    // ---------------------------------------------------------------- the notices

    private void OnFriendsChanged(in FriendsChanged change)
    {
        var friends = _session.State.Friends;
        switch (change.Change)
        {
            case FriendsChange.Full:
            case FriendsChange.Cleared:
            case FriendsChange.Dropped:
                Refresh();
                break;
            case FriendsChange.Added:
                if (friends.Find(change.Id) is { } added)
                {
                    RemoveRow(change.Id); // a duplicate add replaced in place: one row
                    AddRow(added);
                }

                UpdateButtons();
                break;
            case FriendsChange.Removed:
                RemoveRow(change.Id);
                UpdateButtons();
                break;
            case FriendsChange.Status:
                StatusChanged(change.Id, friends.Find(change.Id));
                break;
        }
    }

    // ServerSays_UpdateFriend (0x0048DFB0): the selected row remembered, the friend's row removed and added again, the remembered row reselected with notification (which refreshes the buttons).
    private void StatusChanged(uint id, FriendRecord? friend)
    {
        var selected = _list?.SelectedItem;
        var wasThis = selected is not null && IdOf(selected) == id;
        if (_list is null || friend is null)
        {
            return;
        }

        var old = _rows.Find(r => r.Id == id);
        if (old is not null)
        {
            _rows.Remove(old);
            _list.DeleteItem(old.Element);
        }

        var added = AddRow(friend);
        if (wasThis)
        {
            // 6.2a: retail reselects the deleted element and so selects nothing; the default selects the friend's new row.
            _list.SetSelectedItem(_retail ? null : added?.Element, broadcast: true);
        }
        else
        {
            _list.SetSelectedItem(selected, broadcast: true);
        }

        UpdateButtons();
    }

    private void OnQualitiesChanged(in QualitiesChanged change)
    {
        if (change.Change is QualityChange.Options or QualityChange.Description)
        {
            RefreshBox();
        }
    }

    private void OnOptionChanged(PlayerOptionDef option)
    {
        if (ReferenceEquals(option, FriendsRules.AppearOffline))
        {
            RefreshBox();
        }
    }

    // ---------------------------------------------------------------- the rows

    // AddFriendDisplay (0x0048D760): a row of template 0 at its sorted place, its name, its id and its online or offline state.
    private Row? AddRow(FriendRecord friend)
    {
        if (_list is not { } list)
        {
            return null;
        }

        var at = FriendsRules.InsertIndex([.. _rows.Select(static r => (r.Name, r.Online))], friend.Name, friend.Online);
        var before = at < _rows.Count ? _rows[at].Element : null;
        if (list.AddItemFromTemplateList(0, before) is not { } element)
        {
            _manager.LogOnce("friends:row", LogSeverity.Error, "gmFriendsUI: the friends list's row template is missing; the friends are not listed (TODO(social-layout))");
            return null;
        }

        element.SetProperty(new UiInstanceIdProperty(RowFriendProperty, friend.Id));
        if (element.GetChildRecursive(RowNameId) is UiTextElement name)
        {
            name.SetText(friend.Name);
            name.SetState(friend.Online ? OnlineState : OfflineState);
        }
        else if (element is UiTextElement self && element.ElementId == RowNameId)
        {
            self.SetText(friend.Name);
            self.SetState(friend.Online ? OnlineState : OfflineState);
        }

        var row = new Row(friend.Id, friend.Name, friend.Online, element);
        _rows.Insert(at, row);
        return row;
    }

    // RemoveFriendDisplay (0x0048D340): the selection cleared first, then the row of that id deleted.
    private void RemoveRow(uint id)
    {
        var row = _rows.Find(r => r.Id == id);
        if (row is null || _list is null)
        {
            return;
        }

        _list.SetSelectedItem(null, broadcast: false);
        _rows.Remove(row);
        _list.DeleteItem(row.Element);
    }

    private Row? SelectedRow()
    {
        var selected = _list?.SelectedItem;
        return selected is null ? null : _rows.Find(r => ReferenceEquals(r.Element, selected));
    }

    // ---------------------------------------------------------------- the box

    private void RefreshBox()
    {
        if (_appearOffline is null)
        {
            return;
        }

        var q = _session.State.Self.Qualities;
        var on = _panels.Screen.Options?.Get(FriendsRules.AppearOffline) ?? (q.CharacterOptions2 & FriendsRules.AppearOffline.Mask) != 0;
        _appearOffline.Saved = on;
        _appearOffline.Current = on;
    }

    // UIOption_Checkbox::ListenToElementMessage (0x00486D60): applied at once; AppearOffline is an auto-save option (CPlayerModule::IsAutoSaveOption 0x0059B600), so it goes out alone as 0x0005.
    private void AppearOfflineClicked(UiOptionCheckbox box)
    {
        if (!box.TogglesItself)
        {
            box.Current = !box.Current;
        }

        if (_panels.Screen.Options is { } options && options.TrySet(FriendsRules.AppearOffline, box.Current))
        {
            box.Saved = box.Current;
            return;
        }

        box.Current = box.Saved;
    }

    // ---------------------------------------------------------------- helpers

    private void WeenieError(uint code)
    {
        // ECM_UI::SendNotice_DisplayWeenieError (0x00693550): the error's own line and type.
        if (WeenieErrorText.TryFormat(code, null, out var type, out var text))
        {
            Line(type, text);
        }
        else
        {
            _manager.LogOnce("friends:weenie:" + code, LogSeverity.Warning, $"gmFriendsUI: WeenieError 0x{code:X4} has no text; nothing is shown");
        }
    }

    private void Line(int type, string text)
    {
        _lines.Add(text);
        if (_context.Notices is { } notices)
        {
            notices.DisplayStringInfo(type, UiStringRef.FromLiteral(text));
        }
        else
        {
            _manager.Services.Log.Info("retailui", "gmFriendsUI: " + text);
        }
    }

    private static void Set(UiElement? button, SocialButtonState state)
    {
        if (button is not null && state != SocialButtonState.Unchanged)
        {
            button.SetState(state == SocialButtonState.Normal ? UiStateIds.Normal : UiStateIds.Ghosted);
        }
    }

    private sealed record Row(uint Id, string Name, bool Online, UiElement Element);
}
