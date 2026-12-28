using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Data.CharacterCreation;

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
        return ScheduledCredits(SkillCreditPlan.OrderOf(creation, JobNeedsSkill, state.Policy.Role, skill => !PassesOverGem(session, skill)), state.OwnerFigures, state.Self.Qualities.Level, session.SkillTable);
    }

    internal static IReadOnlyList<CreditLine> ScheduledCredits(IReadOnlyList<CreditLine> order, OwnerFigures figures, int level, SkillTableData? skills)
    {
        if (skills is null) return order;

        Queue(MageTemplate.MeleeDefense, figures.MeleeDefenseFromLevel);
        Queue(MageTemplate.Lockpick, figures.LockpickFromLevel);
        return order;

        void Queue(uint skill, int? firstLevel)
        {
            if (firstLevel is { } start && level >= start && !order.Any(line => line.Skill == skill) &&
                skills.TryGetSkill(skill, out var entry))
            {
                order = [.. order, new CreditLine(skill, entry!.TrainedCost)];
            }
        }
    }
}
