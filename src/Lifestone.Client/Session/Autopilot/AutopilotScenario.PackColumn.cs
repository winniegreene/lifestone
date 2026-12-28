using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// The autopilot's part of the side column (docs/autopilot-rules.md, "The side column"; docs/session.md section 53): the pack moves' news told in the story, the sack's swap handed back after its buff cycle, and the column put
/// back in order after a death, whose take-back puts each pack at the column's top. The start-up audit (the start and each reconnect) and every town trip's sort order it too.
/// </summary>
public sealed partial class AutopilotScenario
{
    private bool _packOrderDue; // a death's take-back may have put the packs above the foci: the known state sorts once she is clear
    private PackSorter? _deathPackSorter;

    /// <summary>Each tick: the sack's swap handed back when its buff cycle has passed, and the pack moves' news told in the story, each once.</summary>
    private void PackNewsWatch(GameState state)
    {
        var desk = PackSwapDesk.For(state);
        if (desk.TakeBack(_clock) is { } why)
        {
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"autopilot set-aside: sack-swap: one buff cycle ({SetAsides.CycleSeconds:0} s, BuffOptions.OneBuffCycleSeconds) has passed since it was set aside ({why}): the next town trip weighs it again"));
        }

        foreach (var news in desk.TakeNews())
        {
            _story.Add(_clock, news.Kind switch
            {
                PackNewsKind.Swapped => AutopilotPlain.SackSwapped(news.Detail),
                PackNewsKind.Ordered => AutopilotPlain.PacksReordered(),
                PackNewsKind.Aside => AutopilotPlain.SackSwapAside(news.Detail, news.Minutes),
                _ => AutopilotPlain.TryingAgain(AutopilotPlain.SackSwapWords),
            });
        }
    }

    /// <summary>The death is over: the take-back may have put a pack at the column's top, so the packs are sorted at the next known state.</summary>
    private void PackOrderAfterDeath()
    {
        _packOrderDue = true;
        _deathPackSorter = null;
    }

    /// <summary>
    /// One known-state frame of the sort after a death (<see cref="PackSorter"/>: the items to their packs, then the side column): <see cref="ScenarioStatus.Running"/> while its moves are in flight, else null. It waits for the
    /// start-up audit, which sorts on its own, and for a hostile in reach, which the fight answers first.
    /// </summary>
    private ScenarioStatus? PackOrderStep(IGameSessionView session)
    {
        if (!_packOrderDue || _audit is not null || (_hostiles is { } watch && watch.InReach(_clock, out _)))
        {
            return null;
        }

        var packs = SaleDesk.For(session.State).Packs;
        _deathPackSorter ??= new PackSorter(PackRules.ForSort(session.State, _ground, packs, _context.Spells), g => CantripRoom.IsGreatPiece(session.State, g, _context.Spells), packs.Rotation.Contains, _log, LogCategory, "after the death");
        if (_deathPackSorter.Step(session))
        {
            return ScenarioStatus.Running;
        }

        _log.Info(LogCategory, $"autopilot packs: after the death: {_deathPackSorter.Finding()}");
        _packOrderDue = false;
        _deathPackSorter = null;
        return null;
    }
}
