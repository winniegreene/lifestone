using System.Runtime.CompilerServices;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Panels;

// Re-expressed from gmGamePlayUI::UseTime (11.6096 0x004EB030, 11.4186 0x004EA3A0) and gmGamePlayUI::EndSession (11.6096 0x004EAE40, 11.4186 0x004EA1B0).
/// <summary>
/// The retail UI's end of a character session (docs/retail-ui.md section 21.8): one log off per world entry, refused while the body has no ground contact with retail's spew-box line. The log-off
/// key (<c>Play.EndSessionKey</c>) and the logout confirmation's Yes (<see cref="GameLogout"/>) both end here; the Action API's own <c>LogOff</c> is not gated (ACE has no such rule:
/// <c>CharacterHandler.CharacterLogOff</c> logs off whatever the body does).
/// </summary>
public static class EndSessionRules
{
    /// <summary>Retail's English literal in both functions (not a string-table string), shown as text type 26.</summary>
    public const string MidAirText = "Cannot log off while in mid-air.";

    // Retail's m_endingSession: set by the log off and kept for the rest of the screen's life. The session's phase moves only when the network session says so, so the
    // handle of the log off this rule sent stands for the flag until it completes (out of the world the Action API refuses the log off at once).
    private static readonly ConditionalWeakTable<IGameSessionView, State> States = [];

    /// <summary>True when a log off asked now would not be refused for the air: the body has ground contact (transient state Contact), or nothing is bound.</summary>
    public static bool CanEndSession(IGameSessionView session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session.Actions.Move.InContact;
    }

    /// <summary>True while a log off this rule sent is under way (a second request sends nothing).</summary>
    public static bool Ending(IGameSessionView session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return States.TryGetValue(session, out var state) && state.Last is { IsCompleted: false };
    }

    /// <summary>
    /// Asks for the log off by <paramref name="path"/> as retail's end step does: nothing while one is under way; refused with <see cref="MidAirText"/> on
    /// <paramref name="notices"/> while the body has no ground contact; otherwise <c>Actions.LogOff</c>. Returns the log off's handle, or null when nothing was sent.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="notices">The shell's notice router (the spew box), or null when no shell is up.</param>
    /// <param name="log">The log.</param>
    /// <param name="source">Who asks.</param>
    /// <param name="path">The path's name for the log ("the log-off key").</param>
    /// <param name="refused">True when the refusal for the air was given.</param>
    public static ActionHandle? EndSession(IGameSessionView session, IUiNoticeSink? notices, ILogSink log, ActionSource source, string path, out bool refused)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(log);
        refused = false;
        var state = States.GetValue(session, static _ => new State());
        if (Ending(session))
        {
            log.Info("retailui", "a log off is already under way: nothing more is sent by " + path + ", as gmGamePlayUI's m_endingSession stays set after LogOffCharacter");
            return null;
        }

        // In portal space the body is not placed, and retail's player is still in the world with the Contact it had when it teleported (PlayerMovementController.InContact).
        var move = session.Actions.Move;
        if (!move.InContact)
        {
            refused = true;
            notices?.DisplayStringInfo(UiNoticeRouter.SpewBoxTextType, UiStringRef.FromPlainText(MidAirText));
            log.Info(
                "retailui",
                "the log off by " + path + " is refused: the body has no ground contact, as gmGamePlayUI::UseTime 0x004EB030 refuses it" + (notices is null ? " (no shell: the line had nowhere to show)" : string.Empty));
            return null;
        }

        state.Last = session.Actions.LogOff(source); // the Action API runs the options' save first (IActionApi.BeforeLogOff), as every log off does
        return state.Last;
    }

    private sealed class State
    {
        public ActionHandle? Last { get; set; }
    }
}
