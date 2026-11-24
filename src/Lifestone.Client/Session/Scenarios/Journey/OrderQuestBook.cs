using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Quests;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// M7 S5 (docs/instructions.md section 3, "How it is compiled"): the run's compiled order errands, by key. An errand order's take compiles one quest per fused group segment (<see cref="ErrandCompiler"/>) and puts it here; the quest
/// station finds a key here before the catalog, so a compiled quest is never in <see cref="QuestCatalog.All"/> and no catalog quest is ever here. The book holds only compiled quests (<see cref="Quest.Compiled"/>) whose key starts
/// <see cref="ErrandCompiler.KeyPrefix"/>; anything else is refused by name. Read and written on the game thread only, as the journey's other members are.
/// </summary>
public sealed class OrderQuestBook
{
    private readonly Dictionary<string, Quest> _quests = new(StringComparer.Ordinal);

    /// <summary>How many compiled quests the book holds.</summary>
    public int Count => _quests.Count;

    /// <summary>The compiled quests the book holds.</summary>
    public IReadOnlyCollection<Quest> All => _quests.Values;

    /// <summary>The compiled quest whose key is <paramref name="key"/>, or null when the book holds none (the caller then reads the catalog).</summary>
    /// <param name="key">The quest's key.</param>
    public Quest? Find(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return _quests.GetValueOrDefault(key);
    }

    /// <summary>Puts <paramref name="quest"/> in the book under its key, replacing a quest of the same key.</summary>
    /// <param name="quest">A compiled order errand.</param>
    /// <exception cref="ArgumentException">The quest is not compiled, or its key does not start <see cref="ErrandCompiler.KeyPrefix"/>.</exception>
    public void Put(Quest quest)
    {
        ArgumentNullException.ThrowIfNull(quest);
        if (!quest.Compiled)
        {
            throw new ArgumentException($"the order quest book takes only a compiled order errand: '{quest.Key}' is not compiled (Quest.Compiled is false)", nameof(quest));
        }

        if (!quest.Key.StartsWith(ErrandCompiler.KeyPrefix, StringComparison.Ordinal))
        {
            throw new ArgumentException($"the order quest book takes only an order key: '{quest.Key}' does not start '{ErrandCompiler.KeyPrefix}'", nameof(quest));
        }

        _quests[quest.Key] = quest;
    }

    /// <summary>Takes the quest whose key is <paramref name="key"/> out of the book; true when the book held it.</summary>
    /// <param name="key">The quest's key.</param>
    public bool Remove(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return _quests.Remove(key);
    }
}
