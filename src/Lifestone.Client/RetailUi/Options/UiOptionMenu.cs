using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Options;

/// <summary>
/// A menu option (<c>UIOption_Menu</c>, class 0x10000038, <c>Register</c> 11.6096 0x00484720; 0x00484020 to 0x00484900; docs/retail-ui.md section 21.8.1): a drop-down whose rows each carry a value (retail's
/// item attribute 0x10000025). A selection (message 7 from the menu, <c>UIOption_Menu::ListenToElementMessage</c> 0x00484160) sets current to the row's value and applies it at once; <see cref="Refresh"/>
/// selects the row of the current value, else row 0 (0x00484020), without the message.
/// </summary>
/// <remarks>
/// <para><b>Confirmation</b> (<see cref="ConfirmChange"/>, the display resolution's; <c>UIOption::SetConfirmChange</c> 0x004EFFA0, <c>UIOption_Menu::HandleDialogAndNotices</c> 0x00484230,
/// <c>ListenToGlobalMessage</c> 0x00484270): a player's change waits two frames, then asks (<see cref="UiOptionDialogs.Confirmation"/>); No or the 10-second time-out restores the saved value; either way the page
/// hears <see cref="IUiOptionPage.OnOptionChangeConfirmed"/>. While the question is open a selection only redraws. Retail counts the frames in one static shared by every menu; only one menu asks, so the
/// count is kept per menu here.</para>
/// <para><b>Notice</b>: every Apply whose source exists raises <see cref="MenuChanged"/> with the saved value as the old one (<c>UIOption_Menu::Apply</c> 0x00484510 sends
/// <c>UserPreferenceChanged_Menu(name, m_saved, m_current)</c> whether or not the value changed), so Reset, Defaults and the hide revert raise it too.</para>
/// </remarks>
public sealed class UiOptionMenu : UiMenu, IUiOption
{
    /// <summary>The element class.</summary>
    public const uint RetailClassId = 0x10000038;

    /// <summary>The row's label element (template 4).</summary>
    public const uint LabelId = 0x10000223;

    private readonly List<uint> _values = [];
    private IUiOptionSource<uint>? _source;
    private int _framesWaited = -1;
    private uint _dialog;

    /// <summary>A menu of <paramref name="init"/>.</summary>
    public UiOptionMenu(in UiElementInit init)
        : base(init)
    {
    }

    /// <summary>Registers the class (<c>UIOption_Menu::Register</c>).</summary>
    public static void Register(UiClassRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        registry.Register(RetailClassId, static (in UiElementInit init) => new UiOptionMenu(init));
    }

    /// <summary>The saved value.</summary>
    public uint Saved { get; private set; }

    /// <summary>The current value.</summary>
    public uint Current { get; private set; }

    /// <summary>The default.</summary>
    public uint Default { get; set; }

    /// <summary>The rows' values, in row order.</summary>
    public IReadOnlyList<uint> Values => _values;

    /// <summary>The source's name.</summary>
    public string Name => _source?.Name ?? string.Empty;

    /// <summary>True for a change the player must confirm (the display resolution).</summary>
    public bool ConfirmChange { get; set; }

    /// <summary>True while the confirmation is waiting or open.</summary>
    public bool DialogPending => _framesWaited >= 0 || _dialog != 0;

    /// <summary>How many confirmations were asked.</summary>
    public int Confirmations { get; private set; }

    /// <inheritdoc/>
    public UiElement Element => this;

    /// <inheritdoc/>
    public bool Changed => Saved != Current;

    /// <inheritdoc/>
    public IUiOptionPage? ChangeHandler { get; set; }

    /// <summary><c>UserPreferenceChanged_Menu</c>: the menu's name, its saved value and the value applied.</summary>
    public event Action<UiOptionMenu, uint, uint>? MenuChanged;

    /// <summary>Binds the menu to <paramref name="source"/> with <paramref name="defaultValue"/>.</summary>
    public void Bind(IUiOptionSource<uint> source, uint defaultValue)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        Default = defaultValue;
    }

    /// <summary><c>UIOption_Menu::SetEntries</c> (<c>SetUIPreference</c> 0x00484740): one text row per string, valued <paramref name="values"/> (or the indices).</summary>
    public void SetEntries(IReadOnlyList<UiStringRef> texts, IReadOnlyList<uint> values)
    {
        ArgumentNullException.ThrowIfNull(texts);
        ArgumentNullException.ThrowIfNull(values);
        for (var i = 0; i < texts.Count; i++)
        {
            if (InsertTextItem(texts[i], ItemCount) is not null)
            {
                _values.Add(i < values.Count ? values[i] : (uint)i);
            }
        }
    }

    /// <summary><c>UIOption_Menu::SetLiteralEntries</c> (0x00484900, from <c>SetUserPreference</c> 0x004845C0): the engine's literal choice strings.</summary>
    public void SetLiteralEntries(IReadOnlyList<string> texts, IReadOnlyList<uint> values)
    {
        ArgumentNullException.ThrowIfNull(texts);
        SetEntries([.. texts.Select(UiStringRef.FromLiteral)], values);
    }

    /// <summary><c>UIOption_Menu::SetLabel</c>: the row's label element shows <paramref name="text"/>.</summary>
    public void SetLabel(in UiStringRef text)
    {
        if (Parent?.GetChildRecursive(LabelId) is UiTextElement label)
        {
            label.SetStringInfo(text);
        }
    }

    /// <inheritdoc/>
    public void SaveCurrentValue()
    {
        var live = _source?.Value ?? Current;
        Saved = live;
        Current = live;
    }

    /// <inheritdoc/>
    public void RestoreSavedValue()
    {
        Current = Saved;
        Apply(false);
        Refresh();
    }

    /// <inheritdoc/>
    public void RestoreDefaultValue()
    {
        Current = Default;
        Apply(false);
        Refresh();
    }

    /// <summary>Selects the row at <paramref name="index"/> as a player would (the selection message and its Apply).</summary>
    public void Choose(int index) => ListBox?.SetSelectedItem(GetItem(index), broadcast: true);

    /// <inheritdoc/>
    public bool Apply(bool userRequested)
    {
        if (_source is null || !_source.TrySet(Current, userRequested))
        {
            return false;
        }

        MenuChanged?.Invoke(this, Saved, Current);
        if (userRequested)
        {
            // UIOption_Menu::HandleDialogAndNotices (0x00484230): a player's selection of a menu that confirms waits for the frames, the current value re-selected included (retail tests only the
            // request and the confirm flag); the page hears it now.
            if (ConfirmChange)
            {
                if (_framesWaited < 0 && _dialog == 0)
                {
                    _framesWaited = 0;
                    Manager.RegisterForGlobalMessage(this, UiGlobalMessageIds.Frame);
                }
            }

            ChangeHandler?.OnOptionChanged(this);
        }

        return true;
    }

    /// <inheritdoc/>
    public void Refresh()
    {
        var index = _values.IndexOf(Current);
        SetSelectedItem(GetItem(index < 0 ? 0 : index), broadcast: false);
    }

    /// <inheritdoc/>
    public void ReloadOption()
    {
        Current = _source?.Value ?? Current;
        Refresh();
    }

    /// <inheritdoc/>
    public void Follow(string name)
    {
        if (_source is not null && string.Equals(name, Name, StringComparison.OrdinalIgnoreCase) && !Changed && Current != _source.Value)
        {
            SaveCurrentValue();
            Refresh();
        }
    }

    /// <inheritdoc/>
    protected internal override UiListenResult ListenToElementMessage(in UiElementMessage message)
    {
        if (ReferenceEquals(message.Element, this) && message.MessageId == UiMessageIds.MenuSelection)
        {
            if (DialogPending)
            {
                Refresh(); // the dialog context is set: the selection only redraws
                return UiListenResult.Consumed;
            }

            var index = SelectedIndex;
            if (index >= 0 && index < _values.Count)
            {
                Current = _values[index];
                Apply(true);
            }

            return UiListenResult.Handled;
        }

        return base.ListenToElementMessage(message);
    }

    /// <inheritdoc/>
    protected internal override void ListenToGlobalMessage(uint messageId, int data)
    {
        base.ListenToGlobalMessage(messageId, data);
        if (messageId != UiGlobalMessageIds.Frame || _framesWaited < 0)
        {
            return;
        }

        if (++_framesWaited < 2)
        {
            return;
        }

        _framesWaited = -1;
        Manager.UnregisterForGlobalMessage(this, UiGlobalMessageIds.Frame);
        if (UiOptionDialogs.Confirmation(Manager) is not { } data2)
        {
            return; // logged once; the change stays, as there is nobody to ask
        }

        Confirmations++;
        _dialog = Manager.Dialogs.MakeCallbackDialog(data2, answer =>
        {
            _dialog = 0;
            var confirmed = answer.ConfirmationResponse == true;
            if (!confirmed)
            {
                RestoreSavedValue();
            }

            ChangeHandler?.OnOptionChangeConfirmed(this, confirmed);
        });
    }
}
