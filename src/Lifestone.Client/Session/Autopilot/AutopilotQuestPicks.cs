using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// Which quests she runs by herself at one level (<see cref="AutopilotOptions.QuestPicks"/>): the settings file's <c>[Quests]</c> words (<see cref="AutopilotGroundRules.QuestRefusal"/>), or <c>--autopilot-ladder-quests</c>'s
/// selection when it overrides the file or no file is read (<see cref="LadderQuestSelection"/>). docs/session.md section 220, "Quests".
/// </summary>
public sealed class AutopilotQuestPicks
{
    private readonly LadderQuestSelection? _selection;
    private readonly AutopilotGroundRules? _rules;
    private readonly int _level;
    private readonly Func<string, int>? _completions;
    private readonly CharacterRole? _role;

    private AutopilotQuestPicks(LadderQuestSelection? selection, AutopilotGroundRules? rules, int level, Func<string, int>? completions, CharacterRole? role = null) =>
        (_selection, _rules, _level, _completions, _role) = (selection, rules, level, completions, role);

    /// <summary>The picks of the settings file at <paramref name="level"/>.</summary>
    /// <param name="rules">The file's rules in force.</param>
    /// <param name="level">Her level.</param>
    /// <param name="completions">How many times a quest was completed (her quest timers); the file's <c>once</c> is read against it. Null: none was.</param>
    public static AutopilotQuestPicks OfFile(AutopilotGroundRules rules, int level, Func<string, int>? completions = null) => new(null, rules ?? throw new ArgumentNullException(nameof(rules)), level, completions);

    /// <summary>The picks of a quest selection.</summary>
    /// <param name="selection">The selection.</param>
    /// <param name="role">Who the character is: a quest that fetches for nothing it runs is started only when the selection names it (<see cref="QuestCatalog.NoUseFor"/>). Null: not asked.</param>
    public static AutopilotQuestPicks OfSelection(LadderQuestSelection selection, CharacterRole? role = null) => new(selection ?? throw new ArgumentNullException(nameof(selection)), null, 0, null, role);

    /// <summary>True when the file decides.</summary>
    public bool ByFile => _rules is not null;

    /// <summary>True when the selection leaves out no trophy, so none need be filtered: its default only (the file is read per quest).</summary>
    public bool IsOn => _selection is { IsOn: true };

    /// <summary>The selection's words, or the file's name.</summary>
    public string Text => _selection?.Text ?? _rules!.File;

    /// <summary>True when she may run a ladder errand or a trophy turn-in of <paramref name="key"/> by herself.</summary>
    /// <param name="key">The quest's key.</param>
    public bool Allows(string key) => Refusal(key) is null;

    /// <summary>True when she may arm the kill task <paramref name="key"/> by herself: the selection names it, or the file's word allows it.</summary>
    /// <param name="key">The quest's key.</param>
    public bool Names(string key) => _selection is { } selection ? selection.Names(key) : Allows(key);

    /// <summary>True when she runs <paramref name="quest"/> by herself: a kill task by <see cref="Names"/>, any other quest by <see cref="Allows"/>.</summary>
    /// <param name="quest">The quest.</param>
    public bool Selects(Quest quest)
    {
        ArgumentNullException.ThrowIfNull(quest);
        return AutopilotSettingsFile.IsKillTask(quest) ? Names(quest.Key) : Allows(quest.Key);
    }

    /// <summary>
    /// True when she may run <paramref name="key"/> by herself at some level: what she keeps materials and spends toward a wield for. The file's <c>off</c> and plain <c>command</c> keep nothing; levels keep it at every level, since
    /// she climbs into them; the selection as <see cref="Allows"/>.
    /// </summary>
    /// <param name="key">The quest's key.</param>
    public bool Keeps(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (_rules is not { } rules)
        {
            return Allows(key);
        }

        return rules.Settings.QuestLevelsOf(key) is not null || (rules.QuestUse(key, _level) is not (AutopilotQuestUse.Off or AutopilotQuestUse.Command) && Refusal(key) is null);
    }

    /// <summary>The first of the file's levels for <paramref name="key"/> when it is above her level, so she climbs into it; null when she may run it now, or the file never lets her.</summary>
    /// <param name="key">The quest's key.</param>
    public int? WaitsForLevel(string key) =>
        Keeps(key) && !Allows(key) && _rules?.Settings.QuestLevelsOf(key) is { } levels && _level < levels.From ? levels.From : null;

    /// <summary>Why she may not run <paramref name="key"/> by herself, by name, or null when she may.</summary>
    /// <param name="key">The quest's key.</param>
    public string? Refusal(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (_rules is { } rules)
        {
            return rules.QuestRefusal(key, QuestTaker.Self, _level, _completions?.Invoke(key) ?? 0);
        }

        if (!_selection!.Allows(key))
        {
            return _selection.IsOff ? $"{AutopilotOptions.LadderQuestsOption}=off (the sprint: no quest errand from home, no trophy want)"
                : $"{AutopilotOptions.LadderQuestsOption}={_selection.Text} does not name it (the selection runs only its own quests)";
        }

        return _role is null || _selection.Names(key) ? null : QuestCatalog.NoUseFor(key, _role);
    }
}
