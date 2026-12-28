using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// M6 14 the Atlan wand (D132, D136): a recipe with a roll (<see cref="QuestStep.RecipeSkill"/>, <see cref="QuestStep.RecipeDifficulty"/>) gets its skill ready
/// before the first use, check, act, check, each one line:
/// <list type="bullet">
/// <item>trained: the strongest Mastery Self of the skill her book holds is cast first (<see cref="RollMastery"/>), because the server's roll reads the buffed skill; the raises below then buy only what is still missing;</item>
/// <item>untrained: trained from her credits at the SkillTable's trained cost (ACE's <c>Player.TrainSkill(Skill)</c>, Player_Skills.cs:155-197 @95ef426d; the ladder's level-up spend trains it first from the credit order's need, this is the
/// station's own check when it did not), or the named stop <c>&lt;kind&gt;:untrained</c> when the credits do not cover it (ACE would consume nothing: <c>YouAreNotTrainedInThatTradeSkill</c>);</item>
/// <item>then raised with her unassigned experience one rank at a time (<see cref="IActionApi.RaiseSkill"/>, the XpTable's trained or specialised list) until ACE's chance on her current skill (<see cref="RecipeChance"/>) reaches the
/// ladder's <c>plan_cast_chance</c> (the chance the climb casts at), or the chance of the roll's worth where a lost roll has a price (<see cref="JourneyFacts.LostRoll"/>), or the next rank costs more than she has; each raise's after-check is the skill's ranks risen, a raise not seen is the stop <c>&lt;kind&gt;:raise-unconfirmed</c>.</item>
/// </list>
/// The chance the roll is made at is logged before it; the roll goes at whatever chance the experience reached (a lost roll keeps the errand callable, the autopilot's <c>RecipeRollLost</c>). Each move is <see cref="RecipeSkillPlan.Next"/>'s.
/// A session with no SkillTable or XpTable (a rig with no dats) cannot price the skill: one loud line, <c>TODO(m6-recipe-skill-tables)</c>, and the roll goes as the skill stands (the server's answer decides).
/// The experience is the errand's own: the level-up spend runs only in the Fight state (<c>LadderMidRunSpend</c>), so the hunt's experience is still unassigned at the roll.
/// </summary>
public sealed partial class QuestRun
{
    private IEnumerable<ActionHandle?> RecipeSkillReady(QuestStep step, string word)
    {
        var skillId = step.RecipeSkill!.Value;
        var difficulty = step.RecipeDifficulty!.Value;
        var name = MageTemplate.SkillName(skillId);
        var mastery = false;
        if (Trained(skillId))
        {
            mastery = true;
            foreach (var h in RollMasteryNow(skillId, name, word)) { yield return h; }
        }

        if (S.SkillTable is not { } skills || !skills.TryGetSkill(skillId, out var entry) || S.XpTable is not { } table)
        {
            Warn(Stage, $"{word}: TODO(m6-recipe-skill-tables): the session has no SkillTable or XpTable to price {name} (skill {skillId}): the roll goes as the skill stands, unjudged (the server's answer decides)");
            yield break;
        }

        var wanted = S.State.OwnerFigures.PlanCastChance;
        var again = Context.Facts.LostRoll?.Invoke(S, _quest.Key);
        var (raises, spent) = (0, 0L);
        for (var moves = 0; moves <= table.TrainedSkillXpList.Count + 1; moves++)
        {
            if (!mastery && Trained(skillId))
            {
                mastery = true; // trained by this step: the Mastery is cast before the skill is priced
                foreach (var h in RollMasteryNow(skillId, name, word)) { yield return h; }
            }

            var q = S.State.Self.Qualities;
            var trained = q.IsKnown && q.TryGetSkill(skillId, out var held) && held.AdvancementClass >= SkillRules.TrainedClass;
            q.TryGetSkill(skillId, out held);
            var current = trained && SkillRules.TryCurrent(q, skillId, entry!.Formula, entry.MinLevel, out var value) ? value : 0u;
            var list = held.AdvancementClass >= SkillRules.SpecializedClass ? table.SpecializedSkillXpList : table.TrainedSkillXpList;
            if (trained && again is { } lost && RollWorth.Best(list, (int)held.Ranks, current, difficulty, lost) is { } worth)
            {
                wanted = Math.Max(worth.Chance, RecipeChance.RollFloor); // on the skill as it stands here, whatever stood on it when the errand was judged
            }

            var move = RecipeSkillPlan.Next(trained, q.AvailableSkillCredits, entry!.TrainedCost, current, held.Ranks, list, q.AvailableExperience, difficulty, wanted);
            switch (move.Kind)
            {
                case RecipeSkillMoveKind.Untrained:
                    Stop($"{word}:untrained", $"{name} {move.Why}; nothing is used (ACE: YouAreNotTrainedInThatTradeSkill)");
                    yield break;
                case RecipeSkillMoveKind.Train:
                    {
                        Log($"{word}: check before: {name}: {move.Why} (the roll needs it trained, D136)");
                        var train = S.Actions.TrainSkill(skillId, (int)move.Price, ActionSource.Host);
                        yield return train;
                        foreach (var h in Until(() => S.State.Self.Qualities.TryGetSkill(skillId, out var now) && now.AdvancementClass >= SkillRules.TrainedClass, AfterSeconds)) { yield return h; }

                        var done = S.State.Self.Qualities.TryGetSkill(skillId, out var after) && after.AdvancementClass >= SkillRules.TrainedClass;
                        Log(string.Create(CultureInfo.InvariantCulture, $"{word}: act: train {name}: {Describe(train)}; check after: trained={Yes(done)} credits {S.State.Self.Qualities.AvailableSkillCredits}"));
                        Require(Verify(done, $"{word}: {name} is not trained {AfterSeconds:0} s after the train"), $"{word}: train unconfirmed");
                        break;
                    }

                case RecipeSkillMoveKind.Raise:
                    {
                        var ranks = held.Ranks;
                        var raise = S.Actions.RaiseSkill(skillId, (uint)move.Price, ActionSource.Host);
                        yield return raise;
                        foreach (var h in Until(() => S.State.Self.Qualities.TryGetSkill(skillId, out var now) && now.Ranks > ranks, AfterSeconds)) { yield return h; }

                        if (!(S.State.Self.Qualities.TryGetSkill(skillId, out var risen) && risen.Ranks > ranks))
                        {
                            Stop($"{word}:raise-unconfirmed", $"{name}: {move.Why}: {Describe(raise)}; the ranks did not rise in {AfterSeconds:0} s");
                            yield break;
                        }

                        (raises, spent) = (raises + 1, spent + move.Price);
                        break;
                    }

                case RecipeSkillMoveKind.Roll when move.Chance < RecipeChance.RollFloor:
                    // M6 audit (fix 10, the owner's decision of 2026-11-19): no roll under the floor: nothing is used, the errand stays callable (AutopilotScenario.RecipeRollHeld) and waits for the skill
                    Stop($"{word}:roll-held", string.Create(CultureInfo.InvariantCulture, $"{name}: {move.Why}: the chance {move.Chance:0.000} is under the roll's floor {RecipeChance.RollFloor:0.00}: no roll (m6-audit-roll-floor)"));
                    yield break;
                default:
                    Log(string.Create(CultureInfo.InvariantCulture, $"{word}: check before the roll: {name}: {move.Why} (ACE RecipeManager.GetRecipeChance); raised {raises} rank(s) for {spent:N0} experience{(again is { } cost ? string.Create(CultureInfo.InvariantCulture, $"; a lost roll costs {cost:N0} experience, so the skill is raised to its worth") : string.Empty)}"));
                    yield break;
            }
        }
    }
    private bool Trained(uint skillId) =>
        S.State.Self.Qualities is { IsKnown: true } q && q.TryGetSkill(skillId, out var held) && held.AdvancementClass >= SkillRules.TrainedClass;

    /// <summary>
    /// The roll's Mastery Self, cast before the skill is priced and the roll is made: ACE's roll reads the buffed skill (<c>RecipeManager.GetRecipeChance</c>, RecipeManager.cs: <c>playerSkill.Current</c>). Check before: the
    /// strongest level her book holds (<see cref="RollMastery.Known"/>) against what already stands on the skill. Act: the cast, from her spell bar as any cast is. Check after: the enchantment stands. A level that does
    /// not land is named and the next one she knows is tried; with none landed the roll goes on the skill as it stands.
    /// </summary>
    private IEnumerable<ActionHandle?> RollMasteryNow(uint skillId, string name, string word)
    {
        if (!RollMastery.Covers(skillId))
        {
            Warn(Stage, $"{word}: TODO(m6-roll-mastery-rows): no Mastery Self row is read from the world database for {name} (skill {skillId}): none is cast before the roll");
            yield break;
        }

        var known = RollMastery.AtRoll(S.State, skillId);
        if (known.Count == 0)
        {
            Log($"{word}: check before the roll's Mastery: {(S.State.Policy.Role.CastsInTheField ? $"her book holds no {name} Mastery Self" : "no spell is cast in the field")}: none is cast");
            yield break;
        }

        foreach (var row in known)
        {
            var standing = RollMastery.Standing(S.State.Self.Qualities, skillId);
            if (standing >= row.Value)
            {
                Log(string.Create(CultureInfo.InvariantCulture, $"{word}: check before the roll's Mastery: +{standing} stands on {name} already, {row.Name} adds +{row.Value}: none is cast"));
                yield break;
            }

            Log(string.Create(CultureInfo.InvariantCulture, $"{word}: check before the roll's Mastery: +{standing} stands on {name}; {row.Name} ({row.Spell}) adds +{row.Value} and the roll reads the buffed skill (ACE RecipeManager.GetRecipeChance)"));
            var leg = new QuestSelfCastLeg(Context, row.Spell, row.Name);
            foreach (var h in SubRunOf(leg)) { yield return h; }
            foreach (var h in Until(() => RollMastery.Standing(S.State.Self.Qualities, skillId) >= row.Value, AfterSeconds)) { yield return h; }

            var after = RollMastery.Standing(S.State.Self.Qualities, skillId);
            if (after >= row.Value)
            {
                Log(string.Create(CultureInfo.InvariantCulture, $"{word}: act: cast {row.Name}; check after: +{after} stands on {name}"));
                yield break;
            }

            Warn(Stage, string.Create(CultureInfo.InvariantCulture, $"{word}: {row.Name} did not land ({leg.Failure ?? "no enchantment on the skill"} {AfterSeconds:0} s after the cast; +{after} stands): the next level her book holds is tried"));
        }

        Warn(Stage, $"{word}: no {name} Mastery Self landed: the roll goes on the skill as it stands");
    }
}

/// <summary>A self buff cast inside a quest step: the magic mode, the mana for it, the cast by the travel cast rules (fizzles retried), peace.</summary>
internal sealed class QuestSelfCastLeg(JourneyContext context, uint spell, string name) : TravelLeg("quest-self-cast", context)
{
    /// <inheritdoc />
    protected override IEnumerable<ActionHandle?> Body()
    {
        Stage = "self-cast";
        foreach (var h in MagicNow()) { yield return h; }
        foreach (var h in RestForSpell(spell)) { yield return h; }

        var cast = new CastResult();
        foreach (var h in Cast(spell, 0, cast)) { yield return h; }

        Log($"self cast: {name} ({spell}): {Describe(cast.Handle!)}");
        foreach (var h in PeaceNow()) { yield return h; }
    }
}
