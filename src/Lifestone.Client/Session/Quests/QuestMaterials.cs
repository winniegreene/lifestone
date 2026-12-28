using System.Globalization;

namespace Lifestone.Client.Session.Quests;

/// <summary>
/// The quest materials she keeps on her: each weenie class a quest she may still run uses (<see cref="QuestResume.Uses"/>), with the first such quest's key. The villa's storage rule never puts one into a chest and takes back any
/// it finds there (docs/session.md, the villa's storage section).
/// </summary>
public sealed class QuestMaterials
{
    private readonly Dictionary<uint, string> _quest;

    private QuestMaterials(Dictionary<uint, string> quest) => _quest = quest;

    /// <summary>No material.</summary>
    public static QuestMaterials None { get; } = new([]);

    /// <summary>How many weenie classes are kept.</summary>
    public int Count => _quest.Count;

    /// <summary>The weenie classes kept.</summary>
    public IEnumerable<uint> Wcids => _quest.Keys;

    /// <summary>The materials of <paramref name="quests"/>, in order: a weenie class two quests use names the first.</summary>
    /// <param name="quests">The quests she may still run (<see cref="StillToRun"/>).</param>
    /// <param name="runningKey">The quest she is running now, if any.</param>
    public static QuestMaterials Of(IEnumerable<Quest> quests, string? runningKey = null)
    {
        ArgumentNullException.ThrowIfNull(quests);
        var map = new Dictionary<uint, string>();
        foreach (var quest in quests)
        {
            if (quest.Key == WhisperingBlade.Key)
                foreach (var item in WhisperingBlade.Protected) map.TryAdd(item, quest.Key);
            foreach (var item in MageMilestones.Materials(quest.Key)) map.TryAdd(item, quest.Key);

            foreach (var wcid in QuestResume.Uses(quest, running: quest.Key == runningKey))
            {
                map.TryAdd(wcid, quest.Key);
            }
        }

        return new QuestMaterials(map);
    }

    /// <summary>
    /// False when <paramref name="quest"/> is done for good on this character: a one-time ladder errand (<see cref="QuestLadder.Once"/>) or a quest with no timer, recorded done in <paramref name="timers"/>. A quest with a timer
    /// comes due again, so it may still run.
    /// </summary>
    /// <param name="quest">The quest.</param>
    /// <param name="timers">The character's quest timers.</param>
    public static bool StillToRun(Quest quest, QuestTimers timers)
    {
        ArgumentNullException.ThrowIfNull(quest);
        ArgumentNullException.ThrowIfNull(timers);
        var once = quest.Ladder?.Once ?? quest.TimerSeconds is null;
        return !(once && timers.Get(quest.Key) is { Completions: > 0 });
    }

    /// <summary>The key of the quest that uses <paramref name="wcid"/>, or null.</summary>
    /// <param name="wcid">The weenie class.</param>
    public string? QuestOf(uint wcid) => _quest.GetValueOrDefault(wcid);

    /// <summary>The station argument's text: <c>wcid:key</c> pairs separated by commas, in weenie class order.</summary>
    public string Text() => string.Join(',', _quest.OrderBy(p => p.Key).Select(p => string.Create(CultureInfo.InvariantCulture, $"{p.Key}:{p.Value}")));

    /// <summary>The materials of a <see cref="Text"/>; empty or null text is <see cref="None"/>.</summary>
    /// <param name="text">The text.</param>
    /// <exception cref="FormatException">A pair is not <c>wcid:key</c>.</exception>
    public static QuestMaterials Parse(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return None;
        }

        var map = new Dictionary<uint, string>();
        foreach (var pair in text.Split(','))
        {
            var colon = pair.IndexOf(':', StringComparison.Ordinal);
            if (colon <= 0 || colon == pair.Length - 1 || !uint.TryParse(pair.AsSpan(0, colon), NumberStyles.None, CultureInfo.InvariantCulture, out var wcid))
            {
                throw new FormatException($"the quest materials pair '{pair}' is not wcid:key");
            }

            map.TryAdd(wcid, pair[(colon + 1)..]);
        }

        return new QuestMaterials(map);
    }
}
