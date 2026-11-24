using System.Diagnostics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Dialogs;
using Lifestone.Client.RetailUi.Input;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Options.Keyboard;

/// <summary>
/// The keyboard configuration window's page (class 0x1000000E, retail's <c>gmKeyboardUI</c>, element 0x10000020 of the window 0x100004A8 in the gameplay root; slice S03, docs/retail-ui.md
/// section 21.8.2). The window is toggled by input action 0x1000001F (the Gameplay tab's Configure Keyboard button, and OK and Cancel, carry it). Six tabs list every user-bindable action
/// by class and input map (<c>gmKeyboardUI::PostInit</c> 11.6096 0x004DC400, <c>InitOptions</c> 0x004DE540); a row's key button waits for a key and binds it
/// (<see cref="UiOptionActionKeyMap"/>, <see cref="KeyboardConfigRules"/>); Load File..., Save As..., Defaults, Revert, OK and Cancel are <c>ListenToElementMessage</c>'s (0x004DDEC0).
/// The live map is the session's (<see cref="UiServices.KeyMaps"/>): every edit is published to the router at once.
/// </summary>
/// <remarks>
/// Lifestone builds the rows over frames the first time the window shows (the shown tab first, <see cref="RowsPerFrame"/> a frame), where retail builds them with the shell; rows built later
/// take the live map as both current and saved. An edit in the window (or the mouse-turning message) while the rows are being built finishes the build first.
/// </remarks>
public sealed class UiKeyboardPage : UiElement, IUiGlobalListener, IUiKeyHitHandler
{
    /// <summary>The window's element in the gameplay root (hidden at start, toggled by <see cref="ToggleAction"/>).</summary>
    public const uint WindowId = 0x100004A8;

    /// <summary>The page element.</summary>
    public const uint PageId = 0x10000020;

    /// <summary>"Show/Hide Keyboard Configuration" (map 0x10000009): the window's visibility toggle, and OK's and Cancel's click action.</summary>
    public const uint ToggleAction = 0x1000001F;

    /// <summary>The dialog queue the window's dialogs use (and whose open dialog makes it ignore clicks).</summary>
    public const uint DialogQueue = 0x10000001;

    /// <summary>The string table enum of the window's strings.</summary>
    public const uint StringTableEnum = 0x10000004;

    /// <summary>The string table enum of the input map names (<c>ID_InputMap_*</c>).</summary>
    public const uint InputMapTableEnum = 7;

    /// <summary>The tab panel.</summary>
    public const uint TabPanelId = 0x1000049B;

    /// <summary>
    /// Rows added a frame while the window builds: the item lists' rate (docs/retail-ui.md section 21.10's staged build: a unit under 8 ms). 320 rows (306 actions and 14 headers in the
    /// end-of-retail dats) take 27 frames.
    /// </summary>
    public const int RowsPerFrame = 12;

    // Attributes of gmKeyboardUI naming its children (layout 0x21000009).
    private const uint ListAttribute = 0x10000018;
    private const uint OkAttribute = 0x10000019;
    private const uint CancelAttribute = 0x1000001A;
    private const uint DefaultsAttribute = 0x1000001B;
    private const uint RevertAttribute = 0x1000001C;
    private const uint LabelAttribute = 0x1000001D;
    private const uint LoadAttribute = 0x1000001E;
    private const uint SaveAttribute = 0x1000001F;

    // gmKeyboardUI::PostInit's pages and their action classes (Movement 1, Camera 2, Combat 4, UI 3, Character Settings 7, Emote 5).
    private static readonly (uint Page, uint ActionClass)[] PageClasses =
        [(0x1000049D, 1), (0x1000049F, 2), (0x100004A1, 4), (0x100004A3, 3), (0x10000211, 7), (0x100004A5, 5)];

    private readonly List<(uint ActionClass, UiListBox List)> _lists = [];
    private readonly List<UiOptionActionKeyMap> _rows = [];
    private readonly Queue<(UiListBox List, uint InputMapId, RetailAction? Action)> _pending = new();
    private RetailMasterInputMap? _defaults;
    private bool _wired;
    private bool _built;
    private bool _building;
    private UiElement? _window;
    private WindowWatch? _windowWatch;
    private readonly List<IDisposable> _owned = [];
    private bool _frameRegistered;
    private UiOptionActionKeyMap? _bindingRow;
    private int _bindingSlot = -1;
    private uint _waitDialog;
    private RetailKeyNames? _names;
    private long _buildTicks;

    /// <summary>The page of an element description.</summary>
    public UiKeyboardPage(in UiElementInit init)
        : base(init)
    {
    }

    /// <summary>The Load File... button.</summary>
    public UiButton? LoadButton { get; private set; }

    /// <summary>The Save As... button.</summary>
    public UiButton? SaveButton { get; private set; }

    /// <summary>The Defaults button.</summary>
    public UiButton? DefaultsButton { get; private set; }

    /// <summary>The Revert button (ghosted while no row differs from its saved keys).</summary>
    public UiButton? RevertButton { get; private set; }

    /// <summary>The OK button.</summary>
    public UiButton? OkButton { get; private set; }

    /// <summary>The Cancel button.</summary>
    public UiButton? CancelButton { get; private set; }

    /// <summary>The current file's label.</summary>
    public UiTextElement? FileLabel { get; private set; }

    /// <summary>Every row built, in build order.</summary>
    public IReadOnlyList<UiOptionActionKeyMap> Rows => _rows;

    /// <summary>The lists by action class.</summary>
    public IReadOnlyList<(uint ActionClass, UiListBox List)> Lists => _lists;

    /// <summary>True once every row is built.</summary>
    public bool IsBuilt => _built;

    /// <summary>True while a row waits for its key.</summary>
    public bool IsWaitingForKey => _bindingRow is not null;

    /// <summary>The row waiting for its key, or null.</summary>
    public UiOptionActionKeyMap? BindingRow => _bindingRow;

    /// <summary>True when a row differs from its saved keys (<c>OptionPage::Changed</c>).</summary>
    public bool AnyChanged => _rows.Exists(static r => r.Changed);

    private RetailKeyMapSession? Session => Manager.Services.KeyMaps;

    /// <summary>The row of action <paramref name="actionId"/> in <paramref name="inputMapId"/>, or null (not built).</summary>
    public UiOptionActionKeyMap? RowOf(uint inputMapId, uint actionId) => _rows.Find(r => r.ActionMapId == inputMapId && r.ActionId == actionId);

    /// <summary>The list of action class <paramref name="actionClass"/>, or null.</summary>
    public UiListBox? ListOf(uint actionClass) => _lists.Find(l => l.ActionClass == actionClass).List;

    /// <inheritdoc/>
    protected internal override void PostInit()
    {
        base.PostInit();
        LoadButton = Child(LoadAttribute) as UiButton;
        SaveButton = Child(SaveAttribute) as UiButton;
        DefaultsButton = Child(DefaultsAttribute) as UiButton;
        RevertButton = Child(RevertAttribute) as UiButton;
        OkButton = Child(OkAttribute) as UiButton;
        CancelButton = Child(CancelAttribute) as UiButton;
        FileLabel = Child(LabelAttribute) as UiTextElement;
        _lists.Clear();
        if (TryGetEnumProperty(ListAttribute, out var listId))
        {
            foreach (var (pageId, actionClass) in PageClasses)
            {
                if (GetChildRecursive(pageId)?.GetChildRecursive(listId) is UiListBox list)
                {
                    _lists.Add((actionClass, list));
                }
            }
        }

        RevertButton?.SetState(UiStateIds.Ghosted);
        Manager.RegisterForGlobalMessage(this, UiGlobalMessageIds.MouseTurningDefaults);

        // The window element (0x100004A8) is what its toggle action shows and hides. A descendant's own visibility hook does not run when an ancestor's flag changes (UiElement.SetVisible
        // reads the descendant's IsShown after the ancestor's flag is set), so the page hears the window's VisibilityChanged message instead, as the panel tabs hear theirs.
        for (var up = Parent; up is not null; up = up.Parent)
        {
            if (up.ElementId == WindowId)
            {
                _window = up;
                _windowWatch = new WindowWatch(this);
                up.RegisterForElementMessages(_windowWatch);
                break;
            }
        }

        _wired = true;
    }

    /// <inheritdoc/>
    protected override void OnVisibilityChanged(bool shownNow)
    {
        base.OnVisibilityChanged(shownNow);
        ShownChanged(shownNow);
    }

    private void ShownChanged(bool shownNow)
    {
        if (shownNow && _wired && !_built && !_building)
        {
            InitOptions();
        }

        if (!shownNow && _bindingRow is not null)
        {
            EndWait(); // the window hid while a row waited (its toggle key): the wait ends with nothing bound
        }
    }

    // Retail's rows all exist before any edit (built with the shell), so an edit that comes while the rows are still being built over frames finishes the build first: no row is built
    // after an edit, so every row's saved keys are the map from before it, and Revert and Cancel give them back.
    private void EnsureBuilt()
    {
        if (_building)
        {
            FinishBuild();
        }
    }

    /// <summary>Builds every row now (the frames' work at once; tests and checks).</summary>
    public void FinishBuild()
    {
        if (!_built && !_building)
        {
            InitOptions();
        }

        while (_building)
        {
            BuildSome(int.MaxValue);
        }
    }

    /// <summary>
    /// <c>gmKeyboardUI::InitOptions</c> (0x004DE540): the label, every list emptied, the defaults map made, then a header row per input map and a row per action (queued, built over frames);
    /// at the end every row's saved keys are its current ones.
    /// </summary>
    public void InitOptions()
    {
        if (Session is not { } session)
        {
            Manager.LogOnce("s03:no-keymap-session", LogSeverity.Error,
                "TODO(s03-keymap-session): the keyboard configuration window has no key map (UiServices.KeyMaps is not set by this host), so it lists nothing");
            return;
        }

        EndWait();
        UpdateLabel();
        foreach (var (_, list) in _lists)
        {
            list.Flush();
        }

        _rows.Clear();
        _pending.Clear();
        _defaults = session.DefaultsForRows();
        var plan = KeyboardConfigRules.Plan(session.Actions);
        var shown = (GetChildRecursive(TabPanelId) as UiPanel)?.OpenPageId ?? 0;
        var order = _lists.OrderBy(l => GetChildRecursive(shown)?.GetChildRecursive(l.List.ElementId) is { } inShown && ReferenceEquals(inShown, l.List) ? 0 : 1).ToList();
        foreach (var (actionClass, list) in order)
        {
            if (plan.FirstOrDefault(c => c.ActionClass == actionClass) is not { } group)
            {
                continue;
            }

            foreach (var map in group.Maps)
            {
                _pending.Enqueue((list, map.InputMapId, null));
                foreach (var action in map.Actions)
                {
                    _pending.Enqueue((list, map.InputMapId, action));
                }
            }
        }

        _built = false;
        _building = true;
        _buildTicks = 0;
        if (!_frameRegistered)
        {
            Manager.RegisterForGlobalMessage(this, UiGlobalMessageIds.Frame);
            _frameRegistered = true;
        }

        OnOptionChanged();
    }

    /// <inheritdoc/>
    void IUiGlobalListener.ListenToGlobalMessage(uint messageId, int data)
    {
        if (messageId == UiGlobalMessageIds.Frame && _building)
        {
            BuildSome(RowsPerFrame);
        }
        else if (messageId == UiGlobalMessageIds.MouseTurningDefaults && Session is { } session)
        {
            EnsureBuilt();
            // UIOption_ActionKeyMap::ListenToGlobalMessage (0x00488D00): the zoom rows take the wheel as their own edit (current changes, saved does not), so Revert lights and Cancel undoes it.
            foreach (var action in new[] { KeyboardConfigRules.ZoomInAction, KeyboardConfigRules.ZoomOutAction })
            {
                if (RowOf(KeyboardConfigRules.MouseTurningInputMap, action) is { } row)
                {
                    row.Current.Clear();
                    row.Current.AddRange(session.Live.FindKeysForAction(action, row.ActionMapId));
                    Refresh(row);
                }
            }

            // Each zoom row's SetBinding (0x00487E50) took the wheel from every conflicting map and sent SendNotice_RefreshActionKeyMapping (0x006A3630), so every row that held the
            // wheel refreshes from the live map (RecvNotice_RefreshActionKeyMapping 0x004888A0).
            var up = KeyboardConfigRules.Wheel(session.Live, true);
            var down = KeyboardConfigRules.Wheel(session.Live, false);
            foreach (var other in _rows)
            {
                if (other.Current.Exists(k => k.Control == up || k.Control == down))
                {
                    other.Current.Clear();
                    other.Current.AddRange(session.Live.FindKeysForAction(other.ActionId, other.ActionMapId));
                    Refresh(other);
                }
            }

            OnOptionChanged();
        }
    }

    private void BuildSome(int count)
    {
        if (Session is not { } session || Manager.Services.Strings is not { } strings)
        {
            _building = false;
            return;
        }

        var started = Stopwatch.GetTimestamp();
        for (var i = 0; i < count && _pending.Count > 0; i++)
        {
            var (list, mapId, action) = _pending.Dequeue();
            if (action is null)
            {
                // A header row (template 0): gmKeyboardUI::GetStringInfoFromInputMapID (0x004DB5E0); a map with no name keeps an empty header.
                if (list.AddItemFromTemplateList(0) is UiTextElement header && InputMapToken(mapId) is { } token && strings.TryReference(InputMapTableEnum, token, out var name))
                {
                    header.SetStringInfo(name);
                }

                continue;
            }

            // gmKeyboardUI::AddActionKeyMap (0x004DBF80): template 1, a UIOption_ActionKeyMap.
            var item = list.AddItemFromTemplateList(1);
            if ((item as UiOptionActionKeyMap ?? item?.GetChildRecursive(0x1000002F) as UiOptionActionKeyMap) is not { } row)
            {
                Manager.LogOnce("s03:row-class", LogSeverity.Error, "TODO(s03-keyboard-window): the keyboard window's row template is not a UIOption_ActionKeyMap (class 0x10000034 is not registered); its rows are missing");
                continue;
            }

            row.Init(action, session.Live.FindKeysForAction(action.ActionId, mapId), _defaults?.FindKeysForAction(action.ActionId, mapId) ?? [], session.Actions.StringTableId);
            Refresh(row);
            _rows.Add(row);
        }

        _buildTicks += Stopwatch.GetTimestamp() - started;
        if (_pending.Count == 0)
        {
            _building = false;
            _built = true;
            if (_frameRegistered)
            {
                Manager.UnregisterForGlobalMessage(this, UiGlobalMessageIds.Frame);
                _frameRegistered = false;
            }

            SaveCurrentValues();
            Manager.Services.Log.Info("retailui", $"the keyboard configuration window built {_rows.Count} rows in {Stopwatch.GetElapsedTime(0, _buildTicks).TotalMilliseconds:F1} ms of frame time");
        }
    }

    /// <summary>The name a row's key button shows for <paramref name="control"/>, or null when it has none.</summary>
    public string? KeyName(in RetailQualifiedControl control) => Session is { } session ? Names.NameOf(control, session.Live) : null;

    private RetailKeyNames Names => _names ??= new RetailKeyNames(Manager.Services.Strings, Manager.Services.KeyNames, (key, text) => Manager.LogOnce(key, LogSeverity.Warning, text), Manager.Services.ExeText);

    /// <summary>
    /// <c>UIOption_ActionKeyMap::Refresh</c> (0x00487640): each key button with a key shows its name (<c>ID_ActionKeyMap_ButtonLabel</c>) and the existing-binding tooltip; the others are
    /// empty with the new-binding tooltip. A key with no name is skipped.
    /// </summary>
    public void Refresh(UiOptionActionKeyMap row)
    {
        ArgumentNullException.ThrowIfNull(row);
        var button = 0;
        foreach (var key in row.Current)
        {
            if (button >= row.KeyButtons.Count)
            {
                break;
            }

            if (KeyName(key) is not { } name)
            {
                continue;
            }

            var label = Text("ID_ActionKeyMap_ButtonLabel", ("LABEL", name)) ?? name;
            row.KeyButtons[button].SetText(label);
            row.KeyButtons[button].SetTooltip(Text("ID_ActionKeyMap_TT_ExistingBinding", ("VALUE", label)) is { } tip ? UiStringRef.FromPlainText(tip) : null);
            button++;
        }

        for (; button < row.KeyButtons.Count; button++)
        {
            row.KeyButtons[button].SetText(string.Empty);
            row.KeyButtons[button].SetTooltip(Reference("ID_ActionKeyMap_TT_NewBinding"));
        }

        row.ClearButton?.SetState(row.Current.Count == 0 ? UiStateIds.Ghosted : UiStateIds.Normal);
    }

    // ---------------------------------------------------------------- binding

    /// <summary>
    /// <c>UIOption_ActionKeyMap::InitiateBinding</c> (0x00489D00): remembers the slot, opens the wait dialog (<c>OpenMapWarnDialog</c> 0x00488D30: type 2, queue 0x10000001, modal,
    /// <c>ID_ActionKeyMap_MapInstructions</c>) and takes every key as the input manager's key-hit handler. Ignored while a dialog of the queue is open.
    /// </summary>
    public bool BeginBinding(UiOptionActionKeyMap row, int slot)
    {
        ArgumentNullException.ThrowIfNull(row);
        EnsureBuilt();
        if (Manager.Dialogs.IsDialogOpen(DialogQueue) || Session is null)
        {
            return false;
        }

        var data = Dialog(UiDialogType.Wait, "ID_ActionKeyMap_MapInstructions", ("ACTION", row.Text));
        if (data is null)
        {
            return false;
        }

        _bindingRow = row;
        _bindingSlot = slot;
        _waitDialog = Manager.Dialogs.MakeCallbackDialog(data, _ =>
        {
            _waitDialog = 0;
            if (ReferenceEquals(Manager.Input.KeyHitHandler, this))
            {
                Manager.Input.KeyHitHandler = null; // closed by someone else: the wait ends
                _bindingRow = null;
            }
        });
        if (_waitDialog == 0)
        {
            _bindingRow = null;
            return false;
        }

        Manager.Input.KeyHitHandler = this;
        return true;
    }

    /// <inheritdoc/>
    public bool KeyHit(RetailControl control, uint metaMode, uint activation)
    {
        if (_bindingRow is not { } row || Session is not { } session)
        {
            Manager.Input.KeyHitHandler = null;
            return false;
        }

        var verdict = KeyboardConfigRules.KeyHit(session.Live, session.Actions, row.ActionMapId, row.Current, control, metaMode, activation, skipConfirmation: false, IsLifestoneKey);
        if (!verdict.EndsWait)
        {
            return true;
        }

        var slot = _bindingSlot;
        EndWait();
        switch (verdict.Kind)
        {
            case KeyHitKind.Bind:
                SetBinding(row, verdict.Control, slot);
                return true;
            case KeyHitKind.Overwrite:
                AskOverwrite(row, verdict, slot);
                return true;
            case KeyHitKind.CantOverwrite:
                if (Dialog(UiDialogType.Message, "ID_ActionKeyMap_NonUserBindableBinding", ("KEY", KeyName(verdict.Control) ?? string.Empty)) is { } message)
                {
                    Manager.Dialogs.MakeDialog(message);
                }

                return (session.Glitches & UiRetailGlitches.KeymapRefusalRelease) == 0; // retail answers false and the release goes on to the input maps (D-S03-5)
            default:
                return true; // Cancel (Escape) and NoChange
        }
    }

    private bool IsLifestoneKey(RetailQualifiedControl control)
    {
        foreach (var binding in Session?.Extras ?? [])
        {
            if (new RetailQualifiedControl(binding.Control, binding.MetaMode, binding.Activation).IsConflicting(control))
            {
                return true;
            }
        }

        return false;
    }

    private void EndWait()
    {
        if (ReferenceEquals(Manager.Input.KeyHitHandler, this))
        {
            Manager.Input.KeyHitHandler = null;
        }

        _bindingRow = null;
        _bindingSlot = -1;
        if (_waitDialog != 0)
        {
            var context = _waitDialog;
            _waitDialog = 0;
            Manager.Dialogs.CloseDialog(context);
        }
    }

    private void AskOverwrite(UiOptionActionKeyMap row, KeyHitVerdict verdict, int slot)
    {
        UiDialogData? data;
        var key = KeyName(verdict.Control) ?? string.Empty;
        if (verdict.Conflicts.Count == 1)
        {
            data = Dialog(UiDialogType.Confirmation, "ID_ActionKeyMap_OverwriteExistingBinding", ("KEY", key), ("ACTION", ActionName(verdict.Conflicts[0].InputMapId, verdict.Conflicts[0].ActionId)));
        }
        else
        {
            var lines = new System.Text.StringBuilder();
            foreach (var conflict in verdict.Conflicts)
            {
                lines.Append(Text("ID_ActionKeyMap_Binding", ("ACTION", ActionName(conflict.InputMapId, conflict.ActionId)), ("KEY", KeyName(conflict.Control) ?? string.Empty))).Append('\n');
            }

            data = Dialog(UiDialogType.Confirmation, "ID_ActionKeyMap_OverwriteExistingBindings", ("KEY", key), ("BINDINGS", lines.ToString()));
        }

        if (data is not null)
        {
            Manager.Dialogs.MakeCallbackDialog(data, answer =>
            {
                if (answer.ConfirmationResponse == true && !row.IsDeleted)
                {
                    SetBinding(row, verdict.Control, slot);
                }
            });
        }
    }

    private string ActionName(uint inputMapId, uint actionId) =>
        Session is { } session && session.Actions.TryGetAction(inputMapId, actionId, out var action) && Manager.Services.Strings is { } strings
            && strings.TryGetString(new UiStringRef(action.NameStringId, session.Actions.StringTableId), out var name) ? name : $"0x{actionId:X8}";

    /// <summary>The row's <c>SetBinding</c>, published, then the rows holding the control refreshed from the live map (<c>RecvNotice_RefreshActionKeyMapping</c> 0x004888A0).</summary>
    public void SetBinding(UiOptionActionKeyMap row, in RetailQualifiedControl control, int slot)
    {
        ArgumentNullException.ThrowIfNull(row);
        EnsureBuilt();
        if (Session is not { } session || KeyName(control) is null)
        {
            return;
        }

        KeyboardConfigRules.SetBinding(session.Live, row.ActionMapId, row.ActionId, row.Current, control, slot, row.KeyButtons.Count);
        session.Publish();
        Refresh(row);
        OnOptionChanged();
        RefreshRowsHolding(control, row);
    }

    /// <summary><c>UIOption_ActionKeyMap::EraseBinding</c>: the key goes to the placeholder action; the rows holding it refresh. Ignored while a dialog of the queue is open.</summary>
    public void Erase(UiOptionActionKeyMap row, int slot)
    {
        ArgumentNullException.ThrowIfNull(row);
        EnsureBuilt();
        if (Manager.Dialogs.IsDialogOpen(DialogQueue) || Session is not { } session || slot < 0 || slot >= row.Current.Count || row.KeyButtons[slot].Ghosted)
        {
            return;
        }

        var key = row.Current[slot];
        KeyboardConfigRules.EraseBinding(session.Live, row.ActionMapId, row.Current, slot);
        session.Publish();
        RefreshRowsHolding(key, null);
        OnOptionChanged();
    }

    /// <summary><c>UIOption_ActionKeyMap::ClearAllBindings</c> (0x00488200): every key erased (reached only by a clear button, which the end-of-retail layout lacks).</summary>
    public void ClearAll(UiOptionActionKeyMap row)
    {
        ArgumentNullException.ThrowIfNull(row);
        EnsureBuilt();
        while (row.Current.Count > 0 && Session is not null)
        {
            var before = row.Current.Count;
            Erase(row, 0);
            if (row.Current.Count == before)
            {
                break;
            }
        }
    }

    private void RefreshRowsHolding(in RetailQualifiedControl control, UiOptionActionKeyMap? except)
    {
        if (Session is not { } session)
        {
            return;
        }

        foreach (var other in _rows)
        {
            if (ReferenceEquals(other, except))
            {
                continue;
            }

            var holds = false;
            foreach (var key in other.Current)
            {
                holds |= key.IsExactlyEqual(control);
            }

            if (holds)
            {
                other.Current.Clear();
                other.Current.AddRange(session.Live.FindKeysForAction(other.ActionId, other.ActionMapId));
                Refresh(other);
            }
        }
    }

    // ---------------------------------------------------------------- the page's buttons

    /// <inheritdoc/>
    protected internal override UiListenResult ListenToElementMessage(in UiElementMessage message)
    {
        if (message.MessageId == UiMessageIds.ButtonClick && message.Element is UiButton button && !Manager.Dialogs.IsDialogOpen(DialogQueue))
        {
            if (ReferenceEquals(button, LoadButton))
            {
                OpenLoadDialog();
                return UiListenResult.Handled;
            }

            if (ReferenceEquals(button, SaveButton))
            {
                OpenSaveDialog();
                return UiListenResult.Handled;
            }

            if (ReferenceEquals(button, DefaultsButton))
            {
                RestoreDefaultValues();
                return UiListenResult.Handled;
            }

            if (ReferenceEquals(button, RevertButton))
            {
                RestoreSavedValues();
                return UiListenResult.Handled;
            }

        }

        // OK and Cancel answer the click (message 0x19 with the left button), which comes before the button's own click message, whose click action then closes the window.
        if (message.MessageId == UiMessageIds.Click && message.Param1 == UiMouseActions.Left && message.Element is UiButton clicked && !clicked.Ghosted
            && !Manager.Dialogs.IsDialogOpen(DialogQueue))
        {
            if (ReferenceEquals(clicked, OkButton))
            {
                Ok();
                return UiListenResult.Handled;
            }

            if (ReferenceEquals(clicked, CancelButton))
            {
                RestoreSavedValues();
                return UiListenResult.Handled;
            }
        }

        return base.ListenToElementMessage(message);
    }

    /// <summary>OK: when a row changed, the live map is saved to the current file (<c>SaveKeymap</c> without asking), then every row's saved keys are its current ones.</summary>
    public void Ok()
    {
        EnsureBuilt();
        if (AnyChanged && Session?.CurrentFileName is { } name)
        {
            SaveKeymap(name, confirm: false);
        }

        SaveCurrentValues();
    }

    /// <summary><c>OptionPage::RestoreSavedValues</c> (0x004F3960; Revert and Cancel): every changed row back to its saved keys, in row order; published.</summary>
    public void RestoreSavedValues()
    {
        EnsureBuilt();
        if (Session is not { } session)
        {
            return;
        }

        foreach (var row in _rows)
        {
            if (row.Changed)
            {
                KeyboardConfigRules.RestoreSaved(session.Live, row.ActionMapId, row.ActionId, row.Current, row.Saved);
                Refresh(row);
            }
        }

        session.Publish();
        OnOptionChanged();
    }

    /// <summary><c>gmKeyboardUI::RestoreDefaultValues</c> (0x004DB4B0): the live map rebuilt from the defaults, then every row's keys its defaults.</summary>
    public void RestoreDefaultValues()
    {
        EnsureBuilt();
        if (Session is not { } session)
        {
            return;
        }

        session.RestoreDefaults();
        foreach (var row in _rows)
        {
            row.Current.Clear();
            row.Current.AddRange(row.Defaults);
            Refresh(row);
        }

        OnOptionChanged();
    }

    /// <summary><c>OptionPage::SaveCurrentValues</c> (0x004F38C0): every row's saved keys become its current ones.</summary>
    public void SaveCurrentValues()
    {
        foreach (var row in _rows)
        {
            row.Saved.Clear();
            row.Saved.AddRange(row.Current);
        }

        OnOptionChanged();
    }

    /// <summary><c>gmKeyboardUI::OnOptionChanged</c> (0x004DB4F0): Revert is normal while a row differs from its saved keys, else ghosted.</summary>
    public void OnOptionChanged() => RevertButton?.SetState(AnyChanged ? UiStateIds.Normal : UiStateIds.Ghosted);

    /// <summary>The current-file label (<c>UpdateKeymapFilenameLabel</c> 0x004DBF20).</summary>
    public void UpdateLabel() => FileLabel?.SetText(Session?.CurrentFileName ?? string.Empty);

    /// <summary>Load File...: the load dialog (<c>MakeLoadKeymapDialog</c> 0x004DCD40: type 7, one choice per key map file, the current file chosen).</summary>
    public void OpenLoadDialog()
    {
        EnsureBuilt();
        if (Session is not { } session || Dialog(UiDialogType.ConfirmationMenu, "ID_KeyMapLoadKeymap_Label") is not { } data)
        {
            return;
        }

        var files = session.List();
        data.Set(new UiArrayProperty(UiPropertyIds.DialogConfirmationMenuItemArray,
            [.. files.Select(static f => (UiProperty)new UiStringInfoProperty(UiPropertyIds.DialogConfirmationMenuItemText, UiStringRef.FromPlainText(f)))]));
        var current = files.ToList().FindIndex(f => string.Equals(f, session.CurrentFileName, StringComparison.OrdinalIgnoreCase));
        if (current >= 0)
        {
            data.Set(new UiIntegerProperty(UiPropertyIds.DialogConfirmationMenuChoice, current));
        }

        Manager.Dialogs.MakeCallbackDialog(data, answer =>
        {
            // HandleCloseLoadKeymapDialog (0x004DB880): a choice in range loads that file (gmClient::InitKeymap), then InitOptions.
            if (answer.MenuChoice is { } choice && choice >= 0 && choice < files.Count && !IsDeleted)
            {
                session.Load(files[choice]);
                InitOptions();
            }
        });
    }

    /// <summary>Save As...: the save dialog (<c>MakeSaveKeymapDialog</c> 0x004DD240: type 5); Done with a name saves, asking before an overwrite.</summary>
    public void OpenSaveDialog()
    {
        EnsureBuilt();
        if (Dialog(UiDialogType.ConfirmationTextInput, "ID_KeyMapSaveKeymap_Label") is not { } data)
        {
            return;
        }

        Manager.Dialogs.MakeCallbackDialog(data, answer =>
        {
            // HandleCloseSaveKeymapDialog (0x004DDDF0): Done with a non-empty text.
            if (answer.ConfirmationResponse != false && answer.TextResponse is { Length: > 0 } name && !IsDeleted)
            {
                SaveKeymap(name, confirm: true);
            }
        });
    }

    /// <summary>
    /// <c>gmKeyboardUI::SaveKeymap</c> (0x004DDC20): ".keymap" added unless the name has it; a read-only file is not overwritten (the can't-overwrite message); an existing one asks first when
    /// <paramref name="confirm"/>; otherwise the file is written, becomes the current file and the label follows.
    /// </summary>
    public void SaveKeymap(string name, bool confirm)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (Session is not { } session)
        {
            return;
        }

        // PSUtils::get_extension (0x0040CE00) compared with ".keymap" by PStringBase::operator!= (0x00426520, case-sensitive): "Mine.KEYMAP" becomes "Mine.KEYMAP.keymap".
        if (!name.EndsWith(".keymap", StringComparison.Ordinal))
        {
            name += ".keymap";
        }

        if (session.Exists(name) && session.IsReadOnly(name))
        {
            if (Dialog(UiDialogType.Message, "ID_KeyMapCantOverwriteReadOnlyKeymap_Label", ("KEYMAP", name)) is { } refused)
            {
                Manager.Dialogs.MakeDialog(refused);
            }

            return;
        }

        if (session.Exists(name) && confirm)
        {
            if (Dialog(UiDialogType.Confirmation, "ID_KeyMapOverwriteKeymap_Label", ("KEYMAP", name)) is { } ask)
            {
                Manager.Dialogs.MakeCallbackDialog(ask, answer =>
                {
                    if (answer.ConfirmationResponse == true && !IsDeleted)
                    {
                        SaveKeymap(name, confirm: false); // HandleCloseOverwriteKeymapDialog (0x004DDE30)
                    }
                });
            }

            return;
        }

        if (!session.Save(name) && Dialog(UiDialogType.Message, "ID_KeyMapCantOverwriteReadOnlyKeymap_Label", ("KEYMAP", name)) is { } failed)
        {
            Manager.Dialogs.MakeDialog(failed);
        }

        UpdateLabel();
    }

    /// <summary>Disposes <paramref name="owned"/> when the window is deleted with the shell (the Gameplay tab's buttons, which listen to the router that outlives the shell).</summary>
    public void DisposeWithShell(IDisposable owned)
    {
        ArgumentNullException.ThrowIfNull(owned);
        _owned.Add(owned);
    }

    /// <inheritdoc/>
    protected internal override void OnDeleting()
    {
        foreach (var owned in _owned)
        {
            owned.Dispose();
        }

        _owned.Clear();
        if (_windowWatch is not null)
        {
            _window?.UnregisterForElementMessages(_windowWatch);
            _windowWatch = null;
        }

        EndWait();
        Manager.UnregisterForGlobalMessage(this, UiGlobalMessageIds.MouseTurningDefaults);
        if (_frameRegistered)
        {
            Manager.UnregisterForGlobalMessage(this, UiGlobalMessageIds.Frame);
            _frameRegistered = false;
        }

        base.OnDeleting();
    }

    // ---------------------------------------------------------------- helpers

    private sealed class WindowWatch(UiKeyboardPage page) : IUiElementListener
    {
        public UiListenResult ListenToElementMessage(in UiElementMessage message)
        {
            if (message.MessageId == UiMessageIds.VisibilityChanged && ReferenceEquals(message.Element, page._window))
            {
                page.ShownChanged(page._window!.IsShown);
            }

            return UiListenResult.Default;
        }
    }

    private UiElement? Child(uint attribute) => TryGetEnumProperty(attribute, out var id) ? GetChildRecursive(id) : null;

    /// <summary>gmKeyboardUI::GetStringInfoFromInputMapID (0x004DB5E0): the token naming an input map, or null.</summary>
    public static string? InputMapToken(uint inputMapId) => inputMapId switch
    {
        4 => "ID_InputMap_MovementCommands",
        5 => "ID_InputMap_CameraControls",
        6 => "ID_InputMap_CameraAlternateControls",
        9 => "ID_InputMap_DialogBoxes",
        0xB => "ID_InputMap_DebugConsole",
        0xC => "ID_InputMap_ProfilerUI",
        0xD => "ID_InputMap_UIDebugger",
        0xE => "ID_InputMap_DebugCommands",
        0x10000002 => "ID_InputMap_Combat",
        0x10000003 => "ID_InputMap_MeleeCombat",
        0x10000004 => "ID_InputMap_MissileCombat",
        0x10000005 => "ID_InputMap_MagicCombat",
        0x10000006 => "ID_InputMap_Emotes",
        0x10000007 => "ID_InputMap_ItemSelectionCommands",
        0x10000008 => "ID_InputMap_CharacterOptionCommands",
        0x10000009 => "ID_InputMap_UICommands",
        0x1000000A => "ID_InputMap_ChatCommands",
        0x1000000C => "ID_InputMap_QuickslotCommands",
        0x1000000D => "ID_InputMap_ToggleChatEntry",
        _ => null,
    };

    private UiStringRef? Reference(string token) =>
        Manager.Services.Strings is { } strings && strings.TryReference(StringTableEnum, token, out var reference) ? reference : null;

    private string? Text(string token, params (string Name, string Value)[] variables)
    {
        if (Manager.Services.Strings is not { } strings || !strings.TryReference(StringTableEnum, token, out var reference))
        {
            return null;
        }

        var values = new UiStringVariables();
        foreach (var (name, value) in variables)
        {
            values.SetText(name, value);
        }

        return strings.TryGetString(reference, values, out var text) ? text : null;
    }

    private UiDialogData? Dialog(UiDialogType type, string token, params (string Name, string Value)[] variables)
    {
        if (Reference(token) is not { } text)
        {
            Manager.LogOnce("s03:string:" + token, LogSeverity.Error, $"TODO(s03-keyboard-strings): {token} is not in the string tables; the keyboard window's dialog is not shown");
            return null;
        }

        var data = UiDialogData.Of(type, text).WithQueue(DialogQueue).WithFlag(UiPropertyIds.DialogModal, true);
        foreach (var (name, value) in variables)
        {
            data.WithTextVariable(StringHash.Tokenize(name), value);
        }

        return data;
    }
}
