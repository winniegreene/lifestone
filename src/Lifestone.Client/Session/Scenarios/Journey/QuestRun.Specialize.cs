using System.Globalization;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Data.CharacterCreation;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// A specialize quest's own checks (<see cref="Quest.Specializes"/>, <see cref="SpecializeSkills"/>; docs/session.md section 80, "Specializing a skill"): before any walk, what the server would refuse, by name and with nothing
/// changed; and the done check, the class specialized and the credits spent. The gem's use between them is <see cref="GemUse"/>.
/// </summary>
public sealed partial class QuestRun
{
    private (int Credits, int Cost, uint Base)? _specializeBefore;

    /// <summary>
    /// The checks before any walk. Refused by name, nothing sent: what the gem asks (<see cref="SpecializeSkills.Refusal"/>), and no travel place that holds the warden (<c>specialize:no-route</c>). With the gem in the pack, from a
    /// run that was cut, the run starts at its use.
    /// </summary>
    private IEnumerable<ActionHandle?> SpecializeReady()
    {
        if (_quest.Specializes is not { } raise || Failure is not null)
        {
            yield break;
        }

        Stage = "start:specialize";
        if (S.SkillTable is not { } skills || !skills.TryGetSkill(raise.Skill, out var entry))
        {
            Stop("skill:no-tables", $"TODO(quest-skill-tables): the session has no SkillTable to price {raise.Name}'s gem: nothing changed");
            yield break;
        }

        var q = S.State.Self.Qualities;
        Require(Verify(q.IsKnown, "specialize: the character's description has not arrived: her skills are unknown"), "specialize: unread");
        var cost = entry!.SpecializedCost - entry.TrainedCost; // ACE's UpgradeCostFromTrainedToSpecialized
        var costOf = SpecializedCosts(q, skills);
        if (SpecializeSkills.Refusal(q, raise.Skill, cost, costOf) is { } no)
        {
            Refuse(no.Stop, no.Sentence, no.Why);
            yield break;
        }

        var here = S.State.Self.Position?.CellId >> 16 ?? 0;
        var warden = _quest.Start.Cell >> 16;
        var held = CountHeld(raise.Gem.Wcid!.Value) > 0;
        if (held && _quest.Steps.FirstOrDefault(st => st.Kind == QuestStepKind.Use && st.Target?.Wcid == raise.Gem.Wcid) is { } use && _first < use.Index)
        {
            _first = use.Index;
            Log($"quest: resume: the pack holds the {raise.Gem.Name}: the run starts at step {use.Index} ({use.What})");
        }
        else if (!held && !SamePlace(here, warden) && PlaceKey(warden) is null)
        {
            Refuse("specialize:no-route", AutopilotPlain.NoWayTo(SpecializeSkills.Place), string.Create(CultureInfo.InvariantCulture, $"no travel place holds the warden's landblock 0x{warden:X4}, and no route is guessed"));
            yield break;
        }

        q.TryGetSkill(raise.Skill, out var now);
        _ = SkillRules.TryBase(q, raise.Skill, entry.Formula, entry.MinLevel, out var baseNow);
        _specializeBefore = (q.AvailableSkillCredits, cost, baseNow);
        Log(string.Create(CultureInfo.InvariantCulture, $"specialize: check before: {raise.Name} {ClassWord(now.AdvancementClass)} base {baseNow} ranks {now.Ranks} experience spent {now.Experience:N0}; credits {q.AvailableSkillCredits}, the gem takes {cost}; specialized skills hold {SpecializeSkills.CreditsHeld(q, costOf)} of {SpecializeSkills.MostCredits}"));
        Say(held ? AutopilotPlain.UsesHeldGem(raise.Name) : AutopilotPlain.SpecializesSkill(raise.Name, cost, SpecializeSkills.Place));
    }

    /// <summary>What specializing a skill costs in all: her heritage's own price where it has one, as ACE reads it (<c>HeritageGroup.Skills</c>, PrimaryCost), and the SkillTable's where the run has no dats.</summary>
    private Func<uint, int> SpecializedCosts(PlayerQualities q, SkillTableData skills)
    {
        if (Context.Dats is { } dats && q.TryGetInt(SelfEquipJudge.HeritageGroupInt, out var heritage))
        {
            var charGen = CharGenData.Load(dats);
            return id => charGen.GetSkillSpecializedCost(id, (uint)heritage, skills);
        }

        return id => skills.TryGetSkill(id, out var entry) ? entry!.SpecializedCost : 0;
    }

    /// <summary>The done check: the class specialized and the gem's credits gone. The experience spent on the skill stays in it, so its ranks are counted again on the specialized list (ACE <c>Player.SpecializeSkill</c>).</summary>
    private IEnumerable<ActionHandle?> SpecializeDone()
    {
        var raise = _quest.Specializes!;
        if (_specializeBefore is not { } before)
        {
            Stop("specialize:unread", "the check before was not made");
            yield break;
        }

        bool Raised(out SkillDesc now)
        {
            var q = S.State.Self.Qualities;
            return q.TryGetSkill(raise.Skill, out now) && now.AdvancementClass >= SkillRules.SpecializedClass && q.AvailableSkillCredits <= before.Credits - before.Cost;
        }

        foreach (var h in Until(() => Raised(out _), AfterSeconds)) { yield return h; }

        QuestDone = Raised(out var after);
        var qa = S.State.Self.Qualities;
        var baseAfter = S.SkillTable is { } t && t.TryGetSkill(raise.Skill, out var entry) && SkillRules.TryBase(qa, raise.Skill, entry!.Formula, entry.MinLevel, out var b) ? b : 0u;
        _timer = "none";
        Log(string.Create(CultureInfo.InvariantCulture, $"specialize: check after: {raise.Name} is {ClassWord(after.AdvancementClass)}, base {before.Base} -> {baseAfter}, ranks {after.Ranks}; credits {before.Credits} -> {qa.AvailableSkillCredits} (want -{before.Cost}): done={Yes(QuestDone)}"));
        if (!QuestDone)
        {
            Stop("specialize:not-seen", $"{raise.Name} did not read specialized with its credits spent {AfterSeconds:0} s after the answer");
            yield break;
        }

        Say(AutopilotPlain.SkillSpecialized(raise.Name, before.Base, baseAfter));
    }
}
