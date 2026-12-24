using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// The quest materials the sale keeps (<see cref="QuestUseHolds"/>): at each run's start the autopilot publishes what the quests she may still run use, so a quest's pick-up, give or wear item is never sold or dropped at home while
/// its errand can use it (docs/pack-rules.md, <c>quest-item</c>).
/// </summary>
public sealed partial class AutopilotScenario
{
    private string? _questKeepsText;

    /// <summary>
    /// The materials of every quest file she may still run: each that is not done for good on her (<see cref="QuestMaterials.StillToRun"/>), whatever the ladder's selection, so a selection that changes finds them. An order's errand
    /// is not among them: the sale holds its items only while the order waits (<see cref="OrderSaleHolds"/>), and a standing keep holds what it bought.
    /// </summary>
    private QuestMaterials QuestMaterialsInUse(bool includeOrders = false)
    {
        var timers = _context.QuestTimersInUse;
        var possible = (TrophyQuests ?? QuestCatalog.All).Where(q => QuestMaterials.StillToRun(q, timers));
        return QuestMaterials.Of(includeOrders ? possible.Concat(_context.OrderQuests.All) : possible, QuestRunning?.Key);
    }

    /// <summary>Publishes <see cref="QuestMaterialsInUse"/> for the session's sale, logged when it changes.</summary>
    private void PublishQuestKeeps()
    {
        if (_session is not { } session)
        {
            return;
        }

        var materials = QuestMaterialsInUse();
        QuestUseHolds.For(session.State).Publish(materials);
        var text = materials.Text();
        if (!string.Equals(text, _questKeepsText, StringComparison.Ordinal))
        {
            _questKeepsText = text;
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"autopilot quests: the sale keeps {materials.Count} quest material(s) of the quests she may still run (wcid:quest {text})"));
        }
    }
}
