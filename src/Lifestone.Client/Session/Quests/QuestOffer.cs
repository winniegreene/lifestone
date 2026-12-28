using Lifestone.Client.Session.Mage;
using Lifestone.Client.RetailUi.Panels;

namespace Lifestone.Client.Session.Quests;

/// <summary>
/// Which quests a character is given, by what its role can do and never by its name (docs/session.md section 58, "Whom a quest is for"). What a quest asks is read from its steps, its ladder and its <c>needs_skill</c>; its
/// <c>for</c> adds what those do not say. <see cref="QuestCatalog.For"/> is the one list made by this rule. Pure.
/// </summary>
public static class QuestOffer
{
    private static readonly (string Word, RoleAttack Attack, string Plain)[] Attacks =
    [
        ("bolt", RoleAttack.WarBolt, "war spells"),
        ("swing", RoleAttack.Swing, "a melee weapon"),
    ];

    /// <summary>The words of a quest file's <c>for.attack</c>.</summary>
    public static IReadOnlyList<string> AttackWords { get; } = [.. Attacks.Select(a => a.Word)];

    /// <summary>The attack a file's word names, or null.</summary>
    public static RoleAttack? AttackOf(string word)
    {
        foreach (var a in Attacks)
        {
            if (string.Equals(a.Word, word, StringComparison.Ordinal))
            {
                return a.Attack;
            }
        }

        return null;
    }

    /// <summary>The word of an attack in a quest file.</summary>
    public static string WordOf(RoleAttack attack) => Attacks.First(a => a.Attack == attack).Word;

    /// <summary>The skills a quest asks of whoever runs it: its <c>for</c>'s, its made item's (<see cref="QuestLadder.Wield"/>), its <c>needs_skill</c>, each recipe's, and Lockpick for a lock to pick.</summary>
    public static IReadOnlyList<uint> SkillsOf(Quest quest)
    {
        ArgumentNullException.ThrowIfNull(quest);
        var skills = new List<uint>(quest.For?.Skills ?? []);
        if (quest.Ladder?.Wield is { Skill: > 0 } wield)
        {
            skills.Add(wield.Skill);
        }

        if (quest.NeedsSkill is { } needs)
        {
            skills.Add(needs.Skill);
        }

        foreach (var step in quest.Steps)
        {
            if (step.RecipeSkill is { } recipe)
            {
                skills.Add(recipe);
            }

            if (step.Kind == QuestStepKind.Unlock)
            {
                skills.Add(MageTemplate.Lockpick);
            }
        }

        return [.. skills.Distinct()];
    }

    /// <summary>
    /// Why <paramref name="quest"/> is not one for a character of <paramref name="role"/>, or null when it is. The words name nobody, so that they read the same in the log, in an order's refusal and on screen.
    /// </summary>
    public static string? WhyNot(Quest quest, CharacterRole role)
    {
        ArgumentNullException.ThrowIfNull(quest);
        ArgumentNullException.ThrowIfNull(role);
        if (quest.For?.Attack is { } attack && attack != role.Attack)
        {
            return $"it is made for a character that fights with {Attacks.First(a => a.Attack == attack).Plain}";
        }

        if (SkillsOf(quest).Where(s => !role.MayTrain(s)).ToList() is { Count: > 0 } lacking)
        {
            return $"it asks for {string.Join(" and ", lacking.Select(s => GameExaminePanel.SkillName((int)s)))}, {(lacking.Count == 1 ? "a skill that is" : "skills that are")} never trained";
        }

        if (role.CastsInTheField)
        {
            return null;
        }

        bool StopsTo(QuestTrapStop stop) => quest.Steps.Any(s => s.Traps?.Any(t => t.Stop == stop) == true);
        return quest.Steps.Any(s => s.Kind == QuestStepKind.Recall && !s.GoesByCommand(role)) ? "one of its steps is a recall by spell, and no spell is cast in the field"
            : StopsTo(QuestTrapStop.Heal) ? "one of its walks stops for a heal by spell, and no spell is cast in the field"
            : StopsTo(QuestTrapStop.Rebuff) ? "one of its walks stops to cast the buffs again, and no spell is cast in the field"
            : null;
    }

    /// <summary>
    /// The quests of <paramref name="catalog"/> that take what <paramref name="quest"/> fetches: a step of theirs names the item it is done with. Empty for a quest that awards experience, which is run for its own sake.
    /// </summary>
    public static IReadOnlyList<Quest> TakersOf(Quest quest, IEnumerable<Quest> catalog)
    {
        ArgumentNullException.ThrowIfNull(quest);
        ArgumentNullException.ThrowIfNull(catalog);
        return quest is { Experience: null, Done.Item.Wcid: { } item } ? [.. catalog.Where(q => q.Key != quest.Key && q.Steps.Any(s => s.Item?.Wcid == item))] : [];
    }
}
