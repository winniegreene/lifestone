using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.RetailUi.Input;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Play;

// 11.4186 addresses. Cited at 11.6096 in the comments below because this file was re-expressed against the 11.6096 symbol-table pin; the same
// functions in 11.4186 (the decompile symbols) are at: gmGamePlayUI::HandleKeyPress 0x004E9DF0, ::MakeLogoutConfirmationDialog 0x004EB6A0.
/// <summary>
/// Retail's log-off key (m2-plan G6 W11): <c>gmDefaultMap</c> (KEYMAP <c>gmDefault</c>, MasterInputMap 0x14000000) binds the action
/// "End Character Session" (action 0x10000026 of input map 0x10000009, the map that holds Escape's action 0x27) to Shift+Escape. In the world the action calls
/// <see cref="IActionApi.LogOff"/> and nothing else: the Action API prints "Logging off...", sends F653 and publishes <c>LogOffRequested</c>, and the portal
/// space bridge plays retail's log-off transition. Out of the world it does nothing.
/// </summary>
/// <remarks>
/// <para><b>Retail-exact, no confirmation</b> (closes <c>TODO(g6-logoff-confirm)</c>): <c>gmGamePlayUI::HandleKeyPress</c> (11.6096 0x004EAA80) sets the request, the confirmation and the end together for this action, so the key
/// logs off at once; the confirmation (<c>ID_Client_EndCharacterSessionConfirm</c>, <c>MakeLogoutConfirmationDialog</c> 0x004EC330) belongs to the notice path, which the options panel's "Exit to Character Selection" button
/// takes (<c>GameLogout</c>, docs/retail-ui.md section 21.8). Both end in <see cref="EndSessionRules"/>, retail's end step (<c>gmGamePlayUI::UseTime</c> 0x004EB030, <c>EndSession</c> 0x004EAE40): a press
/// while the body has no ground contact is refused with the spew-box line "Cannot log off while in mid-air.", and a press while a log off is under way sends nothing. A press while the logout
/// confirmation is open sends nothing either: <c>RecvNotice_EndCharacterSession</c> (0x004ECB30) opens it with the end requested and not confirmed, so the next <c>UseTime</c> sets <c>m_endingSession</c>
/// without ending, and the key's request is skipped until the question's close (<c>RecvNotice_CloseDialog</c> 0x004EB180) clears the flag; the question's Yes then logs off. Closing the window still quits.</para>
/// <para>Register it on the retail UI's router: <c>router.RegisterInputMap(EndSessionKey.InputMap, key, priority)</c>, and add it as an action handler too: the shell's world keys
/// (<see cref="RetailUi.Panels.GameWorldKeys"/>) register the same map at 1000 for Escape, use, examine and the rest of <c>ClientUISystem::OnAction</c>, so they are the binding's registrant and
/// pass this action on to the handlers. Game thread only.</para>
/// </remarks>
public sealed class EndSessionKey : IInputActionSink
{
    /// <summary>The input map of the gameplay actions (<c>gmDefaultMap</c>'s map that holds Escape, action 0x27).</summary>
    public const uint InputMap = 0x10000009;

    /// <summary>"End Character Session", bound to Shift+Escape in <c>gmDefaultMap</c>.</summary>
    public const uint Action = 0x10000026;

    private readonly IGameSessionView _session;
    private readonly ILogSink _log;
    private readonly Func<IUiNoticeSink?>? _notices;
    private readonly Func<bool>? _questionOpen;

    /// <summary>
    /// The key's handler for <paramref name="session"/>; <paramref name="notices"/> gives the shell's notice router for the mid-air line (null: no shell), and <paramref name="questionOpen"/>
    /// says whether the shell's logout confirmation is open (null: no shell, never open).
    /// </summary>
    public EndSessionKey(IGameSessionView session, ILogSink log, Func<IUiNoticeSink?>? notices = null, Func<bool>? questionOpen = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(log);
        _session = session;
        _log = log;
        _notices = notices;
        _questionOpen = questionOpen;
    }

    /// <summary>Presses of the key in the world, refused and held ones included.</summary>
    public int Requests { get; private set; }

    /// <summary>Presses that sent a log off (each one changed <see cref="Last"/>).</summary>
    public int Sent { get; private set; }

    /// <summary>Presses that sent nothing because the logout confirmation was open.</summary>
    public int HeldByQuestion { get; private set; }

    /// <summary>Presses refused because the body had no ground contact.</summary>
    public int Refused { get; private set; }

    /// <summary>The handle of the last log off the key asked for, or null.</summary>
    public ActionHandle? Last { get; private set; }

    /// <inheritdoc/>
    public bool OnInputAction(uint inputMapId, uint actionId, RetailActivation activation)
    {
        if (inputMapId != InputMap || actionId != Action)
        {
            return false;
        }

        if (_session.State.Phase != Lifestone.Net.Session.SessionPhase.InWorld)
        {
            return false; // no character in the world (the login screens): the key is not ours
        }

        if (!activation.Start)
        {
            return true; // the key's release
        }

        Requests++;
        if (_questionOpen?.Invoke() == true)
        {
            HeldByQuestion++;
            _log.Info("play", "the log-off key sends nothing while the logout confirmation is open: retail's open question holds m_endingSession until it closes (gmGamePlayUI::UseTime 0x004EB030); its Yes logs off");
            return true;
        }

        var sent = EndSessionRules.EndSession(_session, _notices?.Invoke(), _log, ActionSource.Client, "the log-off key", out var refused);
        if (refused)
        {
            Refused++;
        }

        if (sent is not null)
        {
            Last = sent;
            Sent++;
            _log.Info("play", "the log-off key (Shift+Escape, End Character Session) logs off without asking, as gmGamePlayUI::HandleKeyPress (0x004EAA80) does");
        }

        return true;
    }
}
