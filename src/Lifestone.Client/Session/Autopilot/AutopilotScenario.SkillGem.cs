using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// The errand for the gem that specializes a skill (docs/session.md section 80, "Specializing a skill"): while the credit plan's next step asks for one (<see cref="CreditStepKind.Specialize"/>), the skill's quest
/// (<see cref="SpecializeSkills"/>) is a ladder errand of her level, called and walked as any other. Each trip that ends without it sets the quest aside. A refusal, or as many of those trips as the settings allow, and the plan
/// goes on without it (<see cref="GemPassedOver"/>): the credits never wait for a warden she cannot reach.
/// </summary>
public sealed partial class AutopilotScenario
{
    private readonly HashSet<string> _gemPassedSaid = new(StringComparer.Ordinal); // the pass-overs already logged, a skill and its cause

    /// <summary>The ladder errands' inputs with the quest of the gem that <paramref name="step"/> asks for added, in the ladder at her level; unchanged for any other step.</summary>
    internal static TrophyQuestInput ScheduleSkillGem(TrophyQuestInput input, CreditStep? step)
    {
        if (step is not { Kind: CreditStepKind.Specialize, Skill: { } skill } || SpecializeSkills.Find(SpecializeSkills.KeyOf(skill)) is not { } quest)
        {
            return input;
        }

        var band = new QuestLadder(input.Level, AutopilotSettingsFile.MaxStopLevel + 1, Once: false); // nothing is recorded: once her sheet holds it, the plan asks for it no more
        return input with { Quests = [.. input.Quests, quest with { Ladder = band }] };
    }

    /// <summary>The credit plan's next step as she stands, or null while her sheet is unread or the journey has no dats.</summary>
    private CreditStep? NextCreditStep(IGameSessionView session) =>
        session.State.Self.Qualities.IsKnown && LadderCreation(session) is { } creation ? SkillCreditPlan.NextFor(ClimberCreditOrder(creation, session), session.State) : null;

    /// <summary>
    /// Why <paramref name="quest"/> lets the gem's errand go first, or null: it rolls a skill she has not trained, and the next credits go to a skill's gem, before which the plan trains nothing. Without this each would wait for the
    /// other. It logs nothing.
    /// </summary>
    private string? GemFirst(Quest quest) =>
        _session is { } session && NextCreditStep(session) is { ByGem: true, Skill: { } skill } && ErrandRoll(quest.Key) is var (rolls, _) && CurrentSkill(session, rolls) is null
            ? $"it rolls {MageTemplate.SkillName(rolls)}, which is not trained, and the credits train nothing before {MageTemplate.SkillName(skill)} is specialized by its gem"
            : null;

    /// <summary>True for a quest that ends in a skill's gem: each of its failed trips counts, a walk's and a cut one's too, so the plan's wait for it is bounded.</summary>
    private bool IsGemErrand(string key) => QuestOf(key)?.Specializes is not null;

    /// <summary>A trip that something cut, no failure of its own: another errand is only called again later, a skill's gem is set aside, so the trip counts. A death has set it aside already.</summary>
    private void GemTripCut(string key)
    {
        if (IsGemErrand(key) && !AsideNow(key))
        {
            SetAsideNow(key, "failed:quest:" + key + ":cut");
        }
    }

    /// <summary>
    /// Why the credit plan goes on without <paramref name="skill"/> specialized, or null: it is specialized, or its errand may still be made. The count of failed trips and the last stop are the set-aside's (<see cref="SetAsides"/>), which a
    /// restart and a re-seat carry.
    /// </summary>
    private string? GemPassedOver(IGameSessionView session, uint skill)
    {
        var q = session.State.Self.Qualities;
        var key = SpecializeSkills.KeyOf(skill);
        if (q.TryGetSkill(skill, out var held) && held.AdvancementClass >= SkillRules.SpecializedClass)
        {
            return null;
        }

        var trips = session.State.OwnerFigures.SpecializeTrips;
        if (trips == 0)
        {
            return $"{AutopilotSettingsFile.SpecializeTripsKey} = 0 in the settings, no trip is made for it";
        }

        if (Picks(q.Level).Refusal(key) is { } refused)
        {
            return refused;
        }

        if (QuestOf(key) is not { } quest || TownNetworkTrip.PlaceKeyOf(quest.Start.Cell >> 16, _context.Routes) is null)
        {
            return $"no travel place of {TravelRoutes.FileName} holds the warden of {key}";
        }

        if (_aside.Last(key) is not { } last)
        {
            return null;
        }

        if (SpecializeSkills.IsRefusal(last.Stop))
        {
            return $"{last.Stop}: another trip would be answered the same";
        }

        return last.Failures < trips ? null : string.Create(CultureInfo.InvariantCulture, $"{last.Failures} of {trips} trips ({AutopilotSettingsFile.SpecializeTripsKey}) ended without it, the last by {last.Stop}");
    }

    /// <summary>True when the plan passes over <paramref name="skill"/>'s gem (<see cref="GemPassedOver"/>), logged once for each cause.</summary>
    private bool PassesOverGem(IGameSessionView session, uint skill)
    {
        if (GemPassedOver(session, skill) is not { } why)
        {
            return false;
        }

        if (_gemPassedSaid.Add(SpecializeSkills.KeyOf(skill) + ":" + why))
        {
            _log.Warn(LogCategory, $"ladder: credits: {MageTemplate.SkillName(skill)} specialized is passed over in this run: {why}; its credits go to what the order names next, and the climb goes on");
        }

        return true;
    }

    /// <summary>
    /// The story's sentence when the failure just counted ends the tries for <paramref name="key"/>'s gem, or null for any other quest and while a trip is left. The credits are then spent on by the next check.
    /// </summary>
    private string? GemGivenUp(string key)
    {
        if (_session is not { } session || QuestOf(key)?.Specializes is not { } gem || GemPassedOver(session, gem.Skill) is null)
        {
            return null;
        }

        (_ladderSpendOwed, _ladderSpendOwedBy) = (true, ($"{gem.Name} is not specialized this run, check what the credits buy next", SpendCause.Cycle));
        return AutopilotPlain.GoesOnUnspecialized(gem.Name, _aside.Failures(key));
    }
}
