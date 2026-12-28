namespace Lifestone.Client.Session.Quests;

/// <summary>A skill that a warden's gem changes one step, down (<see cref="QuestDowngrade"/>) or up (<see cref="QuestSpecialize"/>): ACE's <c>SkillAlterationDevice</c>, which asks before it does it.</summary>
/// <param name="Skill">ACE's skill id.</param>
/// <param name="Name">The skill's name.</param>
/// <param name="Gem">The gem the warden gives.</param>
/// <param name="Source">Where the warden and the gem come from.</param>
public abstract record QuestSkillGem(uint Skill, string Name, QuestThing Gem, string Source)
{
    /// <summary>The part of the gem's question that names the skill, which the confirm step answers.</summary>
    public abstract string Question { get; }

    /// <summary>The word its log lines and stops begin with.</summary>
    public abstract string Word { get; }
}
