using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Quartermaster;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>
/// Salvage in the field (docs/autopilot-rules.md, "Gear and supplies"): at the choice, in a fight or between kills, the items the sale would sell and her settings want salvaged go into the salvage window
/// (<see cref="SalvageRun"/>), as long as her health is over the heal line: a heal comes first (the owner, 2026-12-15: she salvages in combat). ACE's HandleSalvaging asks for no combat mode and no idle state
/// (Player_Crafting.cs, @95ef426d), and the press is answered at once, so her stance is left as it is.
/// </summary>
public sealed partial class FightScenario
{
    private SalvageRun? _salvage;

    /// <summary>At the choice: begins a press when one is due and the moment is safe. Null when none begins (the choice goes on).</summary>
    private ScenarioStatus? BeginSalvage(IGameSessionView session, double clock)
    {
        var goals = SalvageGoals.For(session.State);
        var review = goals.Acting && _fieldPending is { Ready: true } pending ? pending : null;
        var fresh = review is { SalvageChecked: false };
        if ((!fresh && !goals.Due(clock)) || LootBusy || SplashPending || _killPendingAt >= 0 || _stopRequest is not null || clock - _lootStepAt < CombineSettleSeconds || HealthUnderFloor(session, clock))
        {
            return null;
        }

        // A gear change waits for quiet. A completed keep can free salvage during combat.
        IReadOnlySet<uint>? releases = null;
        if (review is not null)
        {
            if (!review.TryReviewSalvage(out releases))
            {
                _fieldPending = null;
                PrepareFieldWear(session, clock);
            }
            else if (fresh && releases is { Count: > 0 })
            {
                goals.ReadAt = double.NegativeInfinity;
            }
        }

        _salvage = SalvageRun.Begin(session.State, _ground, clock, SalvageLine, releases);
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
        if (HealthUnderFloor(session, clock))
        {
            _log.Info(LogCategory, "salvage: her health is under the heal line: left for the heal, back to the fight");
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
