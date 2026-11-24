using Lifestone.Client.Preferences;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Dialogs;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Options;

/// <summary>
/// One option of an option page (retail's <c>UIOption</c>, 11.6096 0x004EFF00 to 0x004F0820; docs/retail-ui.md section 21.8.1): a value saved, current and default, shown by an element. A player's change
/// applies at once (<see cref="Apply"/> with <c>userRequested</c>); the page's Apply saves it (<see cref="SaveCurrentValue"/>), Reset restores it, Defaults sets the default.
/// </summary>
public interface IUiOption
{
    /// <summary>The element that shows the option.</summary>
    UiElement Element { get; }

    /// <summary><c>UIOption::Changed</c>: the current value differs from the saved one.</summary>
    bool Changed { get; }

    /// <summary>The page told of changes (<c>UIOption::SetChangeHandler</c>; <c>OptionPage::RegisterOption</c> 0x004F3AF0 sets it).</summary>
    IUiOptionPage? ChangeHandler { get; set; }

    /// <summary><c>SaveCurrentValue</c> (e.g. <c>UIOption_Slider::SaveCurrentValue</c> 0x004859E0): current = saved = the live value. No redraw.</summary>
    void SaveCurrentValue();

    /// <summary><c>RestoreSavedValue</c>: current = saved, <c>Apply(false)</c>, <see cref="Refresh"/>.</summary>
    void RestoreSavedValue();

    /// <summary><c>RestoreDefaultValue</c>: current = default, <c>Apply(false)</c>, <see cref="Refresh"/>.</summary>
    void RestoreDefaultValue();

    /// <summary><c>Apply</c>: the current value into its source (so what reads it follows at once), then the dialog and the page's notice when the player asked. True when the source exists.</summary>
    bool Apply(bool userRequested);

    /// <summary><c>Refresh</c>: the element shows the current value.</summary>
    void Refresh();

    /// <summary><c>RecvNotice_ReloadOptions</c> (e.g. <c>UIOption_Slider::RecvNotice_ReloadOptions</c> 0x00485A00): current = the live value and <see cref="Refresh"/>; saved untouched.</summary>
    void ReloadOption();

    /// <summary>An outside change of the source <paramref name="name"/> (a Lifestone addition): an option that binds it and is not being edited takes the live value and redraws.</summary>
    void Follow(string name);
}

/// <summary>The page an option tells of its changes (retail's <c>IOptionChangeHandler</c>, which <c>PlayerOptionPage</c> implements).</summary>
public interface IUiOptionPage
{
    /// <summary><c>PlayerOptionPage::OnOptionChanged</c> (0x004F3430): <paramref name="option"/> changed (null: the page's buttons only).</summary>
    void OnOptionChanged(IUiOption? option);

    /// <summary><c>PlayerOptionPage::OnOptionChangeConfirmed</c> (0x004F34B0): the confirmation of <paramref name="option"/>'s change was answered.</summary>
    void OnOptionChangeConfirmed(IUiOption option, bool confirmed);
}

/// <summary>Where an option's value lives (S02 binds the client preferences; S06 binds the gameplay and chat-window options with its own sources).</summary>
public interface IUiOptionSource<T>
{
    /// <summary>The source's name (a preference's, an option's).</summary>
    string Name { get; }

    /// <summary>The live value (<c>UIOption::GetValue</c>).</summary>
    T Value { get; }

    /// <summary>Writes <paramref name="value"/> (<c>UIPreferences::ModifyPreference</c>); true when the source exists, whether or not the value changed (retail's return).</summary>
    bool TrySet(T value, bool userRequested);
}

/// <summary>A client preference as an option's source.</summary>
public sealed class PreferenceSource<T>(UserPreferences prefs, string name) : IUiOptionSource<T>
{
    /// <inheritdoc/>
    public string Name { get; } = name;

    /// <inheritdoc/>
    public T Value => (T)prefs.Get(Name);

    /// <inheritdoc/>
    public bool TrySet(T value, bool userRequested)
    {
        if (!prefs.Exists(Name))
        {
            return false;
        }

        prefs.Set(Name, value!, userRequested);
        return true;
    }
}

/// <summary>The dialogs of the option widgets and pages (<c>UIOption::HandleDialog</c> 0x004F05D0; <c>gmConfigUI::RecvNotice_UserPreferenceChanged_Menu</c> 0x0049EE20).</summary>
public static class UiOptionDialogs
{
    /// <summary><c>DIALOG_CONFIRM_TIME</c> (acclient.c:40233): how long the confirmation waits, in seconds, before it counts as No.</summary>
    public const float ConfirmSeconds = 10f;

    /// <summary>
    /// The change confirmation: type 1 (yes or no), queue 1, the text <c>ID_Option_ConfirmChange</c> of table 0x10000004, <see cref="ConfirmSeconds"/>, modal. Null (logged once) when the string is missing.
    /// </summary>
    public static UiDialogData? Confirmation(UiElementManager manager)
    {
        ArgumentNullException.ThrowIfNull(manager);
        if (!TryText(manager, "ID_Option_ConfirmChange", out var text))
        {
            return null;
        }

        return UiDialogData.Of(UiDialogType.Confirmation, text).WithQueue(DialogFactory.ImmediateQueue).WithDuration(ConfirmSeconds).WithFlag(UiPropertyIds.DialogModal, true);
    }

    /// <summary>The high-resolution texture message: type 3 (OK), queue 1, the text <c>ID_Option_HighResChange</c> of table 0x10000004; not modal, no duration. Null (logged once) when the string is missing.</summary>
    public static UiDialogData? HighResChange(UiElementManager manager)
    {
        ArgumentNullException.ThrowIfNull(manager);
        return TryText(manager, "ID_Option_HighResChange", out var text) ? UiDialogData.Of(UiDialogType.Message, text).WithQueue(DialogFactory.ImmediateQueue) : null;
    }

    /// <summary>A token of table 0x10000003 (the option labels) as a string reference; false, logged once, when the string is not in the dats.</summary>
    public static bool TryLabel(UiElementManager manager, string token, out UiStringRef text)
    {
        ArgumentNullException.ThrowIfNull(manager);
        text = default;
        return token.Length != 0 && TryResolve(manager, PreferenceTable.StringTableEnum, token, "PlayerOptionPage", out text);
    }

    /// <summary>
    /// A token of the table <paramref name="tableEnum"/> names, as a string reference, only when the string is there (<see cref="IUiStringSource.Exists"/>);
    /// otherwise false and a named error logged once, so a wrong token never draws retail's error text silently.
    /// </summary>
    public static bool TryResolve(UiElementManager manager, uint tableEnum, string token, string caller, out UiStringRef text)
    {
        ArgumentNullException.ThrowIfNull(manager);
        text = default;
        if (manager.Services.Strings is not { } strings)
        {
            manager.LogOnce("option-strings:none", Diagnostics.LogSeverity.Error, $"{caller}: no string source; the option texts are not drawn (TODO(config-option-strings))");
            return false;
        }

        if (strings.TryReference(tableEnum, token, out var reference) && strings.Exists(reference))
        {
            text = reference;
            return true;
        }

        manager.LogOnce($"option-strings:{tableEnum:X8}:{token}", Diagnostics.LogSeverity.Error, $"{caller}: {token} is not in string table 0x{tableEnum:X8}; it is not drawn (TODO(config-option-strings))");
        return false;
    }

    private static bool TryText(UiElementManager manager, string token, out UiStringRef text) => TryResolve(manager, PreferenceTable.DialogTableEnum, token, "UIOption::HandleDialog", out text);
}
