using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;

namespace Lifestone.Client.Session.Autopilot;

public sealed partial class AutopilotScenario
{
    // Only an explicit level window can authorize an automatic visit to the temple.
    // Leave the command quest intact for manual orders, including catch-up runs.
    // The errand is the one whose roll is the skill's only use: the Atlan weapon's.
    internal static TrophyQuestInput ScheduleAlchemy(TrophyQuestInput input, OwnerFigures figures, PlayerQualities q, string? errand = FinishRule.WandKey)
    {
        if (figures.ForgetAlchemy is not { } window || !window.Holds(input.Level) || !q.IsKnown
            || !q.TryGetSkill(MageTemplate.Alchemy, out var alchemy) || alchemy.AdvancementClass != SkillRules.TrainedClass
            || (q.TryGetSkill(MageTemplate.MeleeDefense, out var melee) && melee.AdvancementClass >= SkillRules.TrainedClass)
            || input.Timers.Get(AutopilotSettingsFile.AlchemyDowngrade) is { Completions: > 0 }
            || errand is null || input.Timers.Get(errand) is not { Completions: > 0 })
        {
            return input;
        }

        var band = new QuestLadder(window.From, (window.To ?? AutopilotSettingsFile.MaxStopLevel) + 1, Once: true);
        return input with
        {
            Quests = [.. input.Quests.Select(quest => quest.Key == AutopilotSettingsFile.AlchemyDowngrade
                ? quest with { Ladder = band } : quest)],
        };
    }

    private IReadOnlyList<CreditLine> ClimberCreditOrder(MageTemplate.ClimberCreationPlan creation, IGameSessionView session)
    {
        var state = session.State;
        var order = SkillCreditPlan.OrderOf(creation, JobNeedsSkill, state.Policy.Role, skill => !PassesOverGem(session, skill));
        if (state.OwnerFigures.MeleeDefenseFromLevel is not { } train || state.Self.Qualities.Level < train
            || session.SkillTable is not { } skills || !skills.TryGetSkill(MageTemplate.MeleeDefense, out var entry)
            || order.Any(line => line.Skill == MageTemplate.MeleeDefense))
        {
            return order;
        }

        return [.. order, new CreditLine(MageTemplate.MeleeDefense, entry!.TrainedCost)];
    }
}
