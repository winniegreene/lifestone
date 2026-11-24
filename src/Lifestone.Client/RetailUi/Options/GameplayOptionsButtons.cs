using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Dialogs;
using Lifestone.Client.RetailUi.Input;
using Lifestone.Client.RetailUi.Options.Keyboard;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Options;

/// <summary>
/// The options page's Gameplay tab buttons slice S03 owns (<c>gmGameplayOptionsUI::ListenToElementMessage</c>, 11.6096 0x0049E390; docs/retail-ui.md section 21.8.2; closes
/// <c>TODO(g6-options-buttons)</c>):
/// <list type="bullet">
/// <item><b>Configure Keyboard</b> (0x10000204) fires its click action 0x1000001F, which toggles the keyboard window 0x100004A8 (<c>UIElementManager::DoVisibilityToggleAction</c>); nothing here.</item>
/// <item><b>Use Mouse Turning Settings</b> (0x100005CC) broadcasts global message 0xC; the zoom rows' half (<c>UIOption_ActionKeyMap::SetMouseTurningDefaults</c> 0x00488A20: Zoom Camera In and
/// Out take the wheel, with no question asked) runs here on the live map, so it works before the window was ever opened, and prints each row's line from the exe in chat type 7. The Config tab's half
/// (<c>gmConfigUI::SetMouseTurningDefaults</c> 0x0049EB70) is slice S02's listener of the same message.</item>
/// <item><b>In-Game Help Files</b> (0x10000205) fires action 0x7B, as F1 does; retail opens the Keystone help viewer (<c>KeyStone::OpenHelp</c> 0x00557C50), which does nothing without the
/// Keystone plugin (the user's install has none). Lifestone answers with <see cref="RetailHelp"/>'s placeholder message, as character creation does.</item>
/// <item><b>Urgent Assistance</b> (0x10000206) and <b>Report Abuse</b> (0x10000207) open Turbine's support web page in retail (<c>ShellExecute</c>), a site that is gone. Lifestone's addition:
/// they open the in-game support pages instead, Urgent Assistance page 14 and Report Abuse page 1 (<see cref="SupportPageRules"/>), through the panel host's toggle.</item>
/// </list>
/// The exits (0x10000203, 0x10000617) stay <see cref="GameOptionsPanel"/>'s.
/// </summary>
public sealed class GameplayOptionsButtons : IUiElementListener, IInputActionSink, IDisposable
{
    /// <summary>The Gameplay tab page.</summary>
    public const uint GameplayPageId = 0x10000212;

    /// <summary>Configure Keyboard.</summary>
    public const uint ConfigureKeyboardId = 0x10000204;

    /// <summary>Use Mouse Turning Settings.</summary>
    public const uint MouseTurningId = 0x100005CC;

    /// <summary>In-Game Help Files.</summary>
    public const uint HelpFilesId = 0x10000205;

    /// <summary>Urgent Assistance.</summary>
    public const uint UrgentAssistanceId = 0x10000206;

    /// <summary>Report Abuse.</summary>
    public const uint ReportAbuseId = 0x10000207;

    /// <summary>"Open Help" (map 0x10000009, F1), the help button's click action.</summary>
    public const uint OpenHelpAction = 0x7B;

    /// <summary>The chat text type of the mouse-turning lines (<c>ClientSystem::AddTextToScroll</c> with 7).</summary>
    public const int MouseTurningTextType = 7;

    private readonly UiLoginContext _context;
    private readonly UiElement _page;
    private readonly RetailHelp _help;
    private readonly Func<uint, bool>? _openPage;

    /// <summary>The buttons of <paramref name="page"/> (the Gameplay tab 0x10000212); <paramref name="openPage"/> asks for a panel page by its id (the panel host's toggle) and says whether it was answered.</summary>
    public GameplayOptionsButtons(UiLoginContext context, UiElement page, Func<uint, bool>? openPage = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(page);
        _context = context;
        _page = page;
        _openPage = openPage;
        _help = new RetailHelp(context.Manager);
        foreach (var id in new[] { MouseTurningId, UrgentAssistanceId, ReportAbuseId })
        {
            page.GetChildRecursive(id)?.RegisterForElementMessages(this);
        }

        context.Manager.Input.AddActionHandler(this);
        if (context.Manager.Services.ExeText is { } exeText)
        {
            _ = Task.Run(() => exeText()); // the exe's lines are read once, off the game thread, before the button is pressed
        }
    }

    /// <summary>Stops hearing the router and the buttons: the router outlives the shell (the keyboard window disposes this when the shell's root is deleted).</summary>
    public void Dispose()
    {
        _context.Manager.Input.RemoveActionHandler(this);
        foreach (var id in new[] { MouseTurningId, UrgentAssistanceId, ReportAbuseId })
        {
            _page.GetChildRecursive(id)?.UnregisterForElementMessages(this);
        }
    }

    /// <summary>How many times the mouse-turning button ran.</summary>
    public int MouseTurningPresses { get; private set; }

    /// <summary>How many times help opened (the button or F1).</summary>
    public int HelpRequests { get; private set; }

    /// <summary>How many times a support button was pressed.</summary>
    public int SupportRequests { get; private set; }

    /// <summary>The support page the last support button asked for (<see cref="SupportPageRules.AssistancePage"/> or <see cref="SupportPageRules.AbusePage"/>), or 0 when the host did not answer.</summary>
    public uint LastSupportPage { get; private set; }

    /// <summary>The chat lines the last mouse-turning press printed.</summary>
    public IReadOnlyList<string> LastMouseTurningLines { get; private set; } = [];

    /// <inheritdoc/>
    public UiListenResult ListenToElementMessage(in UiElementMessage message)
    {
        if (message.MessageId != UiMessageIds.ButtonClick)
        {
            return UiListenResult.Default;
        }

        switch (message.ElementId)
        {
            case MouseTurningId:
                UseMouseTurningSettings();
                return UiListenResult.Handled;
            case UrgentAssistanceId:
                OpenSupport(SupportPageRules.AssistancePage, "Urgent Assistance");
                return UiListenResult.Handled;
            case ReportAbuseId:
                OpenSupport(SupportPageRules.AbusePage, "Report Abuse");
                return UiListenResult.Handled;
            default:
                return UiListenResult.Default;
        }
    }

    /// <inheritdoc/>
    public bool OnInputAction(uint inputMapId, uint actionId, RetailActivation activation)
    {
        if (_page.IsDeleted)
        {
            _context.Manager.Input.RemoveActionHandler(this); // the shell is gone: this handler outlives it otherwise
            return false;
        }

        if (actionId != OpenHelpAction || !activation.Start)
        {
            return false;
        }

        OpenHelp();
        return true;
    }

    /// <summary>Use Mouse Turning Settings: the zoom rows take the wheel on the live map, published; global message 0xC; one chat line per row.</summary>
    public void UseMouseTurningSettings()
    {
        MouseTurningPresses++;
        var manager = _context.Manager;
        if (manager.Services.KeyMaps is not { } session)
        {
            manager.LogOnce("s03:no-keymap-session", LogSeverity.Error, "TODO(s03-keymap-session): no key map on this host (UiServices.KeyMaps), so Use Mouse Turning Settings binds nothing");
            manager.BroadcastGlobalMessage(UiGlobalMessageIds.MouseTurningDefaults, 0);
            return;
        }

        var bound = KeyboardConfigRules.MouseTurningDefaults(session.Live, session.Actions);
        session.Publish();
        manager.BroadcastGlobalMessage(UiGlobalMessageIds.MouseTurningDefaults, 0);

        // Retail prints its row's fixed line after each row's key hit, whatever the key hit did. The lines are literals of acclient.exe, read from the user's exe (RetailExeText).
        var text = manager.Services.ExeText?.Invoke();
        var lines = new List<string>();
        foreach (var (action, control) in bound)
        {
            var address = action == KeyboardConfigRules.ZoomInAction ? RetailExeText.MouseTurningZoomInLine : RetailExeText.MouseTurningZoomOutLine;
            var line = text?.Line(address);
            if (line is null)
            {
                manager.LogOnce("s03:mouse-turning-lines", LogSeverity.Warning,
                    $"TODO(s03-mouse-turning-lines): retail's mouse-turning chat lines are read from acclient.exe (UIOption_ActionKeyMap::SetMouseTurningDefaults 0x00488A20), which gave none ({text?.Problem ?? "no exe beside the dats"}); Lifestone prints a placeholder line");
                var names = new RetailKeyNames(manager.Services.Strings, manager.Services.KeyNames, (key, message) => manager.LogOnce(key, LogSeverity.Warning, message), manager.Services.ExeText);
                line = $"Action 0x{action:X} is bound to {names.NameOf(control, session.Live) ?? control.ToString()} (Lifestone's placeholder line).";
            }

            lines.Add(line);
            _context.Notices?.DisplayStringInfo(MouseTurningTextType, UiStringRef.FromPlainText(line));
        }

        LastMouseTurningLines = lines;
    }

    /// <summary>In-Game Help Files and action 0x7B with no map registrant to take it: retail's help, <see cref="RetailHelp"/>'s placeholder message.</summary>
    public void OpenHelp()
    {
        HelpRequests++;
        _help.Open();
    }

    // gmGameplayOptionsUI::ListenToElementMessage (11.6096 0x0049E390) ShellExecutes Turbine's support web page, which is gone; Lifestone opens the in-game support page instead (its addition).
    private void OpenSupport(uint panelId, string button)
    {
        SupportRequests++;
        LastSupportPage = 0;
        var log = _context.Manager.Services.Log;
        if (_openPage?.Invoke(panelId) != true)
        {
            _context.Manager.LogOnce($"s03:support-page-{panelId}", LogSeverity.Error,
                $"TODO(s03-support-page): {button} opens the support page {panelId}, which the shell's panel host did not answer (no host, or the layout lacks the page or its toggle action); the button does nothing");
            return;
        }

        LastSupportPage = panelId;
        log.Info("options", $"{button} asked the panel host for the support page {panelId} (Lifestone's addition: retail opened Turbine's support web page)");
    }
}
