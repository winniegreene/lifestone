using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// The autopilot's record of the open body recovery (<see cref="BodyRecovery"/>): at each place a death ends or changes the run, the rule is asked and one <c>death recovery:</c> line says its answer.
/// </summary>
public sealed partial class AutopilotScenario
{
    private int _bodyRecovery;
    private bool _bodyOpen;
    private int _bodyTries;
    private int _bodyQueued;

    /// <summary>One line for an event of the open recovery (it opens at the first death); the rule's answer updates the record.</summary>
    private BodyAnswer ReportBody(BodyEvent ev, BodyTryEnd end, string today, string why, uint guid, int deaths, string owed, bool tryRunning = false)
    {
        var wasOpen = _bodyOpen;
        if (!wasOpen)
        {
            (_bodyOpen, _bodyTries, _bodyQueued) = (true, 0, 0); // the first death opens the recovery; try 1 begins at once
            _bodyRecovery++;
        }

        var burnHeld = BurnRungBelow() is not null;
        var ask = ev == BodyEvent.Death
            ? new BodyAsk(BodyEvent.Death, BodyTryEnd.None, wasOpen, tryRunning, _bodyTries, _bodyQueued, burnHeld)
            : new BodyAsk(ev, end, true, false, _bodyTries, _bodyQueued, burnHeld);
        var answer = BodyRecovery.Next(in ask);
        (_bodyTries, _bodyQueued) = (answer.Tries, answer.Queued);
        if (answer.Move is BodyMove.Done or BodyMove.Stop)
        {
            _bodyOpen = false;
        }

        long? vitae = _session is { } s ? 100 - EffectRules.VitaePercentage(EffectRules.VitaeValue(s.State.Self.Qualities)) : null;
        double? rotLeft = Burn.Owed is { } owedBody ? owedBody.RotAt - _clock : null;
        _log.Info(LogCategory, BodyRecovery.ReportLine(answer.Move, today, _bodyRecovery, guid, answer.Tries, deaths, owed, vitae, rotLeft, why));
        return answer;
    }

    /// <summary>How the death station's try ended, read from its <c>corpse_recovered=</c> and <c>trip_abort=</c>; none for an end that is not a try's.</summary>
    private static BodyTryEnd BodyEndOf(string? corpse, string? abort) => corpse switch
    {
        DeathCorpse.Yes or DeathCorpse.Partial => BodyTryEnd.Recovered,
        DeathCorpse.NoneNeeded => BodyTryEnd.NothingOwed,
        DeathCorpse.Rotted => BodyTryEnd.Rotted,
        DeathCorpse.NotFound => BodyTryEnd.NotFound,
        DeathCorpse.No when abort == DeathLegVerdict.TripAbortNoneNeeded => BodyTryEnd.CoinOnly,
        DeathCorpse.No => BodyTryEnd.Aborted,
        _ => BodyTryEnd.None,
    };
}
