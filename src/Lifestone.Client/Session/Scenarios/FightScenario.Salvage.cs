using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Quartermaster;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>
/// Salvage in the field (docs/autopilot-rules.md, "Gear and supplies"): at the choice, between kills, by the same quiet moment as the combines (<see cref="CombineUnsafe"/>), the items the sale would sell and her settings want
/// salvaged go into the salvage window (<see cref="SalvageRun"/>). ACE salvages in any combat mode (Player_Crafting.HandleSalvaging asks none), so her stance is left as it is. A hostile that comes ends the run.
/// </summary>
public sealed partial class FightScenario
{
    private SalvageRun? _salvage;

    /// <summary>At the choice: begins a press when one is due and the moment is safe. Null when none begins (the choice goes on).</summary>
    private ScenarioStatus? BeginSalvage(IGameSessionView session, double clock)
    {
        if (!SalvageGoals.For(session.State).Due(clock) || LootBusy || SplashPending || _killPendingAt >= 0 || _stopRequest is not null || clock - _lootStepAt < CombineSettleSeconds || CombineUnsafe(session, clock) is not null)
        {
            return null;
        }

        _salvage = SalvageRun.Begin(session.State, _ground, clock, SalvageLine);
        if (_salvage is null)
        {
            return null;
        }

        _phase = Phase.Salvage;
        return SalvagePhase(session, clock);
    }

    /// <summary>The salvage phase, one step a frame.</summary>
    private ScenarioStatus SalvagePhase(IGameSessionView session, double clock)
    {
        if (CombineUnsafe(session, clock) is { } why)
        {
            _log.Info(LogCategory, $"salvage: {why}: left for a quieter moment, back to the fight");
            _salvage!.Abort();
        }
        else if (_salvage!.Step(session, clock) == SalvageRunState.Running)
        {
            return ScenarioStatus.Running;
        }

        _salvage = null;
        _phase = Phase.Choose;
        return ScenarioStatus.Running;
    }

    private void SalvageLeft()
    {
        if (_salvage is not null && _phase != Phase.Salvage)
        {
            _salvage.Abort();
            _salvage = null;
        }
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
