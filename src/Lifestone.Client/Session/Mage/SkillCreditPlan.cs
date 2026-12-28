using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Data.CharacterCreation;

namespace Lifestone.Client.Session.Mage;

/// <summary>What <see cref="SkillCreditPlan.Next"/> asks of the character now.</summary>
public enum CreditStepKind
{
    /// <summary>Train <see cref="CreditStep.Skill"/>: it is the order's next untrained skill and the credits cover its cost.</summary>
    Train,

    /// <summary>Specialize <see cref="CreditStep.Skill"/> by its warden's gem: every trained line before it is trained and the credits cover the gem. A spend cannot do it: the credits are kept for the errand.</summary>
    Specialize,

    /// <summary>The order's next untrained skill costs more than the credits: wait for <see cref="CreditStep.Short"/> more (the order is kept: a cheaper skill after it is never trained first).</summary>
    Wait,

    /// <summary>Nothing of the order is left to buy: the credits stay unspent.</summary>
    Done,
}

/// <summary>One answer of the credit plan.</summary>
/// <param name="Kind">Train, specialize, wait or done.</param>
/// <param name="Skill">The skill of the order's next line (null when done).</param>
/// <param name="Cost">The line's cost (0 when done).</param>
/// <param name="Credits">The credits the character has.</param>
/// <param name="Short">The credits still missing (0 unless waiting).</param>
public sealed record CreditStep(CreditStepKind Kind, uint? Skill, int Cost, int Credits, int Short)
{
    /// <summary>True when the line specializes the skill by a gem (<see cref="GemLine"/>), whether the credits cover it or not.</summary>
    public bool ByGem { get; init; }

    /// <summary>The step for a log line.</summary>
    public override string ToString() => Kind switch
    {
        CreditStepKind.Train => string.Create(CultureInfo.InvariantCulture, $"train {MageTemplate.SkillName(Skill!.Value)} for {Cost} of {Credits} credits"),
        CreditStepKind.Specialize => string.Create(CultureInfo.InvariantCulture, $"specialize {MageTemplate.SkillName(Skill!.Value)} by its warden's gem for {Cost} of {Credits} credits"),
        CreditStepKind.Wait => string.Create(CultureInfo.InvariantCulture, $"wait for {Short} credits: {MageTemplate.SkillName(Skill!.Value)} {(ByGem ? "specialized " : string.Empty)}costs {Cost}, the character has {Credits}"),
        _ => string.Create(CultureInfo.InvariantCulture, $"every skill of the order is trained ({Credits} credits stay unspent)"),
    };
}

/// <summary>One skill of the credit order and its trained cost (the SkillTable's, for the heritage).</summary>
/// <param name="Skill">The skill id.</param>
/// <param name="Cost">The credits <c>TrainSkill</c> sends (ACE's <c>HandleActionTrainSkill</c> insists on the SkillTable's trained cost).</param>
public record CreditLine(uint Skill, int Cost)
{
    /// <summary>The line for a log.</summary>
    public virtual string Words() => string.Create(CultureInfo.InvariantCulture, $"{MageTemplate.SkillName(Skill)} {Cost}");
}

/// <summary>A trained skill of the credit order that its warden's gem specializes (<see cref="CharacterRole.SpecializedByGem"/>).</summary>
/// <param name="Skill">The skill id.</param>
/// <param name="Cost">The credits the gem takes at its use: the SkillTable's specialized cost less its trained one.</param>
public sealed record GemLine(uint Skill, int Cost) : CreditLine(Skill, Cost)
{
    /// <inheritdoc/>
    public override string Words() => string.Create(CultureInfo.InvariantCulture, $"{MageTemplate.SkillName(Skill)} specialized {Cost}");
}

/// <summary>
/// A climber's skill credits from level 1, in its role's order. Pure. The credits ACE grants at a level-up are the XpTable's <c>CharacterLevelSkillCreditList</c> entry of the new level
/// (<see cref="XpTableData.CharacterLevelSkillCreditList"/>; ACE adds it at each level a gain crosses, @95ef426d <c>WorldObjects/Player_Xp.cs:295-296</c>); the character starts with what the creation left
/// (<see cref="MageTemplate.ClimberCreationPlan.Left"/>: 4 of the Aluvian 52). The order is the creation's unpaid lines (<see cref="MageTemplate.ClimberCreationPlan.Unpaid"/>: the war mage's <see cref="MageTemplate.ClimberCreationOrder"/> after War
/// Magic and Life Magic specialised is Creature Enchantment, Item Enchantment, Mana Conversion, M6 D43; the swordsman's is Life Magic, Creature Enchantment) with the costs the creation read from the dats, never restated here.
/// M6 item 14 S3: a creation planned for the buff bot (<see cref="MageTemplate.ClimberCreationOrderWithBot"/>, the option on) gives the order Item Enchantment, Mana Conversion, Creature Enchantment; a character keeps what she trained (<see cref="Next"/> skips it), so the order only decides what is trained next.
/// </summary>
/// <remarks>
/// <para><b>The rule.</b> The order's first skill the character holds untrained is the next; it is trained when the credits cover its cost, else the plan waits for the difference (a later, cheaper skill is not trained first:
/// the order is the template's). A skill the order names that the character already holds trained or specialised is skipped. An unpaid specialisation of the creation is left out of the order.</para>
/// <para><b>By a gem.</b> The skills the role specializes later (<see cref="CharacterRole.SpecializedByGem"/>) follow the trained lines: a warden's gem specializes a trained skill and takes the credits at its use, so the plan only
/// names the step and keeps the credits for it, and nothing after it is trained first. A line whose errand cannot be made, or was given up, is left out (<see cref="OrderOf"/>'s <c>gems</c>): the credits then go to what follows.</para>
/// <para><b>Never.</b> A skill the role is created without (<see cref="CharacterRole.UntrainedAtCreation"/>) is never in the order, whatever the creation's lines say: Melee Defense for the war mage, whom only an explicit training
/// level lets buy it later, none for the swordsman, whose creation specialises it.</para>
/// <para><b>On a need.</b> M6 14 D136 (the owner's ruling, 2026-11-13, amending D132's rule of Alchemy as soon as the credits reach its cost): Alchemy (<see cref="MageTemplate.ClimberCreditsOnNeed"/>) joins the order, last, at the SkillTable's
/// trained cost the creation read, only when a job needs it (<see cref="OrderOf"/>'s <c>needed</c>); until then the credits bank. Never before the creation's lines, whatever they say; never raised with experience (no split's
/// <see cref="SpendSplit.Skills"/> names it: the raises are the wand chain's).</para>
/// </remarks>
public static class SkillCreditPlan
{
    /// <summary>The skills the war mage never trains from her credits: Melee Defense. Another role's are its own <see cref="CharacterRole.UntrainedAtCreation"/>.</summary>
    public static IReadOnlyList<uint> Never => NeverOf(null);

    private static IReadOnlyList<uint> NeverOf(CharacterRole? role) => (role ?? CharacterRole.WarMage).UntrainedAtCreation;

    /// <summary>
    /// The credit order: the creation's unpaid trained lines, in the creation's order, without the skills the role never trains; the skills a warden's gem specializes (<see cref="MageTemplate.ClimberCreationPlan.ByGem"/>); then
    /// those of the creation's <see cref="MageTemplate.ClimberCreationPlan.Last"/> lines (Alchemy) that a job needs, last. With no need named the order ends with the lines before them and the credits bank.
    /// </summary>
    /// <param name="creation">The climber's creation plan (<see cref="MageTemplate.PlanCreation"/>, its costs read from the dats).</param>
    /// <param name="needed">Whether a job needs a held skill now (D136); null: none does.</param>
    /// <param name="role">The role the creation is planned for. Null (the default): the war mage's.</param>
    /// <param name="gems">Whether the errand for a skill's gem can be made, so that its credits are kept; null: for none.</param>
    public static IReadOnlyList<CreditLine> OrderOf(MageTemplate.ClimberCreationPlan creation, Func<uint, bool>? needed = null, CharacterRole? role = null, Func<uint, bool>? gems = null)
    {
        ArgumentNullException.ThrowIfNull(creation);
        var never = NeverOf(role);
        return [.. creation.Unpaid
            .Where(u => u.WantedClass == HeadlessCharacter.TrainedSkill && !never.Contains(u.Skill) && !MageTemplate.ClimberCreditsOnNeed.Contains(u.Skill) && !MageTemplate.OrderedQuestOnly.Contains(u.Skill) && creation.ClassOf(u.Skill) is null)
            .Select(u => new CreditLine(u.Skill, u.Cost)),
            .. creation.ByGem.Where(l => gems?.Invoke(l.Skill) == true),
            .. (creation.Last ?? []).Where(l => !never.Contains(l.Skill) && !MageTemplate.OrderedQuestOnly.Contains(l.Skill) && creation.ClassOf(l.Skill) is null && needed?.Invoke(l.Skill) == true)];
    }

    /// <summary>The credits ACE grants on reaching <paramref name="level"/> (the XpTable's entry; level 1's is never granted: the creation is level 1).</summary>
    /// <param name="table">The XpTable.</param>
    /// <param name="level">The level reached, 2 to the table's last.</param>
    public static int GrantedAt(XpTableData table, int level)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentOutOfRangeException.ThrowIfLessThan(level, 2);
        return (int)table.CharacterLevelSkillCreditList[level];
    }

    /// <summary>The credits a character that has trained nothing since its creation holds at <paramref name="level"/>: the creation's <paramref name="creationLeft"/> and the levels 2 up to <paramref name="level"/>.</summary>
    /// <param name="table">The XpTable.</param>
    /// <param name="creationLeft">The credits the creation left.</param>
    /// <param name="level">The level, 1 to the table's last.</param>
    public static int EarnedThrough(XpTableData table, int creationLeft, int level)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentOutOfRangeException.ThrowIfLessThan(level, 1);
        return creationLeft + (int)table.SkillCreditsThroughLevel(level, 1);
    }

    /// <summary>The plan's answer for a character with <paramref name="credits"/> credits that holds trained the skills <paramref name="trained"/> says.</summary>
    /// <param name="order">The credit order (<see cref="OrderOf"/>).</param>
    /// <param name="credits">The character's available skill credits.</param>
    /// <param name="trained">Whether the character holds a skill trained or specialised.</param>
    /// <param name="role">The character's role. Null (the default): the war mage's.</param>
    /// <param name="allowMeleeDefense">True only when the owner's training level has arrived.</param>
    /// <param name="specialized">Whether the character holds a skill specialised. Null: it holds none of the order's <see cref="GemLine"/> skills so.</param>
    public static CreditStep Next(IReadOnlyList<CreditLine> order, int credits, Func<uint, bool> trained, CharacterRole? role = null, bool allowMeleeDefense = false, Func<uint, bool>? specialized = null)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(trained);
        var never = NeverOf(role);
        foreach (var line in order)
        {
            var byGem = line is GemLine;
            if ((never.Contains(line.Skill) && !(allowMeleeDefense && line.Skill == MageTemplate.MeleeDefense)) || (byGem ? specialized?.Invoke(line.Skill) == true : trained(line.Skill)))
            {
                continue;
            }

            return (line.Cost <= credits
                ? new CreditStep(byGem ? CreditStepKind.Specialize : CreditStepKind.Train, line.Skill, line.Cost, credits, 0)
                : new CreditStep(CreditStepKind.Wait, line.Skill, line.Cost, credits, line.Cost - credits)) with { ByGem = byGem };
        }

        return new CreditStep(CreditStepKind.Done, null, 0, credits, 0);
    }

    /// <summary>The plan's answer for the character as <paramref name="state"/> holds it: its credits, its skills' classes, its role, and whether its settings let it train Melee Defense at its level.</summary>
    /// <param name="order">The credit order (<see cref="OrderOf"/>).</param>
    /// <param name="state">The character's state, its description arrived.</param>
    public static CreditStep NextFor(IReadOnlyList<CreditLine> order, GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var q = state.Self.Qualities;
        bool Holds(uint skill, uint atLeast) => q.TryGetSkill(skill, out var held) && held.AdvancementClass >= atLeast;
        return Next(order, q.AvailableSkillCredits, id => Holds(id, SkillRules.TrainedClass), state.Policy.Role,
            allowMeleeDefense: state.OwnerFigures.MeleeDefenseFromLevel is { } from && q.Level >= from, specialized: id => Holds(id, SkillRules.SpecializedClass));
    }

    /// <summary>
    /// The level each skill of the order is trained at by a climber that trains at every level-up as soon as the credits cover it (the plan's own arithmetic, for the tests and the notes): from <paramref name="creationLeft"/> at
    /// level 1, each level's grant added, the order trained in turn. A gem's credits are spent at the level that covers them too, and the list of the trained skills leaves it out.
    /// </summary>
    /// <param name="table">The XpTable.</param>
    /// <param name="order">The credit order.</param>
    /// <param name="creationLeft">The credits the creation left.</param>
    /// <param name="toLevel">The last level walked.</param>
    /// <param name="role">The climber's role. Null (the default): the war mage's.</param>
    public static IReadOnlyList<(uint Skill, int Level, int CreditsLeft)> Schedule(XpTableData table, IReadOnlyList<CreditLine> order, int creationLeft, int toLevel, CharacterRole? role = null)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(order);
        var done = new HashSet<uint>();
        var byGem = new HashSet<uint>();
        var schedule = new List<(uint, int, int)>();
        var credits = creationLeft;
        for (var level = 1; level <= toLevel; level++)
        {
            credits += level >= 2 ? GrantedAt(table, level) : 0;
            while (Next(order, credits, done.Contains, role, specialized: byGem.Contains) is { Kind: CreditStepKind.Train or CreditStepKind.Specialize } step)
            {
                credits -= step.Cost;
                if (step.ByGem)
                {
                    byGem.Add(step.Skill!.Value);
                    continue;
                }

                done.Add(step.Skill!.Value);
                schedule.Add((step.Skill.Value, level, credits));
            }
        }

        return schedule;
    }
}
