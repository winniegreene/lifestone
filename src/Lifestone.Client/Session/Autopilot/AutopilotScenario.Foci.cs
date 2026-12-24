using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// A lost starter focus (docs/autopilot-rules.md, "A lost focus is replaced"; docs/session.md, "The foci audit"): the foci of her role's starter pack leave it only by something major (a death's drop, a sale), and without one ACE casts
/// its school on the account's full formula (<c>Player.HasFoci</c>, Player_Spells.cs:458-488 @95ef426d). The audit or the fight's counted check that finds one missing calls a trip home at once (under fire, the urgent recall),
/// and the trip's foci step buys it back (<see cref="FociPlan"/>). The trip's end checks the pack: a focus still missing is set aside for one buff cycle (<see cref="SetAsideNow"/>), she plays on the full formula, which
/// every plan reads from the pack as held, and the replacement is tried again after the cycle.
/// </summary>
public sealed partial class AutopilotScenario
{
    /// <summary>The set-aside key of the replacement of a lost starter focus.</summary>
    internal const string FocusReplaceKey = "focus:replace";

    private bool _focusTrip; // the trip in hand was called for a lost starter focus: its end checks the pack

    /// <summary>The climber's starter foci the pack lacks now, by name and school; empty for any other character, for a pack not read, or with every one held.</summary>
    private List<(string Focus, string School)> StarterFociLost(GameState state) =>
        state.Policy.StarterFoci && AccountFormula.FociHeld(state, _fociScratch) is { } held ? AccountFormula.StarterFociLost(state.Policy.Role, held) : [];

    /// <summary>The lost foci in a log's words: <c>Foci of Strife (War Magic)</c>.</summary>
    private static string FociWords(List<(string Focus, string School)> lost) => string.Join(", ", lost.Select(l => $"{l.Focus} ({l.School})"));

    /// <summary>
    /// The fight's counted check: a starter focus is missing and its replacement is not set aside, so a trip is called now (the lull's trip, or the urgent recall with a hostile on her: <see cref="TripUrgent"/>), named in a
    /// WARN and the story. False: none is lost, the replacement is set aside, or a hostile is on her and the recall cannot be paid (the trip waits for the lull).
    /// </summary>
    private bool FocusTripDue(IGameSessionView session)
    {
        if (StarterFociLost(session.State) is not { Count: > 0 } lost || AsideNow(FocusReplaceKey))
        {
            return false;
        }

        var what = "a starter focus is not in the pack: " + FociWords(lost);
        if (!TripUrgent(session, what))
        {
            return false;
        }

        FocusTripCalled(lost, "the fight");
        CallTrip(session, "focus-lost", what);
        return true;
    }

    /// <summary>True when the counters call a trip for a lost starter focus whose replacement is set aside: it waits for the cycle as the set-aside says, logged once a set-aside.</summary>
    private bool FocusTripAside(LogisticsVerdict verdict)
    {
        if (verdict.Cause != LogisticsCause.Foci || verdict.Focus is not { } need || !_options.Role.StarterFoci.Contains(need.Focus.School) || !AsideNow(FocusReplaceKey))
        {
            return false;
        }

        if (_focusAsideSaid != _aside.Failures(FocusReplaceKey))
        {
            _focusAsideSaid = _aside.Failures(FocusReplaceKey);
            _log.Info(LogCategory, $"autopilot foci: the counters call a trip for {need.Focus.Name}, and its replacement is set aside ({AsideText(FocusReplaceKey)}): no trip until the cycle has passed");
        }

        return true;
    }

    private int _focusAsideSaid;

    /// <summary>The trip for a lost focus is called: the WARN with what it means, and the player's line.</summary>
    private void FocusTripCalled(List<(string Focus, string School)> lost, string where)
    {
        _focusTrip = true;
        _log.Warn(LogCategory, $"autopilot foci: {where}: not in the pack: {FociWords(lost)}: without it ACE casts that school on the account's full formula; she goes home at once to replace it (the trip's foci step buys a lost starter focus first), and plays on the full formula until it is back");
        _story.Add(_clock, AutopilotPlain.GoesHomeForFoci(lost));
    }

    /// <summary>
    /// The end of a trip called for a lost focus, made, skipped or given up: check after, the focus is in the pack. Still missing, the replacement is set aside for one buff cycle with the foci plan's reason, and she plays on
    /// the account's full formula; back, it is said once.
    /// </summary>
    private void FocusTripEnded(string how)
    {
        if (!_focusTrip)
        {
            return;
        }

        _focusTrip = false;
        if (_session is not { } session || AccountFormula.FociHeld(session.State, _fociScratch) is null)
        {
            _log.Warn(LogCategory, $"autopilot foci: the trip {how}, and the pack is not read: the focus is checked at the next counted check");
            return;
        }

        if (StarterFociLost(session.State) is not { Count: > 0 } lost)
        {
            _log.Info(LogCategory, $"autopilot foci: the trip {how}: check after: every starter focus is in the pack: she casts on the foci formula again");
            return;
        }

        TripReader.FociDue(session.State);
        var why = TripReader.FociNote is { Length: > 0 } note ? note : "the foci plan names no buy";
        var aside = SetAsideNow(FocusReplaceKey, "focus-not-replaced:" + JourneyVerdict.Token(lost[0].Focus));
        _log.Warn(LogCategory, $"autopilot foci: the trip {how}: check after: still not in the pack: {FociWords(lost)} ({why}): the replacement is set aside for one buff cycle ({aside.MinutesLeft(_clock)} min); no stop: she plays on the account's full formula");
        _story.Add(_clock, AutopilotPlain.CastsWithoutFoci(lost, waits: !session.State.Policy.Role.CastsInTheField));
    }
}
