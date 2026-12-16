using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>Salvage at the known state's safe point (docs/autopilot-rules.md, "Gear and supplies"): the same step as the fight's lull (<see cref="SalvageRun"/>).</summary>
public sealed partial class AutopilotScenario
{
    private SalvageRun? _salvaging;

    /// <summary><see cref="ScenarioStatus.Running"/> while a press runs, else null (the known state decides).</summary>
    private ScenarioStatus? SalvageAtKnownState(IGameSessionView session)
    {
        _salvaging ??= SalvageGoals.For(session.State).Due(_clock) ? SalvageRun.Begin(session.State, _ground, _clock, SalvageLine) : null;
        if (_salvaging is null)
        {
            return null;
        }

        if (_salvaging.Step(session, _clock) == SalvageRunState.Running)
        {
            return ScenarioStatus.Running;
        }

        _salvaging = null;
        return null;
    }

    /// <summary>Leaves a press the known state can no longer finish: not at home or on the ground, or a hostile in reach.</summary>
    private void SalvageAbort()
    {
        _salvaging?.Abort();
        _salvaging = null;
    }

    private void SalvageLine(string text, bool warn)
    {
        if (warn)
        {
            _log.Warn(LogCategory, text);
        }
        else
        {
            _log.Info(LogCategory, text);
        }
    }
}
