using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Data.CharacterCreation;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>Normal training only. A resumed character's skill classes and credits are authoritative.</summary>
internal sealed class WrenTraining(ILogSink log)
{
    // Magic Defense and Run are already trained at creation.
    internal static readonly uint[] Skills =
        [FighterTemplate.HeavyWeapons, FighterTemplate.Healing, FighterTemplate.MeleeDefense, FighterTemplate.Shield];

    private SkillTrainStep? _step;
    private bool _finished;
    private int? _shortAt;

    internal bool Pending => _step is not null;
    internal bool Confirmed { get; private set; }

    // Check the class and the debit together before allowing another action. Never repeat an ambiguous
    // purchase in this session. On reconnect we start from the description, including partial builds.
    internal bool Advance(IGameSessionView session, SkillTableData? table)
    {
        if (_finished) return false;
        if (_step is { } step)
        {
            if (!step.Tick()) return true;
            _step = null;
            if (step.End != SkillTrainEnd.Trained)
                return Stop(step.Failure ?? step.End.ToString());
        }

        var q = session.State.Self.Qualities;
        if (table is null || !q.IsKnown || _shortAt == q.AvailableSkillCredits) return false;
        foreach (var id in Skills)
        {
            if (!q.TryGetSkill(id, out var skill) || !table.TryGetSkill(id, out var entry))
                return Stop($"missing description or retail cost for skill {id}");
            if (skill.AdvancementClass >= HeadlessCharacter.TrainedSkill) continue;
            if (q.AvailableSkillCredits < entry.TrainedCost)
            {
                _shortAt = q.AvailableSkillCredits;
                log.Info("wren", $"waiting for {entry.TrainedCost} credits for {entry.Name}, have {_shortAt}");
                return false;
            }

            log.Info("wren", $"training {entry.Name} for {entry.TrainedCost} credits");
            _step = new SkillTrainStep(log);
            _step.Begin(session, id, entry.TrainedCost);
            return true;
        }

        _finished = true;
        Confirmed = true;
        log.Info("wren", $"melee training confirmed, {q.AvailableSkillCredits} credits left");
        return false;
    }

    private bool Stop(string reason)
    {
        _finished = true;
        log.Warn("wren", $"training stopped until next login: {reason}");
        return false;
    }
}
